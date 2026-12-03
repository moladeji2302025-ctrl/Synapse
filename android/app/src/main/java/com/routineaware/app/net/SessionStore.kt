package com.routineaware.app.net

import java.util.UUID
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow

data class Session(
    val userId: String,
    val accessToken: String,
    val refreshToken: String,
    /** Epoch milliseconds. */
    val expiresAt: Long,
)

/** The signed-in session and this phone's device id, kept in [SecureStore]. */
class SessionStore(private val store: SecureStore) {
    private val _session = MutableStateFlow(load())
    val session: StateFlow<Session?> = _session.asStateFlow()

    private val _lastUpload = MutableStateFlow(store.get("last_upload")?.toLongOrNull())
    val lastUpload: StateFlow<Long?> = _lastUpload.asStateFlow()

    val current: Session? get() = _session.value

    private fun load(): Session? {
        val user = store.get("user_id") ?: return null
        val access = store.get("access_token") ?: return null
        val refresh = store.get("refresh_token") ?: return null
        val expires = store.get("expires_at")?.toLongOrNull() ?: 0L
        return Session(user, access, refresh, expires)
    }

    fun save(session: Session?) {
        store.put("user_id", session?.userId)
        store.put("access_token", session?.accessToken)
        store.put("refresh_token", session?.refreshToken)
        store.put("expires_at", session?.expiresAt?.toString())
        if (session != null) store.put("last_user_id", session.userId)
        _session.value = session
    }

    /** The user who last signed in on this phone, kept after sign-out to spot a change of user. */
    val lastUserId: String? get() = store.get("last_user_id")

    /** Random per installation; becomes the row id in `devices`. */
    val deviceId: String
        get() = store.get("device_id") ?: UUID.randomUUID().toString().also { store.put("device_id", it) }

    /**
     * A new user on this phone gets a new device id: the old id's row belongs to the previous
     * user, and the owner-scoped foreign key would refuse every event pointing at it.
     */
    fun resetDeviceId() {
        store.put("device_id", null)
        store.put("device_registered_for", null)
    }

    /** The user for whom this phone's `devices` row exists. */
    var deviceRegisteredFor: String?
        get() = store.get("device_registered_for")
        set(value) = store.put("device_registered_for", value)

    fun markUploaded(at: Long) {
        store.put("last_upload", at.toString())
        _lastUpload.value = at
    }

    fun clearUploadMark() {
        store.put("last_upload", null)
        _lastUpload.value = null
    }
}
