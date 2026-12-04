# Features

Feature-by-feature living doc. Update it every build.

Everything marked "full product" is built and compiles, and its unit tests pass. None of it
has yet run against a real Supabase project, on a phone, or with a real language-model key.

## Look, motion and sound (full product, all platforms)
- Soft and minimal everywhere: a pale lavender ground, white rounded cards, pill buttons with a
  navy main action, one indigo accent. The web has a top pill navigation (a bottom pill on a
  phone-width screen) whose indicator slides to the page; pages rise and fade in, staggered.
  The phone has sliding pill tabs and screens that fade and slide; the PC's cards rise and fade.
- Four chimes, the same notes on the web, the phone and the PC, synthesised in code: prompt
  (something needs you), done, soft (cancelled, declined, undone) and tap. A Chimes or Sound
  switch on each turns them off. Reduced-motion settings are respected on the web.

## One dashboard look on every device (built 2026-12-03)
The PC window, the web and the full phone build share one layout: the indigo face card (greeting,
date), four stat cards (screen time with a seven-day line, longest focus, apps used, done or
waiting), an active-time chart and top apps, then the day's timeline and the devices. The face is
the same `face.js` everywhere (WebView2 on the PC, a WebView on the phone). The phone shows the face,
two stat cards and the timeline; its screen-time charts need the phone's own usage data and are
not built yet.

## Web dashboard (full product)
- Sign-in, then Today, Tasks, Activity, Devices, Guide, Documents and Account.
- **Today:** the morning brief, the day's plan merged with classes and calendar events, what was
  done today, and the end-of-day report. Updates live as devices act.
- **Tasks:** every task with its level, an "up to" ceiling and Yes / No; routines with Yes / No;
  adding a task for any device, with its trigger (a place, a 2-hour slot, a phone or PC event,
  a class starting or ending) and an optional earlier task it waits for. Edits made here are
  adopted by the device that runs the task.
- **Activity:** the action log and cross-device triggers with their outcomes.
- **Devices:** each device with Send now and Remove; every consent category with Turn off
  (devices adopt a switch turned off here; switching on happens only on the device).
- **Guide:** chat with the guide beside the face; the morning brief and end-of-day report on
  request. **Documents:** upload a timetable for the model to read into classes, edit classes,
  link Google Calendar. **Account:** export everything, delete everything, brief times, sound.

## Guide, briefs and documents (full product)
- The guide answers from the user's own day (plan, classes, calendar, tasks, log) and never
  invents times, diagnoses, or handles passwords or payments.
- Morning brief and end-of-day report: made in each user's chosen hour by an hourly job, or on
  request; a plain fallback when no model is set up.
- A timetable (PDF, image or text) is read into classes and checked (times, weekdays, end after
  start) before it is stored; classes become task triggers on the phone.
- Google Calendar (read-only): linked with OAuth, synced every 30 minutes; turning calendar
  consent off deletes the pulled events, and unlinking revokes the token.

## Windows PC agent (full product)
- Tray app with sign-in and nine switches: active app and window, start-up/sleep/lock and
  battery, idle or active, programs, files opened, networks and devices, media playing, mic and
  camera, screen companion. A switch turned off on the web is turned off here too.
- Also recorded under those switches: Bluetooth devices connecting, removable drives, and once a
  week the outline of folder names under Documents, Desktop and Downloads (no file names).
- Tray icon filled while recording. Upload now, start with Windows, chimes, export, delete,
  sign out.
- Cross-device triggers: another device of the same user can ask this PC to mute, unmute, set
  the volume, turn Wi-Fi or Bluetooth on or off, open a Start-menu app, lock, pause or play,
  turn notifications off or on, open a document in the user's own folders, or open a web link.
  Each is spoken and shown in a corner card first (Yes / Not now, or 30 seconds with Cancel).
- Tasks triggered on the PC: when it locks, unlocks, goes idle, is used again, or the mic or
  camera turns on, the PC runs the tasks set for that moment, here or on another device, at
  their level; answers move each task on the same earned-autonomy ladder as the phone. Works
  offline; the log catches up.
- Learns weekly app routines on the PC (weekday x hour) once a day; they appear on the web
  marked "· PC".

## Plan, tasks and brief on the PC (full product, built 2026-12-03)
- Today: the day's plan merged with classes and calendar events (Now, Moved, Skipped), and the
  Brief (the server's morning and evening notes, else a plain list of what is fixed today).
- Tasks page: each task with when it runs, its level now, Up to (Suggest, Ask first, Always) and
  Yes / No; the same rows the web edits.
- The hero shows Planned, Tasks and Done, and the next item.

## Screen companion (full product, PC)
- Its own switch, off until turned on. With it on, the companion rests on the screen as just the
  face, outline only, with no box, bottom right; it can be dragged, and it looks at the cursor and
  shows its state (listening while it reads, thinking, suggesting, happy, private). Its colour
  follows what is behind it (light or dark screens, checked once a second), so it shows on any
  screen. Ctrl+Alt+Space, a click on the face, the tray or the Companion pill in the dashboard
  brings up an outline question box with four small buttons (Look, Do it, Private, close); it
  tucks away again when the user clicks elsewhere. Answers appear in a card above the face.
  With the switch off the same gesture shows a Turn on button.
- Above the face, shortly before a plan item starts: the item with a countdown ("Algorithms
  lecture in 25 min"), spoken once.
- It speaks only when asked: no automatic look when a window opens or changes, no chime, no card.
  The one unprompted thing is the line above the face shortly before a plan item starts.
- Look and Ask read the window the user was working in as text (control names and plain field
  values) and, because the user pressed them, send one small picture of that one window (at most
  1024 px, never when a password field is showing, never held or saved) to a vision model. Replies
  are tied to what is on screen ("a Git dialog is asking for your email: resolve it first") and
  answer a question directly in a sentence or two.
- It learns from the user's own routine: from the app use kept on the PC it works out what they
  have just been doing, what they usually do at this time of the week ("Code, 4 of 5 Thursdays
  around 15:00") and what usually follows the app they are in ("after Code you go to Chrome, 6
  of 9 times"). The model gets those short lines with their counts and may say "you usually" only
  for a habit shown; with no model the card shows the same lines. A habit needs two separate days.
- Voice: the plan-item line is said aloud once, and prompts that announce an action are spoken. It uses Piper,
  an offline neural voice (LJ Speech, public domain), when installed with `pc	oolsget-voice.ps1`, and the
  Windows voice otherwise. The text never leaves the PC.
- The face takes clicks and drags; the empty part of its window does not block what is behind it.
- Works without the online model: what is open comes from the window's title, with keys that help
  in that app and searches; questions about the day (next, today, tasks, brief) are answered from
  the user's own plan, tasks and brief (short, plain questions only); other questions become searches. The online model adds
  deeper help and the plan for Do it once it is set up.
- Do it shows a short plan (press a named control, fill a plain field, move focus, open an https
  link) and runs it only on Run; Stop ends it at once; every run is logged.
- Never read or touched: password fields, the lock screen, private browsing windows, banking,
  payment and sign-in screens, password managers, and the owner's screen-lock tools. Private
  stops all reading. Nothing is stored on the server.

## Full Android build (full product, flavour `synapse`)
- Companion tab (after Today): the face and up to five short cards about the shape of the day and
  the user's routines, with nothing to type or talk to. Cards: what is on now and what is next (with
  minutes left or to wait); free time of 30 minutes or more, with a learned routine of the day that is
  not in the plan and fits it; a routine whose usual time has come but is not in the plan; four hours
  or more of back-to-back blocks without a break; in the evening, when tomorrow starts; and, for a
  strong routine (confidence 0.8, seen four times) that the user has not answered, Yes or No, which
  keeps what the app learns the user's call. Rule-based from the plan, the replanned day and the
  learned routines on the phone, so it works offline with no model and never invents a time.
- Everything in the FYP app, plus switches for screen on and off, notifications (and their text,
  separately), nearby devices and headphones, movement, media, alarms, installed apps, and call
  and message metadata (never who or what).
- More actions: brightness, pause and play, a scheduled SMS, WhatsApp or Telegram message the
  user wrote, and (from a notification tap) open an app, set an alarm or timer, draft an email,
  dial a number.
- Tasks added on the web, aimed at another device, triggered by headphones, charging or class
  times, or waiting for an earlier task, run on the phone with the same levels, voice, countdown
  and undo; a task for the PC sends a trigger and learns from its outcome.
- WhatsApp and Telegram messages are sent by an accessibility service limited to those two
  apps, turned on from the Message apps row; it presses Send and nothing else, never while the
  phone is locked.

## FYP Android app (built 2026-12-02; not yet run on a phone or against Supabase)
- **Sign-in and consent.** Email sign-in (Supabase Auth). Five switches: app use, charging, Do
  Not Disturb and ringer, location, calendar. Nothing in a category is recorded while it is
  off; turning one off deletes what is still waiting on the phone.
- **Recording.** A visible foreground service. App-use sessions (UsageStatsManager), charging,
  Do Not Disturb and ringer changes, location every 5 minutes (kept on the phone), places by
  DBSCAN on the phone with names the student can set, calendar entries for a week ahead.
- **Learning.** Every 6 hours the phone re-learns routines (weekday x hour x place) and tasks
  ("when in X, the student does Y" for Do Not Disturb and ringer changes) from the last 56 days.
  A calendar-seeded task (Do Not Disturb in lectures) exists from day one.
- **Today.** The day's plan: calendar entries, then routines at their usual times. From 07:00
  the morning plan is sent as a notification once and uploaded as seen.
- **Learned.** Each task and routine with Yes / No; each task shows its level and an "Up to"
  cap (suggest, ask first, always).
- **Automation.** Tasks fire when their condition starts to hold (checked every minute and on
  arriving or leaving a place): suggest shows a notification; ask first speaks and asks; always
  speaks, counts down 30 seconds with Cancel, acts, and offers Undo for 10 minutes. Answers move
  the task up or down the earned-autonomy ladder. Changing the setting back by hand within the
  undo window counts as an undo.
- **Study mode.** Days 1–21 show only the Recording tab and nothing acts. From day 22 the plan
  and tasks appear and automation runs on about half of the days, chosen per student and date.
- **Export and delete.** Export my data writes every server row and what only the phone holds
  to one JSON file to save or send. Delete my data removes the account, all server rows and
  everything on the phone, after a confirmation.
- **Offline.** Everything above works without a connection; uploads catch up later.

## Connectors beyond Google Calendar (built 2026-12-03, not yet run)
- **Calendar feeds.** A webcal/https ICS address (a university timetable, any calendar's
  secret address). Read every 30 minutes into the calendar; weekly classes, time zones, moved
  and cancelled occurrences handled. Several feeds may be linked.
- **JSON endpoints.** Any https address that returns a list of things with times; optional
  token and field mapping. Read every 30 minutes.
- **Webhooks.** The user gets a URL and a secret (shown once) to paste into a service's
  automation; each post adds what happened.
- **MCP.** One tool on an MCP server (Streamable HTTP), called every 30 minutes.
- **Imports.** An .ics, .csv or .json export from another app; each import is its own
  connection and can be removed with everything it brought.
- Only times and titles are kept. Calendars count under calendar consent, the rest under
  `connector_<type>`; linking turns that on, turning it off or unlinking deletes the data.
- Web: Documents → Connections (link, sync, remove, import).

## Replanning (full Android, built 2026-12-03)
- Every 5 minutes the phone checks today's plan against what it saw. A block not started 15
  minutes after its start moves to now (around classes and calendar events, pushing later
  blocks); one whose time has passed, or that no longer fits the day, is skipped.
- Each change is told once by a quiet notification with the tap chime. Today on the phone and
  the web tags blocks Moved or Skipped; the guide and the end-of-day report see the changes.
  The morning plan is kept unchanged for measuring accuracy.

## Briefs on the phone and the terrain (built 2026-12-03)
- The morning brief and end-of-day report arrive as notifications (once each, prompt chime)
  and sit at the top of Today, drawn over the day's terrain: busy stretches rise as hills,
  open time is water, a dot marks now. The hills rise in, the water drifts; reduced motion on
  the web stills both. Same drawing on the web's Today.

## Which devices are online (full product, built 2026-12-03, not yet run)
- Every device on the account shows every other one as **Online** (a green dot, breathing
  slowly) or **Last seen 14:02 / yesterday 21:10 / 3 Dec**. Web: Devices page (live; the
  browser counts as a device, marked "This browser"). PC: Settings → Devices. Phone (full
  build): the settings tab → Devices.
- Each running device checks in: PC and web every minute (online for 150 s), phone every two
  minutes (online for 5 min, to spare the battery). Signing out, the PC going to sleep or the
  agent quitting, and closing the dashboard tab mark the device offline at once; a device that
  is switched off or loses its connection drops offline by itself when its time runs out.

## Onboarding (web, full product, built 2026-12-03, not yet run)
- On first sign-in the dashboard asks five short questions, one per screen, beside a side panel
  with the face and the system's pieces in slow orbit and the list of steps:
  1. What do you need help with? (planning, keeping time, remembering, getting started, focus,
     something else; several may be picked)
  2. About you (name, university, course, year; names prefilled from a Google sign-in)
  3. Your day (wake and sleep times, morning brief and evening report times)
  4. Your timetable (upload a file to be read, a calendar link, Google Calendar, or later)
  5. Your devices (Android phone, Windows PC, only this browser)
- Each step is saved as it is passed and the step is remembered, so leaving for Google
  Calendar's page or closing the tab resumes there. Account → Profile → Edit runs it again.
- It never switches a recording category on; that stays on the phone or PC that records.
- The guide and the briefs use the answers (name, study, needs, usual day).
- Preview without a project: `npm run dev`, then `/?demo&onboarding`.

## Google sign-in (full product, built 2026-12-03, not yet run)
- "Continue with Google" beside email and password on the web, the full Android build and the
  PC agent, through Supabase Auth's Google provider. The FYP build keeps email and password only.
- Web: the browser goes to Google and returns signed in. Android: Google's account picker
  (Credential Manager); hidden until `google.webClientId` is set. PC: the default browser opens,
  and the agent receives the result on `http://127.0.0.1:53682/callback`.
- Separate from linking Google Calendar, which still asks for calendar access on its own.

## Level history and retrieval (built 2026-12-03)
- Tasks on the web show each task's last level move and why (earned, cancelled, you).
- The guide recalls past briefs and timetable entries close to the question, when an
  embedding endpoint is configured.
- Exports are recorded (`export_jobs`) and include the new tables.

## The face (web, built 2026-11-04)
Synapse's presence on screen: a quiet line drawing (a 2D outline since 2026-12-03; it was a glowing
orb). A round outline with a wobbling edge, a few arcs circling it, two line eyes and a one-line
mouth, all in one soft colour per mood. No fills, cheeks or brows. It is always animated: the
outline breathes, the arcs turn, the eyes blink and look around, and it squashes and hops a little.

**Moods** — the face shows what the system is doing:

| Mood | When | Look and behaviour |
| --- | --- | --- |
| Idle | Nothing is happening | Periwinkle outline, slight smile, eyes wander and follow the pointer, random keep-alives |
| Greeting | User signs in or opens the app | Lilac outline, bouncing, ^ ^ eyes; returns to Idle |
| Listening | User types or talks to the guide | Teal outline, taller eyes, arcs that pulse with the voice/typing level |
| Thinking | Guide is working out an answer | Violet outline, small dot eyes drifting up and around, arcs turning faster |
| Speaking | Guide is answering | Blue outline; the mouth opens a little and the outline swells with the voice level |
| Happy | A suggestion is kept, or a routine settles | Warm sand outline, ^ ^ eyes, a hop; returns to Idle |
| Suggesting | A routine has been spotted and is offered | Peach outline, uneven eyes, head tilted, glances at the suggestion and back |
| Concerned | Offline, sync failed, or an error | Muted rose outline, short slanted eyes looking down, a slight frown, shivers |
| Syncing | Events are uploading | Sky-blue outline with one arc racing round it; the eyes follow it |
| Sleeping | Night, or the user is away | Dim blue-grey outline, closed eyes, slow breathing, floating z's |
| Private | Recording is paused | Grey outline, closed eyes, a flat mouth: visibly not watching |

**Keep-alives** — short keyframed flourishes played at random in calm moods, never the same one
twice in a row: stretch, spin, hop, wiggle, shimmer, doze, glow, hum, peek, jelly (Idle); hop,
glow, wiggle (Suggesting); stir (Sleeping); glow (Private). The app can also trigger one with
`face.play(name)`, e.g. a hop when an upload succeeds.

**Entrances** — every mood change opens with an action: a small dip (`beat`) by default, a jump
and sway (`greet`) for Greeting, two hops (`cheer`) for Happy, a perk-up for Listening and
Suggesting, a sag (`droop`) for Concerned, a slow settle for Sleeping and Private.

**How it moves** — the principles of animation:

| Principle | In the face |
| --- | --- |
| Squash and stretch | The outline deforms with its area kept, anchored at its base; the features deform with it |
| Anticipation | A crouch before every jump, a wind-back before a spin, a dip before each mood change |
| Slow in, slow out | Every value rides a damped spring; keep-alives ease out of and into rest |
| Arcs | The gaze moves faster across than up and down, so it travels on a curve |
| Follow-through | Eyes trail the body and wobble back; size and eye shapes overshoot and settle |
| Secondary action | Breathing, blinks on big glances, the swirling core and turning ring |
| Timing | Each mood has a tempo: Sleeping 0.5, Concerned 0.8, Happy 1.4 |
| Exaggeration | Deep landing squash; the doze snaps open past its rest pose |
| Staging | Random flourishes wait until a new mood has settled; one at a time |
| Pose to pose | Keep-alives are keyed poses joined by a Catmull-Rom curve |

**Accessibility** — with "reduce motion" set, motion runs at 30% and springs stop overshooting.
The loop pauses while the tab is hidden.

Preview: double-click `web/preview-face.cmd` (or run `node web/scripts/serve.mjs`) and open
`http://127.0.0.1:5179/face-demo.html` — opening the file directly from disk shows only a
message, because browsers will not load its modules over `file://` (keys 1–0 switch moods; `?all` shows every
mood; `?mood=thinking` starts in one; `?play=hop` plays a keep-alive; `?strip=hop` freezes a
keep-alive at even moments as a pose sheet).
