package com.intellidream.daily.glance

import android.content.Context
import android.content.Intent
import androidx.compose.runtime.Composable
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.DpSize
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.glance.GlanceModifier
import androidx.glance.ImageProvider
import androidx.glance.LocalContext
import androidx.glance.action.Action
import androidx.glance.action.clickable
import androidx.glance.appwidget.action.actionStartActivity
import androidx.glance.appwidget.appWidgetBackground
import androidx.glance.appwidget.cornerRadius
import androidx.glance.background
import androidx.glance.layout.Alignment
import androidx.glance.layout.Box
import androidx.glance.layout.Row
import androidx.glance.layout.fillMaxHeight
import androidx.glance.layout.fillMaxSize
import androidx.glance.layout.height
import androidx.glance.layout.padding
import androidx.glance.layout.width
import androidx.glance.text.FontWeight
import androidx.glance.text.Text
import androidx.glance.text.TextStyle
import androidx.glance.unit.ColorProvider
import com.intellidream.daily.DailyApp
import com.intellidream.daily.R
import com.intellidream.daily.model.AppUiSkin

data class LcarsGlancePalette(
    val primary: Color,
    val secondary: Color,
    val tertiary: Color,
    val accentInfo: Color,
    val bayBg: Color = Color(0xFF0B0E16),
    val textBright: Color = Color.White,
    val textMuted: Color = Color(0xFF94A3B8)
) {
    companion object {
        fun forSkin(skin: AppUiSkin): LcarsGlancePalette {
            return if (skin == AppUiSkin.LcarsPicard) {
                LcarsGlancePalette(
                    primary = Color(0xFF55CCFF),
                    secondary = Color(0xFFF5A623),
                    tertiary = Color(0xFF4F8BFF),
                    accentInfo = Color(0xFF88E0FF),
                    textMuted = Color(0xFF8AB4D8)
                )
            } else {
                LcarsGlancePalette(
                    primary = Color(0xFFFF9900),
                    secondary = Color(0xFFFFCC99),
                    tertiary = Color(0xFFCC99CC),
                    accentInfo = Color(0xFF99CCFF),
                    textMuted = Color(0xFFCC99CC)
                )
            }
        }
    }
}

fun readGlanceSkin(context: Context): AppUiSkin {
    return runCatching {
        DailyApp.instance.settingsRepository.settings.value.uiSkin
    }.getOrDefault(AppUiSkin.LiquidGlass)
}

@Composable
fun LcarsGlanceWidgetRoot(
    skin: AppUiSkin,
    title: String,
    size: DpSize,
    launchIntent: Intent,
    trailingBadge: String? = null,
    trailingBadgeColorInt: Int? = null,
    content: @Composable () -> Unit
) {
    if (!skin.isLcars) {
        Box(
            modifier = GlanceModifier
                .fillMaxSize()
                .appWidgetBackground()
                .background(ImageProvider(R.drawable.widget_background))
                .cornerRadius(22.dp)
                .clickable(actionStartActivity(launchIntent))
        ) {
            content()
        }
        return
    }

    val context = LocalContext.current
    val isSmall = size.width < 200.dp
    val widthPx = (size.width.value * 2.2f).toInt().coerceIn(240, 720)
    val heightPx = (size.height.value * 2.2f).toInt().coerceIn(200, 720)
    val isPicard = (skin == AppUiSkin.LcarsPicard)
    val frameBitmap = WidgetVisualGraphics.createLcarsWidgetFrameBitmap(
        context = context,
        widthPx = widthPx,
        heightPx = heightPx,
        isPicard = isPicard,
        title = title,
        trailingBadge = trailingBadge,
        trailingBadgeColorInt = trailingBadgeColorInt,
        isSmall = isSmall
    )

    Box(
        modifier = GlanceModifier
            .fillMaxSize()
            .appWidgetBackground()
            .background(Color.Black)
            .background(ImageProvider(frameBitmap))
            .cornerRadius(22.dp)
            .clickable(actionStartActivity(launchIntent))
    ) {
        Box(
            modifier = GlanceModifier
                .fillMaxSize()
                .padding(
                    start = if (isSmall) 5.dp else 11.dp,
                    top = 21.dp,
                    end = 5.dp,
                    bottom = if (isSmall) 5.dp else 9.dp
                )
        ) {
            content()
        }
    }
}

@Composable
fun LcarsGlanceActionButton(
    label: String,
    fillColor: Color,
    height: Dp,
    onClick: Action,
    modifier: GlanceModifier = GlanceModifier,
    textColor: Color = Color.Black,
    cornerRadiusDp: Dp = 4.dp
) {
    Box(
        modifier = modifier
            .height(height)
            .background(fillColor)
            .cornerRadius(cornerRadiusDp)
            .clickable(onClick),
        contentAlignment = Alignment.Center
    ) {
        Text(
            text = label.uppercase(),
            style = TextStyle(
                color = ColorProvider(textColor),
                fontSize = if (height >= 30.dp) 11.sp else 10.sp,
                fontWeight = FontWeight.Bold
            ),
            maxLines = 1
        )
    }
}

@Composable
fun LcarsGlanceDataBay(
    accentColor: Color,
    modifier: GlanceModifier = GlanceModifier,
    content: @Composable () -> Unit
) {
    Row(
        modifier = modifier
            .background(Color(0xFF0B0E16))
            .cornerRadius(4.dp),
        verticalAlignment = Alignment.CenterVertically
    ) {
        Box(
            modifier = GlanceModifier
                .width(3.dp)
                .fillMaxHeight()
                .background(accentColor)
        ) {}
        Box(
            modifier = GlanceModifier
                .defaultWeight()
                .padding(horizontal = 7.dp, vertical = 4.dp)
        ) {
            content()
        }
    }
}
