package com.routineaware.app.learn

import com.routineaware.app.ui.terrainHeights
import java.time.LocalDate
import java.time.ZoneOffset
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test

/** Replanning when the user runs late or skips something, and the brief's terrain. */
class ReplanTest {
    private val zone = ZoneOffset.UTC
    private val day = LocalDate.of(2027, 3, 29)
    private fun at(hour: Int, minute: Int = 0) = day.atTime(hour, minute).toInstant(zone).toEpochMilli()
    private val dayEnd = day.plusDays(1).atStartOfDay(zone).toInstant().toEpochMilli()

    private fun routine(id: String, from: Long, to: Long) = PlanItem(from, to, id, "routine", id, 0.8)
    private fun lecture(from: Long, to: Long) = PlanItem(from, to, "Lecture", "calendar", null, null)

    private fun byLabel(r: List<ReplanItem>) = r.associateBy { it.item.label }

    @Test
    fun nothingMovesWhileOnTime() {
        val plan = listOf(routine("library", at(9), at(11)))
        val r = replan(plan, at(9, 10), dayEnd, started = { false })
        assertEquals(BlockState.PLANNED, r.single().state)
        assertEquals(at(9), r.single().item.start)
    }

    @Test
    fun aLateBlockMovesToNowAndKeepsItsLength() {
        val plan = listOf(routine("library", at(9), at(11)))
        val r = replan(plan, at(9, 32), dayEnd, started = { false }).single()
        assertEquals(BlockState.MOVED, r.state)
        assertEquals(at(9, 35), r.item.start)                        // rounded up to 5 minutes
        assertEquals(at(11, 35), r.item.end)
        assertEquals(at(9), r.plannedStart)
    }

    @Test
    fun aStartedBlockStays() {
        val plan = listOf(routine("library", at(9), at(11)))
        assertEquals(BlockState.STARTED, replan(plan, at(9, 40), dayEnd, started = { true }).single().state)
    }

    @Test
    fun aBlockWhoseTimeIsOverIsSkipped() {
        val plan = listOf(routine("gym", at(7), at(8)))
        assertEquals(BlockState.SKIPPED, replan(plan, at(8, 30), dayEnd, started = { false }).single().state)
    }

    @Test
    fun calendarBlocksNeverMoveAndMovedBlocksGoAroundThem() {
        val plan = listOf(routine("library", at(9), at(10)), lecture(at(10), at(12)), routine("lunch", at(12), at(13)))
        val r = byLabel(replan(plan, at(9, 30), dayEnd, started = { false }))
        assertEquals(at(10), r.getValue("Lecture").item.start)
        assertEquals(BlockState.MOVED, r.getValue("library").state)
        assertEquals(at(12), r.getValue("library").item.start)       // after the lecture
        assertEquals(BlockState.MOVED, r.getValue("lunch").state)    // pushed after library
        assertEquals(at(13), r.getValue("lunch").item.start)
    }

    @Test
    fun aBlockThatNoLongerFitsTheDayIsSkipped() {
        val plan = listOf(routine("reading", at(22), at(23, 50)))
        assertEquals(BlockState.SKIPPED, replan(plan, at(22, 30), dayEnd, started = { false }).single().state)
    }

    @Test
    fun terrainRisesOnlyWhereTheDayIsBusy() {
        val dayStart = day.atStartOfDay(zone).toInstant().toEpochMilli()
        val h = terrainHeights(listOf(lecture(at(9), at(11))), dayStart, samples = 19)   // one sample per hour from 6:00
        assertEquals(0f, h[0], 0f)                                    // 6:00 open water
        assertTrue(h[4] > 0.9f)                                       // 10:00 the top of the hill
        assertEquals(0f, h[10], 0f)                                   // 16:00 open again
    }
}
