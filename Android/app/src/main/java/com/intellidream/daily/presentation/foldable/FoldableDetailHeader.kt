package com.intellidream.daily.presentation.foldable

import androidx.compose.animation.core.animateFloatAsState
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.gestures.detectVerticalDragGestures
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.offset
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.Close
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableFloatStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.shadow
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.platform.LocalHapticFeedback
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.IntOffset
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.intellidream.daily.designsystem.LcarsFontFamily
import com.intellidream.daily.designsystem.LcarsSoundEngine
import com.intellidream.daily.designsystem.LocalDailySkin
import com.intellidream.daily.designsystem.LocalLcarsPalette
import com.intellidream.daily.designsystem.ThemeColors
import kotlin.math.roundToInt

/**
 * Minimalist interactive horizontal drag handle pill for foldable secondary panes.
 * Provides a clean visual cue indicating swipe-down to dismiss without consuming
 * header space or duplicating hub titles and close buttons.
 */
@Composable
fun FoldableDragHandle(
    onDismiss: () -> Unit,
    modifier: Modifier = Modifier
) {
    val haptic = LocalHapticFeedback.current
    val isLcars = LocalDailySkin.current.isLcars
    val palette = LocalLcarsPalette.current
    var dragOffsetY by remember { mutableFloatStateOf(0f) }
    val animatedOffset by animateFloatAsState(dragOffsetY, label = "DragHandleOffset")

    Box(
        modifier = modifier
            .fillMaxWidth()
            .offset { IntOffset(0, animatedOffset.roundToInt()) }
            .pointerInput(Unit) {
                detectVerticalDragGestures(
                    onDragEnd = {
                        if (dragOffsetY > 60f) {
                            if (isLcars) LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.BACK)
                            haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                            onDismiss()
                        }
                        dragOffsetY = 0f
                    },
                    onDragCancel = { dragOffsetY = 0f },
                    onVerticalDrag = { change, dragAmount ->
                        if (dragAmount > 0 || dragOffsetY > 0) {
                            change.consume()
                            dragOffsetY = (dragOffsetY + dragAmount * 0.85f).coerceAtLeast(0f)
                        }
                    }
                )
            }
            .padding(top = 8.dp, bottom = 6.dp),
        contentAlignment = Alignment.Center
    ) {
        if (isLcars) {
            Row(horizontalArrangement = Arrangement.spacedBy(3.dp)) {
                Box(modifier = Modifier.width(34.dp).height(6.dp).clip(CircleShape).background(palette.primary))
                Box(modifier = Modifier.width(18.dp).height(6.dp).clip(CircleShape).background(palette.secondary))
            }
        } else {
            Box(
                modifier = Modifier
                    .width(48.dp)
                    .height(5.dp)
                    .clip(CircleShape)
                    .background(Color.White.copy(alpha = 0.35f))
            )
        }
    }
}

/**
 * Signature Liquid Glass top header bar for the secondary / detail pane on foldables.
 * Features an interactive top drag handle supporting swipe-down to dismiss,
 * title with category icon, and a consistent 40dp circular Liquid Glass (X) close button.
 */
@Composable
fun FoldableDetailHeader(
    title: String,
    icon: ImageVector? = null,
    iconTint: Color = ThemeColors.accentCyan,
    subtitle: String? = null,
    onCloseClick: () -> Unit,
    modifier: Modifier = Modifier,
    trailingContent: (@Composable () -> Unit)? = null
) {
    val haptic = LocalHapticFeedback.current
    val isLcars = LocalDailySkin.current.isLcars
    val palette = LocalLcarsPalette.current
    var dragOffsetY by remember { mutableFloatStateOf(0f) }
    val animatedOffset by animateFloatAsState(dragOffsetY, label = "HeaderDragOffset")

    Column(
        modifier = modifier
            .fillMaxWidth()
            .offset { IntOffset(0, animatedOffset.roundToInt()) }
            .pointerInput(Unit) {
                detectVerticalDragGestures(
                    onDragEnd = {
                        if (dragOffsetY > 70f) {
                            haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                            onCloseClick()
                        }
                        dragOffsetY = 0f
                    },
                    onDragCancel = { dragOffsetY = 0f },
                    onVerticalDrag = { change, dragAmount ->
                        if (dragAmount > 0 || dragOffsetY > 0) {
                            change.consume()
                            dragOffsetY = (dragOffsetY + dragAmount * 0.85f).coerceAtLeast(0f)
                        }
                    }
                )
            }
            .padding(top = 4.dp, bottom = 8.dp),
        horizontalAlignment = Alignment.CenterHorizontally
    ) {
        // Interactive top drag handle pill supporting swipe-down dismiss
        Box(
            modifier = Modifier
                .fillMaxWidth()
                .padding(vertical = 6.dp),
            contentAlignment = Alignment.Center
        ) {
            if (isLcars) {
                Row(horizontalArrangement = Arrangement.spacedBy(3.dp)) {
                    Box(modifier = Modifier.width(34.dp).height(6.dp).clip(CircleShape).background(palette.primary))
                    Box(modifier = Modifier.width(18.dp).height(6.dp).clip(CircleShape).background(palette.secondary))
                }
            } else {
                Box(
                    modifier = Modifier
                        .width(44.dp)
                        .height(5.dp)
                        .clip(CircleShape)
                        .background(Color.White.copy(alpha = 0.32f))
                )
            }
        }

        Spacer(modifier = Modifier.height(6.dp))

        Row(
            modifier = Modifier.fillMaxWidth(),
            horizontalArrangement = Arrangement.SpaceBetween,
            verticalAlignment = Alignment.CenterVertically
        ) {
            Row(
                verticalAlignment = Alignment.CenterVertically,
                modifier = Modifier.weight(1f, fill = false)
            ) {
                if (isLcars) {
                    Box(
                        modifier = Modifier
                            .width(6.dp)
                            .height(34.dp)
                            .clip(RoundedCornerShape(3.dp))
                            .background(palette.primary)
                    )
                    Spacer(modifier = Modifier.width(10.dp))
                } else if (icon != null) {
                    Box(
                        modifier = Modifier
                            .size(38.dp)
                            .clip(RoundedCornerShape(12.dp))
                            .background(iconTint.copy(alpha = 0.15f))
                            .border(1.dp, iconTint.copy(alpha = 0.35f), RoundedCornerShape(12.dp)),
                        contentAlignment = Alignment.Center
                    ) {
                        Icon(
                            imageVector = icon,
                            contentDescription = null,
                            tint = iconTint,
                            modifier = Modifier.size(20.dp)
                        )
                    }
                    Spacer(modifier = Modifier.width(12.dp))
                }

                Column {
                    Text(
                        text = if (isLcars) title.uppercase() else title,
                        color = if (isLcars) palette.textBright else Color.White,
                        fontFamily = if (isLcars) LcarsFontFamily else null,
                        fontSize = if (isLcars) 22.sp else 20.sp,
                        fontWeight = FontWeight.Bold,
                        letterSpacing = if (isLcars) 1.0.sp else (-0.3).sp
                    )
                    if (subtitle != null) {
                        Text(
                            text = subtitle,
                            color = ThemeColors.textSecondary,
                            fontSize = 12.sp,
                            fontWeight = FontWeight.Normal
                        )
                    }
                }
            }

            // Right Actions: Optional trailing pill + Consistent 36dp Circular Glass Close Button (Health Hub parity)
            Row(
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(8.dp)
            ) {
                trailingContent?.invoke()

                Box(
                    modifier = Modifier
                        .size(36.dp)
                        .clip(CircleShape)
                        .background(if (isLcars) palette.alert else Color.White.copy(alpha = 0.08f))
                        .border(1.dp, if (isLcars) Color.Transparent else Color.White.copy(alpha = 0.12f), CircleShape)
                        .clickable {
                            if (isLcars) LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.BACK)
                            haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                            onCloseClick()
                        },
                    contentAlignment = Alignment.Center
                ) {
                    Icon(
                        imageVector = Icons.Rounded.Close,
                        contentDescription = "Close pane",
                        tint = if (isLcars) palette.textOnPill else Color.White,
                        modifier = Modifier.size(18.dp)
                    )
                }
            }
        }
    }
}
