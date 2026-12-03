package com.routineaware.app.ui

import androidx.compose.animation.core.CubicBezierEasing
import androidx.compose.animation.core.Animatable
import androidx.compose.animation.core.tween
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.remember
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.alpha
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.shadow
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp

private val Ease = CubicBezierEasing(0.22f, 0.8f, 0.24f, 1f)

/** Fades and rises a few dp into place, after [delayMs]: the entrance every dashboard card shares. */
@Composable
fun Arrive(delayMs: Int = 0, modifier: Modifier = Modifier, content: @Composable () -> Unit) {
    val t = remember { Animatable(0f) }
    LaunchedEffect(Unit) { t.animateTo(1f, tween(550, delayMillis = delayMs, easing = Ease)) }
    Box(modifier.graphicsLayer { alpha = t.value; translationY = (1f - t.value) * 24f }) { content() }
}

/**
 * The deep indigo card that holds the face, with the greeting and the date under it (the same
 * card as the web's profile panel and the PC's). Full build only.
 */
@Composable
fun HeroCard(greeting: String, date: String, mood: String, name: String = "") {
    Box(
        Modifier.fillMaxWidth().shadow(10.dp, RoundedCornerShape(28.dp), ambientColor = Color(0xFF33366F), spotColor = Color(0xFF33366F))
            .clip(RoundedCornerShape(28.dp))
            .background(Brush.linearGradient(listOf(Color(0xFF23264A), Color(0xFF3C3F86), Color(0xFF6D6FE0)))),
    ) {
        Column(Modifier.fillMaxWidth().padding(top = 14.dp, bottom = 22.dp), horizontalAlignment = Alignment.CenterHorizontally) {
            FaceView(mood = mood, size = 230.dp)
            Text(greeting, color = Color.White.copy(alpha = .75f), fontWeight = FontWeight.SemiBold)
            if (name.isNotEmpty()) Text(name, color = Color.White, fontSize = 24.sp, fontWeight = FontWeight.Bold)
            Text(date, color = Color.White.copy(alpha = .7f), fontSize = 14.sp, textAlign = TextAlign.Center)
        }
    }
}

/** A headline number with a small chip under it; the first one of a row is filled with the accent. */
@Composable
fun StatCard(label: String, value: String, chip: String, modifier: Modifier = Modifier, filled: Boolean = false) {
    val scheme = MaterialTheme.colorScheme
    val shape = RoundedCornerShape(22.dp)
    val bg = if (filled) Modifier.background(Brush.linearGradient(listOf(Color(0xFF5B5FC7), Color(0xFF8E7CF0))), shape)
    else Modifier.background(scheme.surface, shape)
    Column(modifier.shadow(3.dp, shape).then(bg).padding(18.dp)) {
        Text(label, color = if (filled) Color.White.copy(alpha = .85f) else scheme.onSurfaceVariant, fontSize = 14.sp)
        Text(value, color = if (filled) Color.White else scheme.onSurface, fontSize = 28.sp, fontWeight = FontWeight.Bold)
        Spacer(Modifier.height(8.dp))
        Text(
            chip, fontSize = 12.sp, fontWeight = FontWeight.SemiBold,
            color = if (filled) Color.White else scheme.onPrimaryContainer,
            modifier = Modifier.clip(CircleShape)
                .background(if (filled) Color.White.copy(alpha = .2f) else scheme.primaryContainer)
                .padding(horizontal = 11.dp, vertical = 3.dp),
        )
    }
}

/** One block of the day: time, a dot on the rail, the label, and a tag; the current block is washed in the accent. */
@Composable
fun TimelineRow(time: String, range: String, label: String, tag: String?, now: Boolean, past: Boolean, struck: Boolean) {
    val scheme = MaterialTheme.colorScheme
    Row(
        Modifier.fillMaxWidth().padding(vertical = 3.dp).clip(RoundedCornerShape(18.dp))
            .background(if (now) scheme.primaryContainer else scheme.surface)
            .alpha(if (past) .55f else 1f).padding(horizontal = 14.dp, vertical = 12.dp),
        verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.spacedBy(12.dp),
    ) {
        Text(time, color = scheme.onSurfaceVariant, fontSize = 13.sp, modifier = Modifier.padding(end = 2.dp))
        Box(Modifier.size(10.dp).clip(CircleShape).background(if (now) scheme.secondary else scheme.secondary.copy(alpha = .4f)))
        Column(Modifier.weight(1f)) {
            Text(
                label, color = scheme.onSurface,
                textDecoration = if (struck) androidx.compose.ui.text.style.TextDecoration.LineThrough else null,
            )
            Text(range, color = scheme.onSurfaceVariant, fontSize = 12.sp)
        }
        if (tag != null) Text(
            tag, fontSize = 12.sp, fontWeight = FontWeight.SemiBold,
            color = if (now) Color.White else scheme.onSurfaceVariant,
            modifier = Modifier.clip(CircleShape).background(if (now) scheme.secondary else scheme.surfaceContainerHigh)
                .padding(horizontal = 10.dp, vertical = 2.dp),
        )
    }
}
