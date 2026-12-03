package com.routineaware.app.learn

import com.routineaware.app.data.QueuedEvent
import java.time.LocalDate
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.booleanOrNull
import kotlinx.serialization.json.contentOrNull
import kotlinx.serialization.json.jsonObject
import kotlinx.serialization.json.jsonPrimitive
import kotlinx.serialization.json.longOrNull

/** The miners' inputs, read from the events kept on the phone. */
data class LearnInputs(
    val occurrences: List<Occurrence>,
    val stays: List<Stay>,
    val busy: List<BusySpan>,
    val actions: List<ActionEvent>,
    val observedDays: Set<LocalDate>,
)

/**
 * Turns stored events into the miners' inputs:
 *  - app_use sessions become `app:<package>` occurrences;
 *  - entered/left place events become stays (and `place:<id>` occurrences); a stay still open
 *    is closed at [now] if the phone is still there, otherwise it is dropped; no stay is taken
 *    as longer than [maxStayMs], which guards against a missed "left";
 *  - calendar snapshots become busy spans (timed entries only, one per entry occurrence);
 *  - interruption changes become actions, except those the app made itself.
 * Any day with at least one event is an observed day.
 */
fun readHistory(
    events: List<QueuedEvent>,
    now: Long,
    currentPlaceId: String?,
    s: LearnSettings = LearnSettings(),
    maxStayMs: Long = 14 * 3_600_000L,
): LearnInputs {
    val occurrences = mutableListOf<Occurrence>()
    val stays = mutableListOf<Stay>()
    val busy = LinkedHashMap<Pair<Long, Long>, BusySpan>()
    val actions = mutableListOf<ActionEvent>()
    val days = HashSet<LocalDate>()

    var openPlace: String? = null
    var openSince = 0L
    fun closeStay(end: Long) {
        val p = openPlace ?: return
        if (end > openSince) stays += Stay(p, openSince, minOf(end, openSince + maxStayMs))
        openPlace = null
    }

    for (e in events.sortedBy { it.ts }) {
        days += s.date(e.ts)
        val payload = parse(e.payload)
        val context = parse(e.context)
        when (e.type) {
            "app_use" -> {
                val start = payload.long("started") ?: e.ts
                val end = payload.long("ended") ?: continue
                occurrences += Occurrence("app:${e.app ?: payload.str("package") ?: continue}", start, end)
            }
            "place" -> {
                val place = payload.str("place_id") ?: continue
                when (payload.str("change")) {
                    "entered" -> {
                        closeStay(e.ts)
                        openPlace = place
                        openSince = e.ts
                    }
                    "left" -> if (openPlace == place) closeStay(e.ts)
                }
            }
            "calendar" -> {
                if (payload["all_day"]?.jsonPrimitive?.booleanOrNull == true) continue
                val begin = payload.long("begin") ?: continue
                val end = payload.long("end") ?: continue
                val id = payload.long("event_id") ?: 0L
                busy[id to begin] = BusySpan(begin, end)        // a later snapshot replaces an earlier
            }
            "interruption" -> {
                if (payload.str("by") == "app") continue
                val action = TaskAction.from(
                    payload.str("previous_filter"), payload.str("filter") ?: continue,
                    payload.str("previous_ringer"), payload.str("ringer") ?: continue,
                ) ?: continue
                val busyNow = when (context.str("calendar_state")) {
                    "busy" -> true
                    "free" -> false
                    else -> null
                }
                actions += ActionEvent(action, e.ts, context.str("place_id"), busyNow)
            }
        }
    }
    if (openPlace != null && openPlace == currentPlaceId) closeStay(now)

    occurrences += stays.map { Occurrence("place:${it.placeId}", it.start, it.end) }
    return LearnInputs(occurrences, stays, busy.values.toList(), actions, days)
}

private fun parse(text: String): JsonObject =
    runCatching { Json.parseToJsonElement(text).jsonObject }.getOrDefault(JsonObject(emptyMap()))

private fun JsonObject.str(key: String): String? = this[key]?.jsonPrimitive?.contentOrNull
private fun JsonObject.long(key: String): Long? = this[key]?.jsonPrimitive?.longOrNull
