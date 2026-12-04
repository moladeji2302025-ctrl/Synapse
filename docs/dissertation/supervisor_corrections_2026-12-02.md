# Supervisor corrections: Prof Aderonke Oni

Meeting on 2026-12-02. Notes taken live from what the owner relays, in the owner's words where
possible. Nothing in the chapters is changed from these notes until the owner asks.

Status key: `[ ]` not done, `[x]` done.

## Her rule for Chapter 2 (relayed by the owner, 14:4x)
**Chapter 2 is meant to review existing systems, methods and techniques. A lot of what is
currently in the owner's document belongs in Chapter 3.** Applied to the marks below:
- Stays in Chapter 2: what existing systems did (and their problem, aim, methods, results,
  limitations, per her earlier instruction); what existing methods and techniques are, from
  the literature, with citations.
- Moves to Chapter 3: how this project will collect, learn, plan, act and be evaluated, its
  thresholds, weeks, architecture and its application of any technique.
- This settles the earlier doubts about items 17, 23, 24 and 26: the literature sentences in
  2.7 (Ariano, Deng, Mattioli & Paternò, Li) stay in Chapter 2; the description of how this
  system finds tasks moves.
- Still open: whether a general explanation of a technique (for example what DBSCAN or an
  association rule is) stays in Chapter 2 as a "technique" review. Her wording "methods and
  techniques" suggests yes, when it is cited and not tied to this project. Confirm.

## Corrections

All from her comments on the Chapter 1 Google Doc, 14:06 to 14:11. Where each sits is as shown
in the screenshots the owner sent.

### Chapter 1, 1.2 Statement of the Problem (last two paragraphs, just before Table 1.1)
1. [x] Paragraph "The project has implemented this design as an Android application. A Supabase
   server underpins the application and agile, short development cycles were utilised."
   Her comment (14:06): "?"
2. [x] Paragraph "For offline evaluation, simulated students with defined rules were examined
   along with the aforementioned public student phone behaviour dataset. A static segmentation
   baseline, a never-increase baseline and a static criterion baseline were also analysed. For
   live evaluation, weeks 1-3 involved observation and behaviour analysis. Weeks 4-6 focused on
   implementing and toggling on and off the day scheduler and automation. Table 1.1 indicates
   how each objective has been addressed and what has been produced."
   Her comment (14:07): "what is this?"

### Chapter 1, 1.3 Aim and Objectives
3. [x] **Objective 1** ("To analyse requirements through literature and survey analysis
   (surveying 30+ students)."): her suggestion, **Delete** (14:08).
4. [x] **Objective 3** (from "behaviour analyser which analyses a student's behaviour based on
   their manual behaviour configuration, an automation policy which defines suggested,
   prompted and fully automated behaviour, a day scheduler and automation rules. Design is
   undertaken using UML diagrams and detailed algorithms incorporating static criteria."):
   "remove explanation. it should be 1 sentence that is complete and concise." (14:09)
5. [x] **Objective 4:** **Delete** the sentence "Development is conducted in short agile cycles
   following a 2 student pilot." (14:10). The first sentence, "To implement the design as a
   Kotlin Android application with a Supabase server.", stays.
6. [x] **Objective 5:** **Delete** the sentence(s) after the first line: "Simulated students
   with defined rules and differing noise levels, and the aforementioned public student phone
   behaviour dataset are analysed. Comparisons are also made with a static segmentation
   baseline, a never-increase baseline and a static criterion baseline." (14:10). The first
   sentence, "To perform offline evaluation of the behaviour analysers and automation policy.",
   stays.
7. [x] **Objective 6** (whole objective, from "To evaluate the system with students. Precision
   and recall are analysed..." to "...students' missed appointments are analysed."):
   "rewrite into a single sentence" (14:11).
   Draft, 24 words: "To evaluate the system with students through precision and recall,
   scheduler error, automation acceptance, reversal and false automation, usability, executive
   function and missed appointments." Dropped from the objective, to go in Table 1.1 or the
   methodology: "verified behaviour patterns", "toggling", the SUS and ADEXI names, and the
   pre- and post-automation on and off days. Not yet applied to the chapter.

### Chapter 2, headings
8. [ ] Highlighted heading **2.2 Students' Executive Function**, directly followed by the
   sub-heading 2.2.1 with no text between them. Her comment: "Headings should not be hanging."
   Her comment on the same heading in the Google Doc (14:12): "introduce the section". So 2.2
   needs a short introductory paragraph before 2.2.1. The same applies to any heading that
   goes straight into a sub-heading.

### General
9. [ ] "Every figure must have a source." Applies to the 18 figures added to Chapter 2 (the
   schematics, graphs and architecture diagrams, Figures 2.1 to 2.18). Each needs a source line
   under its caption. Plan: "Source: Author's own design" for figures I drew from the project
   design, and "Adapted from ..." with the citation where a figure follows a published model
   (for example Figure 2.16, TAM and UTAUT, from Davis, 1989 and Dwivedi et al., 2019, and
   Figure 2.5, DBSCAN, from Schubert et al., 2017). Not yet applied.

### Chapter 2, Figure 2.1 (prospective memory stages and executive processes)
10. [ ] "characters in the figure are not legible" (14:15). The text inside the figure is too
    small at the size it is printed. Very likely true of all 18 figures, which were drawn the
    same way (text about 13 to 16 units on a 900-unit canvas, shown at about 15 cm wide, so
    roughly 8 to 9 pt on the page). Plan: redraw every figure with text of at least 10 to 12 pt
    at print size, fewer words per box, and the canvas sized to the page so nothing shrinks.
    Not yet applied.
11. [ ] Same figure, "include source" (14:17). Same as item 9.

### Chapter 2, Figure 2.2 (manual and automated cognitive offloading)
12. [ ] "increase font size" (14:17). Same as item 10.
13. [ ] "include source" (14:17). Same as items 9 and 11.
14. [ ] "Add space" (14:17), shown as a suggested edit with no visible position. Most likely
    more space between the figure caption and the paragraph below it ("Application to this
    study."), but ask her. Not yet applied.
    A second screenshot of the same comments shows the "Add space" card level with the
    heading "2.3 Routines and Habits" at the foot of the page, so it may instead mean more
    space before heading 2.3. Still unclear.

### Chapter 2, 2.3 Routines and Habits
16. [ ] The line "Two months, three times/Each." under the heading 2.3 is highlighted, with her
    comment "??" (14:28). It is a leftover note in the owner's own text, not part of the
    section, and she cannot tell what it is. Likely to be deleted, or replaced with the
    introductory sentence the section needs; the owner decides. Not yet applied.
    In the same screenshot the "Add space" card (item 14) sits level with the heading 2.3,
    which fits "add space before heading 2.3" better than "after the figure caption".

### Chapter 2, 2.3.1 "Application to this study" (the paragraph about weeks 1 to 3 and Figure 2.3)
17. [ ] "You can not do this in chapter 2. Everything relating the proposed system should be in
    chapter 3." (14:31). She highlighted the whole paragraph: "The first three weeks are for
    observation, so each weekday is seen at least three times before a routine is proposed.
    Figure 2.3 shows how observation, planning and automation follow one another across the
    six-week study. A pattern seen fewer than three times stays provisional. Every routine is
    rechecked as new data arrives."
    Reading of the scope of this: it is not only this paragraph. The same applies wherever
    Chapter 2 describes the proposed system's own design, study plan or thresholds. Not yet
    applied.

### Chapter 2, 2.3.1 "Overview of Routines and Habits" (added section)
18. [ ] **Delete** the heading "2.3.1 Overview of Routines and Habits" (14:31). The other added
    "Overview of ..." headings (2.4.1, 2.5.1, 2.5.2, 2.6.1 to 2.6.3, 2.7.1, 2.8.1, 2.9.1,
    2.10.1, 2.10.2, 2.11.1, 2.12.1, 2.13.1, 2.14.1 to 2.14.3, 2.15.1, 2.15.2) follow the same
    pattern; whether she wants them all removed is not stated. Ask.
19. [ ] On the "Definition." paragraph: "check, there are some repetitions with what has been
    said before" (14:33). Fair: the definition I added restates what the owner's own 2.3 text
    already says about routines and habits. The same overlap is likely in most of the added
    concept paragraphs, because the owner's sections already define the concept.
20. [ ] **Delete** the label "How it works and equation." (14:34). Not stated whether the
    other run-in labels ("Definition.", "Components.", "Application to this study.") go too.
21. [ ] "Add space (71 times)" (14:34), a bulk suggestion that appears 71 times in the
    document. It is not clear where, but it is probably the spacing between paragraphs,
    figures, captions and headings (see item 14). Not yet applied.
22. [ ] Again on the "Application to this study." paragraph: "You can not do this in chapter 2.
    Everything relating the proposed system should be in chapter 3" (14:31). Same as item 17.

### Chapter 2, 2.4.1 "Overview of Android Activity Data Collection" (added section)
23. [ ] The whole added section (definition, how it works and components, architecture and
    equation, application, Figure 2.4): "remove from here. In chapter 3 when you are
    discussing methodology for objective 1, you can use it." (14:36). So this material is
    kept, but moves to Chapter 3, under the methodology for objective 1.
    It also shows how she is numbering the objectives: with the original Objective 1
    (requirements) deleted (item 3), "objective 1" is now the data-gathering objective, which
    is about collecting Android data. That fits the renumbering and confirms that Chapter 3
    should discuss the methodology objective by objective. Not yet applied.
    A second screenshot shows the highlight running to the end of the section: Equation 2.2,
    Figure 2.4 and the "Application to this study." paragraph, so all of it moves.
    **Format fault seen in that screenshot (not her comment):** in Google Docs the equation
    "duration = t_close - t_open (2.2)" shows with the number glued to the equation and the
    subscripts underlined as spelling errors, instead of the number sitting at the right
    margin. The equation layout I used (centre and right tab stops) does not survive in Google
    Docs. When the equations are redone, use a layout that holds in Google Docs, for example a
    borderless two-cell table row, or the editor's own equation object.

### Chapter 2, 2.5 Location and Places (the owner's own text)
24. [ ] Highlighted from the heading "2.5 Location and Places" through the first paragraph
    ("Often people describe what they are doing. Phones can establish where they are...") and
    into the second ("An example shows how DBSCAN finds a place..."): "is this needed?" (14:37).
    She asks; she does not say delete. Possible reasons: this part describes how the proposed
    system works (see items 17 and 23), or it adds nothing the reader needs. Ask her which.
    Not yet applied.
    **Her answer, relayed by the owner:** since the owner is not reviewing it as literature
    there, it should not be in Chapter 2; the owner should talk about it in Chapter 3. So 2.5
    (the owner's own text, including the DBSCAN example) moves to Chapter 3. This is the same
    reason behind items 17 and 23: **Chapter 2 is a literature review, so a passage that does
    not review studies (it only describes how this system works) belongs in Chapter 3.**

### Chapter 2, 2.5.1 "Overview of DBSCAN Clustering" (added section)
25. [ ] A suggested edit "Add paragraph" (14:40) at the end of the Definition paragraph, just
    before the run-in label "How it works and components." So she wants a paragraph break
    there: each part (definition, how it works, and so on) as its own paragraph, not run
    together in one block. I had merged them to avoid short paragraphs; this undoes that.
    This probably explains item 21 ("Add space (71 times)"): the 71 places may be these
    merged blocks, each needing its parts separated. Not yet applied.

### Chapter 2, 2.7 Discovering Tasks from Behaviour (the owner's own text)
26. [ ] The whole section, from the heading through the paragraphs on tasks and rules, on
    recent work, and on association rules and seeded candidate rules: "chapter 3" (14:44).
    So 2.7 moves to Chapter 3, the same reason as items 17, 23 and 24. Not yet applied.

### Chapter 2, system architecture and anything about the system itself
27. [ ] "System architecture and anything else relating to the system itself should be moved to
    chapter 3." Covers: the added 2.15.1 Overview of the System Architecture and Figure 2.17
    (the architecture figure); the system-specific diagrams (Figures 2.3, 2.9 to 2.15); the
    "Application to this study" paragraphs; and the owner's own passages that describe the
    system (see the knock-on list). Not yet applied.

28. [ ] The added section "2.15.1 Overview of the System Architecture" (definition,
    components and how it works): "chapter 3" (14:55). Confirms item 27.
    In the same screenshot the last rows of Table 2.1 (technologies: the Supabase and Agile
    rows and the header row) show as struck through, as suggested deletions. Not clear who
    marked them or whether the whole table goes. It would fit her rule, since the table
    describes the technologies chosen for this project. Check whether Table 2.1 and the
    paragraph introducing it ("There is a rationale behind the technologies selected...") are
    to move to Chapter 3.

### Chapter 2, existing systems and related works (high priority)
29. [ ] "She has not seen anything relating to existing systems and related works in my chapter
    2, and that is one of the most important parts." (relayed by the owner). The chapter does
    have 2.16 "Analysis of Current Systems" and Table 2.2, near the end, but it may not read
    as a related-works review: it groups systems and lists what each does and lacks. Her
    earlier instruction (item set from 2026-11-30, in memory) is that for every study
    reviewed the chapter gives: the author(s); the problem addressed; the aim or goal; the
    methodology (techniques, tools, data and what each is used for); the results; and the
    limitations. The current text does not give those for each study. Plan: once the system
    material has moved to Chapter 3, make related works the main part of Chapter 2, one entry
    per study in that format. Not yet applied.

30. [ ] On related works: use existing systems as the basis, "screenshots, even, if they are
    available online" (relayed by the owner). So each related system should be shown with a
    screenshot of the real system where one is available. Each screenshot is a figure, so
    item 9 applies: it needs a source line citing where it came from (the paper, the project
    page, or the app listing), and it must be a real image of that system, never redrawn or
    mocked up. Whether a screenshot can be reproduced depends on the licence of its source;
    check before use. Not yet applied.
    The owner then relayed, in short: "Review existing systems." Taken as the instruction
    behind items 29 and 30: Chapter 2's main content is a review of existing systems.

31. [ ] "Don't generalize e.g. ADHD systems, review exact existing systems." Each related-works
    entry must be one named system (or one named study), not a category. Entries in the
    current 2.16 and Table 2.2 that are categories or generic labels, and so need replacing
    with a named system:
    - "ADHD applications" (drawn from a review, Hernandez-Capistran et al., 2025) and the
      "Student planner and timetable apps used in Nigeria" sentence;
    - "Digital self-control tools" (Monge Roffarello & De Russis, 2023);
    - "Behaviour modelling" (Banovic et al., 2016) and "Behaviour change analysis"
      (Koch et al., 2020), which need the name of the system or model each study built;
    - "Home automation recommender" (Mattioli & Paterno, 2025), "Smart home feedback
      learner" (Busetty & Mishra, 2021) and "ADHD student behaviour management design"
      (Zhu et al., 2026), which need the names they were given, if any.
    Entries that are already named systems: TYDR, RecencyMiner, StudentLife, RoutineMaker,
    Sugilite, laTAPE, SortOut, AutoDroid, AppAgent, FingerTip 20K. Not yet applied.
32. [ ] "Then don't include them if not exact." (relayed by the owner). Rule: an entry stays in
    the related works only if it is one exact, named system or study. If no exact system can be
    named, the entry is dropped, not kept as a category. So the generic entries in item 31 go
    unless a real name is found. The literature that supports the problem (Chapter 1 and the
    start of Chapter 2) can still cite those studies; they just are not presented as related
    systems. Not yet applied.

### Chapter 2, heading 2.2.3
15. [ ] On the heading "2.2.3 Existing Support" (words "Existing Support" highlighted): "for what?"
    (14:23). The heading does not say what the support is for. Possible fix: name it in the
    heading, for example support for students with executive function difficulties. That is my
    reading; ask her. Not yet applied.

## Questions to ask her / still unclear
- **Item 15:** does she want the heading reworded to say what the support is for, or the first
  sentence of the section changed? Note the heading in the Google Doc reads "2.2.3 Existing
  Support", while the chapter file has "2.2.3 Existing Support and Its Limits"; check which
  version she is marking.
- **Item 14:** where should the space go? Between the figure and its caption, between the
  caption and the next paragraph, or before the heading 2.3 that follows?
- **Item 16:** the owner should say what "Two months, three times/Each." was meant to be (it
  looks like a note about habits taking about two months and each weekday seen three times),
  so it can be deleted or turned into a proper sentence.
- **Item 9:** is "Source: Author's own design" acceptable for the system diagrams (architecture,
  rule engine, planner, autonomy levels), or does she want a citation for those too? Do the
  tables (Table 1.1, 2.1, 2.2) need a source line as well?
- **Item 8:** answered by her second comment, "introduce the section" (see item 8). Still
  worth checking whether she wants an introduction under every heading that goes straight into
  a sub-heading. In the current chapters only 2.2 does that.
- **Items 1 and 2:** what exactly is the problem with these two paragraphs? She wrote "?" and
  "what is this?" and gave no instruction. Possibly they describe the method and the
  implementation inside the problem statement, but that is a guess; ask her.
- **Item 3 (delete Objective 1):** do the requirements and the 30+ student survey leave the
  project entirely, or only the objectives list? If only the list, where does the requirement
  analysis go? The department's fixed objective order starts with requirements. Table 1.1
  row 1, the methodology paragraph and the other objectives' numbering depend on the answer.
- **Items 5 and 6:** the deleted sentences hold the pilot, the simulated students and the
  three baselines. Do they move to the methodology, or are they dropped from Chapter 1?
- **Numbering:** once Objective 1 goes, objectives renumber (the old 2 to 6 become 1 to 5) and
  Table 1.1 must match.

- **Item 17 (the big one):** how far does it reach? On 2026-12-01 she posted a notice to
  everyone: for every concept, give the definition, what it is, how it works, components,
  equation, schematic and architecture, and "how they apply to the proposed study". Today she
  says everything relating to the proposed system belongs in Chapter 3. Ask her which of these
  she wants in Chapter 2:
  (a) concept overviews only, with no sentence about this project at all;
  (b) concept overviews plus a one-line link to why the concept is used here, with the design
      detail (thresholds, weeks, the system's own steps) in Chapter 3;
  (c) something else.
  Also ask where the concept "Application to this study" paragraphs and the system figures
  should go, and whether the existing Chapter 2 sentences that start "The proposed system..."
  (2.4, 2.5, 2.6, 2.7, 2.8, 2.9, 2.10, 2.11) and Section 2.15 (technologies and Table 2.1) also
  move.

- **Items 18 to 20:** does she want every added "Overview of ..." heading and every run-in label
  removed, so the concept material reads as ordinary paragraphs under the existing headings?
  She only marked the ones in 2.3.1.
- **Item 19:** which of the added definitions overlap with the owner's own text? Check each
  section; where the owner's paragraph already defines the concept, the added definition
  should go and only what is new (components, equation, schematic) should stay.
- **Item 21:** where are the 71 places? Ask her to point at one or two; the bulk count suggests
  a consistent spacing rule (for example space after every figure, caption and paragraph).

- **Item 23 and item 17 together:** the pattern so far is that what describes how the proposed
  system collects, learns or acts goes to Chapter 3, organised under the objective it serves
  (collection under objective 1, and so on). Ask whether Chapter 2 should keep only the
  general concept (what the Android usage statistics service or DBSCAN is, in general terms),
  and confirm that Chapter 3 follows the objectives in order.

- **Item 24:** answered: 2.5 goes to Chapter 3. Still to confirm with her: the whole of 2.5, or
  only the parts that are not literature? And, by the same test, which of the owner's other
  Chapter 2 sections fail "does it review studies?" The ones most at risk, because they
  describe how the system works with little or no cited literature: 2.6 (the thresholds and
  half-life), 2.7, 2.8 (the planner), 2.9 and the level-by-level detail in 2.10, 2.11 and 2.15.
  A test the owner can apply: keep a passage in Chapter 2 only if it summarises what cited
  studies did or found; move it if it describes what this project will do.

- **Item 25:** she accepts the labelled structure here (she asks for a paragraph break, not
  deletion) but struck the label "How it works and equation." in 2.3.1 (item 20). Ask whether
  the labels stay once each part is its own paragraph. And does 2.5.1 stay in Chapter 2 at all,
  given that she moved 2.5 to Chapter 3 (item 24)? She marked 2.5.1 only for a paragraph break.

- **Item 26:** the whole of 2.7 is marked "chapter 3", but part of it is literature: trigger-
  action programming (Ariano et al., 2022), the location-aware tool (Deng et al., 2024), the
  smart-home recommender (Mattioli & Paternò, 2025) and Sugilite (Li et al., 2017). Those
  studies are also covered in 2.9 and 2.16. Ask whether those few sentences stay in Chapter 2
  (in 2.9 or 2.16, where related systems are reviewed) and only the description of how this
  system finds tasks moves, or whether all of 2.7 goes. Without a ruling, move only what
  describes this system and keep the literature sentences.

- **Item 29:** did she reach 2.16 at all? She says she saw nothing on existing systems, which
  may mean she stopped reading before it, or that 2.16 does not look like related works to
  her. Ask her. Also: which studies does she expect (the ones already cited, such as
  RoutineMaker, Sugilite, laTAPE, AutoDroid, AppAgent, SortOut, StudentLife, TYDR), and is a
  table acceptable if each study also has its own paragraph?
- **Item 29, a limit to be honest about:** for most of the sources the owner cites, results and
  limitations can only be written after reading the paper. The earlier Chapter 2 rewrite saw
  many of them only as abstracts. Each entry's results and limitations should be checked
  against the paper before it goes in.

- **Item 30:** which systems have usable screenshots? Candidates to look for: RoutineMaker,
  Sugilite, laTAPE, AutoDroid, AppAgent, SortOut, TYDR and StudentLife (several publish
  figures in their papers, and some have project pages or open-source repositories). Some
  will have none, and a paper's own figure may need permission to reproduce; ask her whether
  a figure taken from a paper with a full citation and source line is acceptable, or whether
  she wants only screenshots of the running app.

- **Item 31:** for the ADHD side, which exact apps does she want? The cited review
  (Hernandez-Capistran et al., 2025) analysed many apps and the owner's text names none, and the
  therapy app in Knouse et al. (2022) is not named in the owner's text. The names must come
  from reading those papers or searching for the apps; never guess a name. Settled by item 32:
  if no named system can be found, leave it out. The related works may then be shorter, so the
  ten named systems (and any more found) carry the section; ask her whether that is enough
  or whether she wants more exact systems found.

## Knock-on places to check when the corrections are applied (not changed yet)
- **Item 17** affects the most: all "Application to this study" paragraphs added to Chapter 2;
  Figures 2.3, 2.9, 2.10, 2.11, 2.12, 2.13, 2.14, 2.15 and 2.17 (system-specific diagrams);
  2.15.1 System Architecture; and the owner's own sections about the proposed system. Chapter 3
  (research methodology: requirements, data, design of the system, plan for evaluation) would
  receive them, and Chapter 3 is not written yet.
- Table 1.1 (rows for objectives, methods and outputs).
- 1.4 Methodology paragraph, which mentions the requirements survey and the pilot.
- Chapter 2, 2.1 Preamble and 2.15 (agile and the pilot), and the new 2.15.2 agile section,
  which mention the pilot.
- The aim line ("...Android behaviour pattern aware automation system for students.") is not
  the full title; she has not commented on it.

## Applied 2026-12-03 (Chapter 1, on the Google Doc download)
Items 1 to 7 are done in `FYP_Report_Ch1_supervisor_edits.docx`. Objectives are now 1 to 5 (data,
design, implementation, offline evaluation, student evaluation). The relayed note that objectives
1 and 2 must be precise and straight to the point is applied: 1 is "To collect phone behaviour data
from 15+ students for 6 weeks, with a consent toggle for each data type." and 2 is "To design the
behaviour pattern analyser, behaviour analyser, automation policy, day scheduler and automation
rules." The public dataset moved out of objective 1 to 1.4 and Table 1.1. Table 1.1 moved to 1.4.
