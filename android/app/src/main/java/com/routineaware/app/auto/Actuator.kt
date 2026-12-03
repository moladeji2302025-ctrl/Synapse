package com.routineaware.app.auto

import android.app.NotificationManager
import android.content.Context
import android.media.AudioManager
import com.routineaware.app.learn.TaskAction

/**
 * Marks the moments when the app itself changes a setting, so the collector can tag the
 * resulting broadcast `by: app` and the task learner never learns from the app's own actions.
 */
object SelfChange {
    @Volatile private var until = 0L

    fun mark(now: Long = System.currentTimeMillis()) {
        until = now + WINDOW_MS
    }

    fun isOurs(now: Long = System.currentTimeMillis()) = now <= until

    private const val WINDOW_MS = 15_000L
}

/**
 * Applies the five task actions through official Android APIs. Changing Do Not Disturb or the
 * ringer needs the user's "Do Not Disturb access" grant (notification policy access).
 */
class Actuator(context: Context) {
    private val nm = context.getSystemService(NotificationManager::class.java)
    private val am = context.getSystemService(AudioManager::class.java)

    fun canAct(): Boolean = nm.isNotificationPolicyAccessGranted

    fun inEffect(action: TaskAction): Boolean = when (action) {
        TaskAction.DND_ON -> nm.currentInterruptionFilter != NotificationManager.INTERRUPTION_FILTER_ALL
        TaskAction.DND_OFF -> nm.currentInterruptionFilter == NotificationManager.INTERRUPTION_FILTER_ALL
        TaskAction.RINGER_SILENT -> am.ringerMode == AudioManager.RINGER_MODE_SILENT
        TaskAction.RINGER_VIBRATE -> am.ringerMode == AudioManager.RINGER_MODE_VIBRATE
        TaskAction.RINGER_NORMAL -> am.ringerMode == AudioManager.RINGER_MODE_NORMAL
    }

    /** The state to return to on undo: (interruption filter, ringer mode). */
    fun snapshot(): Pair<Int, Int> = nm.currentInterruptionFilter to am.ringerMode

    fun apply(action: TaskAction): Boolean = try {
        SelfChange.mark()
        when (action) {
            TaskAction.DND_ON -> nm.setInterruptionFilter(NotificationManager.INTERRUPTION_FILTER_PRIORITY)
            TaskAction.DND_OFF -> nm.setInterruptionFilter(NotificationManager.INTERRUPTION_FILTER_ALL)
            TaskAction.RINGER_SILENT -> am.ringerMode = AudioManager.RINGER_MODE_SILENT
            TaskAction.RINGER_VIBRATE -> am.ringerMode = AudioManager.RINGER_MODE_VIBRATE
            TaskAction.RINGER_NORMAL -> am.ringerMode = AudioManager.RINGER_MODE_NORMAL
        }
        true
    } catch (e: SecurityException) {
        false
    }

    /** Puts back only what [action] changed. */
    fun restore(action: TaskAction, filter: Int?, ringer: Int?): Boolean = try {
        SelfChange.mark()
        when (action) {
            TaskAction.DND_ON, TaskAction.DND_OFF -> filter?.let { nm.setInterruptionFilter(it) }
            else -> ringer?.let { am.ringerMode = it }
        }
        true
    } catch (e: SecurityException) {
        false
    }
}
