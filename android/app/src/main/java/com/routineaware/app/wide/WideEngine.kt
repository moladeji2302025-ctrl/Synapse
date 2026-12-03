package com.routineaware.app.wide

import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.content.Context
import android.content.Intent
import android.graphics.drawable.Icon
import com.routineaware.app.auto.ActionReceiver
import com.routineaware.app.auto.Actuator
import com.routineaware.app.auto.Response
import com.routineaware.app.auto.Voice
import com.routineaware.app.calendar.CalendarReader
import com.routineaware.app.data.ConsentCategory
import com.routineaware.app.data.ConsentStore
import com.routineaware.app.edition.Edition
import com.routineaware.app.edition.RunResult
import com.routineaware.app.learn.ActionLogRow
import com.routineaware.app.learn.Autonomy
import com.routineaware.app.learn.LearnSettings
import com.routineaware.app.learn.LearnedDao
import com.routineaware.app.learn.Level
import com.routineaware.app.learn.TaskAction
import com.routineaware.app.location.PlaceTracker
import com.routineaware.app.ui.Chime
import com.routineaware.app.net.SessionStore
import java.time.Instant
import java.util.UUID
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock
import kotlinx.serialization.Serializable
import kotlinx.serialization.builtins.ListSerializer
import kotlinx.serialization.builtins.MapSerializer
import kotlinx.serialization.builtins.serializer
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.jsonPrimitive

/** A trigger this phone sent and is waiting to hear back on. */
@Serializable
data class Awaiting(val triggerId: String, val ruleId: String, val level: String, val metAt: Long)

/** A trigger the phone is to send (kept until the server has it). */
@Serializable
data class Outgoing(val id: String, val target: String, val action: String, val params: JsonObject,
    val level: String, val ruleId: String?)

/** A trigger addressed to this phone that has been answered: the outcome to send back. */
@Serializable
data class Closing(val triggerId: String, val outcome: String)

/**
 * The full build's second engine. It runs [WideRule]s with the same contract as the FYP engine
 * (suggest, ask first with voice, always with voice and 30 seconds to cancel, then 10 minutes to
 * undo; every step logged; answers feed earned autonomy), and adds:
 *  - tasks for another device: when the condition holds here, a trigger is sent to that device,
 *    which asks or announces before acting; its outcome comes back and feeds this task's ladder;
 *  - triggers from other devices for this phone (the inbox);
 *  - phone states as conditions, and tasks that wait for other tasks (dependencies).
 * The FYP build never creates this engine.
 */
class WideEngine(
    private val context: Context,
    private val learned: LearnedDao,
    private val consent: ConsentStore,
    private val places: PlaceTracker,
    private val calendar: CalendarReader,
    private val session: SessionStore,
    private val actuator: Actuator,
    private val voice: Voice,
    private val settings: LearnSettings = LearnSettings(),
) {
    private val prefs = context.getSharedPreferences("wide", Context.MODE_PRIVATE)
    private val lock = Mutex()
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.Default)
    private val json = Json { ignoreUnknownKeys = true }

    @Serializable
    data class Pending(
        val key: String,
        val kind: String,
        val action: String,
        val params: JsonObject,
        val level: String,
        val ruleId: String? = null,
        val triggerId: String? = null,
        val metAt: Long,
        val since: Long,
        val prevFilter: Int? = null,
        val prevRinger: Int? = null,
        val previous: String? = null,
        val undoUntil: Long = 0,
    )

    // ---------------------------------------------------------------------------------------
    // State (kept in preferences; rules and timetable are refreshed from the server by WideSync)
    // ---------------------------------------------------------------------------------------
    private inline fun <reified T> read(key: String, default: T, s: kotlinx.serialization.KSerializer<T>): T =
        prefs.getString(key, null)?.let { runCatching { json.decodeFromString(s, it) }.getOrNull() } ?: default

    private fun <T> write(key: String, value: T, s: kotlinx.serialization.KSerializer<T>) =
        prefs.edit().putString(key, json.encodeToString(s, value)).apply()

    private val rulesS = ListSerializer(WideRule.serializer())
    private val slotsS = ListSerializer(ClassSlot.serializer())
    private val pendingS = MapSerializer(String.serializer(), Pending.serializer())
    private val doneS = MapSerializer(String.serializer(), Long.serializer())
    private val awaitingS = ListSerializer(Awaiting.serializer())
    private val outS = ListSerializer(Outgoing.serializer())
    private val closingS = ListSerializer(Closing.serializer())

    fun rules(): List<WideRule> = read("rules", emptyList(), rulesS)
    fun dirtyRules(): Set<String> = prefs.getStringSet("dirty", emptySet()).orEmpty()
    fun outbox(): List<Outgoing> = read("outbox", emptyList(), outS)
    fun awaiting(): List<Awaiting> = read("awaiting", emptyList(), awaitingS)
    fun closing(): List<Closing> = read("closing", emptyList(), closingS)

    /** New rules from the server; local autonomy changes not yet sent are kept. */
    suspend fun replaceRules(fresh: List<WideRule>, slots: List<ClassSlot>) = lock.withLock {
        val dirty = dirtyRules()
        val local = rules().associateBy { it.id }
        write("rules", fresh.map { r -> if (r.id in dirty) local[r.id]?.let { l -> r.with(l.autonomy) } ?: r else r }, rulesS)
        write("slots", slots, slotsS)
    }

    fun rulesSent(ids: Collection<String>) {
        prefs.edit().putStringSet("dirty", dirtyRules() - ids.toSet()).apply()
    }

    suspend fun sent(ids: Collection<String>) = lock.withLock { write("outbox", outbox().filter { it.id !in ids }, outS) }

    suspend fun closed(ids: Collection<String>) = lock.withLock { write("closing", closing().filter { it.triggerId !in ids }, closingS) }

    /** Something was done (by either engine, or by hand): tasks waiting on it may now run. */
    fun done(ruleId: String, ts: Long) {
        val d = read("done", emptyMap(), doneS).toMutableMap()
        d[ruleId] = ts
        write("done", d.filterValues { ts - it < 7 * 86_400_000L }, doneS)
    }

    // ---------------------------------------------------------------------------------------
    // Evaluation, every minute
    // ---------------------------------------------------------------------------------------
    private fun present(ts: Long): WideNow {
        val t = Instant.ofEpochMilli(ts).atZone(settings.zone)
        val place = if (consent.isEnabled(ConsentCategory.LOCATION)) places.currentPlaceId else null
        val last = prefs.getString("last_place", null)
        if (place != last) {
            prefs.edit().putString("last_place", place)
                .apply { if (last != null) putString("left_place", last).putLong("left_at", ts) }.apply()
        }
        val left = prefs.getString("left_place", null)
            ?.takeIf { ts - prefs.getLong("left_at", 0) <= WideRules.LEAVE_WINDOW_MS }
        val slots = read("slots", emptyList(), slotsS)
        val states = Edition.states(context) +
            WideRules.classStates(slots, t.dayOfWeek.value, t.hour * 60 + t.minute)
        return WideNow(place, left, t.hour / settings.bucketHours,
            when (calendar.stateAt(ts)) { "busy" -> true; "free" -> false; else -> null }, states)
    }

    suspend fun evaluate(ts: Long = System.currentTimeMillis()) = lock.withLock {
        val now = present(ts)
        val pending = read("pending", emptyMap(), pendingS).toMutableMap()

        pending.values.filter { it.kind == ANNOUNCED && ts - it.since >= COUNTDOWN_MS }.forEach { execute(it.key, ts, pending, true) }
        pending.values.filter { it.kind == EXECUTED && ts > it.undoUntil }.forEach { pending.remove(it.key) }

        val episodes = prefs.getStringSet("episodes", emptySet()).orEmpty().toMutableSet()
        val done = read("done", emptyMap(), doneS)
        val rules = rules().filter { WideRules.phoneEvaluates(it.event) }
        for (rule in rules) {
            val holds = WideRules.holds(rule, now) && WideRules.needsMet(rule, done, ts)
            val was = rule.id in episodes
            if (holds && !was) {
                episodes += rule.id
                start(rule, ts, now, pending)
            } else if (!holds && was) {
                episodes -= rule.id
                pending[key(rule.id)]?.takeIf { it.kind in WAITING }?.let {
                    pending.remove(it.key)
                    cancelNotice(it.key)
                    log(rule.id, rule.action, it.level, "expired", it.metAt, ts, now.place)
                }
            }
        }
        episodes.retainAll(rules.map { it.id }.toSet())
        prefs.edit().putStringSet("episodes", episodes).apply()
        write("pending", pending, pendingS)
    }

    private suspend fun start(rule: WideRule, ts: Long, now: WideNow, pending: MutableMap<String, Pending>) {
        val level = rule.effectiveLevel
        if (rule.remote(session.deviceId)) {
            // The target device asks or announces; this phone only sends and waits.
            val id = UUID.randomUUID().toString()
            write("outbox", outbox() + Outgoing(id, rule.targetDeviceId!!, rule.action, rule.params, level.key, rule.id), outS)
            write("awaiting", awaiting() + Awaiting(id, rule.id, level.key, ts), awaitingS)
            log(rule.id, rule.action, level.key, if (level == Level.ALWAYS) "announced" else "asked", ts, ts, now.place)
            return
        }
        if (WideRules.isBuiltin(rule.action) && actuator.inEffect(TaskAction.entries.first { it.key == rule.action })) return
        offer(key(rule.id), rule.action, rule.params, level, rule.id, null, ts, pending)
        log(rule.id, rule.action, level.key, outcomeOfOffer(rule.action, level), ts, ts, now.place)
    }

    private fun outcomeOfOffer(action: String, level: Level) = when {
        level == Level.SUGGEST || action in Edition.tapActions -> "suggested"
        level == Level.ASK_FIRST -> "asked"
        else -> "announced"
    }

    /** Shows the task (or an incoming trigger) at its level. */
    private fun offer(key: String, action: String, params: JsonObject, level: Level, ruleId: String?,
                      triggerId: String?, ts: Long, pending: MutableMap<String, Pending>) {
        val label = WideLabels.of(action, params)
        val p = Pending(key, SUGGESTED, action, params, level.key, ruleId, triggerId, ts, ts)
        when {
            action in Edition.tapActions -> {
                // Opening a screen needs the user's tap on Android, at every level.
                notice(key, label, null, emptyList(), Edition.intentFor(context, action, params))
                pending[key] = p.copy(kind = TAP)
            }
            level == Level.SUGGEST -> {
                notice(key, label, null, listOf("Do it" to Response.ACCEPT, "Not now" to Response.REJECT))
                Chime.TAP.play(context)
                pending[key] = p
            }
            level == Level.ASK_FIRST -> {
                Chime.PROMPT.play(context)
                voice.speak("$label?")
                notice(key, "$label?", null, listOf("Yes" to Response.ACCEPT, "No" to Response.REJECT))
                pending[key] = p.copy(kind = ASKED)
            }
            else -> {
                Chime.PROMPT.play(context)
                voice.speak("$label in 30 seconds")
                notice(key, label, "In 30 seconds", listOf("Cancel" to Response.CANCEL), timeoutMs = COUNTDOWN_MS)
                pending[key] = p.copy(kind = ANNOUNCED)
                scope.launch {
                    delay(COUNTDOWN_MS)
                    lock.withLock {
                        val all = read("pending", emptyMap(), pendingS).toMutableMap()
                        if (all[key]?.kind == ANNOUNCED) {
                            execute(key, System.currentTimeMillis(), all, true)
                            write("pending", all, pendingS)
                        }
                    }
                }
            }
        }
    }

    private suspend fun execute(key: String, ts: Long, pending: MutableMap<String, Pending>, letRun: Boolean) {
        val p = pending[key] ?: return
        val builtin = TaskAction.entries.firstOrNull { it.key == p.action }
        val before = actuator.snapshot()
        val previous = if (builtin == null) Edition.snapshot(context, p.action) else null
        val result = when {
            builtin != null -> if (actuator.apply(builtin)) RunResult.DONE else RunResult.NO_PERMISSION
            p.action in Edition.silentActions -> Edition.run(context, p.action, p.params)
            else -> RunResult.UNSUPPORTED
        }
        if (result != RunResult.DONE) {
            pending.remove(key)
            notice(key, WideLabels.of(p.action, p.params), "Could not do it", emptyList())
            finish(p, "failed", ts, null)
            return
        }
        Chime.DONE.play(context)
        val undoable = builtin != null || previous != null
        pending[key] = p.copy(kind = EXECUTED, since = ts, prevFilter = before.first, prevRinger = before.second,
            previous = previous, undoUntil = if (undoable) ts + UNDO_MS else ts)
        if (undoable) notice(key, WideLabels.of(p.action, p.params), null, listOf("Undo" to Response.UNDO), timeoutMs = UNDO_MS)
        else cancelNotice(key)
        finish(p, "executed", ts, if (letRun) { a -> a.accept(ts) } else null)
    }

    /** A button on a wide notification ([key] starts with "w:"). */
    suspend fun respond(key: String, response: Response, ts: Long = System.currentTimeMillis()) = lock.withLock {
        val pending = read("pending", emptyMap(), pendingS).toMutableMap()
        val p = pending[key] ?: run { cancelNotice(key); return@withLock }
        when {
            response == Response.ACCEPT && p.kind in setOf(SUGGESTED, ASKED) -> {
                finish(p, "accepted", ts) { a -> a.accept(ts) }
                execute(key, ts, pending, false)
            }
            response == Response.REJECT && p.kind in setOf(SUGGESTED, ASKED) -> {
                pending.remove(key); cancelNotice(key)
                finish(p, "rejected", ts) { a -> a.reject() }
                Chime.SOFT.play(context)
            }
            response == Response.CANCEL && p.kind == ANNOUNCED -> {
                pending.remove(key); cancelNotice(key)
                finish(p, "cancelled", ts) { a -> a.cancelOrUndo(ts) }
                Chime.SOFT.play(context)
            }
            response == Response.UNDO && p.kind == EXECUTED && ts <= p.undoUntil -> {
                val builtin = TaskAction.entries.firstOrNull { it.key == p.action }
                if (builtin != null) actuator.restore(builtin, p.prevFilter, p.prevRinger)
                else p.previous?.let { Edition.restore(context, p.action, it) }
                pending.remove(key); cancelNotice(key)
                finish(p, "undone", ts) { a -> a.cancelOrUndo(ts) }
                Chime.SOFT.play(context)
            }
        }
        write("pending", pending, pendingS)
    }

    /**
     * Records how a task or incoming trigger ended: the log, the trigger's outcome for the device
     * that sent it, the task's earned autonomy, and "done" for tasks that wait on this one.
     */
    private suspend fun finish(p: Pending, outcome: String, ts: Long, ladder: ((Autonomy) -> Autonomy)?) {
        if (p.ruleId != null) {
            log(p.ruleId, p.action, p.level, outcome, p.metAt, ts, places.currentPlaceId)
            if (ladder != null) updateRule(p.ruleId, ladder)
            if (outcome == "executed") done(p.ruleId, ts)
        }
        if (p.triggerId != null && outcome in setOf("executed", "rejected", "cancelled", "failed", "expired", "undone")) {
            val o = if (outcome == "undone") "cancelled" else outcome
            write("closing", closing().filter { it.triggerId != p.triggerId } + Closing(p.triggerId, o), closingS)
        }
    }

    private fun updateRule(ruleId: String, ladder: (Autonomy) -> Autonomy) {
        val all = rules()
        val r = all.find { it.id == ruleId } ?: return
        write("rules", all.map { if (it.id == ruleId) r.with(ladder(r.autonomy)) else it }, rulesS)
        prefs.edit().putStringSet("dirty", dirtyRules() + ruleId).apply()
    }

    // ---------------------------------------------------------------------------------------
    // Triggers: incoming (inbox) and the outcome of those this phone sent
    // ---------------------------------------------------------------------------------------
    /** A trigger addressed to this phone, from another device or the web. */
    suspend fun incoming(triggerId: String, action: String, params: JsonObject, level: String, expiresAt: Long,
                         ts: Long = System.currentTimeMillis()) = lock.withLock {
        val key = "w:t:$triggerId"
        val pending = read("pending", emptyMap(), pendingS).toMutableMap()
        if (key in pending) return@withLock
        if (expiresAt < ts) {
            write("closing", closing() + Closing(triggerId, "expired"), closingS)
            return@withLock
        }
        val known = WideRules.isBuiltin(action) || action in Edition.silentActions || action in Edition.tapActions
        if (!known) {
            write("closing", closing() + Closing(triggerId, "failed"), closingS)
            return@withLock
        }
        // A trigger at "suggest" is shown as a question: someone chose to send it.
        val lvl = Level.entries.firstOrNull { it.key == level }?.takeIf { it != Level.SUGGEST } ?: Level.ASK_FIRST
        offer(key, action, params, lvl, null, triggerId, ts, pending)
        write("pending", pending, pendingS)
    }

    /** The device a trigger went to has answered. */
    suspend fun outcome(triggerId: String, outcome: String, ts: Long = System.currentTimeMillis()) = lock.withLock {
        val a = awaiting().find { it.triggerId == triggerId } ?: return@withLock
        write("awaiting", awaiting().filter { it.triggerId != triggerId }, awaitingS)
        val rule = rules().find { it.id == a.ruleId }
        log(a.ruleId, rule?.action ?: "", a.level, outcome, a.metAt, ts, null)
        when (outcome) {
            "executed" -> { updateRule(a.ruleId) { it.accept(ts) }; done(a.ruleId, ts) }
            "rejected" -> updateRule(a.ruleId) { it.reject() }
            "cancelled" -> updateRule(a.ruleId) { it.cancelOrUndo(ts) }
        }
    }

    // ---------------------------------------------------------------------------------------
    private suspend fun log(ruleId: String, action: String, level: String?, outcome: String, metAt: Long, ts: Long, place: String?) {
        learned.log(ActionLogRow(UUID.randomUUID().toString(), ruleId, action, level, outcome, metAt, ts, place, null, null))
    }

    private fun key(ruleId: String) = "w:r:$ruleId"

    private fun notice(key: String, title: String, text: String?, buttons: List<Pair<String, Response>>,
                       open: Intent? = null, timeoutMs: Long? = null) {
        val nm = context.getSystemService(NotificationManager::class.java)
        nm.createNotificationChannel(NotificationChannel(CHANNEL, "Tasks across devices", NotificationManager.IMPORTANCE_HIGH).apply { setSound(null, null) })
        val b = Notification.Builder(context, CHANNEL)
            .setSmallIcon(android.R.drawable.ic_popup_reminder)
            .setContentTitle(title)
            .setAutoCancel(true)
        text?.let { b.setContentText(it) }
        timeoutMs?.let { b.setTimeoutAfter(it) }
        open?.let {
            b.setContentIntent(PendingIntent.getActivity(context, key.hashCode(), it.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK),
                PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT))
        }
        for ((label, response) in buttons) {
            val intent = Intent(context, ActionReceiver::class.java)
                .putExtra(ActionReceiver.EXTRA_RULE, key)
                .putExtra(ActionReceiver.EXTRA_RESPONSE, response.name)
            val pi = PendingIntent.getBroadcast(context, (key + response.name).hashCode(), intent,
                PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT)
            b.addAction(Notification.Action.Builder(null as Icon?, label, pi).build())
        }
        nm.notify(key.hashCode(), b.build())
    }

    private fun cancelNotice(key: String) = context.getSystemService(NotificationManager::class.java).cancel(key.hashCode())

    fun reset() = prefs.edit().clear().apply()

    companion object {
        const val PREFIX = "w:"
        const val COUNTDOWN_MS = 30_000L
        const val UNDO_MS = 10 * 60_000L
        private const val CHANNEL = "wide"
        private const val SUGGESTED = "suggested"
        private const val ASKED = "asked"
        private const val ANNOUNCED = "announced"
        private const val EXECUTED = "executed"
        private const val TAP = "tap"
        private val WAITING = setOf(SUGGESTED, ASKED, ANNOUNCED, TAP)
    }
}

/** Plain names for actions, as spoken and shown. */
object WideLabels {
    fun of(action: String, params: JsonObject): String {
        val p = { k: String -> params[k]?.jsonPrimitive?.content }
        return when (action) {
            "dnd_on" -> "Do Not Disturb on"
            "dnd_off" -> "Do Not Disturb off"
            "ringer_silent" -> "Ringer silent"
            "ringer_vibrate" -> "Ringer on vibrate"
            "ringer_normal" -> "Ringer on"
            "brightness" -> "Brightness ${p("value") ?: ""}%".replace(" %", "")
            "app_launch" -> "Open ${p("app") ?: "app"}"
            "alarm_set" -> "Alarm for ${p("time") ?: ""}".trim()
            "timer_set" -> "Timer for ${p("minutes") ?: ""} minutes"
            "sms_schedule" -> "Send your message"
            "email_draft" -> "Write your email"
            "call_start" -> "Call"
            "media_pause" -> "Pause media"
            "media_play" -> "Play media"
            "pc_mute" -> "Mute the PC"
            "pc_unmute" -> "Unmute the PC"
            "pc_volume" -> "PC volume ${p("value") ?: ""}"
            "pc_lock" -> "Lock the PC"
            "pc_launch" -> "Open ${p("app") ?: "app"} on the PC"
            "pc_wifi_on" -> "PC Wi-Fi on"
            "pc_wifi_off" -> "PC Wi-Fi off"
            "pc_bluetooth_on" -> "PC Bluetooth on"
            "pc_bluetooth_off" -> "PC Bluetooth off"
            "pc_media_pause" -> "Pause on the PC"
            "pc_media_play" -> "Play on the PC"
            "pc_focus_assist_on" -> "PC notifications off"
            "pc_focus_assist_off" -> "PC notifications on"
            "pc_open_file" -> "Open ${p("file") ?: "a file"} on the PC"
            "pc_open_url" -> "Open a link on the PC"
            "whatsapp_send" -> "Send your WhatsApp message"
            "telegram_send" -> "Send your Telegram message"
            else -> action.replace('_', ' ')
        }
    }
}
