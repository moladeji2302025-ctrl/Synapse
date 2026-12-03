package com.routineaware.app.learn

import java.time.LocalDate

/** A setting the student changes by hand, read from an `interruption` event. */
enum class TaskAction(val key: String) {
    DND_ON("dnd_on"),
    DND_OFF("dnd_off"),
    RINGER_SILENT("ringer_silent"),
    RINGER_VIBRATE("ringer_vibrate"),
    RINGER_NORMAL("ringer_normal");

    companion object {
        /**
         * What the student did, from the state before and after one change. A Do Not Disturb
         * change wins over the ringer change some phones make alongside it.
         */
        fun from(prevFilter: String?, filter: String, prevRinger: String?, ringer: String): TaskAction? {
            val wasQuiet = prevFilter != null && prevFilter != "all"
            val isQuiet = filter != "all" && filter != "unknown"
            if (prevFilter != null && wasQuiet != isQuiet) return if (isQuiet) DND_ON else DND_OFF
            if (prevRinger != null && prevRinger != ringer) return when (ringer) {
                "silent" -> RINGER_SILENT
                "vibrate" -> RINGER_VIBRATE
                "normal" -> RINGER_NORMAL
                else -> null
            }
            return null
        }
    }
}

/** One manual change with the context recorded at the time. */
data class ActionEvent(
    val action: TaskAction,
    val ts: Long,
    val placeId: String?,
    /** True or false when calendar is on; null when it is off. */
    val calendarBusy: Boolean?,
)

/** A rule's condition. A null field means "any". */
data class RuleContext(val placeId: String?, val bucket: Int?, val calendarBusy: Boolean?) {
    /** True when this context covers [other]: every field is "any" or the same. */
    fun covers(other: RuleContext) =
        (placeId == null || placeId == other.placeId) &&
            (bucket == null || bucket == other.bucket) &&
            (calendarBusy == null || calendarBusy == other.calendarBusy)
}

/** A learned task: when [context] holds, the student does [action]. */
data class TaskRule(
    val action: TaskAction,
    val context: RuleContext,
    val support: Double,
    val confidence: Double,
    val count: Int,
)

/**
 * Association rules (context -> action) over the student's manual setting changes.
 *
 * The unit of evidence is a cell: one time bucket (2 hours by default) of one day, weighted by
 * the day's recency. A context is (place, time bucket, calendar state), where any field may be
 * "any", so one rule can say "in any lecture, Do Not Disturb goes on" when no single place
 * explains it. Cells, not whole days, are used so that "at home" is not credited with an
 * action that only ever happens late in the evening at home.
 *
 * For an action A and a context X:
 *  - count      = days on which A was done while X held;
 *  - confidence = weighted episodes of X with A / weighted episodes of X
 *                 ("when X starts to hold, the student does A"). An episode is a run of
 *                 consecutive cells of one day in which X holds; it is what the rule engine
 *                 acts on, once, when X starts. An action counts for the episode only if it
 *                 falls in the episode's first cell (episodeStartCells = 0), since
 *                 a rule that fires at the start cannot explain an action hours later.
 *                 Counting cells instead would halve the confidence of an on-arrival action
 *                 whenever a stay crosses a bucket edge;
 *  - support    = weighted cells with A in X / weighted cells in which A was done at all
 *                 ("how much of the student's A this rule explains").
 * A rule needs count >= 3 and confidence >= 0.6, as routines do. Support is kept and reported
 * but is not a threshold (minTaskSupport = 0): one action often has several genuine rules (Do
 * Not Disturb on in lectures and at night), and each then explains well under two thirds of it.
 * The simulation showed a 0.67 support threshold discarding three of four planted rules with no
 * noise at all.
 *
 * The student should see the simplest rule that holds, so among passing rules for one action:
 *  1. a rule is dropped when another passing rule explains all of its cells and more, unless
 *     it is more confident by at least minImprovement (0.1), or when another explains exactly
 *     the same cells more confidently. This compares evidence, not wording: "in hall A" is
 *     dropped beside "in any lecture" when every hall A cell is a lecture cell, though neither
 *     context covers the other as written. The improvement margin is the minimum-improvement
 *     constraint of association rule mining; without it, chance variation let a slice of a rule
 *     ("lectures from 14:00 to 16:00") outscore the whole rule in the simulation;
 *  2. rules resting on exactly the same evidence (same cells, same confidence) are one rule,
 *     shown in its most general form, preferring calendar, then place, then time.
 */
fun mineTasks(
    actions: List<ActionEvent>,
    stays: List<Stay>,
    busy: List<BusySpan>,
    calendarKnown: Boolean,
    observedDays: Set<LocalDate>,
    today: LocalDate,
    s: LearnSettings = LearnSettings(),
): List<TaskRule> {
    val bucketMs = s.bucketHours * 3_600_000L
    val buckets = 24 / s.bucketHours

    fun bucketStart(day: LocalDate, b: Int) =
        day.atStartOfDay(s.zone).plusHours((b * s.bucketHours).toLong()).toInstant().toEpochMilli()

    fun cellOf(ts: Long): Cell {
        val t = java.time.Instant.ofEpochMilli(ts).atZone(s.zone)
        return Cell(t.toLocalDate(), t.hour / s.bucketHours)
    }

    fun weight(cells: Collection<Cell>) = cells.sumOf { s.weight(it.day, today) }

    /** Every context, specific and general, that the given place, bucket and state satisfy. */
    fun keys(place: String?, bucket: Int, isBusy: Boolean?): Set<RuleContext> {
        val places = listOf(place, null).distinct()
        val busies = if (isBusy == null) listOf(null) else listOf(isBusy, null)
        return buildSet {
            for (p in places) for (b in listOf(bucket, null)) for (c in busies) {
                val k = RuleContext(p, b, c)
                if (k != RuleContext(null, null, null)) add(k)
            }
        }
    }

    // Weighted episodes of each context, and the episode each (context, cell) belongs to.
    val contextW = HashMap<RuleContext, Double>()
    val episodeOf = HashMap<Pair<RuleContext, Cell>, Cell>()
    for (day in observedDays) {
        val w = s.weight(day, today)
        var before: Set<RuleContext> = emptySet()
        val started = HashMap<RuleContext, Cell>()
        for (b in 0 until buckets) {
            val from = bucketStart(day, b)
            val to = from + bucketMs
            val places = stays.filter { overlap(it.start, it.end, from, to) >= s.minPresenceMs }
                .map { it.placeId }.distinct()
            val isBusy = if (calendarKnown) busy.any { overlap(it.start, it.end, from, to) > 0 } else null
            val held = HashSet<RuleContext>()
            for (p in places.ifEmpty { listOf(null) }) held += keys(p, b, isBusy)
            val cell = Cell(day, b)
            for (k in held) {
                if (k !in before) {
                    started[k] = cell
                    contextW.merge(k, w, Double::plus)
                }
                episodeOf[k to cell] = started.getValue(k)
            }
            before = held
        }
    }

    // Cells (and episodes) in which each action was done, per context it was done in. An action
    // whose context the cell view missed (a stay under the presence minimum) is its own episode;
    // one done too long after its episode started explains nothing about that context's start.
    val hits = HashMap<Pair<TaskAction, RuleContext>, MutableSet<Cell>>()
    val hitEpisodes = HashMap<Pair<TaskAction, RuleContext>, MutableSet<Cell>>()
    val actionCells = HashMap<TaskAction, MutableSet<Cell>>()
    for (a in actions) {
        val cell = cellOf(a.ts)
        if (cell.day !in observedDays) continue
        actionCells.getOrPut(a.action) { HashSet() } += cell
        for (k in keys(a.placeId, cell.bucket, if (calendarKnown) a.calendarBusy else null)) {
            hits.getOrPut(a.action to k) { HashSet() } += cell
            val episode = episodeOf[k to cell] ?: cell
            if (cell.bucket - episode.bucket <= s.episodeStartCells) {
                hitEpisodes.getOrPut(a.action to k) { HashSet() } += episode
            }
        }
    }

    val passing = hits.mapNotNull { (k, cells) ->
        val (action, ctx) = k
        val hitW = weight(cells)
        val ctxW = contextW[ctx] ?: return@mapNotNull null
        val rule = TaskRule(
            action = action,
            context = ctx,
            support = hitW / weight(actionCells.getValue(action)),
            confidence = (weight(hitEpisodes[k].orEmpty()) / ctxW).coerceAtMost(1.0),
            count = hitEpisodes[k].orEmpty().map { it.day }.toSet().size,
        )
        val ok = rule.count >= s.minCount && rule.support >= s.minTaskSupport && rule.confidence >= s.minConfidence
        if (ok) rule to cells.toSet() else null
    }

    val eps = 1e-9
    val notSubsumed = passing.filter { (r, rc) ->
        passing.none { (g, gc) ->
            g !== r && g.action == r.action && gc.containsAll(rc) &&
                if (gc.size > rc.size) g.confidence > r.confidence - s.minImprovement - eps
                else g.confidence > r.confidence + eps
        }
    }

    return notSubsumed
        .groupBy { (r, cells) -> Triple(r.action, cells, Math.round(r.confidence * 1e6)) }
        .map { (_, same) -> same.map { it.first }.minWith(compareBy({ it.context.specified }, { it.context.preference })) }
        .sortedWith(compareBy<TaskRule>({ it.action }).thenByDescending { it.confidence })
}

private data class Cell(val day: LocalDate, val bucket: Int)

private val RuleContext.specified: Int
    get() = listOf(placeId, bucket, calendarBusy).count { it != null }

/** Calendar explains a task best, then place, then time of day. */
private val RuleContext.preference: Int
    get() = when {
        calendarBusy != null -> 0
        placeId != null -> 1
        else -> 2
    }
