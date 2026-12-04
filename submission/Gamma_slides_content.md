GAMMA SETTINGS (do not paste this block)
- Choose "Paste in text", then "Preserve this text exactly" (not "Condense" or "Generate").
- Each "---" line starts a new card (slide). Keep 10 cards, then 3 reference cards.
- Choose a plain theme. Turn off italics everywhere. Tables must be real tables, with the heading "Articles" where shown.
- If a table pastes as plain text, select it and ask Gamma to "format this as a table".
- Speaker script is at the bottom. Paste each part into that card's notes if you want it on screen. Total about 5 minutes.

=====PASTE FROM THE NEXT LINE=====

# Design and Implementation of an Android Routine-Aware Task Automation System for University Students

Final year project proposal

Mofeoluwa Oluwaseyi Oladeji, matric number 23CG034121
Department of Computer and Information Sciences, Computer Science
Supervisor: Prof Aderonke Oni

---

# Students lose the executive function that planning depends on, and the tools open to them need the effort that has failed.

1. Executive function lets students plan their day, keep track of time and act on their intentions, and it helps explain differences in academic performance (del-Valle et al., 2024).
2. Attention difficulties weaken it further: high attention-deficit/hyperactivity disorder (ADHD) symptoms reached 25.1% of Ethiopian undergraduates and went with lower grades (Kassaw et al., 2025).
3. Students often wait long for trained help, and in Nigeria stigma discourages them from asking for it (Sedgwick-Müller et al., 2022; Pederson et al., 2023).
4. The tools students can reach alone need effort that has already failed, because every reminder must first be set up (Gilbert et al., 2020).
5. Reminder and therapy apps lose their users (Knouse et al., 2022; Nordby et al., 2022), and fixed-time reminders help some students and hurt others (Nobbe et al., 2024).

---

# No article found learns the tasks a student performs by hand and lets each task earn its level of automation.

| Article | System | What it did | Limitation |
| --- | --- | --- | --- |
| Antila et al. (2012) | RoutineMaker | Detected routines on Android phones and let users automate them in a two-week prototype test. | It only launches apps, and the user chooses what to automate. It does not manage behaviour or analyse executive function. |
| Sarker et al. (2019) | RecencyMiner | Mines personal behaviour from contextual phone data and weighs recent behaviour more. | It predicts behaviour and does not plan the day or act on it. |
| Alhasani & Orji (2025) | SortOut | A persuasive time management app for students. After a 4-week field study with 34 students, time management improved and stress was lower. | It requires manual task input. |
| Yang et al. (2026) | FingerTip 20K | A benchmark built from 20,000 human demonstrations for proactive and personalised phone agents. | The best model predicted the user's intent in 12.8% of cases, against 30.3% for human annotators. It is a benchmark and is not a system for students. |

---

# The aim of this study is to design and implement an Android routine-aware task automation system for university students.

The objectives of this study are:

1. To collect phone behaviour data from 15+ students for 6 weeks, with a consent toggle for each data type.
2. To design the behaviour pattern analyser, behaviour analyser, automation policy, day scheduler and automation rules.
3. To implement the design as a Kotlin Android application with a Supabase server.
4. To perform offline evaluation of the behaviour analysers and automation policy.
5. To evaluate the system with students through precision and recall, day scheduler error, automation acceptance, reversal and false automation, usability, executive function and missed appointments.

---

# Objective 1 of 5: methodology

To collect phone behaviour data from 15+ students for 6 weeks, with a consent toggle for each data type.

| Data | How it is recorded | Consent and privacy rule |
| --- | --- | --- |
| App use and charging | The usage statistics interface reports the foreground app and how long it was used, once the student grants access. A receiver records charging events. | Each data type has its own consent toggle. Passwords, card details, typing and screen content are never recorded. |
| Location | Position readings from a location interface are grouped into named places on the phone. | Raw location trails stay on the phone. Only sessions and named places upload. |
| Do Not Disturb changes | A listener records each manual change with its time, place and calendar state. Calendar entries are read only when the student grants calendar access. | Consent can be withdrawn at any time and collection then stops. The student can export or delete all data. |
| Public dataset | StudentLife, with 48 students over 10 weeks, is obtained for offline evaluation (Wang et al., 2014). It holds no Do Not Disturb settings. | The data are anonymised, the terms of use are followed, and only the parts of the system it can assess are run on it. |

Output: a dataset of consented phone events and a public dataset.

---

# Objective 2 of 5: methodology

To design the behaviour pattern analyser, behaviour analyser, automation policy, day scheduler and automation rules.

| Component | Method | Fixed setting |
| --- | --- | --- |
| Place finding | Density-based clustering, DBSCAN (Schubert et al., 2017), over location readings. | Radius ε of 50 m and at least 5 readings (minPts). The student names each place once. |
| Routine learner | Weekday, hour and place slots with recency weighting (Sarker et al., 2019). | At least 3 observations, support of 0.67, confidence of 0.6 and a four-week half-life. |
| Task learner | Association rules (Agrawal et al., 1993) over manual Do Not Disturb changes. | Context is named place, weekday, time bucket and calendar state, with the same thresholds as routines. |
| Automation policy | An acceptance estimate for each task, (accepted + 1) ÷ (answers + 2), from a Beta(1, 1) prior. | Ask first after 3 events, always at 0.85 with 6 answers. A cancel or undo drops one level and blocks a rise for 1 week. |
| Day scheduler and automation rules | A rule-based day scheduler, and condition-action rules run by a rule engine. | Calendar entries first, then routines by confidence at their median start time. Every action is announced by voice and notification, and logged. |

Output: Unified Modelling Language (UML) diagrams and written algorithm specifications with fixed thresholds. In the design, the routine learner is the behaviour pattern analyser and the task learner is the behaviour analyser.

---

# Objectives 3 and 4 build the system and evaluate its analysers and policy offline before any student uses it.

| Objective | Methodology | Output |
| --- | --- | --- |
| 3. To implement the design as a Kotlin Android application with a Supabase server. | The app is written in Kotlin. Supabase provides sign-in, storage and row-level security for each user. Development runs in short agile cycles (Hoda et al., 2018), each ending in a tested build. A pilot with two students tunes the starting thresholds, which are then fixed. | A working Android system. |
| 4. To perform offline evaluation of the behaviour analysers and automation policy. | A simulator holds true rules, applies each with probability 1 − η (η is the noise level) and adds random extra actions. A scorer compares the recovered rules with the true rules. The public dataset (Wang et al., 2014) tests place finding and arrival prediction. A static segmentation baseline, a never-increase baseline and a static criterion baseline are compared. | True tasks recovered, false tasks proposed, days to each level, how often a task runs wrongly, and place and arrival accuracy. |

---

# Objective 5 of 5: methodology

To evaluate the system with students through precision and recall, day scheduler error, automation acceptance, reversal and false automation, usability, executive function and missed appointments.

| Measure | Methodology |
| --- | --- |
| Study design | Weeks 1 to 3 observe and learn. In weeks 4 to 6 the day scheduler and automation are switched on and off on randomly selected days, so each student acts as their own control. |
| Routines and tasks | Each student confirms or rejects every learned routine and task. Precision, recall and F1 are computed and compared with a static segmentation baseline of three slots. |
| Day scheduler and automation | Mean start-time error of the day plan in minutes, and the share of the day the plan covers. From the action log, for each level: acceptance, cancellation (reversal), false triggers (false automation) and latency. |
| Acceptance and usability | A questionnaire on the Technology Acceptance Model (Davis, 1989) and the Unified Theory of Acceptance and Use of Technology (Dwivedi et al., 2019), and the System Usability Scale (Lewis, 2018), each completed once at the end. |
| Effect | The Adult Executive Functioning Inventory (ADEXI) at the start and end (Holst & Thorell, 2018), and missed appointments on automation-on against automation-off days. |

Output: accuracy, automation, usability and effect results, suggestive and not conclusive.

---

# Each of six risks has a planned mitigation.

| Risk | How it is reduced |
| --- | --- |
| Ethics approval arrives late. | The application is submitted in month 1, and the behaviour analysers are built and tested on the public dataset and simulated students while waiting. |
| Fewer than 15 students are recruited. | Recruitment starts in month 6 through lecturers and the Student Counselling Unit, and a run with 10 students is reported as a stated limit. |
| Students rarely change settings by hand. | Tasks seeded from calendar lectures give every student some rules from the first day, and the sparsity is reported as a finding. |
| Phone makers limit background work and delay triggers. | Trigger delay is recorded as a result, and the app is tested on two phone makes in the pilot. |
| The public dataset is unavailable or its terms forbid the use. | The evaluation uses simulated students and a second published dataset (Li et al., 2022). |
| Recording personal data breaches privacy. | Each data type has a consent toggle, and raw location trails stay on the phone. Collection follows the Nigeria Data Protection Act 2023 (Mahmoud et al., 2025) and starts only after ethics approval. |

---

# The project learns which tasks each student already performs and lets each task earn its level of automation.

What it learns: routines and tasks from the student's own phone use and manual changes, recorded only with consent.

What it does: it plans the day and carries out accepted tasks, telling the student first and logging every action.

What the study tests: whether this changes missed appointments and executive function over six weeks, with each student as their own control.

The results will be suggestive, not conclusive, because there is no separate control group and the sample is small.

---

# References 1 of 3

Agrawal, R., Imieliński, T., & Swami, A. (1993). Mining association rules between sets of items in large databases. ACM SIGMOD Record, 22(2), 207–216. https://doi.org/10.1145/170036.170072

Alhasani, M., & Orji, R. (2025). Promoting stress management among students in higher education: Evaluating the effectiveness of a persuasive time management mobile app. International Journal of Human–Computer Interaction, 41(1), 219–241. https://doi.org/10.1080/10447318.2023.2297330

Antila, V., Polet, J., Lämsä, A., & Liikka, J. (2012). RoutineMaker: Towards end-user automation of daily routines using smartphones. In 2012 IEEE International Conference on Pervasive Computing and Communications Workshops (pp. 399–402). https://doi.org/10.1109/PERCOMW.2012.6197519

Davis, F. D. (1989). Perceived usefulness, perceived ease of use, and user acceptance of information technology. MIS Quarterly, 13(3), 319–340. https://doi.org/10.2307/249008

del-Valle, M. V., Canet-Juric, L., Zamora, E. V., Andrés, M. L., & Urquijo, S. (2024). Executive functions and their relation to academic performance in university students. Psicología Educativa, 30(1), 47–55. https://doi.org/10.5093/psed2024a2

Dwivedi, Y. K., Rana, N. P., Jeyaraj, A., Clement, M., & Williams, M. D. (2019). Re-examining the unified theory of acceptance and use of technology (UTAUT): Towards a revised theoretical model. Information Systems Frontiers, 21(3), 719–734. https://doi.org/10.1007/s10796-017-9774-y

Gilbert, S. J., Bird, A., Carpenter, J. M., Fleming, S. M., Sachdeva, C., & Tsai, P.-C. (2020). Optimal use of reminders: Metacognition, effort, and cognitive offloading. Journal of Experimental Psychology: General, 149(3), 501–517. https://doi.org/10.1037/xge0000652

Hoda, R., Salleh, N., & Grundy, J. (2018). The rise and evolution of agile software development. IEEE Software, 35(5), 58–63. https://doi.org/10.1109/MS.2018.290111318

---

# References 2 of 3

Holst, Y., & Thorell, L. B. (2018). Adult Executive Functioning Inventory (ADEXI): Validity, reliability, and relations to ADHD. International Journal of Methods in Psychiatric Research, 27(1), e1567. https://doi.org/10.1002/mpr.1567

Kassaw, C., Meshcheriakova, A., Yenealem Mekuriaw, B., & Demareva, V. (2025). Prevalence and associated factors of ADHD symptoms among higher education students in Southern Ethiopia. Frontiers in Psychiatry, 16, 1566847. https://doi.org/10.3389/fpsyt.2025.1566847

Knouse, L. E., Hu, X., Sachs, G., & Isaacs, S. (2022). Usability and feasibility of a cognitive-behavioral mobile app for ADHD in adults. PLOS Digital Health, 1(8), e0000083. https://doi.org/10.1371/journal.pdig.0000083

Lewis, J. R. (2018). The System Usability Scale: Past, present, and future. International Journal of Human–Computer Interaction, 34(7), 577–590. https://doi.org/10.1080/10447318.2018.1455307

Li, T., Xia, T., Wang, H., Tu, Z., Tarkoma, S., Han, Z., & Hui, P. (2022). Smartphone app usage analysis: Datasets, methods, and applications. IEEE Communications Surveys & Tutorials, 24(2), 937–966. https://doi.org/10.1109/COMST.2022.3163176

Mahmoud, R. F., Yusuf, E., & Olohungbebe, M. (2025). Blockchain and data privacy in Nigeria: Reconciling innovation with the Nigeria Data Protection Act 2023. Agora International Journal of Juridical Sciences, 19(2), 174–190. https://doi.org/10.15837/aijjs.v19i2.7372

Nobbe, L., Breitwieser, J., Biedermann, D., & Brod, G. (2024). Smartphone-based study reminders can be a double-edged sword. npj Science of Learning, 9(1), 40. https://doi.org/10.1038/s41539-024-00253-7

---

# References 3 of 3

Nordby, E. S., Gjestad, R., Kenter, R. M. F., Guribye, F., Mukhiya, S. K., Lundervold, A. J., & Nordgreen, T. (2022). The effect of SMS reminders on adherence in a self-guided internet-delivered intervention for adults with ADHD. Frontiers in Digital Health, 4, 821031. https://doi.org/10.3389/fdgth.2022.821031

Pederson, A. B., Konadu Fokuo, J., Thornicroft, G., Bamgbose, O., Ogunnubi, O. P., Ogunsola, K., & Oshodi, Y. O. (2023). Perspectives of university health care students on mental health stigma in Nigeria: Qualitative analysis. Transcultural Psychiatry, 60(2), 272–285. https://doi.org/10.1177/13634615211055007

Sarker, I. H., Colman, A., & Han, J. (2019). RecencyMiner: Mining recency-based personalized behavior from contextual smartphone data. Journal of Big Data, 6, 49. https://doi.org/10.1186/s40537-019-0211-6

Schubert, E., Sander, J., Ester, M., Kriegel, H. P., & Xu, X. (2017). DBSCAN revisited, revisited: Why and how you should (still) use DBSCAN. ACM Transactions on Database Systems, 42(3), 1–21. https://doi.org/10.1145/3068335

Sedgwick-Müller, J. A., Müller-Sedgwick, U., Adamou, M., Catani, M., Champ, R., Gudjónsson, G., Hank, D., Pitts, M., Young, S., & Asherson, P. (2022). University students with attention deficit hyperactivity disorder (ADHD): A consensus statement from the UK Adult ADHD Network (UKAAN). BMC Psychiatry, 22, 292. https://doi.org/10.1186/s12888-022-03898-z

Wang, R., Chen, F., Chen, Z., Li, T., Harari, G., Tignor, S., Zhou, X., Ben-Zeev, D., & Campbell, A. T. (2014). StudentLife: Assessing mental health, academic performance and behavioral trends of college students using smartphones. In Proceedings of the 2014 ACM International Joint Conference on Pervasive and Ubiquitous Computing (pp. 3–14). https://doi.org/10.1145/2632048.2632054

Yang, Q., Li, H., Zhao, H., Yan, X., Ding, J., Xu, F., & Li, Y. (2026). FingerTip 20K: A benchmark for proactive and personalized mobile LLM agents. In The Fourteenth International Conference on Learning Representations (ICLR 2026). https://iclr.cc/virtual/2026/poster/10007512

=====STOP PASTING HERE=====

SPEAKER SCRIPT (five minutes; speak slowly and clearly, and look at the panel)

Card 1, cover, 10 seconds.
Good day. My name is Mofeoluwa Oladeji. My project is the design and implementation of an Android routine-aware task automation system for university students, supervised by Prof Aderonke Oni.

Card 2, problem, 40 seconds.
University students need executive function to plan the day, keep track of time and act on what they intend. It helps explain differences in grades. Attention difficulties weaken it further: in southern Ethiopia, high ADHD symptoms reached one undergraduate in four, and went with lower grades. Trained help is slow to reach, and in Nigeria stigma keeps students from asking. So most students are left with tools they must set up themselves. Every reminder has to be set up first, and reminder apps lose their users. The tools need the very effort that has already failed. That is the problem this project addresses.

Card 3, existing articles, 40 seconds.
I reviewed exact existing systems, not categories. RoutineMaker detected routines on Android and let users automate them, but it only launches apps, the user chooses what to automate, and it does not analyse executive function. RecencyMiner mines recent behaviour from phone data, but it only predicts; it does not plan or act. SortOut helps students manage their time, but it depends on manual task input. FingerTip 20K shows that even the best model predicted the user's intended task in 12.8 percent of cases, against 30.3 percent for human annotators, and it is a benchmark, not a system for students. None of these learns the tasks a student already does by hand and lets each task earn its own level of automation. That is the gap.

Card 4, aim and objectives, 30 seconds.
The aim of this study is to design and implement an Android routine-aware task automation system for university students. The objectives of this study are five. One, to collect phone behaviour data from 15 or more students for six weeks, with a consent toggle for each data type. Two, to design the behaviour pattern analyser, behaviour analyser, automation policy, day scheduler and automation rules. Three, to implement the design as a Kotlin Android application with a Supabase server. Four, to perform offline evaluation of the behaviour analysers and automation policy. Five, to evaluate the system with students.

Card 5, objective 1, 30 seconds.
Objective one is data collection. An Android collector records app opens, charging events, location and the changes a student makes by hand to Do Not Disturb. At least 15 consenting students use it for six weeks. Every data type has its own consent toggle, and passwords, card details, typing and screen content are never recorded. Raw location trails stay on the phone; only sessions and named places upload. Students can withdraw consent at any time, and export or delete their data. For offline evaluation I also obtain the public StudentLife dataset of 48 students. It has no Do Not Disturb settings, so it tests place finding and arrival prediction only.

Card 6, objective 2, 40 seconds.
Objective two designs five components. The behaviour pattern analyser is called the routine learner in the design, and the behaviour analyser is called the task learner. DBSCAN finds places: a radius of 50 metres and at least five readings. The routine learner works on weekday, hour and place slots, and a routine needs three observations, support of 0.67 and confidence of 0.6, with recent days counting more. The task learner uses association rules over the changes a student makes to Do Not Disturb by hand. The automation policy keeps an acceptance estimate for each task: a task moves from suggest to ask first after three events, and to always when the estimate reaches 0.85 with six answers. A cancel or an undo drops it one level and blocks a climb for a week. Last, the day scheduler puts calendar entries first, and the rule engine announces every action before it acts. All thresholds are starting values, fixed before the live study.

Card 7, objectives 3 and 4, 25 seconds.
Objective three implements the design as a Kotlin Android application with a Supabase server, built in short agile cycles, each ending in a tested build. A pilot with two students tunes the starting thresholds before the study. Objective four is the offline evaluation. A simulator holds the true rules, applies each with a probability of one minus the noise level, and adds random extra actions. The learner sees only the events, and the scorer compares what it recovered with the true rules. The public StudentLife data tests place finding and arrival prediction. Three baselines are compared: a static segmentation baseline, a never-increase baseline and a static criterion baseline.

Card 8, objective 5, 40 seconds.
Objective five evaluates the system with students. In weeks one to three the app only observes and learns. In weeks four to six the day scheduler and automation are switched on and off on randomly selected days, so every student acts as their own control. Students confirm or reject each learned routine and task, and I compute precision, recall and F1 against a static segmentation baseline. The day scheduler is scored by its mean start-time error and the share of the day it covers. The action log gives acceptance, cancellation, which is the reversal in the objective, and false triggers, which are the false automation, together with latency. Acceptance is asked once at the end, with a questionnaire built on the Technology Acceptance Model and the Unified Theory of Acceptance and Use of Technology. Usability is the System Usability Scale, once at the end. Executive function is the ADEXI at the start and the end, and missed appointments are compared between automation-on and automation-off days. Results are suggestive, not conclusive, because there is no separate control group.

Card 9, risks, 30 seconds.
There are six main risks. If ethics approval is late, I build and test on the public dataset and simulated students while I wait. If fewer than 15 students join, I recruit through lecturers and the Student Counselling Unit from month six, and report a run of 10 as a limit. If students rarely change settings by hand, tasks seeded from calendar lectures give them rules from day one. If phone makers limit background work, I record trigger delay as a result and test on two phone makes. If the public dataset is unavailable, I use the simulator and a second published dataset. And privacy is protected by a consent toggle for each data type, raw location staying on the phone, and ethics approval before any collection.

Card 10, summary, 15 seconds.
Students lose the executive function that planning depends on, and the tools open to them need the effort that has failed. This project learns which tasks each student already performs, and lets each task earn its level of automation, with the student told first and in control. Thank you. I am ready for your questions.

Cards 11 to 13, references: not presented. Leave them up during questions.
