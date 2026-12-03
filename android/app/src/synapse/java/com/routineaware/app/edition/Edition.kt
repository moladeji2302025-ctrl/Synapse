package com.routineaware.app.edition

import android.Manifest
import android.app.AlarmManager
import android.app.Service
import android.bluetooth.BluetoothProfile
import android.content.BroadcastReceiver
import android.content.ComponentName
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.content.pm.PackageManager
import android.hardware.Sensor
import android.hardware.SensorEvent
import android.hardware.SensorEventListener
import android.hardware.SensorManager
import android.media.AudioDeviceInfo
import android.media.AudioManager
import android.net.Uri
import android.os.BatteryManager
import android.provider.AlarmClock
import android.provider.Settings
import android.telephony.SmsManager
import android.telephony.TelephonyManager
import android.view.KeyEvent
import androidx.core.content.ContextCompat
import com.routineaware.app.Graph
import com.routineaware.app.data.ConsentCategory
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import kotlinx.coroutines.launch
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.buildJsonObject
import kotlinx.serialization.json.contentOrNull
import kotlinx.serialization.json.jsonPrimitive
import kotlinx.serialization.json.put

/**
 * The full product's phone build. Each collector records only while its category is on (the
 * recorder checks), and only metadata: which app, when, on or off. Never message or call
 * content, never numbers or contacts, never notification text unless "Notification text" is
 * on, and even then long digit runs (codes) are removed. Actions go through official APIs; a
 * message is sent only to the one recipient and with the text the user typed into the task.
 */
object Edition : EditionApi {
    private var scope: CoroutineScope? = null
    private var receiver: BroadcastReceiver? = null
    private var steps: SensorEventListener? = null
    @Volatile var graph: Graph? = null
        private set

    // -------------------------------------------------------------------------------------
    // Collectors
    // -------------------------------------------------------------------------------------
    override fun start(service: Service, graph: Graph) {
        this.graph = graph
        val s = CoroutineScope(SupervisorJob() + Dispatchers.Default).also { scope = it }
        fun record(c: ConsentCategory, type: String, app: String? = null, payload: JsonObject = JsonObject(emptyMap())) {
            val ts = System.currentTimeMillis()
            s.launch { graph.recorder.record(c, type, ts, app, payload) }
        }

        val r = object : BroadcastReceiver() {
            override fun onReceive(context: Context, intent: Intent) {
                when (intent.action) {
                    Intent.ACTION_SCREEN_ON -> record(ConsentCategory.SCREEN_STATE, "screen", payload = buildJsonObject { put("state", "on") })
                    Intent.ACTION_SCREEN_OFF -> record(ConsentCategory.SCREEN_STATE, "screen", payload = buildJsonObject { put("state", "off") })
                    // The lock screen itself is never recorded, only that the phone was unlocked.
                    Intent.ACTION_USER_PRESENT -> record(ConsentCategory.SCREEN_STATE, "screen", payload = buildJsonObject { put("state", "unlocked") })
                    AudioManager.ACTION_HEADSET_PLUG -> record(ConsentCategory.NEARBY_DEVICES, "nearby",
                        payload = buildJsonObject { put("kind", "wired_headphones"); put("connected", intent.getIntExtra("state", 0) == 1) })
                    "android.bluetooth.a2dp.profile.action.CONNECTION_STATE_CHANGED" -> {
                        val state = intent.getIntExtra(BluetoothProfile.EXTRA_STATE, -1)
                        if (state == BluetoothProfile.STATE_CONNECTED || state == BluetoothProfile.STATE_DISCONNECTED) {
                            record(ConsentCategory.NEARBY_DEVICES, "nearby",
                                payload = buildJsonObject { put("kind", "bluetooth_audio"); put("connected", state == BluetoothProfile.STATE_CONNECTED) })
                        }
                    }
                    AlarmManager.ACTION_NEXT_ALARM_CLOCK_CHANGED -> {
                        val next = context.getSystemService(AlarmManager::class.java).nextAlarmClock?.triggerTime
                        record(ConsentCategory.ALARMS, "alarm", payload = buildJsonObject { next?.let { put("next_at", it) } ?: put("next_at", null as String?) })
                    }
                    Intent.ACTION_PACKAGE_ADDED, Intent.ACTION_PACKAGE_FULLY_REMOVED -> {
                        if (intent.getBooleanExtra(Intent.EXTRA_REPLACING, false)) return
                        val pkg = intent.data?.schemeSpecificPart ?: return
                        record(ConsentCategory.INSTALLED_APPS, "installed_app", pkg,
                            buildJsonObject { put("change", if (intent.action == Intent.ACTION_PACKAGE_ADDED) "installed" else "removed") })
                    }
                    TelephonyManager.ACTION_PHONE_STATE_CHANGED -> {
                        // Only that a call started or ended: never the number.
                        val state = when (intent.getStringExtra(TelephonyManager.EXTRA_STATE)) {
                            TelephonyManager.EXTRA_STATE_RINGING -> "ringing"
                            TelephonyManager.EXTRA_STATE_OFFHOOK -> "in_call"
                            TelephonyManager.EXTRA_STATE_IDLE -> "idle"
                            else -> return
                        }
                        record(ConsentCategory.CALL_SMS_META, "call_sms", payload = buildJsonObject { put("kind", "call"); put("state", state) })
                    }
                    "android.provider.Telephony.SMS_RECEIVED" ->
                        record(ConsentCategory.CALL_SMS_META, "call_sms", payload = buildJsonObject { put("kind", "sms"); put("state", "received") })
                }
            }
        }
        val filter = IntentFilter().apply {
            addAction(Intent.ACTION_SCREEN_ON); addAction(Intent.ACTION_SCREEN_OFF); addAction(Intent.ACTION_USER_PRESENT)
            addAction(AudioManager.ACTION_HEADSET_PLUG)
            addAction("android.bluetooth.a2dp.profile.action.CONNECTION_STATE_CHANGED")
            addAction(AlarmManager.ACTION_NEXT_ALARM_CLOCK_CHANGED)
            addAction(TelephonyManager.ACTION_PHONE_STATE_CHANGED)
            addAction("android.provider.Telephony.SMS_RECEIVED")
        }
        ContextCompat.registerReceiver(service, r, filter, ContextCompat.RECEIVER_EXPORTED)
        val pkgFilter = IntentFilter().apply {
            addAction(Intent.ACTION_PACKAGE_ADDED); addAction(Intent.ACTION_PACKAGE_FULLY_REMOVED); addDataScheme("package")
        }
        ContextCompat.registerReceiver(service, r, pkgFilter, ContextCompat.RECEIVER_EXPORTED)
        receiver = r

        // Movement: steps per quarter hour from the step counter (no location, no activity guess).
        val sm = service.getSystemService(SensorManager::class.java)
        sm.getDefaultSensor(Sensor.TYPE_STEP_COUNTER)?.let { sensor ->
            val l = object : SensorEventListener {
                var base = -1f; var since = 0L
                override fun onSensorChanged(e: SensorEvent) {
                    val now = System.currentTimeMillis()
                    if (base < 0) { base = e.values[0]; since = now; return }
                    if (now - since >= 15 * 60_000L) {
                        val n = (e.values[0] - base).toInt()
                        if (n > 0) record(ConsentCategory.MOVEMENT, "movement", payload = buildJsonObject { put("steps", n); put("minutes", ((now - since) / 60_000).toInt()) })
                        base = e.values[0]; since = now
                    }
                }
                override fun onAccuracyChanged(s: Sensor?, a: Int) {}
            }
            if (ContextCompat.checkSelfPermission(service, Manifest.permission.ACTIVITY_RECOGNITION) == PackageManager.PERMISSION_GRANTED) {
                sm.registerListener(l, sensor, SensorManager.SENSOR_DELAY_NORMAL)
                steps = l
            }
        }
    }

    override fun stop(service: Service) {
        receiver?.let { runCatching { service.unregisterReceiver(it) } }
        steps?.let { service.getSystemService(SensorManager::class.java).unregisterListener(it) }
        receiver = null; steps = null
        scope?.cancel(); scope = null
    }

    // -------------------------------------------------------------------------------------
    // States usable as task conditions
    // -------------------------------------------------------------------------------------
    override fun states(context: Context): Set<String> = buildSet {
        val am = context.getSystemService(AudioManager::class.java)
        val heads = am.getDevices(AudioManager.GET_DEVICES_OUTPUTS).any {
            it.type in setOf(AudioDeviceInfo.TYPE_WIRED_HEADPHONES, AudioDeviceInfo.TYPE_WIRED_HEADSET,
                AudioDeviceInfo.TYPE_BLUETOOTH_A2DP, AudioDeviceInfo.TYPE_BLE_HEADSET, AudioDeviceInfo.TYPE_USB_HEADSET)
        }
        add(if (heads) "headphones_on" else "headphones_off")
        if (context.getSystemService(BatteryManager::class.java).isCharging) add("charging")
    }

    // -------------------------------------------------------------------------------------
    // Actions
    // -------------------------------------------------------------------------------------
    override val silentActions = setOf("brightness", "media_pause", "media_play", "sms_schedule", "whatsapp_send", "telegram_send")
    override val tapActions = setOf("app_launch", "alarm_set", "timer_set", "email_draft", "call_start")

    private fun p(params: JsonObject, key: String) = params[key]?.jsonPrimitive?.contentOrNull

    override fun run(context: Context, action: String, params: JsonObject): RunResult = try {
        when (action) {
            "brightness" -> {
                if (!Settings.System.canWrite(context)) RunResult.NO_PERMISSION else {
                    val pct = (p(params, "value")?.toIntOrNull() ?: 50).coerceIn(0, 100)
                    Settings.System.putInt(context.contentResolver, Settings.System.SCREEN_BRIGHTNESS_MODE, Settings.System.SCREEN_BRIGHTNESS_MODE_MANUAL)
                    Settings.System.putInt(context.contentResolver, Settings.System.SCREEN_BRIGHTNESS, pct * 255 / 100)
                    RunResult.DONE
                }
            }
            "media_pause", "media_play" -> {
                val am = context.getSystemService(AudioManager::class.java)
                val code = if (action == "media_pause") KeyEvent.KEYCODE_MEDIA_PAUSE else KeyEvent.KEYCODE_MEDIA_PLAY
                am.dispatchMediaKeyEvent(KeyEvent(KeyEvent.ACTION_DOWN, code))
                am.dispatchMediaKeyEvent(KeyEvent(KeyEvent.ACTION_UP, code))
                RunResult.DONE
            }
            "sms_schedule" -> {
                val to = p(params, "to"); val text = p(params, "text")
                when {
                    to.isNullOrBlank() || text.isNullOrBlank() -> RunResult.FAILED
                    ContextCompat.checkSelfPermission(context, Manifest.permission.SEND_SMS) != PackageManager.PERMISSION_GRANTED -> RunResult.NO_PERMISSION
                    else -> {
                        context.getSystemService(SmsManager::class.java).sendTextMessage(to, null, text.take(480), null, null)
                        RunResult.DONE
                    }
                }
            }
            "whatsapp_send", "telegram_send" -> {
                val to = p(params, "to"); val text = p(params, "text")
                if (to.isNullOrBlank() || text.isNullOrBlank()) RunResult.FAILED
                else ChatSender.send(context, action, to, text)
            }
            else -> RunResult.UNSUPPORTED
        }
    } catch (e: SecurityException) {
        RunResult.NO_PERMISSION
    } catch (e: Exception) {
        RunResult.FAILED
    }

    override fun setupRows(context: Context): List<Pair<Int, Intent>> =
        listOf(com.routineaware.app.R.string.message_apps to ChatSender.settings())

    override fun intentFor(context: Context, action: String, params: JsonObject): Intent? = when (action) {
        "app_launch" -> p(params, "app")?.let { findApp(context, it) }
        "alarm_set" -> p(params, "time")?.split(":")?.takeIf { it.size == 2 }?.let { (h, m) ->
            Intent(AlarmClock.ACTION_SET_ALARM).putExtra(AlarmClock.EXTRA_HOUR, h.toInt()).putExtra(AlarmClock.EXTRA_MINUTES, m.toInt())
                .putExtra(AlarmClock.EXTRA_SKIP_UI, true)
        }
        "timer_set" -> Intent(AlarmClock.ACTION_SET_TIMER)
            .putExtra(AlarmClock.EXTRA_LENGTH, (p(params, "minutes")?.toIntOrNull() ?: 25) * 60).putExtra(AlarmClock.EXTRA_SKIP_UI, true)
        "email_draft" -> Intent(Intent.ACTION_SENDTO, Uri.parse("mailto:${Uri.encode(p(params, "to") ?: "")}"))
            .putExtra(Intent.EXTRA_SUBJECT, p(params, "subject") ?: "").putExtra(Intent.EXTRA_TEXT, p(params, "text") ?: "")
        // Dialling, not calling: the user presses call.
        "call_start" -> p(params, "to")?.let { Intent(Intent.ACTION_DIAL, Uri.parse("tel:${Uri.encode(it)}")) }
        else -> null
    }

    /** By package name, or by the app's visible name. */
    private fun findApp(context: Context, app: String): Intent? {
        val pm = context.packageManager
        pm.getLaunchIntentForPackage(app)?.let { return it }
        val launcher = Intent(Intent.ACTION_MAIN).addCategory(Intent.CATEGORY_LAUNCHER)
        val match = pm.queryIntentActivities(launcher, 0).firstOrNull { it.loadLabel(pm).toString().equals(app, ignoreCase = true) }
            ?: return null
        return pm.getLaunchIntentForPackage(match.activityInfo.packageName)
    }

    override fun snapshot(context: Context, action: String): String? =
        if (action == "brightness") runCatching {
            "${Settings.System.getInt(context.contentResolver, Settings.System.SCREEN_BRIGHTNESS_MODE)}:" +
                Settings.System.getInt(context.contentResolver, Settings.System.SCREEN_BRIGHTNESS)
        }.getOrNull() else null

    override fun restore(context: Context, action: String, previous: String): Boolean = runCatching {
        val (mode, level) = previous.split(":").map { it.toInt() }
        Settings.System.putInt(context.contentResolver, Settings.System.SCREEN_BRIGHTNESS, level)
        Settings.System.putInt(context.contentResolver, Settings.System.SCREEN_BRIGHTNESS_MODE, mode)
        true
    }.getOrDefault(false)

    // -------------------------------------------------------------------------------------
    // Permissions
    // -------------------------------------------------------------------------------------
    override fun permissionsFor(category: ConsentCategory): List<String> = when (category) {
        ConsentCategory.CALL_SMS_META -> listOf(Manifest.permission.READ_PHONE_STATE, Manifest.permission.RECEIVE_SMS)
        ConsentCategory.MOVEMENT -> listOf(Manifest.permission.ACTIVITY_RECOGNITION)
        ConsentCategory.NEARBY_DEVICES -> listOf(Manifest.permission.BLUETOOTH_CONNECT)
        else -> emptyList()
    }

    override fun accessIntent(context: Context, category: ConsentCategory): Intent? {
        val needsListener = category in setOf(ConsentCategory.NOTIFICATIONS_META, ConsentCategory.NOTIFICATIONS_TEXT, ConsentCategory.MEDIA)
        if (!needsListener) return null
        val me = ComponentName(context, NotificationWatcher::class.java).flattenToString()
        val granted = Settings.Secure.getString(context.contentResolver, "enabled_notification_listeners")?.contains(me) == true
        return if (granted) null else Intent(Settings.ACTION_NOTIFICATION_LISTENER_SETTINGS).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
    }

    override val googleSignIn: Boolean get() = GoogleAuth.available

    override suspend fun googleIdToken(context: Context, hashedNonce: String): String? = GoogleAuth.idToken(context, hashedNonce)
}
