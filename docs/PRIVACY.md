# Privacy

Living doc. Update it every build. This is the plain statement of what Synapse records, where
it goes, who can see it and what the user can do. Companion docs: `ARCHITECTURE.md`,
`DATA_MODEL.md`. The standing rules are in `CLAUDE.md`.

**How to read the tags.** **[Decided]** comes from the owner's standing rules. **[Proposed]** is a
choice made while writing this document and needs the owner's confirmation. This document is
design guidance, not legal advice; the legal points in section 10 should be checked against
the current text of the law and any regulator guidance before launch.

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

## 2. Visible logging **[Decided]**
- **Android:** a persistent notification while recording is on.
- **Windows:** a tray icon while recording is on.
- **Both:** the user can open a log of what was captured and of every automated action.
- **Screen companion (later):** the face shows when it is looking. The Private mood means
  nothing is being captured.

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
| `screen_companion` (later) | Text extracted from the screen while it is on | Password, PIN and card fields; the lock screen; banking and money apps | See section 8 |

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
| Get a copy | Export of every table in a downloadable archive |
| Have it deleted | Delete everything, or one category, or one connector; deleting the account removes every row |
| Correct it | Edit named places and routine labels; delete a wrong rule |
| Object to automation | Each task's level can be lowered at any time; a rejected task is never forced up |

## 7. Connectors **[Decided]**
- Each connection is its own consent category, off until the user links it.
- **Read-only scopes**, and the least data that shows a routine: an event at nine titled
  "Lecture", not an email body or message text.
- **Passwords and payment details are never read.**
- **Tokens are stored server-side only.**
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
- **Screen companion (later).** Send extracted text, not raw screenshots. Frames are read and
  dropped, not stored, unless the user chooses otherwise. Password, PIN and card fields, the
  lock screen and banking and money apps are never captured or sent. The user can stop it at
  once. **[Decided]**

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
