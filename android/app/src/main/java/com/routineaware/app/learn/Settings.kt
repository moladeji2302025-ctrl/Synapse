package com.routineaware.app.learn

import java.time.Instant
import java.time.LocalDate
import java.time.ZoneId
import java.time.temporal.ChronoUnit
import kotlin.math.pow

/**
 * The learners' fixed thresholds (FYP definition, version 4). They are tuned on the simulator
 * and pilot, then frozen before the study; changing one changes the method, so it is a design
 * decision recorded in Chapter Three, not a setting on screen.
 */
data class LearnSettings(
    val minCount: Int = 3,
    val minSupport: Double = 0.67,
    /** Task rules: support is reported, not required (see mineTasks). */
    val minTaskSupport: Double = 0.0,
    /** A narrower task rule must beat a broader one explaining its evidence by this much. */
    val minImprovement: Double = 0.1,
    /** An action explains a context's episode if done within this many cells after its first (0: in the first cell). */
    val episodeStartCells: Int = 0,
    val minConfidence: Double = 0.6,
    /** Recency weighting: a day's weight halves every this many days. */
    val halfLifeDays: Double = 28.0,
    /** Only this much history is read. */
    val windowDays: Long = 56,
    /** Shorter app sessions are not routine evidence (a glance at a notification). */
    val minAppSessionMs: Long = 60_000,
    /** A place "holds" an hour or bucket when the phone is there at least this long in it. */
    val minPresenceMs: Long = 15 * 60_000,
    /** Task contexts use time buckets of this many hours (2 h gives 12 buckets a day). */
    val bucketHours: Int = 2,
    val zone: ZoneId = ZoneId.systemDefault(),
) {
    fun date(ts: Long): LocalDate = Instant.ofEpochMilli(ts).atZone(zone).toLocalDate()

    /** 0.5 ^ (age in days / half-life): today counts 1, four weeks ago 0.5. */
    fun weight(day: LocalDate, today: LocalDate): Double =
        0.5.pow(ChronoUnit.DAYS.between(day, today).coerceAtLeast(0) / halfLifeDays)
}

/** Something the student did over a stretch of time: `app:<package>` or `place:<id>`. */
data class Occurrence(val activity: String, val start: Long, val end: Long)

/** Time spent at a named place. */
data class Stay(val placeId: String, val start: Long, val end: Long)

/** A timed calendar entry (all-day entries do not make the student busy). */
data class BusySpan(val start: Long, val end: Long)

/** The overlap of [aStart, aEnd) and [bStart, bEnd) in milliseconds. */
internal fun overlap(aStart: Long, aEnd: Long, bStart: Long, bEnd: Long): Long =
    (minOf(aEnd, bEnd) - maxOf(aStart, bStart)).coerceAtLeast(0)
