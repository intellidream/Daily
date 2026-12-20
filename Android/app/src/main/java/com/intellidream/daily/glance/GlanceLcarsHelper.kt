package com.intellidream.daily.glance

import android.content.Context
import android.content.Intent
import androidx.compose.runtime.Composable
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.unit.DpSize
import androidx.compose.ui.unit.dp
import androidx.glance.GlanceModifier
import androidx.glance.ImageProvider
import androidx.glance.action.clickable
import androidx.glance.appwidget.action.actionStartActivity
import androidx.glance.appwidget.appWidgetBackground
import androidx.glance.appwidget.cornerRadius
import androidx.glance.background
import androidx.glance.layout.Box
import androidx.glance.layout.fillMaxSize
import androidx.glance.layout.padding
import com.intellidream.daily.DailyApp
import com.intellidream.daily.R
import com.intellidream.daily.model.AppUiSkin

fun readGlanceSkin(context: Context): AppUiSkin {
    return runCatching {
        DailyApp.instance.settingsRepository.settings.value.uiSkin
    }.getOrDefault(AppUiSkin.LiquidGlass)
}

@Composable
fun LcarsGlanceWidgetRoot(
    skin: AppUiSkin,
    headerCode: String,
    size: DpSize,
    launchIntent: Intent,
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

    val widthPx = (size.width.value * 2.5f).toInt().coerceIn(240, 900)
    val heightPx = (size.height.value * 2.5f).toInt().coerceIn(200, 900)
    val isPicard = (skin == AppUiSkin.LcarsPicard)
    val frameBitmap = WidgetVisualGraphics.createLcarsWidgetFrameBitmap(
        widthPx = widthPx,
        heightPx = heightPx,
        isPicard = isPicard,
        headerCode = headerCode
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
                .padding(start = 8.dp, top = 14.dp)
        ) {
            content()
        }
    }
}
