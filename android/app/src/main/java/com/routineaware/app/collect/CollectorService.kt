package com.routineaware.app.collect

import com.routineaware.app.BuildConfig
import com.routineaware.app.edition.Edition

import android.app.NotificationManager
import android.app.Service
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.content.pm.ServiceInfo
import android.media.AudioManager
import android.os.BatteryManager
import android.os.Build
import android.os.IBinder
import android.os.Looper
import androidx.core.content.ContextCompat
import com.google.android.gms.location.LocationCallback
import com.google.android.gms.location.LocationRequest
import com.google.android.gms.location.LocationResult
import com.google.android.gms.location.LocationServices
import com.google.android.gms.location.Priority
import com.routineaware.app.Notifications
import com.routineaware.app.Permissions
import com.routineaware.app.auto.SelfChange
import com.routineaware.app.learn.TaskAction
import com.routineaware.app.data.ConsentCategory
import com.routineaware.app.graph
import com.routineaware.app.sync.UploadWorker
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import kotlinx.coroutines.delay
import kotlinx.coroutines.isActive
import kotlinx.coroutines.launch
import kotlinx.serialization.json.buildJsonObject
import kotlinx.serialization.json.put

/**
 * Foreground service that listens for the broadcasts Android only delivers to running
 * receivers (Do Not Disturb, ringer, charger), takes location readings while location is on,
 * and reads app use and the calendar on a timer. Its notification
 * stays up for as long as it runs, so recording is always visible.
 */
class CollectorService : Service() {
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.Default)
    private var lastInterruption: Pair<String, String>? = null
    private var registered = false

    private val receiver = object : BroadcastReceiver() {
        override fun onReceive(context: Context, intent: Intent) {
            when (intent.action) {
                NotificationManager.ACTION_INTERRUPTION_FILTER_CHANGED -> onInterruption("filter")
                AudioManager.RINGER_MODE_CHANGED_ACTION -> onInterruption("ringer")
                Intent.ACTION_POWER_CONNECTED -> onPower(true)
                Intent.ACTION_POWER_DISCONNECTED -> onPower(false)
            }
        }
    }

    override fun onBind(intent: Intent?): IBinder? = null

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        val g = graph
        val active = ConsentCategory.available.filter(g.consent::isEnabled)
        if (g.session.current == null || active.isEmpty()) {
            stopSelf()
            return START_NOT_STICKY
        }
        val notification = Notifications.recording(this, active.map { getString(it.label) })
        val wantLocation = g.consent.isEnabled(ConsentCategory.LOCATION) && Permissions.hasLocation(this)
        goForeground(notification, wantLocation)
        if (!registered) start()
        updateLocation(wantLocation)
        return START_STICKY
    }

    /**
     * Location is part of the service's type only while location is on and permitted; Android
     * refuses a location-type start otherwise (for example after a reboot without "all the
     * time" access), and the service then carries on without location.
     */
    private fun goForeground(notification: android.app.Notification, withLocation: Boolean) {
        val id = Notifications.ID_RECORDING
        if (Build.VERSION.SDK_INT >= 34) {
            val base = ServiceInfo.FOREGROUND_SERVICE_TYPE_SPECIAL_USE
            try {
                startForeground(id, notification,
                    if (withLocation) base or ServiceInfo.FOREGROUND_SERVICE_TYPE_LOCATION else base)
            } catch (e: SecurityException) {
                startForeground(id, notification, base)
                locationRefused = true
            }
        } else if (withLocation) {
            startForeground(id, notification, ServiceInfo.FOREGROUND_SERVICE_TYPE_LOCATION)
        } else {
            startForeground(id, notification)
        }
    }

    private val fused by lazy { LocationServices.getFusedLocationProviderClient(this) }
    private var locating = false
    private var locationRefused = false

    private val locationCallback = object : LocationCallback() {
        override fun onLocationResult(result: LocationResult) {
            val readings = result.locations.toList()
            scope.launch {
                for (l in readings) graph.places.onReading(l.time, l.latitude, l.longitude, l.accuracy)
                // Entering or leaving a place can start a task's condition.
                graph.engine.evaluate()
            }
        }
    }

    /** Readings every 5 minutes while location is on; the phone keeps them, see PlaceTracker. */
    private fun updateLocation(want: Boolean) {
        val on = want && !locationRefused
        if (on && !locating) {
            val request = LocationRequest.Builder(Priority.PRIORITY_HIGH_ACCURACY, 5 * 60_000L)
                .setMinUpdateIntervalMillis(2 * 60_000L)
                .build()
            try {
                fused.requestLocationUpdates(request, locationCallback, Looper.getMainLooper())
                locating = true
            } catch (e: SecurityException) {
                locating = false
            }
        } else if (!on && locating) {
            fused.removeLocationUpdates(locationCallback)
            locating = false
        }
    }

    private fun start() {
        registered = true
        // The current state is the baseline, not a change. RINGER_MODE_CHANGED is sticky and is
        // delivered again on registering; matching the baseline, it is not recorded.
        lastInterruption = interruptionState()
        val filter = IntentFilter().apply {
            addAction(NotificationManager.ACTION_INTERRUPTION_FILTER_CHANGED)
            addAction(AudioManager.RINGER_MODE_CHANGED_ACTION)
            addAction(Intent.ACTION_POWER_CONNECTED)
            addAction(Intent.ACTION_POWER_DISCONNECTED)
        }
        ContextCompat.registerReceiver(this, receiver, filter, ContextCompat.RECEIVER_NOT_EXPORTED)
        Edition.start(this, graph)

        scope.launch {
            while (isActive) {
                graph.collectNow()
                UploadWorker.now(this@CollectorService)
                delay(POLL_MS)
            }
        }
        // Task conditions are checked every minute; time is part of a condition, not the trigger.
        scope.launch {
            while (isActive) {
                runCatching { graph.engine.evaluate() }
                if (BuildConfig.FULL) {
                    runCatching { com.routineaware.app.sync.Sync(graph).freshSession()?.let { graph.wideSync.quick(it) } }
                    runCatching { graph.wide.evaluate() }
                    runCatching { graph.replanner.runIfDue() }
                    runCatching { graph.presence.beatIfDue() }
                }
                delay(EVALUATE_MS)
            }
        }
    }

    private fun interruptionState(): Pair<String, String> {
        val nm = getSystemService(NotificationManager::class.java)
        val am = getSystemService(AudioManager::class.java)
        val filter = when (nm.currentInterruptionFilter) {
            NotificationManager.INTERRUPTION_FILTER_ALL -> "all"
            NotificationManager.INTERRUPTION_FILTER_PRIORITY -> "priority"
            NotificationManager.INTERRUPTION_FILTER_ALARMS -> "alarms"
            NotificationManager.INTERRUPTION_FILTER_NONE -> "none"
            else -> "unknown"
        }
        val ringer = when (am.ringerMode) {
            AudioManager.RINGER_MODE_NORMAL -> "normal"
            AudioManager.RINGER_MODE_VIBRATE -> "vibrate"
            AudioManager.RINGER_MODE_SILENT -> "silent"
            else -> "unknown"
        }
        return filter to ringer
    }

    /**
     * Records a Do Not Disturb or ringer change. These are the manual actions the task learner
     * mines. The app's own changes are tagged `by: app` so they are never learned from; the
     * student's are also passed to the rule engine (an observation, a yes, or an undo).
     */
    private fun onInterruption(changed: String) {
        val state = interruptionState()
        val previous = lastInterruption
        if (state == previous) return
        lastInterruption = state
        val ts = System.currentTimeMillis()
        val ours = SelfChange.isOurs(ts)
        scope.launch {
            // Only with the category on: otherwise the change is neither recorded nor logged.
            if (!ours && graph.consent.isEnabled(ConsentCategory.INTERRUPTION)) {
                TaskAction.from(previous?.first, state.first, previous?.second, state.second)
                    ?.let { graph.engine.onManualAction(it, ts) }
            }
            graph.recorder.record(
                category = ConsentCategory.INTERRUPTION,
                type = "interruption",
                ts = ts,
                payload = buildJsonObject {
                    put("changed", changed)
                    put("filter", state.first)
                    put("ringer", state.second)
                    put("previous_filter", previous?.first)
                    put("previous_ringer", previous?.second)
                    if (ours) put("by", "app")
                },
            )
        }
    }

    private fun onPower(charging: Boolean) {
        val ts = System.currentTimeMillis()
        val level = getSystemService(BatteryManager::class.java)
            .getIntProperty(BatteryManager.BATTERY_PROPERTY_CAPACITY)
        scope.launch {
            graph.recorder.record(
                category = ConsentCategory.DEVICE_POWER,
                type = "power",
                ts = ts,
                payload = buildJsonObject {
                    put("charging", charging)
                    if (level in 0..100) put("battery", level)
                },
            )
        }
    }

    override fun onDestroy() {
        if (registered) { unregisterReceiver(receiver); Edition.stop(this) }
        if (locating) fused.removeLocationUpdates(locationCallback)
        scope.cancel()
        super.onDestroy()
    }

    companion object {
        private const val POLL_MS = 10 * 60_000L
        private const val EVALUATE_MS = 60_000L

        /** Starts the service when signed in with any category on; stops it otherwise. */
        fun sync(context: Context) {
            val g = context.graph
            val intent = Intent(context, CollectorService::class.java)
            if (g.session.current != null && g.consent.anyEnabled()) {
                ContextCompat.startForegroundService(context, intent)
            } else {
                context.stopService(intent)
            }
        }
    }
}
