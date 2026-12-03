package com.routineaware.app.sim

import com.routineaware.app.learn.ActionEvent
import com.routineaware.app.learn.Autonomy
import com.routineaware.app.learn.BusySpan
import com.routineaware.app.learn.LearnSettings
import com.routineaware.app.learn.Level
import com.routineaware.app.learn.RuleContext
import com.routineaware.app.learn.Stay
import com.routineaware.app.learn.TaskAction
import com.routineaware.app.learn.TaskRule
import com.routineaware.app.learn.mineTasks
import java.time.DayOfWeek
import java.time.LocalDate
import java.time.ZoneOffset
import kotlin.random.Random

/**
 * Simulated students for objective 5 (FYP definition, "Evaluation", simulation part).
 *
 * Each student keeps a fixed weekly timetable for eight weeks and follows four planted task
 * rules, the ground truth:
 *  1. Do Not Disturb on at the start of every lecture (any hall: a calendar rule);
 *  2. ringer on vibrate on arriving at the library (a place rule);
 *  3. Do Not Disturb on at home at night, 22:00 to 24:00 (place and time);
 *  4. Do Not Disturb off at home in the morning, 06:00 to 08:00 (place and time).
 * The student also undoes rules 1 and 2 afterwards (Do Not Disturb off after the lecture, ringer
 * back on at home), which are behaviour but not rules: they must not be learned.
 *
 * Noise level p in [0, 1] does three things at once: each planted action is skipped with
 * probability p; each two-hour cell gets a random action with probability p / 4; and every
 * arrival and departure moves by up to p hours. The learner sees only what the phone would
 * record: stays, calendar busy spans, and the actions with the place and calendar state at the
 * moment each was done.
 */
object Simulation {
    val zone: ZoneOffset = ZoneOffset.UTC
    val settings = LearnSettings(zone = zone)
    val today: LocalDate = LocalDate.of(2027, 3, 29)
    val days: List<LocalDate> = (55L downTo 0L).map { today.minusDays(it) }

    data class Truth(val name: String, val action: TaskAction, val context: RuleContext)

    val truth = listOf(
        Truth("lecture_dnd", TaskAction.DND_ON, RuleContext(null, null, true)),
        Truth("library_vibrate", TaskAction.RINGER_VIBRATE, RuleContext("library", null, null)),
        Truth("night_dnd", TaskAction.DND_ON, RuleContext("home", 11, null)),
        Truth("morning_dnd_off", TaskAction.DND_OFF, RuleContext("home", 3, null)),
    )

    class World(val stays: List<Stay>, val busy: List<BusySpan>, val actions: List<ActionEvent>)

    private const val MIN = 60_000L
    private const val HOUR = 60 * MIN

    fun simulate(noise: Double, seed: Long): World {
        val rnd = Random(seed)
        val stays = mutableListOf<Stay>()
        val busy = mutableListOf<BusySpan>()
        fun t(day: LocalDate, hours: Double) = day.atStartOfDay(zone).toInstant().toEpochMilli() + (hours * HOUR).toLong()
        fun jitter() = (rnd.nextDouble(-1.0, 1.0) * noise * HOUR).toLong()

        for (day in days) {
            val start = t(day, 0.0)
            val end = t(day, 24.0)
            when (day.dayOfWeek) {
                DayOfWeek.MONDAY, DayOfWeek.WEDNESDAY, DayOfWeek.FRIDAY -> {
                    stays += Stay("home", start, t(day, 8.5) + jitter())
                    stays += Stay("hall-a", t(day, 10.0) + jitter(), t(day, 12.0) + jitter())
                    stays += Stay("home", t(day, 13.0) + jitter(), end)
                    busy += BusySpan(t(day, 10.0), t(day, 12.0))
                }
                DayOfWeek.TUESDAY, DayOfWeek.THURSDAY -> {
                    stays += Stay("home", start, t(day, 9.0) + jitter())
                    stays += Stay("hall-b", t(day, 14.0) + jitter(), t(day, 16.0) + jitter())
                    stays += Stay("library", t(day, 18.0) + jitter(), t(day, 20.0) + jitter())
                    stays += Stay("home", t(day, 20.5) + jitter(), end)
                    busy += BusySpan(t(day, 14.0), t(day, 16.0))
                }
                else -> stays += Stay("home", start, end)
            }
        }

        fun placeAt(ts: Long) = stays.firstOrNull { ts >= it.start && ts < it.end }?.placeId
        fun busyAt(ts: Long) = busy.any { ts >= it.start && ts < it.end }
        val actions = mutableListOf<ActionEvent>()
        fun act(action: TaskAction, ts: Long) { actions += ActionEvent(action, ts, placeAt(ts), busyAt(ts)) }
        fun soon(ts: Long, maxMin: Int) = ts + rnd.nextLong(0, maxMin * MIN + 1)
        fun does() = rnd.nextDouble() >= noise

        for (b in busy) if (does()) {
            act(TaskAction.DND_ON, soon(b.start, 10))
            act(TaskAction.DND_OFF, soon(b.end, 10))
        }
        for ((i, s) in stays.withIndex()) if (s.placeId == "library" && does()) {
            act(TaskAction.RINGER_VIBRATE, soon(s.start, 10))
            stays.getOrNull(i + 1)?.let { act(TaskAction.RINGER_NORMAL, soon(it.start, 10)) }
        }
        for (day in days) {
            if (does()) act(TaskAction.DND_ON, soon(t(day, 22.0), 30))
            if (does()) act(TaskAction.DND_OFF, soon(t(day, 7.0), 30))
            for (bucket in 0 until 12) if (rnd.nextDouble() < noise / 4) {
                act(TaskAction.entries.random(rnd), t(day, bucket * 2.0) + rnd.nextLong(0, 2 * HOUR))
            }
        }
        return World(stays, busy, actions.sortedBy { it.ts })
    }

    fun learn(w: World): List<TaskRule> =
        mineTasks(w.actions, w.stays, w.busy, calendarKnown = true, days.toSet(), today, settings)

    /** The (day, bucket) cells in which [c] holds, by the learner's own definition of a cell. */
    fun cells(c: RuleContext, w: World): Set<Pair<LocalDate, Int>> {
        val s = settings
        val out = HashSet<Pair<LocalDate, Int>>()
        for (day in days) for (b in 0 until 24 / s.bucketHours) {
            if (c.bucket != null && c.bucket != b) continue
            val from = day.atStartOfDay(zone).plusHours((b * s.bucketHours).toLong()).toInstant().toEpochMilli()
            val to = from + s.bucketHours * HOUR
            val places = w.stays.filter { minOf(it.end, to) - maxOf(it.start, from) >= s.minPresenceMs }.map { it.placeId }
            val isBusy = w.busy.any { minOf(it.end, to) - maxOf(it.start, from) > 0 }
            if (c.placeId != null && c.placeId !in places) continue
            if (c.calendarBusy != null && c.calendarBusy != isBusy) continue
            out += day to b
        }
        return out
    }

    fun jaccard(a: Set<*>, b: Set<*>): Double =
        if (a.isEmpty() && b.isEmpty()) 1.0 else a.intersect(b).size.toDouble() / a.union(b).size

    data class Recovery(val learned: Int, val matchedLearned: Int, val matchedTruth: Int, val found: Set<String>) {
        val precision: Double get() = if (learned == 0) 1.0 else matchedLearned.toDouble() / learned
        val recall: Double get() = matchedTruth.toDouble() / truth.size
    }

    /**
     * A learned rule recovers a planted one when it has the same action and the cells where the
     * two hold overlap by a Jaccard index of at least [threshold]. Comparing where rules fire,
     * not how they are written, lets "home at 22:00" and "anywhere at 22:00" count as the same
     * rule for a student who is always home then.
     */
    fun recovery(w: World, learned: List<TaskRule>, threshold: Double = 0.5): Recovery {
        val truthCells = truth.associateWith { cells(it.context, w) }
        val found = HashSet<String>()
        var matchedLearned = 0
        for (r in learned) {
            val rc = cells(r.context, w)
            val hits = truth.filter { it.action == r.action && jaccard(rc, truthCells.getValue(it)) >= threshold }
            if (hits.isNotEmpty()) matchedLearned++
            hits.forEach { found += it.name }
        }
        return Recovery(learned.size, matchedLearned, found.size, found)
    }

    // ---- earned autonomy against baselines ------------------------------------------------

    enum class Policy { EARNED, NEVER_ESCALATE, FIXED_THRESHOLD, ALWAYS_FROM_START }

    data class AutonomyResult(
        val policy: Policy,
        val wantRate: Double,
        /** Taps the student had to make per episode in which they wanted the action. */
        val tapsPerWanted: Double,
        /** Share of wanted episodes the system handled with no tap. */
        val automatedShare: Double,
        /**
         * Per unwanted episode, the share in which the task acted on its own (announced, then
         * run unless cancelled in the 30 seconds), so the student had to cancel or undo it.
         */
        val wrongPerUnwanted: Double,
    )

    /**
     * One task, [episodes] times its condition is met (about one a day). Each time the student
     * wants the action with probability [wantRate]. At suggest and ask-first a wanted action
     * costs one tap and an unwanted one is dismissed; at always a wanted action needs nothing
     * and an unwanted one runs anyway and must be undone.
     *
     * EARNED is the app's ladder (Autonomy). NEVER_ESCALATE keeps every task at suggest.
     * FIXED_THRESHOLD goes to always after three yeses and never comes down. ALWAYS_FROM_START
     * automates at once.
     */
    fun autonomy(policy: Policy, wantRate: Double, episodes: Int, seed: Long): AutonomyResult {
        val rnd = Random(seed)
        var a = Autonomy()
        var fixedYes = 0
        var taps = 0
        var wanted = 0
        var automated = 0
        var unwanted = 0
        var wrong = 0
        for (i in 0 until episodes) {
            val now = i * 86_400_000L
            val wants = rnd.nextDouble() < wantRate
            if (wants) wanted++ else unwanted++
            val level = when (policy) {
                Policy.EARNED -> a.level
                Policy.NEVER_ESCALATE -> Level.SUGGEST
                Policy.FIXED_THRESHOLD -> if (fixedYes >= 3) Level.ALWAYS else Level.SUGGEST
                Policy.ALWAYS_FROM_START -> Level.ALWAYS
            }
            if (level == Level.ALWAYS) {
                if (wants) {
                    automated++
                    a = a.accept(now)
                } else {
                    wrong++
                    // The undo is counted as a wrong action, not as a tap.
                    a = a.cancelOrUndo(now)
                }
            } else {
                if (wants) {
                    taps++
                    fixedYes++
                    a = a.accept(now)
                } else {
                    a = a.reject()
                }
            }
        }
        return AutonomyResult(
            policy, wantRate,
            tapsPerWanted = if (wanted == 0) 0.0 else taps.toDouble() / wanted,
            automatedShare = if (wanted == 0) 0.0 else automated.toDouble() / wanted,
            wrongPerUnwanted = if (unwanted == 0) 0.0 else wrong.toDouble() / unwanted,
        )
    }
}
