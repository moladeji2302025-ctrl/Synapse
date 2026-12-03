package com.routineaware.app.ui

import androidx.compose.animation.core.Animatable
import androidx.compose.animation.core.FastOutSlowInEasing
import androidx.compose.animation.core.LinearEasing
import androidx.compose.animation.core.RepeatMode
import androidx.compose.animation.core.animateFloat
import androidx.compose.animation.core.infiniteRepeatable
import androidx.compose.animation.core.rememberInfiniteTransition
import androidx.compose.animation.core.tween
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.remember
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.unit.dp
import com.routineaware.app.R
import com.routineaware.app.learn.PlanItem
import com.routineaware.app.wide.Brief
import java.time.Instant
import java.time.ZoneId
import kotlin.math.PI
import kotlin.math.cos
import kotlin.math.sin

/** Heights along the day (6:00 to 24:00): busy blocks rise as smooth hills, open time stays at 0. */
fun terrainHeights(items: List<PlanItem>, dayStart: Long, samples: Int = 120, fromHour: Int = 6): FloatArray {
    val from = dayStart + fromHour * 3_600_000L
    val span = (24 - fromHour) * 3_600_000L
    val h = FloatArray(samples)
    for (it in items) {
        val weight = if (it.source == "calendar") 1f else (0.45f + 0.5f * (it.confidence ?: 0.6).toFloat()).coerceAtMost(0.95f)
        for (i in 0 until samples) {
            val t = from + span * i / (samples - 1)
            if (t < it.start || t > it.end) continue
            // A raised-cosine hill: slow in, slow out at its edges.
            val x = (t - it.start).toFloat() / (it.end - it.start).coerceAtLeast(1)
            val v = weight * (0.5f - 0.5f * cos(2 * PI.toFloat() * x)).coerceAtLeast(0f).let { 0.35f + 0.65f * it }
            h[i] = maxOf(h[i], v)
        }
    }
    return h
}

/**
 * The day drawn as terrain (PROJECT_CONTEXT §8a): busy stretches as rises, open time as flat
 * water. The hills rise into place when shown (slow out, with a little overshoot settling), the
 * water shimmers slowly, and a small dot marks now. One restrained palette: navy into lavender.
 */
@Composable
fun Terrain(items: List<PlanItem>, modifier: Modifier = Modifier, zone: ZoneId = ZoneId.systemDefault()) {
    val now = remember { System.currentTimeMillis() }
    val dayStart = remember(now) { Instant.ofEpochMilli(now).atZone(zone).toLocalDate().atStartOfDay(zone).toInstant().toEpochMilli() }
    val heights = remember(items) { terrainHeights(items, dayStart) }
    val rise = remember { Animatable(0f) }
    LaunchedEffect(items) { rise.snapTo(0f); rise.animateTo(1f, tween(900, easing = FastOutSlowInEasing)) }
    val shimmer by rememberInfiniteTransition(label = "water").animateFloat(
        0f, 1f, infiniteRepeatable(tween(6000, easing = LinearEasing), RepeatMode.Restart), label = "phase",
    )
    val navy = MaterialTheme.colorScheme.primary
    val lavender = MaterialTheme.colorScheme.primaryContainer
    Canvas(modifier.fillMaxWidth().height(76.dp)) {
        val base = size.height * 0.78f
        val top = size.height * 0.08f
        val step = size.width / (heights.size - 1)
        // Water: a calm line with a slow travelling ripple.
        val water = Path().apply {
            moveTo(0f, base)
            var x = 0f
            while (x <= size.width) {
                lineTo(x, base + 1.5f * sin((x / size.width * 6 + shimmer) * 2 * PI.toFloat()))
                x += 6f
            }
        }
        drawPath(water, lavender, style = Stroke(width = 2.dp.toPx()))
        // Hills.
        val hills = Path().apply {
            moveTo(0f, base)
            heights.forEachIndexed { i, v -> lineTo(i * step, base - (base - top) * v * rise.value) }
            lineTo(size.width, base)
            close()
        }
        drawPath(hills, Brush.verticalGradient(listOf(navy, lavender), startY = top, endY = base))
        // Now.
        val frac = ((now - dayStart - 6 * 3_600_000L).toFloat() / (18 * 3_600_000L)).coerceIn(0f, 1f)
        drawCircle(Color.White, 5.dp.toPx(), Offset(frac * size.width, base))
        drawCircle(navy, 3.dp.toPx(), Offset(frac * size.width, base))
    }
}

/** The day's brief on Today: the terrain, then the brief's text. */
@Composable
fun BriefCard(brief: Brief, items: List<PlanItem>) {
    Column(
        Modifier.fillMaxWidth().padding(bottom = 16.dp)
            .background(MaterialTheme.colorScheme.surface, MaterialTheme.shapes.large)
            .padding(18.dp),
    ) {
        Text(
            stringResource(if (brief.kind == "morning") R.string.morning_brief else R.string.evening_brief),
            style = MaterialTheme.typography.labelLarge, color = MaterialTheme.colorScheme.onSurfaceVariant,
        )
        Spacer(Modifier.height(8.dp))
        Terrain(items)
        Spacer(Modifier.height(10.dp))
        Text(brief.content.lines().joinToString("\n") { it.trimStart('#', '*', ' ') }.trim(), style = MaterialTheme.typography.bodyMedium)
    }
}
