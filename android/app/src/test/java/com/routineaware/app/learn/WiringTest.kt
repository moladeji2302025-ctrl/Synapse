package com.routineaware.app.learn

import com.routineaware.app.auto.holds
import com.routineaware.app.auto.opposes
import com.routineaware.app.calendar.CalendarEntry
import com.routineaware.app.data.QueuedEvent
import java.time.LocalDate
import java.time.ZoneOffset
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

/** The pieces between the learners and the phone: history parsing, rule matching, the plan. */
class WiringTest {
    private val zone = ZoneOffset.UTC
    private val s = LearnSettings(zone = zone)
    private val day = LocalDate.of(2027, 3, 29)                  // a Monday
    private fun at(hour: Int, minute: Int = 0) = day.atTime(hour, minute).toInstant(zone).toEpochMilli()

    // ---- rule matching ------------------------------------------------------------------

    @Test
    fun aPlaceRuleHoldsAtThatPlaceAtAnyTime() {
        val r = RuleContext(placeId = "library", bucket = null, calendarBusy = null)
        assertTrue(r.holds("library", 0, null))
        assertTrue(r.holds("library", 9, true))
        assertFalse(r.holds("hall", 9, true))
        assertFalse(r.holds(null, 9, true))
    }

    @Test
    fun aCalendarRuleDoesNotHoldWhileTheCalendarIsUnknown() {
        val r = RuleContext(placeId = null, bucket = null, calendarBusy = true)
        assertTrue(r.holds(null, 5, true))
        assertFalse(r.holds(null, 5, false))
        assertFalse(r.holds(null, 5, null))
    }

    @Test
    fun aTimeRuleHoldsOnlyInItsBucket() {
        val r = RuleContext(placeId = "home", bucket = 11, calendarBusy = null)
        assertTrue(r.holds("home", 11, false))
        assertFalse(r.holds("home", 10, false))
    }

    @Test
    fun opposingActions() {
        assertTrue(opposes(TaskAction.DND_ON, TaskAction.DND_OFF))
        assertTrue(opposes(TaskAction.RINGER_SILENT, TaskAction.RINGER_NORMAL))
        assertTrue(opposes(TaskAction.RINGER_VIBRATE, TaskAction.RINGER_SILENT))
        assertFalse(opposes(TaskAction.DND_ON, TaskAction.DND_ON))
        assertFalse(opposes(TaskAction.DND_ON, TaskAction.RINGER_SILENT))
    }

    // ---- history ------------------------------------------------------------------------

    private var n = 0
    private fun event(type: String, ts: Long, payload: String, context: String = "{}", app: String? = null) =
        QueuedEvent("e${n++}", "x", type, ts, app, null, payload, context)

    @Test
    fun historyBecomesStaysOccurrencesBusySpansAndActions() {
        val events = listOf(
            event("place", at(8), """{"place_id":"library","change":"entered"}"""),
            event("app_use", at(9), """{"package":"notes","started":${at(9)},"ended":${at(9, 30)}}""", app = "notes"),
            // The same lecture in two snapshots is one busy span.
            event("calendar", at(6), """{"event_id":7,"begin":${at(10)},"end":${at(12)},"all_day":false}"""),
            event("calendar", at(12, 30), """{"event_id":7,"begin":${at(10)},"end":${at(12)},"all_day":false}"""),
            event("calendar", at(6), """{"event_id":8,"begin":${at(0)},"end":${at(23, 59)},"all_day":true}"""),
            event(
                "interruption", at(10, 1),
                """{"filter":"priority","ringer":"normal","previous_filter":"all","previous_ringer":"normal"}""",
                """{"place_id":"library","calendar_state":"busy"}""",
            ),
            // The app's own change is never learned from.
            event(
                "interruption", at(12, 5),
                """{"filter":"all","ringer":"normal","previous_filter":"priority","previous_ringer":"normal","by":"app"}""",
            ),
            event("place", at(13), """{"place_id":"library","change":"left"}"""),
        )
        val h = readHistory(events, now = at(20), currentPlaceId = null, s = s)

        assertEquals(listOf(Stay("library", at(8), at(13))), h.stays)
        assertEquals(listOf(BusySpan(at(10), at(12))), h.busy)
        assertEquals(listOf(ActionEvent(TaskAction.DND_ON, at(10, 1), "library", true)), h.actions)
        assertTrue(Occurrence("app:notes", at(9), at(9, 30)) in h.occurrences)
        assertTrue(Occurrence("place:library", at(8), at(13)) in h.occurrences)
        assertEquals(setOf(day), h.observedDays)
    }

    @Test
    fun anOpenStayIsClosedNowOnlyIfThePhoneIsStillThere() {
        val events = listOf(event("place", at(18), """{"place_id":"home","change":"entered"}"""))
        assertEquals(listOf(Stay("home", at(18), at(20))), readHistory(events, at(20), "home", s).stays)
        assertTrue(readHistory(events, at(20), null, s).stays.isEmpty())
    }

    // ---- plan ---------------------------------------------------------------------------

    private fun routine(activity: String, hour: Int, confidence: Double, minute: Int = 0, verdict: String? = null) =
        RoutineRow(
            id = "$activity-$hour", activity = activity, weekday = day.dayOfWeek.value, hour = hour,
            placeId = null, support = 1.0, confidence = confidence, count = 4, medianMinute = minute,
            medianDurationMin = 45, active = true, verdict = verdict, updatedAt = 0, uploaded = true,
        )

    @Test
    fun calendarComesFirstAndRoutinesFillTheGaps() {
        val lecture = CalendarEntry(1, at(10), at(12), false, "Lecture")
        val routines = listOf(
            routine("place:library", 9, 0.9), routine("place:library", 10, 0.9),   // clashes with the lecture
            routine("app:gym", 17, 0.8, minute = 15),
            routine("app:game", 17, 0.6, minute = 30),                              // loses to the gym
            routine("app:mail", 8, 0.95, verdict = "rejected"),
        )
        val plan = buildPlan(day, listOf(lecture), routines, { it }, zone)

        assertEquals(listOf("Lecture", "app:gym"), plan.map { it.label })
        assertEquals(at(17, 15), plan[1].start)
        assertEquals(at(18), plan[1].end)                                      // 45 minutes
    }

    @Test
    fun consecutiveHoursAreOneBlock() {
        val routines = (9..11).map { routine("place:library", it, 0.8, minute = 5) }
        val block = buildPlan(day, emptyList(), routines, { it }, zone).single()
        assertEquals(at(9, 5), block.start)
        assertEquals(at(12), block.end)
    }

    @Test
    fun noRoutineFromAnotherWeekday() {
        val tuesday = routine("app:gym", 17, 0.9).copy(weekday = 2)
        assertTrue(buildPlan(day, emptyList(), listOf(tuesday), { it }, zone).isEmpty())
    }
}
