package com.routineaware.app.learn

import java.time.DayOfWeek
import java.time.LocalDate

/** A learned routine: on [weekday], during [hour], [activity] usually happens (at [placeId]). */
data class Routine(
    val activity: String,
    val weekday: DayOfWeek,
    val hour: Int,
    /** Null when the routine holds wherever the student is. */
    val placeId: String?,
    val support: Double,
    val confidence: Double,
    val count: Int,
    /** Median minute within the hour when it starts, for placing it in the plan. */
    val medianMinute: Int,
    /** Median length in minutes of the stretch that starts it, for sizing it in the plan. */
    val medianDurationMin: Int,
)

/**
 * Periodic routine mining over slots of weekday x hour x place, with recency weighting.
 *
 * Each observed day is one transaction for its weekday, weighted by [LearnSettings.weight].
 * For an activity A and a slot s = (weekday w, hour h, place p):
 *  - count      = days on which A happened in hour h of weekday w, at p;
 *  - support    = weighted days with A in s / weighted observed days of weekday w
 *                 ("A happens at 9 on most Mondays");
 *  - confidence = weighted days with A in s / weighted days on which context (w, h, p) held
 *                 ("when the student is at the library at 9 on a Monday, A happens").
 * p may be "any place". A slot is a routine when count >= 3, support >= 0.67 and
 * confidence >= 0.6. For each (A, w, h) the passing slot with the highest confidence is kept,
 * a named place winning a tie, so a routine names its place when the place matters.
 */
fun mineRoutines(
    occurrences: List<Occurrence>,
    stays: List<Stay>,
    observedDays: Set<LocalDate>,
    today: LocalDate,
    s: LearnSettings = LearnSettings(),
): List<Routine> {
    val zone = s.zone

    // The place that holds each (day, hour): the one with the most time there, if enough.
    val placeTime = HashMap<Pair<LocalDate, Int>, HashMap<String, Long>>()
    for (stay in stays) forEachHour(stay.start, stay.end, s) { day, hour, ms, _ ->
        placeTime.getOrPut(day to hour) { HashMap() }.merge(stay.placeId, ms, Long::plus)
    }
    fun placeAt(day: LocalDate, hour: Int): String? =
        placeTime[day to hour]?.filterValues { it >= s.minPresenceMs }?.maxByOrNull { it.value }?.key

    // Weighted observed days per weekday, and weighted days on which each context held.
    val observedW = HashMap<DayOfWeek, Double>()
    val contextW = HashMap<SlotKey, Double>()
    for (day in observedDays) {
        val w = s.weight(day, today)
        observedW.merge(day.dayOfWeek, w, Double::plus)
        for (hour in 0..23) {
            contextW.merge(SlotKey(day.dayOfWeek, hour, ANY), w, Double::plus)
            placeAt(day, hour)?.let { contextW.merge(SlotKey(day.dayOfWeek, hour, it), w, Double::plus) }
        }
    }

    // First minute of each activity in each (day, hour), once per day, with that stretch's length.
    val first = HashMap<Triple<String, LocalDate, Int>, Pair<Int, Long>>()
    for (o in occurrences) {
        if (o.activity.startsWith("app:") && o.end - o.start < s.minAppSessionMs) continue
        forEachHour(o.start, o.end, s) { day, hour, _, minute ->
            if (day in observedDays) {
                first.merge(Triple(o.activity, day, hour), minute to (o.end - o.start)) { a, b ->
                    if (b.first < a.first) b else a
                }
            }
        }
    }

    val hitW = HashMap<Pair<String, SlotKey>, Double>()
    val hitCount = HashMap<Pair<String, SlotKey>, Int>()
    val minutes = HashMap<Pair<String, SlotKey>, MutableList<Int>>()
    val durations = HashMap<Pair<String, SlotKey>, MutableList<Long>>()
    for ((key, startAndLength) in first) {
        val (minute, length) = startAndLength
        val (activity, day, hour) = key
        val w = s.weight(day, today)
        val slots = buildList {
            add(SlotKey(day.dayOfWeek, hour, ANY))
            // A place activity is its own place; conditioning on it would be circular.
            if (!activity.startsWith("place:")) placeAt(day, hour)?.let { add(SlotKey(day.dayOfWeek, hour, it)) }
        }
        for (slot in slots) {
            val k = activity to slot
            hitW.merge(k, w, Double::plus)
            hitCount.merge(k, 1, Int::plus)
            minutes.getOrPut(k) { mutableListOf() } += minute
            durations.getOrPut(k) { mutableListOf() } += length
        }
    }

    return hitW.mapNotNull { (k, weighted) ->
        val (activity, slot) = k
        val count = hitCount.getValue(k)
        val support = weighted / (observedW[slot.weekday] ?: return@mapNotNull null)
        val confidence = (weighted / (contextW[slot] ?: return@mapNotNull null)).coerceAtMost(1.0)
        if (count < s.minCount || support < s.minSupport || confidence < s.minConfidence) return@mapNotNull null
        Routine(
            activity = activity,
            weekday = slot.weekday,
            hour = slot.hour,
            placeId = slot.place.takeUnless { it == ANY },
            support = support,
            confidence = confidence,
            count = count,
            medianMinute = minutes.getValue(k).sorted().let { it[it.size / 2] },
            medianDurationMin = durations.getValue(k).sorted().let { (it[it.size / 2] / 60_000).toInt() },
        )
    }
        .groupBy { Triple(it.activity, it.weekday, it.hour) }
        .map { (_, candidates) ->
            candidates.maxWith(compareBy<Routine> { it.confidence }.thenBy { it.placeId != null })
        }
        .sortedWith(compareBy({ it.weekday }, { it.hour }, { it.activity }))
}

private const val ANY = "*"

private data class SlotKey(val weekday: DayOfWeek, val hour: Int, val place: String)

/**
 * Calls [block] for every clock hour that [start, end) touches, with the time spent in that
 * hour and the minute the stretch began within it (0 when it began in an earlier hour).
 */
private inline fun forEachHour(
    start: Long,
    end: Long,
    s: LearnSettings,
    block: (day: LocalDate, hour: Int, ms: Long, minute: Int) -> Unit,
) {
    if (end <= start) return
    var t = java.time.Instant.ofEpochMilli(start).atZone(s.zone)
    var first = true
    while (t.toInstant().toEpochMilli() < end) {
        val hourStart = t.withMinute(0).withSecond(0).withNano(0)
        val hourEnd = hourStart.plusHours(1)
        val ms = overlap(start, end, hourStart.toInstant().toEpochMilli(), hourEnd.toInstant().toEpochMilli())
        block(hourStart.toLocalDate(), hourStart.hour, ms, if (first) t.minute else 0)
        first = false
        t = hourEnd
    }
}
