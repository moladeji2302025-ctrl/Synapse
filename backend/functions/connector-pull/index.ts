// connector-pull: refreshes connections that are read on a schedule (calendar feeds, JSON
// endpoints, MCP tools).
//
//   POST {} + x-cron-secret (every 30 min)  every such account whose category's consent is on
//   POST {account_id?} from a signed-in user that user's accounts (or the one named), now
//
// Deploy: supabase functions deploy connector-pull
import { admin, caller, fail, isCron, json, serve } from "../_shared/http.ts";
import { timezoneOf } from "../_shared/context.ts";
import { categoryOf, ConnectorError, pull } from "../_shared/connectors.ts";

const PULLED = ["ics_feed", "json_api", "mcp"];

serve(async (req) => {
  if (req.method !== "POST") return fail("Method not allowed", 405);
  const db = admin();
  const run = async (acc: { id: string; user_id: string; provider: string; config: Record<string, unknown> }) => {
    try {
      return { id: acc.id, items: await pull(db, acc, await timezoneOf(db, acc.user_id)) };
    } catch (e) {
      const message = e instanceof ConnectorError ? e.message : "The pull failed";
      await db.from("connector_accounts").update({ status: "error", last_error: message }).eq("id", acc.id);
      return { id: acc.id, error: message };
    }
  };

  if (isCron(req)) {
    const { data: accounts } = await db.from("connector_accounts").select("id,user_id,provider,config").in("provider", PULLED).neq("status", "revoked");
    const { data: consent } = await db.from("consent_settings").select("user_id,category").eq("enabled", true)
      .in("category", [...new Set(PULLED.map((p) => categoryOf(p)))]);
    const on = new Set((consent ?? []).map((r) => `${r.user_id}|${r.category}`));
    let pulled = 0;
    for (const a of accounts ?? []) {
      if (!on.has(`${a.user_id}|${categoryOf(a.provider)}`)) continue;
      if (!("error" in await run(a))) pulled++;
    }
    return json({ pulled });
  }

  const c = await caller(req);
  if (!c) return fail("Unauthorized", 401);
  const body = await req.json().catch(() => ({}));
  let q = db.from("connector_accounts").select("id,user_id,provider,config").eq("user_id", c.user.id).in("provider", PULLED);
  if (typeof body.account_id === "string") q = q.eq("id", body.account_id);
  const { data: accounts } = await q;
  const results = [];
  for (const a of accounts ?? []) results.push(await run(a));
  return json({ results });
});
