package com.intellidream.daily.presentation.dashboard

import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.IntrinsicSize
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.offset
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.AutoAwesome
import androidx.compose.material.icons.rounded.Devices
import androidx.compose.material.icons.rounded.Settings
import androidx.compose.material.icons.rounded.Tune
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.remember
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.scale
import androidx.compose.ui.draw.shadow
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.compose.ui.platform.LocalHapticFeedback
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.intellidream.daily.designsystem.DailyAsyncImage
import com.intellidream.daily.designsystem.LcarsElbow
import com.intellidream.daily.designsystem.LcarsElbowCorner
import com.intellidream.daily.designsystem.LcarsFontFamily
import com.intellidream.daily.designsystem.LcarsSegmentedRule
import com.intellidream.daily.designsystem.LcarsSoundEngine
import com.intellidream.daily.designsystem.LcarsStardate
import com.intellidream.daily.designsystem.LocalDailySkin
import com.intellidream.daily.designsystem.LocalLcarsPalette
import com.intellidream.daily.designsystem.ThemeColors
import com.intellidream.daily.model.UserProfile
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale

@Composable
fun HeaderGreetingView(
    userProfile: UserProfile?,
    onAvatarTapped: () -> Unit,
    onCustomizeTapped: () -> Unit,
    onBriefingTapped: () -> Unit,
    onConstellationTapped: (() -> Unit)? = null,
    constellationOnlineCount: Int = 0,
    constellationConnected: Boolean = false,
    modifier: Modifier = Modifier
) {
    val haptic = LocalHapticFeedback.current
    val firstName = userProfile?.firstName ?: "Friend"
    val formattedDate = remember {
        SimpleDateFormat("EEE, MMM d", Locale.US).format(Date()).uppercase()
    }
    val skin = LocalDailySkin.current
    if (skin.isLcars) {
        val p = LocalLcarsPalette.current
        val stardate = remember { LcarsStardate.currentString() }
        val avatarUrl = userProfile?.avatarUrl
        val initial = (userProfile?.firstName?.take(1) ?: "G").uppercase()
        Column(
            modifier = modifier
                .fillMaxWidth()
                .background(Color.Black),
            verticalArrangement = Arrangement.spacedBy(3.dp)
        ) {
            // Top sweeping LCARS elbow + flush stardate segmented rule
            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.spacedBy(3.dp),
                verticalAlignment = Alignment.Top
            ) {
                LcarsElbow(
                    corner = LcarsElbowCorner.TopLeft,
                    color = p.primary,
                    armWidth = 16.dp,
                    barHeight = 20.dp,
                    outerRadius = 18.dp,
                    innerRadius = 10.dp,
                    modifier = Modifier
                        .width(44.dp)
                        .height(30.dp)
                )
                LcarsSegmentedRule(
                    palette = p,
                    height = 20.dp,
                    label = "$stardate · ${skin.shortTag}",
                    rightEndCap = true,
                    modifier = Modifier.weight(1f)
                )
            }

            // Middle content row with seamless 16dp vertical left rail
            Row(
                modifier = Modifier
                    .fillMaxWidth()
                    .height(IntrinsicSize.Min),
                verticalAlignment = Alignment.CenterVertically
            ) {
                Column(
                    modifier = Modifier
                        .width(16.dp)
                        .fillMaxHeight(),
                    verticalArrangement = Arrangement.spacedBy(3.dp)
                ) {
                    Box(modifier = Modifier.fillMaxWidth().weight(1f).background(p.tertiary))
                    Box(modifier = Modifier.fillMaxWidth().height(14.dp).background(p.quaternary))
                }

                Row(
                    modifier = Modifier
                        .weight(1f)
                        .padding(start = 10.dp, end = 6.dp, top = 6.dp, bottom = 6.dp),
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Box(
                        modifier = Modifier
                            .size(46.dp)
                            .clickable(
                                interactionSource = remember { MutableInteractionSource() },
                                indication = null
                            ) {
                                LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.TAP)
                                haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                                onAvatarTapped()
                            },
                        contentAlignment = Alignment.Center
                    ) {
                        Box(
                            modifier = Modifier
                                .size(46.dp)
                                .clip(CircleShape)
                                .border(2.dp, p.primary, CircleShape)
                                .background(p.surfaceElevated),
                            contentAlignment = Alignment.Center
                        ) {
                            if (!avatarUrl.isNullOrBlank()) {
                                DailyAsyncImage(
                                    url = avatarUrl,
                                    contentDescription = "Profile Avatar",
                                    targetWidth = 144,
                                    targetHeight = 144,
                                    modifier = Modifier.size(40.dp).clip(CircleShape),
                                    placeholder = {
                                        Text(
                                            text = initial,
                                            color = p.textBright,
                                            fontFamily = LcarsFontFamily,
                                            fontSize = 19.sp,
                                            fontWeight = FontWeight.Bold
                                        )
                                    }
                                )
                            } else {
                                Text(
                                    text = initial,
                                    color = p.textBright,
                                    fontFamily = LcarsFontFamily,
                                    fontSize = 19.sp,
                                    fontWeight = FontWeight.Bold
                                )
                            }
                        }
                        Box(
                            modifier = Modifier
                                .align(Alignment.BottomEnd)
                                .offset(x = 1.dp, y = 1.dp)
                                .size(11.dp)
                                .clip(CircleShape)
                                .background(p.success)
                                .border(2.dp, Color.Black, CircleShape)
                        )
                    }

                    Spacer(modifier = Modifier.width(10.dp))

                    Column(
                        modifier = Modifier
                            .weight(1f)
                            .clickable(
                                interactionSource = remember { MutableInteractionSource() },
                                indication = null
                            ) {
                                LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.TAP)
                                haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                                onBriefingTapped()
                            },
                        verticalArrangement = Arrangement.spacedBy(1.dp)
                    ) {
                        Row(
                            verticalAlignment = Alignment.CenterVertically,
                            horizontalArrangement = Arrangement.spacedBy(6.dp)
                        ) {
                            Text(
                                text = formattedDate,
                                color = p.primary,
                                fontFamily = LcarsFontFamily,
                                fontWeight = FontWeight.Bold,
                                fontSize = 11.sp,
                                maxLines = 1
                            )
                            Box(
                                modifier = Modifier
                                    .clip(CircleShape)
                                    .background(p.accentInfo)
                                    .padding(horizontal = 6.dp, vertical = 1.dp)
                            ) {
                                Row(
                                    verticalAlignment = Alignment.CenterVertically,
                                    horizontalArrangement = Arrangement.spacedBy(3.dp)
                                ) {
                                    Icon(
                                        imageVector = Icons.Rounded.AutoAwesome,
                                        contentDescription = null,
                                        tint = p.textOnPill,
                                        modifier = Modifier.size(9.dp)
                                    )
                                    Text(
                                        text = "BRIEF",
                                        color = p.textOnPill,
                                        fontFamily = LcarsFontFamily,
                                        fontWeight = FontWeight.Bold,
                                        fontSize = 10.sp,
                                        maxLines = 1
                                    )
                                }
                            }
                        }
                        Text(
                            text = "HI, ${firstName.uppercase()}",
                            color = p.textPrimary,
                            fontFamily = LcarsFontFamily,
                            fontWeight = FontWeight.Bold,
                            fontSize = 25.sp,
                            maxLines = 1
                        )
                    }

                    Row(horizontalArrangement = Arrangement.spacedBy(5.dp)) {
                        if (onConstellationTapped != null) {
                            Box(
                                modifier = Modifier
                                    .size(width = 36.dp, height = 34.dp)
                                    .clip(CircleShape)
                                    .background(if (constellationConnected) p.accentInfo else p.quaternary)
                                    .clickable {
                                        LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.TAP)
                                        haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                                        onConstellationTapped()
                                    },
                                contentAlignment = Alignment.Center
                            ) {
                                Icon(
                                    imageVector = Icons.Rounded.Devices,
                                    contentDescription = "Orbit Constellation",
                                    tint = p.textOnPill,
                                    modifier = Modifier.size(16.dp)
                                )
                            }
                        }
                        Box(
                            modifier = Modifier
                                .size(width = 36.dp, height = 34.dp)
                                .clip(CircleShape)
                                .background(p.tertiary)
                                .clickable {
                                    LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.TAP)
                                    haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                                    onCustomizeTapped()
                                },
                            contentAlignment = Alignment.Center
                        ) {
                            Icon(
                                imageVector = Icons.Rounded.Tune,
                                contentDescription = "Customize Dashboard",
                                tint = p.textOnPill,
                                modifier = Modifier.size(16.dp)
                            )
                        }
                        Box(
                            modifier = Modifier
                                .size(width = 36.dp, height = 34.dp)
                                .clip(CircleShape)
                                .background(p.secondary)
                                .clickable {
                                    LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.TAP)
                                    haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                                    onAvatarTapped()
                                },
                            contentAlignment = Alignment.Center
                        ) {
                            Icon(
                                imageVector = Icons.Rounded.Settings,
                                contentDescription = "Settings",
                                tint = p.textOnPill,
                                modifier = Modifier.size(16.dp)
                            )
                        }
                    }
                }
            }

            // Bottom LCARS corner elbow & flush 4dp rule
            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.spacedBy(3.dp),
                verticalAlignment = Alignment.Bottom
            ) {
                LcarsElbow(
                    corner = LcarsElbowCorner.BottomLeft,
                    color = p.primary,
                    armWidth = 16.dp,
                    barHeight = 4.dp,
                    outerRadius = 10.dp,
                    innerRadius = 5.dp,
                    modifier = Modifier
                        .width(30.dp)
                        .height(10.dp)
                )
                Box(
                    modifier = Modifier
                        .weight(1f)
                        .height(4.dp)
                        .background(p.quaternary.copy(alpha = 0.65f))
                )
                Box(
                    modifier = Modifier
                        .width(32.dp)
                        .height(4.dp)
                        .background(p.secondary)
                )
            }
        }
        return
    }

    Row(
        modifier = modifier
            .fillMaxWidth()
            .padding(top = 4.dp, bottom = 4.dp),
        verticalAlignment = Alignment.CenterVertically
    ) {
        // Left: Interactive Glass Avatar with Gradient Border & Live Sync Dot
        Box(
            modifier = Modifier
                .size(48.dp)
                .clickable(
                    interactionSource = remember { MutableInteractionSource() },
                    indication = null
                ) {
                    haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                    onAvatarTapped()
                },
            contentAlignment = Alignment.Center
        ) {
            Box(
                modifier = Modifier
                    .size(48.dp)
                    .shadow(10.dp, CircleShape, ambientColor = ThemeColors.accentCyan, spotColor = ThemeColors.accentCyan)
                    .clip(CircleShape)
                    .border(
                        width = 2.dp,
                        brush = Brush.linearGradient(
                            listOf(ThemeColors.accentCyan, ThemeColors.accentBlue, Color(0xFF8A2BE2))
                        ),
                        shape = CircleShape
                    )
                    .background(
                        Brush.linearGradient(
                            listOf(ThemeColors.accentBlue.copy(alpha = 0.5f), ThemeColors.accentCyan.copy(alpha = 0.3f))
                        )
                    ),
                contentAlignment = Alignment.Center
            ) {
                val avatarUrl = userProfile?.avatarUrl
                val initial = (userProfile?.firstName?.take(1) ?: "G").uppercase()
                if (!avatarUrl.isNullOrBlank()) {
                    DailyAsyncImage(
                        url = avatarUrl,
                        contentDescription = "Profile Avatar",
                        targetWidth = 144,
                        targetHeight = 144,
                        modifier = Modifier
                            .size(44.dp)
                            .clip(CircleShape),
                        placeholder = {
                            Text(
                                text = initial,
                                color = Color.White,
                                fontSize = 19.sp,
                                fontWeight = FontWeight.Bold
                            )
                        }
                    )
                } else {
                    Text(
                        text = initial,
                        color = Color.White,
                        fontSize = 19.sp,
                        fontWeight = FontWeight.Bold
                    )
                }
            }

            // Live Online Sync Status Dot (11dp emerald with 2dp dark border and green shadow)
            Box(
                modifier = Modifier
                    .align(Alignment.BottomEnd)
                    .offset(x = 1.dp, y = 1.dp)
                    .size(12.dp)
                    .shadow(4.dp, CircleShape, ambientColor = Color(0xFF00FFB2), spotColor = Color(0xFF00FFB2))
                    .clip(CircleShape)
                    .background(Color(0xFF00FFB2))
                    .border(2.dp, Color(0xFF030609), CircleShape)
            )
        }

        Spacer(modifier = Modifier.width(12.dp))

        // Middle: Contextual Date Pill & Greeting (Click triggers Smart Briefing)
        Column(
            modifier = Modifier
                .clickable(
                    interactionSource = remember { MutableInteractionSource() },
                    indication = null
                ) {
                    haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                    onBriefingTapped()
                },
            verticalArrangement = Arrangement.spacedBy(3.dp)
        ) {
            Row(
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(6.dp)
            ) {
                // Micro Date Pill Badge
                Row(
                    modifier = Modifier
                        .clip(CircleShape)
                        .background(ThemeColors.accentCyan.copy(alpha = 0.12f))
                        .border(0.8.dp, ThemeColors.accentCyan.copy(alpha = 0.25f), CircleShape)
                        .padding(horizontal = 7.dp, vertical = 3.dp),
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(4.dp)
                ) {
                    Box(
                        modifier = Modifier
                            .size(4.5.dp)
                            .clip(CircleShape)
                            .background(ThemeColors.accentCyan)
                    )
                    Text(
                        text = formattedDate,
                        color = ThemeColors.accentCyan,
                        fontSize = 10.sp,
                        fontWeight = FontWeight.Bold,
                        maxLines = 1
                    )
                }

                // Ambient Briefing Sparkle
                Icon(
                    imageVector = Icons.Rounded.AutoAwesome,
                    contentDescription = "Smart Briefing",
                    tint = ThemeColors.accentCyan,
                    modifier = Modifier.size(12.dp)
                )
            }

            Text(
                text = "Hi, $firstName!",
                color = Color.White,
                fontSize = 24.sp,
                fontWeight = FontWeight.Bold
            )
        }

        Spacer(
            modifier = Modifier
                .weight(1f)
                .clickable(
                    interactionSource = remember { MutableInteractionSource() },
                    indication = null
                ) {
                    haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                    onBriefingTapped()
                }
        )

        // Right: Glass Action Buttons (Constellation, Customize Grid & Settings)
        Row(
            horizontalArrangement = Arrangement.spacedBy(8.dp),
            verticalAlignment = Alignment.CenterVertically
        ) {
            if (onConstellationTapped != null) {
                Box(
                    modifier = Modifier.size(40.dp)
                ) {
                    Box(
                        modifier = Modifier
                            .size(40.dp)
                            .shadow(4.dp, CircleShape)
                            .clip(CircleShape)
                            .background(Color(0xFF080F1E).copy(alpha = 0.72f))
                            .border(
                                1.dp,
                                Brush.linearGradient(
                                    listOf(Color.White.copy(alpha = 0.40f), Color.White.copy(alpha = 0.10f))
                                ),
                                CircleShape
                            )
                            .clickable {
                                haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                                onConstellationTapped()
                            },
                        contentAlignment = Alignment.Center
                    ) {
                        Icon(
                            imageVector = Icons.Rounded.Devices,
                            contentDescription = "Orbit Constellation",
                            tint = if (constellationConnected) ThemeColors.accentCyan else Color.White.copy(alpha = 0.85f),
                            modifier = Modifier.size(16.dp)
                        )
                    }
                    if (constellationOnlineCount > 0) {
                        Box(
                            modifier = Modifier
                                .align(Alignment.TopEnd)
                                .offset(x = 2.dp, y = (-2).dp)
                                .size(15.dp)
                                .clip(CircleShape)
                                .background(ThemeColors.accentCyan),
                            contentAlignment = Alignment.Center
                        ) {
                            Text(
                                text = "$constellationOnlineCount",
                                color = Color.Black,
                                fontSize = 9.sp,
                                fontWeight = FontWeight.Bold
                            )
                        }
                    }
                }
            }

            // Customize Button
            Box(
                modifier = Modifier
                    .size(40.dp)
                    .shadow(4.dp, CircleShape)
                    .clip(CircleShape)
                    .background(Color(0xFF080F1E).copy(alpha = 0.72f))
                    .border(
                        1.dp,
                        Brush.linearGradient(
                            listOf(Color.White.copy(alpha = 0.40f), Color.White.copy(alpha = 0.10f))
                        ),
                        CircleShape
                    )
                    .clickable {
                        haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                        onCustomizeTapped()
                    },
                contentAlignment = Alignment.Center
            ) {
                Icon(
                    imageVector = Icons.Rounded.Tune,
                    contentDescription = "Customize Dashboard",
                    tint = Color.White.copy(alpha = 0.85f),
                    modifier = Modifier.size(16.dp)
                )
            }

            // Settings Button
            Box(
                modifier = Modifier
                    .size(40.dp)
                    .shadow(4.dp, CircleShape)
                    .clip(CircleShape)
                    .background(Color(0xFF080F1E).copy(alpha = 0.72f))
                    .border(
                        1.dp,
                        Brush.linearGradient(
                            listOf(Color.White.copy(alpha = 0.40f), Color.White.copy(alpha = 0.10f))
                        ),
                        CircleShape
                    )
                    .clickable {
                        haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                        onAvatarTapped()
                    },
                contentAlignment = Alignment.Center
            ) {
                Icon(
                    imageVector = Icons.Rounded.Settings,
                    contentDescription = "Settings",
                    tint = Color.White.copy(alpha = 0.85f),
                    modifier = Modifier.size(16.dp)
                )
            }
        }
    }
}
