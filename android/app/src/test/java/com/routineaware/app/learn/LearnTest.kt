package com.routineaware.app.learn

import java.time.DayOfWeek
import java.time.LocalDate
import java.time.ZoneOffset
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class LearnTest {
    private val s = LearnSettings(zone = ZoneOffset.UTC)
    private val today = LocalDate.of(2027, 3, 29)           // a Monday
    private val mondays = (0L until 4).map { today.minusWeeks(it) }
    private val tuesdays = mondays.map { it.plusDays(1).minusWeeks(1) }

    private fun at(day: LocalDate, hour: Int, minute: Int = 0) =
        day.atTime(hour, minute).toInstant(ZoneOffset.UTC).toEpochMilli()

    // ---- routines ---------------------------------------------------------------------

    @Test
    fun weeklyAppUseAtAPlaceBecomesARoutineThere() {
        val stays = mondays.map { Stay("library", at(it, 8), at(it, 12)) } +
            tuesdays.map { Stay("hall", at(it, 8), at(it, 12)) }
        val use = mondays.map { Occurrence("app:notes", at(it, 9, 10), at(it, 9, 40)) } +
            listOf(Occurrence("app:notes", at(tuesdays[0], 9, 5), at(tuesdays[0], 9, 30)))  // once only
        val routines = mineRoutines(use, stays, (mondays + tuesdays).toSet(), today, s)

        val r = routines.single { it.activity == "app:notes" }
        assertEquals(DayOfWeek.MONDAY, r.weekday)
        assertEquals(9, r.hour)
        assertEquals("library", r.placeId)
        assertEquals(4, r.count)
        assertEquals(1.0, r.support, 1e-9)
        assertEquals(10, r.medianMinute)
    }

    @Test
    fun twoMondaysInFourIsNotARoutine() {
        val use = mondays.take(2).map { Occurrence("app:game", at(it, 20), at(it, 21)) }
        val routines = mineRoutines(use, emptyList(), mondays.toSet(), today, s)
        assertTrue(routines.none { it.activity == "app:game" })
    }

    @Test
    fun threeRecentMondaysOfFourPassSupportAndRecencyHelps() {
        // Recent three Mondays: weights 1, 0.84, 0.71 out of 1 + 0.84 + 0.71 + 0.59.
        val use = mondays.take(3).map { Occurrence("app:mail", at(it, 8), at(it, 8, 20)) }
        val r = mineRoutines(use, emptyList(), mondays.toSet(), today, s).single()
        assertNull(r.placeId)
        assertEquals(3, r.count)
        assertTrue("support ${r.support}", r.support > 0.75)
    }

    @Test
    fun shortGlancesAreNotEvidence() {
        val use = mondays.map { Occurrence("app:chat", at(it, 10), at(it, 10) + 20_000) }
        assertTrue(mineRoutines(use, emptyList(), mondays.toSet(), today, s).isEmpty())
    }

    // ---- tasks --------------------------------------------------------------------------

    @Test
    fun silencingInEveryLectureIsOneGeneralRule() {
        // Lectures in two different halls; Do Not Disturb goes on in 4 of 5 lectures.
        val days = (0L until 5).map { today.minusDays(it) }
        val halls = listOf("hall-a", "hall-b", "hall-a", "hall-b", "hall-a")
        val stays = days.mapIndexed { i, d -> Stay(halls[i], at(d, 10), at(d, 12)) } +
            days.map { Stay("home", at(it, 18), at(it, 23)) }
        val busy = days.map { BusySpan(at(it, 10), at(it, 12)) }
        val actions = days.take(4).mapIndexed { i, d ->
            ActionEvent(TaskAction.DND_ON, at(d, 10, 2), halls[i], calendarBusy = true)
        }
        val rules = mineTasks(actions, stays, busy, calendarKnown = true, days.toSet(), today, s)

        val r = rules.single()
        assertEquals(TaskAction.DND_ON, r.action)
        assertEquals(RuleContext(placeId = null, bucket = null, calendarBusy = true), r.context)
        assertEquals(4, r.count)
        assertEquals(1.0, r.support, 1e-9)
        assertTrue(r.confidence >= 0.6)
    }

    @Test
    fun aHabitAtOnePlaceNamesThePlace() {
        // Ringer to silent every night at home; no calendar.
        val days = (0L until 6).map { today.minusDays(it) }
        val stays = days.map { Stay("home", at(it, 20), at(it, 23, 59)) }
        val actions = days.map { ActionEvent(TaskAction.RINGER_SILENT, at(it, 22, 30), "home", null) }
        val r = mineTasks(actions, stays, emptyList(), calendarKnown = false, days.toSet(), today, s).single()
        assertEquals(TaskAction.RINGER_SILENT, r.action)
        // Home holds in buckets 10 and 11; the action is always in 11, so the bucket matters.
        assertEquals(11, r.context.bucket)
        assertNull(r.context.calendarBusy)
    }

    @Test
    fun scatteredActionsLearnNothing() {
        val days = (0L until 6).map { today.minusDays(it) }
        val actions = days.mapIndexed { i, d -> ActionEvent(TaskAction.DND_ON, at(d, 2 * i + 1), null, null) }
        assertTrue(mineTasks(actions, emptyList(), emptyList(), false, days.toSet(), today, s).isEmpty())
    }

    @Test
    fun actionIsReadFromTheChange() {
        assertEquals(TaskAction.DND_ON, TaskAction.from("all", "priority", "normal", "silent"))
        assertEquals(TaskAction.DND_OFF, TaskAction.from("alarms", "all", "silent", "normal"))
        assertEquals(TaskAction.RINGER_VIBRATE, TaskAction.from("all", "all", "normal", "vibrate"))
        assertNull(TaskAction.from("all", "all", "normal", "normal"))
    }

    // ---- autonomy ---------------------------------------------------------------------

    @Test
    fun aTaskEarnsAskFirstThenAlways() {
        var a = Autonomy()
        repeat(2) { a = a.observe(now = 0) }
        assertEquals(Level.SUGGEST, a.level)
        a = a.observe(now = 0)
        assertEquals(Level.ASK_FIRST, a.level)
        repeat(5) { a = a.accept(now = 0) }                  // mean 6/7 = 0.857, 5 answers
        assertEquals(Level.ASK_FIRST, a.level)
        a = a.accept(now = 0)                                 // mean 7/8 = 0.875, 6 answers
        assertEquals(Level.ALWAYS, a.level)
    }

    @Test
    fun oneNoHoldsBackAlwaysUntilAcceptanceRecovers() {
        var a = Autonomy(level = Level.ASK_FIRST)
        a = a.reject()
        repeat(5) { a = a.accept(now = 0) }                  // 6 answers, mean 6/8 = 0.75
        assertEquals(Level.ASK_FIRST, a.level)
        repeat(6) { a = a.accept(now = 0) }                  // mean 12/14 = 0.857
        assertEquals(Level.ALWAYS, a.level)
    }

    @Test
    fun undoDropsALevelAndLocksForAWeek() {
        val week = 7 * 86_400_000L
        var a = Autonomy(level = Level.ALWAYS, accepted = 10)
        a = a.cancelOrUndo(now = 1_000)
        assertEquals(Level.ASK_FIRST, a.level)
        a = a.accept(now = 1_000 + week - 1)
        assertEquals(Level.ASK_FIRST, a.level)
        a = a.accept(now = 1_000 + week)
        assertEquals(Level.ALWAYS, a.level)
        assertEquals(Level.SUGGEST, Autonomy().cancelOrUndo(0).level)
    }
}
