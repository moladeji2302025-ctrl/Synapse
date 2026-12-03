// Google Calendar connector: OAuth (read-only calendar scope), token refresh and event sync.
// The OAuth client is the owner's own (GOOGLE_CLIENT_ID / GOOGLE_CLIENT_SECRET, Edge Function
// secrets). Tokens are stored in connector_tokens, which no client role can read.
import type { SupabaseClient } from "jsr:@supabase/supabase-js@2";
import { url } from "./http.ts";

export const SCOPES = "openid email https://www.googleapis.com/auth/calendar.readonly";
export const redirectUri = () => `${url()}/functions/v1/google-callback`;

// ---------------------------------------------------------------------------
// OAuth state: user id, where to return, expiry, signed with HMAC so it cannot be forged.
// ---------------------------------------------------------------------------
const enc = new TextEncoder();
const b64url = (b: Uint8Array) => btoa(String.fromCharCode(...b)).replace(/\+/g, "-").replace(/\//g, "_").replace(/=+$/, "");
const fromB64url = (s: string) => Uint8Array.from(atob(s.replace(/-/g, "+").replace(/_/g, "/")), (c) => c.charCodeAt(0));

async function hmac(data: string): Promise<string> {
  const key = await crypto.subtle.importKey("raw", enc.encode(Deno.env.get("OAUTH_STATE_SECRET")!), { name: "HMAC", hash: "SHA-256" }, false, ["sign"]);
  return b64url(new Uint8Array(await crypto.subtle.sign("HMAC", key, enc.encode(data))));
}

export async function signState(userId: string, returnTo: string): Promise<string> {
  const payload = b64url(enc.encode(JSON.stringify({ u: userId, r: returnTo, e: Date.now() + 10 * 60_000 })));
  return `${payload}.${await hmac(payload)}`;
}

export async function readState(state: string): Promise<{ userId: string; returnTo: string } | null> {
  const [payload, sig] = state.split(".");
  if (!payload || !sig || (await hmac(payload)) !== sig) return null;
  const { u, r, e } = JSON.parse(new TextDecoder().decode(fromB64url(payload)));
  if (typeof e !== "number" || e < Date.now()) return null;
  return { userId: u, returnTo: r };
}

/** Only return to an origin listed in ALLOWED_RETURN_ORIGINS (comma-separated). */
export function safeReturn(returnTo: unknown): string | null {
  if (typeof returnTo !== "string") return null;
  try {
    const u = new URL(returnTo);
    const allowed = (Deno.env.get("ALLOWED_RETURN_ORIGINS") ?? "").split(",").map((s) => s.trim()).filter(Boolean);
    return allowed.includes(u.origin) ? u.toString() : null;
  } catch {
    return null;
  }
}

export function authUrl(state: string): string {
  const p = new URLSearchParams({
    client_id: Deno.env.get("GOOGLE_CLIENT_ID")!,
    redirect_uri: redirectUri(),
    response_type: "code",
    scope: SCOPES,
    access_type: "offline",
    prompt: "consent",
    include_granted_scopes: "true",
    state,
  });
  return `https://accounts.google.com/o/oauth2/v2/auth?${p}`;
}

type TokenReply = { access_token: string; expires_in: number; refresh_token?: string; id_token?: string };

async function tokenRequest(body: Record<string, string>): Promise<TokenReply> {
  const res = await fetch("https://oauth2.googleapis.com/token", {
    method: "POST",
    headers: { "content-type": "application/x-www-form-urlencoded" },
    body: new URLSearchParams({ client_id: Deno.env.get("GOOGLE_CLIENT_ID")!, client_secret: Deno.env.get("GOOGLE_CLIENT_SECRET")!, ...body }),
  });
  if (!res.ok) throw new Error(`token request failed (${res.status})`);
  return await res.json();
}

export const exchangeCode = (code: string) => tokenRequest({ code, grant_type: "authorization_code", redirect_uri: redirectUri() });

export async function revoke(token: string): Promise<void> {
  await fetch(`https://oauth2.googleapis.com/revoke?token=${encodeURIComponent(token)}`, { method: "POST" }).catch(() => {});
}

/** The account's email, from the ID token Google returned with the code (scope openid email). */
export function emailFrom(idToken?: string): string | null {
  if (!idToken) return null;
  try {
    return JSON.parse(new TextDecoder().decode(fromB64url(idToken.split(".")[1]))).email ?? null;
  } catch {
    return null;
  }
}

// ---------------------------------------------------------------------------
// Sync: the next 14 days (and the last day) of the primary calendar.
// ---------------------------------------------------------------------------
export async function syncAccount(db: SupabaseClient, accountId: string): Promise<number> {
  const { data: acc } = await db.from("connector_accounts").select("id,user_id").eq("id", accountId).single();
  const { data: tok } = await db.from("connector_tokens").select("*").eq("account_id", accountId).single();
  if (!acc || !tok) throw new Error("account not found");

  let access = tok.access_token as string | null;
  if (!access || !tok.expires_at || new Date(tok.expires_at).getTime() < Date.now() + 60_000) {
    if (!tok.refresh_token) throw new Error("no refresh token");
    try {
      const t = await tokenRequest({ refresh_token: tok.refresh_token, grant_type: "refresh_token" });
      access = t.access_token;
      await db.from("connector_tokens").update({ access_token: access, expires_at: new Date(Date.now() + t.expires_in * 1000).toISOString() }).eq("account_id", accountId);
    } catch (e) {
      await db.from("connector_accounts").update({ status: "error" }).eq("id", accountId);
      throw e;
    }
  }

  const from = new Date(Date.now() - 24 * 3600_000).toISOString();
  const to = new Date(Date.now() + 14 * 24 * 3600_000).toISOString();
  const rows: Record<string, unknown>[] = [];
  let pageToken: string | undefined;
  do {
    const p = new URLSearchParams({ timeMin: from, timeMax: to, singleEvents: "true", orderBy: "startTime", maxResults: "250" });
    if (pageToken) p.set("pageToken", pageToken);
    const res = await fetch(`https://www.googleapis.com/calendar/v3/calendars/primary/events?${p}`, { headers: { authorization: `Bearer ${access}` } });
    if (!res.ok) throw new Error(`calendar list failed (${res.status})`);
    const body = await res.json();
    for (const e of body.items ?? []) {
      if (e.status === "cancelled") continue;
      const allDay = Boolean(e.start?.date);
      const starts = allDay ? new Date(`${e.start.date}T00:00:00Z`) : new Date(e.start?.dateTime);
      const ends = allDay ? new Date(`${e.end.date}T00:00:00Z`) : new Date(e.end?.dateTime);
      if (isNaN(starts.getTime()) || isNaN(ends.getTime())) continue;
      rows.push({
        user_id: acc.user_id, account_id: accountId, external_id: String(e.id),
        title: typeof e.summary === "string" ? e.summary.slice(0, 300) : null,
        starts_at: starts.toISOString(), ends_at: ends.toISOString(), all_day: allDay,
        location: typeof e.location === "string" ? e.location.slice(0, 300) : null,
        busy: e.transparency !== "transparent",
      });
    }
    pageToken = body.nextPageToken;
  } while (pageToken);

  if (rows.length) {
    const { error } = await db.from("calendar_events").upsert(rows, { onConflict: "user_id,account_id,external_id" });
    if (error) throw new Error(error.message);
  }
  // Events removed from the calendar inside the window are removed here too.
  const keep = rows.map((r) => r.external_id as string);
  let del = db.from("calendar_events").delete().eq("account_id", accountId).gte("starts_at", from).lt("starts_at", to);
  if (keep.length) del = del.not("external_id", "in", `(${keep.map((k) => `"${k.replace(/"/g, '\\"')}"`).join(",")})`);
  await del;

  await db.from("connector_accounts").update({ last_sync: new Date().toISOString(), status: "linked" }).eq("id", accountId);
  return rows.length;
}
