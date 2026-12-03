// brief: the morning brief and the end-of-day report.
//
//   POST {kind}                      from a signed-in user: makes (or remakes) today's brief.
//   POST {} + x-cron-secret header   from the hourly pg_cron job (backend/cron/briefs.sql): makes
//                                    each user's brief in the hour they chose, once a day.
//
// The facts come only from the user's own rows. When a model is configured it words the brief;
// otherwise the brief is a plain list built from the same facts, so it never depends on a model.
//
// Deploy: supabase functions deploy brief
import type { SupabaseClient } from "jsr:@supabase/supabase-js@2";
import { admin, caller, fail, isCron, json, localNow, serve } from "../_shared/http.ts";
import { ask, configured } from "../_shared/llm.ts";
import { dayContext, describe, type DayContext, timezoneOf } from "../_shared/context.ts";

type Kind = "morning" | "evening";

serve(async (req) => {
  if (req.method !== "POST") return fail("Method not allowed", 405);
  const body = await req.json().catch(() => ({}));

  if (isCron(req)) return json({ made: await scheduled() });

  const c = await caller(req);
  if (!c) return fail("Unauthorized", 401);
  const kind: Kind = body.kind === "evening" ? "evening" : "morning";
  const tz = await timezoneOf(c.db, c.user.id);
  const content = await make(admin(), c.user.id, tz, kind);
  return json({ content });
});

async function scheduled(): Promise<number> {
  const db = admin();
  const { data: settings } = await db.from("user_settings").select("user_id,timezone,morning_brief,evening_brief").eq("briefs_on", true);
  let made = 0;
  for (const s of settings ?? []) {
    const now = localNow(s.timezone);
    for (const [kind, at] of [["morning", s.morning_brief], ["evening", s.evening_brief]] as [Kind, string][]) {
      if (now.hour !== Number(at.slice(0, 2))) continue;
      const { data: existing } = await db.from("briefs").select("id").eq("user_id", s.user_id).eq("brief_date", now.date).eq("kind", kind).maybeSingle();
      if (existing) continue;
      try {
        await make(db, s.user_id, s.timezone, kind);
        made++;
      } catch (e) {
        console.error(`brief for one user failed: ${e instanceof Error ? e.message : e}`);
      }
    }
  }
  return made;
}

async function make(db: SupabaseClient, userId: string, tz: string, kind: Kind): Promise<string> {
  const day = await dayContext(db, userId, tz);
  let content = plain(day, kind);
  if (configured()) {
    try {
      content = await ask({
        system: kind === "morning"
          ? "Write a short morning brief for a university student from the facts given. Two to five short lines: what is fixed today (classes, events) with times, one line on the usual pattern if useful, and one practical nudge. Use only the facts given; never invent times or events. No greeting line, no sign-off, no headings, no medical advice."
          : "Write a short end-of-day note for a university student from the facts given. Two to four short lines: what got done (from the log), anything cancelled or missed, and tomorrow's first fixed thing. Use only the facts given; never invent anything. No greeting, no sign-off, no headings, no praise inflation, no medical advice.",
        turns: [{ role: "user", content: describe(day) }],
        effort: "low",
        maxTokens: 1500,
      });
    } catch (e) {
      console.error(`brief wording failed, using the plain brief: ${e instanceof Error ? e.message : e}`);
    }
  }
  const { error } = await db.from("briefs").upsert(
    { user_id: userId, brief_date: day.date, kind, content: content.trim(), data: { counts: day.counts, classes: day.classes.length, events: day.calendar.length } },
    { onConflict: "user_id,brief_date,kind" },
  );
  if (error) throw new Error(error.message);
  return content;
}

/** The brief without a model: the same facts as a short list. */
function plain(d: DayContext, kind: Kind): string {
  const lines: string[] = [];
  if (kind === "morning") {
    for (const c of d.classes) lines.push(`${c.start} ${c.title}${c.location ? ` · ${c.location}` : ""}`);
    for (const e of d.calendar.filter((e) => e.start.startsWith(d.date))) lines.push(`${e.start.slice(11)} ${e.title}`);
    if (!lines.length) for (const p of d.plan.slice(0, 4)) lines.push(`${p.start} ${p.label}`);
    if (!lines.length) lines.push("Nothing fixed today.");
  } else {
    const done = (d.counts.executed ?? 0) + (d.counts.manual ?? 0) + (d.counts.accepted ?? 0);
    lines.push(`${done} done${d.counts.cancelled ? `, ${d.counts.cancelled} cancelled` : ""}${d.counts.rejected ? `, ${d.counts.rejected} declined` : ""}.`);
    if (d.tomorrowFirst) lines.push(`Tomorrow: ${d.tomorrowFirst}.`);
  }
  return lines.join("\n");
}
