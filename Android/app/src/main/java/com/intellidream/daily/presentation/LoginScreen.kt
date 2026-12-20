package com.intellidream.daily.presentation

import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.statusBarsPadding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.AccountCircle
import androidx.compose.material.icons.filled.Lock
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.shadow
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.intellidream.daily.designsystem.GlassButton
import com.intellidream.daily.designsystem.GlassCard
import com.intellidream.daily.designsystem.GlassIntensity
import com.intellidream.daily.designsystem.LcarsFontFamily
import com.intellidream.daily.designsystem.LcarsSoundEngine
import com.intellidream.daily.designsystem.LcarsStardate
import com.intellidream.daily.designsystem.LocalDailySkin
import com.intellidream.daily.designsystem.LocalLcarsPalette
import com.intellidream.daily.designsystem.ThemeColors

@Composable
fun LoginScreen(
    onGoogleSignInClick: () -> Unit,
    onGuestSignInClick: () -> Unit,
    modifier: Modifier = Modifier
) {
    val isLcars = LocalDailySkin.current.isLcars
    val p = LocalLcarsPalette.current
    Box(
        modifier = modifier
            .fillMaxSize()
            .background(brush = ThemeColors.backgroundGradient)
            .then(if (isLcars) Modifier.statusBarsPadding() else Modifier),
        contentAlignment = Alignment.Center
    ) {
        if (isLcars) {
            Row(
                modifier = Modifier
                    .align(Alignment.TopCenter)
                    .fillMaxWidth()
                    .padding(horizontal = 16.dp, vertical = 14.dp),
                horizontalArrangement = Arrangement.spacedBy(4.dp),
                verticalAlignment = Alignment.CenterVertically
            ) {
                Box(
                    modifier = Modifier
                        .weight(1.4f)
                        .height(18.dp)
                        .clip(CircleShape)
                        .background(p.primary)
                        .padding(horizontal = 10.dp),
                    contentAlignment = Alignment.CenterStart
                ) {
                    Text(
                        text = "DAYONE // ACCESS",
                        color = p.textOnPill,
                        fontFamily = LcarsFontFamily,
                        fontSize = 10.sp,
                        fontWeight = FontWeight.Bold,
                        maxLines = 1,
                        softWrap = false
                    )
                }
                Box(
                    modifier = Modifier
                        .weight(0.5f)
                        .height(18.dp)
                        .clip(CircleShape)
                        .background(p.tertiary)
                )
                Box(
                    modifier = Modifier
                        .weight(1.0f)
                        .height(18.dp)
                        .clip(CircleShape)
                        .background(p.secondary)
                        .padding(horizontal = 10.dp),
                    contentAlignment = Alignment.CenterEnd
                ) {
                    Text(
                        text = LcarsStardate.currentString(),
                        color = p.textOnPill,
                        fontFamily = LcarsFontFamily,
                        fontSize = 10.sp,
                        fontWeight = FontWeight.Bold,
                        maxLines = 1,
                        softWrap = false
                    )
                }
            }
        }
        Column(
            modifier = Modifier
                .fillMaxWidth()
                .padding(horizontal = 24.dp),
            horizontalAlignment = Alignment.CenterHorizontally,
            verticalArrangement = Arrangement.Center
        ) {
            if (!isLcars) {
                // Glowing App Orb
                Box(
                    modifier = Modifier
                        .size(92.dp)
                        .shadow(
                            elevation = 24.dp,
                            shape = CircleShape,
                            ambientColor = ThemeColors.accentCyan.copy(alpha = 0.6f),
                            spotColor = ThemeColors.accentBlue.copy(alpha = 0.6f)
                        )
                        .clip(CircleShape)
                        .background(
                            brush = Brush.linearGradient(
                                colors = listOf(ThemeColors.accentBlue, ThemeColors.accentCyan, ThemeColors.glowPurple)
                            )
                        )
                        .border(
                            width = 2.dp,
                            color = Color.White.copy(alpha = 0.5f),
                            shape = CircleShape
                        ),
                    contentAlignment = Alignment.Center
                ) {
                    Icon(
                        imageVector = Icons.Filled.Lock,
                        contentDescription = "DayOne Lock",
                        tint = Color.White,
                        modifier = Modifier.size(42.dp)
                    )
                }

                Spacer(modifier = Modifier.height(28.dp))
            }

            // Title & Subtitle
            Text(
                text = if (isLcars) "DAYONE" else "DayOne",
                color = if (isLcars) p.textBright else Color.White,
                fontFamily = if (isLcars) LcarsFontFamily else null,
                fontSize = if (isLcars) 40.sp else 32.sp,
                fontWeight = FontWeight.ExtraBold,
                letterSpacing = if (isLcars) 2.5.sp else 0.5.sp
            )
            Spacer(modifier = Modifier.height(6.dp))
            Text(
                text = if (isLcars) "LCARS ACCESS TERMINAL" else "Your Life, Synchronized",
                color = if (isLcars) p.primary else ThemeColors.textSecondary,
                fontFamily = if (isLcars) LcarsFontFamily else null,
                fontSize = if (isLcars) 14.sp else 16.sp,
                fontWeight = if (isLcars) FontWeight.Bold else FontWeight.Medium,
                letterSpacing = if (isLcars) 1.4.sp else 0.sp
            )

            Spacer(modifier = Modifier.height(36.dp))

            // Login Liquid Glass / LCARS Card
            GlassCard(
                modifier = Modifier.fillMaxWidth(),
                cornerRadius = 24.dp,
                padding = 24.dp,
                intensity = GlassIntensity.Medium,
                panelCode = "00-ACC"
            ) {
                Column(
                    horizontalAlignment = Alignment.CenterHorizontally,
                    verticalArrangement = Arrangement.spacedBy(16.dp)
                ) {
                    Text(
                        text = if (isLcars) "AUTHORIZATION REQUIRED" else "Sign In",
                        color = if (isLcars) p.textPrimary else Color.White,
                        fontFamily = if (isLcars) LcarsFontFamily else null,
                        fontSize = 18.sp,
                        fontWeight = FontWeight.Bold,
                        letterSpacing = if (isLcars) 1.0.sp else 0.sp
                    )

                    Text(
                        text = "Connect with your Google account to synchronize your habits, vitals, finances, and notes across all your devices.",
                        color = ThemeColors.textSecondary,
                        fontSize = 13.sp,
                        textAlign = TextAlign.Center,
                        lineHeight = 18.sp
                    )

                    Spacer(modifier = Modifier.height(8.dp))

                    // Google OAuth Button
                    if (isLcars) {
                        Box(
                            modifier = Modifier
                                .fillMaxWidth()
                                .clip(CircleShape)
                                .background(p.primary)
                                .clickable {
                                    LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.ENGAGE)
                                    onGoogleSignInClick()
                                }
                                .padding(vertical = 14.dp),
                            contentAlignment = Alignment.Center
                        ) {
                            Row(
                                verticalAlignment = Alignment.CenterVertically,
                                horizontalArrangement = Arrangement.Center
                            ) {
                                Icon(
                                    imageVector = Icons.Filled.AccountCircle,
                                    contentDescription = "Google",
                                    tint = p.textOnPill,
                                    modifier = Modifier.size(20.dp)
                                )
                                Spacer(modifier = Modifier.width(10.dp))
                                Text(
                                    text = "CONTINUE WITH GOOGLE",
                                    color = p.textOnPill,
                                    fontFamily = LcarsFontFamily,
                                    fontSize = 15.sp,
                                    fontWeight = FontWeight.Bold,
                                    letterSpacing = 0.8.sp
                                )
                            }
                        }
                    } else {
                        GlassButton(
                            onClick = onGoogleSignInClick,
                            modifier = Modifier.fillMaxWidth(),
                            cornerRadius = 14.dp,
                            paddingVertical = 14.dp
                        ) {
                            Row(
                                verticalAlignment = Alignment.CenterVertically,
                                horizontalArrangement = Arrangement.Center,
                                modifier = Modifier.fillMaxWidth()
                            ) {
                                Icon(
                                    imageVector = Icons.Filled.AccountCircle,
                                    contentDescription = "Google",
                                    tint = ThemeColors.accentCyan,
                                    modifier = Modifier.size(20.dp)
                                )
                                Spacer(modifier = Modifier.width(10.dp))
                                Text(
                                    text = "Continue with Google",
                                    color = Color.White,
                                    fontSize = 15.sp,
                                    fontWeight = FontWeight.SemiBold
                                )
                            }
                        }
                    }

                    // Guest Mode Button
                    GlassButton(
                        onClick = onGuestSignInClick,
                        modifier = Modifier.fillMaxWidth(),
                        cornerRadius = 14.dp,
                        paddingVertical = 14.dp
                    ) {
                        Text(
                            text = if (isLcars) "CONTINUE OFFLINE (GUEST)" else "Continue without signing in",
                            color = if (isLcars) p.secondary else ThemeColors.accentBlue,
                            fontFamily = if (isLcars) LcarsFontFamily else null,
                            fontSize = 14.sp,
                            fontWeight = if (isLcars) FontWeight.Bold else FontWeight.Medium,
                            textAlign = TextAlign.Center,
                            modifier = Modifier.fillMaxWidth()
                        )
                    }

                    Text(
                        text = "Guest mode runs 100% offline with local Room cache. You can link your cloud account at any time.",
                        color = ThemeColors.textMuted,
                        fontSize = 11.sp,
                        textAlign = TextAlign.Center,
                        lineHeight = 15.sp
                    )
                }
            }
        }
    }
}
