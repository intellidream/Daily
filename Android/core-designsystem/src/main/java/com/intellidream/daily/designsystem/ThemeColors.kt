package com.intellidream.daily.designsystem

import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import com.intellidream.daily.model.ActiveUiSkinCache

private val GlassBgStop0 = Color(0xFF030609)
private val GlassBgStop1 = Color(0xFF050F1A)
private val GlassBgStop2 = Color(0xFF0D1A35)
private val GlassBgStop3 = Color(0xFF132B4A)
private val GlassPanelSurface = Color(0xFF090F1E)
private val GlassPanelElevated = Color(0xFF0D182E)
private val GlassPanelCanvas = Color(0xFF060B16)

private val GlassAccentCyan = Color(0xFF00E5FF)
private val GlassAccentBlue = Color(0xFF4A9EFF)
private val GlassAccentPink = Color(0xFFFF2D55)
private val GlassAccentPurple = Color(0xFFAF52DE)
private val GlassAccentGreen = Color(0xFF00E676)
private val GlassAccentOrange = Color(0xFFFF9500)
private val GlassAccentYellow = Color(0xFFFFD600)
private val GlassGlowPurple = Color(0xFF8A2BE2)
private val GlassError = Color(0xFFFF6B6B)
private val GlassWarning = Color(0xFFFFD166)
private val GlassSuccess = Color(0xFF00E676)
private val GlassFgMutedDark = Color.White.copy(alpha = 0.70f)
private val GlassTextMuted = Color.White.copy(alpha = 0.45f)

private val GlassDarkBorderBrush = Brush.linearGradient(
    colors = listOf(
        Color.White.copy(alpha = 0.35f),
        Color.White.copy(alpha = 0.10f),
        Color.Transparent,
        Color.White.copy(alpha = 0.18f)
    )
)

private val GlassLightBorderBrush = Brush.linearGradient(
    colors = listOf(
        Color.Black.copy(alpha = 0.18f),
        Color.Black.copy(alpha = 0.06f),
        Color.Transparent,
        Color.Black.copy(alpha = 0.12f)
    )
)

private val GlassBackgroundGradientBrush = Brush.verticalGradient(
    colors = listOf(GlassBgStop0, GlassBgStop1, GlassBgStop2, GlassBgStop3)
)

private val GlassActiveTabIndicatorBrush = Brush.linearGradient(
    colors = listOf(
        GlassAccentBlue.copy(alpha = 0.65f),
        GlassAccentCyan.copy(alpha = 0.40f)
    )
)

private val ClassicActiveTabBrush = Brush.linearGradient(
    colors = listOf(LcarsPalette.Classic.primary, LcarsPalette.Classic.primary)
)

private val PicardActiveTabBrush = Brush.linearGradient(
    colors = listOf(LcarsPalette.Picard.primary, LcarsPalette.Picard.primary)
)

object ThemeColors {
    val isLcars: Boolean
        get() = ActiveUiSkinCache.current.isLcars

    val lcarsPalette: LcarsPalette
        get() = LcarsPalette.forSkin(ActiveUiSkinCache.current)

    // Background stops (Liquid Glass navy gradient OR LCARS pure OLED black)
    val bgStop0: Color get() = if (isLcars) Color.Black else GlassBgStop0
    val bgStop1: Color get() = if (isLcars) Color.Black else GlassBgStop1
    val bgStop2: Color get() = if (isLcars) Color.Black else GlassBgStop2
    val bgStop3: Color get() = if (isLcars) Color.Black else GlassBgStop3

    // Semantic deep-hub panel surfaces (Liquid Glass navy preserved byte-for-byte when !isLcars)
    val panelSurface: Color get() = if (isLcars) lcarsPalette.surface else GlassPanelSurface
    val panelElevated: Color get() = if (isLcars) lcarsPalette.surfaceElevated else GlassPanelElevated
    val panelCanvas: Color get() = if (isLcars) Color.Black else GlassPanelCanvas

    // Light theme background
    val lightBgColor = Color(0xFFD4C9B0)

    // Accent Glow & Highlights
    val accentCyan: Color get() = if (isLcars) lcarsPalette.primary else GlassAccentCyan
    val accentBlue: Color get() = if (isLcars) lcarsPalette.quaternary else GlassAccentBlue
    val accentPink: Color get() = if (isLcars) lcarsPalette.alert else GlassAccentPink
    val accentPurple: Color get() = if (isLcars) lcarsPalette.tertiary else GlassAccentPurple
    val accentGreen: Color get() = if (isLcars) lcarsPalette.success else GlassAccentGreen
    val accentOrange: Color get() = if (isLcars) lcarsPalette.secondary else GlassAccentOrange
    val accentYellow: Color get() = if (isLcars) lcarsPalette.secondary else GlassAccentYellow
    val glowPurple: Color get() = if (isLcars) lcarsPalette.tertiary else GlassGlowPurple

    // Status colors
    val error: Color get() = if (isLcars) lcarsPalette.alert else GlassError
    val warning: Color get() = if (isLcars) lcarsPalette.secondary else GlassWarning
    val success: Color get() = if (isLcars) lcarsPalette.success else GlassSuccess

    // Foreground / Text
    val fgPrimaryDark: Color get() = if (isLcars) lcarsPalette.textBright else Color.White
    val fgMutedDark: Color get() = if (isLcars) lcarsPalette.textMuted else GlassFgMutedDark
    val textSecondary: Color get() = if (isLcars) lcarsPalette.textMuted else GlassFgMutedDark
    val textMuted: Color get() = if (isLcars) lcarsPalette.textMuted.copy(alpha = 0.68f) else GlassTextMuted
    val fgPrimaryLight = Color(0xFF1A1A1A)
    val fgMutedLight = Color(0xFF1A1A1A).copy(alpha = 0.65f)

    // Borders & gradients (all pre-allocated for 120Hz zero-allocation scroll)
    val glassDarkBorder: Brush
        get() = if (isLcars) lcarsPalette.borderBrush else GlassDarkBorderBrush

    val glassLightBorder: Brush = GlassLightBorderBrush

    val backgroundGradient: Brush
        get() = if (isLcars) LcarsPalette.BlackCanvasBrush else GlassBackgroundGradientBrush

    val activeTabIndicatorBrush: Brush
        get() = when (ActiveUiSkinCache.current) {
            com.intellidream.daily.model.AppUiSkin.LcarsClassic -> ClassicActiveTabBrush
            com.intellidream.daily.model.AppUiSkin.LcarsPicard -> PicardActiveTabBrush
            com.intellidream.daily.model.AppUiSkin.LiquidGlass -> GlassActiveTabIndicatorBrush
        }
}
