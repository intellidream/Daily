package com.intellidream.daily.designsystem

import androidx.compose.animation.AnimatedVisibility
import androidx.compose.animation.core.animateDpAsState
import androidx.compose.animation.core.spring
import androidx.compose.animation.fadeIn
import androidx.compose.animation.fadeOut
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.offset
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.layout.wrapContentWidth
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.AccountBalanceWallet
import androidx.compose.material.icons.filled.AutoStories
import androidx.compose.material.icons.filled.Checklist
import androidx.compose.material.icons.filled.Cloud
import androidx.compose.material.icons.filled.Favorite
import androidx.compose.material.icons.filled.GridView
import androidx.compose.material.icons.filled.Language
import androidx.compose.material.icons.filled.Newspaper
import androidx.compose.material.icons.filled.NightsStay
import androidx.compose.material.icons.filled.Settings
import androidx.compose.material.icons.filled.Terminal
import androidx.compose.material.icons.filled.WaterDrop
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.remember
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.shadow
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.compose.ui.platform.LocalHapticFeedback
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp

enum class NavigationTab(val displayName: String, val icon: ImageVector) {
    Dashboard("Dashboard", Icons.Filled.GridView),
    Finances("Money", Icons.Filled.AccountBalanceWallet),
    Tagdos("TagDoS", Icons.Filled.Checklist),
    Poesis("Poesis", Icons.Filled.AutoStories),
    Health("Health", Icons.Filled.Favorite),
    Habits("Habits", Icons.Filled.WaterDrop),
    Weather("Weather", Icons.Filled.Cloud),
    News("News", Icons.Filled.Newspaper),
    Cosmos("Cosmos", Icons.Filled.NightsStay),
    Prism("Prism", Icons.Filled.Language),
    Positron("Positron", Icons.Filled.Terminal),
    Settings("Settings", Icons.Filled.Settings);

    companion object {
        val primaryTabs = listOf(Dashboard, Finances, Tagdos, Health, Habits)
    }
}

private val LcarsLeftEndCapShape = RoundedCornerShape(topStart = 16.dp, bottomStart = 16.dp, topEnd = 2.dp, bottomEnd = 2.dp)
private val LcarsRightEndCapShape = RoundedCornerShape(topStart = 2.dp, bottomStart = 2.dp, topEnd = 16.dp, bottomEnd = 16.dp)
private val LcarsTabSegmentShape = RoundedCornerShape(4.dp)

@Composable
fun FloatingGlassCapsule(
    selectedTab: NavigationTab,
    onTabSelected: (NavigationTab) -> Unit,
    modifier: Modifier = Modifier,
    isDark: Boolean = true
) {
    val haptic = LocalHapticFeedback.current
    val skin = LocalDailySkin.current
    val isLcars = skin.isLcars
    val isDockedRail = isLcars && LocalLcarsDockedRailEnabled.current
    val palette = LocalLcarsPalette.current

    if (isDockedRail) {
        LcarsDockedPaddRail(
            selectedTab = selectedTab,
            onTabSelected = onTabSelected,
            palette = palette,
            modifier = modifier
        )
        return
    }

    Box(
        modifier = modifier
            .wrapContentWidth()
            .height(if (isLcars) 54.dp else 58.dp)
            .then(
                if (isLcars) {
                    Modifier
                        .clip(CircleShape)
                        .background(Color.Black, CircleShape)
                        .border(1.5.dp, palette.primary.copy(alpha = 0.55f), CircleShape)
                        .padding(horizontal = 6.dp, vertical = 5.dp)
                } else {
                    Modifier
                        .shadow(
                            elevation = 16.dp,
                            shape = CircleShape,
                            ambientColor = Color.Black.copy(alpha = 0.5f),
                            spotColor = Color.Black.copy(alpha = 0.5f)
                        )
                        .clip(CircleShape)
                        .background(
                            color = if (isDark) Color(0xFF060D1A).copy(alpha = 0.85f) else Color.White.copy(alpha = 0.90f)
                        )
                        .border(
                            width = 1.dp,
                            brush = if (isDark) ThemeColors.glassDarkBorder else ThemeColors.glassLightBorder,
                            shape = CircleShape
                        )
                        .padding(horizontal = 6.dp, vertical = 6.dp)
                }
            ),
        contentAlignment = Alignment.Center
    ) {
        Row(
            horizontalArrangement = Arrangement.spacedBy(if (isLcars) 4.dp else 4.dp),
            verticalAlignment = Alignment.CenterVertically
        ) {
            if (isLcars) {
                Box(
                    modifier = Modifier
                        .width(10.dp)
                        .height(32.dp)
                        .background(palette.secondary, LcarsLeftEndCapShape)
                )
            }

            NavigationTab.primaryTabs.forEachIndexed { idx, tab ->
                val isSelected = selectedTab == tab
                val tabColor = palette.pillColor(idx)
                val interactionSource = remember { MutableInteractionSource() }

                val itemModifier = if (isLcars) {
                    Modifier
                        .clip(LcarsTabSegmentShape)
                        .background(
                            color = if (isSelected) tabColor else palette.surfaceElevated,
                            shape = LcarsTabSegmentShape
                        )
                        .then(
                            if (!isSelected) {
                                Modifier.border(1.dp, tabColor.copy(alpha = 0.42f), LcarsTabSegmentShape)
                            } else Modifier
                        )
                } else {
                    Modifier
                        .clip(CircleShape)
                        .background(
                            brush = if (isSelected) ThemeColors.activeTabIndicatorBrush else Brush.linearGradient(listOf(Color.Transparent, Color.Transparent)),
                            shape = CircleShape
                        )
                        .then(
                            if (isSelected) {
                                Modifier.border(
                                    width = 1.dp,
                                    color = Color.White.copy(alpha = 0.40f),
                                    shape = CircleShape
                                )
                            } else Modifier
                        )
                }

                Box(
                    modifier = itemModifier
                        .clickable(
                            interactionSource = interactionSource,
                            indication = null
                        ) {
                            if (!isSelected) {
                                if (isLcars) LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.TAB)
                                haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                                onTabSelected(tab)
                            }
                        }
                        .padding(
                            horizontal = if (isSelected) (if (isLcars) 12.dp else 14.dp) else (if (isLcars) 9.dp else 10.dp),
                            vertical = if (isLcars) 7.dp else 8.dp
                        ),
                    contentAlignment = Alignment.Center
                ) {
                    Row(
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(if (isLcars) 5.dp else 6.dp)
                    ) {
                        Icon(
                            imageVector = tab.icon,
                            contentDescription = tab.displayName,
                            tint = if (isLcars) {
                                if (isSelected) palette.textOnPill else tabColor
                            } else {
                                if (isSelected) Color.White else Color.White.copy(alpha = 0.60f)
                            },
                            modifier = Modifier.height(if (isLcars) 17.dp else 18.dp).width(if (isLcars) 17.dp else 18.dp)
                        )
                        AnimatedVisibility(
                            visible = isSelected,
                            enter = fadeIn(animationSpec = spring(dampingRatio = 0.75f)),
                            exit = fadeOut(animationSpec = spring(dampingRatio = 0.75f))
                        ) {
                            Text(
                                text = if (isLcars) tab.displayName.uppercase() else tab.displayName,
                                color = if (isLcars) palette.textOnPill else Color.White,
                                fontFamily = if (isLcars) LcarsFontFamily else null,
                                fontSize = if (isLcars) 13.5.sp else 13.sp,
                                fontWeight = if (isLcars) FontWeight.Bold else FontWeight.SemiBold,
                                maxLines = 1,
                                softWrap = false
                            )
                        }
                    }
                }
            }

            if (isLcars) {
                Box(
                    modifier = Modifier
                        .width(10.dp)
                        .height(32.dp)
                        .background(palette.tertiary, LcarsRightEndCapShape)
                )
            }
        }
    }
}

@Composable
private fun LcarsDockedPaddRail(
    selectedTab: NavigationTab,
    onTabSelected: (NavigationTab) -> Unit,
    palette: LcarsPalette,
    modifier: Modifier = Modifier
) {
    val haptic = LocalHapticFeedback.current
    val tabs = NavigationTab.primaryTabs
    val railShape = remember { RoundedCornerShape(14.dp) }
    val firstCapShape = remember { RoundedCornerShape(topStart = 12.dp, bottomStart = 12.dp, topEnd = 2.dp, bottomEnd = 2.dp) }
    val middleShape = remember { RoundedCornerShape(2.dp) }
    val lastCapShape = remember { RoundedCornerShape(topStart = 2.dp, bottomStart = 2.dp, topEnd = 12.dp, bottomEnd = 12.dp) }

    Column(
        modifier = modifier
            .widthIn(min = 280.dp, max = 330.dp)
            .clip(railShape)
            .background(Color.Black, railShape)
            .border(1.dp, palette.primary.copy(alpha = 0.35f), railShape)
            .padding(horizontal = 6.dp, vertical = 5.dp),
        verticalArrangement = Arrangement.spacedBy(3.dp)
    ) {
        Row(
            modifier = Modifier.fillMaxWidth(),
            horizontalArrangement = Arrangement.spacedBy(3.dp),
            verticalAlignment = Alignment.CenterVertically
        ) {
            Box(Modifier.width(26.dp).height(3.dp).background(palette.primary, CircleShape))
            Box(Modifier.weight(1f).height(3.dp).background(palette.secondary))
            Box(Modifier.width(22.dp).height(3.dp).background(palette.tertiary))
            Box(Modifier.width(14.dp).height(3.dp).background(palette.quaternary, CircleShape))
        }

        Row(
            modifier = Modifier.fillMaxWidth(),
            horizontalArrangement = Arrangement.spacedBy(3.dp),
            verticalAlignment = Alignment.CenterVertically
        ) {
            tabs.forEachIndexed { idx, tab ->
                val isSelected = selectedTab == tab
                val tabColor = palette.pillColor(idx)
                val segShape = when (idx) {
                    0 -> firstCapShape
                    tabs.lastIndex -> lastCapShape
                    else -> middleShape
                }
                val code = remember(idx) { "0${idx + 1}" }
                val upperName = remember(tab) { tab.displayName.uppercase() }
                val interactionSource = remember { MutableInteractionSource() }

                Box(
                    modifier = Modifier
                        .weight(1f)
                        .clip(segShape)
                        .background(if (isSelected) tabColor else palette.surfaceElevated, segShape)
                        .clickable(
                            interactionSource = interactionSource,
                            indication = null
                        ) {
                            if (!isSelected) {
                                LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.TAB)
                                haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                                onTabSelected(tab)
                            }
                        }
                ) {
                    Column(
                        modifier = Modifier
                            .fillMaxWidth()
                            .padding(vertical = 6.dp, horizontal = 2.dp),
                        horizontalAlignment = Alignment.CenterHorizontally,
                        verticalArrangement = Arrangement.spacedBy(2.dp)
                    ) {
                        Icon(
                            imageVector = tab.icon,
                            contentDescription = tab.displayName,
                            tint = if (isSelected) palette.textOnPill else tabColor,
                            modifier = Modifier.height(14.dp).width(14.dp)
                        )
                        Text(
                            text = "$code $upperName",
                            color = if (isSelected) palette.textOnPill else tabColor,
                            fontFamily = LcarsFontFamily,
                            fontSize = 8.5.sp,
                            fontWeight = FontWeight.Bold,
                            maxLines = 1,
                            softWrap = false
                        )
                    }
                    if (!isSelected) {
                        Box(
                            modifier = Modifier
                                .align(Alignment.BottomCenter)
                                .fillMaxWidth()
                                .height(2.dp)
                                .background(tabColor)
                        )
                    }
                }
            }
        }
    }
}
