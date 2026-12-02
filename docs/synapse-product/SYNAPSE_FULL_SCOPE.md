# Synapse: full scope (the product to build)

**Status:** private product vision, kept intact on 2026-11-26. This is **not** the final year project. The final year project is a scoped subset, defined in `docs/fyp/FYP_PROJECT_DEFINITION.md`. Nothing here is cut: everything the owner asked for is kept so it can be built after the project.

The name "Synapse" stays in this folder and in the code. It never appears in documents submitted to the department.

## What Synapse is
A Windows PC and Android system that learns a person's routines from consented device activity, drafts a detailed daily plan, and automates tasks on every connected device. It never stays at "suggest" only, and it is never Android-only.

## Users
University students first, as executive function support (planning, keeping time, remembering to act), whatever weakens it: everyday factors (phone, sleep, stress) and conditions from mild to severe (anxiety, depression, ADHD, autism, illness). No diagnosis is needed. It supports; it never diagnoses or treats.

## Devices and parts
- Windows PC agent and Android app, joined through Supabase (Realtime carries triggers between devices).
- Web dashboard for routines, automation settings, logs, export and delete.
- Optional browser extension. macOS, Linux and iOS are out.
- Cloud backend with row-level security; the language-model key stays server-side.

## What it records (each category behind its own consent switch, with visible logging)
- Android: app use and recents, screen on and off, unlocks, start-up and shut-down, charging and battery, notifications (metadata by default, text opt-in, one-time codes never stored), location, Wi-Fi, Bluetooth and headphones, movement, media, alarms, installed apps, call and SMS metadata.
- Windows: active app and window title, start-up, shut-down, sleep, wake, lock, idle versus active (presence only, never keys), battery, networks and devices, running and installed programs, files opened and folder structure (names only), media, microphone and camera in use.
- Never: typing, clipboard, passwords, PINs, card numbers.
- Raw events stay on the device; sessions and summaries upload.
- Location comes from the phone, sampled on movement and clustered into labelled places. IP-based location is not used.

## What it learns
- Day-specific routines (weekday x hour x place; also weekday and weekend, daily, monthly) with recency weighting.
- Sequences and dependencies between tasks.
- Routines read from documents the user provides (a timetable), by an online model, reviewed by the user.
- Existing systems first: calendars, holidays, timetable imports, task lists, the next alarm. Explicit entries override learned routines.

## The daily plan
Activities, sub-activities and tasks with times. Times come from data, never from the language model. Fixed events are placed first. The plan replans when the user runs late or skips something.

## Conditions are the trigger
Time is the expectation; the condition is the trigger. Dependent tasks wait for their preconditions (dependency graph, topological order). If a precondition never happens, dependants expire or move and the user is told. Late for the library means Library mode waits until arrival.

## Automation
- Per-task levels: suggest, ask first, always automate.
- Voice (on-device text-to-speech) and notification before anything that interrupts, unless the task is set to always.
- Every action is logged. Never payments, never passwords.
- Core actions (official APIs): scheduled SMS and email, calls the app dials, Google Calendar meetings with Meet links, modes (Do Not Disturb, ringer, brightness, notification hiding, app launch; on Windows also Wi-Fi, Bluetooth, volume), geofence triggers, and alarms labelled in detail from the plan.
- Extended actions (screen automation, more fragile): WhatsApp and Telegram scheduling and multi-step tasks in other apps through Android accessibility and Windows UI Automation.
- Learning happens online; acting happens offline on each device from cached rules and tomorrow's plan.

## Guide and screen companion (later)
An LLM guide grounded in the user's own data (retrieval over a personal knowledge graph), an animated face (`web/src/face/`), connectors (MCP, OAuth adapters, webhooks, imports; Google Calendar first), and the later screen companion (`docs/PROJECT_CONTEXT.md` section 8b).

## Evaluation ideas for the full product
Prediction and plan accuracy, automation acceptance, cancellation and undo by level, false triggers and trigger delay, cross-device delay, document-extraction accuracy, offline firing, with-and-without passive signals and calendar data.

## Open items
PC agent language (C# on .NET suggested), Supabase paid tier for heavy logging, ethics approval for any participant study, final product name.

## Build order (so a late stage can be cut without sinking the product)
1. Android collection and consent.
2. Routine learning.
3. Daily plan.
4. Condition-triggered automation (one type first).
5. Web dashboard.
6. Windows agent and cross-device triggers.
7. Passive signals, documents, alarms, connectors.
8. Extended automation and the screen companion.

The final year project covers steps 1 to 4 on Android only. See `docs/fyp/FYP_PROJECT_DEFINITION.md`.
