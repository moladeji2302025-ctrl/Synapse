package com.routineaware.app.data

import android.content.Context
import androidx.annotation.StringRes
import com.routineaware.app.R
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow

/**
 * Consent categories this build can record. Keys match `consent_category_valid()` in
 * backend/migrations/0002_harden.sql; the server refuses events for a category that is off.
 */
enum class ConsentCategory(val key: String, @StringRes val label: Int, val full: Boolean = false) {
    APP_USE("app_use", R.string.cat_app_use),
    DEVICE_POWER("device_power", R.string.cat_device_power),
    INTERRUPTION("interruption_settings", R.string.cat_interruption),
    LOCATION("location", R.string.cat_location),
    CALENDAR("calendar", R.string.cat_calendar),
    // Full product only (the synapse build).
    SCREEN_STATE("screen_state", R.string.cat_screen_state, full = true),
    NOTIFICATIONS_META("notifications_meta", R.string.cat_notifications_meta, full = true),
    NOTIFICATIONS_TEXT("notifications_text", R.string.cat_notifications_text, full = true),
    NEARBY_DEVICES("nearby_devices", R.string.cat_nearby_devices, full = true),
    MOVEMENT("movement", R.string.cat_movement, full = true),
    MEDIA("media", R.string.cat_media, full = true),
    ALARMS("alarms", R.string.cat_alarms, full = true),
    INSTALLED_APPS("installed_apps", R.string.cat_installed_apps, full = true),
    CALL_SMS_META("call_sms_meta", R.string.cat_call_sms_meta, full = true);

    companion object {
        /** The categories this build offers: the FYP build never shows or records the others. */
        val available: List<ConsentCategory> by lazy {
            entries.filter { !it.full || com.routineaware.app.BuildConfig.FULL }
        }
    }
}

/** Per-category switches, all off until the user turns them on. */
class ConsentStore(context: Context) {
    private val prefs = context.getSharedPreferences("consent", Context.MODE_PRIVATE)
    private val _state = MutableStateFlow(read())
    val state: StateFlow<Map<ConsentCategory, Boolean>> = _state.asStateFlow()

    private fun read() = ConsentCategory.available.associateWith { prefs.getBoolean(it.key, false) }

    fun isEnabled(category: ConsentCategory) = prefs.getBoolean(category.key, false)

    fun anyEnabled() = ConsentCategory.available.any(::isEnabled)

    fun set(category: ConsentCategory, enabled: Boolean) {
        prefs.edit().putBoolean(category.key, enabled).putLong(category.key + "_at", System.currentTimeMillis()).apply()
        _state.value = read()
    }

    /** When the user last changed [category] on this phone (0 if never). */
    fun changedAt(category: ConsentCategory) = prefs.getLong(category.key + "_at", 0L)

    /** True once the user has been through the first consent screen. */
    var onboarded: Boolean
        get() = prefs.getBoolean("onboarded", false)
        set(value) = prefs.edit().putBoolean("onboarded", value).apply()

    fun clear() {
        prefs.edit().clear().apply()
        _state.value = read()
    }
}
