// Connectors beyond Google Calendar: calendar feeds (ICS), a JSON endpoint the user points at,
// webhooks a service posts to, an MCP server's tool, and uploaded exports (ICS, CSV, JSON).
//
// What is kept from any of them is the same narrow shape: when something happens, when it
// ends, and its title. Calendars land in calendar_events under calendar consent; everything
// else lands in events (type 'connector') under connector_<provider>, tied to its account so
// unlinking removes it. No body text, attendees, descriptions or raw payloads are stored.
//
// Fetching a URL the user typed is the risky part (server-side request forgery), so every
// request goes through safeFetch: https only, no private or local addresses (checked on the
// name and on what it resolves to), redirects followed by hand and re-checked, a time limit
// and a size cap.
import type { SupabaseClient } from "jsr:@supabase/supabase-js@2";

export type Provider = "ics_feed" | "json_api" | "webhook" | "mcp" | "import";
export const PROVIDERS: Provider[] = ["ics_feed", "json_api", "webhook", "mcp", "import"];

/** One thing that happens, as every connector reduces it. */
export type Happening = { key: string; start: Date; end: Date | null; title: string | null; allDay?: boolean; location?: string | null; busy?: boolean };

export const MAX_BYTES = 2 * 1024 * 1024;
export const TIMEOUT_MS = 10_000;
const MAX_ITEMS = 1000;

// ---------------------------------------------------------------------------
// Request forgery guard
// ---------------------------------------------------------------------------

/** True for addresses no connector may reach: loopback, private, link-local, CGNAT, multicast, metadata. */
export function privateAddress(ip: string): boolean {
  const v4 = ip.match(/^(\d{1,3})\.(\d{1,3})\.(\d{1,3})\.(\d{1,3})$/);
  if (v4) {
    const [a, b] = [Number(v4[1]), Number(v4[2])];
    return a === 0 || a === 10 || a === 127 || a >= 224 ||
      (a === 100 && b >= 64 && b <= 127) || (a === 169 && b === 254) ||
      (a === 172 && b >= 16 && b <= 31) || (a === 192 && b === 168) ||
      (a === 192 && b === 0) || (a === 198 && (b === 18 || b === 19));
  }
  const v6 = ip.toLowerCase().replace(/^\[|\]$/g, "");
  if (!v6.includes(":")) return false;
  if (v6 === "::" || v6 === "::1") return true;
  const mapped = v6.match(/^::ffff:(\d+\.\d+\.\d+\.\d+)$/);
  if (mapped) return privateAddress(mapped[1]);
  return /^(fc|fd|fe8|fe9|fea|feb|ff)/.test(v6) || v6.startsWith("64:ff9b:") || v6.startsWith("2001:db8:");
}

/** The URL if a connector may fetch it, else null. webcal:// feeds are read over https. */
export function safeUrl(raw: unknown): URL | null {
  if (typeof raw !== "string" || raw.length > 2048) return null;
  let u: URL;
  try { u = new URL(raw.trim().replace(/^webcal:\/\//i, "https://")); } catch { return null; }
  if (u.protocol !== "https:" || u.username || u.password) return null;
  if (u.port && u.port !== "443") return null;
  const host = u.hostname.toLowerCase().replace(/\.$/, "");
  if (!host || host === "localhost" || host.endsWith(".localhost") || host.endsWith(".local") ||
      host.endsWith(".internal") || host.endsWith(".home.arpa") || !host.includes(".") && !host.includes(":")) return null;
  if (privateAddress(host)) return null;
  // Never this project's own functions or database.
  const own = Deno.env.get("SUPABASE_URL");
  if (own && new URL(own).hostname === host) return null;
  return u;
}

async function resolvesPublic(host: string): Promise<boolean> {
  if (/^[\d.]+$/.test(host) || host.includes(":")) return !privateAddress(host);
  const resolve = (Deno as unknown as { resolveDns?: (h: string, t: string) => Promise<string[]> }).resolveDns;
  if (!resolve) return true; // the runtime cannot resolve; the name checks above still hold
  const found: string[] = [];
  for (const t of ["A", "AAAA"]) found.push(...await resolve(host, t).catch(() => [] as string[]));
  return found.length > 0 && found.every((ip) => !privateAddress(ip));
}

/** Fetches a user-given URL within the limits above. Returns the body as text. */
export async function safeFetch(raw: string, init: RequestInit = {}, maxBytes = MAX_BYTES): Promise<{ status: number; type: string; text: string; headers: Headers }> {
  let target = safeUrl(raw);
  for (let hop = 0; hop < 4; hop++) {
    if (!target || !await resolvesPublic(target.hostname)) throw new ConnectorError("That address cannot be used");
    const res = await fetch(target, { ...init, redirect: "manual", signal: AbortSignal.timeout(TIMEOUT_MS) });
    if (res.status >= 300 && res.status < 400 && res.headers.get("location")) {
      await res.body?.cancel();
      target = safeUrl(new URL(res.headers.get("location")!, target).toString());
      if (init.method && init.method !== "GET") throw new ConnectorError("The service redirected the request");
      continue;
    }
    return { status: res.status, type: res.headers.get("content-type") ?? "", text: await readCapped(res, maxBytes), headers: res.headers };
  }
  throw new ConnectorError("Too many redirects");
}

async function readCapped(res: Response, maxBytes: number): Promise<string> {
  if (Number(res.headers.get("content-length") ?? 0) > maxBytes) { await res.body?.cancel(); throw new ConnectorError("The response is too large"); }
  const reader = res.body?.getReader();
  if (!reader) return "";
  const parts: Uint8Array[] = [];
  let size = 0;
  for (;;) {
    const { done, value } = await reader.read();
    if (done) break;
    size += value.byteLength;
    if (size > maxBytes) { await reader.cancel(); throw new ConnectorError("The response is too large"); }
    parts.push(value);
  }
  const all = new Uint8Array(size);
  let at = 0;
  for (const p of parts) { all.set(p, at); at += p.byteLength; }
  return new TextDecoder().decode(all);
}

export class ConnectorError extends Error {}

// ---------------------------------------------------------------------------
// Time zones
// ---------------------------------------------------------------------------

function offsetMs(at: number, tz: string): number {
  const p = new Intl.DateTimeFormat("en-US", {
    timeZone: tz, hourCycle: "h23", year: "numeric", month: "2-digit", day: "2-digit", hour: "2-digit", minute: "2-digit", second: "2-digit",
  }).formatToParts(new Date(at));
  const g = (t: string) => Number(p.find((x) => x.type === t)?.value);
  return Date.UTC(g("year"), g("month") - 1, g("day"), g("hour"), g("minute"), g("second")) - Math.floor(at / 1000) * 1000;
}

export function validZone(tz: string | undefined): tz is string {
  if (!tz) return false;
  try { new Intl.DateTimeFormat("en-US", { timeZone: tz }); return true; } catch { return false; }
}

/** A wall-clock time in a zone, as an instant (DST-correct). */
export function wallToUtc(y: number, mo: number, d: number, h: number, mi: number, s: number, tz: string): Date {
  const guess = Date.UTC(y, mo - 1, d, h, mi, s);
  if (tz === "UTC") return new Date(guess);
  const first = guess - offsetMs(guess, tz);
  return new Date(guess - offsetMs(first, tz));
}

// ---------------------------------------------------------------------------
// ICS (RFC 5545): VEVENTs with DTSTART/DTEND/DURATION, TZID, all-day dates, the common
// RRULE forms (DAILY, WEEKLY with BYDAY, MONTHLY, YEARLY; INTERVAL, COUNT, UNTIL), EXDATE,
// RECURRENCE-ID overrides and cancelled events. Times are read, descriptions are not.
// ---------------------------------------------------------------------------

type Prop = { name: string; params: Record<string, string>; value: string };
type Wall = { y: number; mo: number; d: number; h: number; mi: number; s: number; date: boolean; utc: boolean; tz: string | null };

function unfold(text: string): string[] {
  return text.replace(/\r\n?/g, "\n").replace(/\n[ \t]/g, "").split("\n");
}

function prop(line: string): Prop | null {
  const colon = (() => { let q = false; for (let i = 0; i < line.length; i++) { if (line[i] === '"') q = !q; else if (line[i] === ":" && !q) return i; } return -1; })();
  if (colon < 0) return null;
  const [name, ...rest] = line.slice(0, colon).split(";");
  const params: Record<string, string> = {};
  for (const r of rest) { const eq = r.indexOf("="); if (eq > 0) params[r.slice(0, eq).toUpperCase()] = r.slice(eq + 1).replace(/^"|"$/g, ""); }
  return { name: name.toUpperCase(), params, value: line.slice(colon + 1) };
}

function unescapeText(v: string): string {
  return v.replace(/\\n/gi, " ").replace(/\\([,;\\])/g, "$1").trim();
}

function wall(p: Prop): Wall | null {
  const m = p.value.trim().match(/^(\d{4})(\d{2})(\d{2})(?:T(\d{2})(\d{2})(\d{2})(Z)?)?$/);
  if (!m) return null;
  return {
    y: +m[1], mo: +m[2], d: +m[3], h: +(m[4] ?? 0), mi: +(m[5] ?? 0), s: +(m[6] ?? 0),
    date: !m[4] || p.params.VALUE === "DATE", utc: m[7] === "Z", tz: p.params.TZID ?? null,
  };
}

function instant(w: Wall, fallbackTz: string): Date {
  if (w.utc) return new Date(Date.UTC(w.y, w.mo - 1, w.d, w.h, w.mi, w.s));
  const tz = w.tz && validZone(w.tz) ? w.tz : fallbackTz;
  return wallToUtc(w.y, w.mo, w.d, w.h, w.mi, w.s, tz);
}

function durationMs(v: string): number | null {
  const m = v.match(/^([+-])?P(?:(\d+)W)?(?:(\d+)D)?(?:T(?:(\d+)H)?(?:(\d+)M)?(?:(\d+)S)?)?$/);
  if (!m) return null;
  const ms = ((+(m[2] ?? 0) * 7 + +(m[3] ?? 0)) * 86400 + +(m[4] ?? 0) * 3600 + +(m[5] ?? 0) * 60 + +(m[6] ?? 0)) * 1000;
  return m[1] === "-" ? -ms : ms;
}

const DAYS = ["SU", "MO", "TU", "WE", "TH", "FR", "SA"];

/** The wall dates (y, m, d) a rule produces, in order, from the first occurrence. */
function* occurrences(start: Wall, rule: Record<string, string>): Generator<[number, number, number]> {
  const freq = rule.FREQ;
  const interval = Math.max(1, Number(rule.INTERVAL ?? 1) || 1);
  const day0 = Date.UTC(start.y, start.mo - 1, start.d);
  const asYmd = (t: number): [number, number, number] => { const d = new Date(t); return [d.getUTCFullYear(), d.getUTCMonth() + 1, d.getUTCDate()]; };
  if (freq === "DAILY") {
    for (let i = 0; ; i++) yield asYmd(day0 + i * interval * 86400000);
  } else if (freq === "WEEKLY") {
    const startDow = new Date(day0).getUTCDay();
    const by = (rule.BYDAY ?? DAYS[startDow]).split(",").map((s) => DAYS.indexOf(s.trim().slice(-2))).filter((x) => x >= 0).sort((a, b) => a - b);
    const weekStart = day0 - startDow * 86400000;
    for (let w = 0; ; w += interval) {
      for (const dow of by) {
        const t = weekStart + (w * 7 + dow) * 86400000;
        if (t >= day0) yield asYmd(t);
      }
    }
  } else if (freq === "MONTHLY" || freq === "YEARLY") {
    for (let i = 0; ; i++) {
      const months = freq === "MONTHLY" ? i * interval : i * interval * 12;
      const y = start.y + Math.floor((start.mo - 1 + months) / 12), mo = ((start.mo - 1 + months) % 12) + 1;
      if (new Date(Date.UTC(y, mo - 1, start.d)).getUTCDate() === start.d) yield [y, mo, start.d]; // skips 31st in short months
      if (i > 2000) return;
    }
  }
}

/**
 * The events in an ICS file that overlap [from, to). Floating times and unknown TZIDs are read
 * in fallbackTz (the user's zone). Each occurrence's key is UID plus its start.
 */
export function parseIcs(text: string, from: Date, to: Date, fallbackTz = "UTC"): Happening[] {
  const tz = validZone(fallbackTz) ? fallbackTz : "UTC";
  const events: Prop[][] = [];
  let cur: Prop[] | null = null;
  for (const line of unfold(text)) {
    if (/^BEGIN:VEVENT$/i.test(line.trim())) { cur = []; continue; }
    if (/^END:VEVENT$/i.test(line.trim())) { if (cur) events.push(cur); cur = null; continue; }
    if (cur) { const p = prop(line); if (p) cur.push(p); }
  }

  // Overrides of single occurrences (RECURRENCE-ID) replace the occurrence they name.
  const overridden = new Set<string>();
  const out: Happening[] = [];
  const push = (h: Happening) => { if (h.start < to && (h.end ?? h.start) >= from && out.length < MAX_ITEMS) out.push(h); };

  for (const ev of events) {
    const get = (n: string) => ev.find((p) => p.name === n);
    const uid = get("UID")?.value.trim() || crypto.randomUUID();
    const rid = get("RECURRENCE-ID");
    if (rid) { const w = wall(rid); if (w) overridden.add(`${uid}|${instant(w, tz).toISOString()}`); }
  }

  for (const ev of events) {
    const get = (n: string) => ev.find((p) => p.name === n);
    if (/CANCELLED/i.test(get("STATUS")?.value ?? "")) continue;
    const ds = get("DTSTART"); if (!ds) continue;
    const startW = wall(ds); if (!startW) continue;
    const uid = get("UID")?.value.trim() || crypto.randomUUID();
    const title = get("SUMMARY") ? unescapeText(get("SUMMARY")!.value).slice(0, 200) || null : null;
    const location = get("LOCATION") ? unescapeText(get("LOCATION")!.value).slice(0, 200) || null : null;
    const busy = !/TRANSPARENT/i.test(get("TRANSP")?.value ?? "");
    const first = instant(startW, tz);
    const de = get("DTEND"), du = get("DURATION");
    let length = startW.date ? 86400000 : 0;
    if (de) { const w = wall(de); if (w) length = instant(w, tz).getTime() - first.getTime(); }
    else if (du) length = durationMs(du.value.trim()) ?? length;
    length = Math.max(0, length);

    const make = (start: Date): Happening => ({ key: `${uid}|${start.toISOString()}`, start, end: new Date(start.getTime() + length), title, allDay: startW.date, location, busy });

    const rruleP = get("RRULE");
    if (get("RECURRENCE-ID") || !rruleP) { push(make(first)); continue; }

    const rule = Object.fromEntries(rruleP.value.split(";").map((kv) => { const [k, v] = kv.split("="); return [k.toUpperCase(), v ?? ""]; }));
    if (!["DAILY", "WEEKLY", "MONTHLY", "YEARLY"].includes(rule.FREQ) || rule.BYSETPOS || rule.BYMONTHDAY || (rule.FREQ !== "WEEKLY" && rule.BYDAY)) {
      push(make(first)); continue; // a form not expanded here: keep the first occurrence only
    }
    const count = rule.COUNT ? Number(rule.COUNT) : Infinity;
    const untilW = rule.UNTIL ? wall({ name: "UNTIL", params: startW.date ? { VALUE: "DATE" } : {}, value: rule.UNTIL }) : null;
    const until = untilW ? (untilW.date ? new Date(Date.UTC(untilW.y, untilW.mo - 1, untilW.d) + 86400000 - 1) : instant(untilW, tz)) : null;
    const exdates = new Set(ev.filter((p) => p.name === "EXDATE").flatMap((p) =>
      p.value.split(",").map((v) => wall({ ...p, value: v })).filter((w): w is Wall => !!w).map((w) => instant({ ...w, tz: w.tz ?? startW.tz }, tz).toISOString())));

    let n = 0;
    for (const [y, mo, d] of occurrences(startW, rule)) {
      if (n >= count || n > 5000) break;
      const start = startW.utc
        ? new Date(Date.UTC(y, mo - 1, d, startW.h, startW.mi, startW.s))
        : instant({ ...startW, y, mo, d }, tz);
      if (until && start > until) break;
      if (start >= to) break;
      n++;
      const iso = start.toISOString();
      if (exdates.has(iso) || overridden.has(`${uid}|${iso}`)) continue;
      push(make(start));
    }
  }
  return out.sort((a, b) => a.start.getTime() - b.start.getTime());
}

// ---------------------------------------------------------------------------
// JSON (an API's response, a webhook body, an MCP tool's result, an uploaded export)
// ---------------------------------------------------------------------------

/** Which fields to read. Paths are dotted ("data.items"); each has a sensible default. */
export type Mapping = { items?: string; start?: string; end?: string; title?: string; id?: string };

const START_FIELDS = ["start", "starts_at", "start_time", "startTime", "begin", "at", "time", "timestamp", "date", "created_at"];
const END_FIELDS = ["end", "ends_at", "end_time", "endTime", "finish", "until"];
const TITLE_FIELDS = ["title", "name", "summary", "subject", "label"];
const ID_FIELDS = ["id", "uid", "uuid", "key"];

function path(obj: unknown, p: string | undefined): unknown {
  if (!p) return obj;
  let cur: unknown = obj;
  for (const k of p.split(".")) { if (cur && typeof cur === "object") cur = (cur as Record<string, unknown>)[k]; else return undefined; }
  return cur;
}

function firstOf(o: Record<string, unknown>, names: string[]): unknown {
  for (const n of names) if (o[n] !== undefined && o[n] !== null && o[n] !== "") return o[n];
  return undefined;
}

export function toDate(v: unknown): Date | null {
  if (typeof v === "number" && Number.isFinite(v)) return new Date(v < 1e12 ? v * 1000 : v); // seconds or ms
  if (typeof v !== "string" || v.length > 64) return null;
  if (/^\d{9,13}$/.test(v)) return toDate(Number(v));
  const t = Date.parse(v);
  return Number.isNaN(t) ? null : new Date(t);
}

const mappingValid = (m: Mapping) => Object.values(m).every((v) => v === undefined || (typeof v === "string" && /^[A-Za-z0-9_.-]{1,80}$/.test(v)));
export const cleanMapping = (m: unknown): Mapping => {
  if (!m || typeof m !== "object") return {};
  const { items, start, end, title, id } = m as Mapping;
  const out = { items, start, end, title, id };
  return mappingValid(out) ? out : {};
};

/** Times and titles out of any JSON: an array, or an array at mapping.items, or one object. */
export function pickItems(body: unknown, mapping: Mapping = {}, prefix = ""): Happening[] {
  let list = path(body, mapping.items);
  if (!mapping.items && list && !Array.isArray(list) && typeof list === "object") {
    const o = list as Record<string, unknown>;
    list = ["items", "events", "data", "results", "entries"].map((k) => o[k]).find(Array.isArray) ?? [o];
  }
  if (!Array.isArray(list)) return [];
  const out: Happening[] = [];
  for (const raw of list.slice(0, MAX_ITEMS)) {
    if (!raw || typeof raw !== "object") continue;
    const o = raw as Record<string, unknown>;
    const start = toDate(mapping.start ? path(o, mapping.start) : firstOf(o, START_FIELDS));
    if (!start) continue;
    const end = toDate(mapping.end ? path(o, mapping.end) : firstOf(o, END_FIELDS));
    const t = mapping.title ? path(o, mapping.title) : firstOf(o, TITLE_FIELDS);
    const id = mapping.id ? path(o, mapping.id) : firstOf(o, ID_FIELDS);
    out.push({
      key: `${prefix}${typeof id === "string" || typeof id === "number" ? id : start.toISOString()}`,
      start, end: end && end >= start ? end : null,
      title: typeof t === "string" ? t.trim().slice(0, 200) || null : null,
    });
  }
  return out;
}

// ---------------------------------------------------------------------------
// CSV (an exported spreadsheet): a header row naming start, end and title columns.
// ---------------------------------------------------------------------------

export function parseCsv(text: string): string[][] {
  const rows: string[][] = [];
  let row: string[] = [], cell = "", q = false;
  for (let i = 0; i < text.length; i++) {
    const c = text[i];
    if (q) {
      if (c === '"' && text[i + 1] === '"') { cell += '"'; i++; } else if (c === '"') q = false; else cell += c;
    } else if (c === '"') q = true;
    else if (c === ",") { row.push(cell); cell = ""; }
    else if (c === "\n" || c === "\r") { if (c === "\r" && text[i + 1] === "\n") i++; row.push(cell); rows.push(row); row = []; cell = ""; }
    else cell += c;
    if (rows.length > MAX_ITEMS + 1) break;
  }
  if (cell || row.length) { row.push(cell); rows.push(row); }
  return rows.filter((r) => r.some((c) => c.trim()));
}

export function csvItems(text: string): Happening[] {
  const [head, ...rows] = parseCsv(text);
  if (!head) return [];
  const names = head.map((h) => h.trim().toLowerCase().replace(/[\s-]+/g, "_"));
  const objs = rows.map((r) => Object.fromEntries(names.map((n, i) => [n, (r[i] ?? "").trim()])));
  // A date column with separate start and end time columns, as many timetable exports have.
  for (const o of objs) {
    if (o.date && o.start_time && !o.start) o.start = `${o.date}T${o.start_time}`;
    if (o.date && o.end_time && !o.end) o.end = `${o.date}T${o.end_time}`;
  }
  return pickItems(objs, {}, "csv:");
}

// ---------------------------------------------------------------------------
// MCP (Streamable HTTP transport): initialise, then call one tool the user named.
// ---------------------------------------------------------------------------

function rpcResult(res: { type: string; text: string }, id: number): unknown {
  const messages: unknown[] = [];
  if (res.type.includes("text/event-stream")) {
    for (const block of res.text.split(/\n\n/)) {
      const data = block.split("\n").filter((l) => l.startsWith("data:")).map((l) => l.slice(5).trim()).join("\n");
      if (data) try { messages.push(JSON.parse(data)); } catch { /* skip a partial event */ }
    }
  } else {
    try { const j = JSON.parse(res.text); messages.push(...(Array.isArray(j) ? j : [j])); } catch { /* fall through */ }
  }
  const m = messages.find((x) => (x as { id?: number })?.id === id) as { result?: unknown; error?: { message?: string } } | undefined;
  if (!m) throw new ConnectorError("The MCP server did not answer");
  if (m.error) throw new ConnectorError(`The MCP server refused: ${String(m.error.message ?? "error").slice(0, 120)}`);
  return m.result;
}

/** Calls one MCP tool and returns its structured result, or its text parsed as JSON. */
export async function mcpCall(endpoint: string, token: string | null, tool: string, args: Record<string, unknown> = {}): Promise<unknown> {
  const base: Record<string, string> = {
    "content-type": "application/json", accept: "application/json, text/event-stream",
    ...(token ? { authorization: `Bearer ${token}` } : {}),
  };
  const post = (body: unknown, extra: Record<string, string> = {}) =>
    safeFetch(endpoint, { method: "POST", headers: { ...base, ...extra }, body: JSON.stringify(body) });

  const init = await post({ jsonrpc: "2.0", id: 1, method: "initialize", params: {
    protocolVersion: "2025-06-18", capabilities: {}, clientInfo: { name: "planner-connector", version: "1.0" },
  } });
  if (init.status >= 400) throw new ConnectorError(`The MCP server answered ${init.status}`);
  const initResult = rpcResult(init, 1) as { protocolVersion?: string };
  const session: Record<string, string> = {};
  const sid = init.headers.get("mcp-session-id");
  if (sid) session["mcp-session-id"] = sid;
  if (initResult?.protocolVersion) session["mcp-protocol-version"] = initResult.protocolVersion;
  await post({ jsonrpc: "2.0", method: "notifications/initialized" }, session);

  const call = await post({ jsonrpc: "2.0", id: 2, method: "tools/call", params: { name: tool, arguments: args } }, session);
  if (call.status >= 400) throw new ConnectorError(`The MCP server answered ${call.status}`);
  const result = rpcResult(call, 2) as { structuredContent?: unknown; content?: { type: string; text?: string }[]; isError?: boolean };
  if (result?.isError) throw new ConnectorError("The MCP tool reported an error");
  if (result?.structuredContent !== undefined) return result.structuredContent;
  const text = (result?.content ?? []).filter((c) => c.type === "text").map((c) => c.text ?? "").join("\n");
  try { return JSON.parse(text); } catch { throw new ConnectorError("The MCP tool did not return JSON"); }
}

// ---------------------------------------------------------------------------
// Saving
// ---------------------------------------------------------------------------

export const categoryOf = (provider: string, kind?: string) =>
  provider === "ics_feed" || (provider === "import" && kind === "ics") ? "calendar" : `connector_${provider}`;

/** A stable uuid for (account, key), so pulling twice never stores a happening twice. */
export async function stableId(account: string, key: string): Promise<string> {
  const h = new Uint8Array(await crypto.subtle.digest("SHA-256", new TextEncoder().encode(`${account}|${key}`))).slice(0, 16);
  h[6] = (h[6] & 0x0f) | 0x50; h[8] = (h[8] & 0x3f) | 0x80;
  const x = Array.from(h, (b) => b.toString(16).padStart(2, "0")).join("");
  return `${x.slice(0, 8)}-${x.slice(8, 12)}-${x.slice(12, 16)}-${x.slice(16, 20)}-${x.slice(20)}`;
}

export async function sha256Hex(s: string): Promise<string> {
  return Array.from(new Uint8Array(await crypto.subtle.digest("SHA-256", new TextEncoder().encode(s))), (b) => b.toString(16).padStart(2, "0")).join("");
}

/** Compares two equal-length hex strings without leaking where they differ. */
export function sameHex(a: string, b: string): boolean {
  if (a.length !== b.length) return false;
  let diff = 0;
  for (let i = 0; i < a.length; i++) diff |= a.charCodeAt(i) ^ b.charCodeAt(i);
  return diff === 0;
}

type Account = { id: string; user_id: string; provider: string; config: Record<string, unknown> };

/**
 * Saves what a connector brought. Calendars replace the account's events from the window start
 * on; other connectors add events (duplicates are ignored by their stable ids). The database's
 * consent triggers still refuse anything whose category is off.
 */
export async function save(db: SupabaseClient, acc: Account, items: Happening[], windowStart?: Date): Promise<number> {
  const category = categoryOf(acc.provider, acc.config?.kind as string | undefined);
  if (category === "calendar") {
    const rows = items.map((h) => ({
      user_id: acc.user_id, account_id: acc.id, external_id: h.key.slice(0, 300), title: h.title,
      starts_at: h.start.toISOString(), ends_at: (h.end ?? h.start).toISOString(), all_day: Boolean(h.allDay),
      location: h.location ?? null, busy: h.busy ?? true,
    }));
    let del = db.from("calendar_events").delete().eq("account_id", acc.id);
    if (windowStart) del = del.gte("starts_at", windowStart.toISOString());
    const d = await del;
    if (d.error) throw new ConnectorError(d.error.message);
    for (let i = 0; i < rows.length; i += 500) {
      const { error } = await db.from("calendar_events").upsert(rows.slice(i, i + 500), { onConflict: "user_id,account_id,external_id" });
      if (error) throw new ConnectorError(error.message.includes("consent") ? "Calendar recording is off" : error.message);
    }
    return rows.length;
  }
  const rows = await Promise.all(items.map(async (h) => ({
    user_id: acc.user_id, ts: h.start.toISOString(), type: "connector", category, app: acc.provider,
    title: h.title, payload: h.end ? { end: h.end.toISOString() } : {},
    connector_account_id: acc.id, client_event_id: await stableId(acc.id, h.key),
  })));
  for (let i = 0; i < rows.length; i += 500) {
    const { error } = await db.from("events").upsert(rows.slice(i, i + 500), { onConflict: "user_id,client_event_id", ignoreDuplicates: true });
    if (error) throw new ConnectorError(error.message.includes("consent") ? "Recording for this connection is off" : error.message);
  }
  return rows.length;
}

/** Pulls one account that fetches (feed, JSON endpoint, MCP tool) and saves the result. */
export async function pull(db: SupabaseClient, acc: Account, timezone: string): Promise<number> {
  const { data: tok } = await db.from("connector_tokens").select("endpoint,secret").eq("account_id", acc.id).maybeSingle();
  if (!tok?.endpoint) throw new ConnectorError("This connection has no address");
  const from = new Date(Date.now() - 86400000), to = new Date(Date.now() + 14 * 86400000);
  let items: Happening[];
  if (acc.provider === "ics_feed") {
    const res = await safeFetch(tok.endpoint, { headers: { accept: "text/calendar, text/plain" } });
    if (res.status >= 400) throw new ConnectorError(`The feed answered ${res.status}`);
    if (!/BEGIN:VCALENDAR/i.test(res.text.slice(0, 2000))) throw new ConnectorError("That address is not a calendar feed");
    items = parseIcs(res.text, from, to, timezone);
  } else if (acc.provider === "json_api") {
    const res = await safeFetch(tok.endpoint, { headers: { accept: "application/json", ...(tok.secret ? { authorization: `Bearer ${tok.secret}` } : {}) } });
    if (res.status >= 400) throw new ConnectorError(`The service answered ${res.status}`);
    let body: unknown;
    try { body = JSON.parse(res.text); } catch { throw new ConnectorError("The service did not return JSON"); }
    items = pickItems(body, cleanMapping(acc.config?.mapping));
  } else if (acc.provider === "mcp") {
    const tool = String(acc.config?.tool ?? "");
    if (!/^[A-Za-z0-9_.-]{1,64}$/.test(tool)) throw new ConnectorError("No tool named");
    const args = acc.config?.args && typeof acc.config.args === "object" ? acc.config.args as Record<string, unknown> : {};
    items = pickItems(await mcpCall(tok.endpoint, tok.secret ?? null, tool, args), cleanMapping(acc.config?.mapping));
  } else {
    throw new ConnectorError("This connection is not pulled");
  }
  const n = await save(db, acc, items, acc.provider === "ics_feed" ? from : undefined);
  await db.from("connector_accounts").update({ last_sync: new Date().toISOString(), status: "linked", last_error: null }).eq("id", acc.id);
  return n;
}
