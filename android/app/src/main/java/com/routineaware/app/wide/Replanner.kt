package com.routineaware.app.wide

import android.app.Notification
import android.app.NotificationManager
import android.app.PendingIntent
import android.content.Context
import android.content.Intent
import com.routineaware.app.R
import com.routineaware.app.data.EventDao
import com.routineaware.app.learn.BlockState
import com.routineaware.app.learn.DayPlanner
import com.routineaware.app.learn.LearnedDao
import com.routineaware.app.learn.PlanItem
import com.routineaware.app.learn.ReplanItem
import com.routineaware.app.learn.readHistory
import com.routineaware.app.learn.replan
import com.routineaware.app.location.PlaceTracker
import com.routineaware.app.ui.Chime
import com.routineaware.app.ui.MainActivity
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock
import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.buildJsonObject
import kotlinx.serialization.json.put
import java.time.Instant
import java.time.LocalDate
import java.time.ZoneId
import java.time.format.DateTimeFormatter

/**
 * Keeps today's plan honest (full build only): every 5 minutes it compares the plan with what
 * the phone has seen today (app use, places) and replans late or skipped blocks ([replan]). Each
 * block that moves or is skipped is told once, by a quiet notification. The replanned day is
 * kept for the Today tab and uploaded beside the morning plan (`plans.replanned_items`), which
 * stays as it was for measuring plan accuracy.
 */
class Replanner(
    private val context: Context,
    private val planner: DayPlanner,
    private val learned: LearnedDao,
    private val events: EventDao,
    private val places: PlaceTracker,
    private val zone: ZoneId = ZoneId.systemDefault(),
) {
    private val prefs = context.getSharedPreferences("replan", Context.MODE_PRIVATE)
    private val lock = Mutex()
    @Volatile private var today: Pair<LocalDate, List<ReplanItem>>? = null

    suspend fun runIfDue(now: Long = System.currentTimeMillis()) = lock.withLock {
        if (now - prefs.getLong(KEY_LAST, 0) < EVERY_MS) return@withLock
        prefs.edit().putLong(KEY_LAST, now).apply()
        val date = Instant.ofEpochMilli(now).atZone(zone).toLocalDate()
        val dayStart = date.atStartOfDay(zone).toInstant().toEpochMilli()
        val dayEnd = date.plusDays(1).atStartOfDay(zone).toInstant().toEpochMilli()
        val plan = planner.plan(date)
        if (plan.isEmpty()) return@withLock

        val activity = learned.routines().associate { it.id to it.activity }
        val inputs = readHistory(events.since(dayStart - GRACE_MS), now, places.currentPlaceId)
        val here = places.currentPlaceId
        val started = { item: PlanItem ->
            val act = item.refId?.let { activity[it] }
            act != null && (
                inputs.occurrences.any { it.activity == act && it.end >= item.start - GRACE_MS && it.start <= now } ||
                    (act == "place:$here" && here != null)
                )
        }
        val result = replan(plan, now, dayEnd, started, GRACE_MS)
        today = date to result

        val told = prefs.getStringSet(KEY_TOLD + date, emptySet())!!
        val news = result.filter { (it.state == BlockState.MOVED || it.state == BlockState.SKIPPED) && "${it.key}|${it.state}" !in told }
        if (news.isNotEmpty()) {
            notify(news)
            prefs.edit().putStringSet(KEY_TOLD + date, told + news.map { "${it.key}|${it.state}" }).apply()
        }
        if (result.any { it.state == BlockState.MOVED || it.state == BlockState.SKIPPED }) {
            prefs.edit().putString(KEY_UPLOAD, buildJsonObject {
                put("plan_date", date.toString())
                put("replanned_items", JsonArray(result.map { r ->
                    buildJsonObject {
                        put("start", Instant.ofEpochMilli(r.item.start).toString())
                        put("end", Instant.ofEpochMilli(r.item.end).toString())
                        put("label", r.item.label)
                        put("source", r.item.source)
                        put("routine_id", r.item.refId)
                        put("state", r.state.name.lowercase())
                        put("planned_start", Instant.ofEpochMilli(r.plannedStart).toString())
                    }
                }))
                put("replanned_at", Instant.ofEpochMilli(now).toString())
            }.toString()).apply()
        }
    }

    /** Today's replanned blocks, or null before the first run today. */
    fun current(date: LocalDate): List<ReplanItem>? = today?.takeIf { it.first == date }?.second

    fun pendingUpload(): String? = prefs.getString(KEY_UPLOAD, null)

    fun uploaded(row: String) {
        if (prefs.getString(KEY_UPLOAD, null) == row) prefs.edit().remove(KEY_UPLOAD).apply()
    }

    fun reset() {
        today = null
        prefs.edit().clear().apply()
    }

    private fun notify(news: List<ReplanItem>) {
        val time = DateTimeFormatter.ofPattern("HH:mm")
        val text = news.joinToString(" · ") {
            if (it.state == BlockState.SKIPPED) context.getString(R.string.plan_skipped, it.item.label)
            else "${it.item.label} ${Instant.ofEpochMilli(it.item.start).atZone(zone).format(time)}"
        }
        val open = PendingIntent.getActivity(context, 5, Intent(context, MainActivity::class.java), PendingIntent.FLAG_IMMUTABLE)
        val n = Notification.Builder(context, "suggestions")
            .setSmallIcon(android.R.drawable.ic_menu_today)
            .setContentTitle(context.getString(R.string.plan_moved))
            .setContentText(text)
            .setStyle(Notification.BigTextStyle().bigText(text))
            .setContentIntent(open)
            .setAutoCancel(true)
            .build()
        context.getSystemService(NotificationManager::class.java).notify(ID, n)
        Chime.TAP.play(context)
    }

    private companion object {
        const val EVERY_MS = 5 * 60_000L
        const val GRACE_MS = 15 * 60_000L
        const val KEY_LAST = "last"
        const val KEY_TOLD = "told_"
        const val KEY_UPLOAD = "upload"
        const val ID = 6
    }
}
