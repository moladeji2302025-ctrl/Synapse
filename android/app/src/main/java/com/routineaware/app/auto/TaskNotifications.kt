package com.routineaware.app.auto

import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.content.Context
import android.content.Intent
import android.graphics.drawable.Icon
import android.provider.Settings
import com.routineaware.app.R
import com.routineaware.app.learn.TaskAction

enum class Response { ACCEPT, REJECT, CANCEL, UNDO }

/** The notifications the rule engine shows, with their buttons. */
object TaskNotifications {
    private const val CHANNEL_TASKS = "tasks"
    private const val CHANNEL_SUGGESTIONS = "suggestions"
    private const val ID_ACCESS = 2

    fun createChannels(context: Context) {
        val nm = context.getSystemService(NotificationManager::class.java)
        nm.createNotificationChannel(
            NotificationChannel(CHANNEL_TASKS, context.getString(R.string.channel_tasks), NotificationManager.IMPORTANCE_HIGH)
                // The app plays its own soft chime instead of the system sound.
                .apply { setSound(null, null) }
        )
        nm.createNotificationChannel(
            NotificationChannel(CHANNEL_SUGGESTIONS, context.getString(R.string.channel_suggestions), NotificationManager.IMPORTANCE_DEFAULT)
                .apply { setSound(null, null) }
        )
    }

    fun actionLabel(context: Context, action: TaskAction): String = context.getString(
        when (action) {
            TaskAction.DND_ON -> R.string.act_dnd_on
            TaskAction.DND_OFF -> R.string.act_dnd_off
            TaskAction.RINGER_SILENT -> R.string.act_ringer_silent
            TaskAction.RINGER_VIBRATE -> R.string.act_ringer_vibrate
            TaskAction.RINGER_NORMAL -> R.string.act_ringer_normal
        }
    )

    fun suggest(context: Context, ruleId: String, action: TaskAction) = post(
        context, ruleId, CHANNEL_SUGGESTIONS, actionLabel(context, action), null,
        listOf(R.string.btn_turn_on to Response.ACCEPT, R.string.btn_not_now to Response.REJECT),
    )

    fun ask(context: Context, ruleId: String, action: TaskAction) = post(
        context, ruleId, CHANNEL_TASKS, actionLabel(context, action) + "?", null,
        listOf(R.string.btn_yes to Response.ACCEPT, R.string.btn_not_now to Response.REJECT),
    )

    fun announce(context: Context, ruleId: String, action: TaskAction) = post(
        context, ruleId, CHANNEL_TASKS, actionLabel(context, action),
        context.getString(R.string.in_30_seconds),
        listOf(R.string.cancel to Response.CANCEL),
    )

    fun done(context: Context, ruleId: String, action: TaskAction, undoMs: Long) = post(
        context, ruleId, CHANNEL_SUGGESTIONS, actionLabel(context, action), null,
        listOf(R.string.btn_undo to Response.UNDO), timeoutMs = undoMs,
    )

    fun cancel(context: Context, ruleId: String) {
        context.getSystemService(NotificationManager::class.java).cancel(ruleId.hashCode())
    }

    /** Shown when a task should act but Do Not Disturb access has not been granted. */
    fun needsAccess(context: Context) {
        val open = PendingIntent.getActivity(
            context, ID_ACCESS,
            Intent(Settings.ACTION_NOTIFICATION_POLICY_ACCESS_SETTINGS).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK),
            PendingIntent.FLAG_IMMUTABLE,
        )
        val n = Notification.Builder(context, CHANNEL_TASKS)
            .setSmallIcon(android.R.drawable.ic_lock_silent_mode)
            .setContentTitle(context.getString(R.string.dnd_access))
            .setContentIntent(open)
            .setAutoCancel(true)
            .build()
        context.getSystemService(NotificationManager::class.java).notify(ID_ACCESS, n)
    }

    private fun post(
        context: Context,
        ruleId: String,
        channel: String,
        title: String,
        text: String?,
        buttons: List<Pair<Int, Response>>,
        timeoutMs: Long? = null,
    ) {
        val b = Notification.Builder(context, channel)
            .setSmallIcon(android.R.drawable.ic_lock_silent_mode)
            .setContentTitle(title)
            .setAutoCancel(true)
        text?.let { b.setContentText(it) }
        timeoutMs?.let { b.setTimeoutAfter(it) }
        for ((label, response) in buttons) {
            val intent = Intent(context, ActionReceiver::class.java)
                .putExtra(ActionReceiver.EXTRA_RULE, ruleId)
                .putExtra(ActionReceiver.EXTRA_RESPONSE, response.name)
            val pi = PendingIntent.getBroadcast(
                context, (ruleId + response.name).hashCode(), intent,
                PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT,
            )
            b.addAction(Notification.Action.Builder(null as Icon?, context.getString(label), pi).build())
        }
        context.getSystemService(NotificationManager::class.java).notify(ruleId.hashCode(), b.build())
    }
}
