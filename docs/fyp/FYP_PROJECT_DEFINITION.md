# Final year project definition (version 3, retitled in department style; chapters rewritten)

Built on 2026-11-26 from the department standard in the `fyp-topic-verifier` skill, then reworked to close the weaknesses its first run on this topic listed. This is a scoped duplicate of the larger product in `docs/synapse-product/`. The larger product's name never appears in submitted documents.

**Project type:** software development (SDLC), with a user study as the evaluation.
**Programme:** Computer Science.
**Window:** one year, one student.

## What changed in version 3
- The title now follows the department convention ("Design and Implementation of..."), and the aim matches it word for word. The executive-function framing stays in the problem statement, the objectives and the evaluation.
- The closest prior system found in new searches, RoutineMaker (Antila et al., 2012), is named in the gap, with how this project differs.

## What changed in version 2
- The study is now **six weeks**, not four. Version 1 asked for support over four or more weeks of data inside a four-week study, so the learner could never have met its own rule.
- Automation is switched on or off on **randomly chosen days** for each student in the intervention weeks, which gives a within-student comparison that helps separate the system from term pressure.
- A **pilot** with two students tunes the thresholds before the study.
- **Contingencies** for ethics delay and recruitment shortfall are stated.
- A fifth recent peer-reviewed proactive-assistant source was added to the reference plan.

## Title (13 words)
Design and Implementation of an Android Routine-Aware Task Automation System for University Students

## Statement of the problem
University students need executive function to plan their day, keep track of time and act on their intentions. It is linked to academic performance (del-Valle et al., 2024), and in Ethiopian undergraduates, high attention-deficit symptoms reached 25.1% and went with lower grades (Kassaw et al., 2025). Phone presence, poor sleep and stress weaken it in nearly every student, and anxiety and conditions such as ADHD weaken it more, often undiagnosed. When it slips, lectures and deadlines are missed. Trained help is scarce, and in Nigeria, stigma discourages students from seeking it (Sedgwick-Müller et al., 2022; Pederson et al., 2023).

The tools students can reach alone depend on the effort that is failing. Every reminder must be set up (Gilbert et al., 2020), reminder and therapy apps lose users (Knouse et al., 2022; Nordby et al., 2022), and fixed-time reminders help some students and hurt others (Nobbe et al., 2024). Research systems that learn routines from phone use either measure only or use fixed time slots (Sarker et al., 2019; Banovic et al., 2016). RoutineMaker detected routines on Android and let users automate them, but it was a two-week prototype study of general users with no plan, no student setting and no executive-function measure (Antila et al., 2012). Recent proactive phone agents are benchmarked on general tasks, not on student executive function (Yang et al., 2026). No work found learns a student's routine from passive phone data and turns it into a confirmed plan and a condition-triggered task, evaluated on missed commitments and executive function. This project addresses that gap.

## Aim
The aim of this project is to design and implement an Android routine-aware task automation system for university students.

## Objectives (specific, measurable, one method each)
1. To identify the system's requirements through a literature review and a survey of at least 30 students.
2. To collect app-usage, charging and location data from at least 15 consenting students for six weeks, using an Android collector with a consent switch for each data type.
3. To design a routine learner, a daily-plan generator and a confirm-first automation rule engine, using UML diagrams and written algorithm specifications with fixed thresholds.
4. To implement the design as an Android application in Kotlin with a Supabase backend, in short agile cycles.
5. To evaluate the system, using precision, recall and F1 against participant-confirmed routines, plan accuracy, automation acceptance and false triggers, the System Usability Scale (SUS), and the Adult Executive Functioning Inventory (ADEXI) and missed commitments before and after.

## Scope
**In:** Android only; routines per weekday, hour and place; one automation type (Do Not Disturb on arrival at a learned place, with a voice and notification warning, at levels ask-first and always); a daily plan built from learned routines and calendar entries; export and delete of all data; consent per data type.
**Out (kept for the larger product):** Windows agent, web dashboard, screen automation, scheduled messages and calls, document extraction, cross-device triggers, passive signals beyond charging, IP location, iOS.
**Never recorded:** passwords, card numbers, typing, clipboard, screen content.

## Study design
- **Weeks 1 to 3, observation and learning:** the app records and learns; no plan or automation is shown. This gives three observations of each weekday.
- **Weeks 4 to 6, intervention:** the plan is shown each morning, and automation is enabled on randomly chosen days (about half), the rest being plan-only days. A student's days with automation off form their own comparison.
- **Primary outcomes:** missed or late commitments per week (from calendar entries and place), off-task phone time in planned study blocks, ADEXI at the start and the end.
- **Routine test:** routines learned from weeks 1 to 3 are tested against what each student actually does in weeks 4 to 6 and against the student's own confirmation.
- **Pilot (month 7):** two students use the app for three weeks. The pilot data tunes the thresholds below and proves the collector survives phone background limits.

## Method-to-stage map

| Stage | Method or tool | How it is applied | Input | Output | Feasible |
| --- | --- | --- | --- | --- | --- |
| Requirements | Literature review; survey | 30 or more students answer questions on routines, tools and needs; descriptive analysis | Survey responses | Prioritised requirements list | Yes |
| Data collection | Android UsageStatsManager; location; consent screen | Records app open events, charging and location readings for six weeks from 15 or more students; uploads sessions, not raw trails | Phone events | Consented event dataset | Yes, with ethics approval |
| Place finding | DBSCAN (Schubert et al., 2017) | eps = 50 m, minPts = 5 over location readings; student names each place once | Location readings | Named places | Yes |
| Routine learning | Periodic mining (Zhang et al., 2022); association rules (Agrawal et al., 1993); recency weighting (Sarker et al., 2019) | Slots of weekday x hour x place; a routine needs at least 3 observations of its weekday slot, support at least 0.67 and confidence at least 0.6; four-week half-life; starting values tuned on pilot data and then frozen before the study | Event dataset | Routine list with support and confidence | Yes |
| Daily plan | Rule-based planner | Calendar entries first; learned routines placed by median start time and ranked by confidence | Routines, calendar | A timed plan for the day | Yes |
| Automation | Condition-action rule engine | Fires Do Not Disturb when the student is at a learned place inside the routine window; announces first by voice and notification; logs fire, cancel and false trigger | Place, time, routine | Logged action or cancellation | At risk (phone-maker background limits; trigger delay is recorded) |
| Implementation | Kotlin; Supabase; agile | Short cycles ending in a tested build | Design | Working app | Yes |
| Evaluation | Precision, recall, F1; SUS; ADEXI; counts; randomised on and off days | See evaluation plan | App logs, questionnaires | Results | Yes |

## Evaluation plan
- **Routine accuracy:** participants confirm or reject each learned routine. Precision is confirmed over found. Recall is confirmed over confirmed plus routines the participant adds. Baseline: a fixed three-slot day (morning, afternoon, evening), as used before (Sarker et al., 2018).
- **Plan accuracy:** mean start-time error in minutes, and coverage of the real day.
- **Automation:** acceptance rate, cancellation rate, false triggers (fired when not at the place) and trigger delay in seconds.
- **Effect:** compare missed commitments and off-task time on automation-on and automation-off days within each student, and ADEXI before and after.
- **Usability and acceptance:** SUS (all ten items) and a short TAM and UTAUT questionnaire.
- **Limits stated up front:** no separate control group, so effects are suggestive; a small sample; results describe these students only.

## Feasibility plan (one year)

| Months | Work |
| --- | --- |
| 1 to 2 | Literature review, survey, **ethics application submitted in month 1**, requirements |
| 3 | Design and algorithm specifications |
| 4 to 6 | Android collector and consent, then learner, planner, automation, in cycles |
| 7 | Pilot with two students; tune and freeze thresholds |
| 8 to 9 | Six-week study with 15 or more students |
| 10 | Analysis and evaluation |
| 11 to 12 | Writing and defence |

**Contingencies:**
- Ethics approval late: build and test the learner on published app-usage datasets (Li et al., 2022 lists them) while waiting, and use consenting volunteers for the pilot only after approval.
- Recruitment short: run with 10 participants and state it as a limit; recruit through lecturers and the counselling unit from month 6.
- Phone background limits delay triggers: record trigger delay as a result and test on two phone makes in the pilot.
- Behind schedule: drop the "always" automation level before dropping "ask first".

## Ethics
Ethics approval before any collection. Consent per data type with visible logging. Anonymous participant IDs. The requirements survey asks about focus and difficulties without naming any condition. Everyone sees a pointer to the Student Counselling Unit. No diagnosis or screening. In line with the Nigeria Data Protection Act 2023 (Mahmoud et al., 2025).

## Literature plan
54 references cited in the rewritten Chapters One and Two, 33 recent (61.1%), all peer-reviewed. The margin over the 60% standard is narrow; replace two or three 2016 to 2020 references with 2021-onward ones. Websites: none. Foundational older sources (Agrawal 1993, Pei 2004, Davis 1989) and the closest early system (Antila et al., 2012) are labelled as older work. Risko and Gilbert (2016) is cited only for the definition of cognitive offloading, which is what its title states; Gilbert et al. (2020) supports the set-up-cost claim.
