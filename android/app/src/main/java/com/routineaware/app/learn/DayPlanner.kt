package com.routineaware.app.learn

import android.app.Notification
import android.app.NotificationManager
import android.app.PendingIntent
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import com.routineaware.app.R
import com.routineaware.app.calendar.CalendarReader
import com.routineaware.app.location.PlaceDao
import com.routineaware.app.ui.MainActivity
import java.time.Instant
import java.time.LocalDate
import java.time.ZoneId
import java.time.format.DateTimeFormatter
import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.buildJsonObject
import kotlinx.serialization.json.put

/** Names for activities: an app's name, or the name the student gave a place. */
class Labels(private val context: Context, private val places: PlaceDao) {
    suspend fun snapshot(): (String) -> String {
        val placeNames = places.places().associate { it.id to it.label }
        val unnamed = context.getString(R.string.unnamed_place)
        return { activity ->
            when {
                activity.startsWith("app:") -> appName(activity.removePrefix("app:"))
                activity.startsWith("place:") -> placeNames[activity.removePrefix("place:")] ?: unnamed
                else -> activity
            }
        }
    }

    fun place(names: Map<String, String?>, id: String): String =
        names[id] ?: context.getString(R.string.unnamed_place)

    private fun appName(pkg: String): String = try {
        val pm = context.packageManager
        pm.getApplicationLabel(pm.getApplicationInfo(pkg, 0)).toString()
    } catch (e: PackageManager.NameNotFoundException) {
        pkg
    }
}

/**
 * Builds the day's plan when it is asked for, and fixes the morning's plan once a day: the
 * first plan made at or after 7:00 is shown as a notification and kept for upload, so plan
 * accuracy is measured against what the student saw that morning, not a plan rebuilt later.
 */
class DayPlanner(
    private val context: Context,
    private val learned: LearnedDao,
    private val calendar: CalendarReader,
    private val study: Study,
    private val labels: Labels,
    private val zone: ZoneId = ZoneId.systemDefault(),
) {
    private val prefs = context.getSharedPreferences("plan", Context.MODE_PRIVATE)

    suspend fun plan(date: LocalDate): List<PlanItem> {
        val from = date.atStartOfDay(zone).toInstant().toEpochMilli()
        val to = date.plusDays(1).atStartOfDay(zone).toInstant().toEpochMilli()
        return buildPlan(date, calendar.entries(from, to), learned.routines(), labels.snapshot(), zone)
    }

    suspend fun morningIfDue(userId: String?, now: Long = System.currentTimeMillis()) {
        val t = Instant.ofEpochMilli(now).atZone(zone)
        val date = t.toLocalDate()
        if (t.hour < MORNING_HOUR || !study.showsLearning(date)) return
        if (prefs.getString(KEY_FIXED_DATE, null) == date.toString()) return
        val items = plan(date)
        val row = buildJsonObject {
            put("plan_date", date.toString())
            put("items", JsonArray(items.map { it.toJson() }))
            study.day(date)?.let { put("study_day", it) }
            put("automation_on", study.automationOn(userId, date))
            put("generated_at", Instant.ofEpochMilli(now).toString())
        }
        prefs.edit()
            .putString(KEY_FIXED_DATE, date.toString())
            .putString(KEY_TO_UPLOAD, row.toString())
            .apply()
        if (items.isNotEmpty()) notifyMorning(items)
    }

    /** The morning plan waiting to upload, as a `plans` row without user_id. */
    fun pendingUpload(): String? = prefs.getString(KEY_TO_UPLOAD, null)

    fun uploaded(row: String) {
        if (prefs.getString(KEY_TO_UPLOAD, null) == row) prefs.edit().remove(KEY_TO_UPLOAD).apply()
    }

    fun reset() {
        prefs.edit().clear().apply()
    }

    private fun PlanItem.toJson() = buildJsonObject {
        put("start", Instant.ofEpochMilli(start).toString())
        put("end", Instant.ofEpochMilli(end).toString())
        put("label", label)
        put("source", source)
        put("routine_id", refId)
        put("confidence", confidence)
    }

    private fun notifyMorning(items: List<PlanItem>) {
        val time = DateTimeFormatter.ofPattern("HH:mm")
        val text = items.take(3).joinToString(" · ") {
            "${Instant.ofEpochMilli(it.start).atZone(zone).format(time)} ${it.label}"
        }
        val open = PendingIntent.getActivity(
            context, 3, Intent(context, MainActivity::class.java), PendingIntent.FLAG_IMMUTABLE,
        )
        val n = Notification.Builder(context, "suggestions")
            .setSmallIcon(android.R.drawable.ic_menu_today)
            .setContentTitle(context.getString(R.string.tab_today))
            .setContentText(text)
            .setStyle(Notification.BigTextStyle().bigText(text))
            .setContentIntent(open)
            .setAutoCancel(true)
            .build()
        context.getSystemService(NotificationManager::class.java).notify(ID_MORNING, n)
    }

    private companion object {
        const val MORNING_HOUR = 7
        const val ID_MORNING = 4
        const val KEY_FIXED_DATE = "fixed_date"
        const val KEY_TO_UPLOAD = "to_upload"
    }
}
