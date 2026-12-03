package com.routineaware.app.wide

import java.time.Instant
import java.time.ZoneOffset
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

/** Online state and "last seen" wording, as the other devices show this one. */
class DevicePresenceTest {
    private val now = Instant.parse("2027-03-10T15:00:00Z")
    private fun device(seenMin: Long?, untilMin: Long?) = DeviceStatus(
        "d", "DESKTOP-A1", "pc", seenMin?.let { now.plusSeconds(it * 60) }, untilMin?.let { now.plusSeconds(it * 60) },
    )
    private fun label(d: DeviceStatus) = DevicePresence.label(d, now, ZoneOffset.UTC)

    @Test fun onlineUntilItsTimeRunsOut() {
        assertTrue(device(-1, 2).online(now))
        assertFalse(device(-3, -1).online(now))
        assertFalse(device(null, null).online(now))
    }

    @Test fun labels() {
        assertEquals("Online", label(device(-1, 2)))
        assertEquals("Last seen 13:00", label(device(-120, -115)))
        assertEquals("Last seen yesterday 15:00", label(device(-24 * 60, -24 * 60 + 5)))
        assertTrue(label(device(-7 * 24 * 60, -7 * 24 * 60)).startsWith("Last seen 3 "))
        assertEquals("Not seen yet", label(device(null, null)))
    }
}
