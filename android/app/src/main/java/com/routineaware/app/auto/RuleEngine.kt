package com.routineaware.app.auto

import android.content.Context
import com.routineaware.app.ui.Chime
import com.routineaware.app.calendar.CalendarReader
import com.routineaware.app.data.ConsentCategory
import com.routineaware.app.data.ConsentStore
import com.routineaware.app.learn.ActionLogRow
import com.routineaware.app.learn.Autonomy
import com.routineaware.app.learn.LearnSettings
import com.routineaware.app.learn.LearnedDao
import com.routineaware.app.learn.Level
import com.routineaware.app.learn.RuleContext
import com.routineaware.app.learn.Study
import com.routineaware.app.learn.TaskAction
import com.routineaware.app.learn.TaskRow
import com.routineaware.app.location.PlaceTracker
import com.routineaware.app.net.SessionStore
import java.time.Instant
import java.time.LocalDate
import java.util.UUID
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock
import kotlinx.serialization.Serializable
import kotlinx.serialization.builtins.MapSerializer
import kotlinx.serialization.builtins.serializer
import kotlinx.serialization.json.Json

/**
 * True when the phone's present context satisfies [this] rule context. A rule that needs a
 * calendar state does not hold while the calendar is unknown (calendar off).
 */
fun RuleContext.holds(place: String?, bucket: Int, busy: Boolean?): Boolean =
    (placeId == null || placeId == place) &&
        (this.bucket == null || this.bucket == bucket) &&
        (calendarBusy == null || (busy != null && calendarBusy == busy))

/** Two actions undo each other: Do Not Disturb on/off, or two different ringer modes. */
fun opposes(a: TaskAction, b: TaskAction): Boolean {
    val dnd = setOf(TaskAction.DND_ON, TaskAction.DND_OFF)
    return a != b && ((a in dnd && b in dnd) || (a !in dnd && b !in dnd))
}

/**
 * The condition-action rule engine (FYP definition, "Automation").
 *
 * Conditions are the trigger; time is only part of a condition. Every minute, and whenever the
 * phone enters or leaves a place, each active task is checked against the present context
 * (place, time bucket, calendar state). When a task's context starts to hold and its action is
 * not already in effect, the task acts at its effective level (earned, capped by the student):
 *  - suggest:   a notification offering the action; nothing happens unless the student taps it;
 *  - ask first: a spoken question and a prompt; it acts only on "Yes";
 *  - always:    a spoken announcement and a notification with Cancel; it acts after 30 seconds
 *               unless cancelled, then offers Undo for 10 minutes.
 * Every step is logged. Answers feed the earned-autonomy ladder: yes or letting it run counts as
 * acceptance; no as a rejection; cancel and undo (including turning the setting back by hand
 * within the undo window) drop the task a level. Doing the action by hand while the context
 * holds counts as an observation.
 *
 * In the study's observation weeks nothing runs; on automation-off days the task is logged as
 * withheld instead of acting.
 */
class RuleEngine(
    private val context: Context,
    private val learned: LearnedDao,
    private val consent: ConsentStore,
    private val places: PlaceTracker,
    private val calendar: CalendarReader,
    private val study: Study,
    private val session: SessionStore,
    private val actuator: Actuator,
    private val voice: Voice,
    private val settings: LearnSettings = LearnSettings(),
    /** Told when a task is done (by the app or by hand), for tasks that wait on it. */
    private val onDone: (String, Long) -> Unit = { _, _ -> },
) {
    private val prefs = context.getSharedPreferences("engine", Context.MODE_PRIVATE)
    private val lock = Mutex()
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.Default)
    private val json = Json { ignoreUnknownKeys = true }
    private val pendingSerializer = MapSerializer(String.serializer(), Pending.serializer())

    /** What a task is waiting on. */
    @Serializable
    data class Pending(
        val ruleId: String,
        val kind: String,
        val conditionMetAt: Long,
        val since: Long,
        val prevFilter: Int? = null,
        val prevRinger: Int? = null,
        val undoUntil: Long = 0,
    )

    private data class Present(
        val place: String?,
        val bucket: Int,
        val busy: Boolean?,
        val date: LocalDate,
        val studyDay: Int?,
        val automationOn: Boolean,
    )

    private fun present(ts: Long): Present {
        val t = Instant.ofEpochMilli(ts).atZone(settings.zone)
        val date = t.toLocalDate()
        return Present(
            place = if (consent.isEnabled(ConsentCategory.LOCATION)) places.currentPlaceId else null,
            bucket = t.hour / settings.bucketHours,
            busy = when (calendar.stateAt(ts)) {
                "busy" -> true
                "free" -> false
                else -> null
            },
            date = date,
            studyDay = study.day(date),
            automationOn = study.automationOn(session.current?.userId, date),
        )
    }

    suspend fun evaluate(ts: Long = System.currentTimeMillis()) = lock.withLock {
        val now = present(ts)
        val pending = loadPending()

        // Announcements whose countdown ran out while the phone slept.
        pending.values.filter { it.kind == ANNOUNCED && ts - it.since >= COUNTDOWN_MS }
            .forEach { execute(it.ruleId, ts, pending, countAsAcceptance = true) }
        pending.values.filter { it.kind == EXECUTED && ts > it.undoUntil }
            .forEach { pending.remove(it.ruleId) }

        if (study.showsLearning(now.date)) {
            val episodes = loadEpisodes()
            val rules = activeRules()
            for (rule in rules) {
                val holds = rule.context.holds(now.place, now.bucket, now.busy)
                val was = rule.id in episodes
                if (holds && !was) {
                    episodes += rule.id
                    conditionMet(rule, ts, now, pending)
                } else if (!holds && was) {
                    episodes -= rule.id
                    conditionEnded(rule, ts, now, pending)
                }
            }
            episodes.retainAll(rules.map { it.id }.toSet())
            saveEpisodes(episodes)
        }
        savePending(pending)
    }

    private suspend fun conditionMet(rule: TaskRow, ts: Long, now: Present, pending: MutableMap<String, Pending>) {
        val action = rule.taskAction
        if (actuator.inEffect(action)) return
        if (!now.automationOn) {
            log(rule, "withheld", ts, ts, now)
            return
        }
        val label = TaskNotifications.actionLabel(context, action)
        when (rule.effectiveLevel) {
            Level.SUGGEST -> {
                TaskNotifications.suggest(context, rule.id, action)
                Chime.TAP.play(context)
                pending[rule.id] = Pending(rule.id, SUGGESTED, ts, ts)
                log(rule, "suggested", ts, ts, now)
            }
            Level.ASK_FIRST -> {
                Chime.PROMPT.play(context)
                voice.speak("$label?")
                TaskNotifications.ask(context, rule.id, action)
                pending[rule.id] = Pending(rule.id, ASKED, ts, ts)
                log(rule, "asked", ts, ts, now)
            }
            Level.ALWAYS -> {
                if (!actuator.canAct()) {
                    TaskNotifications.needsAccess(context)
                    log(rule, "failed", ts, ts, now)
                    return
                }
                Chime.PROMPT.play(context)
                voice.speak(context.getString(com.routineaware.app.R.string.speak_in_30_seconds, label))
                TaskNotifications.announce(context, rule.id, action)
                pending[rule.id] = Pending(rule.id, ANNOUNCED, ts, ts)
                log(rule, "announced", ts, ts, now)
                scope.launch {
                    delay(COUNTDOWN_MS)
                    lock.withLock {
                        val p = loadPending()
                        if (p[rule.id]?.kind == ANNOUNCED) {
                            execute(rule.id, System.currentTimeMillis(), p, countAsAcceptance = true)
                            savePending(p)
                        }
                    }
                }
            }
        }
    }

    private suspend fun conditionEnded(rule: TaskRow, ts: Long, now: Present, pending: MutableMap<String, Pending>) {
        val p = pending[rule.id] ?: return
        if (p.kind == SUGGESTED || p.kind == ASKED || p.kind == ANNOUNCED) {
            pending.remove(rule.id)
            TaskNotifications.cancel(context, rule.id)
            log(rule, "expired", p.conditionMetAt, ts, now)
        }
    }

    private suspend fun execute(ruleId: String, ts: Long, pending: MutableMap<String, Pending>, countAsAcceptance: Boolean) {
        val p = pending[ruleId] ?: return
        val rule = learned.task(ruleId) ?: run { pending.remove(ruleId); return }
        val now = present(ts)
        val before = actuator.snapshot()
        if (!actuator.apply(rule.taskAction)) {
            pending.remove(ruleId)
            TaskNotifications.needsAccess(context)
            log(rule, "failed", p.conditionMetAt, ts, now)
            return
        }
        pending[ruleId] = p.copy(kind = EXECUTED, since = ts, prevFilter = before.first,
            prevRinger = before.second, undoUntil = ts + UNDO_MS)
        log(rule, "executed", p.conditionMetAt, ts, now)
        Chime.DONE.play(context)
        onDone(rule.id, ts)
        if (countAsAcceptance) save(rule, rule.autonomy.accept(ts), ts)
        TaskNotifications.done(context, rule.id, rule.taskAction, UNDO_MS)
    }

    /** A button on a task notification. */
    suspend fun respond(ruleId: String, response: Response, ts: Long = System.currentTimeMillis()) = lock.withLock {
        val pending = loadPending()
        val p = pending[ruleId]
        val rule = learned.task(ruleId)
        if (p == null || rule == null) {
            TaskNotifications.cancel(context, ruleId)
            return@withLock
        }
        val now = present(ts)
        val waiting = p.kind == SUGGESTED || p.kind == ASKED
        when {
            response == Response.ACCEPT && waiting -> {
                log(rule, "accepted", p.conditionMetAt, ts, now)
                save(rule, rule.autonomy.accept(ts), ts)
                execute(ruleId, ts, pending, countAsAcceptance = false)
            }
            response == Response.REJECT && waiting -> {
                log(rule, "rejected", p.conditionMetAt, ts, now)
                Chime.SOFT.play(context)
                save(rule, rule.autonomy.reject(), ts)
                pending.remove(ruleId)
                TaskNotifications.cancel(context, ruleId)
            }
            response == Response.CANCEL && p.kind == ANNOUNCED -> {
                log(rule, "cancelled", p.conditionMetAt, ts, now)
                Chime.SOFT.play(context)
                save(rule, rule.autonomy.cancelOrUndo(ts), ts)
                pending.remove(ruleId)
                TaskNotifications.cancel(context, ruleId)
            }
            response == Response.UNDO && p.kind == EXECUTED && ts <= p.undoUntil -> {
                actuator.restore(rule.taskAction, p.prevFilter, p.prevRinger)
                Chime.SOFT.play(context)
                log(rule, "undone", p.conditionMetAt, ts, now)
                save(rule, rule.autonomy.cancelOrUndo(ts), ts)
                pending.remove(ruleId)
                TaskNotifications.cancel(context, ruleId)
            }
        }
        savePending(pending)
    }

    /** The student changed a setting by hand (never called for the app's own changes). */
    suspend fun onManualAction(action: TaskAction, ts: Long = System.currentTimeMillis()) = lock.withLock {
        val now = present(ts)
        if (!study.showsLearning(now.date)) return@withLock
        val pending = loadPending()
        val rules = activeRules()

        // Turning back what the app just did counts as an undo.
        for (p in pending.values.filter { it.kind == EXECUTED && ts <= it.undoUntil }) {
            val rule = rules.find { it.id == p.ruleId } ?: continue
            if (opposes(action, rule.taskAction)) {
                log(rule, "undone", p.conditionMetAt, ts, now)
                save(rule, rule.autonomy.cancelOrUndo(ts), ts)
                pending.remove(p.ruleId)
                TaskNotifications.cancel(context, rule.id)
            }
        }

        for (rule in rules.filter { it.taskAction == action && it.context.holds(now.place, now.bucket, now.busy) }) {
            val p = pending[rule.id]
            val a: Autonomy = if (p != null && p.kind != EXECUTED) {
                // The student did what the task was offering: that is a yes (and an occurrence).
                pending.remove(rule.id)
                TaskNotifications.cancel(context, rule.id)
                rule.autonomy.accept(ts)
            } else {
                rule.autonomy.observe(ts)
            }
            save(rule, a, ts)
            log(rule, "manual", p?.conditionMetAt ?: ts, ts, now)
            onDone(rule.id, ts)
        }
        savePending(pending)
    }

    private suspend fun activeRules() = learned.tasks().filter { it.active && it.verdict != "rejected" }

    private suspend fun save(rule: TaskRow, a: Autonomy, ts: Long) {
        val fresh = learned.task(rule.id) ?: rule
        learned.upsertTasks(listOf(fresh.with(a, ts)))
    }

    private suspend fun log(rule: TaskRow, outcome: String, metAt: Long, ts: Long, now: Present) {
        learned.log(
            ActionLogRow(
                id = UUID.randomUUID().toString(), ruleId = rule.id, action = rule.action,
                level = rule.effectiveLevel.key, outcome = outcome, conditionMetAt = metAt, at = ts,
                placeId = now.place, studyDay = now.studyDay, automationOn = now.automationOn,
            )
        )
    }

    private fun loadPending(): MutableMap<String, Pending> =
        prefs.getString(KEY_PENDING, null)
            ?.let { runCatching { json.decodeFromString(pendingSerializer, it) }.getOrNull() }
            ?.toMutableMap() ?: mutableMapOf()

    private fun savePending(p: Map<String, Pending>) {
        prefs.edit().putString(KEY_PENDING, json.encodeToString(pendingSerializer, p)).apply()
    }

    private fun loadEpisodes(): MutableSet<String> =
        prefs.getStringSet(KEY_EPISODES, emptySet()).orEmpty().toMutableSet()

    private fun saveEpisodes(e: Set<String>) {
        prefs.edit().putStringSet(KEY_EPISODES, e).apply()
    }

    fun reset() {
        prefs.edit().clear().apply()
    }

    companion object {
        const val COUNTDOWN_MS = 30_000L
        const val UNDO_MS = 10 * 60_000L
        private const val SUGGESTED = "suggested"
        private const val ASKED = "asked"
        private const val ANNOUNCED = "announced"
        private const val EXECUTED = "executed"
        private const val KEY_PENDING = "pending"
        private const val KEY_EPISODES = "episodes"
    }
}
