# CHAPTER TWO
# LITERATURE REVIEW

## 2.1 Preamble

This chapter reviews the literature behind the system introduced in Chapter One. It begins with executive function, the mental abilities the system supports, and with the factors that weaken them in university students. It then takes the system apart and studies each part. These parts are routines, the collection of activity data on Android, location, and the methods for learning routines from data. Later sections cover daily planning, task automation, the timing of prompts, privacy and user acceptance. The chapter ends with the technologies chosen, a review of existing systems and a statement of the gap this project fills. Each section closes on what its findings mean for the design.

## 2.2 Executive Function in University Students

### 2.2.1 Executive Function and Prospective Memory

Executive function is the set of mental processes that manage behaviour. Working memory holds information in mind, inhibition resists distraction, and shifting moves attention between tasks. Planning a day, tracking time and remembering to act all depend on them. The last of these is prospective memory, the ability to carry out an intention at the right moment. Among 196 university students, each process was weakly related to performance [@delvalle2024]. Inhibition and shifting, together with age, socio-economic status and work hours, explained 38% of the variation. Executive function therefore bears directly on results, whatever a student's intelligence.

Prospective memory is where everyday lapses cluster. A five-day diary study followed 64 younger and 64 older adults. Failing to carry out an intention was the most frequent everyday error, whatever the reporting instructions [@haas2020]. Adults with weaker organisation of time had a lower quality of life, and time organisation added 10.8% to the variation explained [@grinblat2025]. The difficulty lies in managing the day and not in ability, which is why outside support can make up for it. A system that remembers on the student's behalf therefore targets the commonest lapse directly. The lapse is also easy to count: a missed or late commitment is a failure of prospective memory with a date and a place.

### 2.2.2 Factors that Weaken Executive Function

Everyday conditions weaken executive function in almost everyone. Attention symptoms predicted problematic mobile phone use in 273 adults, with inattention the strongest predictor [@panagiotidi2022]. Among 408 university students, procrastination, boredom and smartphone addiction were tied to attention symptoms [@muller2023]. Acute stress, a regular feature of examination periods, affects the core executive functions as well. A student seldom meets just one of these factors. Poor sleep during an anxious examination period is a typical combination, and each factor leaves less room for the planning that university work demands.

Health conditions add to the load. In 13,984 first-year students from 19 colleges in eight countries, 35% screened positive for a common lifetime disorder [@auerbach2018]. Many are never assessed. Attention-deficit/hyperactivity disorder (ADHD) often lasts into adulthood. Among 3,688 post-secondary students, inattention at entry, more than hyperactivity or impulsivity, drove lower grades and higher dropout [@henning2022]. At an Ethiopian university, 25.1% of 513 undergraduates showed high symptoms [@kassaw2025]. Fatigue and cognitive impairment also follow coronavirus disease 2019 (COVID-19) [@ceban2022]. Each condition leaves a student with less capacity for planning, timekeeping and remembering.

### 2.2.3 Existing Support and Its Limits

Support works but is hard to reach. Cognitive behavioural therapy (CBT) with mentoring helped 250 college students with ADHD over two semesters [@anastopoulos2021]. Gains in symptoms and executive function were medium to large. It needs trained staff, and students with ADHD often wait a long time for assessment and treatment [@sedgwickmuller2022]. In Nigeria, stigma adds a barrier. Among university health students, mental illness was linked to spiritual causes and moral failing [@pederson2023]. Many students therefore cope alone. Help that needs no diagnosis, no clinic and no label would reach students who would not ask for therapy.

### 2.2.4 Cognitive Offloading

People support memory with things outside the head. Cognitive offloading is the use of external aids, such as notes and alarms, to cut the mental demand of a task [@risko2016]. In three experiments, participants chose external reminders even when unaided memory would have paid more [@gilbert2020]. The same work shows what a reminder costs: the time and effort to set it up. A student whose executive function has slipped may not set one up. The help is lost when it is most needed, which is the reason to look for a form of offloading that needs no set-up.

Existing tools keep that cost and add another, because the user must remember the tool itself. A scoping review of apps for ADHD started from 3,474 candidates and analysed 46. Most focused on cognitive training or diagnosis, and only 2 of 35 commercial apps had medical endorsement [@hernandezcapistran2025]. In a study of a CBT app, 95 of the 240 adults who began completed the seven-week assessment [@knouse2022]. Text-message reminders did not raise completion of an online programme for 109 adults with ADHD [@nordby2022]. A system that learns the routine and acts on it, with no set-up, would remove both costs. This project calls it automated cognitive offloading.

## 2.3 Routines and Habits

A routine is a pattern of actions that a person repeats in similar situations. [@banovic2016:n] describe it as what a person usually does in a given situation, such as checking email on reaching the office. A habit is a close relative: behaviour that a situation prompts automatically, learned by repeating it there [@gardner2022]. Routines can therefore be learned by watching what a person repeats, in which situations and at what times. A system that learns them can take over the parts of the day the person would otherwise have to remember. This is the idea behind the system proposed here. Routine learning has a history in phone research, and the sections below follow it from early logged-use studies to recent recency-based methods.

Habits take time. A review of habit-formation studies found that most took around two months [@singh2024]. Individual times ranged from a few days to almost a year. A learning system should therefore wait several weeks before treating a pattern as settled. In this project, weeks 1 to 3 are spent observing, so that each weekday is seen at least three times. A pattern seen for less than that stays tentative. Each routine must also be rechecked as new data arrives, since a routine can still be forming or changing. A student's weeks change with timetables and holidays. Until a pattern settles, the system only proposes and never acts, because a pattern that is still forming may be wrong.

## 2.4 Collecting Activity Data on Android

Phones record everyday activity through sensors and usage logs. [@harari2016:n] describe how researchers use phones to collect behavioural data, and the practical and ethical problems that follow. Some of the data is passive, recorded without the person doing anything. Charging, movement and network changes are examples. App usage is the richest source. Records of which app opens, when and for how long support prediction of later behaviour [@li2022]. The proposed system uses the Android usage statistics service, which supplies app use once the user grants permission. It reads neither the screen nor what the user types. Each source has its own consent switch, so the collection stays inside what the student has agreed to.

The system records three kinds of data: app opens, charging events and location. Each has its own consent switch, so a student can allow some and refuse the rest. Only sessions and named places are uploaded, and raw location trails stay on the phone. This limits what the database holds. It also matches advice on collecting as little as possible. Large public datasets of device use include few or no African countries [@busso2025]. MakOne, from 72 university students in Uganda, is among the few African datasets of student device behaviour [@kizito2025]. The data collected here adds to that thin base. A student can withdraw consent at any time, and withdrawal stops collection at once.

## 2.5 Location and Places

Where a person is often explains what they are doing. Phones locate themselves from satellites, Wi-Fi networks and mobile masts, and accuracy drops indoors. A series of readings over time is a trajectory, and trajectories can be grouped into the places a person stays. Density-based spatial clustering of applications with noise (DBSCAN) suits this task. It groups points that lie close together and ignores scattered ones [@schubert2017]. The proposed system therefore turns location readings into a few named places, such as the hostel and the library. Place labels are chosen by the student and are not guessed by the system. A student who studies in several places gets several named places, each with its own routines.

An example shows how DBSCAN finds a place. Suppose a student's phone records 40 readings in the library over two hours, and six more along the path from the hostel. DBSCAN joins readings within 50 metres of each other, provided at least five are found. The 40 library readings form one place. The six scattered readings are ignored as noise. The student names the place once, and a new cluster forms if the student later studies elsewhere. Location from internet addresses was rejected, because it cannot tell one building from another. Named places also hold far less personal information than a continuous record of movement. The 50-metre distance and the minimum of five readings are starting values that the pilot study tunes.

## 2.6 Learning Routines from Data

Pattern mining finds regularities in large collections of records. Association rules, the best-known result, have the form "when A happens, B tends to happen" [@agrawal1993]. Two measures judge each rule. Support is the share of all records in which a pattern appears. Confidence is the share of records containing A that also contain B. Suppose a timetable app opens on 6 of 8 Monday mornings. The rule "Monday morning, then timetable app" has confidence 6 ÷ 8, or 0.75. Rules with high support and confidence become candidate routines. Weaker rules are kept in reserve, and the system does not act on them until they strengthen. Raw counts alone would favour frequent but trivial actions, so confidence is used to judge each rule.

Many routines repeat at regular intervals, such as every weekday morning. Periodic pattern mining looks for patterns that recur at such intervals [@zhang2022]. The proposed system groups records into time slots made of a weekday, an hour and a place. It then counts how consistently an activity appears in each slot across weeks. A routine needs at least three observations of its weekday slot, support of at least 0.67 and confidence of at least 0.6. The system uses the most specific level that holds, so a Monday routine is never confused with a Friday one. The method needs one pass over the records, so it runs on a phone. Counting is cheap enough to repeat every night as new records arrive.

Routines are not fixed, so old patterns must fade. Favouring recent behaviour predicts phone use better than treating all history alike [@sarker2019recency]. The proposed system halves the weight of a record after four weeks. A record from four weeks ago then counts half, and one from eight weeks ago counts a quarter. Fixed time slots shared by all users hide individual differences, so the evaluation uses a fixed three-slot day as its baseline. Deep learning can predict app use from context with high accuracy [@xia2020]. It needs large amounts of data and gives results that are hard to explain. Pattern mining was therefore chosen for a few weeks of personal data.

## 2.7 Daily Planning

A routine becomes useful when it turns into a plan. The proposed planner is rule-based. It puts calendar entries in first, because those entries are certain and learned routines are only probable. It then places each learned routine at its median start time, ranked by confidence. The result is a timed plan for the day. Every time in it comes from the student's own records, so the plan cannot invent an appointment. The plan is rebuilt each day and reflects the latest version of each routine. It is a draft that the student can read and ignore, and a student who ignores it loses nothing. Because the plan is a draft, a wrong plan costs the student a glance and not a missed lecture.

A rule-based planner was chosen for three reasons. It needs no training data beyond the routines already learned. Its output can be explained by pointing to the routines and calendar entries behind it. It is also cheap enough to run on the phone each morning. More ambitious planners are possible, for example ones that reorder dependent tasks or replan during the day when a student runs late. They are left to later work, because they would add stages that one student cannot finish and evaluate within a year. The plan's accuracy is measured by start-time error and by how much of the real day it covers. Each plan is compared with what the student actually did that day.

## 2.8 Task Automation and User Control

People already automate small tasks with phone rules and apps, but the rules are written by the user. RoutineMaker, an Android prototype, collected usage data and detected routines by location and app use [@antila2012]. Users could turn a detected pattern into an automated task, and a two-week user study evaluated the approach. It is the closest system to this project. It served general users, offered no daily plan, had no student setting, and measured no effect on executive function. Its detection used methods that predate recent work on recency and on time-window routines. The comparison with this project is therefore one of context, population and evaluation, and not of the basic idea.

More recent systems use language models. Agents built on language models complete Android tasks from a typed command [@wen2024]. Others learn to operate phone apps by exploring them [@zhang2025app]. A benchmark of proactive and personalised phone agents found the best model succeeded on 12.8% of tasks, against 30.3% for humans [@yang2026]. These systems are general-purpose and can be wrong. Acting for a person needs care, so the proposed system never acts silently. It announces each action by voice and notification, lets the student cancel, and logs everything. High automation and high human control can be achieved together [@shneiderman2020].

The proposed system offers two levels for its one task: ask first, and always automate. Ask-first announces the action and waits for the student. Always automates it, still with a spoken and visual warning and a chance to cancel. The one task is Do Not Disturb on arrival at a learned place inside the routine's time window. It was chosen because it is useful during lectures, needs no access to other apps, and has an official Android interface. The student chooses the level. If a lapse is forgotten, the system proposes the task again. A rule that fires wrongly is logged as a false trigger and counted. These counts are reported for each level, so the two can be compared.

## 2.9 Notifications and Their Timing

A system that prompts people must decide what to say and when. Fixed-time reminders have had mixed effects on students' study behaviour [@nobbe2024]. Proactive behaviour is welcome only in suitable circumstances, and misjudged prompts annoy [@zargham2022]. Expectations of proactive systems differ, and many people want to adjust how often a system acts on its own [@meurisch2020]. The proposed system prompts when a task's condition is met, such as on arriving at a learned place. It keeps its prompts few and specific. It announces an action by voice and notification, because a voice reaches a student whose eyes are elsewhere. A spoken warning also suits a student who is walking into a lecture hall with the phone in a bag.

The timing of a prompt also affects whether it is useful. A prompt tied to a condition reaches the student when the information matters. A prompt tied to a clock time reaches the student wherever they happen to be, including when the information is useless. The evaluation therefore records trigger delay, the time between a condition being met and the action. It also records false triggers and cancellations. These measures show whether the prompts were well timed and whether students found them acceptable. They are reported for each level separately, so the two levels can be compared. Together they show whether the prompts helped or got in the way.

## 2.10 Privacy, Consent and Data Protection

Personal activity data is sensitive. Mobile apps track users widely, and tracking changed little after the European Union's General Data Protection Regulation took effect [@kollnig2021]. Location needs particular care, and surveys describe protections such as coarsening locations and storing places and not full trails [@jiang2021]. Privacy by design builds privacy in from the start and does not add it later [@andrade2022]. Collecting less is the surest protection, because data that was never recorded cannot leak. In practice this means collecting as little as possible, telling users what is collected and letting them decide what happens to it. The proposed system follows each of these points.

In Nigeria, the Nigeria Data Protection Act 2023 sets the rules for processing personal data. [@mahmoud2025:n] examine how the Act applies to new technologies. Each category of data is collected only after the user enables it, and the system shows when it is recording. Participants are anonymous, and users can export or delete their data at any time. The system never records passwords, card details, typing, clipboard contents or screen content. Questions about focus and difficulties can touch on health, so they are treated as sensitive data. The study applies for ethics approval before any collection and points every participant to the Student Counselling Unit. Each of these steps is set out again in the study design.

## 2.11 User Acceptance and Evaluation

A system succeeds only if its users accept it. The Technology Acceptance Model (TAM) explains acceptance through two beliefs: that a system is useful, and that it is easy to use [@davis1989]. The Unified Theory of Acceptance and Use of Technology (UTAUT) adds further factors, including social influence and supporting conditions [@dwivedi2019]. TAM helped explain university students' adoption of ChatGPT [@zogheib2024]. These models guide the short questionnaire used to evaluate the proposed system. The questions cover usefulness, ease of use, social influence and supporting conditions. They are asked once, at the end of the study.

Usability is measured with the System Usability Scale (SUS), a ten-item questionnaire scored from 0 to 100 [@lewis2018]. It is short, reliable and widely used, so results compare easily with other systems. Everyday executive function is measured with the Adult Executive Functioning Inventory (ADEXI), a 14-item questionnaire on working memory and inhibition [@holst2018]. Its internal consistency is high, so it suits a comparison at the start and end of the study. Each questionnaire is given at set points, so every student's scores can be compared with their own earlier ones. The ADEXI measures everyday functioning and does not diagnose any condition.

## 2.12 Technologies Used and Why They Were Chosen

Each technology in the proposed system was chosen for a reason, and Table 2.1 summarises the choices. The Android app is written in Kotlin with the Jetpack Compose interface toolkit. [@goismateus2019:n] found that adopting Kotlin in Android apps went with fewer code smells, which signal poor design. The backend uses Supabase, which supplies a PostgreSQL database, sign-in and row-level security, a rule that shows each user only their own rows. Development follows short agile cycles, each producing working results [@hoda2018]. Where an official source is the only description of a tool, the technology table names it instead of a paper.

Table 2.1: Technologies used in the proposed system

| Technology | Used for | Reason for the choice | Alternatives considered |
| --- | --- | --- | --- |
| Kotlin with Jetpack Compose | Android app | Associated with fewer code smells than Java [@goismateus2019] | Java, Flutter |
| Android usage statistics service | Recording app use | Records app use without reading the screen | Accessibility service |
| DBSCAN clustering | Finding places | Groups close readings and ignores scattered ones [@schubert2017] | Fixed grid cells |
| Periodic pattern mining | Day-specific routines | Simple, fast and explainable [@zhang2022] | Deep learning [@xia2020] |
| Association rules | Scoring routines by support and confidence | Standard, explainable measures [@agrawal1993] | Raw counts |
| Recency weighting | Letting routines change | Favours recent behaviour [@sarker2019recency] | Treating all history equally |
| Rule-based planner | Daily plan | Explainable and cheap to run | A learned planner |
| Condition-action rule engine | Do Not Disturb trigger | Official Android interface; no access to other apps | Screen automation [@zhang2025app] |
| Supabase (PostgreSQL) | Database, sign-in, row-level security | One service that separates each user's data | Firebase, a self-built server |
| Agile development | Development method | Short cycles with working results [@hoda2018] | Waterfall model |

## 2.13 Review of Existing Systems

Several research systems learn routines from phone data. Track Your Daily Routine (TYDR) is an Android app that tracks smartphone sensor and usage data to study routines [@beierle2018]. RecencyMiner mines a user's recent behaviour to predict phone use [@sarker2019recency]. [@banovic2016:n] built models of routine behaviour from observed actions. [@koch2020:n] detected changes in daily routines from smartphone use. Each works with phone data alone. Each aims to measure and predict behaviour, not to plan the user's day or act on it. RoutineMaker went furthest, by letting users automate what it detected [@antila2012]. Its two-week study showed that the idea was workable, and its limits mark where this project starts.

A second group supports students and people with attention difficulties, but relies on the user's own effort. SortOut, a time-management app for students, reduced stress and improved planning, but depends on tasks entered by hand [@alhasani2025]. Digital self-control tools help people limit device use and do not manage the day [@monge2023]. Apps for ADHD mostly offer cognitive training or diagnosis [@hernandezcapistran2025]. A therapy app for adults with ADHD was usable, and most users still did not complete it [@knouse2022]. A design study with 20 university students with ADHD proposed scaffolding for task management but built no system [@zhu2026].

A third group automates tasks with language models. AutoDroid completes Android tasks from a typed command [@wen2024]. AppAgent learns to operate phone apps by exploring them [@zhang2025app]. FingerTip 20K benchmarks proactive and personalised phone agents on real Android demonstrations [@yang2026]. These systems act when a user gives a command or when a model predicts a task. They are general-purpose, and none is built around a student's routine or measured on executive function. Student planner and timetable apps used in Nigeria depend on entries typed by the student. They do not learn the routine, so they inherit the set-up problem described earlier.

Table 2.2: Existing systems compared with the proposed system

| System | What it does | What it lacks that the proposed system adds | Reference |
| --- | --- | --- | --- |
| TYDR | Tracks phone sensor and usage data for routine research | No planning or automation | [@beierle2018] |
| RecencyMiner | Mines recent behaviour to predict phone usage | Prediction only | [@sarker2019recency] |
| Routine behaviour models | Model routines from observed actions | Not deployed to help the user | [@banovic2016] |
| Routine change detection | Detects changes in daily phone routines | Detection only | [@koch2020] |
| RoutineMaker | Detects routines on Android and lets users automate them | General users; no plan; no student setting; no executive-function measure; 14 years old | [@antila2012] |
| SortOut | Persuasive time-management app for students | Relies on tasks typed in | [@alhasani2025] |
| ADHD apps | Cognitive training, diagnosis, therapy | Need sustained effort; users drop away | [@hernandezcapistran2025] |
| AutoDroid | Completes Android tasks from a command | Waits for a command; general-purpose | [@wen2024] |
| FingerTip 20K | Benchmarks proactive phone agents | A benchmark, not a student-facing system | [@yang2026] |
| Task-management design for ADHD students | Proposes scaffolding for task management | Design study; builds nothing | [@zhu2026] |

## 2.14 Summary of the Gap

Executive function is central to students' daily lives and is easily weakened [@delvalle2024; @auerbach2018]. Support for it needs trained staff or the student's own steady effort [@anastopoulos2021; @gilbert2020]. Some systems learn routines but only measure [@banovic2016; @sarker2019recency]. One prototype let general users automate detected routines, without a plan [@antila2012]. Recent agents are general-purpose [@wen2024; @yang2026]. No reviewed system learns a student's routine from passive phone data, drafts a plan and triggers one confirmed task, tested on executive function. The proposed system is designed to fill that gap, and Chapter Three describes how.
