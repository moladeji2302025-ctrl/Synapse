package com.routineaware.app.learn

/** Where a block of today's plan stands now. */
enum class BlockState { PLANNED, STARTED, MOVED, SKIPPED }

/** A plan block after replanning, with where it was first planned. */
data class ReplanItem(val item: PlanItem, val state: BlockState, val plannedStart: Long) {
    /** Stable across replans: the routine (or calendar title) and its first planned start. */
    val key: String get() = "${item.refId ?: item.label}|$plannedStart"
}

/**
 * Replanning when the user runs late or skips something (full product; the FYP plan stays the
 * fixed morning plan). Calendar blocks never move. A routine block that has started (its
 * activity was seen from [graceMs] before its start) stays. One that has not started
 * [graceMs] after its start is late: if its time is over it is skipped; otherwise it moves to
 * now (rounded up to 5 minutes), keeps its length, and goes after any calendar block or started
 * block it would overlap. Later routine blocks that the moved ones now overlap shift after
 * them. A block that no longer fits before [dayEnd] is skipped. Times come only from the plan
 * and the clock, never from a language model.
 */
fun replan(
    plan: List<PlanItem>,
    now: Long,
    dayEnd: Long,
    started: (PlanItem) -> Boolean,
    graceMs: Long = 15 * 60_000L,
): List<ReplanItem> {
    val sorted = plan.sortedBy { it.start }
    val out = mutableListOf<ReplanItem>()
    // Blocks that hold their time: calendar entries, and routines already under way.
    val fixed = sorted.filter { it.source == "calendar" || (it.start <= now && started(it)) }.toMutableList()
    val step = 5 * 60_000L
    val from = (now + step - 1) / step * step
    var busyUntil = 0L

    fun clearOf(start: Long, length: Long): Long {
        var s = start
        var moved = true
        while (moved) {
            moved = false
            for (f in fixed) if (s < f.end && f.start < s + length) { s = f.end; moved = true }
        }
        return s
    }

    for (it in sorted) {
        if (it.source == "calendar") { out += ReplanItem(it, if (it.start <= now) BlockState.STARTED else BlockState.PLANNED, it.start); continue }
        if (it.start <= now && started(it)) { out += ReplanItem(it, BlockState.STARTED, it.start); continue }
        val length = it.end - it.start
        val late = now >= it.start + graceMs
        val pushed = it.start < busyUntil
        when {
            late && it.end <= now -> out += ReplanItem(it, BlockState.SKIPPED, it.start)
            late || pushed -> {
                val start = clearOf(maxOf(if (late) from else it.start, busyUntil), length)
                if (start + length > dayEnd) out += ReplanItem(it, BlockState.SKIPPED, it.start)
                else {
                    val moved = it.copy(start = start, end = start + length)
                    out += ReplanItem(moved, BlockState.MOVED, it.start)
                    busyUntil = moved.end
                    fixed += moved
                }
            }
            else -> out += ReplanItem(it, BlockState.PLANNED, it.start)
        }
    }
    return out.sortedBy { it.item.start }
}
