package com.routineaware.app.wide

import com.routineaware.app.learn.Autonomy
import com.routineaware.app.learn.Level
import com.routineaware.app.learn.TaskAction
import kotlinx.serialization.Serializable
import kotlinx.serialization.json.JsonObject

/** A task this one waits for: it must have been done within [withinS] seconds. */
@Serializable
data class Need(val ruleId: String, val withinS: Int)

/**
 * A task from the server that the FYP engine does not run (full build only): added by the user,
 * aimed at another device, conditioned on a phone state, or using an action beyond the five
 * Do Not Disturb and ringer actions. The server row is the source of truth; the phone keeps a
 * copy, runs it, and sends its earned-autonomy changes back.
 */
@Serializable
data class WideRule(
    val id: String,
    val action: String,
    val placeId: String? = null,
    val bucket: Int? = null,
    val calendarBusy: Boolean? = null,
    val event: String? = null,
    val params: JsonObject = JsonObject(emptyMap()),
    val targetDeviceId: String? = null,
    val level: String = "suggest",
    val maxLevel: String = "ask_first",
    val accepted: Int = 0,
    val rejected: Int = 0,
    val observed: Int = 0,
    val lockedUntil: Long = 0,
    val needs: List<Need> = emptyList(),
) {
    val autonomy: Autonomy
        get() = Autonomy(Level.entries.first { it.key == level }, accepted, rejected, observed, lockedUntil)

    /** The earned level, never above the user's ceiling. */
    val effectiveLevel: Level
        get() = minOf(autonomy.level, Level.entries.first { it.key == maxLevel })

    fun with(a: Autonomy) = copy(level = a.level.key, accepted = a.accepted, rejected = a.rejected,
        observed = a.observed, lockedUntil = a.lockedUntil)

    /** Runs on another of the user's devices: the phone only sends the trigger. */
    fun remote(myDeviceId: String?) = targetDeviceId != null && targetDeviceId != myDeviceId
}

/** A weekly class from the timetable, in minutes since midnight. */
@Serializable
data class ClassSlot(val weekday: Int, val startMin: Int, val endMin: Int)

/** What the phone knows about the present moment. */
data class WideNow(
    val place: String?,
    /** The place left within the last [WideRules.LEAVE_WINDOW_MS], for "on leaving" tasks. */
    val leftPlace: String?,
    val bucket: Int,
    val busy: Boolean?,
    val states: Set<String>,
)

object WideRules {
    /** Conditions the phone can observe. PC events (pc_locked, ...) are evaluated by the PC. */
    val PHONE_EVENTS = setOf("arrive", "leave", "headphones_on", "headphones_off", "charging",
        "class_start", "class_end")

    const val LEAVE_WINDOW_MS = 10 * 60_000L
    private const val BEFORE_CLASS_MIN = 5
    private const val AFTER_EDGE_MIN = 10

    private val builtins = TaskAction.entries.map { it.key }.toSet()

    /** A server row that the FYP engine already runs from the phone's own learning. */
    fun runByFypEngine(source: String, targetDeviceId: String?, action: String, condition: JsonObject) =
        source != "user" && targetDeviceId == null && action in builtins && condition.isEmpty()

    fun phoneEvaluates(event: String?) = event == null || event in PHONE_EVENTS

    fun isBuiltin(action: String) = action in builtins

    fun holds(rule: WideRule, now: WideNow): Boolean {
        val placeOk = when (rule.event) {
            "leave" -> rule.placeId != null && rule.placeId == now.leftPlace && now.place != rule.placeId
            else -> rule.placeId == null || rule.placeId == now.place
        }
        val eventOk = when (rule.event) {
            null, "arrive", "leave" -> true
            else -> rule.event in now.states
        }
        return placeOk && eventOk &&
            (rule.bucket == null || rule.bucket == now.bucket) &&
            (rule.calendarBusy == null || (now.busy != null && rule.calendarBusy == now.busy))
    }

    /** Every task this one waits for was done recently enough ([lastDone]: rule id -> time). */
    fun needsMet(rule: WideRule, lastDone: Map<String, Long>, now: Long) =
        rule.needs.all { n -> lastDone[n.ruleId]?.let { now - it in 0..n.withinS * 1000L } == true }

    /** class_start from 5 minutes before a class to 10 after it begins; class_end for 10 after. */
    fun classStates(slots: List<ClassSlot>, weekday: Int, minute: Int): Set<String> = buildSet {
        for (s in slots.filter { it.weekday == weekday }) {
            if (minute in (s.startMin - BEFORE_CLASS_MIN) until (s.startMin + AFTER_EDGE_MIN)) add("class_start")
            if (minute in s.endMin until (s.endMin + AFTER_EDGE_MIN)) add("class_end")
        }
    }

    /** "09:30:00" -> 570. */
    fun minuteOf(time: String): Int {
        val (h, m) = time.split(":").map { it.toInt() }
        return h * 60 + m
    }
}
