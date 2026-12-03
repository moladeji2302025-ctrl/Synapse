package com.routineaware.app.collect

import android.app.AppOpsManager
import android.app.usage.UsageEvents
import android.app.usage.UsageStatsManager
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.os.Process
import com.routineaware.app.data.ConsentCategory
import com.routineaware.app.data.ConsentStore
import com.routineaware.app.data.Recorder
import java.util.UUID
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock
import kotlinx.serialization.json.buildJsonObject
import kotlinx.serialization.json.put

/**
 * Reads foreground app use from UsageStatsManager into sessions. Reads only while app_use
 * consent is on and usage access is granted, and only from the moment consent was given.
 */
class UsageCollector(
    private val context: Context,
    private val consent: ConsentStore,
    private val recorder: Recorder,
) {
    private val prefs = context.getSharedPreferences("usage", Context.MODE_PRIVATE)
    private val lock = Mutex()

    fun hasAccess(): Boolean {
        val ops = context.getSystemService(AppOpsManager::class.java)
        val mode = ops.unsafeCheckOpNoThrow(
            AppOpsManager.OPSTR_GET_USAGE_STATS, Process.myUid(), context.packageName,
        )
        return mode == AppOpsManager.MODE_ALLOWED
    }

    /** Called when app_use is switched on: reading starts now, never from earlier history. */
    fun startFromNow() {
        prefs.edit().putLong(KEY_CHECKPOINT, System.currentTimeMillis()).apply()
    }

    fun reset() {
        prefs.edit().remove(KEY_CHECKPOINT).apply()
    }

    suspend fun poll() = lock.withLock {
        if (!consent.isEnabled(ConsentCategory.APP_USE) || !hasAccess()) return@withLock
        val now = System.currentTimeMillis()
        val from = prefs.getLong(KEY_CHECKPOINT, -1L).takeIf { it > 0 } ?: run {
            startFromNow()
            return@withLock
        }

        val usm = context.getSystemService(UsageStatsManager::class.java)
        val events = usm.queryEvents(from, now)
        val signals = mutableListOf<UsageSignal>()
        val e = UsageEvents.Event()
        while (events.hasNextEvent()) {
            events.getNextEvent(e)
            when (e.eventType) {
                UsageEvents.Event.ACTIVITY_RESUMED -> signals += UsageSignal.Resumed(e.packageName, e.timeStamp)
                UsageEvents.Event.ACTIVITY_PAUSED -> signals += UsageSignal.Paused(e.packageName, e.timeStamp)
                UsageEvents.Event.SCREEN_NON_INTERACTIVE -> signals += UsageSignal.ScreenOff(e.timeStamp)
            }
        }

        val result = sessionize(signals, now, skip = skipped())
        for (s in result.sessions) {
            recorder.record(
                category = ConsentCategory.APP_USE,
                type = "app_use",
                ts = s.start,
                app = s.pkg,
                payload = buildJsonObject {
                    put("package", s.pkg)
                    put("started", s.start)
                    put("ended", s.end)
                    put("duration_s", (s.end - s.start) / 1000)
                },
                // Same session read twice gives the same id, so it is stored and uploaded once.
                id = UUID.nameUUIDFromBytes("app_use|${s.pkg}|${s.start}".toByteArray()).toString(),
            )
        }
        prefs.edit().putLong(KEY_CHECKPOINT, result.nextCheckpoint).apply()
    }

    private fun skipped(): Set<String> {
        val home = Intent(Intent.ACTION_MAIN).addCategory(Intent.CATEGORY_HOME)
        val launchers = context.packageManager
            .queryIntentActivities(home, PackageManager.MATCH_DEFAULT_ONLY)
            .map { it.activityInfo.packageName }
        return launchers.toSet() + context.packageName + "com.android.systemui"
    }

    private companion object {
        const val KEY_CHECKPOINT = "checkpoint"
    }
}
