# Roadmap for finishing the report

**Title:** Design and Implementation of an Android Routine-Aware Task Automation System for University Students

**Aim:** The aim of this project is to design and implement an Android routine-aware task automation system for university students.

**Written so far:** Chapter One (`chapters/fyp_chapter1.md`, built to `FYP_Chapter_1_Introduction.docx`) and Chapter Two (`chapters/fyp_chapter2.md`, built to `FYP_Chapter_2_Literature_Review.docx`). Project definition: `../fyp/FYP_PROJECT_DEFINITION.md`. Verifier report: `FYP Topic Evaluation - Reworked Android Topic.docx` (7.8 / 10).

## Before anything else (they protect the score)
1. Submit the ethics application in month 1 and record the date.
2. Replace two or three 2016 to 2020 references with 2021-onward ones. The recent share is 61.1% against a 60% standard, which is a margin of one reference.
3. Read the full papers behind the key claims. Several were cited from abstracts.
4. Know the title, aim and objectives word for word.

## Front matter
Cover page, title page, declaration, certification, dedication, acknowledgements, table of contents, list of figures, list of tables, list of abbreviations, abstract. Write the abstract last, with real numbers from Chapter Four.

## Chapter Three: Research methodology (opens with a preamble)
Follow the objectives in order, one section each, and state for every method its input, output and stage.
- **3.1 Preamble.**
- **3.2 Development method:** agile, short cycles, and why not waterfall.
- **3.3 Requirements:** from the literature and the survey of at least 30 students (functional and non-functional).
- **3.4 Data collection and the dataset:** consent screen, who is recruited and how, six weeks, 15 or more students; the event table (name, meaning, type, example); what uploads and what stays on the phone; cleaning; limits.
- **3.5 Design:** architecture, use case, entity-relationship and sequence diagrams.
- **3.6 Routine learning:** DBSCAN (eps 50 m, minPts 5); association rules and periodic mining (at least 3 observations, support at least 0.67, confidence at least 0.6); four-week half-life; thresholds tuned on the two-student pilot and then frozen. Include a worked example with real numbers.
- **3.7 Daily plan:** calendar entries first; routines by median start and confidence.
- **3.8 Automation:** the Do Not Disturb rule, the ask-first and always levels, the voice and notification warning, and the log.
- **3.9 Study design:** weeks 1 to 3 observe and learn; weeks 4 to 6 plan and automation on randomised days.
- **3.10 Evaluation design:** define every metric before Chapter Four.
  - Routine precision, recall and F1 against participant-confirmed routines and a fixed three-slot baseline.
  - Plan start-time error and coverage.
  - Automation acceptance, cancellation, false triggers and trigger delay.
  - Missed commitments and off-task phone time on automation-on and automation-off days.
  - SUS (all ten items), ADEXI before and after, and the TAM and UTAUT items.
- **3.11 Ethics:** approval, consent per data type, anonymous IDs, what is never recorded, NDPA 2023, a pointer to the counselling unit.

## Chapter Four: Implementation and results (opens with a preamble)
Hardware and software requirements; tools; program modules and screens; functional testing as an expected-versus-observed table (for example "late to the library, Do Not Disturb waits"); the evaluation results for each metric in 3.10; discussion against the studies in Chapter Two, especially RoutineMaker; the limits (no separate control group, small sample); challenges met.

## Chapter Five: Summary and conclusion (opens with a preamble)
Summary; achievements stated against each objective; recommendations and future work (the larger system this was cut from); conclusion.

## Terms to be able to explain, each with a worked example
Support and confidence; periodic pattern mining; recency weighting and half-life; DBSCAN; precision, recall and F1; executive function and prospective memory; cognitive offloading; false trigger; SUS; ADEXI; TAM and UTAUT; why a before-and-after design with randomised days is suggestive and not conclusive.

## Questions the panel will ask (have an answer ready)
- Why support 0.67 and confidence 0.6, and what did the pilot show?
- How is a routine confirmed, and how do you count a routine the system missed?
- What is a false trigger in code, and how is it logged?
- How does your work differ from RoutineMaker (2012)?
- What did you contribute beyond combining a mining library, a database and a rule engine?
- What if ethics approval is late or only 10 students join?

## Writing checklist (every paragraph)
8 to 9 printed lines; no sentence over 25 words; old information first; each paragraph links back and leads on; acronym in full at first mention; every strong claim cited close to the claim; APA in-text forms.
