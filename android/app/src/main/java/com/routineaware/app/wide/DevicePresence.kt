package com.routineaware.app.wide

import com.routineaware.app.Graph
import com.routineaware.app.sync.Sync
import java.time.Duration
import java.time.Instant
import java.time.ZoneId
import java.time.format.DateTimeFormatter
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.buildJsonObject
import kotlinx.serialization.json.contentOrNull
import kotlinx.serialization.json.jsonPrimitive
import kotlinx.serialization.json.put

/** One of the user's devices as the others see it. */
data class DeviceStatus(val id: String, val name: String, val platform: String, val lastSeen: Instant?, val onlineUntil: Instant?) {
    fun online(now: Instant): Boolean = onlineUntil?.isAfter(now) == true
}

/**
 * Presence on the phone (full build; migration 0009). From the collector's minute loop it checks
 * in every two minutes (device_heartbeat; online for five minutes by the database's clock), so a
 * phone asleep in a pocket costs one small request per two minutes. Signing out marks it offline
 * at once; a phone that is switched off or loses its connection lapses by itself.
 */
class DevicePresence(private val g: Graph) {
    @Volatile private var last = 0L

    suspend fun beatIfDue(now: Long = System.currentTimeMillis()) {
        if (now - last < EVERY_MS) return
        val s = Sync(g).freshSession() ?: return
        if (g.session.deviceRegisteredFor != s.userId) return
        g.api.rpc(s, "device_heartbeat", buildJsonObject { put("device", g.session.deviceId); put("ttl_seconds", TTL_S) })
        last = now
    }

    suspend fun goOffline() {
        val s = Sync(g).freshSession() ?: return
        if (g.session.deviceRegisteredFor != s.userId) return
        g.api.rpc(s, "device_offline", buildJsonObject { put("device", g.session.deviceId) })
        last = 0
    }

    /** The user's devices with their state, this phone first. */
    suspend fun devices(): List<DeviceStatus> {
        val s = Sync(g).freshSession() ?: return emptyList()
        val me = g.session.deviceId
        return g.api.select(s, "devices", "select=id,name,platform,last_seen,online_until&order=created_at")
            .mapNotNull { it as? JsonObject }
            .map { o ->
                fun text(k: String) = o[k]?.jsonPrimitive?.contentOrNull
                DeviceStatus(text("id") ?: "", text("name") ?: "", text("platform") ?: "",
                    text("last_seen")?.let(::instant), text("online_until")?.let(::instant))
            }
            .sortedBy { if (it.id == me) 0 else 1 }
    }

    companion object {
        private const val EVERY_MS = 2 * 60_000L
        private const val TTL_S = 300

        private fun instant(s: String): Instant? = runCatching { java.time.OffsetDateTime.parse(s).toInstant() }.getOrNull()

        /** "Online", "Last seen just now", "Last seen 14:02", "Last seen yesterday 21:10", "Last seen 3 Dec", "Not seen yet". */
        fun label(d: DeviceStatus, now: Instant, zone: ZoneId = ZoneId.systemDefault()): String {
            if (d.online(now)) return "Online"
            val seen = d.lastSeen ?: return "Not seen yet"
            if (Duration.between(seen, now) < Duration.ofMinutes(1)) return "Last seen just now"
            val local = seen.atZone(zone)
            val days = Duration.between(local.toLocalDate().atStartOfDay(), now.atZone(zone).toLocalDate().atStartOfDay()).toDays()
            return when (days) {
                0L -> "Last seen ${local.format(DateTimeFormatter.ofPattern("HH:mm"))}"
                1L -> "Last seen yesterday ${local.format(DateTimeFormatter.ofPattern("HH:mm"))}"
                else -> "Last seen ${local.format(DateTimeFormatter.ofPattern("d MMM"))}"
            }
        }
    }
}
