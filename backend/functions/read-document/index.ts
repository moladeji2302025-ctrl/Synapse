// read-document: reads a timetable the user uploaded and fills timetable_entries from it.
// The file is fetched with the user's own token (Storage RLS), sent to the model once, and the
// entries it returns are checked before they are saved. Entries from an earlier reading of the
// same document are replaced; entries the user typed by hand are left alone.
//
// Deploy: supabase functions deploy read-document
import { encodeBase64 } from "jsr:@std/encoding@1/base64";
import { caller, fail, json, serve } from "../_shared/http.ts";
import { askJson, configured, LlmError, type Attachment } from "../_shared/llm.ts";

const SCHEMA = {
  type: "object",
  additionalProperties: false,
  required: ["entries"],
  properties: {
    entries: {
      type: "array",
      items: {
        type: "object",
        additionalProperties: false,
        required: ["title", "code", "weekday", "start_time", "end_time", "location", "kind"],
        properties: {
          title: { type: "string" },
          code: { anyOf: [{ type: "string" }, { type: "null" }] },
          weekday: { type: "integer", description: "ISO weekday: Monday = 1, Sunday = 7" },
          start_time: { type: "string", description: "24-hour HH:MM" },
          end_time: { type: "string", description: "24-hour HH:MM" },
          location: { anyOf: [{ type: "string" }, { type: "null" }] },
          kind: { type: "string", enum: ["class", "lab", "tutorial", "exam", "other"] },
        },
      },
    },
  },
};

type Entry = { title: string; code: string | null; weekday: number; start_time: string; end_time: string; location: string | null; kind: string };

const TIME = /^([01]\d|2[0-3]):[0-5]\d$/;
const valid = (e: Entry) =>
  typeof e.title === "string" && e.title.trim().length > 0 && e.title.length <= 200 &&
  Number.isInteger(e.weekday) && e.weekday >= 1 && e.weekday <= 7 &&
  TIME.test(e.start_time) && TIME.test(e.end_time) && e.end_time > e.start_time &&
  ["class", "lab", "tutorial", "exam", "other"].includes(e.kind);

serve(async (req) => {
  if (req.method !== "POST") return fail("Method not allowed", 405);
  const c = await caller(req);
  if (!c) return fail("Unauthorized", 401);
  if (!configured()) return fail("Document reading is not set up yet", 503);

  const { document_id } = await req.json().catch(() => ({}));
  if (typeof document_id !== "string") return fail("document_id missing");

  const { data: doc } = await c.db.from("documents").select("*").eq("id", document_id).maybeSingle();
  if (!doc) return fail("Not found", 404);

  const setStatus = (status: string, extracted?: unknown) =>
    c.db.from("documents").update({ status, ...(extracted !== undefined ? { extracted } : {}) }).eq("id", document_id);
  await setStatus("reading");

  const file = await c.db.storage.from("documents").download(doc.storage_path);
  if (file.error || !file.data) { await setStatus("failed"); return fail("Could not open the file", 404); }

  const mime = (doc.mime || file.data.type || "").toLowerCase();
  let attachment: Attachment;
  if (mime === "application/pdf" || mime.startsWith("image/")) {
    if (mime.startsWith("image/") && !["image/png", "image/jpeg", "image/gif", "image/webp"].includes(mime)) {
      await setStatus("failed");
      return fail("Use a PNG, JPEG, WebP or PDF");
    }
    attachment = { mime, base64: encodeBase64(new Uint8Array(await file.data.arrayBuffer())) };
  } else if (mime.startsWith("text/") || /\.(txt|csv)$/i.test(doc.name)) {
    attachment = { mime: "text/plain", text: await file.data.text() };
  } else {
    await setStatus("failed");
    return fail("Use a PDF, an image or a text file");
  }

  let entries: Entry[];
  try {
    const out = await askJson<{ entries: Entry[] }>({
      system: "You read university timetables. Return every weekly teaching session in the document as an entry. Use ISO weekdays (Monday = 1) and 24-hour HH:MM times. If a session repeats on several days, return one entry per day. Copy titles, codes and rooms exactly as written; use null where the document does not say. Do not invent sessions. If the document is not a timetable, return an empty list.",
      turns: [{ role: "user", content: `Read the timetable in this document (${doc.name}).` }],
      attachment,
      schema: SCHEMA,
      effort: "medium",
    });
    entries = Array.isArray(out.entries) ? out.entries : [];
  } catch (e) {
    await setStatus("failed");
    return fail(e instanceof LlmError ? e.message : "Could not read the document", 502);
  }

  const good = entries.filter(valid).slice(0, 200);
  await c.db.from("timetable_entries").delete().eq("document_id", document_id);
  if (good.length) {
    const { error } = await c.db.from("timetable_entries").insert(good.map((e) => ({
      user_id: c.user.id, document_id, title: e.title.trim(), code: e.code?.trim() || null, weekday: e.weekday,
      start_time: e.start_time, end_time: e.end_time, location: e.location?.trim() || null, kind: e.kind,
    })));
    if (error) { await setStatus("failed"); return fail(error.message, 500); }
  }
  await setStatus(good.length ? "read" : "failed", { entries: good, skipped: entries.length - good.length });
  return json({ entries: good.length, skipped: entries.length - good.length });
});
