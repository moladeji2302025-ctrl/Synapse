package com.routineaware.app

import android.content.Context
import com.routineaware.app.collect.CollectorService
import com.routineaware.app.data.ConsentCategory
import com.routineaware.app.net.Session
import com.routineaware.app.sync.Sync
import com.routineaware.app.sync.UploadWorker
import java.io.File
import java.io.IOException

/** What the screens can do. Kept here so the rules around consent live in one place. */
object Actions {

    suspend fun onSignedIn(context: Context, session: Session) {
        val g = context.graph
        if (g.session.lastUserId != null && g.session.lastUserId != session.userId) {
            // A different person on this phone: nothing of the previous user's carries over.
            wipeLocal(context)
            g.session.resetDeviceId()
        }
        g.session.save(session)
        CollectorService.sync(context)
        UploadWorker.now(context)
    }

    /**
     * Switching a category off stops it at once and removes its events still waiting on the
     * phone; what was already uploaded stays until the user deletes it.
     */
    suspend fun setConsent(context: Context, category: ConsentCategory, enabled: Boolean) {
        val g = context.graph
        g.consent.set(category, enabled)
        if (!enabled) g.db.events().deleteCategory(category.key)
        when (category) {
            ConsentCategory.APP_USE -> if (enabled) g.usage.startFromNow() else g.usage.reset()
            ConsentCategory.LOCATION -> if (!enabled) g.places.stop()
            ConsentCategory.CALENDAR -> if (!enabled) g.calendar.reset()
            else -> Unit
        }
        CollectorService.sync(context)
        UploadWorker.now(context)
    }

    suspend fun signOut(context: Context) {
        val g = context.graph
        // The other devices see this phone go offline at once (full build; best effort).
        if (BuildConfig.FULL) runCatching { g.presence.goOffline() }
        wipeLocal(context)
        g.session.save(null)
        CollectorService.sync(context)
    }

    /** Writes a copy of everything held about the user, on the server and on the phone. */
    suspend fun exportData(context: Context): File {
        val g = context.graph
        val session = Sync(g).freshSession() ?: throw IOException("Not signed in")
        return g.exporter.export(session).also(g.exporter::share)
    }

    /**
     * Deletes the account with all of its server rows, then everything on the phone. If the
     * server cannot be reached nothing is deleted, so the student can try again rather than
     * be left with server data and no account on the phone to delete it from.
     */
    suspend fun deleteEverything(context: Context) {
        val g = context.graph
        Sync(g).freshSession()?.let { g.api.deleteAccount(it) }
        wipeLocal(context)
        g.session.save(null)
        CollectorService.sync(context)
    }

    private suspend fun wipeLocal(context: Context) {
        val g = context.graph
        g.consent.clear()
        g.usage.reset()
        g.places.wipe()
        g.calendar.reset()
        g.db.events().deleteAll()
        g.db.learned().deleteRoutines()
        g.db.learned().deleteTasks()
        g.db.learned().deleteLog()
        g.learner.reset()
        g.engine.reset()
        if (BuildConfig.FULL) { g.wide.reset(); g.wideSync.reset(); g.replanner.reset(); g.briefs.reset() }
        g.planner.reset()
        g.study.reset()
        g.session.clearUploadMark()
    }
}
