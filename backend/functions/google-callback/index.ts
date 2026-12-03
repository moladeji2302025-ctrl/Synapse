// google-callback: Google redirects here after the user agrees. The signed state names the user
// (Google's redirect carries no Supabase token), so this function is deployed without JWT
// verification and trusts only the HMAC-signed state.
//
// Deploy: supabase functions deploy google-callback --no-verify-jwt
import { admin } from "../_shared/http.ts";
import { emailFrom, exchangeCode, readState, safeReturn, syncAccount } from "../_shared/google.ts";

const back = (to: string, outcome: string) => {
  const u = new URL(to);
  u.searchParams.set("calendar", outcome);
  return Response.redirect(u.toString(), 302);
};

Deno.serve(async (req) => {
  const q = new URL(req.url).searchParams;
  const state = await readState(q.get("state") ?? "").catch(() => null);
  const returnTo = state ? safeReturn(state.returnTo) : null;
  if (!state || !returnTo) return new Response("This link has expired. Start again from the app.", { status: 400 });
  if (q.get("error") || !q.get("code")) return back(returnTo, "cancelled");

  try {
    const t = await exchangeCode(q.get("code")!);
    const db = admin();
    // One Google account per user (a partial unique index since 0007, which upsert cannot target).
    const row = { user_id: state.userId, provider: "google_calendar", account_label: emailFrom(t.id_token), status: "linked" };
    const { data: had } = await db.from("connector_accounts").select("id").eq("user_id", state.userId).eq("provider", "google_calendar").maybeSingle();
    const { data: acc, error } = had
      ? await db.from("connector_accounts").update(row).eq("id", had.id).select("id").single()
      : await db.from("connector_accounts").insert(row).select("id").single();
    if (error || !acc) throw new Error(error?.message ?? "no account row");

    const { data: old } = await db.from("connector_tokens").select("refresh_token").eq("account_id", acc.id).maybeSingle();
    await db.from("connector_tokens").upsert({
      account_id: acc.id, user_id: state.userId, access_token: t.access_token,
      // Google sends a refresh token only on first consent; keep the earlier one otherwise.
      refresh_token: t.refresh_token ?? old?.refresh_token ?? null,
      expires_at: new Date(Date.now() + t.expires_in * 1000).toISOString(),
    });
    await syncAccount(db, acc.id).catch((e) => console.error(`first sync failed: ${e.message}`));
    return back(returnTo, "linked");
  } catch (e) {
    console.error(e instanceof Error ? e.message : String(e));
    return back(returnTo, "failed");
  }
});
