// Builds the verifier report for the reworked FYP topic (fyp-topic-verifier skill output).
const fs = require('fs');
const { Document, Packer, Paragraph, TextRun, Table, TableRow, TableCell, WidthType, HeadingLevel, AlignmentType, BorderStyle, ShadingType } = require('docx');

const FONT = 'Calibri';
const p = (text, opts = {}) => new Paragraph({ spacing: { line: 360, after: 120 }, children: [new TextRun({ text, font: FONT, size: 22, bold: !!opts.bold, italics: !!opts.italics })] });
const h1 = (t) => new Paragraph({ heading: HeadingLevel.HEADING_1, spacing: { before: 300, after: 120 }, children: [new TextRun({ text: t, font: FONT, size: 30, bold: true })] });
const h2 = (t) => new Paragraph({ heading: HeadingLevel.HEADING_2, spacing: { before: 200, after: 100 }, children: [new TextRun({ text: t, font: FONT, size: 25, bold: true })] });
const bullets = (items) => items.map(t => new Paragraph({ bullet: { level: 0 }, spacing: { line: 360, after: 60 }, children: [new TextRun({ text: t, font: FONT, size: 22 })] }));
const border = { style: BorderStyle.SINGLE, size: 4, color: '999999' };
const borders = { top: border, bottom: border, left: border, right: border };
function table(headers, rows, widths) {
  const total = widths.reduce((a, b) => a + b, 0);
  const cell = (t, w, head) => new TableCell({
    width: { size: w, type: WidthType.DXA }, borders,
    shading: head ? { type: ShadingType.CLEAR, fill: 'E7E6E6' } : undefined,
    margins: { top: 60, bottom: 60, left: 90, right: 90 },
    children: [new Paragraph({ children: [new TextRun({ text: String(t), font: FONT, size: 20, bold: !!head })] })],
  });
  return new Table({ width: { size: total, type: WidthType.DXA }, columnWidths: widths,
    rows: [new TableRow({ tableHeader: true, children: headers.map((h, i) => cell(h, widths[i], true)) }),
      ...rows.map(r => new TableRow({ children: r.map((c, i) => cell(c, widths[i], false)) }))] });
}
const gap = () => new Paragraph({ spacing: { after: 120 }, children: [] });

const title = 'Design and Implementation of an Android Routine-Aware Task Automation System for University Students';
const C = [];
C.push(new Paragraph({ spacing: { after: 120 }, children: [new TextRun({ text: 'FYP Topic Evaluation (reworked topic, version 3, new title and chapters)', font: FONT, size: 40, bold: true })] }));
C.push(p('Topic: ' + title));
C.push(p('Project type: Software development, with a small user study as the evaluation'));
C.push(p('Evaluation date: 26 November 2026'));
C.push(p('Note on independence: this topic was designed, reworked and scored in the same working session, against the same standard. Version 1 of the scoped topic scored 7.7 and the first evaluation of the larger project scored 5.4. Version 3 changes only the title and aim, and adds the closest prior system found in new searches. The scores rest on the definition document, the reference audit and the searches below, and sit at the edge of the pass line, so confirm each point with your supervisor.', { italics: true }));

C.push(h1('1. Viability Score'));
C.push(p('Title word count: 13 words. Within the 15-word limit. The title now follows the department convention.', { bold: true }));
C.push(p('Overall score: 7.8 / 10 (7.84 before rounding). Verdict: proceed after the listed refinements. The retitle costs a little because the title and aim no longer name the problem, and new searches found closer prior work, which lowers novelty. The score is just under the pass line.', { bold: true }));
C.push(p('If the student proceeds as is, the project is achievable and defensible, but it still depends on ethics approval arriving early and on recruiting 15 students for six weeks. The definition now states what happens if either slips. Version 2 corrected a flaw in version 1 (a routine rule that needed more weeks of data than the study provided), added a pilot, added randomised automation-on and automation-off days, and rebuilt Chapters One and Two for the new scope, which cite 54 references, 61.1% of them from 2021 on. Version 3 adds RoutineMaker (2012), the closest prior system, and states how the project differs.'));

C.push(h1('2. Metric Breakdown'));
C.push(p('Interest alignment was not scored because no interests were supplied. Its 5% was redistributed by dividing the other weights by 0.95.'));
C.push(table(['Dimension', 'Weight', 'Score', 'Justification'], [
  ['Departmental standards alignment', '21.1%', '8.0', 'Title within 15 words and in department style; problem statement specific and cited; objectives measurable. The aim and title no longer name the executive-function problem.'],
  ['Feasibility within one year', '21.1%', '7.8', 'One platform, one automation type, 15 students for six weeks, a month-by-month plan, a pilot and stated contingencies. Remaining risks are ethics timing, recruitment and phone background limits.'],
  ['Technical and academic rigour', '31.6%', '8.2', 'Every method has a stage, inputs, outputs and thresholds frozen after a pilot; weeks 1 to 3 learn and weeks 4 to 6 test; baseline named; randomised on and off days. No separate control group.'],
  ['Literature backing and novelty', '26.3%', '7.3', 'Part A 7.8 (61.1% from 2021 on, a narrow pass). Part B 6.5 (RoutineMaker already detects routines and automates tasks; the student context, plan and executive-function evaluation are new).'],
  ['Interest alignment', 'skipped', 'n/a', 'No interests supplied.'],
  ['Weighted total', '100%', '7.8', '(8.0 x 0.211) + (7.8 x 0.211) + (8.2 x 0.316) + (7.3 x 0.263) = 7.84'],
], [2600, 900, 800, 5060]));
C.push(gap());

C.push(h2('Departmental standards alignment (8.0)'));
C.push(p('The project applies computing techniques (density clustering, periodic pattern mining, a rule engine) to a problem taken from the literature, and the outcome is a new system. Each objective has one method and a measurable result. The objectives follow the natural flow: requirements, data, design, implementation, evaluation. The study design (three weeks of learning, three weeks of intervention) now matches what objectives 2 and 5 require.'));
C.push(p('Problem statement assessment', { bold: true }));
C.push(table(['Test', 'Finding', 'Status'], [
  ['Names one specific problem', 'Executive function lapses cause missed commitments, and the tools that exist need set-up effort that lapses remove.', 'Pass'],
  ['Says who is affected and where', 'University students, with Nigerian and Ethiopian evidence.', 'Pass'],
  ['Gives evidence of scale or consequence', 'Cited effect on grades and a 25.1% prevalence of high attention-deficit symptoms among Ethiopian undergraduates.', 'Pass'],
  ['Identifies the gap in existing work', 'Tools need manual effort; routine systems measure only; RoutineMaker (2012) automated routines for general users without a plan, a student setting or an executive-function measure; proactive agents are general-purpose.', 'Pass'],
  ['Is not a solution in disguise', 'The problem is stated without naming a system as the need.', 'Pass'],
  ['Leads directly to the aim', 'The aim states the system and its users. The problem is executive-function lapses, which the aim and title no longer name, though objective 5 measures it.', 'Pass, weaker'],
  ['Backed by cited sources', 'Each claim carries a recent, peer-reviewed source.', 'Pass'],
  ['Sources support the claims', 'The key claims rest on sources read in abstract; the title-only sources were dropped from this list. Check the full papers before the defence.', 'Pass, with a check'],
  ['Gap confirmed by search', 'Searches found close work on each part (RoutineMaker is the closest) but no system that combines passive phone learning, a plan and a confirmed condition-triggered task for students. The search was limited to web search.', 'Pass, with a limit'],
], [2300, 5500, 1560]));
C.push(gap());

C.push(h2('Feasibility within one year (7.8)'));
C.push(p('The build is one Android app with a Supabase backend, a collector, a learner, a planner and one automation type. The study needs 15 students for six weeks. The month-by-month plan in the definition fits twelve months, with the ethics application in month 1 and a two-student pilot in month 7. The definition also states contingencies: published datasets to test the learner while ethics is pending, a fallback of 10 participants, and dropping the always level before the ask-first level. Remaining risks, in order:'));
C.push(...bullets([
  'Ethics approval timing. Apply in months 1 to 2.',
  'Recruitment. The fallback is 10 participants, stated as a limit.',
  'Background limits on some phone makes, which can delay triggers. Trigger delay is recorded as a result.',
]));
C.push(p('Nothing needs to be cut further. Windows, web, screen automation and document extraction are already out of scope.'));

C.push(h2('Technical and academic rigour (8.2)'));
C.push(p('Part A: problem-solving and evaluation. Routine precision, recall and F1 are measured against participant-confirmed routines and against a fixed-slot baseline. Starting thresholds are tuned on pilot data and then frozen before the study, and routines learned in weeks 1 to 3 are tested on weeks 4 to 6, which avoids testing on tuning data. Automation is judged by acceptance, cancellation and false triggers. The effect on missed commitments and executive function is measured before and after. Automation is switched on or off on randomly chosen days, so each student has their own comparison days, which helps separate the system from term pressure. The limit is the absence of a separate control group, which the definition states.'));
C.push(p('Part B: feasibility of each method. Each method is justified against an alternative (mining against deep learning, density clustering against grid cells, a rule engine against a learned policy), and each is achievable on small personal data. The routine-window rule for automation is the least certain.'));
C.push(p('Part C: methods across the stages.'));
C.push(table(['Stage', 'Method or tool', 'How it is applied', 'Feasible', 'Gap'], [
  ['Requirements', 'Literature review; survey of 30 or more students', 'Descriptive analysis; prioritised list', 'Yes', 'None'],
  ['Data collection', 'Android usage statistics; location; consent screen', 'Six weeks, 15 or more students, sessions uploaded', 'Yes, with ethics', 'Ethics timing'],
  ['Place finding', 'DBSCAN', 'eps 50 m, minPts 5; student names each place', 'Yes', 'None'],
  ['Routine learning', 'Periodic mining; association rules; recency weighting', 'At least 3 observations, support at least 0.67, confidence at least 0.6, four-week half-life; tuned on pilot data, frozen, tested on weeks 4 to 6', 'Yes', 'Thresholds set by pilot'],
  ['Daily plan', 'Rule-based planner', 'Calendar entries first; routines by median start and confidence', 'Yes', 'None'],
  ['Automation', 'Condition-action rule engine', 'Do Not Disturb on arrival in the routine window; voice and notification first', 'At risk', 'Phone-maker background limits'],
  ['Implementation', 'Kotlin; Supabase; agile', 'Short cycles ending in tested builds', 'Yes', 'None'],
  ['Evaluation', 'Precision, recall, F1; SUS; ADEXI; counts', 'Before and after; randomised on and off days; fixed-slot baseline', 'Yes', 'No separate control group'],
], [1300, 2000, 2800, 900, 2360]));
C.push(gap());
C.push(p('Questions the student must be able to answer:'));
C.push(...bullets([
  'Why support 0.67 and confidence 0.6, and what did the pilot show about them?',
  'How is a routine confirmed, and how do you count a routine the system missed?',
  'What does "false trigger" mean in code, and how is it logged?',
  'What would you conclude if missed commitments fall but ADEXI does not?',
  'What did you contribute beyond combining a mining library, a database and a rule engine?',
]));

C.push(h2('Literature backing and novelty (7.3)'));
C.push(p('Part A: literature backing of the student\'s own work (7.8). The audit covers the references actually cited in the rewritten Chapters One and Two.'));
C.push(table(['Measure', 'Result', 'Departmental standard', 'Status'], [
  ['References counted', '54', 'Not stated', 'n/a'],
  ['Share within the last five years (2021 on)', '33 of 54 = 61.1%', '60% or more', 'Pass'],
  ['Older than five years', '21, including the foundational methods and measures (Agrawal 1993, Davis 1989, Schubert 2017, Lewis 2018, Dwivedi 2019), RoutineMaker (2012), the closest early system, and several 2016 to 2020 studies', 'Foundational only', 'Acceptable if labelled'],
  ['Peer-reviewed (journals and refereed proceedings)', '54 of 54; two conference papers are cited by page and have no DOI', 'Majority peer-reviewed', 'Pass'],
  ['Websites', '0', '10% or less', 'Pass'],
  ['Unverifiable references', '0: 52 resolve by DOI on Crossref and 2 were found by search (ICLR 2026 and CHI 2026 pages)', 'None', 'Pass'],
], [2700, 3400, 1800, 1460]));
C.push(gap());
C.push(p('The recent share clears the 60% standard by about one point, so a single removed recent reference could put it under. Replace two or three of the 2016 to 2020 studies with 2021-onward equivalents to build a safer margin. The older methods papers are the standard references for their techniques and should be labelled as foundational.'));
C.push(p('Part B: novelty benchmark (6.5). Seven differently worded searches covered the problem, the method, the domain and the Nigerian student setting. Quartile could not be confirmed with SCImago in this session. Closest work found:'));
C.push(table(['Paper', 'Year and venue', 'What it did', 'How the proposal differs'], [
  ['RoutineMaker: Towards End-User Automation of Daily Routines Using Smartphones. Antila, Polet, Lamsa and Liikka', '2012, IEEE PerCom Workshops', 'Android prototype that collects usage data, detects routines by location and app use, and lets users turn them into automated tasks; two-week user study.', 'The closest system. It is 14 years old, general-user, with no daily plan, no student or Nigerian setting, no executive-function evaluation and no confirm-first levels. State these differences explicitly.'],
  ['FingerTip 20K: A Benchmark for Proactive and Personalized Mobile LLM Agents. Yang, Li, Zhao, Yan, Ding, Xu and Li', '2026, ICLR', 'Benchmark of 20K real Android demonstrations for proactive suggestion; best model 12.8% success against 30.3% for humans.', 'A general benchmark. The proposal builds and tests a student-facing system with a plan and user-confirmed actions.'],
  ['ProactiveMobile: A Comprehensive Benchmark for Boosting Proactive Intelligence on Mobile Devices', '2026, arXiv preprint', 'Predicts actions from profile, device status, world information and behaviour.', 'A benchmark, not a deployed system.'],
  ['AutoDroid: LLM-powered Task Automation in Android. Wen et al.', '2024, MobiCom', 'Completes Android tasks from a typed command.', 'Reactive. The proposal acts when learned conditions are met.'],
  ['Scaffolding Metacognition with GenAI. Zhu, Yu and Luo', '2026, CHI', 'Co-design with 20 university students with ADHD and five experts.', 'A design study. The proposal builds and evaluates a system from passive data.'],
  ['Routine-mining and life-logging work (DailyLLM, AutoLife, AWARE Narrator); Google patent on suggesting routines from action sequences; Gemini Intelligence on Android', '2024 to 2026', 'Detect, log or narrate routines; suggest automations on screen.', 'They describe behaviour or suggest generic automations. The proposal also plans and tests a student-facing trigger. Gemini Intelligence is a commercial product, so a student project must not claim the idea is new.'],
  ['Student planner and timetable apps in Nigeria (for example myStudyFocus at Unilag and Android timetable apps at FUT Minna)', 'Various', 'Timetables and reminders entered by the student.', 'They need manual entry. The proposal learns the routine without it.'],
], [2800, 1500, 2700, 2360]));
C.push(gap());
C.push(p('Novelty is the combination and the context: a student population in Nigeria, passive learning, a daily plan and a confirmed task trigger, evaluated with executive function measures. RoutineMaker is the one system the project must be defended against, so Chapter Two must describe it and say how this work differs. That still meets the undergraduate standard (a new context, population and evaluation), but only if the difference is stated.'));

C.push(h1('3. Refinement Path'));
C.push(h2('Changes by dimension (scores below 8.5)'));
C.push(...bullets([
  'Feasibility (7.8 to 8.5): submit the ethics application in month 1 and record the date; line up recruitment through lecturers and the counselling unit before the study; run the pilot on two phone makes to prove the collector survives background limits.',
  'Rigour (8.2 to 8.8): write the pilot protocol, record the frozen thresholds with their dates, and state in the report how the randomised on and off days were assigned.',
  'Literature (7.3 to 8.5): Chapter Two now describes RoutineMaker and states how the project differs. Next, replace two or three 2016 to 2020 references with 2021-onward ones to widen the 61.1% margin; read the full papers behind the key claims; keep Risko and Gilbert (2016) for the definition only.',
  'Standards (8.0 to 8.5): open the problem statement and the objectives with executive function so the link to the title is clear, and say in one sentence why the title uses "routine-aware" and not the problem name.',
]));
C.push(h2('Refinement path in order of impact'));
C.push(...bullets([
  '1. Submit the ethics application in month 1.',
  '2. Run the pilot and freeze the thresholds.',
  '3. Confirm the baseline and the definition of a confirmed routine in writing.',
  '4. Read the full papers behind the key claims.',
  '5. Add recent proactive-assistant sources to the review.',
]));
C.push(h2('Title (13 words)'));
C.push(p('Design and Implementation of an Android Routine-Aware Task Automation System for University Students'));

C.push(h1('4. Recommended Reading'));
C.push(p('All items below were checked on Crossref in this session.'));
C.push(table(['Group', 'Reference', 'Read it for'], [
  ['Core concepts', 'Risko, E. F., & Gilbert, S. J. (2016). Cognitive offloading. Trends in Cognitive Sciences, 20(9), 676-688. https://doi.org/10.1016/j.tics.2016.07.002', 'The concept behind the project.'],
  ['Core concepts', 'Gilbert, S. J., et al. (2020). Optimal use of reminders. Journal of Experimental Psychology: General, 149(3), 501-517. https://doi.org/10.1037/xge0000652', 'The set-up cost of reminders.'],
  ['Core concepts', 'del-Valle, M. V., et al. (2024). Executive functions and their relation to academic performance in university students. Psicologia Educativa, 30(1), 47-55. https://doi.org/10.5093/psed2024a2', 'Links executive function to grades.'],
  ['Methods', 'Schubert, E., et al. (2017). DBSCAN revisited, revisited. ACM Transactions on Database Systems, 42(3), 1-21. https://doi.org/10.1145/3068335', 'Choosing DBSCAN parameters.'],
  ['Methods', 'Gan, W., et al. (2019). A survey of parallel sequential pattern mining. ACM Transactions on Knowledge Discovery from Data, 13(3). https://doi.org/10.1145/3314107', 'Pattern mining background.'],
  ['Closest systems', 'Sarker, I. H., Colman, A., & Han, J. (2019). RecencyMiner. Journal of Big Data, 6, 49. https://doi.org/10.1186/s40537-019-0211-6', 'Recency-weighted routines.'],
  ['Closest systems', 'Wen, H., et al. (2024). AutoDroid: LLM-powered task automation in Android. MobiCom 2024, 543-557. https://doi.org/10.1145/3636534.3649379', 'The reactive approach yours contrasts with.'],
  ['Evaluation', 'Lewis, J. R. (2018). The System Usability Scale: Past, present, and future. International Journal of Human-Computer Interaction, 34(7), 577-590. https://doi.org/10.1080/10447318.2018.1455307', 'Scoring SUS correctly.'],
  ['Evaluation', 'Holst, Y., & Thorell, L. B. (2018). Adult Executive Functioning Inventory (ADEXI). International Journal of Methods in Psychiatric Research, 27(1), e1567. https://doi.org/10.1002/mpr.1567', 'The before-and-after measure.'],
], [1500, 5400, 2460]));
C.push(gap());
C.push(h1('5. Sources'));
C.push(...bullets([
  'FingerTip 20K: https://iclr.cc/virtual/2026/poster/10007512',
  'ProactiveMobile: https://arxiv.org/html/2602.21858v1',
  'AutoDroid: https://arxiv.org/html/2308.15272v4',
  'Scaffolding Metacognition with GenAI: https://arxiv.org/abs/2602.09381',
  'DailyLLM: https://arxiv.org/abs/2507.13737v1',
]));

const doc = new Document({
  styles: { default: { document: { run: { font: FONT, size: 22 } } } },
  sections: [{ properties: { page: { size: { width: 11906, height: 16838 }, margin: { top: 1134, right: 1134, bottom: 1134, left: 1134 } } }, children: C }],
});
Packer.toBuffer(doc).then(b => { fs.writeFileSync(process.argv[2], b); console.log('wrote', process.argv[2]); });
