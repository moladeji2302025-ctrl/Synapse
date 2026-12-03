package com.routineaware.app.calendar

import android.Manifest
import android.content.ContentUris
import android.content.Context
import android.content.pm.PackageManager
import android.provider.CalendarContract.Attendees
import android.provider.CalendarContract.Instances
import androidx.core.content.ContextCompat
import com.routineaware.app.data.ConsentCategory
import com.routineaware.app.data.ConsentStore
import com.routineaware.app.data.Recorder
import java.time.LocalDate
import java.time.ZoneId
import java.util.UUID
import kotlinx.serialization.json.buildJsonObject
import kotlinx.serialization.json.put

/** One occurrence of a calendar entry. */
data class CalendarEntry(
    val eventId: Long,
    val begin: Long,
    val end: Long,
    val allDay: Boolean,
    val title: String,
)

/**
 * Reads the phone's calendar store, which holds every calendar synced to the phone. Takes
 * only what a routine needs: when an entry starts and ends, and its title. Declined
 * invitations are left out. Read only while calendar consent is on and permission is granted.
 */
class CalendarReader(private val context: Context, private val consent: ConsentStore) {
    private val prefs = context.getSharedPreferences("calendar", Context.MODE_PRIVATE)

    fun hasAccess(): Boolean =
        ContextCompat.checkSelfPermission(context, Manifest.permission.READ_CALENDAR) ==
            PackageManager.PERMISSION_GRANTED

    private fun allowed() = consent.isEnabled(ConsentCategory.CALENDAR) && hasAccess()

    fun entries(from: Long, to: Long): List<CalendarEntry> {
        if (!allowed()) return emptyList()
        val uri = Instances.CONTENT_URI.buildUpon().also {
            ContentUris.appendId(it, from)
            ContentUris.appendId(it, to)
        }.build()
        val projection = arrayOf(
            Instances.EVENT_ID, Instances.BEGIN, Instances.END,
            Instances.ALL_DAY, Instances.TITLE, Instances.SELF_ATTENDEE_STATUS,
        )
        val out = mutableListOf<CalendarEntry>()
        context.contentResolver.query(uri, projection, null, null, "${Instances.BEGIN} asc")?.use { c ->
            while (c.moveToNext()) {
                if (c.getInt(5) == Attendees.ATTENDEE_STATUS_DECLINED) continue
                out += CalendarEntry(
                    eventId = c.getLong(0),
                    begin = c.getLong(1),
                    end = c.getLong(2),
                    allDay = c.getInt(3) == 1,
                    title = c.getString(4).orEmpty(),
                )
            }
        }
        return out
    }

    /** "busy" when a timed entry covers [ts], "free" otherwise; null when calendar is off. */
    fun stateAt(ts: Long): String? {
        if (!allowed()) return null
        return if (entries(ts, ts + 1).any { !it.allDay }) "busy" else "free"
    }

    /**
     * Records the entries from today to a week ahead, every [EVERY_MS]. An entry's id comes from
     * its event, times and title, so a re-read stores nothing new unless the entry changed.
     */
    suspend fun snapshotIfDue(recorder: Recorder, now: Long = System.currentTimeMillis()) {
        if (!allowed()) return
        if (now - prefs.getLong(KEY_LAST, 0L) < EVERY_MS) return
        val zone = ZoneId.systemDefault()
        val from = LocalDate.now(zone).atStartOfDay(zone).toInstant().toEpochMilli()
        for (e in entries(from, from + 8 * 86_400_000L)) {
            recorder.record(
                category = ConsentCategory.CALENDAR,
                type = "calendar",
                ts = e.begin,
                payload = buildJsonObject {
                    put("event_id", e.eventId)
                    put("begin", e.begin)
                    put("end", e.end)
                    put("all_day", e.allDay)
                    put("title", e.title)
                },
                id = UUID.nameUUIDFromBytes("cal|${e.eventId}|${e.begin}|${e.end}|${e.title}".toByteArray()).toString(),
            )
        }
        prefs.edit().putLong(KEY_LAST, now).apply()
    }

    fun reset() {
        prefs.edit().clear().apply()
    }

    private companion object {
        const val KEY_LAST = "last_snapshot"
        const val EVERY_MS = 6 * 3_600_000L
    }
}
