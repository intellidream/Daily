package com.intellidream.daily.presentation.feedback

import androidx.compose.foundation.ExperimentalFoundationApi
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.combinedClickable
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.AdminPanelSettings
import androidx.compose.material.icons.rounded.Feedback
import androidx.compose.material.icons.rounded.Inbox
import androidx.compose.material.icons.rounded.Lightbulb
import androidx.compose.material.icons.rounded.RateReview
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.shadow
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.compose.ui.platform.LocalHapticFeedback
import androidx.compose.ui.unit.dp
import com.intellidream.daily.designsystem.LcarsSoundEngine
import com.intellidream.daily.designsystem.LocalDailySkin
import com.intellidream.daily.designsystem.LocalLcarsPalette
import com.intellidream.daily.designsystem.ThemeColors

@OptIn(ExperimentalFoundationApi::class)
@Composable
fun QuickFeedbackFloatingOrb(
    isAdmin: Boolean,
    onQuickCapture: () -> Unit,
    onOpenMyFeedback: () -> Unit,
    onOpenFeatureBoard: () -> Unit,
    onOpenAdminHub: () -> Unit,
    modifier: Modifier = Modifier
) {
    val haptic = LocalHapticFeedback.current
    val isLcars = LocalDailySkin.current.isLcars
    val palette = LocalLcarsPalette.current
    var showMenu by remember { mutableStateOf(false) }

    Box(modifier = modifier) {
        Box(
            modifier = Modifier
                .size(if (isLcars) 44.dp else 46.dp)
                .then(
                    if (isLcars) {
                        Modifier
                            .clip(CircleShape)
                            .background(palette.tertiary, CircleShape)
                    } else {
                        Modifier
                            .shadow(12.dp, CircleShape, ambientColor = Color.Black.copy(alpha = 0.45f))
                            .clip(CircleShape)
                            .background(
                                Brush.linearGradient(
                                    listOf(
                                        Color(0xFF0E1B30).copy(alpha = 0.88f),
                                        Color(0xFF0A1424).copy(alpha = 0.92f)
                                    )
                                )
                            )
                            .border(
                                width = 1.dp,
                                brush = Brush.linearGradient(
                                    listOf(ThemeColors.accentCyan.copy(alpha = 0.65f), Color.White.copy(alpha = 0.18f))
                                ),
                                shape = CircleShape
                            )
                    }
                )
                .combinedClickable(
                    onClick = {
                        if (isLcars) LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.TAP)
                        haptic.performHapticFeedback(HapticFeedbackType.TextHandleMove)
                        onQuickCapture()
                    },
                    onLongClick = {
                        haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                        showMenu = true
                    }
                ),
            contentAlignment = Alignment.Center
        ) {
            Icon(
                imageVector = Icons.Rounded.Feedback,
                contentDescription = "Send Feedback",
                tint = if (isLcars) palette.textOnPill else ThemeColors.accentCyan,
                modifier = Modifier.size(20.dp)
            )
        }

        DropdownMenu(
            expanded = showMenu,
            onDismissRequest = { showMenu = false }
        ) {
            DropdownMenuItem(
                text = { Text("Send Feedback") },
                leadingIcon = { Icon(Icons.Rounded.RateReview, contentDescription = null) },
                onClick = {
                    showMenu = false
                    onQuickCapture()
                }
            )
            DropdownMenuItem(
                text = { Text("My Feedback") },
                leadingIcon = { Icon(Icons.Rounded.Inbox, contentDescription = null) },
                onClick = {
                    showMenu = false
                    onOpenMyFeedback()
                }
            )
            DropdownMenuItem(
                text = { Text("Feature Board & Roadmap") },
                leadingIcon = { Icon(Icons.Rounded.Lightbulb, contentDescription = null) },
                onClick = {
                    showMenu = false
                    onOpenFeatureBoard()
                }
            )
            if (isAdmin) {
                DropdownMenuItem(
                    text = { Text("Admin Feedback Hub") },
                    leadingIcon = { Icon(Icons.Rounded.AdminPanelSettings, contentDescription = null) },
                    onClick = {
                        showMenu = false
                        onOpenAdminHub()
                    }
                )
            }
        }
    }
}
