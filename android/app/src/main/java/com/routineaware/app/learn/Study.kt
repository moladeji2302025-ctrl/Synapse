package com.routineaware.app.learn

import android.content.Context
import java.time.LocalDate
import java.time.ZoneId
import java.time.temporal.ChronoUnit
import java.util.UUID
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow

/**
 * The six-week study schedule (FYP definition, "Study design").
 *
 * Days 1 to 21 observe and learn: the app records, but plans and tasks are not shown and
 * nothing is automated. From day 22 the plan is shown each morning, and learned tasks run at
 * their earned level on about half of the days, chosen at random per student and day; on the
 * other days they are withheld, so each student's own days form the comparison.
 *
 * Outside study mode everything is shown and automation runs every day.
 */
class Study(context: Context) {
    private val prefs = context.getSharedPreferences("study", Context.MODE_PRIVATE)
    private val _state = MutableStateFlow(read())
    val state: StateFlow<State> = _state.asStateFlow()

    data class State(val enabled: Boolean, val startEpochDay: Long)

    private fun read() = State(prefs.getBoolean(KEY_ON, false), prefs.getLong(KEY_START, 0L))

    fun setEnabled(on: Boolean, today: LocalDate = LocalDate.now()) {
        val edit = prefs.edit().putBoolean(KEY_ON, on)
        if (on) edit.putLong(KEY_START, today.toEpochDay())
        edit.apply()
        _state.value = read()
    }

    /** Day 1 is the day study mode was turned on; null outside study mode. */
    fun day(date: LocalDate): Int? {
        val s = _state.value
        if (!s.enabled) return null
        return (ChronoUnit.DAYS.between(LocalDate.ofEpochDay(s.startEpochDay), date) + 1).toInt()
    }

    /** Plans and learned tasks are visible. */
    fun showsLearning(date: LocalDate): Boolean = day(date)?.let { it > OBSERVE_DAYS } ?: true

    /** Learned tasks may act today. */
    fun automationOn(userId: String?, date: LocalDate): Boolean {
        val d = day(date) ?: return true
        if (d <= OBSERVE_DAYS) return false
        return isAutomationDay(userId.orEmpty(), date)
    }

    fun reset() {
        prefs.edit().clear().apply()
        _state.value = read()
    }

    companion object {
        const val OBSERVE_DAYS = 21
        private const val KEY_ON = "enabled"
        private const val KEY_START = "start"

        /** About half the days, fixed per student and date so it can be checked afterwards. */
        fun isAutomationDay(userId: String, date: LocalDate): Boolean =
            UUID.nameUUIDFromBytes("automation|$userId|$date".toByteArray()).leastSignificantBits and 1L == 0L

        fun today(zone: ZoneId = ZoneId.systemDefault()): LocalDate = LocalDate.now(zone)
    }
}
