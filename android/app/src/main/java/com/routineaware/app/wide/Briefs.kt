package com.routineaware.app.wide

import android.app.Notification
import android.app.NotificationManager
import android.app.PendingIntent
import android.content.Context
import android.content.Intent
import com.routineaware.app.R
import com.routineaware.app.net.Session
import com.routineaware.app.net.SupabaseApi
import com.routineaware.app.ui.Chime
import com.routineaware.app.ui.MainActivity
import kotlinx.serialization.Serializable
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.contentOrNull
import kotlinx.serialization.json.jsonPrimitive
import java.time.LocalDate
import java.time.ZoneId

/** A morning brief or end-of-day report made by the server (`briefs`). */
@Serializable
data class Brief(val date: String, val kind: String, val content: String)

/**
 * The daily briefs on the phone (full build only): pulled with each sync, kept for the Today
 * tab (drawn with the day's terrain), and announced once each by a notification that opens the
 * app. The brief itself is written by the `brief` function in the user's chosen hour.
 */
class Briefs(private val context: Context, private val api: SupabaseApi, private val zone: ZoneId = ZoneId.systemDefault()) {
    private val prefs = context.getSharedPreferences("briefs", Context.MODE_PRIVATE)
    private val json = Json { ignoreUnknownKeys = true }

    suspend fun pull(session: Session) {
        val today = LocalDate.now(zone).toString()
        val rows = api.select(session, "briefs", "select=brief_date,kind,content&brief_date=eq.$today&order=created_at")
        val briefs = rows.mapNotNull { r ->
            val o = r as? JsonObject ?: return@mapNotNull null
            val kind = o["kind"]?.jsonPrimitive?.contentOrNull ?: return@mapNotNull null
            val content = o["content"]?.jsonPrimitive?.contentOrNull ?: return@mapNotNull null
            Brief(today, kind, content)
        }
        if (briefs.isEmpty()) return
        prefs.edit().putString(KEY_TODAY, json.encodeToString(kotlinx.serialization.builtins.ListSerializer(Brief.serializer()), briefs)).apply()
        val told = prefs.getStringSet(KEY_TOLD, emptySet())!!
        for (b in briefs) {
            val key = "${b.date}|${b.kind}"
            if (key in told) continue
            notify(b)
            prefs.edit().putStringSet(KEY_TOLD, (told + key).filter { it.startsWith(today) }.toSet()).apply()
        }
    }

    /** The evening report once it exists, otherwise the morning brief, for [date]. */
    fun latest(date: LocalDate): Brief? {
        val text = prefs.getString(KEY_TODAY, null) ?: return null
        val list = runCatching { json.decodeFromString(kotlinx.serialization.builtins.ListSerializer(Brief.serializer()), text) }
            .getOrNull().orEmpty().filter { it.date == date.toString() }
        return list.firstOrNull { it.kind == "evening" } ?: list.firstOrNull { it.kind == "morning" }
    }

    fun reset() = prefs.edit().clear().apply()

    private fun notify(b: Brief) {
        val open = PendingIntent.getActivity(context, 7, Intent(context, MainActivity::class.java), PendingIntent.FLAG_IMMUTABLE)
        val first = b.content.lineSequence().map { it.trim().trimStart('#', '*', '-', ' ') }.firstOrNull { it.isNotEmpty() } ?: return
        val n = Notification.Builder(context, "suggestions")
            .setSmallIcon(android.R.drawable.ic_menu_today)
            .setContentTitle(context.getString(if (b.kind == "morning") R.string.morning_brief else R.string.evening_brief))
            .setContentText(first)
            .setStyle(Notification.BigTextStyle().bigText(b.content.take(600)))
            .setContentIntent(open)
            .setAutoCancel(true)
            .build()
        context.getSystemService(NotificationManager::class.java).notify(if (b.kind == "morning") ID_MORNING else ID_EVENING, n)
        Chime.PROMPT.play(context)
    }

    private companion object {
        const val KEY_TODAY = "today"
        const val KEY_TOLD = "told"
        const val ID_MORNING = 8
        const val ID_EVENING = 9
    }
}
