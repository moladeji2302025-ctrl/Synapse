// calendar-sync: pulls linked calendars into calendar_events.
//
//   POST {} from a signed-in user          syncs that user's linked calendar now.
//   POST {} + x-cron-secret (every 30 min)  syncs every linked calendar whose owner has calendar
//                                           consent on (the 0006 trigger refuses events otherwise).
//
// Deploy: supabase functions deploy calendar-sync
import { admin, caller, fail, isCron, json, serve } from "../_shared/http.ts";
import { syncAccount } from "../_shared/google.ts";

serve(async (req) => {
  if (req.method !== "POST") return fail("Method not allowed", 405);
  const db = admin();

  if (isCron(req)) {
    const { data: accounts } = await db.from("connector_accounts").select("id,user_id").eq("provider", "google_calendar").neq("status", "revoked");
    const { data: consent } = await db.from("consent_settings").select("user_id").eq("category", "calendar").eq("enabled", true);
    const allowed = new Set((consent ?? []).map((c) => c.user_id));
    let synced = 0;
    for (const a of accounts ?? []) {
      if (!allowed.has(a.user_id)) continue;
      try { await syncAccount(db, a.id); synced++; } catch (e) { console.error(`sync failed for one account: ${e instanceof Error ? e.message : e}`); }
    }
    return json({ synced });
  }

  const c = await caller(req);
  if (!c) return fail("Unauthorized", 401);
  const { data: acc } = await db.from("connector_accounts").select("id").eq("user_id", c.user.id).eq("provider", "google_calendar").maybeSingle();
  if (!acc) return fail("No calendar linked", 404);
  try {
    return json({ events: await syncAccount(db, acc.id) });
  } catch (e) {
    return fail(e instanceof Error && e.message.includes("consent") ? "Calendar recording is off" : "Sync failed", 502);
  }
});
