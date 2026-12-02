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
Items 1 to 7 are in `backend/migrations/0002_harden.sql`. Items 8 to 10 are not yet written.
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

## 5. Planned tables for the full product **[Proposed]**
Names and shapes are a starting design. Every table has `user_id`, row-level security and
cascade deletion like the built tables.

| Table | Purpose | Key columns |
| --- | --- | --- |
| `places` | Named places from clustering | `id`, `label` (set by the user), `centre` (lat, lon), `radius_m`, `created_at` |
| `automation_rules` | A learned or seeded task as an event, condition, action rule | `id`, `source` (learned, seeded, user), `trigger`, `conditions` jsonb, `action` jsonb, `level` (suggest, ask_first, always), `accepted`, `rejected`, `observed`, `locked_until`, `version`, `deleted_at` |
| `rule_dependencies` | Precondition edges between rules | `rule_id`, `needs_rule_id`, `expires_after_s` |
| `rule_level_history` | Why and when a level changed | `rule_id`, `from_level`, `to_level`, `reason` (threshold, cancel, undo, user), `at` |
| `action_log` | Every announced and executed action | `id`, `rule_id`, `device_id`, `announced_at`, `outcome` (executed, cancelled, expired, failed), `executed_at`, `condition_met_at` |
| `device_triggers` | Cross-device trigger messages | `id`, `source_device_id`, `target_device_id`, `rule_id`, `created_at`, `delivered_at`, `expires_at` |
| `connector_accounts` | A linked outside service | `id`, `kind`, `route` (mcp, oauth, webhook, import), `status`, `scopes`, `linked_at`; tokens are not stored here |
| `connector_secrets` | Tokens, server-side only | Not readable by any client role; reached by Edge Functions or a vault |
| `documents` | Files the user provides for extraction | `id`, `kind` (timetable), `extracted` jsonb, `reviewed_at` |
| `briefs` | Morning briefs and end-of-day reports | `id`, `kind`, `for_date`, `content` jsonb, `generated_at` |
| `export_jobs` | A request to export or delete data | `id`, `kind` (export, delete), `status`, `requested_at`, `finished_at` |

Notes on the key ones:
- **`automation_rules.level`, `accepted`, `rejected`.** The acceptance estimate is computed from
  these counts, `(accepted + 1) / (accepted + rejected + 2)`, and is not stored. A rule moves to
  ask first after three observed events and to always when the estimate is at least 0.85 with
  at least six answers; a cancel or undo drops it one level and sets `locked_until` a week
  ahead. These starting thresholds come from the final year project design and are tuned in
  simulation.
- **`action_log`** is the source for acceptance, cancellation, false-trigger and trigger-delay
  results. `condition_met_at` to `executed_at` is the latency.
- **`device_triggers`** carries cross-device delay: the source rule's firing time to the
  target's `executed_at` in `action_log`.
- **Secrets.** `connector_secrets` has row-level security enabled and no policy for client
  roles, so only server code with the right key can read it.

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
| Later | `screen_companion` | Screen reading, its own switch, visible while on |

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
  table, plus CSV for events) and records the request in `export_jobs`.
- **Delete.** Deleting the user cascades through every table. A narrower delete removes one
  category's events, or one connector's data and tokens. Deleting a rule keeps its history only
  as long as the user's retention choice allows.
- **Withdrawal.** Turning a category off stops new capture at once and offers to delete what
  that category already stored.

## 10. Evaluation data
| Result | Where it comes from |
| --- | --- |
| Plan accuracy (start-time error, coverage) | `plans.items` against `events` for that date |
| Rhythm precision and recall | `rhythms` against user-confirmed routines (`suggestions`) |
| Acceptance, cancellation, undo by level | `action_log`, `rule_level_history` |
| False triggers and trigger delay | `action_log` (`condition_met_at`, `executed_at`) |
| Cross-device delay | `device_triggers` with the target's `action_log` |
| Offline firing | `action_log` entries made while the device had no connection, uploaded later |

## 11. Migration plan
| Migration | Content |
| --- | --- |
| `0001` | Initial schema **[Built]** |
| `0002` | Hardening from section 4 **[Written, untested]** |
| `0003` | `places`, `automation_rules`, `rule_dependencies`, `rule_level_history`, `action_log` **[Proposed]** |
| `0004` | `device_triggers` and Realtime policies **[Proposed]** |
| `0005` | `connector_accounts`, `connector_secrets`, `documents` **[Proposed]** |
| `0006` | `briefs`, `export_jobs`, vector index **[Proposed]** |

Test every migration against a fresh Supabase project and check that one user cannot read
another's rows through any table, view or function.
