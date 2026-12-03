package com.routineaware.app

import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.content.Context
import android.content.Intent
import com.routineaware.app.ui.MainActivity

object Notifications {
    const val CHANNEL_RECORDING = "recording"
    const val ID_RECORDING = 1

    fun createChannel(context: Context) {
        val channel = NotificationChannel(
            CHANNEL_RECORDING,
            context.getString(R.string.recording),
            NotificationManager.IMPORTANCE_LOW,
        )
        context.getSystemService(NotificationManager::class.java).createNotificationChannel(channel)
    }

    /** The persistent notice shown for as long as anything is being recorded. */
    fun recording(context: Context, categories: List<String>): Notification {
        val open = PendingIntent.getActivity(
            context, 0,
            Intent(context, MainActivity::class.java),
            PendingIntent.FLAG_IMMUTABLE,
        )
        return Notification.Builder(context, CHANNEL_RECORDING)
            .setSmallIcon(android.R.drawable.ic_menu_recent_history)
            .setContentTitle(context.getString(R.string.recording))
            .setContentText(categories.joinToString(" · "))
            .setContentIntent(open)
            .setOngoing(true)
            .build()
    }
}
