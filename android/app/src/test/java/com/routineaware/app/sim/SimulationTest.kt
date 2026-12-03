package com.routineaware.app.sim

import com.routineaware.app.sim.Simulation.Policy
import java.io.File
import java.util.Locale
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test

/**
 * Runs the simulation grid and writes its results to app/build/reports/simulation/ as CSV
 * (tasks.csv per run, tasks_summary.csv and autonomy.csv averaged), for Chapter Four. The
 * assertions are the acceptance levels set for the learner before the study.
 */
class SimulationTest {
    private val out = File("build/reports/simulation").apply { mkdirs() }
    private val noises = listOf(0.0, 0.1, 0.2, 0.3, 0.4)
    private val seeds = 1L..20L

    private fun f(x: Double) = String.format(Locale.ROOT, "%.3f", x)

    @Test
    fun taskRulesAreRecoveredUnderNoise() {
        val runs = StringBuilder("noise,seed,learned,matched_learned,matched_truth,precision,recall,found\n")
        val summary = StringBuilder("noise,runs,mean_precision,mean_recall,min_recall,lecture_dnd,library_vibrate,night_dnd,morning_dnd_off\n")
        val meanRecall = HashMap<Double, Double>()
        val meanPrecision = HashMap<Double, Double>()
        for (noise in noises) {
            val results = seeds.map { seed ->
                val w = Simulation.simulate(noise, seed)
                Simulation.recovery(w, Simulation.learn(w)).also { r ->
                    runs.append("${f(noise)},$seed,${r.learned},${r.matchedLearned},${r.matchedTruth},")
                        .append("${f(r.precision)},${f(r.recall)},${r.found.sorted().joinToString(";")}\n")
                }
            }
            meanPrecision[noise] = results.map { it.precision }.average()
            meanRecall[noise] = results.map { it.recall }.average()
            val perRule = Simulation.truth.map { t -> results.count { t.name in it.found }.toDouble() / results.size }
            summary.append("${f(noise)},${results.size},${f(meanPrecision.getValue(noise))},${f(meanRecall.getValue(noise))},")
                .append("${f(results.minOf { it.recall })},${perRule.joinToString(",") { f(it) }}\n")
        }
        File(out, "tasks.csv").writeText(runs.toString())
        File(out, "tasks_summary.csv").writeText(summary.toString())
        println(summary)

        assertEquals("noise-free recall", 1.0, meanRecall.getValue(0.0), 1e-9)
        assertEquals("noise-free precision", 1.0, meanPrecision.getValue(0.0), 1e-9)
        assertTrue("recall at 0.2 = ${meanRecall[0.2]}", meanRecall.getValue(0.2) >= 0.9)
        assertTrue("precision at 0.2 = ${meanPrecision[0.2]}", meanPrecision.getValue(0.2) >= 0.8)
    }

    @Test
    fun earnedAutonomyAgainstBaselines() {
        val wantRates = listOf(0.95, 0.8, 0.5, 0.2)
        val csv = StringBuilder("policy,want_rate,episodes,runs,taps_per_wanted,automated_share,wrong_per_unwanted\n")
        val table = HashMap<Pair<Policy, Double>, List<Double>>()
        for (policy in Policy.entries) for (rate in wantRates) {
            val rs = (1L..200L).map { Simulation.autonomy(policy, rate, episodes = 56, seed = it) }
            val row = listOf(
                rs.map { it.tapsPerWanted }.average(),
                rs.map { it.automatedShare }.average(),
                rs.map { it.wrongPerUnwanted }.average(),
            )
            table[policy to rate] = row
            csv.append("${policy.name.lowercase()},${f(rate)},56,${rs.size},${row.joinToString(",") { f(it) }}\n")
        }
        File(out, "autonomy.csv").writeText(csv.toString())
        println(csv)

        fun get(p: Policy, rate: Double, i: Int) = table.getValue(p to rate)[i]
        // A task the student nearly always wants ends up mostly automated...
        assertTrue(get(Policy.EARNED, 0.95, 1) > 0.5)
        // ...while one they rarely want is almost never run against their wishes, unlike a fixed threshold.
        assertTrue(get(Policy.EARNED, 0.2, 2) < 0.05)
        assertTrue(get(Policy.EARNED, 0.2, 2) < get(Policy.FIXED_THRESHOLD, 0.2, 2))
        assertTrue(get(Policy.EARNED, 0.5, 2) < get(Policy.FIXED_THRESHOLD, 0.5, 2))
    }
}
