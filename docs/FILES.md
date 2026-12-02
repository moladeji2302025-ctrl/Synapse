# Files

File-by-file living doc. Update it every build.

## Root
- `README.md` — what Synapse is and the hard rules, in brief.
- `CLAUDE.md` — standing instructions for every agent working in this repo.
- `.gitignore` — keeps secrets, builds and local tooling out of git.

## backend/
- `migrations/0001_init.sql` — initial Postgres schema: devices, consent, events, the graph
  (entities, edges), rhythms, suggestions, plans, embeddings; row-level security on every table.

## web/
- `face-demo.html` — standalone preview of the face: a button per mood, `?all` grid view,
  `?strip=<keep-alive>` pose sheet. Shows how to open it if loaded from `file://`.
- `preview-face.cmd` — double-click launcher: starts the preview server and opens the demo.
- `scripts/serve.mjs` — minimal static server for `web/` on 127.0.0.1 (default port 5179).
- `src/face/face.js` — the face engine: `createFace(element, options)` returns `setMood`,
  `setLevel`, `play`, `step`, `destroy`. Springs for every value, squash and stretch, eye
  follow-through, keyframed keep-alives. WebGL shader for the orb, 2D canvas for the eyes, a
  conic-gradient fallback without WebGL. Options: `mood`, `keepAlives: false`,
  `autoplay: false` (drive the clock with `step(seconds)`), `reduceMotion`.
- `src/face/moods.js` — the personality table: each mood's orb and eye targets, behaviour,
  tempo and entrance, and the keyframed keep-alives.

## docs/
- `PROJECT_CONTEXT.md` — single source of truth: decisions, plan, current status, next steps.
- `HOPE_REFERENCE.md` — Hope patterns to re-implement here (reference only).
- `ARCHITECTURE.md` — components, data flow, sync and cross-device triggers, the automation engine, security and platform constraints (decided versus proposed marked).
- `DATA_MODEL.md` — the built schema, the fixes planned for migration `0002`, proposed tables for the full product, the consent categories, data shapes, retention, export and deletion.
- `PRIVACY.md` — what is captured and where it stays, the consent model, storage and security, connectors, the language model, user rights and the legal alignment points.
- `FEATURES.md` — feature-by-feature living doc.
- `FILES.md` — this file.
- `dissertation/README.md` — the department's rules for the report (structure, formatting, Chapter 1 contents, citation minimums) plus the current title, aim, objectives and scope.
- `dissertation/ROADMAP.md` — plan for finishing the report: ethics and reference fixes first, then Chapters 3 to 5, terms to explain and panel questions.
- `dissertation/chapters/fyp_chapter1.md`, `fyp_chapter2.md` — Chapters One and Two for the final year project (Markdown with `[@key]` citations); built to `FYP_Chapter_1_Introduction.docx/.pdf` and `FYP_Chapter_2_Literature_Review.docx/.pdf`.
- `dissertation/FYP Topic Evaluation - Reworked Android Topic.docx` — the verifier report for the current topic (7.8 / 10), built by `build/eval_report_fyp.cjs`.
- `dissertation/requirements/Student_Routine_and_Focus_Survey.md` (+ `.pdf`) — requirements-elicitation questionnaire; never names ADHD or any condition.
- `dissertation/sources.md` — the verified source bank (APA, DOIs checked on Crossref).
- `dissertation/coursework/` — COS 411 coursework (literature review of Ramachandran et al., 2022).
- `dissertation/build/` — `build.cjs` turns chapters into Word and PDF and checks the department's rules; `refs.cjs` is the reference database; `pdf_blocks.py` is the PyMuPDF fallback for the paragraph-length check. Usage: `node build.cjs <out.docx> [chapter files...]`.
- `fyp/FYP_PROJECT_DEFINITION.md` — the final year project: title, problem, aim, objectives, scope, method-to-stage map, study design, evaluation, timeline, ethics.
- `synapse-product/SYNAPSE_FULL_SCOPE.md` — the full-scope product the FYP was cut from (kept intact; never named in submitted documents).