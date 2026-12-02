# CHAPTER ONE
# INTRODUCTION

## 1.1 Background to the Study

Planning a day, keeping track of time and remembering to act at the right moment are skills that university life depends on. Among 196 university students, they helped explain a large share of the differences in academic performance [@delvalle2024]. In a diary study, forgetting to act at the right time was the commonest everyday memory error in younger adults [@haas2020]. Good time management goes with better wellbeing and performance [@aeon2021]. These skills weaken easily, even in healthy students. Heavier phone use goes with attention problems [@panagiotidi2022], and among students, procrastination and phone addiction went with attention symptoms [@muller2023]. Stress around examinations and deadlines adds to the strain.

Health conditions weaken the skills further. Attention-deficit/hyperactivity disorder (ADHD) is common among students, and one Ethiopian study found high ADHD symptoms in one undergraduate in four [@kassaw2025]. About a third of first-year students in eight countries screened positive for at least one common mental disorder [@auerbach2018]. Illness can leave lasting tiredness and poor concentration, as after coronavirus disease 2019 (COVID-19) [@ceban2022]. In a study of 3,688 students, poor attention at the start of a programme predicted lower grades and more dropout [@henning2022]. Poor organisation of time also goes with a lower quality of life [@grinblat2025]. Many of these students are never diagnosed.

Help exists, but it is hard to reach. Group therapy with personal mentoring improved the daily functioning of college students with attention difficulties [@anastopoulos2021], though it needs trained staff. Students often wait a long time for assessment and support [@sedgwickmuller2022]. In Nigeria, mental illness is often put down to spiritual causes or moral failing [@pederson2023]. Most students therefore cope alone, and the tools they can reach alone ask for the effort that is failing. People readily hand memory over to reminders, but someone must first set each one up [@gilbert2020]. That set-up cost is small for most people and large for a student whose planning has already slipped.

Existing tools lose their users. A student time-management app helped with planning, yet every task had to be entered by hand [@alhasani2025]. Fixed-time study reminders helped some students and hindered others [@nobbe2024]. In one study, most adults who began a seven-week app programme for attention difficulties did not finish it [@knouse2022]. Text-message reminders did not raise completion of an online programme for adults with ADHD [@nordby2022]. A review of apps for ADHD found that most offered cognitive training or diagnosis [@hernandezcapistran2025]. Digital self-control tools help people limit their phone use, but they do not manage the day [@monge2023].

Phones, meanwhile, already record how a student's days run. App use, place and device states such as charging leave timed traces that reveal behaviour [@li2022; @harari2016]. Research systems have learned routines from such data [@banovic2016; @sarker2019recency]. Many split the day into fixed time slots shared by every user, and many weigh old behaviour as heavily as new. These systems measure behaviour and do not plan the day or act on it. RoutineMaker, an Android prototype, detected routines and let users turn them into automated tasks in a two-week study [@antila2012]. It served general users, offered no daily plan and measured no effect on executive function.

Automation tools otherwise wait to be told. Agents built on large language models complete phone tasks on command [@wen2024]. A recent benchmark of proactive and personalised phone agents shows that the best model succeeded on 12.8% of tasks, against 30.3% for humans [@yang2026]. These agents are general-purpose. They are not designed around a student's routine or executive function. A design study with 20 university students with ADHD proposed scaffolding for task management, but it built no system [@zhu2026]. People expect proactive systems to act at the right moments, and badly timed prompts annoy [@zargham2022].

Recording personal activity also calls for care. Apps still track users widely [@kollnig2021]. Location data in particular can reveal a great deal about a person [@jiang2021]. Privacy by design builds protection into a system from the start [@andrade2022]. In Nigeria, the Nigeria Data Protection Act 2023 sets the rules [@mahmoud2025]. The system therefore collects only what each student agrees to, and shows when it is recording. This project brings these points together in one Android system. With each student's consent, it learns their routine from phone use and place and plans their day. It then carries out one routine task when its conditions are met, telling the student first.

## 1.2 Statement of the Problem

University students need executive function to plan their day, keep track of time and act on their intentions [@delvalle2024]. It slips easily [@haas2020]. Phone use and stress weaken it in almost every student [@panagiotidi2022; @muller2023]. Anxiety, depression, ADHD and illness weaken it further, often with no diagnosis [@auerbach2018; @henning2022]. When it slips, lectures and deadlines are missed. Effective help needs trained staff, who are scarce [@sedgwickmuller2022]. In Nigeria, stigma also stops many students from asking for help [@pederson2023]. Most students are left to manage the lapses alone, with tools that ask for the effort that is failing.

The tools open to them depend on set-up effort that a lapse removes. Reminders must be set up [@gilbert2020]. Users of reminder and therapy apps drop away [@knouse2022; @nordby2022]. Research systems that learn routines measure behaviour and stop there [@sarker2019recency; @banovic2016]. The earlier prototype that automated routines did not plan the day or measure any effect on executive function [@antila2012]. No work found learns a student's routine from passive phone data and turns it into a confirmed plan and a triggered task. None tests the result on missed commitments and executive function. This project addresses that gap.

## 1.3 Aim and Objectives

The aim of this project is to design and implement an Android routine-aware task automation system for university students.

The objectives of the project are:

1. To identify the system's requirements through a literature review and a survey of at least 30 students.
2. To collect app-usage, charging and location data from at least 15 consenting students for six weeks, using an Android collector with a consent switch for each data type.
3. To design a routine learner, a daily-plan generator and a confirm-first automation rule engine, using Unified Modelling Language (UML) diagrams and written algorithm specifications with fixed thresholds.
4. To implement the design as an Android application in Kotlin with a Supabase backend, in short agile cycles.
5. To evaluate the system using precision, recall and F1 against participant-confirmed routines, plan accuracy, automation acceptance and false triggers, the System Usability Scale (SUS), and the Adult Executive Functioning Inventory (ADEXI) and missed commitments before and after.

## 1.4 Methodology

Each objective is met by a specific method that yields a specific result. The requirements come from a review of related literature and existing systems, together with a survey of at least 30 students. Activity data comes from at least 15 consenting students over six weeks, recorded by an Android collector. The design is drawn in standard diagrams and written algorithm specifications. Building proceeds in short cycles, each ending in a working version that can be tested [@hoda2018]. In the evaluation, weeks 1 to 3 observe and learn. Weeks 4 to 6 add the plan and automation, switched on and off on randomly chosen days. Table 1.1 links each objective to its method and result.

Table 1.1: Objectives, methods and results

| Objective | Methodology | Result |
| --- | --- | --- |
| 1. To identify the requirements | Review of related literature and existing systems; a survey of at least 30 students, analysed descriptively | A prioritised list of functional and non-functional requirements |
| 2. To collect the data | Android usage statistics, charging and location readings, with a consent switch for each type, for six weeks from at least 15 students | A dataset of consented phone events |
| 3. To design the system | Architecture, use case, entity-relationship and sequence diagrams; algorithm specifications for place finding, routine mining with fixed thresholds, plan generation and automation rules | Design documents and diagrams |
| 4. To implement the system | A Kotlin Android app with a Supabase backend, built in short agile cycles after a two-student pilot | A working Android system |
| 5. To evaluate the system | Precision, recall and F1 against participant-confirmed routines and a fixed-slot baseline; plan start-time error; automation acceptance, cancellation and false triggers; SUS; ADEXI and missed commitments before and after, on automation-on and automation-off days | Accuracy, automation, usability and effect results |

## 1.5 Significance of the Study

The study matters first to students whose planning and memory slip, whatever the cause. The system learns the routine by itself, so the student has nothing to set up. Its help does not depend on a diagnosis, a clinic or the student's own steady effort. The student stays in control. The system announces what it will do and lets the student cancel, and the student chooses whether it asks first or acts alone. It never labels the student, which matters where mental health carries stigma. Where a student is too tired or stressed to plan, the system keeps working. The student has no routine to build and no list to maintain, because the system works from what the phone already records. Help of this kind can reach students who would never ask for it.

The study also adds to research. It tests whether a routine learned from passive phone data can support a plan and a confirmed task trigger for students. It compares automation-on and automation-off days within each student. Each student therefore acts as their own comparison. The study states plainly that this is suggestive and not conclusive, because it has no separate control group and a small sample. Large datasets of device use include few or no African countries [@busso2025; @kizito2025], so the study adds African evidence. It gives a worked example of collecting personal data in line with the Nigeria Data Protection Act 2023 [@mahmoud2025]. Its method, a larger system built around the same core, could later be extended to other devices and other groups.

## 1.6 Scope of the Study

The study covers an Android application for university students. With each student's consent, it records which apps are used and for how long, charging events and the student's location, turned into named places. From these records it learns routines for each weekday, hour and place. It reads the student's calendar and lets planned entries take priority. It then drafts a daily plan of the learned routines. When the student arrives at a learned place inside a routine's usual time window, it can switch on Do Not Disturb. It announces the action by voice and notification first, and the student can cancel it. A daily plan and one confirmed task are the smallest system that tests the central claim, which is why the study stops there.

The student chooses whether the system asks first or acts alone, and every action is logged. Each kind of data can be switched on or off separately, and users can export or delete all of it at any time. The system never records passwords, card details, typing, clipboard contents or screen content. Raw location trails stay on the phone, and only sessions and named places are uploaded. The study leaves out iPhones, Windows and web applications, scheduled messages and calls, location from internet addresses, and any other automation. It does not diagnose, screen for or treat any health condition. The project is feasible with the time and means available. It needs free or low-cost tools, direct installation, and ethics approval, which is applied for in the first month [@hoda2018].

## 1.7 Organisation of the Report

This report is organised into five chapters. Chapter One introduces the study, states the problem, and sets out the aim, objectives, methodology, significance and scope. Chapter Two reviews the literature on executive function in university students and on each part of the proposed system, and it compares existing systems. Chapter Three describes the research methodology, covering the requirements, the data collected, the design of the system and the plan for evaluation. Chapter Four presents the implementation of the system and the results of its evaluation. Chapter Five summarises the study, states its contribution, gives recommendations and concludes the report. A list of references follows the final chapter.
