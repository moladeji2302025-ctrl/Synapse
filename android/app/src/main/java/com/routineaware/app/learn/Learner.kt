package com.routineaware.app.learn

import android.content.Context
import com.routineaware.app.calendar.CalendarReader
import com.routineaware.app.data.ConsentCategory
import com.routineaware.app.data.ConsentStore
import com.routineaware.app.data.EventDao
import com.routineaware.app.location.PlaceTracker
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock

/**
 * Re-learns routines and tasks from the history kept on the phone, every [EVERY_MS].
 *
 * Re-learning never loses what the student has said or what a task has earned: a routine or
 * task found again keeps its id, verdict, autonomy state and level cap; one that no longer
 * passes the thresholds is marked inactive rather than deleted, so its history stays.
 */
class Learner(
    context: Context,
    private val consent: ConsentStore,
    private val events: EventDao,
    private val learned: LearnedDao,
    private val places: PlaceTracker,
    private val calendar: CalendarReader,
    private val settings: LearnSettings = LearnSettings(),
) {
    private val prefs = context.getSharedPreferences("learner", Context.MODE_PRIVATE)
    private val lock = Mutex()

    suspend fun runIfDue(now: Long = System.currentTimeMillis()) {
        if (now - prefs.getLong(KEY_LAST, 0L) >= EVERY_MS) run(now)
    }

    suspend fun run(now: Long = System.currentTimeMillis()) = lock.withLock {
        val history = events.since(now - settings.windowDays * 86_400_000L)
        val inputs = readHistory(history, now, places.currentPlaceId, settings)
        val today = settings.date(now)
        val calendarKnown = consent.isEnabled(ConsentCategory.CALENDAR) && calendar.hasAccess()

        saveRoutines(mineRoutines(inputs.occurrences, inputs.stays, inputs.observedDays, today, settings), now)
        saveTasks(
            mineTasks(inputs.actions, inputs.stays, inputs.busy, calendarKnown, inputs.observedDays, today, settings),
            seedLectureTask = calendarKnown,
            now = now,
        )
        prefs.edit().putLong(KEY_LAST, now).apply()
    }

    private suspend fun saveRoutines(found: List<Routine>, now: Long) {
        val existing = learned.routines().associateBy { it.id }
        val fresh = found.map { r ->
            val id = RoutineRow.idFor(r.activity, r.weekday.value, r.hour, r.placeId)
            RoutineRow(
                id = id, activity = r.activity, weekday = r.weekday.value, hour = r.hour,
                placeId = r.placeId, support = r.support, confidence = r.confidence, count = r.count,
                medianMinute = r.medianMinute, medianDurationMin = r.medianDurationMin,
                active = true, verdict = existing[id]?.verdict, updatedAt = now, uploaded = false,
            )
        }
        val freshIds = fresh.map { it.id }.toSet()
        val retired = existing.values
            .filter { it.active && it.id !in freshIds }
            .map { it.copy(active = false, updatedAt = now, uploaded = false) }
        learned.upsertRoutines(fresh + retired)
    }

    private suspend fun saveTasks(found: List<TaskRule>, seedLectureTask: Boolean, now: Long) {
        val existing = learned.tasks().associateBy { it.id }
        val rows = found.associate { r ->
            val id = TaskRow.idFor(r.action, r.context)
            id to (existing[id] ?: newTask(id, r.action, r.context, "learned", now)).copy(
                source = "learned", support = r.support, confidence = r.confidence, count = r.count,
                active = true, updatedAt = now, uploaded = false,
            )
        }.toMutableMap()

        // Calendar-seeded candidate (FYP definition): a lecture -> Do Not Disturb, from day one,
        // marked as seeded in the logs. A learned rule with the same context replaces it.
        if (seedLectureTask) {
            val ctx = RuleContext(placeId = null, bucket = null, calendarBusy = true)
            val id = TaskRow.idFor(TaskAction.DND_ON, ctx)
            if (id !in rows) {
                rows[id] = (existing[id] ?: newTask(id, TaskAction.DND_ON, ctx, "seeded", now))
                    .copy(active = true, updatedAt = now, uploaded = false)
            }
        }

        val retired = existing.values
            .filter { it.active && it.id !in rows }
            .map { it.copy(active = false, updatedAt = now, uploaded = false) }
        learned.upsertTasks(rows.values.toList() + retired)
    }

    private fun newTask(id: String, action: TaskAction, c: RuleContext, source: String, now: Long) = TaskRow(
        id = id, action = action.key, placeId = c.placeId, bucket = c.bucket, calendarBusy = c.calendarBusy,
        source = source, support = null, confidence = null, count = null,
        level = Level.SUGGEST.key, maxLevel = Level.ALWAYS.key,
        accepted = 0, rejected = 0, observed = 0, lockedUntil = 0, active = true, verdict = null,
        updatedAt = now, uploaded = false,
    )

    fun reset() {
        prefs.edit().clear().apply()
    }

    private companion object {
        const val KEY_LAST = "last_run"
        const val EVERY_MS = 6 * 3_600_000L
    }
}
