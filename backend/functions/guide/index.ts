// guide: one turn of the guide chat. The user's message is stored with their own token (RLS);
// the reply is stored with the service role, since clients may write only user turns.
//
// Deploy: supabase functions deploy guide
import { admin, caller, fail, json, serve } from "../_shared/http.ts";
import { ask, configured, LlmError, type Turn } from "../_shared/llm.ts";
import { dayContext, describe, GUIDE_RULES, timezoneOf } from "../_shared/context.ts";
import { asVector, embed, embeddingsConfigured } from "../_shared/embed.ts";

/** Past briefs and classes close to the question, when retrieval is set up (match_embeddings, 0007). */
async function recall(db: Parameters<typeof dayContext>[0], question: string): Promise<string> {
  if (!embeddingsConfigured()) return "";
  try {
    const [v] = await embed([question]);
    const { data } = await db.rpc("match_embeddings", { query: asVector(v), k: 5 });
    const hits = ((data ?? []) as { content: string; similarity: number }[]).filter((h) => h.similarity > 0.3);
    return hits.length ? `\n\n<recalled>\n${hits.map((h) => h.content).join("\n---\n")}\n</recalled>` : "";
  } catch (e) {
    console.error(`recall failed: ${e instanceof Error ? e.message : e}`);
    return "";
  }
}

serve(async (req) => {
  if (req.method !== "POST") return fail("Method not allowed", 405);
  const c = await caller(req);
  if (!c) return fail("Unauthorized", 401);
  if (!configured()) return fail("The guide is not set up yet", 503);

  const { message } = await req.json().catch(() => ({}));
  if (typeof message !== "string" || !message.trim() || message.length > 4000) return fail("Message missing or too long");

  const userId = c.user.id;
  const ins = await c.db.from("guide_messages").insert({ user_id: userId, role: "user", content: message.trim() });
  if (ins.error) return fail(ins.error.message);

  const [history, tz] = await Promise.all([
    c.db.from("guide_messages").select("role,content").eq("user_id", userId).order("created_at", { ascending: false }).limit(20),
    timezoneOf(c.db, userId),
  ]);
  const turns = ((history.data ?? []) as Turn[]).reverse();
  // The conversation must start with a user turn.
  while (turns.length && turns[0].role !== "user") turns.shift();
  const [day, recalled] = await Promise.all([dayContext(c.db, userId, tz), recall(c.db, message.trim())]);

  let reply: string;
  try {
    reply = await ask({ system: `${GUIDE_RULES}\n\n<user_day>\n${describe(day)}\n</user_day>${recalled}`, turns, effort: "low", maxTokens: 4000 });
  } catch (e) {
    return fail(e instanceof LlmError ? e.message : "The guide could not reply", 502);
  }

  const out = await admin().from("guide_messages").insert({ user_id: userId, role: "assistant", content: reply.slice(0, 20000) });
  if (out.error) return fail(out.error.message, 500);
  return json({ reply });
});
