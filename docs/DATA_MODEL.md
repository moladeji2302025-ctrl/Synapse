# Data model

Living doc. Update it every build. Source of truth for what is built: `backend/migrations/`.
Companion docs: `ARCHITECTURE.md` and `PRIVACY.md`.

**How to read the tags.** **[Built]** is in `0001_init.sql`. **[Planned 0002]** is already listed
in `PROJECT_CONTEXT.md` as the next migration. **[Proposed]** is a design choice made while
writing this document, to be confirmed by the owner.

## 1. Conventions
- Every user-owned table has `user_id uuid not null references auth.users (id) on delete
  cascade`. Deleting a user deletes all of their rows.
- Row-level security is on for every user-owned table. A row is visible and writable only when
  `user_id` equals the signed-in user. There is no admin policy. **[Built]**
- Time is `timestamptz`. Flexible payloads are `jsonb`.
- Semantic and procedural memory use `bigint` identity keys; devices use `uuid`.
- **Raw device events do not all upload.** Raw location trails and raw callbacks stay on the
  device. What reaches these tables is sessions, summaries, named places and consented events
  (`PRIVACY.md`, section 3).

## 2. Entity overview
```mermaid
erDiagram
  USER ||--o{ DEVICE : signs_in_from
  USER ||--o{ CONSENT_SETTING : sets
  USER ||--o{ CONSENT_AUDIT : "change history"
  USER ||--o{ EVENT : produces
  DEVICE ||--o{ EVENT : records
  USER ||--o{ ENTITY : has
  ENTITY ||--o{ EDGE : src
  ENTITY ||--o{ EDGE : dst
  USER ||--o{ RHYTHM : learns
  RHYTHM ||--o{ SUGGESTION : proposes
  USER ||--o{ PLAN : "one per date"
  USER ||--o{ EMBEDDING : retrieval
  USER ||--o{ PLACE : names
  USER ||--o{ AUTOMATION_RULE : owns
  AUTOMATION_RULE ||--o{ RULE_DEPENDENCY : needs
  AUTOMATION_RULE ||--o{ RULE_LEVEL_HISTORY : moves
  AUTOMATION_RULE ||--o{ ACTION_LOG : runs
  DEVICE ||--o{ DEVICE_TRIGGER : "source and target"
  USER ||--o{ CONNECTOR_ACCOUNT : links
  USER ||--o{ BRIEF : receives
```

## 3. Built tables (`0001_init.sql`) **[Built]**

| Table | Purpose | Key columns |
| --- | --- | --- |
| `devices` | Devices the user signed in from | `id`, `user_id`, `platform` (android, pc, web), `name`, `last_seen` |
| `consent_settings` | One row per user and category | `(user_id, category)` primary key, `enabled` (default false), `updated_at` |
| `consent_audit` | History of every consent change | `id`, `user_id`, `category`, `enabled`, `at` |
| `events` | Episodic memory: consented actions | `id`, `user_id`, `device_id`, `ts`, `type`, `app`, `title`, `payload`, `context` |
| `entities` | Semantic memory nodes | `kind` (app, person, place, file, topic, task, time_bucket), `label`, `meta`; unique per user, kind and label |
| `edges` | Weighted links between entities | `src`, `dst`, `relation` (co_occurs, follows, in_context), `weight`, `count`, `last_seen` |
| `rhythms` | Procedural memory: mined patterns | `pattern_type` (periodic, sequential, contextual), `descriptor`, `confidence`, `support` |
| `suggestions` | A rhythm proposed to the user | `rhythm_id`, `status` (proposed, accepted, dismissed, settled), `kept_count` |
| `plans` | A day's plan | `plan_date` (unique per user), `items` (ordered time blocks), `generated_at` |
| `embeddings` | Retrieval memory for the guide | `source`, `source_id`, `content`, `embedding vector(1536)` |

Indexes built: events by `(user_id, ts)` and `(user_id, type, ts)`; edges by `(user_id, src,
weight desc)`; rhythms by `(user_id, confidence desc)`.

## 4. Fixes made in `0002` **[Written 0002, untested until a Supabase project exists]**
Items 1 to 8 are in `backend/migrations/0002_harden.sql`. Items 9 and 10 are not yet written.
Item 6 is implemented as an immutable function `consent_category_valid()` with a check
constraint (so `connector_<name>` stays open-ended) instead of a lookup table. Item 2 needed a
new required column, `events.category`, set by the client; the trigger refuses the insert unless
that category is enabled for the user. The migration also adds a payload check that rejects
password, PIN, card, clipboard and typed-text keys, and keeps notification `text` behind the
`notifications_text` category. It assumes an empty database.

1. **Owner-scoped foreign keys.** A user can currently point a row at another user's row, for
   example an event at someone else's device, or an edge between two other users' entities.
   Add `unique (user_id, id)` to `devices`, `entities`, `rhythms` and referenced tables, and
   use composite foreign keys such as `(user_id, device_id) references devices (user_id, id)`.
   For `on delete set null` use the column-list form so only `device_id` is cleared (needs
   Postgres 15 or later; confirm on the Supabase project).
2. **Consent enforced on event inserts.** An insert is refused unless the user has the matching
   category enabled. Use a function `event_category(type)` and either a `with check` clause or
   a `before insert` trigger that raises. This makes the database, not just the app, the gate.
3. **Trigger-written, append-only `consent_audit`.** Clients may read their own rows but may
   not insert, update or delete them. A trigger on `consent_settings` writes the audit row, so
   the history cannot be edited from a client.
4. **`(select auth.uid())` in policies**, so Postgres evaluates it once per query.
5. **`user_id` indexes** on tables that lack one (`devices`, `consent_settings`,
   `consent_audit`, `suggestions`, `plans`, `embeddings`).
6. **Consent categories.** The `0001` comment lists `typing` and `screen_content`, which the
   standing rules forbid or place under a separate later consent. Replace it with the
   category list in section 6, enforced by a check constraint or a lookup table. **[Proposed]**
7. **Event types.** The `0001` comment lists `input`. Replace it with `presence` (idle or
   active, never keys). Add a check constraint listing allowed types. **[Proposed]**
8. **Idempotent upload.** Add `client_event_id uuid` and `unique (user_id, device_id,
   client_event_id)` so a retried batch does not duplicate events. **[Proposed]**
9. **Clock handling.** Keep `ts` as the device time and add `received_at` as the server time.
   `created_at` already exists and can serve as `received_at`. **[Proposed]**
10. **Vector index.** Add an HNSW or IVFFlat index on `embeddings.embedding` after the
    embedding size is fixed. **[Proposed]**

## 4a. Learning tables (`0004_learning.sql`) **[Written for the FYP, untested until a Supabase project exists]**
The FYP app learns and acts on the phone; these tables receive its results for the student's
records and for the evaluation. Ids are chosen on the phone (name-based UUIDs for routines and
tasks, so re-learning keeps them) and rows are upserted on `id`.

| Table | Key columns |
| --- | --- |
| `routines` | `activity` (`app:<package>` or `place:<place id>`), `weekday` (ISO), `hour`, `place_id`, `support`, `confidence`, `count`, `median_minute`, `median_duration_min`, `active`, `verdict` (confirmed, rejected), `updated_at` |
| `task_rules` | `action` (dnd_on, dnd_off, ringer_silent, ringer_vibrate, ringer_normal), context `place_id` / `bucket` / `calendar_busy` (null = any), `source` (learned, seeded), `support`, `confidence`, `count`, `level`, `max_level` (the student's cap), `accepted`, `rejected`, `observed`, `locked_until`, `active`, `verdict` |
| `action_log` | `rule_id`, `device_id` (owner-scoped foreign keys, set null on delete), `action`, `level`, `outcome` (suggested, asked, announced, accepted, rejected, cancelled, executed, undone, expired, failed, withheld, manual), `condition_met_at`, `at`, `place_id`, `study_day`, `automation_on` |
| `plans` (new columns) | `study_day`, `automation_on`; the morning plan's `items` hold `start`, `end`, `label`, `source` (calendar, routine), `routine_id`, `confidence` |

The phone keeps the same three tables in Room (`learn/Store.kt`) with an `uploaded` mark, so
everything works offline and uploads later. Task rules upload before the log, since a log row
may only name a rule the server already has.

## 5. Full product tables (`0005`, `0006`) **[Written, untested until a Supabase project exists]**
Every table has `user_id`, owner-only row-level security and cascade deletion like the others.
The full product reuses the FYP's `task_rules` and `action_log` rather than a separate
`automation_rules` table.

| Table | Purpose | Key columns |
| --- | --- | --- |
| `device_triggers` (0005) | One device asks another of the same user to act; Realtime | `source_device_id`, `target_device_id`, `rule_id`, `action` (`action_valid`), `params` (`params_safe`), `level`, `created_at`, `expires_at` (10 min), `delivered_at`, `done_at`, `outcome` (executed, cancelled, rejected, failed, expired) |
| `rule_dependencies` (0005) | A task waits for another | `rule_id`, `needs_rule_id`, `expires_after_s`; cycles refused |
| `task_rules` (0006 columns) | Tasks from any source on any device | `source` + `user`; `action` from `action_valid`; `target_device_id` (null = the device that learned it); `params`; `condition` (`{"event": ...}`: arrive, leave, headphones_on/off, charging, class_start, class_end, pc_locked, pc_unlocked, pc_idle, pc_active, meeting_start); `edited_at` (set by the web; the owning device adopts it) |
| `routines` (0006 column) | | `edited_at`; PC routines use `activity` `pc_app:<process>` |
| `documents` | Files the user gives (timetables, outlines); the file is in Storage | `name`, `kind`, `storage_path` (must start with `<user id>/`), `mime`, `size_bytes` (≤ 20 MB), `status`, `extracted` |
| `timetable_entries` | Classes read from a document or typed in | `document_id`, `title`, `code`, `weekday`, `start_time`, `end_time` (> start), `location`, `kind`, `active` |
| `connector_accounts` | A linked service (Google Calendar) | `provider`, `account_label`, `status`, `last_sync`; clients may read and delete, not insert or update |
| `connector_tokens` | Its tokens | No client privilege at all; Edge Functions only |
| `calendar_events` | Events pulled from a linked calendar | `account_id`, `external_id`, `title`, `starts_at`, `ends_at`, `all_day`, `location`, `busy`; refused without calendar consent; deleted when it goes off |
| `guide_messages` | The guide chat | `role` (user, assistant), `content`; a restrictive policy lets clients write only `user` |
| `briefs` | Morning brief and end-of-day report | `brief_date`, `kind`, `content`, `data`; written by the function only |
| `user_settings` | Time zone and brief times | `timezone`, `morning_brief`, `evening_brief`, `briefs_on` |

Checks shared by `task_rules` and `device_triggers`: `action_valid` (one list of phone and PC
actions, plus `whatsapp_send` and `telegram_send`), `params_safe` (never password, pin,
passcode, cvv, card_number, command, script, shell, args, arguments, payment, amount), links
http(s) only, and `message_params_valid` (a message names one recipient, 3–64 characters, and
1–1000 characters of the user's text). New event types: `device`, `drives`, `folders`,
`companion`. Storage bucket `documents` (private, 20 MB) with policies by the first folder name.

`0007_remaining.sql` **[Written, untested until a Supabase project exists]**:

| Table / change | Purpose | Key fields |
|---|---|---|
| `plans` + | The day as the phone replanned it | `replanned_items` (array; each item has `state` planned/started/moved/skipped and `planned_start`), `replanned_at` |
| `rule_level_history` | Why a task's level moved; trigger-written, owner read-only | `rule_id`, `from_level`, `to_level`, `reason` (learned, threshold, cancel, user), `at` |
| `connector_accounts` + | Providers `google_calendar` (one per user, partial unique index), `ics_feed`, `json_api`, `webhook`, `mcp`, `import` | `config` (visible, never secrets: field mapping, tool name), `last_error` |
| `connector_tokens` + | Still unreadable by clients | `endpoint` (https only), `secret` (API token, or the webhook secret's SHA-256) |
| `events` + | Tie connector data to its account | `connector_account_id` (cascade on unlink) |
| `export_jobs` | A record of each export | `client`, `status`, `tables`, `rows` |
| `embeddings` + | Retrieval for the guide; server-written only | `source` (event, note, brief, document, timetable), `source_ref` (unique per user and source), HNSW cosine index, `match_embeddings(query, k)` |

`0009_presence.sql` **[Applied 2026-12-03]**: `devices.online_until`; `device_heartbeat(device,
ttl_seconds)` (sets `last_seen` and `online_until` from the database clock, 30 s to 15 min, own
devices only) and `device_offline(device)`; `devices` added to the Realtime publication.

`0008_onboarding.sql` **[Written, untested]**: `profiles` (one row per user; owner RLS):
`first_name`, `last_name`, `university`, `course`, `year_of_study` (1–6, postgrad, other),
`needs` (subset of planning, timekeeping, remembering, starting, focus, other), `wake_time`,
`sleep_time`, `devices` (subset of android, pc, web), `onboarded_at` (null shows onboarding).

Turning a `connector_<type>` category off deletes its events (trigger), as calendar consent
does for `calendar_events`.

Notes:
- **Autonomy.** The acceptance estimate is computed from the counts,
  `(accepted + 1) / (accepted + rejected + 2)`, and is not stored. A task moves to ask first
  after three observed events and to always when the estimate is at least 0.85 with at least six
  answers; a cancel or undo drops it one level and sets `locked_until` a week ahead. The phone
  and the PC run the same ladder and write it back to `task_rules`.
- **`action_log`** is the source for acceptance, cancellation, false-trigger and trigger-delay
  results. Companion runs are logged with `action` `companion_steps`.
- **`device_triggers`** carries cross-device delay: `created_at` to `done_at`; the sending device
  logs the outcome in `action_log`.

## 6. Consent categories **[Proposed]**
One list, used by `consent_settings`, the event check, the on-screen switches and the audit.

| Platform | Category | Covers |
| --- | --- | --- |
| Android | `app_use` | Foreground app and recents, as sessions |
| Android | `screen_state` | Screen on and off, unlocks |
| Android | `device_power` | Start-up, shut-down, charging, battery |
| Android | `notifications_meta` | Which app notified and when; no text |
| Android | `notifications_text` | Notification text, a separate opt-in; one-time codes never stored |
| Android | `location` | Position readings, clustered into named places on the phone |
| Android | `nearby_devices` | Wi-Fi, Bluetooth, headphones |
| Android | `movement` | Still, walking, vehicle |
| Android | `media` | Media playing |
| Android | `alarms` | Alarms set |
| Android | `installed_apps` | Which apps are installed |
| Android | `call_sms_meta` | Call and message metadata; no content |
| Android | `interruption_settings` | Do Not Disturb and ringer changes (the FYP task learner's input) |
| PC | `pc_active_window` | Active application and window title |
| PC | `pc_power_state` | Start-up, shut-down, sleep, wake, lock |
| PC | `pc_presence` | Idle versus active; never keys |
| PC | `pc_programs` | Running and installed programs |
| PC | `pc_files` | Names of files opened and folder structure; no contents |
| PC | `pc_network_devices` | Networks and devices connected |
| PC | `pc_media` | Media playing |
| PC | `pc_av_in_use` | Whether the microphone or camera is in use; never captured |
| Shared | `calendar` | Calendar entries read for state and fixed events |
| Shared | `connector_<name>` | One category per linked service, for example `connector_google_calendar` |
| PC | `screen_companion` | The screen companion reading the window being worked in, as text; its own switch, visible while on |

Never a category, on any account: typing, clipboard contents, passwords, PINs, card numbers.

## 7. Data shapes **[Proposed]**
- **`events.context`** — `{weekday, hour, month, place_id, charging, calendar_state, device_platform}`.
- **`events.payload` by type** — `app_use`: `{package, started, ended}`; `place`: `{place_id,
  entered | left}`; `calendar`: `{state, minutes_to_next}`; `notification`: `{package}` and
  `{text}` only when `notifications_text` is on. Nothing in `payload` may hold typed text,
  clipboard content or a credential.
- **`rhythms.descriptor`** — periodic: `{weekday, hour, place_id, action_or_app}`; sequential:
  `{a, b, within_s}`.
- **`plans.items`** — ordered blocks `{start, end, label, source: calendar | rhythm, rhythm_id,
  confidence}`. Times come from data, never from the language model.
- **`automation_rules.conditions`** — a list such as `{place_id, weekday, time_bucket,
  calendar_state}`; **`action`** — `{type, params}` with a type from the platform's allowed
  list (`dnd_on`, `ringer`, `alarm`, and so on).

## 8. Volume and retention
- **What uploads.** Sessions, summaries, named places and consented events, not raw streams.
- **Estimate.** Daily rows per user multiplied by average row size gives bytes per user per
  day; multiply by users and days. As an illustration only, 100 rows a day at about 400 bytes
  is 40 KB a day, so 30 users for 90 days is about 108 MB before indexes. Measure real row
  sizes in the pilot before relying on this against the 500 MB free tier.
- **Retention.** Raw events are not kept on the server beyond what learning needs. A rolling
  window with summaries kept longer is the working default. **[Proposed]** The user can delete
  any category's data, or everything, at any time.

## 9. Export and deletion
- **Export.** One job gathers every user-owned table into a downloadable archive (JSON per
  table) and records the request in `export_jobs` (built on the web; the phone and PC export
  the same tables).
- **Delete.** Deleting the user cascades through every table. A narrower delete removes one
  category's events, or one connector's data and tokens. Deleting a rule keeps its history only
  as long as the user's retention choice allows.
- **Withdrawal.** Turning a category off stops new capture at once and offers to delete what
  that category already stored.

**As built in the FYP app.** Export reads every user table through PostgREST with the user's
own token (so RLS limits it to their rows), adds what only the phone holds (raw location
readings and unsent events), and shares one JSON file. Delete calls the `delete-account` Edge
Function, which deletes the auth user (cascading through every table), then wipes the phone.

## 10. Evaluation data
| Result | Where it comes from |
| --- | --- |
| Plan accuracy (start-time error, coverage) | `plans.items` against `events` for that date |
| Rhythm precision and recall | `rhythms` against user-confirmed routines (`suggestions`) |
| Acceptance, cancellation, undo by level | `action_log`, `rule_level_history` |
| False triggers and trigger delay | `action_log` (`condition_met_at`, `executed_at`) |
| Cross-device delay | `device_triggers` with the target's `action_log` |
| Offline firing | `action_log` entries made while the device had no connection, uploaded later |

FYP mapping: routine precision and recall from `routines.verdict`; task-rule precision from
`task_rules.verdict`; acceptance, cancellation and undo by level from `action_log.outcome` and
`level`; trigger delay from `condition_met_at` to the `executed` row's `at`; automation-on
versus automation-off days from `action_log.automation_on` and `plans.automation_on`;
simulation results in `docs/evaluation/simulation/`.

## 11. Migration plan
| Migration | Content |
| --- | --- |
| `0001` | Initial schema **[Applied 2026-12-03]** |
| `0002` | Hardening from section 4 **[Applied 2026-12-03]** |
| `0003` | `places` **[Applied 2026-12-03]** |
| `0004` | FYP learning tables: `routines`, `task_rules`, `action_log`, study fields on `plans` **[Applied 2026-12-03]**; the full product's `automation_rules`, `rule_dependencies` and `rule_level_history` move to a later migration |
| `0005` | `device_triggers` (Realtime) and `rule_dependencies` (full product) **[Applied 2026-12-03]** |
| `0006` | Full product: action and parameter checks, task targets and conditions, documents, timetable, connectors and tokens, calendar events, guide, briefs, user settings, new event types, Storage bucket **[Applied 2026-12-03]** |
| `0010` | Advisor fixes: no client EXECUTE on the security-definer trigger functions; fixed search_path on the check functions **[Applied 2026-12-03]** |
| `0009` | Presence: `devices.online_until`, heartbeat and offline functions **[Applied 2026-12-03]** |
| `0008` | `profiles` (onboarding answers) **[Applied 2026-12-03]** |
| `0007` | Replanned plans, `rule_level_history`, connector providers, `export_jobs`, retrieval index **[Applied 2026-12-03]** |

Test every migration against a fresh Supabase project and check that one user cannot read
another's rows through any table, view or function.
