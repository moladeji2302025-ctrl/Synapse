# Synapse — Project Context (read this first)

This file is the single source of truth for the whole project, so any new session can pick up
exactly where we left off. Last updated: 2026-11-24.

> How to resume in a new session: open the session with the working directory set to
> `C:\Users\mofej\Projects\Synapse`. `CLAUDE.md` loads automatically and points here. Read this file,
> then `docs/ARCHITECTURE.md` and the newest files under `docs/dissertation/`, and continue
> from **Current status** below.

---

## 1. What this is
A final-year university project: a cross-device AI that signs users in, records what they do
across **Android, PC and web** (with consent), syncs it into one per-user store, and learns a
close-to-precise model of their routine and structure. It is **not** a fixed daily timetable
or a set of preset commands — every stored fact references others (a graph), so plans adapt to
day-of-week, time-of-day, month and context, and it reasons across its own data so it "appears
to think." It also acts as a friendly guide during the user's workflow.

**Title (owner, 2026-11-25):** "Design and Implementation of an AI-Powered Cross-Device Routine
Learning, Daily Planning and Task Automation System for Executive Function Support in University
Students". Concept: automated cognitive offloading. Executive function (planning, timekeeping,
remembering intentions) is weakened by everyday factors and by health conditions from mild to
severe (anxiety, depression, ADHD, autism, illness); participants are ordinary students, no
diagnosis; it supports and never diagnoses or treats. An ADHD-only framing was tried and dropped
as too clinical to defend. Evidence: `docs/dissertation/Literature_Review.md`.
Requirements survey: `docs/dissertation/requirements/`. Submitted documents never say "Synapse". The owner's full design is in §8d: Synapse
is a **Windows PC + Android** system that learns routines, drafts a detailed daily plan, and
**automates tasks on all connected devices** — it is never Android-only and never suggest-only.

Assessed: the **working app**, the **written dissertation**, and a **live demo**.

## 2. Fixed decisions
- **Stack:** Kotlin + Jetpack Compose (Android), React + Vite (web), a Windows PC agent (core,
  no longer phase 2; recorded as Electron + Node on 2026-10-26, C# on .NET suggested on
  2026-11-24 for direct Windows API access — owner to confirm, see §10), **Supabase** (Postgres + Auth + Realtime + RLS + Edge Functions) for the backend.
  An online LLM for the guide, called server-side — the owner prefers a **free** model, so the
  provider is still open (see §10); `pgvector` for retrieval.
- **First milestone:** proposal defense on **2026-11-30** (panel: Mrs Teressa, Mr Dami). Needed there:
  the **proposal document + a small working prototype**. The owner has the proposal document
  covered (2026-11-04); sessions build the system.
- **The face:** the system has an animated 2D face — a quiet outline with line eyes and a mouth — with a mood for
  each thing it is doing and random "keep-alive" flourishes so it is never still. Source in
  `web/src/face/`; preview `web/face-demo.html` (`?all` shows every mood, `?strip=hop` a pose
  sheet). Owner's standing rules for it: **always animated**, even at idle; **every movement
  follows the principles of animation** (squash and stretch, anticipation, slow in/out, arcs,
  follow-through, secondary action, timing, exaggeration, staging, pose to pose); colour kept
  restrained — one palette per mood, not a rainbow everywhere.
- **Name:** working title "Synapse" — not final, confirm with the owner.

## 3. Hard scope boundary (never crossed, every account including admin)
- Consent-based collection only; an onboarding phase sets per-category toggles.
- **PINs, passwords and card/CVV are never recorded** anywhere. On Android, skip password
  fields (`isPassword`) and the lock screen.
- **No hidden / "jailbreak" / covert capture mode exists.** The admin account runs the same
  build and same code path as everyone; it only records the admin's *own* devices at the
  breadth the admin enabled, for the live showcase of depth on the admin's own data.
- **Location rule:** everything lives under `C:\Users\mofej\Projects\Synapse` with its own git repo.
  Never write into, read from, or import `C:\Users\mofej\Hope`. Hope's data, keys and the
  cloned Imogen voice are never used here.

## 4. The concept — a "mind" in four layers
1. **Episodic memory — events:** every consented action as `{user, device, ts, type, app,
   title, payload, context}`.
2. **Semantic memory — the referential graph:** nodes (apps, people, places, files, topics,
   tasks, time-buckets) linked by weighted edges (co-occurs / follows / in-context). Weights
   update Hebbian-style with time decay. This is what makes operations reference one another.
3. **Procedural memory — rhythms:** mined periodic + sequential patterns, conditioned on
   context, each with confidence + support.
4. **Executive — planner + guide:** the planner rebuilds each day's schedule from the rhythms
   whose context matches *that* day; the guide (LLM) answers and nudges from the retrieved
   subgraph + events.

## 5. Architecture (summary)
Clients post consented events to Supabase; **RLS isolates each user's rows**; an offline queue
on each client flushes when online. Scheduled jobs (`pg_cron` + a small worker) update the
graph, mine rhythms and generate plans. The guide is a server-side Edge Function calling Claude
(key stays server-side). Full detail in `docs/ARCHITECTURE.md`; schema in
`docs/DATA_MODEL.md` and `backend/migrations/0001_init.sql`.

## 6. Learning (summary)
- **Graph update:** strengthen co-occurrence edges among entities active in a short window
  (EMA weight), decay periodically.
- **Rhythm mining:** periodic (bucket by weekday/hour/month, support + consistency →
  confidence), sequential (n-gram / PrefixSpan → "A then B within T"), contextual (condition on
  weekday / time-of-day / month / place).
- **Planner:** pick rhythms matching the target date's context, resolve conflicts by confidence
  and fixed calendar events, emit an ordered time-blocked schedule (recomputed daily).
- **Suggest → accept/dismiss → settle** loop; a repeatedly-kept rhythm settles and auto-applies.

## 7. Repo layout
`android/` · `web/` · `pc/` (phase 2) · `backend/` (migrations + edge functions) · `docs/`
(living docs + `dissertation/` + `diagrams/`). Root: `README.md`, `CLAUDE.md`, `.gitignore`.

## 8. Milestones to defense (~4 weeks)
- **Week 1:** repo + Supabase schema/auth/RLS; proposal chapters 1–3 drafts; architecture + ER
  + use-case diagrams.
- **Week 2:** Android collector (UsageStats + consented accessibility) posting events; consent
  onboarding screen; web sign-in + dashboard skeleton; design chapter + sequence/graph diagrams.
- **Week 3:** rhythm miner (periodic + simple sequence) with one visible detected rhythm on the
  dashboard; guide-chat PoC; methodology + partial implementation chapter.
- **Week 4:** polish demo, evaluation plan, finalize the proposal document, bring living docs
  current, rehearse.

## 8a. Daily briefs — morning brief and end-of-day report (requested 2026-11-13)
Synapse gives each user two daily pages, built only from their own consented data:
- **Morning brief** — a calm 30-second view of the day ahead: the day drawn as terrain (busy
  routine stretches as rises, open time as flat water), a one-line headline, the day split into
  three parts with a sentence each, then "worth knowing" (suggestions waiting, a routine that
  usually happens today) and "already sorted" (routines that settled, suggestions kept). Built
  from the day's plan (rhythms matching today's weekday, month and context) and pending
  suggestions. Modelled on the owner's own morning-brief style.
- **End-of-day report** — how the day actually went against the plan: routines kept and
  missed, time by app category, new patterns noticed, suggestions accepted or dismissed, and a
  first look at tomorrow. Observes and hands over — never scolds, never pads.
- Both are consent-gated (they only use categories the user enabled), shown on the web
  dashboard and as an Android notification that opens the page, and the face greets in the
  morning and settles at night. Neither sends anything outside the app.

## 8c. Connectors — connect to anything, on the user's consent (requested 2026-11-13)
Owner's decision: **Synapse can connect to anything at all, as long as the user consents to that
connection.** Like Claude's connectors, but open-ended, so routines are learned from every part
of the day the user chooses to share — calendar, email, chat, notes and tasks, music, health and
movement, files, smart-home devices, and any other service.
- **Open-ended by design, through four routes** so no service is out of reach:
  1. **Model Context Protocol (MCP):** Synapse is an MCP client, so any service with an MCP
     server connects without custom code.
  2. **Generic OAuth/API adapter:** any service with a sign-in and an API (Google, Microsoft,
     Slack, Notion, Spotify...) is added by a small adapter that pulls on a schedule.
  3. **Webhooks and feeds:** services that push events (webhooks, calendar ICS feeds, RSS) post
     into a per-user Synapse endpoint.
  4. **Data-export import:** services with no API are covered by importing the user's own data
     export (e.g. Google Takeout, platform "download your data" archives).
  Every route turns what it reads into ordinary Synapse events and graph entities.
- **Same rules as everything else (`CLAUDE.md`):** each connector is its own consent category,
  off until the user links it; read-only scopes; take the least data that shows a routine —
  times and categories (an event at 9:00 titled "Lecture"), not email bodies or message text;
  passwords and payment details never read; disconnecting stops collection and offers to delete
  that connector's data; access tokens stored server-side only.
- **Feasibility notes:** Google's sensitive scopes (Gmail, some Calendar) need app verification
  for public release, but an app in testing mode works for up to 100 named test users — enough
  for the student study. In the report, the framework itself is the deliverable: scope names the
  four connection routes and the connectors actually demonstrated (Google Calendar first, as it
  carries the most routine signal), so the claim stays defensible.

## 8d. The full design — owner's vision (stated 2026-11-24)
Synapse learns the tasks a user does and is likely to do, plans their day, and automates those
tasks across every connected device.
- **Devices:** Windows PC agent + Android app, joined through Supabase (Realtime carries triggers
  between devices: phone arrives at the library → PC opens study apps). Web dashboard for routines,
  automation settings, logs, export and delete. Browser extension optional (the PC agent already
  sees window titles). macOS, Linux and iOS are out.
- **Logs everything, passively too**, into one timeline per user, each category behind its own
  consent toggle and with visible logging (Android persistent notification, PC tray icon).
  Android: app use and recents, screen on/off and unlocks, start-up and shut-down, charging and
  battery, notifications (metadata by default; text a separate opt-in; one-time codes never
  stored), location, Wi-Fi/Bluetooth/headphones, movement (still/walking/vehicle), media, alarms,
  installed apps, call/SMS metadata. Windows: active app and window title, start-up/shut-down/
  sleep/wake/lock, idle vs active (presence only, never keys), battery, networks and devices,
  running/installed programs, files opened and folder structure (names only), media, mic/camera
  in use. Never: typing, clipboard, passwords. Raw events stay on the device; sessions and
  summaries upload (Supabase free tier is 500 MB).
- **Location:** phone location, sampled on movement, clustered into labelled places (DBSCAN); web
  and PC events take their place from the phone at the same timestamp. **IP-based location is
  not used** — too coarse to tell one building from another.
- **Routines** are day-specific (weekday × hour × place; also weekday/weekend, daily, monthly), with
  recency weighting, and can also be **extracted from documents the user provides** (a timetable,
  by an online AI model, then reviewed by the user).
- **Existing systems first:** calendars (Android calendar store reads every synced calendar),
  holidays, timetable imports, task lists, the next alarm. Explicit entries override learned
  routines for that day (certain beats probable).
- **Daily plan:** activities → sub-activities → tasks with times, built from routines (times come
  from data, never invented by the language model), fixed events placed first, replanned during
  the day when the user runs late or skips something.
- **Conditions are the trigger, time is the expectation.** Event–condition–action rules; dependent
  tasks wait for their preconditions (dependency graph, ordered by topological sort; dependencies
  learned by sequence mining). If a precondition never happens, dependants expire or move and the
  user is told. Late for the library → Library mode waits until arrival.
- **Automation levels per task:** suggest / ask first / always automate. Voice (on-device
  text-to-speech) and notification before anything that interrupts, unless set to always. Every
  action logged. Never payments or passwords.
- **Actions — core layer (official APIs):** scheduled SMS and email, calls the app dials, Google
  Calendar meetings with Meet links, modes (Do Not Disturb, ringer, brightness, notification
  hiding, app launch; on Windows also Wi-Fi/Bluetooth/volume), geofence triggers, detailed
  **alarm labels** from the plan (Synapse's own adaptive alarms; optional copy to the Clock app).
  **Extended layer (UI automation, more fragile):** WhatsApp/Telegram scheduled messages and
  multi-step tasks in other apps through Android's accessibility service and Windows UI
  Automation; Android quick-settings toggles. Core guarantees every objective; extended is extra.
- **Learn online, act offline:** mining, document extraction, plan wording and sync run online;
  triggers, modes, alarms, voice, SMS/calls and replanning run on each device from cached rules
  and tomorrow's plan. Cross-device triggers need the network.
- **Evaluation adds:** prediction and plan accuracy (start-time and duration error, coverage,
  week-by-week improvement), automation acceptance/cancel/undo by level, false triggers and trigger
  delay, cross-device delay, document-extraction accuracy, offline firing, with-vs-without passive
  signals and calendar data.
- Chapter plan, sources and the defense notes: `docs/dissertation/ROADMAP.md` (+ PDF).

## 8b. Later phase — the screen companion (after the core system works)
Requested by the owner on 2026-11-04. Synapse becomes an assistant that works alongside the
user, literally on their screen with them:
1. **Watches the screen** while the user has it switched on, and works out what they are doing
   (which app, which task, how far along).
2. **Suggests how to do it** — next steps, shortcuts, a better way.
3. **Pulls resources** on that task from the internet (docs, tutorials, answers) and shows them
   beside the work.
4. **Automates the task when asked** — it performs the steps itself on request.
5. Runs on an **online AI model, most probably a free one** (with vision, to read the screen).

How it stays inside the standing rules (`CLAUDE.md`):
- Screen watching is its own consent category, off until the user turns it on, and visible
  while running — the face shows it is looking; the **Private** mood means nothing is captured.
- Password, PIN and card fields, the lock screen and banking/money apps are never captured or
  sent (mirror Hope's `ActionRules.skip`). Frames are read and dropped, not stored, unless the
  user chooses otherwise.
- Automation follows the per-task levels in §8d (suggest, ask first, always automate), announces
  itself before interrupting unless set to always, never pays or types credentials, and the user
  can stop it at once.
- Free model tiers often let the provider keep or train on inputs — check each provider's terms,
  prefer sending extracted text (OCR / accessibility tree) over raw screenshots, and tell the
  user plainly where their screen data goes.

Likely shape: the PC agent (Electron) captures and reads the screen on the device, a server-side
function calls the model, and the face is the companion's presence on screen.

## 9. Current status (update this section every working session)
**2026-10-26 — scaffolding started (Week 1).** Created in `C:\Users\mofej\Synapse`:
- `README.md`, `CLAUDE.md` (standing rules), `.gitignore`
- `backend/migrations/0001_init.sql` — full initial schema with RLS and pgvector
- `docs/PROJECT_CONTEXT.md` (this file)
- `docs/HOPE_REFERENCE.md` — Hope patterns to borrow and re-implement (consent-gated recording,
  routine suggest/keep/settle, offline queue, encrypted storage, living-docs style), with the
  rule that Hope's private data, keys and the Imogen voice never come across.

**2026-11-04 — the face.** Built `web/src/face/` (`face.js` engine: WebGL orb + 2D-canvas eyes;
`moods.js`: 11 moods — idle, greeting, listening, thinking, speaking, happy, suggesting,
concerned, syncing, sleeping, private — and 11 keep-alive flourishes) and `web/face-demo.html`.
Inspired by the owner's reference clips; drawn from scratch in code, nothing copied from them.
Owner feedback applied: Happy toned down (warm gold, not rainbow); always animated, with
several keep-alives; motion rebuilt on the principles of animation — values ride damped
springs, the orb squashes and stretches about its base, the eyes trail the body, keep-alives
are keyframed poses on a Catmull-Rom curve, and each mood opens with an entrance action.
Screen-companion phase recorded in §8b.

**2026-11-06 — sources.** `docs/dissertation/sources.md`: 29 peer-reviewed sources (the owner
requires peer-reviewed references only — no preprints, no student-edited law reviews), each
DOI checked against Crossref/OpenAlex. Google Scholar blocks automated search, so each entry
carries a Scholar link instead.

**2026-11-13 — report requirements.** The lecturer requires at least 70 citations (Ch. 1 ≥ 15,
Ch. 2–4 ≥ 45–50, Ch. 5 ≥ 10); `sources.md` now holds 85, tagged by chapter (Ch. 1: 19,
Ch. 2–4: 73, Ch. 5: 14). The department's structure and formatting rules are in
`docs/dissertation/README.md` — follow them for every chapter. Working title chosen by the
owner: "Design and Implementation of an Adaptive Routine Learning System Using Smartphone and
Web Activity Data" (Nigerian format, case study of students to confirm).

**2026-11-13 — FYP meeting rules and recent sources.** All meeting rules are merged into
`docs/dissertation/README.md` (8–9-line paragraphs, ≤25-word sentences, sources from the last
5–10 years, no definitions in Chapter 1, panel focus areas). `sources.md` now holds 133 sources;
the 78 from 2016 on meet every chapter minimum by themselves. Open with the lecturer: "APA 8"
in the notes (APA 7 is the latest edition known here), and whether foundational older works
are allowed.

**2026-11-24 — retitle and full design.** The owner retitled the project "Design and
Implementation of an AI-Powered Cross-Device Routine Learning, Daily Planning and Task Automation
System" and set out the full design (§8d). `CLAUDE.md` rule 5 rewritten to the owner's automation
model (the old "confirmed per suggestion" rule was an earlier session's, not the owner's).
Studied two real Covenant University FYP reports (2024 CIS, 2026 EEE) for layout and pitfalls.
`docs/dissertation/ROADMAP.md` + `Synapse_Chapter_Roadmap.pdf`: a section-by-section plan for
Chapters 1–3 that the owner writes themselves; new task-automation, location, planning and
extraction sources added to `sources.md` and `build/refs.cjs`, each DOI checked on Crossref.
The existing chapter drafts still carry the old title until the owner rewrites them.

**2026-11-25 — executive function focus** (after a brief ADHD-only framing). Retitled for university students with ADHD. Literature review
(`Literature_Review.md` + PDF) covering ADHD (25 new Crossref-verified, CRAAP-tested sources) and
every part of the system's functionality (91 sources), with synthesis and CRAAP tables and strays
removed (LayoutLMv3 dropped). Requirements-elicitation survey drafted (never names ADHD; pairs
with the official ASRS-5). Roadmap and PDFs updated; the name "Synapse" removed from dissertation
documents and file names. Ethics approval needed (health-related data under the NDPA).

**2026-11-26 — the split.** The FYP verifier scored the full-scope project 5.4/10 (too big for one year, title 22 words, only 39.8% of references from 2021 on). The owner split the work: **Synapse** keeps its full scope in `docs/synapse-product/SYNAPSE_FULL_SCOPE.md` (to be built after the project), and the **FYP** is a scoped Android-only duplicate in `docs/fyp/FYP_PROJECT_DEFINITION.md` (13-word title, 43 references with 67.4% recent), re-scored 7.7/10, then reworked to version 2 (six-week study, randomised automation on/off days, pilot, contingencies, 44 references with 68.2% recent) and re-scored 8.0/10; then retitled (version 3) "Design and Implementation of an Android Routine-Aware Task Automation System for University Students" and re-scored **7.9/10 (7.89), proceed after refinements** because the closest prior system, RoutineMaker (2012), lowers novelty and the title no longer names the problem in `docs/dissertation/FYP Topic Evaluation - Reworked Android Topic.docx`. The score sits at the pass line. On 2026-11-26 Chapters One and Two were rewritten for the FYP scope (`docs/dissertation/chapters/fyp_chapter1.md`, `fyp_chapter2.md`; 54 cited references, 61.1% recent) and re-scored **7.8/10**; all earlier drafts, built files, the old roadmap and notes were deleted. Defence 2026-11-30.

**2026-11-27 — folder move and version 4.** The repository was copied to `C:\Users\mofej\Projects\Synapse` (the old `C:\Users\mofej\Synapse` could not be moved while open; delete it once the new folder is confirmed). The owner rejected a one-automation FYP as too modest and would not change the topic. A "tasks in general" scope scored 7.55 (`docs/dissertation/FYP Topic Evaluation - Wider Automation Scope.docx`) because every hand-built action type adds permission and test work. The definition is now **version 4: learned tasks and earned autonomy** (the system discovers a student's tasks from their manual Do Not Disturb changes and moves each task from suggest to ask-first to always as the student accepts it; evaluated by simulation, the public StudentLife dataset and the live study). Scored **7.8/10 (7.83), proceed after refinements** in `docs/dissertation/FYP Topic Evaluation - Version 4 Learned Tasks.docx`. Chapters One and Two were then rewritten for version 4 (`docs/dissertation/chapters/fyp_chapter1.md`, `fyp_chapter2.md`; built to `docs/dissertation/FYP_Chapters_1-2_v4.docx` and PDF; 68 cited references, 43 from 2021 on = 63.2%; 14 new sources added to `build/refs.cjs`, seen as abstracts or titles only, so read each full paper before the defence). The version-3 chapter text was never committed and was overwritten; the old built files `FYP_Chapter_1_Introduction` and `FYP_Chapter_2_Literature_Review` still hold it. Still to check: StudentLife terms of use, and whether ringer changes can be observed.

Later on 2026-11-27 the two chapters were humanised (academic example set, `science_plos` register). The chapter files are now the humanised text, the pre-humanise text is kept as `chapters/fyp_chapter1.pre-humanize.md` and `fyp_chapter2.pre-humanize.md`, and the build is `dissertation/FYP_Chapters_1-2_v4_humanized.docx` and `.pdf`. The rhythm check still reads UNIFORM, because the department's 25-word sentence limit rules out the long sentences the check expects.

**2026-12-02 — `0002` written; CLAUDE.md reviewed.** `backend/migrations/0002_harden.sql`
covers owner-scoped foreign keys, consent enforced on event inserts (new required
`events.category`), a trigger-written append-only `consent_audit`, `(select auth.uid())`
policies, and the missing indexes; it also fixes the consent-category and event-type lists
(`DATA_MODEL.md` §4). **Not yet run** — no Postgres here. `CLAUDE.md` now says the code follows
the FYP definition, carries the face and report rules, and uses the `Projects\Synapse` path.
The defence outcome (due 2026-11-30) is not recorded here yet.

Same day: `backend/tests/rls_check.sql` written (rolls back; run as `postgres` after the
migrations). Writing it found three faults in `0002`, now fixed: the audit trigger moved to
AFTER so upserts log no phantom row; the event consent check runs as invoker so it cannot leak
another user's consent; TRUNCATE revoked from client roles. `0002` also gained the
`interruption_settings` category, the `interruption` event type and `client_event_id`.
**Android cycle 1** built in `android/` (see `FILES.md`): sign-in, consent switches, a visible
foreground collector for Do Not Disturb, ringer and charging changes, app-use sessions from
UsageStatsManager, a Room queue and an idempotent uploader. Ringer changes **can** be observed
(`RINGER_MODE_CHANGED_ACTION`), which settles that open question. App name "Routine" and
package `com.routineaware.app` are placeholders.

**Android cycle 2 (same day):** location and calendar. Phone readings every 5 minutes stay on
the phone; DBSCAN (eps 50 m, minPts 5) runs on the phone every 6 hours, places keep their ids
and names across re-runs, and only place visits (entered or left) and the places themselves
upload (`backend/migrations/0003_places.sql`). Calendar entries (start, end, title) from every
synced calendar are recorded for a week ahead, and every event's context now carries
`place_id` and `calendar_state` when those categories are on. Unit tests cover DBSCAN and place
matching.

**Android cycle 3, part 1 (same day): the learners, as pure, unit-tested Kotlin** in
`android/app/src/main/java/com/routineaware/app/learn/`. Routine miner: weekday x hour x place,
recency-weighted day transactions, count >= 3, support >= 0.67, confidence >= 0.6. Task miner:
the same thresholds over day x 2-hour cells; contexts (place, time bucket, calendar state) may
leave fields as "any"; subsumed and equivalent rules are merged so the student sees the
simplest rule. Design choices made here that Chapter Three must state (owner to confirm):
2-hour buckets; cells, not days, as task transactions (days credited "at home" with actions
that only happen late at home); task support = share of the action's cells explained by the
context; equivalent rules shown as calendar, then place, then time. Autonomy ladder as in the
FYP definition. Uploaded events now stay on the phone for 56 days as learner history.

**Android cycle 3, part 2 (same day): the app is feature-complete for the FYP definition.**
Learner job (history -> miners -> Room, every 6 hours, verdicts and autonomy kept across
runs, calendar-seeded lecture task), daily plan (Today tab, 07:00 morning notification, the
morning plan uploaded as seen), rule engine (suggest / ask first / always with voice, 30 s
countdown, 10 min undo, every step logged), earned-autonomy wiring, Learned tab (Yes/No and an
"Up to" cap per task), study mode (21 observation days, then automation on about half the
days), export to JSON and delete through `backend/functions/delete-account`, sync of routines,
task rules, the action log and the morning plan (`backend/migrations/0004_learning.sql`). 33
unit tests pass and the debug APK builds. Nothing has run on a phone or against Supabase yet.

The simulator (objective 5, `android/app/src/test/.../sim/`) found three faults in the task
miner, now fixed, which Chapter Three must state as design decisions (owner to confirm):
(1) support as "share of the action's cells explained" discarded every action that has two
genuine rules (recall 0.25 with no noise), so for tasks support is reported, not required;
(2) a rule is now dropped beside one that explains all of its evidence unless it is 0.1 more
confident (the minimum-improvement constraint), which removed redundant "in hall A" rules and
chance slices of the lecture rule; (3) confidence now counts episodes (runs of cells where the
context holds) with the action in the first cell, as the engine acts, not cells, which had
halved on-arrival rules when a stay crossed a bucket edge. Also fixed: accepting a suggestion
now counts as an observed occurrence, otherwise a task always accepted from its notification
never reached ask-first. Results (`docs/evaluation/simulation/`, 20 seeds per level): task-rule
recall 1.00 at noise 0 to 0.2, 0.86 at 0.3, 0.58 at 0.4; precision 1.00, 0.99, 0.98, 0.60,
0.45. Earned autonomy (56 episodes, 200 runs): a task wanted 95% of the time ends 62%
automated; one wanted 50% or 20% of the time is run against the student's wishes in 0.1% and
0% of unwanted episodes, against 90% and 74% for a fixed three-yes threshold.

**2026-12-02 — the owner ordered the full Synapse product built.** The FYP Android build stays
as the submission; the full product is built around it in stages: (1) Windows PC agent, (2)
cross-device triggers, (3) web dashboard with the face, (4) full Android as a second build of
the same project (all phone categories, more actions, triggers), (5) guide chat, documents,
connectors, briefs, (6) extended automation and the screen companion.
**Stages 1–2 (PC side) built:** `pc/` (C# .NET 8 tray agent, the eight PC categories, offline
queue, upload; 11 tests pass) and `backend/migrations/0005_cross_device.sql` (`device_triggers`
over Realtime, `rule_dependencies`), with the PC receiving and running triggers. Not run
against Supabase yet. The PC agent language is now settled as C# .NET.

**2026-12-02 (later) — stages A to E of the full product built.** Everything compiles; unit
tests pass (PC 35, both Android flavours, Deno companion tests); nothing has run against a
Supabase project, a phone or a model key yet.
- A. Web dashboard `web/` (Vite, React, TypeScript): Today, Tasks, Activity, Devices, Guide,
  Documents, Account; live through Realtime; `?demo` for a look without a project.
- B. Full Android: `synapse` flavour (FYP build unchanged behind `EditionApi` and
  `BuildConfig.FULL`), all phone categories, more actions, `WideEngine`/`WideSync` for tasks the
  FYP engine does not run, cross-device triggers both ways, web edits and consent adopted.
- C. PC rule engine for PC events, PC-originated triggers, PC routine learning, consent adopted
  from the web, connected devices and the folder outline; six more PC actions.
- D. Edge Functions: guide, briefs (hourly cron), timetable reading, Google Calendar (OAuth,
  sync, unlink), delete-account extended; migration `0006`; `backend/cron/schedules.sql`.
- E. Screen companion on the PC (UI Automation text, never pixels; `companion` function; plans
  run only on Run) and WhatsApp/Telegram sending on Android (`ChatSender`, scoped to those apps).
- Design: soft, minimal UI on all three (lavender ground, white rounded cards, pill buttons,
  navy accent; top pill navigation on the web), sleek motion, and the same four synthesised
  chimes everywhere (owner's requests, 2026-12-02).
- Decision: the companion and every PC action never read or touch the owner's screen-lock
  tools (HopeWatch, HopeGuard), banking, payment or sign-in screens, or password managers.

**2026-12-03 (latest) — the companion, plan, tasks and brief on the PC.** The owner called the companion
"very, very important" and asked for the plan, tasks and brief. The PC had only activity statistics, and the
companion could not answer at all (no Edge Function is deployed yet, and no model key is set). Built:
- Companion (`Companion/CompanionForm.cs`, `Face/companion.html`): after several rounds of the owner's
  feedback (a big card, a hand-drawn box and a trimmed card were each rejected) it is now a transparent,
  face-only window: with the consent switch on, just the outline face rests on the screen (no box), bottom
  right and draggable. The page is transparent (`TransparencyKey` plus a transparent WebView2 background);
  once a second the form samples the screen strips around it and flips the page between a light-ink and a
  dark-ink look so it shows on any backdrop. Ctrl+Alt+Space, a click on the face, the tray or the dashboard
  pill opens an outline Ask box with four small buttons (Look, Do it, Private, close) and the window grows
  upward; clicking elsewhere closes the box if it is empty. Answers show in a filled card above the face.
  Moods as before (listening while it reads, thinking, suggesting, happy, concerned, private); the plan's
  next item shows above the face shortly before it starts. Off state shows a Turn on button (the user's
  own click sets the consent switch). Closing the face keeps it away until the next summon.
- It works with no model: `Companion/Insight.cs` reads the window from its title (topic, app tips, searches),
  answers questions about the day (next, today, tasks, brief) from the user's own rows, and turns other
  questions into searches. The online `companion` function, when deployed, adds deeper help and the plan
  for Do it; it now also receives the rest of today so it can mention a class about to start.
- Dashboard (`Ui/PlanCards.cs`, `Ui/Dashboard.cs`, `Ui/SettingsForm.cs`): Today has the plan (with Moved and
  Skipped) and the Brief card; a Tasks page lists each task with when, level now, Up to (Suggest, Ask first,
  Always) and Yes / No, which write to the same rows the web edits; the hero shows Planned, Tasks, Done and
  the next item; the header has the Companion pill. The brief is the server's when made, else a plain list
  of what is fixed today (never invented). The dashboard face mirrors the companion's mood.
- Deployed the same day: all 13 Edge Functions on the live project, with `LLM_PROVIDER=openai_compatible`, Groq's
  endpoint and `openai/gpt-oss-120b` as secrets (the key is a Supabase secret only). The key tested at 1,000
  requests a day and 8,000 tokens a minute, so two quick questions can hit a busy reply. A real question
  typed into the PC companion came back with a model answer that used the open window. Other functions that
  need Google or cron secrets still answer "not set up" until those are set.
- Later the same day, after the owner's feedback: the companion no longer looks by itself (it was suggesting
  whenever a window opened); it speaks only when asked, apart from the line before a plan item starts. Its
  replies were generic, so they are now tied to the window and to the user's routine: Look and Ask also send
  one small picture of the window to a vision model (`LLM_VISION_MODEL=qwen/qwen3.8-27b`; the text model is
  `openai/gpt-oss-120b`), and `Companion/Habits.cs` works out recent activity, what the user usually does at
  this time of the week and what follows the current app, from the local app-use store, with counts. This
  changes the earlier rule "text, never pixels": a picture is sent only on the user's own press, never of a
  window with a password field or on the never-read list, and is not stored (`Companion/WindowShot.cs`).
  The window now uses DWM glass instead of a colour key so the face and box take clicks, and at rest its
  shape is an ellipse around the face. Fixed a local matcher that answered "what is on my screen right now"
  as "Nothing left today".
- Voice: `Act/Speaker.cs` speaks through Piper 2023.11.14-2 (MIT) with the `en_US-ljspeech-medium` voice (public domain per its
  model card) when `pc/tools/get-voice.ps1` has installed them, else the Windows voice. The Alba voice was tried first
  (CC BY 4.0) but needs Piper 1.5 or later, which has no prebuilt Windows program (its successor is GPL-3). The
  voice-models.com directory was rejected (no licences). Piper bundles eSpeak NG (GPL-3), run as a separate program;
  to be confirmed before submission. The voice is local: nothing is sent anywhere.
- Web: deployed to Vercel on 2026-12-03 (project `web`, account `mofeoluwas-projects`, production URL
  https://web-six-azure-92.vercel.app, public variables set on the project, GitHub repo connected). Still to do in the
  Supabase dashboard: add that URL to Authentication, URL Configuration (Site URL and Redirect URLs), and enable
  the Google provider.
- Android companion (owner: "not a conversational assistant, but for effective structure, planning and routines"):
  a Companion tab in the full build (`ui/CompanionTab.kt`, `learn/Coach.kt`, 12 unit tests) showing short cards
  about the day's shape and the user's routines, with Yes/No on strong unconfirmed routines; no text input. Not
  yet run on a device. Nudge notifications were not added (the replanner's existing notice stays the only one).
- Tests: `InsightTests`, `HabitsTests` (80 PC tests pass). Not verified: against live rows (the test account has no plan or
  tasks, so those cards were rendered from sample data), the online model path, Do it, Run.

**2026-12-03 (later still) — the face is now a 2D outline.** The owner asked for a 2D face, then found
the first flat version (filled body, cheeks, brows, big smiles) too cute and too expressive and asked for
outlines. `web/src/face/face.js` no longer uses WebGL: it draws line work only (a wobbling outline in one
quiet colour per mood, three circling arcs, line eyes, a one-line mouth). Same API, springs, moods and
keep-alives; keep-alive moves are played at 75% and the mouth and smiles are small. The web, PC and
Android all changed with the one file. Do not add fills, cheeks, brows or sparkles back.

**2026-12-03 (later) — one dashboard look on every device.** The owner rejected the narrow PC
window and the orb logo. The PC window is now a wide, resizable dashboard (Today, Recording, Devices,
Account under a pill bar; sign-in is a face panel beside the form). The real face (`web/src/face`,
unchanged) runs in WebView2 on the PC (`Ui/FaceView.cs`, `Face/face.html`) with moods tied to state:
private when paused, syncing while uploading, greeting on open, sleeping 23:00 to 05:00, a hop when an
upload lands. Stats come from the PC's own app-use sessions (`Core/ActivityStats.cs`, 11 tests; 60 PC
tests pass). Launching the exe again opens the running agent's window. The web got the same layout
(`pages/Today.tsx`, `components/Dash.tsx`, `lib/stats.ts`; stats from the week's `app_use` events;
split sign-in) and the full Android build got the face (WebView, assets copied from `web/src/face` at
build time, FULL only), the hero card, two stat cards and a timeline. The FYP flavour is unchanged.
Not verified: the PC sign-in screen was never shown on screen (no way to reach it without signing the
owner out); the Android changes compiled but have not run on a phone.

**2026-12-03 — the remaining items built.** Everything compiles and the unit tests pass (PC 35,
both Android flavours including 7 replanning/terrain tests, Deno 11: connectors 9 and companion
2). Still nothing has run against Supabase, a phone or a model key.
- Replanning (full Android): `learn/Replan.kt` moves a late block to now (5-minute steps,
  around calendar blocks, pushing later blocks), skips one whose time is over or no longer fits;
  `wide/Replanner.kt` runs it every 5 minutes against what the phone saw, notifies each change
  once, and uploads `plans.replanned_items` beside the untouched morning plan. Today (phone and
  web) shows Moved/Skipped tags; the guide and briefs see the changes.
- Briefs on Android: `wide/Briefs.kt` pulls the day's briefs with each sync and notifies each
  once; Today shows the brief over the terrain (`ui/Terrain.kt`; the web has the same drawing in
  `web/src/components/Terrain.tsx`): busy time rises as hills, open time is water, a dot is now.
- Migration `0007_remaining.sql`: replanned columns, `rule_level_history` (trigger-written,
  reasons learned/threshold/cancel/user; shown on the web Tasks page), more connector providers
  and `connector_tokens.endpoint/secret`, `events.connector_account_id` (unlinking removes the
  data), `export_jobs`, and retrieval (`embeddings.source_ref`, HNSW index, `match_embeddings`).
- Connectors: calendar feeds (ICS with recurrence, time zones, exceptions), JSON endpoints,
  webhooks (per-account secret kept as a hash), one MCP tool over Streamable HTTP, and imports
  (.ics, .csv, .json). Functions `connector-link`, `connector-pull` (30-minute cron),
  `connector-webhook` (`--no-verify-jwt`), `import-data`; shared `_shared/connectors.ts` with
  the request-forgery guard. Web Documents has a Connections section.
- Presence (`0009`): every device shows the others as Online or Last seen; heartbeats from
  PC and web every minute, phone every two, offline at once on sign-out, sleep, quit, tab close.
- Web onboarding (`pages/Onboarding.tsx`, migration `0008` `profiles`): five steps on first
  sign-in; the guide and briefs read the answers. Google sign-in on web, full Android and PC.
- Guide retrieval: `embed` function (hourly) embeds briefs and the timetable through any
  OpenAI-compatible endpoint (`EMBEDDING_*` secrets; optional); the guide adds the nearest five.

2026-12-03: the Supabase project exists (client config is in the git-ignored files). The first
run failed on a `$` / `$$` typo in 0006. With that fixed, `0001`–`0009` and `rls_check.sql` (172
checks) pass on PGlite (Postgres in WebAssembly, with stand-ins for Supabase's auth, storage and
realtime). The run also showed that 0006's message and URL checks let a missing key through
(a NULL CHECK passes), so both are now wrapped in `coalesce(..., false)`. The repo also has
`.mcp.json` (the Supabase MCP server for this project) and Supabase's two agent skills in
`.claude/skills/`.
Applied to the live project the same day: 0001 through the MCP, 0002–0009 in the SQL editor.
The MCP's confirmation form does not show in the VS Code panel, so any migration with a DROP
or DELETE is declined automatically and has to go through the editor. 0010 (advisor fixes)
went through the MCP. That leaves two advisor warnings, both deliberate: `rls_auto_enable()`
(Supabase's own) and `vector` in public. Still to do on the live database: `rls_check.sql`.

**Full-product next steps (continue here):**
1. Create the Supabase project, apply `0001`–`0009`, run `backend/tests/rls_check.sql` (now
   with 0006 to 0009 checks), create the private `documents` bucket (0006 does it), deploy every
   function with `npx supabase functions deploy --use-api` (`supabase/config.toml` turns the JWT check off for `google-callback`, `connector-webhook` and the four cron functions, which check callers themselves), set secrets: `ALLOWED_ORIGIN`,
   `ALLOWED_RETURN_ORIGINS`, `CRON_SECRET`, `OAUTH_STATE_SECRET`, `GOOGLE_CLIENT_ID`,
   `GOOGLE_CLIENT_SECRET`, `LLM_PROVIDER` and its key (check the provider's data terms first),
   optionally `EMBEDDING_BASE_URL`, `EMBEDDING_API_KEY`, `EMBEDDING_MODEL` (1536 dimensions);
   put `project_url` and `cron_secret` in Vault and run `backend/cron/schedules.sql`.
2. Web: `.env` from `.env.example`, `npm run dev`; PC: `appsettings.local.json`; phone:
   `local.properties`, install `app-synapse-debug.apk`. Walk through every page and action.
3. Try the chat sender on real WhatsApp and Telegram builds (their Send button ids and
   descriptions can change between versions) and the companion on common apps.
4. Try a real university ICS feed, a webhook (e.g. from a fitness app's automation) and an MCP
   server; tune the replanning grace (15 minutes) once real days are seen.
5. Google sign-in (built 2026-12-03, full product only): in Google Cloud create a Web OAuth
   client (redirect URI `https://<project>.supabase.co/auth/v1/callback`) and an Android OAuth
   client (package `app.synapse.android` and the signing key's SHA-1); in Supabase enable the
   Google provider with the web client id and secret, and add the Android client id to its
   authorized client ids; add the dashboard URL and `http://127.0.0.1:53682/callback` to
   Redirect URLs; put `google.webClientId` in `android/local.properties`.
6. Nothing on the original full-scope list is left unbuilt; what remains is running it.

**FYP next steps (resume here):**
1. Create the Supabase project (Postgres 15+), apply `0001` to `0004` (and `0005` for the full product), run
   `backend/tests/rls_check.sql`, and deploy `backend/functions/delete-account`.
2. Put `supabase.url` and `supabase.anonKey` in `android/local.properties`, install the debug
   APK on a real phone, and walk through: consent, usage access, location "all the time",
   calendar, Do Not Disturb access, a manual Do Not Disturb change, upload, export, delete.
   Measure battery over a day with 5-minute readings.
3. Pilot with 2–3 students for a week (thresholds frozen afterwards), then the six-week study.
4. StudentLife: check the terms of use, then run the miners on it as the second evaluation.
5. Chapter Three (design and method, including the three task-miner decisions above and the
   simulation design) and Chapter Four (simulation results now; study results later).
6. Diagram sources under `docs/diagrams/` (architecture, data flow, rule engine states).

## 10. Open items to confirm with the owner (not blockers)
- Final project name (placeholder "Synapse").
- PC agent language: settled 2026-12-02 as C# on .NET 8 (`pc/`).
- Supabase free vs paid tier: logging everything for 20–30 participants over weeks outgrows the
  500 MB free database unless only sessions/summaries upload (Pro is about $25/month, 8 GB).
- Whether the university requires ethics approval for the participant study.
- Whether the dissertation follows a specific department template/format.
- Which online model powers the guide and the screen companion (owner prefers a free one; it
  needs vision for the companion, and its data terms must suit screen content).
