package com.routineaware.app.net

import android.content.Context
import android.content.Intent
import androidx.core.content.FileProvider
import com.routineaware.app.BuildConfig
import com.routineaware.app.data.AppDatabase
import java.io.File
import java.time.Instant
import java.time.LocalDate
import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.buildJsonArray
import kotlinx.serialization.json.buildJsonObject
import kotlinx.serialization.json.put

/**
 * The student's right to a copy of their data: every server table they own (read through
 * row-level security with their own token), plus what only the phone holds (raw location
 * readings and events not yet uploaded), in one JSON file they can save or send.
 */
class Exporter(private val context: Context, private val api: SupabaseApi, private val db: AppDatabase) {

    suspend fun export(session: Session): File {
        val server = buildJsonObject {
            for (table in TABLES) put(table, JsonArray(api.selectAll(session, table)))
        }
        val readings = db.places().readingsSince(0, Float.MAX_VALUE)
        val unsent = db.events().oldest(Int.MAX_VALUE)
        val phone = buildJsonObject {
            put("location_readings", buildJsonArray {
                readings.forEach { r ->
                    add(buildJsonObject {
                        put("ts", Instant.ofEpochMilli(r.ts).toString())
                        put("lat", r.lat)
                        put("lon", r.lon)
                        put("accuracy_m", r.accuracy)
                    })
                }
            })
            put("unsent_events", buildJsonArray {
                unsent.forEach { e ->
                    add(buildJsonObject {
                        put("id", e.id)
                        put("category", e.category)
                        put("type", e.type)
                        put("ts", Instant.ofEpochMilli(e.ts).toString())
                        put("app", e.app)
                        put("payload", e.payload)
                        put("context", e.context)
                    })
                }
            })
        }
        val all = buildJsonObject {
            put("exported_at", Instant.now().toString())
            put("user_id", session.userId)
            put("server", server)
            put("phone", phone)
        }
        val dir = File(context.cacheDir, "export").apply { mkdirs() }
        return File(dir, "my-data-${LocalDate.now()}.json").apply { writeText(all.toString()) }
    }

    fun share(file: File) {
        val uri = FileProvider.getUriForFile(context, "${context.packageName}.files", file)
        val send = Intent(Intent.ACTION_SEND)
            .setType("application/json")
            .putExtra(Intent.EXTRA_STREAM, uri)
            .addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION)
        context.startActivity(Intent.createChooser(send, null).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK))
    }

    private companion object {
        val TABLES = listOf(
            "devices", "consent_settings", "consent_audit", "events", "places",
            "routines", "task_rules", "action_log", "plans",
        ) + if (BuildConfig.FULL) listOf(
            // The full product's tables (migrations 0005 to 0007); the FYP backend has none of them.
            "device_triggers", "rule_dependencies", "documents", "timetable_entries", "connector_accounts",
            "calendar_events", "guide_messages", "briefs", "user_settings", "rule_level_history",
            "export_jobs", "embeddings", "profiles",
        ) else emptyList()
    }
}
