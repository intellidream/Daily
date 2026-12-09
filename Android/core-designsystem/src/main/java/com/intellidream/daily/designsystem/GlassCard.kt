package com.intellidream.daily.designsystem

import androidx.compose.foundation.ExperimentalFoundationApi
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.combinedClickable
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxScope
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.runtime.Composable
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.shadow
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Shape
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp

enum class GlassIntensity(val blurOpacity: Float) {
    Subtle(0.12f),
    Medium(0.20f),
    Prominent(0.32f);

    val displayName: String
        get() = when (this) {
            Subtle -> "Subtle"
            Medium -> "Medium"
            Prominent -> "Prominent"
        }
}

private val DarkGlassBaseColor = Color(0xFF080F1E).copy(alpha = 0.72f)
private val LightGlassBaseColor = Color.White.copy(alpha = 0.85f)
private val LightGlassShadowColor = Color.Black.copy(alpha = 0.08f)

private val DarkSubtleGradient = Brush.linearGradient(
    colors = listOf(
        Color.White.copy(alpha = GlassIntensity.Subtle.blurOpacity * 0.75f),
        Color.White.copy(alpha = GlassIntensity.Subtle.blurOpacity * 0.35f)
    )
)
private val DarkMediumGradient = Brush.linearGradient(
    colors = listOf(
        Color.White.copy(alpha = GlassIntensity.Medium.blurOpacity * 0.75f),
        Color.White.copy(alpha = GlassIntensity.Medium.blurOpacity * 0.35f)
    )
)
private val DarkProminentGradient = Brush.linearGradient(
    colors = listOf(
        Color.White.copy(alpha = GlassIntensity.Prominent.blurOpacity * 0.75f),
        Color.White.copy(alpha = GlassIntensity.Prominent.blurOpacity * 0.35f)
    )
)

private val LightSubtleGradient = Brush.linearGradient(
    colors = listOf(
        Color.Black.copy(alpha = GlassIntensity.Subtle.blurOpacity * 0.08f),
        Color.Black.copy(alpha = GlassIntensity.Subtle.blurOpacity * 0.02f)
    )
)
private val LightMediumGradient = Brush.linearGradient(
    colors = listOf(
        Color.Black.copy(alpha = GlassIntensity.Medium.blurOpacity * 0.08f),
        Color.Black.copy(alpha = GlassIntensity.Medium.blurOpacity * 0.02f)
    )
)
private val LightProminentGradient = Brush.linearGradient(
    colors = listOf(
        Color.Black.copy(alpha = GlassIntensity.Prominent.blurOpacity * 0.08f),
        Color.Black.copy(alpha = GlassIntensity.Prominent.blurOpacity * 0.02f)
    )
)

private fun glassGradientBrush(isDark: Boolean, intensity: GlassIntensity): Brush = if (isDark) {
    when (intensity) {
        GlassIntensity.Subtle -> DarkSubtleGradient
        GlassIntensity.Medium -> DarkMediumGradient
        GlassIntensity.Prominent -> DarkProminentGradient
    }
} else {
    when (intensity) {
        GlassIntensity.Subtle -> LightSubtleGradient
        GlassIntensity.Medium -> LightMediumGradient
        GlassIntensity.Prominent -> LightProminentGradient
    }
}

private fun Modifier.liquidGlassSurface(
    padding: Dp,
    isDark: Boolean,
    intensity: GlassIntensity,
    shape: Shape
): Modifier = this
    .background(
        color = if (isDark) DarkGlassBaseColor else LightGlassBaseColor,
        shape = shape
    )
    .background(
        brush = glassGradientBrush(isDark, intensity),
        shape = shape
    )
    .border(
        width = 1.dp,
        brush = if (isDark) ThemeColors.glassDarkBorder else ThemeColors.glassLightBorder,
        shape = shape
    )
    .padding(padding)

fun Modifier.liquidGlass(
    cornerRadius: Dp = 16.dp,
    padding: Dp = 16.dp,
    isDark: Boolean = true,
    intensity: GlassIntensity = GlassIntensity.Medium,
    shape: Shape = RoundedCornerShape(cornerRadius)
): Modifier = this
    .then(
        if (!isDark) {
            Modifier.shadow(
                elevation = 4.dp,
                shape = shape,
                ambientColor = LightGlassShadowColor,
                spotColor = LightGlassShadowColor
            )
        } else {
            Modifier
        }
    )
    .clip(shape)
    .liquidGlassSurface(padding = padding, isDark = isDark, intensity = intensity, shape = shape)

@OptIn(androidx.compose.foundation.ExperimentalFoundationApi::class)
@Composable
fun GlassCard(
    modifier: Modifier = Modifier,
    cornerRadius: Dp = 16.dp,
    padding: Dp = 16.dp,
    isDark: Boolean = true,
    intensity: GlassIntensity = GlassIntensity.Medium,
    shape: Shape = RoundedCornerShape(cornerRadius),
    onClick: (() -> Unit)? = null,
    onLongClick: (() -> Unit)? = null,
    content: @Composable BoxScope.() -> Unit
) {
    val clickModifier = if (onClick != null || onLongClick != null) {
        Modifier.combinedClickable(
            onClick = onClick ?: {},
            onLongClick = onLongClick
        )
    } else Modifier

    Box(
        modifier = modifier
            .then(
                if (!isDark) {
                    Modifier.shadow(
                        elevation = 4.dp,
                        shape = shape,
                        ambientColor = LightGlassShadowColor,
                        spotColor = LightGlassShadowColor
                    )
                } else {
                    Modifier
                }
            )
            .clip(shape)
            .then(clickModifier)
            .liquidGlassSurface(
                padding = padding,
                isDark = isDark,
                intensity = intensity,
                shape = shape
            ),
        content = content
    )
}
