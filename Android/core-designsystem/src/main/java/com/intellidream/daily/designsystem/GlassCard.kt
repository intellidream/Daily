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
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.sp
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.drawWithCache
import androidx.compose.ui.draw.shadow
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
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

private val LcarsCardShape16 = RoundedCornerShape(topStart = 16.dp, bottomStart = 16.dp, topEnd = 4.dp, bottomEnd = 4.dp)

private fun Modifier.lcarsSpineDraw(palette: LcarsPalette): Modifier = this.drawWithCache {
    val barWidth = 5.dp.toPx()
    val gap = 2.dp.toPx()
    val bottomStub = 10.dp.toPx().coerceAtMost(size.height * 0.35f)
    val topHeight = (size.height - bottomStub - gap).coerceAtLeast(0f)
    onDrawBehind {
        if (topHeight > 0f) {
            drawRect(color = palette.primary, topLeft = Offset.Zero, size = Size(barWidth, topHeight))
        }
        drawRect(
            color = palette.tertiary,
            topLeft = Offset(0f, topHeight + gap),
            size = Size(barWidth, bottomStub)
        )
    }
}

private fun Modifier.liquidGlassSurface(
    padding: Dp,
    isDark: Boolean,
    intensity: GlassIntensity,
    shape: Shape
): Modifier {
    val skin = com.intellidream.daily.model.ActiveUiSkinCache.current
    if (skin.isLcars) {
        val p = LcarsPalette.forSkin(skin)
        return this
            .background(color = p.surface, shape = shape)
            .lcarsSpineDraw(p)
            .border(width = 1.dp, color = p.borderSubtle, shape = shape)
            .padding(start = padding + 6.dp, end = padding, top = padding, bottom = padding)
    }
    return this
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
}

fun Modifier.liquidGlass(
    cornerRadius: Dp = 16.dp,
    padding: Dp = 16.dp,
    isDark: Boolean = true,
    intensity: GlassIntensity = GlassIntensity.Medium,
    shape: Shape = RoundedCornerShape(cornerRadius)
): Modifier {
    val isLcars = com.intellidream.daily.model.ActiveUiSkinCache.current.isLcars
    val effectiveShape = if (isLcars) {
        val leftR = cornerRadius.coerceAtMost(18.dp)
        RoundedCornerShape(topStart = leftR, bottomStart = leftR, topEnd = 4.dp, bottomEnd = 4.dp)
    } else shape
    return this
        .then(
            if (!isDark && !isLcars) {
                Modifier.shadow(
                    elevation = 4.dp,
                    shape = effectiveShape,
                    ambientColor = LightGlassShadowColor,
                    spotColor = LightGlassShadowColor
                )
            } else {
                Modifier
            }
        )
        .clip(effectiveShape)
        .liquidGlassSurface(padding = padding, isDark = isDark, intensity = intensity, shape = effectiveShape)
}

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
    panelCode: String? = null,
    content: @Composable BoxScope.() -> Unit
) {
    val skin = LocalDailySkin.current
    val isLcars = skin.isLcars
    val showPanelCode = isLcars && !panelCode.isNullOrBlank() && com.intellidream.daily.model.ActiveUiSkinCache.panelCodesEnabled
    val effectiveShape = if (isLcars) {
        if (cornerRadius == 16.dp) LcarsCardShape16 else {
            val leftR = cornerRadius.coerceAtMost(18.dp)
            RoundedCornerShape(topStart = leftR, bottomStart = leftR, topEnd = 4.dp, bottomEnd = 4.dp)
        }
    } else shape

    val clickModifier = if (onClick != null || onLongClick != null) {
        Modifier.combinedClickable(
            onClick = {
                if (isLcars) LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.TAP)
                onClick?.invoke()
            },
            onLongClick = onLongClick
        )
    } else Modifier

    Box(
        modifier = modifier
            .then(
                if (!isDark && !isLcars) {
                    Modifier.shadow(
                        elevation = 4.dp,
                        shape = effectiveShape,
                        ambientColor = LightGlassShadowColor,
                        spotColor = LightGlassShadowColor
                    )
                } else {
                    Modifier
                }
            )
            .clip(effectiveShape)
            .then(clickModifier)
            .liquidGlassSurface(
                padding = padding,
                isDark = isDark,
                intensity = intensity,
                shape = effectiveShape
            )
    ) {
        content()
        if (showPanelCode && panelCode != null) {
            val p = LocalLcarsPalette.current
            Text(
                text = panelCode,
                color = p.textMuted.copy(alpha = 0.72f),
                fontFamily = LcarsFontFamily,
                fontSize = 9.sp,
                fontWeight = FontWeight.Bold,
                letterSpacing = 0.8.sp,
                maxLines = 1,
                softWrap = false,
                modifier = Modifier.align(Alignment.TopEnd)
            )
        }
    }
}
