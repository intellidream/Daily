package com.intellidream.daily.designsystem

import androidx.compose.animation.core.animateFloatAsState
import androidx.compose.animation.core.spring
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.interaction.collectIsPressedAsState
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.RowScope
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.remember
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.scale
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.compose.ui.platform.LocalHapticFeedback
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp

@Composable
fun GlassButton(
    onClick: () -> Unit,
    modifier: Modifier = Modifier,
    cornerRadius: Dp = 12.dp,
    paddingHorizontal: Dp = 16.dp,
    paddingVertical: Dp = 10.dp,
    isDark: Boolean = true,
    enabled: Boolean = true,
    isDestructive: Boolean = false,
    content: @Composable RowScope.() -> Unit
) {
    val interactionSource = remember { MutableInteractionSource() }
    val isPressed by interactionSource.collectIsPressedAsState()
    val haptic = LocalHapticFeedback.current

    val skin = LocalDailySkin.current
    val isLcars = skin.isLcars
    val palette = LocalLcarsPalette.current

    val scale by animateFloatAsState(
        targetValue = if (isPressed) 0.95f else 1.0f,
        animationSpec = spring(dampingRatio = 0.75f, stiffness = 400f),
        label = "GlassButtonPressScale"
    )

    val surfaceModifier = if (isLcars) {
        if (isDestructive) {
            Modifier
                .clip(CircleShape)
                .background(palette.alert.copy(alpha = if (isPressed) 0.72f else 1.0f), CircleShape)
        } else {
            Modifier
                .clip(CircleShape)
                .background(palette.quaternary.copy(alpha = if (isPressed) 0.34f else 0.18f), CircleShape)
                .border(1.5.dp, palette.quaternary, CircleShape)
        }
    } else {
        Modifier.liquidGlass(
            cornerRadius = cornerRadius,
            padding = 0.dp,
            isDark = isDark,
            intensity = GlassIntensity.Medium,
            shape = RoundedCornerShape(cornerRadius)
        )
    }

    Box(
        modifier = modifier
            .scale(scale)
            .then(surfaceModifier)
            .clickable(
                interactionSource = interactionSource,
                indication = null,
                enabled = enabled
            ) {
                if (isLcars) {
                    LcarsSoundEngine.play(
                        if (isDestructive) LcarsSoundEngine.SoundEffect.ALERT
                        else LcarsSoundEngine.SoundEffect.TAP
                    )
                }
                haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                onClick()
            },
        contentAlignment = Alignment.Center
    ) {
        Row(
            modifier = Modifier.padding(horizontal = paddingHorizontal, vertical = paddingVertical),
            verticalAlignment = Alignment.CenterVertically,
            content = content
        )
    }
}
