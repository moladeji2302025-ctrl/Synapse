// google-connect: starts linking Google Calendar, or unlinks it.
//
//   POST {return_to}   -> {url}: the Google consent page. Linking is the user's explicit act of
//                         consent for the calendar category, so it is switched on here (and
//                         recorded in consent_audit by the 0002 trigger).
//   POST {unlink: id}  -> revokes the token at Google and removes the link and its events.
//
// Deploy: supabase functions deploy google-connect
import { admin, caller, fail, json, serve } from "../_shared/http.ts";
import { authUrl, revoke, safeReturn, signState } from "../_shared/google.ts";

serve(async (req) => {
  if (req.method !== "POST") return fail("Method not allowed", 405);
  const c = await caller(req);
  if (!c) return fail("Unauthorized", 401);
  const body = await req.json().catch(() => ({}));

  if (typeof body.unlink === "string") {
    const db = admin();
    const { data: acc } = await db.from("connector_accounts").select("id").eq("id", body.unlink).eq("user_id", c.user.id).maybeSingle();
    if (!acc) return fail("Not found", 404);
    const { data: tok } = await db.from("connector_tokens").select("refresh_token,access_token").eq("account_id", acc.id).maybeSingle();
    if (tok?.refresh_token || tok?.access_token) await revoke(tok.refresh_token ?? tok.access_token);
    await db.from("connector_accounts").delete().eq("id", acc.id); // cascades to tokens and events
    return json({ unlinked: true });
  }

  if (!Deno.env.get("GOOGLE_CLIENT_ID") || !Deno.env.get("OAUTH_STATE_SECRET")) return fail("Google Calendar is not set up yet", 503);
  const returnTo = safeReturn(body.return_to);
  if (!returnTo) return fail("return_to is not an allowed origin");

  const consent = await c.db.from("consent_settings").upsert({ user_id: c.user.id, category: "calendar", enabled: true, updated_at: new Date().toISOString() });
  if (consent.error) return fail(consent.error.message);

  return json({ url: authUrl(await signState(c.user.id, returnTo)) });
});
