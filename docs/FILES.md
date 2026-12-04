# Files

File-by-file living doc. Update it every build.

## Root
- `README.md` — what Synapse is and the hard rules, in brief.
- `CLAUDE.md` — standing instructions for every agent working in this repo.
- `.gitignore` — keeps secrets, builds and local tooling out of git.
- `supabase/config.toml` — Supabase CLI settings for deploying the Edge Functions from `backend/functions/` (entrypoints, which ones skip the JWT check).
- `.mcp.json` — the Supabase MCP server for this project. `.claude/skills/` and `skills-lock.json` — Supabase's two agent skills.

## backend/
- `migrations/0001_init.sql` — initial Postgres schema: devices, consent, events, the graph
  (entities, edges), rhythms, suggestions, plans, embeddings; row-level security on every table.
- `migrations/0002_harden.sql` — owner-scoped foreign keys, consent enforced on event inserts,
  trigger-written append-only consent audit, `(select auth.uid())` policies, fixed category and
  event-type lists, `client_event_id` for idempotent upload, TRUNCATE revoked from client roles.
- `migrations/0003_places.sql` — `places` (centre, radius and the user's label; ids chosen on
  the phone), owner-only RLS, and a trigger that refuses a place unless location consent is on.
- `migrations/0004_learning.sql` — what the phone learns and does: `routines`, `task_rules`
  (with autonomy state and the student's level cap), `action_log` (every step of the rule
  engine), and the study fields on `plans`; owner-only RLS, owner-scoped foreign keys.
- `migrations/0005_cross_device.sql` — (full product) `device_triggers` (one device asks another of the same user to act; fixed action list, no commands; Realtime publication) and `rule_dependencies` (acyclic, owner-scoped).
- `migrations/0006_full_product.sql` — (full product) one action list (`action_valid`, phone,
  PC and the two message actions) and forbidden parameter keys (`params_safe`); message tasks
  name one recipient and at most 1000 characters (`message_params_valid`); links must be http(s);
  `task_rules` gains target device, params, condition (event) and `edited_at`; new event types
  (device, drives, folders, companion); tables `documents` (+ Storage bucket `documents`),
  `timetable_entries`, `connector_accounts`, `connector_tokens` (no client access),
  `calendar_events` (calendar consent gate; deleted when it goes off), `guide_messages`
  (clients write only user turns), `briefs` (written by the function), `user_settings`.
- `cron/schedules.sql` — pg_cron jobs that call the functions through pg_net with a Vault
  secret: briefs hourly, calendar sync every 30 minutes, unanswered triggers expired every 5.
- `functions/_shared/http.ts` — CORS, JSON replies, the caller's own client (anon key + user
  token), the service client, the cron secret check, local time in a zone.
- `functions/_shared/llm.ts` — the language model, chosen by environment (`LLM_PROVIDER`
  anthropic through the official SDK, or any OpenAI-compatible free tier); keys stay here.
- `functions/_shared/context.ts` — the user's day (plan, classes, calendar, tasks, log) as text
  for the guide and the briefs, and the guide's rules.
- `functions/_shared/google.ts` — Google OAuth (signed state, allowed return origins), token
  refresh and revoke, calendar sync (now − 1 day to + 14 days).
- `functions/guide/index.ts` — one guide turn. `functions/brief/index.ts` — morning brief and
  end-of-day report (user call or hourly cron in each user's chosen hour).
- `functions/read-document/index.ts` — reads an uploaded timetable (PDF, image or text) with
  the model into `timetable_entries`, validated (times, weekday, end after start).
- `functions/google-connect`, `functions/google-callback`, `functions/calendar-sync` — link,
  unlink and sync Google Calendar (callback deployed with `--no-verify-jwt`).
- `functions/companion/index.ts` — the screen companion's call: needs `screen_companion`
  consent; masks long digit runs; returns what the user is doing, next steps, searches and (on
  "do it") a plan; stores nothing. `functions/companion/safety.ts` — the masking and plan filter
  (`safety_test.ts`, run with `deno test`).
- `functions/delete-account/index.ts` — Supabase Edge Function (Deno): checks the caller's own
  token, revokes Google tokens, removes the user's Storage files, and deletes that user, which
  cascades through every table. The service key stays in the function's environment.
- `tests/rls_check.sql` — run after the migrations as `postgres`; two test users try to read,
  write and reference each other's rows, record without consent, and edit the audit; section 11
  covers the 0006 tables (connectors, guide, briefs, documents, calendar consent, task
  parameter checks). Rolls back.

Added 2026-12-03:
- `migrations/0009_presence.sql` — device presence (online until, heartbeat, offline).
- `migrations/0010_advisor_fixes.sql` — fixes from Supabase's security advisor.
- `migrations/0008_onboarding.sql` — `profiles`, the onboarding answers.
- `migrations/0007_remaining.sql` — replanned plans, `rule_level_history`, connector providers,
  `export_jobs`, retrieval index and `match_embeddings`.
- `functions/_shared/connectors.ts` — ICS parser, JSON/CSV mapping, MCP client, request-forgery
  guard, saving; `connectors_test.ts` its 9 tests.
- `functions/_shared/embed.ts` — OpenAI-compatible embeddings client (optional).
- `functions/connector-link`, `connector-pull`, `connector-webhook`, `import-data` — the
  connectors' functions; `functions/embed` — retrieval memory upkeep.

## android/ (the FYP app; Kotlin, Compose, minSdk 29, package `com.routineaware.app`)
- `settings.gradle.kts`, `build.gradle.kts`, `app/build.gradle.kts` — AGP 8.13.2, Kotlin 2.3.21,
  Gradle 8.14.3 wrapper. Supabase URL and anon key come from `local.properties`
  (`supabase.url`, `supabase.anonKey`; git-ignored). Two product flavours: `fyp` (the
  submission, label "Routine") and `synapse` (the full product, `app.synapse.android`,
  `BuildConfig.FULL`). Build both: `gradlew assembleFypDebug assembleSynapseDebug`.
- `edition/EditionApi.kt` — what differs between the flavours (extra collectors, phone states,
  actions, permissions, setup rows). `src/fyp/.../edition/Edition.kt` does nothing.
- `src/synapse/.../edition/Edition.kt` — the full build's collectors (screen, headset,
  Bluetooth audio, next alarm, installed apps, call and SMS metadata, steps), states
  (headphones, charging) and actions (brightness, media, scheduled SMS, WhatsApp and Telegram;
  tap actions: open app, alarm, timer, email draft, dial). `NotificationWatcher.kt` —
  notification metadata, text only under its own switch (digit runs masked), media state.
  `ChatSender.kt` — accessibility service limited to WhatsApp and Telegram: opens the chat with
  the user's text and presses Send. `res/xml/chat_sender.xml` — its scope.
  `src/synapse/AndroidManifest.xml` — the full build's extra permissions and services.
- `wide/WideRule.kt`, `wide/WideEngine.kt`, `wide/WideSync.kt` — (full build) the second rule
  engine for tasks the FYP engine does not run (added by the user, aimed at another device,
  conditioned on a phone state or class times, or using a newer action): offers, voice,
  countdown, undo, cross-device triggers and their outcomes, dependencies, and adopting edits
  and consent changes made on the web.
- `ui/Theme.kt` — the soft theme (navy and lavender, rounded shapes), the sliding pill tabs and
  the fade-and-slide screen change. `ui/Chime.kt` — the four synthesised chimes (also on the
  web and the PC), with the Chimes switch.
- `app/src/main/AndroidManifest.xml` — permissions (usage access, notifications, foreground
  service of type specialUse and location, location, calendar, Do Not Disturb access, boot),
  the collector service, the boot receiver, the task-button receiver and the export file
  provider (`res/xml/file_paths.xml`).
- `App.kt` — `Graph`, the shared objects (session, consent, Room database, API, recorder,
  collectors, learner, planner, study, actuator, voice, rule engine, exporter); `collectNow`
  also re-learns every 6 hours and fixes the morning plan.
- `Actions.kt` — sign-in, consent switches, sign-out, export and delete, with their side
  effects: switching a category off deletes its queued events; a new user on the phone wipes
  local data and gets a new device id; delete removes the account on the server first, then
  everything on the phone (events, places, routines, tasks, log, learner, engine, plan, study).
- `Notifications.kt` — the "Recording" channel and the persistent notification.
- `data/Consent.kt` — the categories this build records (app_use, device_power,
  interruption_settings, location, calendar) and the local switch store.
- `Permissions.kt` — checks for location, background location and calendar access.
- `location/Dbscan.kt` — DBSCAN (eps 50 m, minPts 5) over readings in local metres with a grid
  index, and `matchPlaces`, which keeps place ids and names stable across re-clustering
  (unit-tested in `app/src/test/.../DbscanTest.kt`). `location/Places.kt` — Room tables for raw
  readings (phone only) and places. `location/PlaceTracker.kt` — stores readings, re-clusters
  every 6 hours over 28 days, keeps readings 56 days, records entering and leaving a place with
  a 50 m leave margin.
- `calendar/CalendarReader.kt` — reads the phone's calendar store (all synced calendars):
  start, end and title, declined invitations left out; `stateAt` gives busy or free for event
  context; a snapshot of today to a week ahead is recorded every 6 hours.
- `data/Queue.kt` — Room table of recorded events; unsent ones upload, sent ones stay 56 days
  for the learners.
- `learn/Settings.kt` — the learners' fixed thresholds (count 3, support 0.67, confidence 0.6,
  28-day half-life, 56-day window, 2-hour task buckets; for tasks, support reported but not
  required, minimum improvement 0.1, action in an episode's first cell) and their input types.
- `learn/RoutineMiner.kt` — routines over weekday x hour x place; one day per weekday is a
  transaction; a routine keeps its place only when the place matters.
- `learn/TaskMiner.kt` — "when X, do Y" rules from manual Do Not Disturb and ringer changes;
  day x 2-hour cells are the unit; confidence counts episodes (runs of cells where X holds) in
  whose first cell the action was done; contexts may leave place, time or calendar as "any";
  a rule is dropped beside one that explains all its evidence unless it is 0.1 more confident.
- `learn/Autonomy.kt` — the earned-autonomy ladder (Beta(1, 1) prior; ask-first after 3
  observations; always at mean 0.85 with 6 answers; cancel or undo drops a level, locks a week).
  All three learners are unit-tested in `app/src/test/.../learn/LearnTest.kt`.
- `learn/History.kt` — turns the events kept on the phone into the miners' inputs: app
  sessions, place stays (from entered/left), calendar busy spans, and manual setting changes
  (the app's own, tagged `by: app`, are skipped).
- `learn/Store.kt` — Room tables `routines`, `task_rules`, `action_log` (mirroring 0004) and
  their DAO. `learn/Learner.kt` — re-learns every 6 hours, keeps ids, verdicts and autonomy
  across runs, retires rules that stop passing, and seeds "calendar busy -> Do Not Disturb on".
- `learn/Plan.kt` — the rule-based daily plan: calendar first, then routines by confidence,
  no overlaps. `learn/DayPlanner.kt` — builds it on demand, fixes the first plan at or after
  07:00 as the morning plan (notification and upload); `Labels` names apps and places.
- `learn/Study.kt` — study mode: days 1–21 observe only; from day 22 plans and tasks show and
  automation runs on about half of the days (a fixed hash of user and date).
- `auto/RuleEngine.kt` — the condition-action engine: checks every minute and on place
  changes; acts once per episode at the task's level (suggest, ask first, always with a 30 s
  countdown and 10 min undo); logs every step; feeds answers to the autonomy ladder.
- `auto/Actuator.kt` — sets Do Not Disturb and the ringer (needs Do Not Disturb access) and
  marks the app's own changes (`SelfChange`). `auto/Voice.kt` — the phone's text-to-speech.
  `auto/TaskNotifications.kt` — task notifications and their buttons. `auto/ActionReceiver.kt`
  — receives the buttons.
- `net/Exporter.kt` — the data export: every server table through RLS plus what only the phone
  holds (location readings, unsent events), as one JSON file shared through the file provider.
- `data/Recorder.kt` — the single entry to the queue; drops anything whose category is off;
  adds `context` (weekday, hour, month, and place_id and calendar_state when those are on).
- `net/SecureStore.kt` — Keystore AES-GCM store for tokens. `net/SessionStore.kt` — session,
  device id, last upload. `net/SupabaseApi.kt` — Auth and PostgREST over OkHttp.
- `sync/Sync.kt` — token refresh, device row, consent, places, events in batches, then
  routines, task rules, the action log and the morning plan; a refused event batch is retried
  row by row so one bad row cannot block the queue. `sync/UploadWorker.kt` — runs it
  every 15 minutes and on demand.
- `collect/CollectorService.kt` — foreground service: Do Not Disturb, ringer and charger
  broadcasts, location readings every 5 minutes while location is on (service type location
  only when permitted), and a 10-minute timed read of app use, places and calendar. `collect/UsageCollector.kt` — UsageStatsManager
  reader. The service also runs the rule engine every minute and hands the student's own Do
  Not Disturb and ringer changes to it (only while that category is on). `collect/Sessionizer.kt` — pure resume/pause-to-session logic (unit-tested in
  `app/src/test/.../SessionizerTest.kt`). `collect/BootReceiver.kt` — resumes after restart.
- `ui/MainActivity.kt` — theme and the sign-in → consent → main flow. `ui/Screens.kt` —
  sign-in, consent, and the Recording tab (switches, access rows including Do Not Disturb
  access, places with rename, upload state, study switch and day, export, delete with
  confirmation). `learn/Coach.kt` — the companion's cues from the plan and routines (pure), `ui/CompanionTab.kt` — its tab (full build).
  `ui/Tabs.kt` — Today (the plan), Companion (full build) and Learned (tasks with Yes/No, level and
  "up to" cap; routines with Yes/No); only Recording shows in the observation weeks.
- `app/src/test/.../learn/WiringTest.kt` — history parsing, rule matching, opposing actions,
  the plan. `app/src/test/.../sim/Simulation.kt` and `SimulationTest.kt` — simulated students
  for objective 5 (rule recovery under noise; earned autonomy against three baselines); results
  written to `app/build/reports/simulation/` and copied to `docs/evaluation/simulation/`.

Added 2026-12-03:
- `app/src/main/java/.../learn/Replan.kt` — replanning late or skipped blocks (pure).
- `app/src/main/java/.../wide/Replanner.kt` — runs it every 5 minutes, notifies, uploads.
- `app/src/main/java/.../wide/Briefs.kt` — pulls and announces the daily briefs.
- `app/src/main/java/.../ui/Terrain.kt` — the day's terrain and the brief card.
- `app/src/test/java/.../learn/ReplanTest.kt` — replanning and terrain tests.
- `app/src/main/java/.../wide/DevicePresence.kt`, `ui/DevicesSection.kt` — presence on the phone (full build); `DevicePresenceTest.kt`.
- `app/src/synapse/java/.../edition/GoogleAuth.kt` — Google sign-in through Credential Manager (full build).

## pc/ (full product: the Windows PC agent; C# .NET 8, WinForms tray app)
- `Synapse.Pc.sln` — the agent and its tests. Build and test: `dotnet test` in `pc/`.
- `Synapse.Agent/appsettings.example.json` — copy to `appsettings.local.json` (git-ignored) with
  the Supabase URL and anon key, or set `SYNAPSE_SUPABASE_URL` / `SYNAPSE_SUPABASE_ANON_KEY`.
- `Program.cs` — one agent per Windows user; starts the graph, tray, trigger listener and the
  PC rule engine.
- `AgentGraph.cs` — shared objects and timers (1 s window sampling; 15 s presence, mic/camera,
  media; 10 min networks, programs every 6 h, upload); `AgentActions` — sign-in (a new user
  wipes the PC), consent switches (off deletes queued events), sign-out, export, delete.
- `Core/Consent.cs` — the nine PC categories (keys match migration 0002; the ninth is the screen companion) and the switch store, with when each last changed.
  `Core/LocalDb.cs` — SQLite queue and checkpoints in `%LOCALAPPDATA%\Synapse\agent.db`.
  `Core/Recorder.cs` — the consent gate, forbidden-key strip, shared context, Java-compatible
  name-based ids. `Core/SecureStore.cs` — DPAPI (current user) for the session.
- `Net/SupabaseApi.cs`, `Net/SessionStore.cs`, `Net/Sync.cs` — Auth and PostgREST; device row
  (platform `pc`), the PC's own consent rows, then events in batches with row-by-row fallback.
- `Collect/Logic.cs` — pure, unit-tested: window sessions (2 s minimum), idle after 5 minutes,
  mic/camera start/stop diff, private-browsing titles dropped. `Collect/Native.cs` — Win32.
  `Collect/Collectors.cs` — active window, presence, power (start-up, sleep, wake, lock,
  shut-down, charging), programs (installed changes, running windowed apps), files opened
  (Recent: name, type, folder), networks (connection kind, Wi-Fi name), media (source app and
  status, never titles), mic/camera in use (Windows capability usage records).
  `Collect/DevicesAndFolders.cs` — Bluetooth devices connecting and removable drives (names
  only), and the weekly outline of folder names under Documents, Desktop and Downloads.
- `Act/PcActuator.cs` — PC actions: mute, unmute, volume (Core Audio), Wi-Fi and Bluetooth
  radios, open a Start-menu app by name, lock, pause and play (media session), notifications
  off and on, open a document or media file inside the user's own folders, open an http(s)
  link. `Act/PromptForm.cs` — rounded corner card that rises and fades in, with voice and a
  chime: Yes / Not now, or a 30-second announcement with Cancel. `Act/Chime.cs` — the four
  chimes. `Act/TriggerListener.cs` — receives this PC's triggers over Realtime (poll every
  minute as fallback) and records each outcome.
- `Engine/PcRules.cs` — PC events (locked, unlocked, idle, active, meeting start), task
  conditions, dependencies and the autonomy ladder. `Engine/PcEngine.cs` — runs tasks triggered
  by those events, here or by sending a trigger; logs every step; writes ladder changes back.
  `Engine/PcLearner.cs` — the routine miner over PC app use (weekday x hour), once a day.
- `Companion/WindowReader.cs` — reads a window's control text through UI Automation, with the
  never-read list (password fields, lock screen, private windows, money apps, password
  managers, the owner's screen-lock tools). `Companion/StepRunner.cs` — carries out a plan
  (press, fill a plain field, focus, open an https link). `Companion/CompanionForm.cs` — the
  companion window (WebView2, `Face/companion.html`): a transparent, face-only resting window that
  adapts to light and dark backdrops, with an outline Ask box on demand, the plan's next item, what
  the user is doing, steps, links, Look, Do it, Run, Stop and Private. `Companion/Insight.cs` —
  its own reading of a window and answers about the day, with no model. `Companion/CompanionHub.cs`
  — its mood and "open", shared with the dashboard. `Companion/HotKey.cs` — Ctrl+Alt+Space. `Companion/Habits.cs` — the user's recent activity, usual
  apps at this time and what follows the current app, from the local app-use store, with counts.
  `Act/Speaker.cs` — the agent's voice (Piper if installed in `voice`, else the Windows voice; one line at a time).
  `pc/tools/get-voice.ps1` — installs Piper and the LJ Speech voice with checksums. `Companion/WindowShot.cs` — one small picture of one window, only on the user's press.
- `Ui/TrayApp.cs` — tray icon (filled while recording), the Companion item and the hotkey.
  `Ui/SettingsForm.cs` — the wide window: sign-in (face panel beside the form), then a
  dashboard with Today, Tasks, Recording, Devices and Account pages under a pill bar, and a
  Companion pill. `Ui/Dashboard.cs` — the stat cards, hour chart, top apps, day timeline and
  devices cards, and the reads and edits of the plan, tasks and briefs. `Ui/PlanCards.cs` — the
  Brief card and the Tasks card (Up to, Yes / No).
  `Ui/FaceView.cs` — the real face (`web/src/face`) in WebView2 from `face/face.html`; drawn orb if
  WebView2 is missing; it forwards the screen cursor into the page (`movePointer`) so the face
  looks at the cursor anywhere in the window. `Core/ActivityStats.cs` — the numbers on the dashboard, from the PC's own
  app-use sessions. `Ui/Soft.cs` — the drawn controls: rounded button
  (hover ease, press squash), rounded field, the breathing mark, the "or" divider, the Google G.
- `Synapse.Agent/Face/face.html` — the page that hosts the shared face on the PC (tile, hero and
  panel modes; transparent-looking card, setMood, play, setHero). `Program.cs` — launching the
  exe again opens the running agent's window.
- `Synapse.Agent.Tests/CollectTests.cs` — sessions, presence, mic/camera diff, private titles,
  the consent gate and id compatibility. `EngineTests.cs` — the ladder, PC events and
  conditions, dependencies, the miner, link and file safety, chimes, and the companion's
  never-read list.

## web/ (the dashboard: Vite, React, TypeScript, supabase-js)
- `src/pages/Today.tsx`, `src/components/Dash.tsx`, `src/lib/stats.ts` — the dashboard layout
  (profile card with the face, stat cards, active-time chart, top apps, timeline, devices); the
  stats are computed in the browser from the week's `app_use` events. Sign-in is a face panel
  beside the form.
- `package.json`, `vite.config.ts`, `tsconfig.json`, `index.html` — `npm run dev` (port 5173),
  `npm run build`. `.env.example` — `VITE_SUPABASE_URL`, `VITE_SUPABASE_ANON_KEY` (copy to the
  git-ignored `.env`). `?demo` in development shows sample data without a project.
- `src/App.tsx` — sign-in, the top pill navigation with its sliding indicator, page changes.
  `src/styles.css` — the soft theme and its motion (rise, stagger, reduced-motion off-switch).
  `src/Icons.tsx` — line icons.
- `src/pages/` — Today (brief, plan, classes and calendar, done today), Tasks (levels, verdicts,
  dependencies, adding a task with its fields), Activity (action log and triggers), Devices
  (send now, remove, consent off), Guide (chat with the face, briefs), Documents (upload and
  read a timetable, classes, Google Calendar), Account (export, delete, briefs, sound).
- `src/lib/supabase.ts` (client and function calls), `data.ts` (Realtime-backed rows),
  `labels.ts` (plain names for codes), `chime.ts` (WebAudio chimes), `demo.ts` (sample data).
- `src/face/FaceView.tsx` — React wrapper for the face engine.
- `face-demo.html` — standalone preview of the face: a button per mood, `?all` grid view,
  `?strip=<keep-alive>` pose sheet. Shows how to open it if loaded from `file://`.
- `preview-face.cmd` — double-click launcher: starts the preview server and opens the demo.
- `scripts/serve.mjs` — minimal static server for `web/` on 127.0.0.1 (default port 5179).
- `src/face/face.js` — the face engine: `createFace(element, options)` returns `setMood`,
  `setLevel`, `play`, `step`, `destroy`. Springs for every value, squash and stretch, eye
  follow-through, keyframed keep-alives. One 2D canvas draws the outline, circling arcs, line
  eyes and mouth (no WebGL, no fills). Options: `mood`, `keepAlives: false`,
  `autoplay: false` (drive the clock with `step(seconds)`), `reduceMotion`.
- `src/face/moods.js` — the personality table: each mood's outline, eye and mouth targets, behaviour,
  tempo and entrance, and the keyframed keep-alives.

Added 2026-12-03:
- `src/components/Terrain.tsx` — the day's terrain on Today.
- `src/App.tsx` — sign-in now also offers Continue with Google; shows onboarding until finished.
- `src/pages/Onboarding.tsx` — the five-step first sign-in.
- `src/lib/presence.ts` — this browser's check-ins and the Online / Last seen labels.
- `src/pages/Documents.tsx` — now with Connections (feeds, JSON, MCP, webhooks, imports).

Added 2026-12-03 (pc/):
- `Synapse.Agent/Net/GoogleSignIn.cs` — Google sign-in in the browser (PKCE, loopback redirect).
- `Synapse.Agent.Tests/GoogleSignInTests.cs` — its tests.
- `Synapse.Agent/Net/DevicePresence.cs` — check-ins, going offline, the devices list; `DevicePresenceTests.cs`.

## docs/
- `PROJECT_CONTEXT.md` — single source of truth: decisions, plan, current status, next steps.
- `HOPE_REFERENCE.md` — Hope patterns to re-implement here (reference only).
- `ARCHITECTURE.md` — components, data flow, sync and cross-device triggers, the automation engine, security and platform constraints (decided versus proposed marked).
- `DATA_MODEL.md` — the built schema, the fixes planned for migration `0002`, proposed tables for the full product, the consent categories, data shapes, retention, export and deletion.
- `PRIVACY.md` — what is captured and where it stays, the consent model, storage and security, connectors, the language model, user rights and the legal alignment points.
- `FEATURES.md` — feature-by-feature living doc.
- `evaluation/simulation/` — simulation results for objective 5 (`tasks.csv` per run, `tasks_summary.csv`, `autonomy.csv`), produced by `SimulationTest`.
- `FILES.md` — this file.
- `dissertation/README.md` — the department's rules for the report (structure, formatting, Chapter 1 contents, citation minimums) plus the current title, aim, objectives and scope.
- `dissertation/ROADMAP.md` — plan for finishing the report: ethics and reference fixes first, then Chapters 3 to 5, terms to explain and panel questions.
- `dissertation/chapters/fyp_chapter1.md`, `fyp_chapter2.md` — Chapters One and Two for the final year project (Markdown with `[@key]` citations); built to `FYP_Chapter_1_Introduction.docx/.pdf` and `FYP_Chapter_2_Literature_Review.docx/.pdf`.
- `dissertation/FYP Topic Evaluation - Reworked Android Topic.docx` — the verifier report for the current topic (7.8 / 10), built by `build/eval_report_fyp.cjs`.
- `dissertation/requirements/Student_Routine_and_Focus_Survey.md` (+ `.pdf`) — requirements-elicitation questionnaire; never names ADHD or any condition.
- `dissertation/sources.md` — the verified source bank (APA, DOIs checked on Crossref).
- `dissertation/coursework/` — COS 411 coursework (literature review of Ramachandran et al., 2022).
- `dissertation/build/` — `build.cjs` turns chapters into Word and PDF and checks the department's rules; `refs.cjs` is the reference database; `pdf_blocks.py` is the PyMuPDF fallback for the paragraph-length check. Usage: `node build.cjs <out.docx> [chapter files...]`.
- `fyp/FYP_PROJECT_DEFINITION.md` — the final year project: title, problem, aim, objectives, scope, method-to-stage map, study design, evaluation, timeline, ethics.
- `synapse-product/SYNAPSE_FULL_SCOPE.md` — the full-scope product the FYP was cut from (kept intact; never named in submitted documents).