package com.intellidream.daily.designsystem

import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.Immutable
import androidx.compose.runtime.staticCompositionLocalOf
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.ExperimentalTextApi
import androidx.compose.ui.text.font.Font
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontVariation
import androidx.compose.ui.text.font.FontWeight
import com.intellidream.daily.model.ActiveUiSkinCache
import com.intellidream.daily.model.AppUiSkin
import java.util.Calendar
import java.util.Locale

@Immutable
data class LcarsPalette(
    val presetName: String,
    val canvasHex: String,
    val surfaceHex: String,
    val surfaceElevatedHex: String,
    val primaryHex: String,
    val secondaryHex: String,
    val tertiaryHex: String,
    val quaternaryHex: String,
    val accentInfoHex: String,
    val alertHex: String,
    val successHex: String,
    val textPrimaryHex: String,
    val textBrightHex: String,
    val textMutedHex: String,
    val canvas: Color,
    val surface: Color,
    val surfaceElevated: Color,
    val primary: Color,
    val secondary: Color,
    val tertiary: Color,
    val quaternary: Color,
    val accentInfo: Color,
    val alert: Color,
    val success: Color,
    val textPrimary: Color,
    val textBright: Color,
    val textMuted: Color,
    val textOnPill: Color
) {
    val borderSubtle: Color = primary.copy(alpha = 0.28f)
    val swatchColors: List<Color> = listOf(primary, secondary, tertiary)
    val pillCycle: List<Color> = listOf(primary, secondary, tertiary, quaternary, accentInfo)
    val borderBrush: Brush = Brush.linearGradient(
        colors = listOf(primary.copy(alpha = 0.45f), tertiary.copy(alpha = 0.28f))
    )
    val blackCanvasBrush: Brush = BlackCanvasBrush

    fun pillColor(index: Int): Color {
        val safe = ((index % pillCycle.size) + pillCycle.size) % pillCycle.size
        return pillCycle[safe]
    }

    companion object {
        val BlackCanvasBrush: Brush = Brush.verticalGradient(listOf(Color.Black, Color.Black))

        val Classic = LcarsPalette(
            presetName = "TNG",
            canvasHex = "000000",
            surfaceHex = "08080B",
            surfaceElevatedHex = "121118",
            primaryHex = "FF9900",
            secondaryHex = "FFCC99",
            tertiaryHex = "CC99CC",
            quaternaryHex = "9999FF",
            accentInfoHex = "99CCFF",
            alertHex = "CC4444",
            successHex = "66CC99",
            textPrimaryHex = "FFCC99",
            textBrightHex = "FFFFFF",
            textMutedHex = "CC99CC",
            canvas = Color(0xFF000000),
            surface = Color(0xFF08080B),
            surfaceElevated = Color(0xFF121118),
            primary = Color(0xFFFF9900),
            secondary = Color(0xFFFFCC99),
            tertiary = Color(0xFFCC99CC),
            quaternary = Color(0xFF9999FF),
            accentInfo = Color(0xFF99CCFF),
            alert = Color(0xFFCC4444),
            success = Color(0xFF66CC99),
            textPrimary = Color(0xFFFFCC99),
            textBright = Color(0xFFFFFFFF),
            textMuted = Color(0xFFCC99CC),
            textOnPill = Color(0xFF000000)
        )

        val Picard = LcarsPalette(
            presetName = "PICARD",
            canvasHex = "000000",
            surfaceHex = "060A11",
            surfaceElevatedHex = "0E1522",
            primaryHex = "55CCFF",
            secondaryHex = "F5A623",
            tertiaryHex = "4F8BFF",
            quaternaryHex = "7CA6D8",
            accentInfoHex = "88E0FF",
            alertHex = "FF3B30",
            successHex = "34D399",
            textPrimaryHex = "E6F2FF",
            textBrightHex = "FFFFFF",
            textMutedHex = "8AB4D8",
            canvas = Color(0xFF000000),
            surface = Color(0xFF060A11),
            surfaceElevated = Color(0xFF0E1522),
            primary = Color(0xFF55CCFF),
            secondary = Color(0xFFF5A623),
            tertiary = Color(0xFF4F8BFF),
            quaternary = Color(0xFF7CA6D8),
            accentInfo = Color(0xFF88E0FF),
            alert = Color(0xFFFF3B30),
            success = Color(0xFF34D399),
            textPrimary = Color(0xFFE6F2FF),
            textBright = Color(0xFFFFFFFF),
            textMuted = Color(0xFF8AB4D8),
            textOnPill = Color(0xFF000000)
        )

        fun forSkin(skin: AppUiSkin): LcarsPalette = when (skin) {
            AppUiSkin.LcarsPicard -> Picard
            AppUiSkin.LcarsClassic, AppUiSkin.LiquidGlass -> Classic
        }
    }
}

object LcarsStardate {
    fun value(calendar: Calendar = Calendar.getInstance()): Double {
        val year = calendar.get(Calendar.YEAR)
        val dayOfYear = calendar.get(Calendar.DAY_OF_YEAR)
        val daysInYear = calendar.getActualMaximum(Calendar.DAY_OF_YEAR).coerceAtLeast(365)
        val hour = calendar.get(Calendar.HOUR_OF_DAY)
        val minute = calendar.get(Calendar.MINUTE)
        val fraction = ((dayOfYear - 1) + (hour + minute / 60.0) / 24.0) / daysInYear.toDouble()
        return 41000.0 + (year - 1987) * 1000.0 + fraction * 1000.0
    }

    fun currentString(): String = String.format(Locale.US, "SD %.1f", value())
}

@OptIn(ExperimentalTextApi::class)
val LcarsFontFamily: FontFamily = FontFamily(
    Font(
        resId = R.font.antonio,
        weight = FontWeight.Normal,
        variationSettings = FontVariation.Settings(FontVariation.weight(400))
    ),
    Font(
        resId = R.font.antonio,
        weight = FontWeight.SemiBold,
        variationSettings = FontVariation.Settings(FontVariation.weight(600))
    ),
    Font(
        resId = R.font.antonio,
        weight = FontWeight.Bold,
        variationSettings = FontVariation.Settings(FontVariation.weight(700))
    )
)

val LocalDailySkin = staticCompositionLocalOf { AppUiSkin.LiquidGlass }
val LocalLcarsPalette = staticCompositionLocalOf { LcarsPalette.Classic }
val LocalLcarsCommandDeckEnabled = staticCompositionLocalOf { true }
val LocalLcarsDockedRailEnabled = staticCompositionLocalOf { false }

@Composable
fun DailyTheme(
    skin: AppUiSkin,
    soundEffectsEnabled: Boolean,
    soundVolume: Float = 0.85f,
    soundNavEnabled: Boolean = true,
    soundActionsEnabled: Boolean = true,
    soundAlertsEnabled: Boolean = true,
    panelCodesEnabled: Boolean = true,
    commandDeckEnabled: Boolean = true,
    dockedRailEnabled: Boolean = false,
    content: @Composable () -> Unit
) {
    ActiveUiSkinCache.current = skin
    ActiveUiSkinCache.soundEffectsEnabled = soundEffectsEnabled
    ActiveUiSkinCache.soundVolume = soundVolume.coerceIn(0.15f, 1.0f)
    ActiveUiSkinCache.soundNavEnabled = soundNavEnabled
    ActiveUiSkinCache.soundActionsEnabled = soundActionsEnabled
    ActiveUiSkinCache.soundAlertsEnabled = soundAlertsEnabled
    ActiveUiSkinCache.panelCodesEnabled = panelCodesEnabled
    ActiveUiSkinCache.commandDeckEnabled = commandDeckEnabled
    ActiveUiSkinCache.dockedRailEnabled = dockedRailEnabled
    val palette = LcarsPalette.forSkin(skin)
    CompositionLocalProvider(
        LocalDailySkin provides skin,
        LocalLcarsPalette provides palette,
        LocalLcarsCommandDeckEnabled provides commandDeckEnabled,
        LocalLcarsDockedRailEnabled provides dockedRailEnabled,
        content = content
    )
}
