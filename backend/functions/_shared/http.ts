// Shared plumbing for the Edge Functions: CORS for the web dashboard, JSON replies, and the two
// Supabase clients. The user client carries the caller's own token, so everything it reads or
// writes goes through RLS exactly as the apps do. The admin client (service role) is used only
// for the few writes no client may make: guide replies, briefs, connector tokens.
import { createClient, type SupabaseClient, type User } from "jsr:@supabase/supabase-js@2";

export const cors = {
  "Access-Control-Allow-Origin": Deno.env.get("ALLOWED_ORIGIN") ?? "*",
  "Access-Control-Allow-Headers": "authorization, x-client-info, apikey, content-type",
  "Access-Control-Allow-Methods": "POST, OPTIONS",
};

export function json(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), { status, headers: { ...cors, "content-type": "application/json" } });
}

export function fail(message: string, status = 400): Response {
  return json({ error: message }, status);
}

export const url = () => Deno.env.get("SUPABASE_URL")!;

export function admin(): SupabaseClient {
  return createClient(url(), Deno.env.get("SUPABASE_SERVICE_ROLE_KEY")!, {
    auth: { persistSession: false, autoRefreshToken: false },
  });
}

export type Caller = { user: User; db: SupabaseClient; token: string };

/** The signed-in caller, or null. db acts as that user (RLS applies). */
export async function caller(req: Request): Promise<Caller | null> {
  const auth = req.headers.get("Authorization") ?? "";
  const token = auth.startsWith("Bearer ") ? auth.slice(7) : "";
  if (!token) return null;
  const { data, error } = await admin().auth.getUser(token);
  if (error || !data.user) return null;
  const db = createClient(url(), Deno.env.get("SUPABASE_ANON_KEY")!, {
    global: { headers: { Authorization: `Bearer ${token}` } },
    auth: { persistSession: false, autoRefreshToken: false },
  });
  return { user: data.user, db, token };
}

/** Scheduled calls (pg_cron) prove themselves with a shared secret kept in Vault and here. */
export function isCron(req: Request): boolean {
  const secret = Deno.env.get("CRON_SECRET");
  return Boolean(secret) && req.headers.get("x-cron-secret") === secret;
}

/** Wraps a handler with CORS preflight, method check and a catch-all error reply. */
export function serve(handler: (req: Request) => Promise<Response>) {
  Deno.serve(async (req) => {
    if (req.method === "OPTIONS") return new Response("ok", { headers: cors });
    try {
      return await handler(req);
    } catch (e) {
      console.error(e instanceof Error ? e.message : String(e));
      return fail("Something went wrong", 500);
    }
  });
}

/** Today's date and the current hour in a time zone, as the user sees them. */
export function localNow(timezone: string, at = new Date()): { date: string; hour: number; weekday: number; minutes: number } {
  const parts = new Intl.DateTimeFormat("en-CA", {
    timeZone: timezone, year: "numeric", month: "2-digit", day: "2-digit",
    hour: "2-digit", minute: "2-digit", weekday: "short", hourCycle: "h23",
  }).formatToParts(at);
  const get = (t: string) => parts.find((p) => p.type === t)?.value ?? "";
  const weekday = ["Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun"].indexOf(get("weekday")) + 1;
  const hour = Number(get("hour"));
  return { date: `${get("year")}-${get("month")}-${get("day")}`, hour, weekday, minutes: hour * 60 + Number(get("minute")) };
}
