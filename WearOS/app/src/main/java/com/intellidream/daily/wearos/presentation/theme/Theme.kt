package com.intellidream.daily.wearos.presentation.theme

import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.wear.compose.material.MaterialTheme

@Composable
fun DailyWearTheme(
    skin: WearUiSkin = WearUiSkin.DEFAULT,
    content: @Composable () -> Unit
) {
    val tokens = skin.tokens()
    CompositionLocalProvider(LocalWearSkin provides tokens) {
        MaterialTheme(
            colors = dailyWearColorPalette,
            content = content
        )
    }
}
