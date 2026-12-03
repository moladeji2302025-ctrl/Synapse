package com.routineaware.app.edition

import android.app.Notification
import android.content.ComponentName
import android.media.session.MediaController
import android.media.session.MediaSessionManager
import android.media.session.PlaybackState
import android.service.notification.NotificationListenerService
import android.service.notification.StatusBarNotification
import com.routineaware.app.data.ConsentCategory
import com.routineaware.app.graph
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import kotlinx.coroutines.launch
import kotlinx.serialization.json.buildJsonObject
import kotlinx.serialization.json.put

/**
 * Notification access (full build). Records which app posted a notification and when
 * (Notifications), and the text only if "Notification text" is also on, with digit runs of four
 * or more (codes) removed. Ongoing, group-summary and the app's own notifications are skipped,
 * as are notifications marked secret. Media sessions give the playing app and its state
 * (Media playing), never the title.
 */
class NotificationWatcher : NotificationListenerService() {
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.Default)
    private var sessions: MediaSessionManager.OnActiveSessionsChangedListener? = null
    private val callbacks = mutableMapOf<String, MediaController.Callback>()
    private val lastState = mutableMapOf<String, String>()

    override fun onListenerConnected() {
        val msm = getSystemService(MediaSessionManager::class.java)
        val me = ComponentName(this, NotificationWatcher::class.java)
        val l = MediaSessionManager.OnActiveSessionsChangedListener { list -> watch(list.orEmpty()) }
        runCatching {
            msm.addOnActiveSessionsChangedListener(l, me)
            sessions = l
            watch(msm.getActiveSessions(me))
        }
    }

    private fun watch(controllers: List<MediaController>) {
        for (c in controllers) {
            if (c.packageName in callbacks) continue
            val cb = object : MediaController.Callback() {
                override fun onPlaybackStateChanged(state: PlaybackState?) {
                    val s = when (state?.state) {
                        PlaybackState.STATE_PLAYING -> "playing"
                        PlaybackState.STATE_PAUSED -> "paused"
                        PlaybackState.STATE_STOPPED -> "stopped"
                        else -> return
                    }
                    if (lastState[c.packageName] == s) return
                    lastState[c.packageName] = s
                    val ts = System.currentTimeMillis()
                    scope.launch {
                        graph.recorder.record(ConsentCategory.MEDIA, "media", ts, c.packageName, buildJsonObject { put("state", s) })
                    }
                }
            }
            c.registerCallback(cb)
            callbacks[c.packageName] = cb
        }
    }

    override fun onNotificationPosted(sbn: StatusBarNotification) {
        val n = sbn.notification
        if (sbn.packageName == packageName || sbn.isOngoing || n.flags and Notification.FLAG_GROUP_SUMMARY != 0) return
        if (n.visibility == Notification.VISIBILITY_SECRET) return
        val ts = sbn.postTime
        scope.launch {
            graph.recorder.record(ConsentCategory.NOTIFICATIONS_META, "notification", ts, sbn.packageName,
                buildJsonObject { n.category?.let { put("kind", it) } })
            val text = listOfNotNull(
                n.extras.getCharSequence(Notification.EXTRA_TITLE)?.toString(),
                n.extras.getCharSequence(Notification.EXTRA_TEXT)?.toString(),
            ).joinToString(" · ").replace(Regex("\\d{4,}"), "•••").take(300)
            if (text.isNotBlank()) {
                graph.recorder.record(ConsentCategory.NOTIFICATIONS_TEXT, "notification", ts, sbn.packageName,
                    buildJsonObject { put("text", text) })
            }
        }
    }

    private val graph get() = applicationContext.graph

    override fun onDestroy() {
        scope.cancel()
        super.onDestroy()
    }
}
