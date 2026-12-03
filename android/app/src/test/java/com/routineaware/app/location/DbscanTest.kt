package com.routineaware.app.location

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class DbscanTest {
    // About 1 m of latitude, in degrees.
    private val m = 1.0 / 111_195.0

    private fun blob(lat: Double, lon: Double, n: Int, spreadM: Double) =
        (0 until n).map { i ->
            val a = i * 2.399963   // golden-angle spiral: evenly spread, deterministic
            val r = spreadM * kotlin.math.sqrt((i + 0.5) / n)
            GeoPoint(lat + r * kotlin.math.sin(a) * m, lon + r * kotlin.math.cos(a) * m)
        }

    @Test
    fun twoSeparatePlacesAndNoiseGiveTwoClusters() {
        val hall = blob(6.6720, 3.1580, 20, 20.0)
        val library = blob(6.6760, 3.1620, 15, 25.0)       // about 600 m away
        val strays = listOf(GeoPoint(6.6800, 3.1500), GeoPoint(6.6650, 3.1700))
        val clusters = dbscan(hall + library + strays)
        assertEquals(2, clusters.size)
        assertEquals(setOf(20, 15), clusters.map { it.size }.toSet())
        val h = clusters.first { it.size == 20 }
        assertTrue(distanceM(h.lat, h.lon, 6.6720, 3.1580) < 10)
        assertTrue(h.radiusM in 30.0..300.0)
    }

    @Test
    fun fewerThanMinPtsIsNoise() {
        assertEquals(0, dbscan(blob(6.67, 3.15, 4, 10.0)).size)
    }

    @Test
    fun aLineOfPointsChainsIntoOneCluster() {
        // 30 points 20 m apart: each sees its neighbours within 50 m, so density connects them.
        val line = (0 until 30).map { GeoPoint(6.67 + it * 20 * m, 3.15) }
        assertEquals(1, dbscan(line, minPts = 3).size)
    }

    @Test
    fun reclusteringKeepsIdsAndNames() {
        val named = Place("p1", "Library", 6.6760, 3.1620, 40.0, updatedAt = 1, uploaded = true)
        val moved = Cluster(6.6760 + 10 * m, 3.1620, 45.0, 30)
        val fresh = Cluster(6.7000, 3.2000, 50.0, 10)
        var n = 0
        val changed = matchPlaces(listOf(named), listOf(moved, fresh), now = 99) { "new${n++}" }
        val kept = changed.first { it.id == "p1" }
        assertEquals("Library", kept.label)
        assertEquals(false, kept.uploaded)
        val added = changed.first { it.id == "new0" }
        assertNull(added.label)
        assertEquals(2, changed.size)
    }

    @Test
    fun unchangedPlaceIsNotRewritten() {
        val p = Place("p1", "Hall", 6.67, 3.15, 40.0, updatedAt = 1, uploaded = true)
        val same = Cluster(6.67, 3.15, 40.0, 12)
        assertEquals(emptyList<Place>(), matchPlaces(listOf(p), listOf(same), now = 2) { "x" })
    }
}
