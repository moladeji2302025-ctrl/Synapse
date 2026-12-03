package com.routineaware.app.sync

import com.routineaware.app.BuildConfig

import android.os.Build
import android.util.Log
import com.routineaware.app.Graph
import com.routineaware.app.data.ConsentCategory
import com.routineaware.app.data.QueuedEvent
import com.routineaware.app.net.ApiException
import com.routineaware.app.net.Session
import java.time.Instant
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.json.jsonObject
import kotlinx.serialization.json.buildJsonArray
import kotlinx.serialization.json.buildJsonObject
import kotlinx.serialization.json.put

/**
 * Pushes this phone's state to Supabase in a fixed order: a fresh token, the device row,
 * the consent switches, places, queued events oldest first, then what the phone learned and
 * did (routines, tasks, the action log) and the morning plan. Consent goes first so the
 * server's consent check sees the same switches the phone recorded under; tasks go before the
 * action log because a log row may only name a task the server already has.
 */
class Sync(private val g: Graph) {

    /** Returns the number of events uploaded. */
    suspend fun run(): Int = lock.withLock {
        val stored = g.session.current ?: return 0
        if (!g.api.configured) return 0
        val session = fresh(stored) ?: return 0
        ensureDevice(session)
        if (BuildConfig.FULL) g.wideSync.pullFirst(session)
        pushConsent(session)
        pushPlaces(session)

        var uploaded = 0
        while (true) {
            val batch = g.db.events().oldest(BATCH)
            if (batch.isEmpty()) break
            uploaded += try {
                send(session, batch)
                g.db.events().markUploaded(batch.map { it.id })
                batch.size
            } catch (e: ApiException) {
                if (!e.isPermanent) throw e
                oneByOne(session, batch)
            }
        }
        pushLearned(session)
        pushPlan(session)
        if (BuildConfig.FULL) pushReplan(session)
        if (BuildConfig.FULL) g.wideSync.pullAfter(session)
        g.session.markUploaded(System.currentTimeMillis())
        uploaded
    }

    /** The signed-in session with a token good for at least another minute, or null. */
    suspend fun freshSession(): Session? {
        val stored = g.session.current ?: return null
        if (!g.api.configured) return null
        return fresh(stored)
    }

    private suspend fun fresh(session: Session): Session? {
        if (session.expiresAt - System.currentTimeMillis() > 60_000) return session
        return try {
            g.api.refresh(session.refreshToken).also { g.session.save(it) }
        } catch (e: ApiException) {
            if (!e.isPermanent) throw e
            // The refresh token was revoked or expired: the user signs in again.
            // The queue stays, and is cleared only if a different user signs in.
            g.session.save(null)
            null
        }
    }

    private suspend fun ensureDevice(session: Session) {
        if (g.session.deviceRegisteredFor == session.userId) return
        val row = buildJsonObject {
            put("id", g.session.deviceId)
            put("user_id", session.userId)
            put("platform", "android")
            put("name", Build.MODEL ?: "")
        }
        g.api.upsert(session, "devices", "id", JsonArray(listOf(row)), ignoreDuplicates = true)
        g.session.deviceRegisteredFor = session.userId
    }

    private suspend fun pushConsent(session: Session) {
        val rows = buildJsonArray {
            ConsentCategory.available.forEach { c ->
                add(buildJsonObject {
                    put("user_id", session.userId)
                    put("category", c.key)
                    put("enabled", g.consent.isEnabled(c))
                })
            }
        }
        g.api.upsert(session, "consent_settings", "user_id,category", rows, ignoreDuplicates = false)
    }

    /** Places go before events so a place event never names a place the server has not seen. */
    private suspend fun pushPlaces(session: Session) {
        if (!g.consent.isEnabled(ConsentCategory.LOCATION)) return
        val pending = g.db.places().notUploaded()
        if (pending.isEmpty()) return
        val rows = JsonArray(pending.map { p ->
            buildJsonObject {
                put("id", p.id)
                put("user_id", session.userId)
                put("label", p.label)
                put("lat", p.lat)
                put("lon", p.lon)
                put("radius_m", p.radiusM)
            }
        })
        g.api.upsert(session, "places", "id", rows, ignoreDuplicates = false)
        pending.forEach { g.db.places().markUploaded(it.id, it.updatedAt) }
    }

    private suspend fun pushLearned(session: Session) {
        val dao = g.db.learned()
        val routines = dao.routinesToUpload()
        if (routines.isNotEmpty()) {
            g.api.upsert(session, "routines", "id", JsonArray(routines.map { r ->
                buildJsonObject {
                    put("id", r.id)
                    put("user_id", session.userId)
                    put("activity", r.activity)
                    put("weekday", r.weekday)
                    put("hour", r.hour)
                    put("place_id", r.placeId)
                    put("support", r.support)
                    put("confidence", r.confidence)
                    put("count", r.count)
                    put("median_minute", r.medianMinute)
                    put("median_duration_min", r.medianDurationMin.coerceAtLeast(1))
                    put("active", r.active)
                    put("verdict", r.verdict)
                    put("updated_at", iso(r.updatedAt))
                }
            }), ignoreDuplicates = false)
            routines.forEach { dao.routineUploaded(it.id, it.updatedAt) }
        }

        val tasks = dao.tasksToUpload()
        if (tasks.isNotEmpty()) {
            g.api.upsert(session, "task_rules", "id", JsonArray(tasks.map { t ->
                buildJsonObject {
                    put("id", t.id)
                    put("user_id", session.userId)
                    put("action", t.action)
                    put("place_id", t.placeId)
                    put("bucket", t.bucket)
                    put("calendar_busy", t.calendarBusy)
                    put("source", t.source)
                    put("support", t.support)
                    put("confidence", t.confidence)
                    put("count", t.count)
                    put("level", t.level)
                    put("max_level", t.maxLevel)
                    put("accepted", t.accepted)
                    put("rejected", t.rejected)
                    put("observed", t.observed)
                    put("locked_until", if (t.lockedUntil > 0) iso(t.lockedUntil) else null)
                    put("active", t.active)
                    put("verdict", t.verdict)
                    put("updated_at", iso(t.updatedAt))
                }
            }), ignoreDuplicates = false)
            tasks.forEach { dao.taskUploaded(it.id, it.updatedAt) }
        }

        while (true) {
            val log = dao.logToUpload()
            if (log.isEmpty()) break
            g.api.upsert(session, "action_log", "id", JsonArray(log.map { l ->
                buildJsonObject {
                    put("id", l.id)
                    put("user_id", session.userId)
                    put("rule_id", l.ruleId)
                    put("device_id", g.session.deviceId)
                    put("action", l.action)
                    put("level", l.level)
                    put("outcome", l.outcome)
                    put("condition_met_at", l.conditionMetAt?.let(::iso))
                    put("at", iso(l.at))
                    put("place_id", l.placeId)
                    put("study_day", l.studyDay)
                    put("automation_on", l.automationOn)
                }
            }), ignoreDuplicates = true)
            dao.logUploaded(log.map { it.id })
        }
    }

    /** The morning plan, once per day, as the student saw it. */
    private suspend fun pushPlan(session: Session) {
        val pending = g.planner.pendingUpload() ?: return
        val fields = Json.parseToJsonElement(pending).jsonObject
        val row = JsonObject(fields + ("user_id" to JsonPrimitive(session.userId)))
        g.api.upsert(session, "plans", "user_id,plan_date", JsonArray(listOf(row)), ignoreDuplicates = false)
        g.planner.uploaded(pending)
    }

    /** The replanned day (full build), merged into the same plans row; the morning plan is untouched. */
    private suspend fun pushReplan(session: Session) {
        val pending = g.replanner.pendingUpload() ?: return
        val fields = Json.parseToJsonElement(pending).jsonObject
        val row = JsonObject(fields + ("user_id" to JsonPrimitive(session.userId)))
        g.api.upsert(session, "plans", "user_id,plan_date", JsonArray(listOf(row)), ignoreDuplicates = false)
        g.replanner.uploaded(pending)
    }

    private fun iso(ms: Long) = Instant.ofEpochMilli(ms).toString()

    private suspend fun send(session: Session, batch: List<QueuedEvent>) {
        val rows = JsonArray(batch.map { row(session, it) })
        g.api.upsert(session, "events", "user_id,client_event_id", rows, ignoreDuplicates = true)
    }

    /**
     * A batch the server refused outright: send each event alone so one bad row cannot block
     * the queue. Events refused on their own (for example recorded under a category switched
     * off since) are dropped and logged by count only.
     */
    private suspend fun oneByOne(session: Session, batch: List<QueuedEvent>): Int {
        var sent = 0
        var dropped = 0
        for (event in batch) {
            try {
                send(session, listOf(event))
                sent++
                g.db.events().markUploaded(listOf(event.id))
            } catch (e: ApiException) {
                if (!e.isPermanent) throw e
                dropped++
                g.db.events().delete(listOf(event.id))
            }
        }
        if (dropped > 0) Log.w(TAG, "Server refused $dropped queued event(s); removed from queue")
        return sent
    }

    private fun row(session: Session, e: QueuedEvent): JsonObject = buildJsonObject {
        put("client_event_id", e.id)
        put("user_id", session.userId)
        put("device_id", g.session.deviceId)
        put("category", e.category)
        put("type", e.type)
        put("ts", Instant.ofEpochMilli(e.ts).toString())
        put("app", e.app)
        put("title", e.title)
        put("payload", Json.parseToJsonElement(e.payload))
        put("context", Json.parseToJsonElement(e.context))
    }

    private companion object {
        const val TAG = "Sync"
        const val BATCH = 200
        val lock = Mutex()
    }
}
