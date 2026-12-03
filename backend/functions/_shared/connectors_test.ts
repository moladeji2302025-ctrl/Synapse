// Run: deno test backend/functions/_shared/connectors_test.ts
import { assert, assertEquals } from "jsr:@std/assert@1";
import { csvItems, parseIcs, pickItems, privateAddress, safeUrl, sameHex, stableId, wallToUtc } from "./connectors.ts";

const NL = String.fromCharCode(13, 10);
const ics = (...lines: string[]) => ["BEGIN:VCALENDAR", "VERSION:2.0", ...lines, "END:VCALENDAR"].join(NL);
const from = new Date("2027-03-01T00:00:00Z"), to = new Date("2027-04-01T00:00:00Z");

Deno.test("private and local addresses are refused", () => {
  for (const ip of ["127.0.0.1", "10.2.3.4", "172.20.0.1", "192.168.1.1", "169.254.169.254", "100.64.0.1", "0.0.0.0", "::1", "fd00::1", "fe80::1", "::ffff:10.0.0.1"]) {
    assert(privateAddress(ip), ip);
  }
  for (const ip of ["8.8.8.8", "1.1.1.1", "2606:4700::1111"]) assert(!privateAddress(ip), ip);
});

Deno.test("only public https addresses pass", () => {
  assertEquals(safeUrl("webcal://calendar.example.edu/feed.ics")?.protocol, "https:");
  assert(safeUrl("https://api.example.com/v1/items?x=1"));
  for (const bad of [
    "http://example.com", "https://localhost/x", "https://127.0.0.1/", "https://[::1]/", "https://169.254.169.254/latest",
    "https://intranet/", "https://printer.local/", "https://user:pw@example.com/", "https://example.com:8080/", "file:///etc/passwd",
    "https://10.0.0.5/", "ftp://example.com",
  ]) assertEquals(safeUrl(bad), null, bad);
});

Deno.test("a weekly class with a time zone repeats across the DST change", () => {
  const text = ics(
    "BEGIN:VEVENT", "UID:cs101", "SUMMARY:CSC 401 Lecture", "LOCATION:Hall B",
    "DTSTART;TZID=Europe/London:20270322T090000", "DTEND;TZID=Europe/London:20270322T110000",
    "RRULE:FREQ=WEEKLY;BYDAY=MO,WE;COUNT=4", "END:VEVENT",
  );
  const got = parseIcs(text, from, to);
  assertEquals(got.map((h) => h.start.toISOString()), [
    "2027-03-22T09:00:00.000Z", "2027-03-24T09:00:00.000Z",   // GMT
    "2027-03-29T08:00:00.000Z", "2027-03-31T08:00:00.000Z",   // BST from 28 March
  ]);
  assertEquals(got[0].title, "CSC 401 Lecture");
  assertEquals(got[0].location, "Hall B");
  assertEquals(got[0].end!.getTime() - got[0].start.getTime(), 2 * 3600_000);
});

Deno.test("EXDATE, RECURRENCE-ID and cancelled events", () => {
  const text = ics(
    "BEGIN:VEVENT", "UID:lab", "SUMMARY:Lab", "DTSTART:20270301T130000Z", "DURATION:PT1H30M",
    "RRULE:FREQ=DAILY;UNTIL=20270305T235959Z", "EXDATE:20270302T130000Z", "END:VEVENT",
    "BEGIN:VEVENT", "UID:lab", "RECURRENCE-ID:20270303T130000Z", "SUMMARY:Lab (moved)", "DTSTART:20270303T150000Z", "DTEND:20270303T163000Z", "END:VEVENT",
    "BEGIN:VEVENT", "UID:gone", "SUMMARY:Cancelled", "STATUS:CANCELLED", "DTSTART:20270304T100000Z", "END:VEVENT",
  );
  const got = parseIcs(text, from, to);
  assertEquals(got.map((h) => `${h.start.toISOString().slice(5, 16)} ${h.title}`), [
    "03-01T13:00 Lab", "03-03T15:00 Lab (moved)", "03-04T13:00 Lab", "03-05T13:00 Lab",
  ]);
});

Deno.test("all-day, folded lines, escapes, floating times in the user's zone, the window", () => {
  const text = ics(
    "BEGIN:VEVENT", "UID:a", "SUMMARY:Reading week\\, no classes", "DTSTART;VALUE=DATE:20270310", "TRANSP:TRANSPARENT", "END:VEVENT",
    "BEGIN:VEVENT", "UID:b", "SUMMARY:A very long", " title folded", "DTSTART:20270311T080000", "DTEND:20270311T090000", "END:VEVENT",
    "BEGIN:VEVENT", "UID:c", "SUMMARY:Outside", "DTSTART:20270510T080000Z", "END:VEVENT",
  );
  const got = parseIcs(text, from, to, "Africa/Lagos");
  assertEquals(got.length, 2);
  assertEquals(got[0].title, "Reading week, no classes");
  assert(got[0].allDay && got[0].busy === false);
  assertEquals(got[0].end!.getTime() - got[0].start.getTime(), 86400000);
  assertEquals(got[1].title, "A very longtitle folded");
  assertEquals(got[1].start.toISOString(), "2027-03-11T07:00:00.000Z"); // Lagos is UTC+1
});

Deno.test("wall time to instant", () => {
  assertEquals(wallToUtc(2027, 7, 1, 12, 0, 0, "America/New_York").toISOString(), "2027-07-01T16:00:00.000Z");
  assertEquals(wallToUtc(2027, 1, 1, 12, 0, 0, "UTC").toISOString(), "2027-01-01T12:00:00.000Z");
});

Deno.test("JSON items: defaults, nested lists, explicit mapping, seconds", () => {
  const a = pickItems({ data: [{ id: 7, name: "Standup", start: "2027-03-01T09:00:00Z", end: "2027-03-01T09:15:00Z", notes: "secret notes" }] });
  assertEquals(a.length, 1);
  assertEquals(a[0].key, "7");
  assertEquals(a[0].title, "Standup");
  assert(!("notes" in a[0]));
  const b = pickItems({ result: { rows: [{ when: 1806310800, what: "Gym" }] } }, { items: "result.rows", start: "when", title: "what" });
  assertEquals(b[0].start.toISOString(), "2027-03-29T09:00:00.000Z");
  assertEquals(pickItems({ title: "One thing", at: "2027-03-02T10:00:00Z" }).length, 1);
  assertEquals(pickItems([{ title: "No time" }]).length, 0);
});

Deno.test("CSV with quoted cells and a date plus time columns", () => {
  const got = csvItems(["Title,Date,Start Time,End Time", '"Group work, room 3",2027-03-02,14:00,15:30', "Empty,,,"].join(NL));
  assertEquals(got.length, 1);
  assertEquals(got[0].title, "Group work, room 3");
  assert(got[0].end && got[0].end > got[0].start);
});

Deno.test("stable ids and constant-time compare", async () => {
  assertEquals(await stableId("acc", "k"), await stableId("acc", "k"));
  assert((await stableId("acc", "k")) !== (await stableId("acc", "k2")));
  assert(/^[0-9a-f]{8}-[0-9a-f]{4}-5[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/.test(await stableId("a", "b")));
  assert(sameHex("abcd", "abcd"));
  assert(!sameHex("abcd", "abce"));
  assert(!sameHex("abcd", "abc"));
});
