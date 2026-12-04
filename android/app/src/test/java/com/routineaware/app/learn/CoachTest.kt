package com.routineaware.app.learn

import java.time.LocalDate
import java.time.ZoneOffset
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

/** What the companion says about the shape of the day and the user's routines. */
class CoachTest {
    private val zone = ZoneOffset.UTC
    private val day = LocalDate.of(2027, 3, 29)             // a Monday
    private fun at(hour: Int, minute: Int = 0) = day.atTime(hour, minute).toInstant(zone).toEpochMilli()
    private val tomorrow = day.plusDays(1)

    private fun block(label: String, from: Long, to: Long, refId: String? = null) =
        PlanItem(from, to, label, if (refId == null) "calendar" else "routine", refId, null)
    private fun planned(vararg items: PlanItem) = items.map { ReplanItem(it, BlockState.PLANNED, it.start) }

    private fun routine(
        id: String, activity: String, hour: Int, minute: Int = 0, minutes: Int = 45,
        weekday: Int = 1, confidence: Double = 0.9, count: Int = 5, verdict: String? = null, active: Boolean = true,
    ) = RoutineRow(id, activity, weekday, hour, null, confidence, confidence, count, minute, minutes, active, verdict, 0L, true)

    private fun run(
        now: Long, today: List<ReplanItem>, routines: List<RoutineRow> = emptyList(), next: List<PlanItem> = emptyList(),
    ) = coach(now, zone, today, next, routines) { it }

    @Test
    fun saysWhatIsOnAndWhatIsNext() {
        val cues = run(at(13, 30), planned(block("Algorithms", at(13), at(14, 30)), block("Study group", at(15), at(16))))
        assertEquals("Algorithms", cues.first { it.kind == CueKind.NOW }.title)
        assertEquals("until 14:30 · 1 h left", cues.first { it.kind == CueKind.NOW }.detail)
        assertEquals("15:00 · in 1 h 30 min", cues.first { it.kind == CueKind.NEXT }.detail)
    }

    @Test
    fun skippedBlocksAreLeftOut() {
        val today = listOf(ReplanItem(block("Gym", at(14), at(15)), BlockState.SKIPPED, at(14)))
        assertTrue(run(at(13), today).isEmpty())
    }

    @Test
    fun namesFreeTimeBeforeTheNextBlockAndWhatFitsIt() {
        val spare = routine("r1", "Study", hour = 13, minutes = 40)
        val cues = run(at(13), planned(block("Lab", at(14), at(15))), listOf(spare))
        // an hour free, so a routine of 40 minutes fits; its usual time is now, so it is due as well
        val gap = cues.first { it.kind == CueKind.GAP }
        assertEquals("1 h free", gap.title)
        assertTrue(gap.detail!!.contains("fits Study"))
    }

    @Test
    fun noGapUnderThirtyMinutes() {
        val cues = run(at(13, 40), planned(block("Lab", at(14), at(15))))
        assertNull(cues.firstOrNull { it.kind == CueKind.GAP })
    }

    @Test
    fun aRoutineNotInThePlanIsDueAtItsUsualTime() {
        val cues = run(at(16, 50), planned(), listOf(routine("r1", "Library", hour = 17, minute = 0, count = 6)))
        val due = cues.first { it.kind == CueKind.DUE }
        assertEquals("Library", due.title)
        assertEquals("usually around 17:00 · seen 6 times", due.detail)
    }

    @Test
    fun aRoutineAlreadyInThePlanIsNotRepeatedAsDue() {
        val plan = planned(block("Library", at(17), at(18), refId = "r1"))
        val cues = run(at(16, 50), plan, listOf(routine("r1", "Library", hour = 17)))
        assertNull(cues.firstOrNull { it.kind == CueKind.DUE })
    }

    @Test
    fun rejectedAndInactiveRoutinesAreIgnored() {
        val rs = listOf(routine("a", "Gym", 17, verdict = "rejected"), routine("b", "Pool", 17, active = false))
        assertTrue(run(at(16, 50), planned(), rs).none { it.kind == CueKind.DUE })
    }

    @Test
    fun warnsOfFourHoursWithoutABreak() {
        val plan = planned(block("A", at(9), at(11)), block("B", at(11, 5), at(13)), block("C", at(13, 10), at(14)))
        val cue = run(at(8), plan).first { it.kind == CueKind.LONG_STRETCH }
        assertEquals("5 h without a break", cue.title)
        assertEquals("09:00–14:00", cue.detail)
        // a real break in the middle splits it
        val split = planned(block("A", at(9), at(11)), block("B", at(12), at(14)))
        assertTrue(run(at(8), split).none { it.kind == CueKind.LONG_STRETCH })
    }

    @Test
    fun asksOnlyAboutStrongRoutinesTheUserHasNotAnsweredYet() {
        val rs = listOf(
            routine("keep", "Gym", 7, confidence = 0.92, count = 6),
            routine("weak", "Walk", 8, confidence = 0.7, count = 6),
            routine("few", "Swim", 9, confidence = 0.95, count = 2),
            routine("done", "Read", 10, confidence = 0.95, count = 9, verdict = "confirmed"),
        )
        val asks = run(at(20), planned(), rs).filter { it.kind == CueKind.ASK }
        assertEquals(listOf("keep"), asks.map { it.routineId })
        assertEquals("Mon 07:00", asks.single().detail)
    }

    @Test
    fun saysWhenTomorrowStartsOnlyInTheEvening() {
        val first = block("Operating systems", tomorrow.atTime(8, 0).toInstant(zone).toEpochMilli(), tomorrow.atTime(10, 0).toInstant(zone).toEpochMilli())
        assertEquals("Tomorrow starts at 08:00", run(at(19), planned(), next = listOf(first)).single().title)
        assertTrue(run(at(15), planned(), next = listOf(first)).isEmpty())
    }

    @Test
    fun neverMoreThanFiveCuesInTheOrderTheyMatter() {
        val plan = planned(block("A", at(9), at(11)), block("B", at(11, 5), at(13)), block("C", at(13, 10), at(15)), block("D", at(16), at(17)))
        val rs = listOf(routine("x", "Gym", 12, confidence = 0.95), routine("y", "Walk", 12, confidence = 0.9))
        val cues = run(at(10, 30), plan, rs, listOf(block("T", tomorrow.atTime(8, 0).toInstant(zone).toEpochMilli(), tomorrow.atTime(9, 0).toInstant(zone).toEpochMilli())))
        assertTrue(cues.size <= MAX_CUES)
        assertEquals(cues.sortedBy { it.kind.ordinal }, cues)
    }

    @Test
    fun spanReadsNaturally() {
        assertEquals("25 min", span(25))
        assertEquals("1 h", span(60))
        assertEquals("1 h 20 min", span(80))
    }
}
