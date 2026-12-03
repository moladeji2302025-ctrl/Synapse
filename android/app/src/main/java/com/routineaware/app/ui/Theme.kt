package com.routineaware.app.ui

import androidx.compose.animation.togetherWith
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.offset
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.width
import androidx.compose.runtime.getValue
import androidx.compose.ui.draw.clip
import androidx.compose.foundation.isSystemInDarkTheme
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Shapes
import androidx.compose.material3.Typography
import androidx.compose.material3.darkColorScheme
import androidx.compose.material3.lightColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp

// Soft and quiet, matching the web dashboard: a lavender-tinted ground, white cards with large
// radii, deep navy for primary actions, one indigo accent. Dark mode is a deep indigo night.
private val Navy = Color(0xFF1C2033)
private val Indigo = Color(0xFF6D6FE0)
private val Lavender = Color(0xFFECEBFD)

private val Light = lightColorScheme(
    primary = Navy,
    onPrimary = Color.White,
    primaryContainer = Lavender,
    onPrimaryContainer = Color(0xFF23264A),
    secondary = Indigo,
    onSecondary = Color.White,
    secondaryContainer = Color(0xFFF1F1F8),
    onSecondaryContainer = Color(0xFF2A2F48),
    tertiary = Color(0xFF8E7CF0),
    background = Color(0xFFF3F3FA),
    onBackground = Color(0xFF171A2B),
    surface = Color.White,
    onSurface = Color(0xFF171A2B),
    surfaceVariant = Color(0xFFF4F4FA),
    onSurfaceVariant = Color(0xFF6E7290),
    surfaceContainerLowest = Color.White,
    surfaceContainerLow = Color(0xFFFAFAFE),
    surfaceContainer = Color(0xFFF6F6FB),
    surfaceContainerHigh = Color(0xFFF1F1F8),
    surfaceContainerHighest = Color(0xFFECECF4),
    outline = Color(0xFFDCDCEC),
    outlineVariant = Color(0xFFECECF4),
    error = Color(0xFFD0505F),
    errorContainer = Color(0xFFFDE9EC),
)

private val Dark = darkColorScheme(
    primary = Color(0xFFC9CAF7),
    onPrimary = Color(0xFF1F2244),
    primaryContainer = Color(0xFF33366F),
    onPrimaryContainer = Color(0xFFE6E6FF),
    secondary = Color(0xFF9FA1F2),
    onSecondary = Color(0xFF1F2244),
    secondaryContainer = Color(0xFF2A2D55),
    onSecondaryContainer = Color(0xFFE0E0FA),
    background = Color(0xFF15172A),
    onBackground = Color(0xFFE8E8F5),
    surface = Color(0xFF1D2038),
    onSurface = Color(0xFFE8E8F5),
    surfaceVariant = Color(0xFF262A47),
    onSurfaceVariant = Color(0xFFA5A8C6),
    surfaceContainerLowest = Color(0xFF16182C),
    surfaceContainerLow = Color(0xFF1B1E35),
    surfaceContainer = Color(0xFF20233D),
    surfaceContainerHigh = Color(0xFF262A47),
    surfaceContainerHighest = Color(0xFF2D3152),
    outline = Color(0xFF3A3E62),
    outlineVariant = Color(0xFF2D3152),
)

private val SoftShapes = Shapes(
    extraSmall = RoundedCornerShape(10.dp),
    small = RoundedCornerShape(14.dp),
    medium = RoundedCornerShape(20.dp),
    large = RoundedCornerShape(26.dp),
    extraLarge = RoundedCornerShape(32.dp),
)

private val base = Typography()
private val SoftType = base.copy(
    displaySmall = base.displaySmall.copy(fontWeight = FontWeight.Bold, letterSpacing = (-0.5).sp),
    headlineLarge = base.headlineLarge.copy(fontWeight = FontWeight.Bold, letterSpacing = (-0.5).sp),
    headlineMedium = base.headlineMedium.copy(fontWeight = FontWeight.Bold, letterSpacing = (-0.4).sp),
    headlineSmall = base.headlineSmall.copy(fontWeight = FontWeight.SemiBold, letterSpacing = (-0.3).sp),
    titleLarge = base.titleLarge.copy(fontWeight = FontWeight.SemiBold, letterSpacing = (-0.2).sp),
    titleMedium = base.titleMedium.copy(fontWeight = FontWeight.SemiBold),
    labelLarge = base.labelLarge.copy(fontWeight = FontWeight.SemiBold),
    bodyMedium = base.bodyMedium.copy(lineHeight = 21.sp),
)

@Composable
fun SoftTheme(content: @Composable () -> Unit) {
    val dark = isSystemInDarkTheme()
    MaterialTheme(colorScheme = if (dark) Dark else Light, shapes = SoftShapes, typography = SoftType) {
        // A faint wash from the top corner, like the dashboard's ground.
        val wash = if (dark) listOf(Color(0xFF23264A), Color(0xFF15172A)) else listOf(Color(0xFFE9E6FB), Color(0xFFF3F3FA))
        Box(Modifier.fillMaxSize().background(Brush.verticalGradient(wash))) { content() }
    }
}

/** The deep indigo card used for the face and the day's headline, as on the web. */
val HeroBrush = Brush.linearGradient(listOf(Color(0xFF1F2244), Color(0xFF33366F), Color(0xFF4A4CA3)))


/**
 * The pages as one soft pill group, as on the web: a lavender pill slides under the selected
 * page with a slow-in, slow-out spring, and a light chime marks the change.
 */
@androidx.compose.runtime.Composable
fun PillTabs(labels: List<String>, selected: Int, onSelect: (Int) -> Unit, modifier: Modifier = Modifier) {
    val context = androidx.compose.ui.platform.LocalContext.current
    androidx.compose.material3.Surface(
        modifier = modifier.padding(horizontal = 20.dp, vertical = 10.dp).fillMaxWidth(),
        shape = androidx.compose.foundation.shape.CircleShape,
        color = MaterialTheme.colorScheme.surface,
        shadowElevation = 3.dp,
    ) {
        androidx.compose.foundation.layout.BoxWithConstraints(Modifier.padding(4.dp)) {
            val w = maxWidth / labels.size
            val x by androidx.compose.animation.core.animateDpAsState(
                targetValue = w * selected,
                animationSpec = androidx.compose.animation.core.spring(dampingRatio = 0.8f, stiffness = 380f),
                label = "pill",
            )
            Box(Modifier.offset(x = x).width(w).height(40.dp)
                .background(MaterialTheme.colorScheme.primaryContainer, androidx.compose.foundation.shape.CircleShape))
            androidx.compose.foundation.layout.Row {
                labels.forEachIndexed { i, label ->
                    val color by androidx.compose.animation.animateColorAsState(
                        if (i == selected) MaterialTheme.colorScheme.onPrimaryContainer else MaterialTheme.colorScheme.onSurfaceVariant,
                        label = "tab",
                    )
                    Box(
                        Modifier.width(w).height(40.dp)
                            .clip(androidx.compose.foundation.shape.CircleShape)
                            .clickable { if (i != selected) { Chime.TAP.play(context); onSelect(i) } },
                        contentAlignment = androidx.compose.ui.Alignment.Center,
                    ) {
                        androidx.compose.material3.Text(label, color = color, style = MaterialTheme.typography.labelLarge)
                    }
                }
            }
        }
    }
}

/** Content that changes by fading and rising a few dp, like the web pages. */
@androidx.compose.runtime.Composable
fun <T> SoftSwitch(target: T, modifier: Modifier = Modifier, content: @androidx.compose.runtime.Composable (T) -> Unit) {
    androidx.compose.animation.AnimatedContent(
        targetState = target,
        modifier = modifier,
        transitionSpec = {
            val ease = androidx.compose.animation.core.CubicBezierEasing(0.22f, 0.8f, 0.24f, 1f)
            (androidx.compose.animation.fadeIn(androidx.compose.animation.core.tween(420, easing = ease)) +
                androidx.compose.animation.slideInVertically(androidx.compose.animation.core.tween(420, easing = ease)) { it / 40 })
                .togetherWith(androidx.compose.animation.fadeOut(androidx.compose.animation.core.tween(160)))
        },
        label = "page",
    ) { content(it) }
}
