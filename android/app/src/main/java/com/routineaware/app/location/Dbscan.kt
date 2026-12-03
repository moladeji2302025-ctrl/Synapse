package com.routineaware.app.location

import kotlin.math.PI
import kotlin.math.asin
import kotlin.math.cos
import kotlin.math.floor
import kotlin.math.max
import kotlin.math.min
import kotlin.math.sin
import kotlin.math.sqrt

data class GeoPoint(val lat: Double, val lon: Double)

/** A dense group of readings: a place the user stays at. */
data class Cluster(val lat: Double, val lon: Double, val radiusM: Double, val size: Int)

private const val EARTH_M = 6_371_000.0

/** Great-circle distance in metres. */
fun distanceM(aLat: Double, aLon: Double, bLat: Double, bLon: Double): Double {
    val dLat = (bLat - aLat) * PI / 180
    val dLon = (bLon - aLon) * PI / 180
    val h = sin(dLat / 2) * sin(dLat / 2) +
        cos(aLat * PI / 180) * cos(bLat * PI / 180) * sin(dLon / 2) * sin(dLon / 2)
    return 2 * EARTH_M * asin(min(1.0, sqrt(h)))
}

/**
 * DBSCAN (Ester et al., 1996; Schubert et al., 2017) over location readings, with the FYP's
 * fixed parameters: eps 50 m, minPts 5. Points are projected to local metres, and a grid of
 * eps-sized cells limits each neighbour search to the 3 x 3 cells around a point.
 *
 * A cluster's radius is the distance from its centre that covers 90% of its points, kept
 * between 30 m and 300 m, so one stray reading at the edge does not inflate the place.
 */
fun dbscan(points: List<GeoPoint>, epsM: Double = 50.0, minPts: Int = 5): List<Cluster> {
    if (points.isEmpty()) return emptyList()
    val lat0 = points.sumOf { it.lat } / points.size
    val lon0 = points.sumOf { it.lon } / points.size
    val mPerDegLat = PI / 180 * EARTH_M
    val mPerDegLon = mPerDegLat * cos(lat0 * PI / 180)
    val xs = DoubleArray(points.size) { (points[it].lon - lon0) * mPerDegLon }
    val ys = DoubleArray(points.size) { (points[it].lat - lat0) * mPerDegLat }

    fun cell(i: Int) = Pair(floor(xs[i] / epsM).toLong(), floor(ys[i] / epsM).toLong())
    val grid = HashMap<Pair<Long, Long>, MutableList<Int>>()
    for (i in points.indices) grid.getOrPut(cell(i)) { mutableListOf() }.add(i)

    val eps2 = epsM * epsM
    fun neighbours(i: Int): List<Int> {
        val (cx, cy) = cell(i)
        val out = ArrayList<Int>()
        for (dx in -1L..1L) for (dy in -1L..1L) {
            grid[Pair(cx + dx, cy + dy)]?.forEach { j ->
                val ddx = xs[i] - xs[j]
                val ddy = ys[i] - ys[j]
                if (ddx * ddx + ddy * ddy <= eps2) out += j
            }
        }
        return out
    }

    val unvisited = -2
    val noise = -1
    val label = IntArray(points.size) { unvisited }
    var clusterCount = 0
    for (i in points.indices) {
        if (label[i] != unvisited) continue
        val seeds = neighbours(i)
        if (seeds.size < minPts) {
            label[i] = noise
            continue
        }
        val c = clusterCount++
        label[i] = c
        val queue = ArrayDeque(seeds)
        while (queue.isNotEmpty()) {
            val j = queue.removeFirst()
            if (label[j] == noise) label[j] = c          // border point
            if (label[j] != unvisited) continue
            label[j] = c
            val more = neighbours(j)
            if (more.size >= minPts) queue.addAll(more)  // core point: keep expanding
        }
    }

    return (0 until clusterCount).map { c ->
        val members = points.indices.filter { label[it] == c }
        val mx = members.sumOf { xs[it] } / members.size
        val my = members.sumOf { ys[it] } / members.size
        val dists = members.map { sqrt((xs[it] - mx) * (xs[it] - mx) + (ys[it] - my) * (ys[it] - my)) }.sorted()
        val p90 = dists[min(dists.size - 1, (dists.size * 0.9).toInt())]
        Cluster(
            lat = lat0 + my / mPerDegLat,
            lon = lon0 + mx / mPerDegLon,
            radiusM = min(300.0, max(30.0, p90)),
            size = members.size,
        )
    }
}

/**
 * Keeps place ids (and the names the user gave them) stable when clustering is re-run.
 * Each cluster takes over the nearest existing place within [matchM]; the rest become new
 * places. Existing places that no cluster matches are kept as they are.
 */
fun matchPlaces(
    existing: List<Place>,
    clusters: List<Cluster>,
    now: Long,
    matchM: Double = 100.0,
    newId: () -> String,
): List<Place> {
    val free = existing.toMutableList()
    val changed = mutableListOf<Place>()
    for (c in clusters.sortedByDescending { it.size }) {
        val nearest = free.minByOrNull { distanceM(it.lat, it.lon, c.lat, c.lon) }
        if (nearest != null && distanceM(nearest.lat, nearest.lon, c.lat, c.lon) <= matchM) {
            free.remove(nearest)
            val moved = distanceM(nearest.lat, nearest.lon, c.lat, c.lon) > 1.0 ||
                kotlin.math.abs(nearest.radiusM - c.radiusM) > 1.0
            if (moved) {
                changed += nearest.copy(lat = c.lat, lon = c.lon, radiusM = c.radiusM, updatedAt = now, uploaded = false)
            }
        } else {
            changed += Place(newId(), null, c.lat, c.lon, c.radiusM, updatedAt = now, uploaded = false)
        }
    }
    return changed
}
