// delete-account: deletes the calling user's account and everything that belongs to it.
//   1. Linked accounts: the Google token is revoked at Google.
//   2. Storage: every file under the user's folder in the documents bucket is removed.
//   3. The auth user is deleted; `on delete cascade` on every table's user_id removes all rows
//      (consent, events, places, routines, tasks, log, triggers, plans, documents, timetable,
//      calendar, guide, briefs, settings).
//
// The caller proves who they are with their own access token; the function deletes only that
// user. The service-role key stays in the function's environment and never reaches an app.
//
// Deploy: supabase functions deploy delete-account
import { admin, caller, fail, serve, cors } from "../_shared/http.ts";
import { revoke } from "../_shared/google.ts";

serve(async (req) => {
  if (req.method !== "POST") return fail("Method not allowed", 405);
  const c = await caller(req);
  if (!c) return fail("Unauthorized", 401);
  const db = admin();
  const userId = c.user.id;

  const { data: tokens } = await db.from("connector_tokens").select("refresh_token,access_token").eq("user_id", userId);
  for (const t of tokens ?? []) if (t.refresh_token || t.access_token) await revoke(t.refresh_token ?? t.access_token);

  // Files are kept as <user id>/<document id>/<name>.
  const bucket = db.storage.from("documents");
  const { data: folders } = await bucket.list(userId, { limit: 1000 });
  for (const f of folders ?? []) {
    const { data: files } = await bucket.list(`${userId}/${f.name}`, { limit: 1000 });
    const paths = (files ?? []).map((x) => `${userId}/${f.name}/${x.name}`);
    if (paths.length) await bucket.remove(paths);
  }

  const { error } = await db.auth.admin.deleteUser(userId);
  if (error) return fail("Could not delete account", 500);
  return new Response(null, { status: 204, headers: cors });
});
