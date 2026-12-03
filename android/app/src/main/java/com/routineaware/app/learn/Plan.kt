package com.routineaware.app.learn

import com.routineaware.app.calendar.CalendarEntry
import java.time.LocalDate
import java.time.ZoneId

/** One block of the day's plan. */
data class PlanItem(
    val start: Long,
    val end: Long,
    val label: String,
    /** "calendar" or "routine". */
    val source: String,
    /** The routine's id, for routine blocks. */
    val refId: String?,
    val confidence: Double?,
)

/**
 * The rule-based daily planner (FYP definition, "Daily plan"): calendar entries are placed first,
 * as they are certain; then routines for that weekday, ranked by confidence, each placed at its
 * usual start (hour and median minute) for its usual length, skipped where it would overlap
 * something already placed. Times come only from the calendar and from the data, never from a
 * language model. A routine the student rejected is left out.
 *
 * The same activity learned in consecutive hours (being at the library 9, 10 and 11) is one
 * block, running to the end of its last hour.
 */
fun buildPlan(
    date: LocalDate,
    entries: List<CalendarEntry>,
    routines: List<RoutineRow>,
    label: (String) -> String,
    zone: ZoneId = ZoneId.systemDefault(),
): List<PlanItem> {
    val dayStart = date.atStartOfDay(zone).toInstant().toEpochMilli()
    val dayEnd = date.plusDays(1).atStartOfDay(zone).toInstant().toEpochMilli()
    fun at(hour: Int, minute: Int) = date.atTime(hour, minute).atZone(zone).toInstant().toEpochMilli()

    val placed = entries
        .filter { !it.allDay && it.end > dayStart && it.begin < dayEnd }
        .map { PlanItem(it.begin, it.end, it.title.ifBlank { "—" }, "calendar", null, null) }
        .toMutableList()

    val todays = routines.filter {
        it.active && it.verdict != "rejected" && it.weekday == date.dayOfWeek.value
    }
    val candidates = todays.groupBy { it.activity }.flatMap { (activity, rows) ->
        runs(rows.sortedBy { it.hour }).map { run ->
            val first = run.first()
            val start = at(first.hour, first.medianMinute)
            val end = if (run.size > 1) {
                maxOf(start + MIN_BLOCK_MS, at(run.last().hour, 0) + HOUR_MS)
            } else {
                start + first.medianDurationMin.toLong().times(60_000).coerceIn(MIN_BLOCK_MS, MAX_BLOCK_MS)
            }
            PlanItem(start, minOf(end, dayEnd), label(activity), "routine", first.id, run.map { it.confidence }.average())
        }
    }

    for (c in candidates.sortedByDescending { it.confidence }) {
        if (placed.none { it.start < c.end && c.start < it.end }) placed += c
    }
    return placed.sortedBy { it.start }
}

/** Splits rows sorted by hour into runs of consecutive hours. */
private fun runs(rows: List<RoutineRow>): List<List<RoutineRow>> {
    val out = mutableListOf<MutableList<RoutineRow>>()
    for (r in rows) {
        val last = out.lastOrNull()
        if (last != null && last.last().hour + 1 == r.hour) last += r else out += mutableListOf(r)
    }
    return out
}

private const val HOUR_MS = 3_600_000L
private const val MIN_BLOCK_MS = 15 * 60_000L
private const val MAX_BLOCK_MS = 3 * HOUR_MS
