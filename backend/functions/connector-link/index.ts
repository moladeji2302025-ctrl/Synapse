// connector-link: links or unlinks a connection other than Google Calendar.
//
//   POST {provider: "ics_feed", url, label?}                   a calendar feed (webcal:// or https://)
//   POST {provider: "json_api", url, token?, mapping?, label?}  a JSON endpoint, read every 30 min
//   POST {provider: "mcp", url, token?, tool, args?, mapping?, label?}  one tool on an MCP server
//   POST {provider: "webhook", label?}                          -> {webhook_url, secret}, shown once
//   POST {unlink: id}                                           removes the link, its secret and its data
//
// Linking is the user's explicit act of consent for the category the data lands in, so that
// category is switched on here with the user's own token (and audited by the 0002 trigger).
// Addresses and tokens go to connector_tokens, which no client can read; the account row keeps
// only the host name as its label.
//
// Deploy: supabase functions deploy connector-link
import { admin, caller, fail, json, serve, url } from "../_shared/http.ts";
import { timezoneOf } from "../_shared/context.ts";
import { categoryOf, cleanMapping, ConnectorError, pull, safeUrl, sha256Hex } from "../_shared/connectors.ts";

const MAX_ACCOUNTS = 20;
const LINKABLE = ["ics_feed", "json_api", "mcp", "webhook"];

serve(async (req) => {
  if (req.method !== "POST") return fail("Method not allowed", 405);
  const c = await caller(req);
  if (!c) return fail("Unauthorized", 401);
  const body = await req.json().catch(() => ({}));
  const db = admin();

  if (typeof body.unlink === "string") {
    const { data: acc } = await db.from("connector_accounts").select("id,provider").eq("id", body.unlink).eq("user_id", c.user.id).maybeSingle();
    if (!acc) return fail("Not found", 404);
    if (acc.provider === "google_calendar") return fail("Use google-connect to unlink Google Calendar");
    // Cascades to the token row, the calendar events and the events it brought (0007 FKs).
    const { error } = await db.from("connector_accounts").delete().eq("id", acc.id);
    if (error) return fail(error.message, 500);
    return json({ unlinked: true });
  }

  const provider = String(body.provider ?? "");
  if (!LINKABLE.includes(provider)) return fail("Unknown connection type");
  const { count } = await db.from("connector_accounts").select("id", { count: "exact", head: true }).eq("user_id", c.user.id);
  if ((count ?? 0) >= MAX_ACCOUNTS) return fail("Too many connections");

  let endpoint: string | null = null;
  if (provider !== "webhook") {
    const u = safeUrl(body.url);
    if (!u) return fail("Use a public https address");
    endpoint = u.toString();
  }
  const token = typeof body.token === "string" && body.token.trim() ? body.token.trim().slice(0, 2000) : null;
  const config: Record<string, unknown> = {};
  if (provider === "json_api" || provider === "mcp") config.mapping = cleanMapping(body.mapping);
  if (provider === "mcp") {
    if (typeof body.tool !== "string" || !/^[A-Za-z0-9_.-]{1,64}$/.test(body.tool)) return fail("Name the tool to call");
    config.tool = body.tool;
    if (body.args && typeof body.args === "object" && JSON.stringify(body.args).length <= 1000) config.args = body.args;
  }
  const label = (typeof body.label === "string" && body.label.trim() ? body.label.trim() : endpoint ? new URL(endpoint).hostname : "Webhook").slice(0, 80);

  const category = categoryOf(provider);
  const consent = await c.db.from("consent_settings").upsert({ user_id: c.user.id, category, enabled: true, updated_at: new Date().toISOString() });
  if (consent.error) return fail(consent.error.message);

  const { data: acc, error } = await db.from("connector_accounts")
    .insert({ user_id: c.user.id, provider, account_label: label, config, status: "linked" })
    .select("id,user_id,provider,config").single();
  if (error || !acc) return fail(error?.message ?? "Could not link", 500);

  // Webhooks: a random secret, stored only as its hash and shown to the user this once.
  let secret: string | null = null;
  if (provider === "webhook") {
    secret = Array.from(crypto.getRandomValues(new Uint8Array(32)), (b) => b.toString(16).padStart(2, "0")).join("");
  }
  const tok = await db.from("connector_tokens").insert({
    account_id: acc.id, user_id: c.user.id, endpoint,
    secret: secret ? await sha256Hex(secret) : token,
  });
  if (tok.error) { await db.from("connector_accounts").delete().eq("id", acc.id); return fail(tok.error.message, 500); }

  if (provider === "webhook") {
    return json({ account_id: acc.id, webhook_url: `${url()}/functions/v1/connector-webhook?account=${acc.id}`, secret });
  }
  try {
    const n = await pull(db, acc, await timezoneOf(c.db, c.user.id));
    return json({ account_id: acc.id, items: n });
  } catch (e) {
    const message = e instanceof ConnectorError ? e.message : "The first pull failed";
    await db.from("connector_accounts").update({ status: "error", last_error: message }).eq("id", acc.id);
    return json({ account_id: acc.id, items: 0, error: message });
  }
});
