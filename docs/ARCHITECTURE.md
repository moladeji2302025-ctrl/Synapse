# Architecture

Living doc. Update it every build. Companion docs: `DATA_MODEL.md` (tables and data shapes) and
`PRIVACY.md` (what is recorded, where it goes, and the rules). Product scope:
`synapse-product/SYNAPSE_FULL_SCOPE.md`. Decisions and status: `PROJECT_CONTEXT.md`.

**How to read the tags.** **[Decided]** comes from the owner's decisions in `PROJECT_CONTEXT.md`
or the scope document. **[Proposed]** is a design choice made while writing this document; it
is the working default until the owner confirms or changes it. Nothing here is built yet beyond
`backend/migrations/0001_init.sql` and `web/src/face/`.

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

### 4.3 Web dashboard
Reads and writes through Supabase with the user's own session. It never holds a service key.
It is where the user reviews routines and the plan, sets each task's level, reads the action
log, switches consent categories, and exports or deletes their data.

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

## 11. Connectors **[Decided]**
Four routes bring outside services in: an MCP client; a generic OAuth and API adapter that
pulls on a schedule; webhooks and feeds posting to a per-user endpoint; and import of the
user's own data export. Each is its own consent category, read-only, and takes the least data
that shows a routine (times and categories, not message bodies). Tokens stay server-side.
Disconnecting stops collection and offers to delete that connector's data. Google Calendar is
the first demonstrated connector. Details in `PRIVACY.md`.

## 12. Guide and later phases
- **Guide.** An Edge Function retrieves from the user's own graph and events, builds a small
  context, and calls the model. Only the retrieved context is sent, never the whole store.
  The provider is open, and the owner prefers a free one; its data terms must be checked
  before any user data reaches it.
- **Daily briefs.** A morning brief and an end-of-day report built from the user's consented
  data, shown on the dashboard and as an Android notification. Nothing leaves the app.
- **Screen companion (later).** The PC agent reads the screen on the device and sends extracted
  text, not raw screenshots, to a server-side function. It has its own consent category, a
  visible indicator, and the same sensitive-field skips. See `PROJECT_CONTEXT.md` section 8b.

## 13. Repository layout and build order
```
android/    Kotlin app            (not yet created)
web/        React dashboard, the face
pc/         Windows agent         (not yet created)
backend/    migrations, Edge Functions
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
