// import-data: reads an export the user uploads (a calendar .ics, a .csv or a .json from some
// other app) into the same narrow shape every connector keeps: times and titles.
//
//   POST {name, text}   up to 2 MB of text. .ics goes to calendar_events (calendar consent);
//                       .csv and .json go to events under connector_import.
//
// Each upload becomes its own connection (provider import), so it can be removed, with
// everything it brought, like any other link. Importing is the user's act of consent for the
// category it lands in.
//
// Deploy: supabase functions deploy import-data
import { admin, caller, fail, json, serve } from "../_shared/http.ts";
import { timezoneOf } from "../_shared/context.ts";
import { categoryOf, ConnectorError, csvItems, type Happening, MAX_BYTES, parseIcs, pickItems, save } from "../_shared/connectors.ts";

serve(async (req) => {
  if (req.method !== "POST") return fail("Method not allowed", 405);
  const c = await caller(req);
  if (!c) return fail("Unauthorized", 401);
  const body = await req.json().catch(() => ({}));
  const name = typeof body.name === "string" ? body.name.trim().slice(0, 120) : "";
  const text = typeof body.text === "string" ? body.text : "";
  if (!name || !text) return fail("Choose a file");
  if (text.length > MAX_BYTES) return fail("The file is too large");

  const ext = name.toLowerCase().split(".").pop();
  const kind = ext === "ics" || /BEGIN:VCALENDAR/i.test(text.slice(0, 2000)) ? "ics" : ext === "csv" ? "csv" : ext === "json" ? "json" : null;
  if (!kind) return fail("Use an .ics, .csv or .json file");

  let items: Happening[];
  if (kind === "ics") {
    // A whole year either side: an export is a snapshot, not a feed.
    items = parseIcs(text, new Date(Date.now() - 365 * 86400000), new Date(Date.now() + 365 * 86400000), await timezoneOf(c.db, c.user.id));
  } else if (kind === "csv") {
    items = csvItems(text);
  } else {
    try { items = pickItems(JSON.parse(text), {}, "json:"); } catch { return fail("That file is not valid JSON"); }
  }
  if (!items.length) return fail("Nothing with a time was found in that file");

  const category = categoryOf("import", kind);
  const consent = await c.db.from("consent_settings").upsert({ user_id: c.user.id, category, enabled: true, updated_at: new Date().toISOString() });
  if (consent.error) return fail(consent.error.message);

  const db = admin();
  const { data: acc, error } = await db.from("connector_accounts")
    .insert({ user_id: c.user.id, provider: "import", account_label: name, config: { kind }, status: "linked", last_sync: new Date().toISOString() })
    .select("id,user_id,provider,config").single();
  if (error || !acc) return fail(error?.message ?? "Could not import", 500);
  try {
    return json({ account_id: acc.id, items: await save(db, acc, items) });
  } catch (e) {
    await db.from("connector_accounts").delete().eq("id", acc.id);
    return fail(e instanceof ConnectorError ? e.message : "Could not import", 500);
  }
});
