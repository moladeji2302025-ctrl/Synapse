// embed: keeps the guide's retrieval memory current. Every hour (cron) it embeds what is new for
// each user: the last 60 days of briefs and the active timetable. Entries whose source is gone
// are removed. Nothing is embedded that the user could not already see on their own screens.
//
//   POST {} + x-cron-secret      every user
//   POST {} from a signed-in user that user, now
//
// Deploy: supabase functions deploy embed
import type { SupabaseClient } from "jsr:@supabase/supabase-js@2";
import { admin, caller, fail, isCron, json, serve } from "../_shared/http.ts";
import { asVector, embed, embeddingsConfigured } from "../_shared/embed.ts";

const DAYS = ["Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday"];
type Doc = { source: string; ref: string; content: string };

async function wanted(db: SupabaseClient, userId: string): Promise<Doc[]> {
  const since = new Date(Date.now() - 60 * 86400000).toISOString().slice(0, 10);
  const [briefs, classes] = await Promise.all([
    db.from("briefs").select("id,brief_date,kind,content").eq("user_id", userId).gte("brief_date", since),
    db.from("timetable_entries").select("id,title,code,weekday,start_time,end_time,location,kind").eq("user_id", userId).eq("active", true),
  ]);
  return [
    ...(briefs.data ?? []).map((b) => ({
      source: "brief", ref: String(b.id),
      content: `${b.kind === "morning" ? "Morning brief" : "End of day"} for ${b.brief_date}:\n${b.content}`.slice(0, 4000),
    })),
    ...(classes.data ?? []).map((c) => ({
      source: "timetable", ref: String(c.id),
      content: `${c.kind} ${c.title}${c.code ? ` (${c.code})` : ""}, ${DAYS[c.weekday - 1]} ${c.start_time.slice(0, 5)}-${c.end_time.slice(0, 5)}${c.location ? ` in ${c.location}` : ""}`,
    })),
  ];
}

async function refresh(db: SupabaseClient, userId: string): Promise<number> {
  const docs = await wanted(db, userId);
  const { data: have } = await db.from("embeddings").select("id,source,source_ref,content").eq("user_id", userId).in("source", ["brief", "timetable"]);
  const key = (s: string, r: string) => `${s}|${r}`;
  const want = new Map(docs.map((d) => [key(d.source, d.ref), d]));
  const stale = (have ?? []).filter((h) => !want.has(key(h.source, h.source_ref ?? "")) || want.get(key(h.source, h.source_ref ?? ""))!.content !== h.content);
  if (stale.length) await db.from("embeddings").delete().in("id", stale.map((s) => s.id));
  const kept = new Set((have ?? []).filter((h) => !stale.includes(h)).map((h) => key(h.source, h.source_ref ?? "")));
  const todo = docs.filter((d) => !kept.has(key(d.source, d.ref)));
  for (let i = 0; i < todo.length; i += 64) {
    const batch = todo.slice(i, i + 64);
    const vectors = await embed(batch.map((d) => d.content));
    const { error } = await db.from("embeddings").upsert(batch.map((d, j) => ({
      user_id: userId, source: d.source, source_ref: d.ref, content: d.content, embedding: asVector(vectors[j]),
    })), { onConflict: "user_id,source,source_ref" });
    if (error) throw new Error(error.message);
  }
  return todo.length;
}

serve(async (req) => {
  if (req.method !== "POST") return fail("Method not allowed", 405);
  if (!embeddingsConfigured()) return fail("Retrieval is not set up", 503);
  const db = admin();

  if (isCron(req)) {
    const { data: users } = await db.from("user_settings").select("user_id");
    let added = 0;
    for (const u of users ?? []) {
      try { added += await refresh(db, u.user_id); } catch (e) { console.error(`embed failed for one user: ${e instanceof Error ? e.message : e}`); }
    }
    return json({ added });
  }

  const c = await caller(req);
  if (!c) return fail("Unauthorized", 401);
  try {
    return json({ added: await refresh(db, c.user.id) });
  } catch {
    return fail("Could not update", 502);
  }
});
