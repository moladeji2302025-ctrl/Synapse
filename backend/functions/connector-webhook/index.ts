// connector-webhook: a service the user set up posts what happened here.
//
//   POST ?account=<id>   header x-connector-secret: <secret>  (or Authorization: Bearer <secret>)
//   body: one item, an array, or {items|events|data: [...]}, each with a time, maybe an end and
//         a title. Only those are kept.
//
// No user token is involved, so it is deployed without JWT checks; the per-account secret (kept
// only as a hash, compared in constant time) is what authorises the call. Refused while the
// connector_webhook category is off (the events consent trigger).
//
// Deploy: supabase functions deploy connector-webhook --no-verify-jwt
import { admin, fail, json, serve } from "../_shared/http.ts";
import { ConnectorError, pickItems, sameHex, save, sha256Hex } from "../_shared/connectors.ts";

const MAX_BODY = 256 * 1024;
const UUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

serve(async (req) => {
  if (req.method !== "POST") return fail("Method not allowed", 405);
  const account = new URL(req.url).searchParams.get("account") ?? "";
  const auth = req.headers.get("authorization") ?? "";
  const given = req.headers.get("x-connector-secret") ?? (auth.startsWith("Bearer ") ? auth.slice(7) : "");
  if (!UUID.test(account) || !given) return fail("Unauthorized", 401);

  const db = admin();
  const { data: tok } = await db.from("connector_tokens").select("secret").eq("account_id", account).maybeSingle();
  // Hash even when there is no such account, so timing does not tell which ids exist.
  const hash = await sha256Hex(given);
  if (!tok?.secret || !sameHex(hash, tok.secret)) return fail("Unauthorized", 401);
  const { data: acc } = await db.from("connector_accounts").select("id,user_id,provider,config,status").eq("id", account).single();
  if (!acc || acc.provider !== "webhook" || acc.status === "revoked") return fail("Unauthorized", 401);

  if (Number(req.headers.get("content-length") ?? 0) > MAX_BODY) return fail("Too large", 413);
  const text = await req.text();
  if (text.length > MAX_BODY) return fail("Too large", 413);
  let body: unknown;
  try { body = JSON.parse(text); } catch { return fail("Send JSON"); }

  const items = pickItems(body).slice(0, 500);
  try {
    const n = await save(db, acc, items);
    await db.from("connector_accounts").update({ last_sync: new Date().toISOString(), status: "linked", last_error: null }).eq("id", acc.id);
    return json({ accepted: n });
  } catch (e) {
    return fail(e instanceof ConnectorError ? e.message : "Could not save", e instanceof ConnectorError ? 409 : 500);
  }
});
