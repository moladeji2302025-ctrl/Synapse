# Privacy

Living doc. Update it every build. This is the plain statement of what Synapse records, where
it goes, who can see it and what the user can do. Companion docs: `ARCHITECTURE.md`,
`DATA_MODEL.md`. The standing rules are in `CLAUDE.md`.

**How to read the tags.** **[Decided]** comes from the owner's standing rules. **[Proposed]** is a
choice made while writing this document and needs the owner's confirmation. This document is
design guidance, not legal advice; the legal points in section 10 should be checked against
the current text of the law and any regulator guidance before launch.

## 0. As built in the FYP app (2026-12-02)
| Category | Recorded | Uploaded |
| --- | --- | --- |
| `app_use` | App sessions (package, start, end) of a minute or more for learning; launchers left out | Sessions |
| `device_power` | Charger in or out, battery level | Events |
| `interruption_settings` | Do Not Disturb and ringer changes, with the previous values; the app's own marked `by: app` | Events |
| `location` | A reading every 5 minutes (accuracy 100 m or better) | Places (centre, radius, the student's name for it) and entered/left visits; readings stay on the phone for 56 days |
| `calendar` | Entries from today to a week ahead: start, end, title; declined invitations left out | Events |

- **What the phone learns and does is uploaded too:** routines, task rules with their levels,
  the student's Yes/No on each, every step of the rule engine (`action_log`), and the morning
  plan as shown. These carry place ids and times, not content.
- **Consent off means off.** Turning a category off stops it at once and deletes its events
  still on the phone. With the Do Not Disturb and ringer category off, the student's own
  changes are neither recorded nor logged by the rule engine.
- **Voice.** Spoken prompts use the phone's own text-to-speech engine and say only the action
  ("Do Not Disturb on in 30 seconds"). No licensed or cloned voice is bundled.
- **Never recorded:** passwords, PINs, card numbers, typed text, notification contents,
  screen contents. The app reads no text fields at all.
- **Export:** "Export my data" writes every server row the student owns and what only the
  phone holds (location readings, unsent events) to one JSON file.
- **Delete:** "Delete my data" deletes the account and, by cascade, every server row, then
  everything on the phone. If the server cannot be reached nothing is deleted, so the student
  is never left with server data and no account to delete it from.
- **Keys:** only the public anon key is in the app; the service key lives in the Edge Function.
- **Visible:** the recording notification stays up while the collector runs.

## 1. Principles
1. **Consent only.** Every category of data a client records is gated by the user's onboarding
   choices. Nothing is captured outside what the user enabled. **[Decided]**
2. **Never recorded, on any account including the admin's:** PINs, passwords, and card or CVV
   numbers. Typing, clipboard contents and key presses are not recorded either. On Android the
   collector skips password fields and the lock screen. **[Decided]**
3. **No covert capture.** There is no hidden, "jailbreak" or admin-only mode that records more
   than the consent settings allow. The admin runs the same build and the same code path as
   everyone and records only their own devices. **[Decided]**
4. **Collect the least that shows a routine.** Times, categories and states, not contents.
5. **Raw stays on the device.** Sessions and summaries upload. **[Decided]**
6. **Isolation by default.** Row-level security separates every user's data. **[Decided]**
7. **The user is in control.** They can see what was captured, switch a category off, export
   everything and delete everything. **[Decided]**
8. **Keys stay server-side.** No model key, connector secret or token reaches a client.
   **[Decided]**

### As built on the Windows agent (2026-12-02)
- Window titles from private browsing windows (InPrivate, Incognito, Private Browsing) are not
  recorded; the lock screen and secure desktop never form sessions.
- Presence is the time since the last input only (idle after 5 minutes); no key or mouse data.
- Media: the source app and play/pause status, never the title or artist.
- Files: name, extension and folder of items Windows lists as recent; never contents.
- Mic and camera: which app started or stopped using them, from Windows' own usage records.
- The session is encrypted with DPAPI for the Windows user; the queue is in that user's profile.
- Cross-device triggers carry only an action from a fixed list; a launch names a Start-menu
  entry, and the agent never runs a path, argument or command received from the server. A file
  task opens only a document or media file (by extension) inside the user's own Documents,
  Desktop, Downloads, Pictures, Music or Videos folders; a link task opens only http or https.
- Connected devices: Bluetooth device names as they connect, removable drive labels and sizes;
  nothing on a device is read. Folder outline: once a week, folder names three levels deep
  under Documents, Desktop and Downloads with a file count each; no file names, no contents.
- PC tasks fire only on events recorded under a switch that is on (lock, idle, mic or camera).
- A PC switch turned off on the web is turned off on the PC; switching on happens only there.

### As built in the full product (2026-12-02)
- **Notifications (Android, full build).** Metadata (which app, when) under its own switch;
  text only under the separate notification-text switch, with runs of four or more digits
  replaced (one-time codes) and at most 300 characters. The app's own, ongoing, group-summary
  and secret notifications are skipped.
- **Calls and messages.** That a call started or ended, that a message arrived; never who or
  what. A message task sends only the text the user typed, to the one recipient they chose,
  and the database refuses anything else (`message_params_valid`).
- **WhatsApp and Telegram.** An accessibility service limited by its configuration to those two
  apps; it presses Send on a message the user scheduled and nothing else. It reads no message
  text, never touches a password or editable field, and does nothing while the phone is locked.
- **Screen companion (PC).** See section 8.
- **Documents.** Files the user uploads are kept in Storage under the user's own folder (policy
  by folder name); read by the model on request; deleted with the account.
- **Google Calendar.** Read-only scope. Tokens are in `connector_tokens`, which no client role
  can read (only Edge Functions). Turning calendar consent off deletes the pulled events;
  unlinking or deleting the account revokes the token at Google.
- **Guide and briefs.** Stored in the user's own rows; clients can write only the user's turns,
  the replies and briefs are written by the functions.

### As built on 2026-12-03 (remaining items)
- **Connectors keep times and titles only.** Calendar feeds, JSON endpoints, webhooks, MCP
  tools and imports reduce everything to start, end and title (plus location for calendars).
  Descriptions, attendees, bodies and raw payloads are never stored.
- **Consent per connection type.** Calendars count under `calendar`; the rest under
  `connector_<type>`. Linking or importing is the act of consent and switches it on (audited);
  turning it off deletes that data; unlinking deletes the account, its secret and its data.
- **Secrets.** Feed addresses, API tokens and MCP tokens live only in `connector_tokens`, which
  no client role can read. A webhook secret is shown once and stored only as its SHA-256; it is
  compared in constant time.
- **Request forgery.** A connector fetches only public https addresses: private, loopback,
  link-local and metadata addresses are refused by name and by what they resolve to, redirects
  are re-checked, and each fetch is limited to 10 seconds and 2 MB.
- **Retrieval** is optional and needs an embedding endpoint chosen by the owner (check its data
  terms). Only briefs and timetable entries are embedded, server-side; clients cannot write
  embeddings, and the match function returns only the caller's rows.
- **Presence** stores only two times per device (last check-in, online until). Only the
  user's own devices can see them (RLS); the functions refuse other users' devices and anyone
  signed out. Nothing about what the device is doing is sent with a check-in.
- **Onboarding** stores only what the user types or picks (name, study, needs, usual times,
  devices) in `profiles`, owner-only, exported and deleted with everything else. It does not
  turn any recording on; a timetable upload, calendar link or Google Calendar link there is the
  same explicit act as on the Documents page.
- **Google sign-in** asks Google only for identity (email, name), not calendar or other data;
  calendar access stays a separate, explicit link. No client keeps Google's tokens: the web gets
  a Supabase session from the redirect, Android sends Supabase a nonce-bound ID token, and the PC
  uses PKCE so the one-time code is useless without a verifier that never leaves the agent.
- **Replanning** runs on the phone from data it already holds; the server receives only the
  replanned blocks (times, labels, states).

## 2. Visible logging **[Decided]**
- **Android:** a persistent notification while recording is on.
- **Windows:** a tray icon while recording is on.
- **Both:** the user can open a log of what was captured and of every automated action.
- **Screen companion (built on the PC):** a face on screen whose colour changes while it reads and
  thinks; it reads and takes a picture only when the user presses Look or asks; Private turns grey
  and stops all reading.

## 3. What is captured, and where it stays

| Category | What is captured | Never captured | Leaves the device? |
| --- | --- | --- | --- |
| `app_use` (Android) | Which app was in the foreground and for how long | Screen contents; what the user types | Sessions only |
| `screen_state` | Screen on and off, unlocks | Lock-screen contents | Events |
| `device_power` | Start-up, shut-down, charging, battery | — | Events |
| `notifications_meta` | Which app notified and when | Message text | Events |
| `notifications_text` | Notification text, separate opt-in | One-time codes, which are never stored | Only if the user opted in |
| `location` | Position readings on movement | IP-based location is not used | Named places and visits only; raw trails stay on the phone |
| `nearby_devices` | Wi-Fi, Bluetooth and headphone state | Traffic or contents | Events |
| `movement` | Still, walking, vehicle | — | Events |
| `media` | What kind of media is playing | The media itself | Events |
| `alarms` | Alarms set | — | Events |
| `installed_apps` | Which apps are installed | App data | Events |
| `call_sms_meta` | That a call or message happened, and when | Content, and the other party's details beyond what is needed | Events |
| `pc_active_window` | Active application and window title | Page or document contents | Sessions |
| `pc_power_state` | Start-up, shut-down, sleep, wake, lock | — | Events |
| `pc_presence` | Idle versus active | Key presses and typed text | Events |
| `pc_programs` | Running and installed programs | Their data | Events |
| `pc_files` | Names of files opened and folder structure | File contents | Names only |
| `pc_network_devices` | Which networks and devices connected | Traffic | Events |
| `pc_media` | What kind of media is playing | The media itself | Events |
| `pc_av_in_use` | Whether the microphone or camera is in use | Audio, video and images | Events |
| `calendar` | Entries, as times, titles and state | — | Events |
| `connector_<name>` | See section 7 | Message bodies and credentials | See section 7 |
| `screen_companion` (PC) | Control names and plain field values of the window being worked in, plus one small picture of that window, only when the user presses Look or asks; short habit lines (counts of the user's own recent app use) | Password fields; the lock screen; private windows; banking, payment and sign-in screens; password managers | Sent to the companion function for one reply, then dropped |

Each row is its own switch, off until the user turns it on. **[Decided]** The full category list
and its use in the database are in `DATA_MODEL.md`, section 6.

## 4. Consent model
- **Onboarding** sets every switch explicitly. Nothing is on by default, and a category is
  never switched on as a side effect of another. **[Decided]**
- **Where it is enforced.** In the app, before capture, and in the database, which refuses an
  event whose category is off (`DATA_MODEL.md`, section 4). A fault in a client cannot write
  data the user has not allowed. **[Proposed]**
- **Audit.** Every change to a switch is written to `consent_audit` by the database, so the
  history cannot be edited from a client.
- **Withdrawal.** Turning a category off stops capture at once and offers to delete what that
  category already stored. **[Decided]**
- **Separate consent for the more sensitive items:** notification text, screen reading and
  each connector are separate switches, not part of a general one.
- **Admin account.** The admin goes through the same onboarding and the same switches, and the
  admin's data is visible only to the admin. **[Decided]**

## 5. Storage and security
- **On devices:** an encrypted local database holds the buffer and the queue. **[Proposed]**
- **In the cloud:** Postgres with row-level security on every user table, so a row is
  returned only to the user who owns it. No policy grants staff or the admin account a wider
  view. **[Decided]**
- **In transit:** TLS.
- **Secrets:** stored in server settings or a server-side vault, never in a client or in git.
  **[Decided]**
- **Operational access.** Direct access to the database by whoever runs the project is outside
  the application and is limited to what is needed to run and fix it. It is not a way to read
  users' data for any other purpose. **[Proposed]**
- **Breach.** If personal data is exposed, affected users are told promptly, and a record is
  kept of what happened and what was done. **[Proposed]**

## 6. The user's rights, as features
| Right | How the product provides it |
| --- | --- |
| Know what is held | The captured-data log on each client and the dashboard |
| Change their mind | Per-category switches, with withdrawal stopping capture at once |
| Get a copy | Export of every table in a downloadable archive (FYP app: one JSON file, built) |
| Have it deleted | Delete everything, or one category, or one connector; deleting the account removes every row (FYP app: delete everything, built) |
| Correct it | Edit named places and routine labels; delete a wrong rule |
| Object to automation | Each task's level can be lowered at any time; a rejected task is never forced up (FYP app: "Up to" cap and No on each task, built) |

## 7. Connectors **[Decided]**
- Each connection is its own consent category, off until the user links it.
- **Read-only scopes**, and the least data that shows a routine: an event at nine titled
  "Lecture", not an email body or message text.
- **Passwords and payment details are never read.**
- **Tokens are stored server-side only** (`connector_tokens`: row-level security on, no policy,
  every client privilege revoked). Built for Google Calendar.
- **Disconnecting** stops collection and offers to delete that connector's data and its tokens.
- Google's sensitive scopes need verification for a public release. An app in testing mode
  works for a limited number of named test users, which is enough for a student study.

## 8. The language model and the guide
- **What is sent.** Only the small context the guide retrieves for a question, never the whole
  store. Times in a plan are never set by the model.
- **Where it runs.** On the server. The key never reaches a client. **[Decided]**
- **Provider terms.** Free tiers often let the provider keep or train on inputs. Check the
  terms before any user data reaches a provider, prefer a provider that does not retain or
  train on it, and tell the user plainly where their data goes. **[Decided]** for the check.
- **Screen companion (built on the PC).** Sends extracted text (UI Automation) and, only when the
  user presses Look or asks, one small JPEG of that one window (longest side 1024 px), which a
  vision model (Groq-hosted, a third party) reads for that reply; it is never taken by the
  automatic parts, never of a window showing a password field or on the never-read list, and
  never saved on the PC or the server. It also sends short lines of the user's own recent app
  use (apps and counts, no titles). The function checks the `screen_companion` switch with the user's own token,
  masks runs of four or more digits, and stores nothing; the PC keeps nothing either. Never
  read: password fields (left out entirely), the lock screen and secure desktop, private
  browsing windows, windows whose title marks banking, payment, checkout, wallet or sign-in,
  password managers, the agent itself and the owner's screen-lock tools. "Do it" runs only on
  Run, only presses named controls, fills plain fields, moves focus or opens https links, checks
  the window again before every step, and can be stopped at once; each run is logged. The
  model is told never to plan payments, purchases, transfers or sign-ins, and a plan step must
  name a control present in the text it was given. **[Decided]**

## 9. Automation and privacy
- Voice and a notification come before anything that interrupts, unless the task is set to
  always. Every action is logged and shown to the user.
- The system never makes payments and never handles passwords.
- The user can cancel an announced action, and can lower any task's level at any time.
- Wrong actions are recorded as false triggers, so the user can see them and the system learns
  from the user's rejections.

## 10. Law and ethics
- **Law.** Align with the Nigeria Data Protection Act 2023 and the GDPR. In practice that means
  consent that is specific, informed and as easy to withdraw as to give; collecting only what
  is needed for the stated purpose; a clear account of who holds the data and for what; the
  rights in section 6; and security and breach handling in section 5.
- **Sensitive data.** Information about concentration and difficulties can relate to health
  and is treated as sensitive. The system infers routines, not conditions. It never labels a
  user or reports to anyone else.
- **Cross-border data.** Check where the database and any model provider process data, and
  whether a transfer mechanism or a notice to users is needed. **[Open]**
- **Impact assessment.** Write a data protection impact assessment before any launch beyond
  the owner's own devices, because the system records activity continuously. **[Proposed]**
- **Research use.** Any study with participants needs ethics approval before any collection.
  Participants have anonymous identifiers. Every participant sees a pointer to the Student
  Counselling Unit. No diagnosis or screening takes place. **[Decided]**
- **Confirm** the points above against the current law and regulator guidance, and with the
  university's ethics board, before relying on them.

## 11. Separation from other projects **[Decided]**
Synapse stands alone. It may study and re-implement patterns from the owner's other project,
but it never brings that project's private user data, keys or cloned voice into this one.

## 12. Open items
1. Where the database and the model provider process data (section 10).
2. The retention window for raw events on the server (`DATA_MODEL.md`, section 8).
3. Which model provider, given its data terms.
4. Whether the university requires an impact assessment as well as ethics approval.
5. The exact wording shown to users when they switch each category on. Keep it short and plain.
