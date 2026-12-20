package com.intellidream.daily.wearos.presentation.theme

import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.runtime.Composable
import androidx.compose.runtime.Immutable
import androidx.compose.runtime.staticCompositionLocalOf
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.text.ExperimentalTextApi
import androidx.compose.ui.text.font.Font
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontVariation
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.wear.compose.material.Text
import com.intellidream.daily.wearos.R

enum class WearUiSkin(val storageKey: String, val shortLabel: String) {
    DEFAULT("default", "Orbit"),
    LCARS_CLASSIC("lcars_classic", "TNG"),
    LCARS_PICARD("lcars_picard", "Picard");

    val isLcars: Boolean get() = this != DEFAULT

    companion object {
        fun fromKey(key: String?): WearUiSkin = when (key) {
            LCARS_CLASSIC.storageKey -> LCARS_CLASSIC
            LCARS_PICARD.storageKey -> LCARS_PICARD
            else -> DEFAULT
        }
    }
}

@OptIn(ExperimentalTextApi::class)
val LcarsWearFontFamily: FontFamily = FontFamily(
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

@Immutable
data class WearSkinTokens(
    val skin: WearUiSkin,
    val isLcars: Boolean,
    val canvas: Color,
    val surface: Color,
    val border: Color,
    val primary: Color,
    val secondary: Color,
    val accent: Color,
    val info: Color,
    val highlight: Color,
    val alert: Color,
    val textPrimary: Color,
    val textMuted: Color,
    val textOnBar: Color,
    val chipShape: RoundedCornerShape,
    val cardShape: RoundedCornerShape,
    val titleFont: FontFamily
)

// Top-level pre-allocated immutable singletons — ZERO heap allocations inside ScalingLazyColumn!
val DefaultChipShape = RoundedCornerShape(24.dp)
val DefaultCardShape = RoundedCornerShape(16.dp)
val LcarsChipShape = RoundedCornerShape(topStart = 20.dp, bottomStart = 20.dp, topEnd = 6.dp, bottomEnd = 6.dp)
val LcarsCardShape = RoundedCornerShape(topStart = 18.dp, bottomStart = 18.dp, topEnd = 6.dp, bottomEnd = 6.dp)
val LcarsPillShape = RoundedCornerShape(topStart = 14.dp, bottomStart = 14.dp, topEnd = 4.dp, bottomEnd = 4.dp)
val LcarsPillRightShape = RoundedCornerShape(topStart = 4.dp, bottomStart = 4.dp, topEnd = 14.dp, bottomEnd = 14.dp)

val DefaultWearTokens = WearSkinTokens(
    skin = WearUiSkin.DEFAULT,
    isLcars = false,
    canvas = Color(0xFF000000),
    surface = Color(0xFF161A22),
    border = Color(0x14FFFFFF),
    primary = Color(0xFF00E5FF),
    secondary = Color(0xFF94A3B8),
    accent = Color(0xFF38BDF8),
    info = Color(0xFF34D399),
    highlight = Color(0xFF00E5FF),
    alert = Color(0xFFFF453A),
    textPrimary = Color.White,
    textMuted = Color(0x80FFFFFF),
    textOnBar = Color.Black,
    chipShape = DefaultChipShape,
    cardShape = DefaultCardShape,
    titleFont = FontFamily.Default
)

val LcarsClassicWearTokens = WearSkinTokens(
    skin = WearUiSkin.LCARS_CLASSIC,
    isLcars = true,
    canvas = Color(0xFF000000),
    surface = Color(0xFF0D0D12),
    border = Color(0xFFFF9900),
    primary = Color(0xFFFF9900),
    secondary = Color(0xFFFFCC99),
    accent = Color(0xFFCC99CC),
    info = Color(0xFF9999FF),
    highlight = Color(0xFF99CCFF),
    alert = Color(0xFFCC4444),
    textPrimary = Color(0xFFFFEECC),
    textMuted = Color(0xFFCC9966),
    textOnBar = Color.Black,
    chipShape = LcarsChipShape,
    cardShape = LcarsCardShape,
    titleFont = LcarsWearFontFamily
)

val LcarsPicardWearTokens = WearSkinTokens(
    skin = WearUiSkin.LCARS_PICARD,
    isLcars = true,
    canvas = Color(0xFF000000),
    surface = Color(0xFF080C14),
    border = Color(0xFF55CCFF),
    primary = Color(0xFF55CCFF),
    secondary = Color(0xFFF5A623),
    accent = Color(0xFF4F8BFF),
    info = Color(0xFF7CA6D8),
    highlight = Color(0xFF88E0FF),
    alert = Color(0xFFFF3B30),
    textPrimary = Color(0xFFE8F4FF),
    textMuted = Color(0xFF88B8D8),
    textOnBar = Color.Black,
    chipShape = LcarsChipShape,
    cardShape = LcarsCardShape,
    titleFont = LcarsWearFontFamily
)

fun WearUiSkin.tokens(): WearSkinTokens = when (this) {
    WearUiSkin.LCARS_CLASSIC -> LcarsClassicWearTokens
    WearUiSkin.LCARS_PICARD -> LcarsPicardWearTokens
    WearUiSkin.DEFAULT -> DefaultWearTokens
}

val LocalWearSkin = staticCompositionLocalOf { DefaultWearTokens }

// Pre-allocated Stroke singleton for the static Radial LCARS bezel overlay
private val BezelArcStroke = Stroke(width = 8f, cap = StrokeCap.Butt)

/**
 * Static Radial LCARS bezel collar rendered as a non-scrolling sibling above HorizontalPager.
 * Zero redraws during ScalingLazyColumn rotary/finger scrolling!
 */
@Composable
fun RadialLcarsBezelOverlay(tokens: WearSkinTokens) {
    if (!tokens.isLcars) return
    val primary = tokens.primary
    val accent = tokens.accent
    val highlight = tokens.highlight
    val secondary = tokens.secondary

    Canvas(modifier = Modifier.fillMaxSize()) {
        val inset = 7f
        val diameter = size.minDimension - inset * 2f
        val topLeft = Offset((size.width - diameter) / 2f, (size.height - diameter) / 2f)
        val arcSize = Size(diameter, diameter)

        // Upper segmented LCARS bezel collar (-150° to -30°)
        drawArc(
            color = primary,
            startAngle = -148f,
            sweepAngle = 44f,
            useCenter = false,
            topLeft = topLeft,
            size = arcSize,
            style = BezelArcStroke
        )
        drawArc(
            color = accent,
            startAngle = -99f,
            sweepAngle = 22f,
            useCenter = false,
            topLeft = topLeft,
            size = arcSize,
            style = BezelArcStroke
        )
        drawArc(
            color = highlight,
            startAngle = -72f,
            sweepAngle = 40f,
            useCenter = false,
            topLeft = topLeft,
            size = arcSize,
            style = BezelArcStroke
        )

        // Subtle lower bracket accent (72° to 108°)
        drawArc(
            color = secondary,
            startAngle = 72f,
            sweepAngle = 36f,
            useCenter = false,
            topLeft = topLeft,
            size = arcSize,
            style = BezelArcStroke
        )
    }
}

/**
 * Compact zero-allocation LCARS header bar used across all Wear OS screens.
 */
@Composable
fun WearLcarsHeaderPill(
    title: String,
    accent: Color,
    code: String? = null,
    modifier: Modifier = Modifier
) {
    val tokens = LocalWearSkin.current
    Row(
        verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.spacedBy(4.dp),
        modifier = modifier
            .fillMaxWidth(0.76f)
            .padding(top = 4.dp, bottom = 2.dp)
    ) {
        Box(
            modifier = Modifier
                .weight(1f)
                .height(18.dp)
                .clip(LcarsPillShape)
                .background(accent)
                .padding(horizontal = 8.dp),
            contentAlignment = Alignment.CenterStart
        ) {
            Text(
                text = title,
                fontFamily = tokens.titleFont,
                fontSize = 10.sp,
                fontWeight = FontWeight.Bold,
                color = tokens.textOnBar,
                maxLines = 1,
                softWrap = false,
                overflow = TextOverflow.Ellipsis
            )
        }
        if (code != null) {
            Box(
                modifier = Modifier
                    .height(18.dp)
                    .clip(LcarsPillRightShape)
                    .background(tokens.secondary)
                    .padding(horizontal = 6.dp),
                contentAlignment = Alignment.Center
            ) {
                Text(
                    text = code,
                    fontFamily = tokens.titleFont,
                    fontSize = 9.sp,
                    fontWeight = FontWeight.Bold,
                    color = tokens.textOnBar,
                    maxLines = 1,
                    softWrap = false
                )
            }
        } else {
            Box(
                modifier = Modifier
                    .size(12.dp)
                    .clip(CircleShape)
                    .background(tokens.secondary)
            )
        }
    }
}
