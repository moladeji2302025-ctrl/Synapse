package com.routineaware.app.ui

import androidx.compose.animation.core.RepeatMode
import androidx.compose.animation.core.animateFloat
import androidx.compose.animation.core.infiniteRepeatable
import androidx.compose.animation.core.rememberInfiniteTransition
import androidx.compose.animation.core.tween
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.alpha
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.unit.dp
import com.routineaware.app.R
import com.routineaware.app.graph
import com.routineaware.app.wide.DevicePresence
import com.routineaware.app.wide.DeviceStatus
import java.time.Instant
import kotlinx.coroutines.delay

/**
 * The user's devices and whether each is online (full build; DevicePresence). Refreshed every 30
 * seconds while shown; an online device's dot breathes slowly.
 */
@Composable
fun DevicesSection() {
    val g = LocalContext.current.graph
    var devices by remember { mutableStateOf<List<DeviceStatus>>(emptyList()) }
    var now by remember { mutableStateOf(Instant.now()) }
    LaunchedEffect(Unit) {
        while (true) {
            runCatching { g.presence.devices() }.onSuccess { devices = it }
            now = Instant.now()
            delay(30_000)
        }
    }
    if (devices.isEmpty()) return
    Text(stringResource(R.string.devices), style = MaterialTheme.typography.titleSmall, modifier = Modifier.padding(top = 12.dp, bottom = 4.dp))
    val me = g.session.deviceId
    for (d in devices) {
        val mine = d.id == me
        val online = mine || d.online(now)
        Row(Modifier.fillMaxWidth().padding(vertical = 6.dp), verticalAlignment = Alignment.CenterVertically) {
            Dot(online)
            Spacer(Modifier.width(12.dp))
            Text(
                d.name.ifBlank { when (d.platform) { "pc" -> "PC"; "web" -> "Web"; else -> "Phone" } } +
                    if (mine) " · " + stringResource(R.string.this_phone) else "",
                Modifier.weight(1f),
            )
            Text(
                if (mine) "Online" else DevicePresence.label(d, now),
                style = MaterialTheme.typography.bodySmall,
                color = MaterialTheme.colorScheme.onSurfaceVariant,
            )
        }
    }
}

@Composable
private fun Dot(online: Boolean) {
    val breathe by rememberInfiniteTransition(label = "presence").animateFloat(
        initialValue = 1f, targetValue = 0.45f,
        animationSpec = infiniteRepeatable(tween(1200), RepeatMode.Reverse), label = "dot",
    )
    Box(
        Modifier.size(8.dp)
            .alpha(if (online) breathe else 1f)
            .background(if (online) Color(0xFF2F9E6E) else Color(0xFFC9CBD8), CircleShape),
    )
}
