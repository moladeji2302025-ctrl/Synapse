package com.routineaware.app.learn

import java.time.Instant
import java.time.ZoneId
import java.time.format.DateTimeFormatter
import java.time.format.TextStyle
import java.util.Locale

/** What a cue is about; the order here is the order they are shown in. */
enum class CueKind { NOW, NEXT, GAP, DUE, LONG_STRETCH, ASK, TOMORROW }

/**
 * One thing the companion has to say about the shape of the day or about the user's routines: a
 * short fact, never a sentence of advice or a question to chat about. [routineId] is set for ASK,
 * the routine the user is asked to keep or drop.
 */
data class Cue(val kind: CueKind, val title: String, val detail: String? = null, val routineId: String? = null)

/**
 * The companion's reading of the day (full product). Rule-based, from the plan, the replanned day
 * and the learned routines only, so it works offline and never invents a time or an event:
 *
 *  - NOW and NEXT: the block under way and the one after it, with the minutes left or to wait;
 *  - GAP: free time of [MIN_GAP_MIN] minutes or more, and a learned routine of the day that is not in
 *    the plan and fits it;
 *  - DUE: a learned routine of the day that is not in the plan but whose usual time is now;
 *  - LONG_STRETCH: [LONG_STRETCH_MIN] minutes or more of blocks back to back without a break;
 *  - ASK: a strong routine ([ASK_CONFIDENCE], seen [ASK_COUNT] times) the user has not yet confirmed or
 *    dropped, so what the app learns stays the user's call;
 *  - TOMORROW: in the evening, when tomorrow starts.
 *
 * Skipped blocks and rejected routines are left out. At most [MAX_CUES] cues come back.
 */
fun coach(
    now: Long,
    zone: ZoneId,
    today: List<ReplanItem>,
    tomorrow: List<PlanItem>,
    routines: List<RoutineRow>,
    label: (String) -> String,
): List<Cue> {
    val clock = DateTimeFormatter.ofPattern("HH:mm")
    fun hm(ms: Long) = Instant.ofEpochMilli(ms).atZone(zone).format(clock)
    val date = Instant.ofEpochMilli(now).atZone(zone).toLocalDate()
    val live = today.filter { it.state != BlockState.SKIPPED }.map { it.item }.sortedBy { it.start }
    val current = live.firstOrNull { it.start <= now && now < it.end }
    val next = live.firstOrNull { it.start > now }
    val out = mutableListOf<Cue>()

    if (current != null) out += Cue(CueKind.NOW, current.label, "until ${hm(current.end)} · ${span((current.end - now) / MIN_MS)} left")
    if (next != null) out += Cue(CueKind.NEXT, next.label, "${hm(next.start)} · in ${span((next.start - now) / MIN_MS)}")

    // Routines of today that the plan does not already hold (it skipped them for overlapping something).
    val inPlan = live.mapNotNull { it.refId }.toSet()
    val spare = routines.filter { it.active && it.verdict != "rejected" && it.weekday == date.dayOfWeek.value && it.id !in inPlan }
        .groupBy { it.activity }.map { (_, rows) -> rows.maxBy { it.confidence } }
        .sortedByDescending { it.confidence }

    // The free time that matters: from now (or the end of the current block) up to the next block.
    val freeFrom = current?.end ?: now
    if (next != null && (next.start - freeFrom) / MIN_MS >= MIN_GAP_MIN) {
        val minutes = (next.start - freeFrom) / MIN_MS
        val fits = spare.firstOrNull { it.medianDurationMin <= minutes }
        out += Cue(
            CueKind.GAP, "${span(minutes)} free",
            listOfNotNull(if (current != null) "${hm(freeFrom)}–${hm(next.start)}" else "before ${next.label}", fits?.let { "fits ${label(it.activity)}" }).joinToString(" · "),
        )
    }

    spare.firstOrNull { r ->
        val start = date.atTime(r.hour, r.medianMinute).atZone(zone).toInstant().toEpochMilli()
        now in (start - 30 * MIN_MS)..(start + 60 * MIN_MS) && live.none { it.start < start + r.medianDurationMin * MIN_MS && start < it.end }
    }?.let { r ->
        out += Cue(CueKind.DUE, label(r.activity), "usually around %02d:%02d · seen ${r.count} times".format(r.hour, r.medianMinute))
    }

    longStretch(live.filter { it.end > now })?.let { (from, to) ->
        out += Cue(CueKind.LONG_STRETCH, "${span((to - from) / MIN_MS)} without a break", "${hm(from)}–${hm(to)}")
    }

    routines.filter { it.active && it.verdict == null && it.confidence >= ASK_CONFIDENCE && it.count >= ASK_COUNT }
        .sortedByDescending { it.confidence }.take(2).forEach { r ->
            val day = java.time.DayOfWeek.of(r.weekday).getDisplayName(TextStyle.SHORT, Locale.getDefault())
            out += Cue(CueKind.ASK, label(r.activity), "$day %02d:%02d".format(r.hour, r.medianMinute), routineId = r.id)
        }

    if (Instant.ofEpochMilli(now).atZone(zone).hour >= EVENING_HOUR) {
        tomorrow.minByOrNull { it.start }?.let { out += Cue(CueKind.TOMORROW, "Tomorrow starts at ${hm(it.start)}", it.label) }
    }
    return out.sortedBy { it.kind.ordinal }.take(MAX_CUES)
}

/** The first run of back-to-back blocks (gaps under [BREAK_MIN] minutes) that lasts [LONG_STRETCH_MIN] minutes or more. */
private fun longStretch(blocks: List<PlanItem>): Pair<Long, Long>? {
    var from = 0L
    var to = 0L
    for (b in blocks) {
        if (to == 0L || b.start - to >= BREAK_MIN * MIN_MS) {
            if (to != 0L && (to - from) / MIN_MS >= LONG_STRETCH_MIN) return from to to
            from = b.start
        }
        to = maxOf(to, b.end)
    }
    return if (to != 0L && (to - from) / MIN_MS >= LONG_STRETCH_MIN) from to to else null
}

/** "25 min", "1 h", "1 h 20 min". */
fun span(minutes: Long): String = when {
    minutes < 60 -> "$minutes min"
    minutes % 60 == 0L -> "${minutes / 60} h"
    else -> "${minutes / 60} h ${minutes % 60} min"
}

/** The face's mood for these cues. */
fun coachMood(cues: List<Cue>): String =
    if (cues.any { it.kind == CueKind.DUE || it.kind == CueKind.ASK || it.kind == CueKind.LONG_STRETCH }) "suggesting" else "idle"

private const val MIN_MS = 60_000L
const val MIN_GAP_MIN = 30
const val BREAK_MIN = 20
const val LONG_STRETCH_MIN = 240
const val ASK_CONFIDENCE = 0.8
const val ASK_COUNT = 4
const val MAX_CUES = 5
private const val EVENING_HOUR = 18
