# Architecture

Living doc. Update it every build. Companion docs: `DATA_MODEL.md` (tables and data shapes) and
`PRIVACY.md` (what is recorded, where it goes, and the rules). Product scope:
`synapse-product/SYNAPSE_FULL_SCOPE.md`. Decisions and status: `PROJECT_CONTEXT.md`.

**How to read the tags.** **[Decided]** comes from the owner's decisions in `PROJECT_CONTEXT.md`
or the scope document. **[Proposed]** is a design choice made while writing this document; it
is the working default until the owner confirms or changes it. Sections 1 to 15 describe the
full product; section 0 describes what is built for the final year project.

## 0. As built: the FYP Android app (2026-12-02) **[Built, not yet run on a phone]**
One Android app (`android/`) and Supabase (`backend/`). All learning and automation run on the
phone; the server stores what the student consented to and what the phone learned and did.

```
CollectorService (foreground, visible)
  broadcasts: Do Not Disturb, ringer, charging ---> Recorder --(consent gate)--> Room queue
  timer 10 min: app use, places (DBSCAN), calendar     |                          |
  timer 1 min:  RuleEngine.evaluate                    |                     Sync (15 min)
  location 5 min -> PlaceTracker -> evaluate           v                          v
                                         Learner (6 h): History -> RoutineMiner, TaskMiner
                                                         -> Room routines / task_rules
                                         DayPlanner: calendar + routines -> Today, 07:00 plan
RuleEngine: task_rules x present context (place, 2 h bucket, calendar busy)
  -> suggest | ask first (voice) | always (voice, 30 s cancel, act, 10 min undo)
  -> Actuator (Do Not Disturb / ringer, tagged as the app's own) -> action_log
  -> answers -> Autonomy ladder -> task_rules.level
Sync order: token, device, consent, places, events, routines, task_rules, action_log, plan
```

- **Consent gate.** `Recorder` drops any event whose category is off, the database refuses it
  again (migration `0002`), and the student's manual setting changes reach the rule engine only
  while the Do Not Disturb and ringer category is on.
- **Learning on the phone.** Uploaded events stay on the phone for 56 days as learner history;
  `History` turns them into app sessions, place stays, calendar busy spans and manual actions,
  skipping the app's own changes (tagged `by: app` within 15 s of the app acting).
- **Task rules.** Contexts are (place, 2-hour bucket, calendar busy), any of which may be "any".
  Confidence counts episodes of a context in whose first cell the action was done, matching
  how the engine acts once at the start of an episode. A rule is dropped beside one that
  explains all of its evidence unless it is at least 0.1 more confident (minimum improvement).
- **Rule engine.** Tracks episodes per rule; pending prompts, countdowns and undo windows are
  kept in preferences so they survive the process being killed; a countdown that ran out while
  the phone slept is completed on the next check.
- **Study mode.** Days 1–21 observe only (no plan, no tasks, nothing acts). From day 22 the
  plan shows and tasks act on about half of the days; on the others they are logged as
  withheld. The day choice is a hash of user and date, so it can be checked afterwards.
- **Export and delete.** Export reads every table through RLS with the student's own token.
  Delete goes through the `delete-account` Edge Function, the only place the service key is
  used.
- **Evaluation by simulation.** `SimulationTest` runs simulated students with planted rules at
  noise 0–0.4 and compares the earned-autonomy ladder with never-escalate, fixed-threshold and
  always-from-start policies (results in `docs/evaluation/simulation/`).

## 1. What the system is
Synapse is a Windows PC and Android system joined through one cloud backend. With each user's
consent it records device activity, learns the user's routines and tasks, drafts a detailed
daily plan, and automates tasks on every connected device. Each task has a level: suggest, ask
first or always automate. It supports executive function (planning, keeping time, remembering to
act) and never diagnoses or treats. **[Decided]**

## 2. Principles that shape every part
1. **Consent first.** Nothing is captured outside the categories the user switched on. Each
   category has its own switch and visible logging. **[Decided]**
2. **Raw events stay on the device.** Sessions and summaries upload. Raw location trails never
   leave the phone. **[Decided]**
3. **Learn online, act offline.** Mining, document reading, plan wording and sync run online.
   Triggers, modes, alarms, voice, calls and replanning run on each device from cached rules and
   tomorrow's plan. Cross-device triggers need the network. **[Decided]**
4. **One code path for everyone.** The admin account runs the same build and the same policies
   as every other user and records only the admin's own devices. There is no covert or
   elevated mode. **[Decided]**
5. **Row-level security isolates each user.** No policy, column or role gives any account a
   wider view of another user's data. **[Decided]**
6. **Conditions are the trigger; time is the expectation.** An action fires only when its
   condition is actually met. **[Decided]**
7. **Secrets stay server-side.** Model keys and connector tokens never reach a client.
   **[Decided]**
8. **Official APIs first.** The core automation layer uses official platform interfaces. UI
   automation (accessibility, UI Automation) is a separate, extra layer. **[Decided]**

## 3. System context
```mermaid
flowchart LR
  subgraph Devices
    A[Android app]
    P[Windows PC agent]
  end
  W[Web dashboard]
  subgraph Supabase
    AU[Auth]
    DB[(Postgres + RLS + pgvector)]
    RT[Realtime]
    EF[Edge Functions]
    JOBS[pg_cron + worker]
  end
  LLM[Language model provider]
  CON[Connectors: MCP, OAuth APIs, webhooks, imports]
  A <--> AU
  P <--> AU
  W <--> AU
  A -->|events, sessions| DB
  P -->|events, sessions| DB
  DB <--> RT
  RT <-->|cross-device triggers| A
  RT <-->|cross-device triggers| P
  W --> DB
  JOBS --> DB
  EF --> LLM
  EF <--> CON
  EF --> DB
```

## 4. Components

| Component | Technology | Responsibilities | Tag |
| --- | --- | --- | --- |
| Android app | Kotlin, Jetpack Compose | Consent onboarding; collectors; on-device store and buffer; offline queue; sync client; rule engine; announcer (voice and notification); action executors; geofences; UI | Decided |
| Windows PC agent | C# on .NET suggested, or Electron with Node (open) | Collectors; tray indicator; rule engine; action executors (Wi-Fi, Bluetooth, volume, app launch); sync client | Language open |
| Web dashboard | React, Vite | Sign-in; routines and plan; automation levels and settings; logs; consent; export and delete; the face; guide chat; daily briefs | Decided |
| Backend | Supabase: Postgres, Auth, Realtime, Edge Functions, `pg_cron` | Storage with row-level security; auth; cross-device triggers; scheduled jobs; server-side calls to the model and to connectors | Decided |
| Learning services | See section 7 | Graph updates, rhythm and task mining, place clustering, planning, autonomy policy | Placement proposed |
| Guide | Edge Function over pgvector retrieval | Answers and nudges grounded in the user's own data; model provider open (owner prefers a free one) | Provider open |
| Connectors | MCP client, OAuth adapters, webhooks, imports | Bring outside services in as ordinary events and entities | Decided; Google Calendar first |
| Face | `web/src/face/` | The animated presence shown on the dashboard and in the guide | Built |

### 4.1 Android app
- **Collectors** (each gated by its consent category, see `PRIVACY.md`): usage statistics for app
  use; receivers for screen, power and charging; a location sampler driven by movement;
  Wi-Fi, Bluetooth and headphone state; activity recognition for movement; media sessions;
  alarms; installed apps; call and message metadata; notification metadata, with text as a
  separate opt-in; the calendar store for calendar state.
- **Shaping before storage.** Raw callbacks are collapsed into meaningful events (one session
  instead of many redraws), following the sieve pattern in `HOPE_REFERENCE.md`. Password
  fields, the lock screen and banking and money apps are skipped, as in Hope's `ActionRules`.
- **Local store.** Encrypted on-device database (the SQLCipher pattern from Hope). The upload
  queue lives here and survives restarts and loss of connection. **[Proposed]**
- **Visible logging.** A persistent notification shows when recording is on. **[Decided]**
- **Rule engine and executors.** Described in section 8.

### 4.2 Windows PC agent
Same shape as the Android app: collectors for active application and window title, start-up,
shut-down, sleep, wake, lock, idle versus active (presence only, never keys), battery, networks
and devices, running and installed programs, file names opened, media, and microphone or camera
in use. A tray icon shows when recording is on. **[Decided]** The agent runs the same rule
engine contract as Android, with executors for the actions Windows allows.

**[Built 2026-12-02, not yet run against Supabase]** `pc/`: C# .NET 8 tray app. All nine PC
categories (the ninth is the screen companion), an SQLite queue, DPAPI-protected session,
upload in the phone's order; a switch turned off on the web is adopted before consent is pushed.
- **Triggers in.** Over Realtime (`device_triggers`, migration 0005) with a one-minute poll as
  fallback; each is announced by voice, a chime and a corner card (Yes / Not now, or 30 s with
  Cancel for "always"), run through official interfaces (Core Audio, Windows radios, media
  session, Start-menu launch, lock, the notifications switch, documents in the user's folders,
  http(s) links) and closed with its outcome.
- **PC rule engine** (`Engine/PcEngine.cs`). Pulls the tasks whose `condition.event` is a PC
  event (`pc_locked`, `pc_unlocked`, `pc_idle`, `pc_active`, `meeting_start`) every 10 minutes
  and caches them locally. The recorder raises each event it queues (so only consented
  categories can trigger anything); a task that holds (2-hour slot, calendar busy from
  `calendar_events`, place from the phone's last `place` event, dependencies from
  `action_log`) runs here at its level or becomes a `device_trigger` for its target. Offers and
  outcomes go to `action_log` (queued offline); outcomes move the task on the same autonomy
  ladder as the phone, written back to `task_rules`. A 20-minute cooldown per task stops idle
  and active from flapping.
- **PC learning** (`Engine/PcLearner.cs`). Once a day, the routine miner over the PC's app use
  (kept 56 days on the PC) by weekday x hour; routines upload with name-based ids
  (`pc_app:<process>`), and those that stop passing are marked inactive.
- **Devices and folders.** Bluetooth devices connecting (a `DeviceWatcher`), removable drives,
  and a weekly folder-name outline.
- **Screen companion** (`Companion/`), section 12.

### 4.3 Web dashboard
**[Built 2026-12-02]** `web/`: Vite, React and TypeScript with supabase-js and the user's own
session; it never holds a service key. Pages: Today (brief, plan merged with classes and
calendar, done today), Tasks (levels, ceilings, verdicts, dependencies, adding a task for any
device), Activity (action log and triggers), Devices (send now, remove, consent off), Guide
(chat beside the face, briefs), Documents (upload, classes, Google Calendar), Account (export,
delete, brief times, sound). Lists stay live through Realtime. Edits to a task or routine set
`edited_at`, and the device that owns the row adopts them before pushing its own state; a
consent switch turned off here is adopted by each device if newer than its own last change.

### 4.4 Full Android build
**[Built 2026-12-02]** A `synapse` product flavour beside the FYP's `fyp` flavour. Code that
differs sits behind `EditionApi` (per-flavour `object Edition`) or `BuildConfig.FULL`, so the
FYP build keeps exactly its own categories, actions and manifest. The full build adds the
remaining Android collectors and actions and a second engine, `WideEngine`, for every task the
FYP engine does not run (user-made, aimed at another device, triggered by a phone state or
class times, or using a newer action). `WideSync` adopts web edits and consent changes, pushes
ladder changes, pulls tasks, dependencies and timetable slots, and exchanges triggers every
minute. Actions that need a screen and are not allowed from the background are offered as a
notification tap. WhatsApp and Telegram messages go through `ChatSender`, an accessibility
service scoped to those two apps (an app with an enabled accessibility service may open a
screen from the background); it opens the chat with the user's text and presses Send.

### 4.5 Edge Functions and jobs
**[Written 2026-12-02, type-checked, not deployed]** `backend/functions/`: `guide`, `brief`,
`read-document`, `google-connect`, `google-callback`, `calendar-sync`, `companion`,
`delete-account`. Each checks the caller's token and reads and writes with the user's own
client, except where a write is reserved for the server (guide replies, briefs, connector rows
and tokens). The model sits behind `_shared/llm.ts`: `LLM_PROVIDER=anthropic` (official SDK,
structured outputs) or `openai_compatible` (any free tier). `backend/cron/schedules.sql`
schedules briefs hourly, calendar sync every 30 minutes and trigger expiry every 5, through
pg_net with secrets from Vault.

## 5. Data flow

### 5.1 Capture and upload
1. A collector emits a raw observation if its consent category is on.
2. The sieve turns it into an event or session and writes it to the local store.
3. A batch uploader sends events to Postgres when a connection exists. Each event carries a
   client-generated id so a retry cannot create a duplicate. **[Proposed]**
4. The database refuses an event whose category is not enabled for that user (`DATA_MODEL.md`).

### 5.2 Learn, plan, cache
1. Scheduled jobs update the graph, mine rhythms and tasks, and build tomorrow's plan.
2. The result is written as versioned rows: rhythms, rules, plan.
3. Each device pulls the current rule set and plan, stores them locally, and acts from that
   copy. **[Proposed]**

### 5.3 Act on a device
The rule engine on that device evaluates conditions against live context, applies the task's
level, announces, waits for a cancel if the level requires it, runs the action and logs it.
This works with no network.

### 5.4 Cross-device trigger
Example: the phone reaches the library and the PC opens study apps.
1. The phone's rule fires and writes a row to a `device_triggers` table. **[Proposed]**
2. Realtime delivers that row to the user's other devices. Because delivery follows row-level
   security, only the same user's devices receive it.
3. The PC agent checks the trigger against its cached rules, applies the task's level, acts and
   logs the result. The trigger row records delivery and an expiry so a late trigger does not
   fire hours afterwards.
4. Cross-device delay is measured from the phone's firing time to the PC's action time.

## 6. Sync and conflicts **[Proposed]**
- **Events are append-only.** They carry the device's own timestamp and a server receive time,
  so clock skew can be seen and corrected in analysis.
- **Rules and plans are server-authored and versioned.** A device never edits them directly.
  A user's change in the dashboard writes a new version, and devices pull it.
- **Local overrides are events.** If the user cancels or undoes an action on a device, that is
  an event the server reads when it recomputes the task's level.
- **No two-way file sync.** Synapse syncs its own records, not the user's files.

## 7. Learning services
| Service | What it does | Runs | Tag |
| --- | --- | --- | --- |
| Place finder | Clusters location readings into named places (DBSCAN) | On the phone, so raw trails stay there | Proposed placement |
| Graph updater | Strengthens co-occurrence edges, decays old ones | Server job | Decided concept |
| Rhythm miner | Periodic first (weekday, hour, place), then sequential patterns (PrefixSpan), then contextual | Server job | Decided concept |
| Task learner | Finds tasks from the user's own manual changes using association rules (support, confidence, minimum observations) | Server job | Proposed from the FYP design |
| Recency weighting | Gives recent records more weight with a half-life | In the miners | Decided concept |
| Planner | Fixed events first, routines by learned time, replans when the user runs late | Server builds the day; device replans | Decided concept |
| Autonomy policy | Moves each task between suggest, ask first and always from the user's answers | Server | Proposed from the FYP design |
| Document reader | Extracts routines from a timetable the user provides, for review | Edge Function with a model | Decided concept |

Times in a plan come from data, never from the language model. The model may word a plan
item but never sets a time. **[Decided]**

## 8. Automation engine
- **Rule shape.** Event, condition, action, level, and optional preconditions. Rules reach a
  device already compiled for its platform. **[Proposed]**
- **Dependencies.** Tasks that need an earlier task form a graph ordered by topological sort.
  Dependants wait for their preconditions. If a precondition never happens the dependant
  expires or moves, and the user is told. **[Decided]**
- **Levels.** Suggest shows the rule and does nothing. Ask first announces and waits. Always
  acts after a warning. Voice (on-device text to speech) and a notification come before
  anything that interrupts, unless the task is set to always. Every action is logged.
  **[Decided]**
- **Never.** Payments, passwords, and any action the platform does not allow through an
  official interface in the core layer. **[Decided]**
- **Core actions:** scheduled messages and email, calls the app dials, calendar meetings with
  links, modes (Do Not Disturb, ringer, brightness, notification hiding, app launch; on
  Windows also Wi-Fi, Bluetooth, volume), geofence triggers, and detailed alarm labels.
  **Extended actions:** messaging-app scheduling and multi-step tasks through accessibility and
  UI Automation. Core guarantees every objective; extended is extra. **[Decided]**

## 9. Security
- **Authentication:** Supabase Auth. Each device registers in `devices` after sign-in.
- **Authorisation:** row-level security on every user table, using `(select auth.uid())`.
  Edge Functions act as the user or, where a server action is needed, check ownership first.
- **Secrets:** model keys, connector client secrets and access tokens live only in server
  settings or a server-side vault, never in a client or a git-tracked file. **[Decided]**
- **In transit:** TLS everywhere. **At rest on devices:** encrypted local store.
- **No admin bypass:** no role, policy or function gives staff or the admin account access to
  other users' rows. Operational access to the database is a separate concern and is logged.
  **[Decided]** for the rule; **[Proposed]** for the operational detail.
- **Visible logging** on both clients, and the user can read what was captured.

## 10. Platform constraints to design around
These came from research during the project and should be re-checked against current Android
and Windows documentation before the build depends on them.
- **Do Not Disturb.** Changing or reading it as an app needs the user to grant notification
  policy access. The system broadcast for changes reaches apps that hold that access.
  Whether ringer-mode changes can also be observed was not confirmed.
- **Exact alarms.** On recent Android versions, exact-alarm permission is not granted by
  default. Alarm-clock style alarms and inexact alarms are alternatives.
- **Background starts.** Android restricts starting activities from the background, so "app
  launch" is not a reliable automation on Android. Treat it as best effort, with a
  notification the user taps.
- **Background work limits.** Trigger delay depends on the phone maker's battery rules. The
  evaluation records trigger delay as a result.
- **Accessibility service.** Allowed for the extended layer only, behind its own consent, with
  the sensitive-field skips. It is not required for the core layer.
- **Distribution.** Direct installation avoids store review for the study. A public release
  would meet store policy on accessibility, location and background use, and Google's
  verification for sensitive scopes.

## 11. Connectors **[Decided; built 2026-12-03 for feeds, JSON, webhooks, MCP, imports]**
Built: `backend/functions/_shared/connectors.ts` reduces every source to happenings (key,
start, end, title) and saves them: calendars into `calendar_events` (window replaced on each
pull), the rest into `events` (type `connector`, stable `client_event_id` so re-pulls never
duplicate, `connector_account_id` for cascade on unlink). `connector-link` creates accounts
and switches the consent on; `connector-pull` runs every 30 minutes; `connector-webhook`
authenticates by per-account secret hash; `import-data` takes uploaded exports. All outbound
fetches go through `safeFetch` (https, public addresses only, manual redirects, time and size
caps). MCP uses the Streamable HTTP transport: initialize, notifications/initialized, then one
`tools/call`; the result's structured content or JSON text is mapped like any JSON source.

Four routes bring outside services in: an MCP client; a generic OAuth and API adapter that
pulls on a schedule; webhooks and feeds posting to a per-user endpoint; and import of the
user's own data export. Each is its own consent category, read-only, and takes the least data
that shows a routine (times and categories, not message bodies). Tokens stay server-side.
Disconnecting stops collection and offers to delete that connector's data. Google Calendar is
the first demonstrated connector. Details in `PRIVACY.md`.

## 11a. Replanning, briefs on the phone, level history, retrieval (built 2026-12-03)
- **Replanning** is on the phone, where the evidence is: `learn/Replan.kt` (pure, tested) and
  `wide/Replanner.kt` (every 5 minutes from the collector loop; started = the block's activity
  seen since 15 minutes before its start, or the user at its place). Upload is
  `plans.replanned_items` via the normal sync; `dayContext` passes changes to the guide and briefs.
- **Briefs** are pulled by `WideSync` and announced by `wide/Briefs.kt`; Today draws
  `ui/Terrain.kt` (raised-cosine hills per block, calendar weight 1, routines by confidence).
- **Level history** is a trigger on `task_rules` (AFTER insert or update of level), so every
  client's ladder moves are captured without client code.
- **Retrieval**: `embed` (hourly) keeps `embeddings` in step with briefs and the timetable;
  `guide` embeds the question and calls `match_embeddings` under the user's own token.

## 11c. Presence (2026-12-03)
A heartbeat rather than Realtime Presence: every client already speaks PostgREST, the phone
has no socket client, and `devices` is already owner-scoped. Clients call
`rpc/device_heartbeat` (PC `Net/DevicePresence.cs` every 60 s, ttl 150; phone
`wide/DevicePresence.kt` from the collector loop every 2 min, ttl 300; web
`lib/presence.ts` every 60 s, ttl 150) and `rpc/device_offline` on sign-out, sleep, quit and
tab close (keepalive fetch). Server time decides; online = `online_until > now()`. The web
Devices page follows `devices` over Realtime; the PC and phone lists refresh every 30 s.

## 11b. Sign-in (full product adds Google, 2026-12-03)
Supabase Auth, email and password everywhere; the full product adds its Google provider:
- **Web:** `supabase.auth.signInWithOAuth({ provider: 'google' })`, returning to the dashboard.
- **Android (synapse flavour):** Credential Manager `GetSignInWithGoogleOption` with the web
  OAuth client id and the SHA-256 of a random nonce; the ID token and raw nonce go to
  `/auth/v1/token?grant_type=id_token` (`edition/GoogleAuth.kt`, `SupabaseApi.signInWithIdToken`).
- **PC:** `/auth/v1/authorize?provider=google` with a PKCE S256 challenge, redirect to a
  loopback listener on 127.0.0.1:53682, then `/auth/v1/token?grant_type=pkce` (`Net/GoogleSignIn.cs`).

## 12. Guide and later phases
- **Guide.** An Edge Function retrieves from the user's own graph and events, builds a small
  context, and calls the model. Only the retrieved context is sent, never the whole store.
  The provider is open, and the owner prefers a free one; its data terms must be checked
  before any user data reaches it.
- **Daily briefs [Built 2026-12-02].** A morning brief and an end-of-day report built from the
  user's consented data by the `brief` function, shown on the dashboard. The Android
  notification and the terrain drawing are still to come.
- **Screen companion [Built on the PC 2026-12-02].** `WindowReader` reads the window the user
  was last working in through Windows UI Automation (control names and plain field values,
  password fields left out) unless it is on the never-read list (lock screen, secure desktop,
  private windows, banking, payment and sign-in titles, password managers, the agent, the
  owner's screen-lock tools). The `companion` function checks the `screen_companion` switch,
  masks digit runs, and returns what the user is doing, next steps, searches and, on "do it", a
  plan filtered to steps on controls present in the text. `StepRunner` carries out a plan only
  on Run (press, fill a plain field, focus, open an https link), re-checking the window before
  each step; Stop cancels; runs are logged. Nothing is stored. The card's orb shows idle,
  looking, thinking and private. See `PROJECT_CONTEXT.md` section 8b.
- **Extended automation [Built 2026-12-02].** Android: WhatsApp and Telegram through
  `ChatSender` (above). Windows: multi-step tasks in other apps through the companion's plans.

## 13. Repository layout and build order
```
android/    Kotlin app: flavours fyp (the FYP) and synapse (full product)
web/        React dashboard, the face
pc/         Windows agent (C# .NET 8)
backend/    migrations, Edge Functions, cron jobs, tests
docs/       living docs, dissertation, diagrams
```
Build order from the scope document, chosen so a late stage can be cut without sinking the
product: (1) Android collection and consent, (2) routine learning, (3) daily plan,
(4) condition-triggered automation, one type first, (5) web dashboard, (6) Windows agent and
cross-device triggers, (7) passive signals, documents, alarms and connectors, (8) extended
automation and the screen companion.

The final year project covers steps 1 to 4 on Android only (`fyp/FYP_PROJECT_DEFINITION.md`).
Build those steps so a second device can join later: every table carries a `device_id`, rules
are compiled per platform, and the sync contract in section 6 does not assume one phone.

## 14. What to measure
The architecture should emit what the evaluation needs: prediction and plan accuracy (start-time
and duration error, coverage), acceptance, cancellation and undo by level, false triggers,
trigger delay, cross-device delay, document-extraction accuracy, firing with no network, and
results with and without passive signals and calendar data. `DATA_MODEL.md` lists the tables
that hold each.

## 15. Open decisions
1. **PC agent language.** C# on .NET (direct Windows API access) or Electron with Node (reuses
   React; recorded 2026-10-26, C# suggested 2026-11-24).
2. **Supabase tier.** Free is 500 MB. Heavy logging needs Pro unless only sessions and
   summaries upload.
3. **Model provider.** Free is preferred. It needs vision only for the screen companion. Its
   data terms must suit the data it receives.
4. **Product name.** "Synapse" is a working title.
5. **Ethics approval** for any study with participants.
6. **Embedding size.** `embeddings.embedding` is `vector(1536)`; confirm it against the chosen
   embedding model before indexing.
