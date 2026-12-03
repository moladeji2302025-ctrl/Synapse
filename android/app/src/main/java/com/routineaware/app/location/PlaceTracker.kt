    package com.routineaware.app.location

import android.content.Context
import com.routineaware.app.data.ConsentCategory
import com.routineaware.app.data.ConsentStore
import com.routineaware.app.data.Recorder
import java.util.UUID
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock
import kotlinx.serialization.json.buildJsonObject
import kotlinx.serialization.json.put

/**
 * Turns location readings into named places and place visits.
 *
 * Readings are kept on the phone for [KEEP_DAYS] days. Every [CLUSTER_EVERY_MS] the last
 * [CLUSTER_DAYS] days are clustered into places. Each reading is checked against the known
 * places, and entering or leaving one is recorded as a `place` event; that is the only form in
 * which location reaches the server, besides the places themselves.
 */
class PlaceTracker(
    context: Context,
    private val consent: ConsentStore,
    private val dao: PlaceDao,
    private val recorder: Recorder,
) {
    private val prefs = context.getSharedPreferences("places", Context.MODE_PRIVATE)
    private val lock = Mutex()

    /** The place the phone is at now, or null. */
    val currentPlaceId: String? get() = prefs.getString(KEY_CURRENT, null)

    suspend fun onReading(ts: Long, lat: Double, lon: Double, accuracy: Float) = lock.withLock {
        if (!consent.isEnabled(ConsentCategory.LOCATION)) return@withLock
        if (accuracy > MAX_ACCURACY_M) return@withLock
        dao.insertReading(LocationReading(ts, lat, lon, accuracy))

        val places = dao.places()
        val current = currentPlaceId?.let { id -> places.find { it.id == id } }
        // Hysteresis: stay "at" a place until clearly outside it, so edge readings do not flap.
        if (current != null && distanceM(lat, lon, current.lat, current.lon) <= current.radiusM + LEAVE_MARGIN_M) {
            return@withLock
        }
        val next = places
            .filter { distanceM(lat, lon, it.lat, it.lon) <= it.radiusM }
            .minByOrNull { distanceM(lat, lon, it.lat, it.lon) }
        if (next?.id == current?.id) return@withLock

        if (current != null) {
            prefs.edit().remove(KEY_CURRENT).apply()
            recordVisit(current.id, "left", ts)
        }
        if (next != null) {
            prefs.edit().putString(KEY_CURRENT, next.id).apply()
            recordVisit(next.id, "entered", ts)
        }
    }

    private suspend fun recordVisit(placeId: String, change: String, ts: Long) {
        recorder.record(
            category = ConsentCategory.LOCATION,
            type = "place",
            ts = ts,
            payload = buildJsonObject {
                put("place_id", placeId)
                put("change", change)
            },
        )
    }

    suspend fun reclusterIfDue(now: Long = System.currentTimeMillis()) = lock.withLock {
        if (!consent.isEnabled(ConsentCategory.LOCATION)) return@withLock
        if (now - prefs.getLong(KEY_LAST_CLUSTER, 0L) < CLUSTER_EVERY_MS) return@withLock
        val readings = dao.readingsSince(now - CLUSTER_DAYS * DAY_MS, MAX_ACCURACY_M)
        val clusters = dbscan(readings.map { GeoPoint(it.lat, it.lon) })
        val changed = matchPlaces(dao.places(), clusters, now) { UUID.randomUUID().toString() }
        if (changed.isNotEmpty()) dao.upsert(changed)
        dao.deleteReadingsBefore(now - KEEP_DAYS * DAY_MS)
        prefs.edit().putLong(KEY_LAST_CLUSTER, now).apply()
    }

    suspend fun rename(placeId: String, label: String) {
        dao.rename(placeId, label.trim().ifEmpty { null }, System.currentTimeMillis())
    }

    /** Location switched off: raw readings go at once; named places stay until sign-out. */
    suspend fun stop() = lock.withLock {
        dao.deleteAllReadings()
        prefs.edit().clear().apply()
    }

    suspend fun wipe() {
        stop()
        dao.deleteAllPlaces()
    }

    private companion object {
        const val KEY_CURRENT = "current"
        const val KEY_LAST_CLUSTER = "last_cluster"
        const val MAX_ACCURACY_M = 100f
        const val LEAVE_MARGIN_M = 50.0
        const val DAY_MS = 86_400_000L
        const val CLUSTER_DAYS = 28L
        const val KEEP_DAYS = 56L
        const val CLUSTER_EVERY_MS = 6 * 3_600_000L
    }
}
