package com.routineaware.app.data

import java.time.Instant
import java.time.ZoneId
import java.util.UUID
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.json.buildJsonObject
import kotlinx.serialization.json.put

/**
 * The only way anything is written to the upload queue. It drops the event unless the
 * user has its category switched on, so no collector can record outside consent.
 */
class Recorder(
    private val consent: ConsentStore,
    private val dao: EventDao,
    /** Context only consented sources can give: place_id (location), calendar_state (calendar). */
    private val extraContext: (Long) -> Map<String, String?> = { emptyMap() },
) {

    suspend fun record(
        category: ConsentCategory,
        type: String,
        ts: Long,
        app: String? = null,
        payload: JsonObject = JsonObject(emptyMap()),
        id: String = UUID.randomUUID().toString(),
    ) {
        if (!consent.isEnabled(category)) return
        dao.insert(
            QueuedEvent(
                id = id,
                category = category.key,
                type = type,
                ts = ts,
                app = app,
                title = null,
                payload = payload.toString(),
                context = JsonObject(contextOf(ts) + extraContext(ts).mapValues { JsonPrimitive(it.value) }).toString(),
            )
        )
    }

    companion object {
        /** `events.context` as in DATA_MODEL.md section 7 (place joins with location). */
        fun contextOf(ts: Long, zone: ZoneId = ZoneId.systemDefault()): JsonObject {
            val t = Instant.ofEpochMilli(ts).atZone(zone)
            return buildJsonObject {
                put("weekday", t.dayOfWeek.value)
                put("hour", t.hour)
                put("month", t.monthValue)
                put("device_platform", "android")
            }
        }
    }
}
