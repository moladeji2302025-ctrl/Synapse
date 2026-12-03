package com.routineaware.app.collect

import com.routineaware.app.collect.UsageSignal.Paused
import com.routineaware.app.collect.UsageSignal.Resumed
import com.routineaware.app.collect.UsageSignal.ScreenOff
import org.junit.Assert.assertEquals
import org.junit.Test

class SessionizerTest {
    private val none = emptySet<String>()

    @Test
    fun switchingAppsEndsTheFirstSession() {
        val r = sessionize(
            listOf(Resumed("a", 0), Paused("a", 10_000), Resumed("b", 10_100), Paused("b", 30_000)),
            now = 60_000, skip = none,
        )
        assertEquals(listOf(AppSession("a", 0, 10_000), AppSession("b", 10_100, 30_000)), r.sessions)
        assertEquals(60_000, r.nextCheckpoint)
    }

    @Test
    fun screensWithinOneAppAreOneSession() {
        val r = sessionize(
            listOf(Resumed("a", 0), Paused("a", 5_000), Resumed("a", 5_200), Paused("a", 20_000)),
            now = 60_000, skip = none,
        )
        assertEquals(listOf(AppSession("a", 0, 20_000)), r.sessions)
    }

    @Test
    fun screenOffEndsTheSession() {
        val r = sessionize(listOf(Resumed("a", 0), ScreenOff(8_000)), now = 60_000, skip = none)
        assertEquals(listOf(AppSession("a", 0, 8_000)), r.sessions)
    }

    @Test
    fun openSessionIsHeldBackAndCheckpointMovesToItsStart() {
        val r = sessionize(listOf(Resumed("a", 1_000), Paused("a", 4_000), Resumed("b", 4_100)), now = 50_000, skip = none)
        assertEquals(listOf(AppSession("a", 1_000, 4_000)), r.sessions)
        assertEquals(4_100, r.nextCheckpoint)
    }

    @Test
    fun recentPauseKeepsSessionOpenUntilTheGapPasses() {
        val held = sessionize(listOf(Resumed("a", 0), Paused("a", 10_000)), now = 12_000, skip = none)
        assertEquals(emptyList<AppSession>(), held.sessions)
        assertEquals(0, held.nextCheckpoint)

        val closed = sessionize(listOf(Resumed("a", 0), Paused("a", 10_000)), now = 20_000, skip = none)
        assertEquals(listOf(AppSession("a", 0, 10_000)), closed.sessions)
    }

    @Test
    fun skippedAppsAndBlipsAreDropped() {
        val r = sessionize(
            listOf(
                Resumed("launcher", 0), Paused("launcher", 9_000),
                Resumed("a", 9_100), Paused("a", 10_000),     // 0.9 s blip
                Resumed("b", 10_100), Paused("b", 40_000),
            ),
            now = 60_000, skip = setOf("launcher"),
        )
        assertEquals(listOf(AppSession("b", 10_100, 40_000)), r.sessions)
    }
}
