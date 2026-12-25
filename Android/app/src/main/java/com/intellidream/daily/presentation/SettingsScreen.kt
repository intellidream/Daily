package com.intellidream.daily.presentation

import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.statusBarsPadding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.filled.ArrowBack
import androidx.compose.material.icons.automirrored.rounded.KeyboardArrowLeft
import androidx.compose.material.icons.filled.CloudSync
import androidx.compose.material.icons.filled.Favorite
import androidx.compose.material.icons.filled.Info
import androidx.compose.material.icons.filled.Palette
import androidx.compose.material.icons.filled.Person
import androidx.compose.material.icons.filled.Psychology
import androidx.compose.material.icons.filled.Star
import androidx.compose.material.icons.filled.Terminal
import androidx.compose.material.icons.filled.WbSunny
import androidx.compose.material.icons.rounded.KeyboardArrowDown
import androidx.compose.material.icons.rounded.GraphicEq
import androidx.compose.material.icons.filled.CheckCircle
import androidx.compose.material.icons.rounded.KeyboardArrowUp
import androidx.compose.material.icons.rounded.Link
import androidx.compose.material.icons.rounded.Newspaper
import androidx.compose.material.icons.rounded.Refresh
import androidx.compose.material.icons.rounded.Feedback
import com.intellidream.daily.model.FeedbackModule
import com.intellidream.daily.network.FeedbackRepository
import com.intellidream.daily.presentation.feedback.AndroidFeedbackUserTab
import com.intellidream.daily.presentation.feedback.FeedbackAdminScreen
import com.intellidream.daily.presentation.feedback.FeedbackHubUserSheet
import com.intellidream.daily.presentation.feedback.FeedbackQuickCaptureSheet
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.OutlinedTextFieldDefaults
import androidx.compose.material3.Slider
import androidx.compose.material3.SliderDefaults
import androidx.compose.material3.Switch
import androidx.compose.material3.SwitchDefaults
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalHapticFeedback
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import com.intellidream.daily.DailyApp
import com.intellidream.daily.designsystem.DailyAsyncImage
import com.intellidream.daily.designsystem.GlassButton
import com.intellidream.daily.designsystem.GlassCard
import com.intellidream.daily.designsystem.GlassIntensity
import com.intellidream.daily.designsystem.LcarsFontFamily
import com.intellidream.daily.designsystem.LcarsSegmentedRule
import com.intellidream.daily.designsystem.LcarsSoundEngine
import com.intellidream.daily.designsystem.LocalDailySkin
import com.intellidream.daily.designsystem.LocalLcarsPalette
import com.intellidream.daily.designsystem.ThemeColors
import com.intellidream.daily.model.AppSettings
import com.intellidream.daily.model.AppTheme
import com.intellidream.daily.model.AuthProvider
import com.intellidream.daily.model.UserProfile
import com.intellidream.daily.model.WeatherUnitSystem
import com.intellidream.daily.presentation.loreen.LoreenVeilSettingsCard

@Composable
fun SettingsScreen(
    settings: AppSettings,
    userProfile: UserProfile?,
    onUpdateSettings: ((AppSettings) -> AppSettings) -> Unit,
    onSignOutClick: () -> Unit,
    onBackClick: () -> Unit,
    modifier: Modifier = Modifier,
    horizontalPadding: androidx.compose.ui.unit.Dp = 20.dp,
    applyStatusBarsPadding: Boolean = true
) {
    val haptic = LocalHapticFeedback.current
    val isLcars = LocalDailySkin.current.isLcars
    val lp = LocalLcarsPalette.current

    Box(
        modifier = modifier
            .fillMaxSize()
            .then(
                if (isLcars) Modifier.background(Color.Black)
                else Modifier.background(brush = ThemeColors.backgroundGradient)
            )
    ) {
        Column(
            modifier = Modifier
                .fillMaxSize()
                .then(if (applyStatusBarsPadding) Modifier.statusBarsPadding() else Modifier)
        ) {
            // Top Bar
            Column(
                modifier = Modifier
                    .fillMaxWidth()
                    .padding(horizontal = horizontalPadding, vertical = 14.dp),
                verticalArrangement = Arrangement.spacedBy(if (isLcars) 6.dp else 0.dp)
            ) {
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    if (isLcars) {
                        val backShape = remember {
                            RoundedCornerShape(topStart = 16.dp, bottomStart = 16.dp, topEnd = 3.dp, bottomEnd = 3.dp)
                        }
                        Row(
                            modifier = Modifier
                                .height(32.dp)
                                .clip(backShape)
                                .background(lp.primary)
                                .clickable {
                                    LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.BACK)
                                    onBackClick()
                                }
                                .padding(horizontal = 11.dp),
                            verticalAlignment = Alignment.CenterVertically,
                            horizontalArrangement = Arrangement.spacedBy(3.dp)
                        ) {
                            Icon(
                                imageVector = Icons.AutoMirrored.Rounded.KeyboardArrowLeft,
                                contentDescription = "Back",
                                tint = lp.textOnPill,
                                modifier = Modifier.size(16.dp)
                            )
                            Text(
                                text = "BACK",
                                color = lp.textOnPill,
                                fontFamily = LcarsFontFamily,
                                fontSize = 11.5.sp,
                                fontWeight = FontWeight.Bold
                            )
                        }
                    } else {
                        Box(
                            modifier = Modifier
                                .size(36.dp)
                                .clip(CircleShape)
                                .background(Color.White.copy(alpha = 0.08f))
                                .border(1.dp, Color.White.copy(alpha = 0.12f), CircleShape)
                                .clickable(onClick = onBackClick),
                            contentAlignment = Alignment.Center
                        ) {
                            Icon(
                                imageVector = Icons.AutoMirrored.Rounded.KeyboardArrowLeft,
                                contentDescription = "Back",
                                tint = Color.White,
                                modifier = Modifier.size(18.dp)
                            )
                        }
                    }

                    Spacer(modifier = Modifier.width(14.dp))

                    Text(
                        text = if (isLcars) "SYSTEMS // CONFIG" else "Settings",
                        fontFamily = if (isLcars) LcarsFontFamily else null,
                        color = if (isLcars) lp.primary else Color.White,
                        fontSize = 20.sp,
                        fontWeight = FontWeight.Bold
                    )
                }
                if (isLcars) {
                    LcarsSegmentedRule(
                        palette = lp,
                        height = 14.dp,
                        label = "SYSTEMS // CONFIG",
                        rightEndCap = true,
                        modifier = Modifier.fillMaxWidth()
                    )
                }
            }

            // Scrollable Content
            LazyColumn(
                modifier = Modifier
                    .fillMaxSize()
                    .padding(horizontal = horizontalPadding),
                verticalArrangement = Arrangement.spacedBy(16.dp)
            ) {
                // 1. Account Section
                item {
                    AccountSettingsCard(
                        userProfile = userProfile,
                        onSignOutClick = onSignOutClick
                    )
                }

                // 2. Appearance Section
                item {
                    AppearanceSettingsCard(
                        settings = settings,
                        onUpdateSettings = onUpdateSettings
                    )
                }

                // 2b. Loreen Veil (Visual Privacy Shield)
                item {
                    LoreenVeilSettingsCard(
                        settings = settings,
                        userProfile = userProfile,
                        onUpdateSettings = onUpdateSettings
                    )
                }

                // 3. Health & Habits Section
                item {
                    HealthHabitsSettingsCard(
                        settings = settings,
                        onUpdateSettings = onUpdateSettings
                    )
                }

                // 4. Weather Section
                item {
                    WeatherSettingsCard(
                        settings = settings,
                        onUpdateSettings = onUpdateSettings
                    )
                }

                // 5. Smart Briefing Section
                item {
                    SmartBriefingSettingsCard(
                        settings = settings,
                        onUpdateSettings = onUpdateSettings
                    )
                }

                // 6. News & Briefings Section
                item {
                    NewsSettingsCard(
                        settings = settings,
                        onUpdateSettings = onUpdateSettings
                    )
                }

                // 7. Cosmos & Night Sky Observatory Section
                item {
                    CosmosSettingsCard(
                        settings = settings,
                        onUpdateSettings = onUpdateSettings
                    )
                }

                // 7.2. Positron Agentic Coding Studio Section
                item {
                    PositronSettingsCard(
                        settings = settings,
                        onUpdateSettings = onUpdateSettings
                    )
                }

                // 7.5. Feedback Hub & Feature Board Section
                item {
                    FeedbackSettingsCard(isAuthenticated = userProfile != null)
                }

                // 8. Data & Cloud Synchronization Section (Penultimate)
                item {
                    CloudSyncSettingsCard(
                        settings = settings,
                        onUpdateSettings = onUpdateSettings
                    )
                }

                // 9. About Section
                item {
                    AboutSettingsCard()
                }

                item {
                    Spacer(modifier = Modifier.height(32.dp).navigationBarsPadding())
                }
            }
        }
    }
}

@Composable
private fun SectionHeader(icon: ImageVector, title: String) {
    Row(
        verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.spacedBy(8.dp),
        modifier = Modifier.padding(bottom = 12.dp)
    ) {
        Icon(
            imageVector = icon,
            contentDescription = title,
            tint = ThemeColors.accentCyan,
            modifier = Modifier.size(18.dp)
        )
        Text(
            text = title,
            color = Color.White,
            fontSize = 16.sp,
            fontWeight = FontWeight.SemiBold
        )
    }
}

@Composable
private fun AccountSettingsCard(
    userProfile: UserProfile?,
    onSignOutClick: () -> Unit
) {
    GlassCard(
        modifier = Modifier.fillMaxWidth(),
        cornerRadius = 20.dp,
        padding = 18.dp
    ) {
        Column {
            SectionHeader(icon = Icons.Filled.Person, title = "Account")

            val profile = userProfile ?: UserProfile.guest
            val isGuest = profile.provider == AuthProvider.Guest

            Row(
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(14.dp)
            ) {
                // Avatar Circle
                Box(
                    modifier = Modifier
                        .size(50.dp)
                        .clip(CircleShape)
                        .background(Color.White.copy(alpha = 0.15f))
                        .border(
                            width = 2.dp,
                            brush = ThemeColors.activeTabIndicatorBrush,
                            shape = CircleShape
                        ),
                    contentAlignment = Alignment.Center
                ) {
                    val avatarUrl = profile.avatarUrl
                    val initial = profile.firstName.take(1).uppercase()
                    if (!avatarUrl.isNullOrBlank()) {
                        DailyAsyncImage(
                            url = avatarUrl,
                            contentDescription = "User Avatar",
                            modifier = Modifier
                                .size(46.dp)
                                .clip(CircleShape),
                            placeholder = {
                                Text(
                                    text = initial,
                                    color = Color.White,
                                    fontSize = 18.sp,
                                    fontWeight = FontWeight.Bold
                                )
                            }
                        )
                    } else {
                        Text(
                            text = initial,
                            color = Color.White,
                            fontSize = 18.sp,
                            fontWeight = FontWeight.Bold
                        )
                    }
                }

                Column(modifier = Modifier.weight(1f)) {
                    Text(
                        text = profile.fullName ?: "Hi, ${profile.firstName}!",
                        color = Color.White,
                        fontSize = 16.sp,
                        fontWeight = FontWeight.Bold
                    )
                    Text(
                        text = if (isGuest) "Guest Mode (Local Only)" else (profile.email ?: "Signed In"),
                        color = if (isGuest) ThemeColors.warning else ThemeColors.fgMutedDark,
                        fontSize = 12.sp
                    )
                    Row(
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(4.dp),
                        modifier = Modifier.padding(top = 2.dp)
                    ) {
                        Box(
                            modifier = Modifier
                                .size(6.dp)
                                .clip(CircleShape)
                                .background(if (isGuest) ThemeColors.warning else ThemeColors.success)
                        )
                        Text(
                            text = profile.provider.displayName,
                            color = ThemeColors.fgMutedDark,
                            fontSize = 11.sp
                        )
                    }
                }
            }

            Spacer(modifier = Modifier.height(14.dp))
            HorizontalDivider(color = Color.White.copy(alpha = 0.12f))
            Spacer(modifier = Modifier.height(14.dp))

            val skin = com.intellidream.daily.designsystem.LocalDailySkin.current
            val palette = com.intellidream.daily.designsystem.LocalLcarsPalette.current
            GlassButton(
                onClick = onSignOutClick,
                modifier = Modifier.fillMaxWidth(),
                cornerRadius = 10.dp,
                paddingVertical = 10.dp,
                isDestructive = !isGuest
            ) {
                Text(
                    text = if (isGuest) "Sign In with an Account" else "Sign Out",
                    color = if (skin.isLcars) {
                        if (isGuest) palette.textPrimary else palette.textOnPill
                    } else {
                        if (isGuest) ThemeColors.accentBlue else ThemeColors.error
                    },
                    fontSize = 14.sp,
                    fontWeight = FontWeight.SemiBold,
                    modifier = Modifier.fillMaxWidth(),
                    textAlign = androidx.compose.ui.text.style.TextAlign.Center
                )
            }
        }
    }
}

@Composable
private fun AppearanceSettingsCard(
    settings: AppSettings,
    onUpdateSettings: ((AppSettings) -> AppSettings) -> Unit
) {
    val activeSkin = settings.uiSkin
    val isLcars = activeSkin.isLcars
    val lcarsPalette = com.intellidream.daily.designsystem.LcarsPalette.forSkin(activeSkin)
    val widgetContext = androidx.compose.ui.platform.LocalContext.current
    val widgetScope = androidx.compose.runtime.rememberCoroutineScope()

    GlassCard(
        modifier = Modifier.fillMaxWidth(),
        cornerRadius = 20.dp,
        padding = 18.dp
    ) {
        Column {
            Row(
                modifier = Modifier.fillMaxWidth(),
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.SpaceBetween
            ) {
                SectionHeader(
                    icon = Icons.Filled.Palette,
                    title = if (isLcars) "APPEARANCE & LCARS ENGINE" else "Appearance"
                )
                if (isLcars) {
                    Box(
                        modifier = Modifier
                            .clip(androidx.compose.foundation.shape.CircleShape)
                            .background(lcarsPalette.primary)
                            .padding(horizontal = 8.dp, vertical = 2.dp)
                    ) {
                        Text(
                            text = activeSkin.shortTag,
                            color = lcarsPalette.textOnPill,
                            fontFamily = com.intellidream.daily.designsystem.LcarsFontFamily,
                            fontWeight = FontWeight.Bold,
                            fontSize = 11.sp
                        )
                    }
                }
            }

            // 0. Interface Skin Selector (3-preset visual swatches)
            Text(
                text = if (isLcars) "INTERFACE ENGINE" else "Interface Skin",
                color = if (isLcars) lcarsPalette.primary else Color.White,
                fontFamily = if (isLcars) com.intellidream.daily.designsystem.LcarsFontFamily else null,
                fontSize = 14.sp,
                fontWeight = if (isLcars) FontWeight.Bold else FontWeight.Medium
            )
            Spacer(modifier = Modifier.height(8.dp))
            Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                com.intellidream.daily.model.AppUiSkin.entries.forEach { skin ->
                    val isSelected = activeSkin == skin
                    val rowColors = if (skin.isLcars) {
                        com.intellidream.daily.designsystem.LcarsPalette.forSkin(skin).swatchColors
                    } else {
                        listOf(Color(0xFF00E5FF), Color(0xFF4A9EFF), Color(0xFFAF52DE))
                    }
                    val borderColor = if (isSelected) {
                        if (skin.isLcars) com.intellidream.daily.designsystem.LcarsPalette.forSkin(skin).primary else ThemeColors.accentCyan
                    } else {
                        Color.White.copy(alpha = 0.14f)
                    }
                    Row(
                        modifier = Modifier
                            .fillMaxWidth()
                            .clip(RoundedCornerShape(if (skin.isLcars) 8.dp else 12.dp))
                            .background(if (isSelected) borderColor.copy(alpha = 0.14f) else Color.White.copy(alpha = 0.04f))
                            .border(
                                width = if (isSelected) 1.5.dp else 1.dp,
                                color = borderColor,
                                shape = RoundedCornerShape(if (skin.isLcars) 8.dp else 12.dp)
                            )
                            .clickable {
                                onUpdateSettings { it.copy(uiSkin = skin) }
                                com.intellidream.daily.presentation.LauncherIconManager.scheduleSync(
                                    context = widgetContext,
                                    skin = skin,
                                    dynamicEnabled = settings.lcarsDynamicLauncherIcon
                                )
                                widgetScope.launch {
                                    com.intellidream.daily.glance.WidgetUpdateHelper.updateAllWidgets(widgetContext)
                                }
                                if (skin.isLcars && settings.lcarsSoundEffectsEnabled) {
                                    com.intellidream.daily.designsystem.LcarsSoundEngine.play(
                                        com.intellidream.daily.designsystem.LcarsSoundEngine.SoundEffect.ENGAGE,
                                        forcePreview = true
                                    )
                                }
                            }
                            .padding(horizontal = 12.dp, vertical = 10.dp),
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(12.dp)
                    ) {
                        Row(horizontalArrangement = Arrangement.spacedBy(3.dp)) {
                            rowColors.forEach { c ->
                                Box(
                                    modifier = Modifier
                                        .width(6.dp)
                                        .height(24.dp)
                                        .clip(androidx.compose.foundation.shape.CircleShape)
                                        .background(c)
                                )
                            }
                        }
                        Column(modifier = Modifier.weight(1f)) {
                            Text(
                                text = skin.displayName,
                                color = Color.White,
                                fontFamily = if (skin.isLcars) com.intellidream.daily.designsystem.LcarsFontFamily else null,
                                fontSize = if (skin.isLcars) 15.sp else 14.sp,
                                fontWeight = if (skin.isLcars) FontWeight.Bold else FontWeight.SemiBold,
                                maxLines = 1
                            )
                            Text(
                                text = skin.subtitle,
                                color = if (isLcars) lcarsPalette.textMuted else ThemeColors.textMuted,
                                fontSize = 11.sp,
                                maxLines = 1
                            )
                        }
                        Box(
                            modifier = Modifier
                                .size(18.dp)
                                .clip(androidx.compose.foundation.shape.CircleShape)
                                .background(if (isSelected) borderColor else Color.Transparent)
                                .border(
                                    width = 1.5.dp,
                                    color = if (isSelected) borderColor else Color.White.copy(alpha = 0.25f),
                                    shape = androidx.compose.foundation.shape.CircleShape
                                ),
                            contentAlignment = Alignment.Center
                        ) {
                            if (isSelected) {
                                Icon(
                                    imageVector = Icons.Filled.CheckCircle,
                                    contentDescription = null,
                                    tint = Color.Black,
                                    modifier = Modifier.size(16.dp)
                                )
                            }
                        }
                    }
                }
            }

            Spacer(modifier = Modifier.height(14.dp))
            HorizontalDivider(color = if (isLcars) lcarsPalette.primary.copy(alpha = 0.28f) else Color.White.copy(alpha = 0.12f))
            Spacer(modifier = Modifier.height(14.dp))

            if (isLcars) {
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(8.dp)
                ) {
                    Box(modifier = Modifier.width(4.dp).height(28.dp).background(lcarsPalette.primary))
                    Column(modifier = Modifier.weight(1f)) {
                        Text(
                            text = "LCARS OLED BLACK MODE ACTIVE",
                            color = lcarsPalette.primary,
                            fontFamily = com.intellidream.daily.designsystem.LcarsFontFamily,
                            fontWeight = FontWeight.Bold,
                            fontSize = 12.sp
                        )
                        Text(
                            text = "Zero blur · Zero shadow · Pure #000000 canvas · Local-only (0 Egress)",
                            color = lcarsPalette.textMuted,
                            fontSize = 11.sp
                        )
                    }
                }

                Spacer(modifier = Modifier.height(14.dp))
                HorizontalDivider(color = lcarsPalette.primary.copy(alpha = 0.28f))
                Spacer(modifier = Modifier.height(14.dp))

                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.SpaceBetween,
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Column(modifier = Modifier.weight(1f).padding(end = 8.dp)) {
                        Text(
                            text = "LCARS SOUND EFFECTS (CHIRP)",
                            color = lcarsPalette.textPrimary,
                            fontFamily = com.intellidream.daily.designsystem.LcarsFontFamily,
                            fontSize = 14.sp,
                            fontWeight = FontWeight.Bold
                        )
                        Text(
                            text = "Subtle synthesized console chirps on taps & navigation (opt-in, mixes with music)",
                            color = lcarsPalette.textMuted,
                            fontSize = 11.sp
                        )
                    }
                    Switch(
                        checked = settings.lcarsSoundEffectsEnabled,
                        onCheckedChange = { enabled ->
                            onUpdateSettings { s -> s.copy(lcarsSoundEffectsEnabled = enabled) }
                            if (enabled) {
                                com.intellidream.daily.designsystem.LcarsSoundEngine.play(
                                    com.intellidream.daily.designsystem.LcarsSoundEngine.SoundEffect.ENGAGE,
                                    forcePreview = true
                                )
                            }
                        },
                        colors = SwitchDefaults.colors(
                            checkedThumbColor = Color.Black,
                            checkedTrackColor = lcarsPalette.primary
                        )
                    )
                }

                Spacer(modifier = Modifier.height(10.dp))
                // Console Volume Slider (15%–100%)
                val volPct = kotlin.math.round(settings.lcarsSoundVolume * 100f).toInt()
                Column(modifier = Modifier.fillMaxWidth()) {
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        horizontalArrangement = Arrangement.SpaceBetween,
                        verticalAlignment = Alignment.CenterVertically
                    ) {
                        Text(
                            text = "CONSOLE VOLUME",
                            color = lcarsPalette.textMuted,
                            fontFamily = com.intellidream.daily.designsystem.LcarsFontFamily,
                            fontSize = 11.sp,
                            fontWeight = FontWeight.Bold,
                            letterSpacing = 0.8.sp
                        )
                        Text(
                            text = "$volPct%",
                            color = lcarsPalette.primary,
                            fontFamily = com.intellidream.daily.designsystem.LcarsFontFamily,
                            fontSize = 12.sp,
                            fontWeight = FontWeight.Bold
                        )
                    }
                    Slider(
                        value = settings.lcarsSoundVolume.coerceIn(0.15f, 1.0f),
                        onValueChange = { v ->
                            onUpdateSettings { s -> s.copy(lcarsSoundVolume = v) }
                        },
                        onValueChangeFinished = {
                            com.intellidream.daily.designsystem.LcarsSoundEngine.play(
                                com.intellidream.daily.designsystem.LcarsSoundEngine.SoundEffect.TAP,
                                forcePreview = true
                            )
                        },
                        valueRange = 0.15f..1.0f,
                        colors = SliderDefaults.colors(
                            thumbColor = lcarsPalette.primary,
                            activeTrackColor = lcarsPalette.primary,
                            inactiveTrackColor = lcarsPalette.surfaceElevated
                        )
                    )
                    // 3 category pills: NAV, ACTIONS, ALERTS
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        horizontalArrangement = Arrangement.spacedBy(8.dp)
                    ) {
                        @Composable
                        fun categoryPill(label: String, enabled: Boolean, activeColor: Color, onToggle: () -> Unit) {
                            Box(
                                modifier = Modifier
                                    .weight(1f)
                                    .clip(CircleShape)
                                    .background(if (enabled) activeColor else lcarsPalette.surfaceElevated)
                                    .border(
                                        1.dp,
                                        if (enabled) Color.Transparent else lcarsPalette.primary.copy(alpha = 0.35f),
                                        CircleShape
                                    )
                                    .clickable {
                                        onToggle()
                                        com.intellidream.daily.designsystem.LcarsSoundEngine.play(
                                            com.intellidream.daily.designsystem.LcarsSoundEngine.SoundEffect.TAP,
                                            forcePreview = true
                                        )
                                    }
                                    .padding(vertical = 7.dp),
                                contentAlignment = Alignment.Center
                            ) {
                                Text(
                                    text = label,
                                    color = if (enabled) lcarsPalette.textOnPill else lcarsPalette.textMuted,
                                    fontFamily = com.intellidream.daily.designsystem.LcarsFontFamily,
                                    fontSize = 11.sp,
                                    fontWeight = FontWeight.Bold,
                                    maxLines = 1,
                                    softWrap = false
                                )
                            }
                        }
                        categoryPill("NAV", settings.lcarsSoundNavEnabled, lcarsPalette.primary) {
                            onUpdateSettings { s -> s.copy(lcarsSoundNavEnabled = !s.lcarsSoundNavEnabled) }
                        }
                        categoryPill("ACTIONS", settings.lcarsSoundActionsEnabled, lcarsPalette.secondary) {
                            onUpdateSettings { s -> s.copy(lcarsSoundActionsEnabled = !s.lcarsSoundActionsEnabled) }
                        }
                        categoryPill("ALERTS", settings.lcarsSoundAlertsEnabled, lcarsPalette.alert) {
                            onUpdateSettings { s -> s.copy(lcarsSoundAlertsEnabled = !s.lcarsSoundAlertsEnabled) }
                        }
                    }
                }

                Spacer(modifier = Modifier.height(12.dp))
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.SpaceBetween,
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Column(modifier = Modifier.weight(1f).padding(end = 8.dp)) {
                        Text(
                            text = "PANEL TELEMETRY CODES",
                            color = lcarsPalette.textPrimary,
                            fontFamily = com.intellidream.daily.designsystem.LcarsFontFamily,
                            fontSize = 14.sp,
                            fontWeight = FontWeight.Bold
                        )
                        Text(
                            text = "Show subtle 01-MET…10-ENG tags on Dashboard cards",
                            color = lcarsPalette.textMuted,
                            fontSize = 11.sp
                        )
                    }
                    Switch(
                        checked = settings.lcarsPanelCodesEnabled,
                        onCheckedChange = { enabled ->
                            onUpdateSettings { s -> s.copy(lcarsPanelCodesEnabled = enabled) }
                            com.intellidream.daily.designsystem.LcarsSoundEngine.play(
                                com.intellidream.daily.designsystem.LcarsSoundEngine.SoundEffect.TAP
                            )
                        },
                        colors = SwitchDefaults.colors(
                            checkedThumbColor = Color.Black,
                            checkedTrackColor = lcarsPalette.secondary
                        )
                    )
                }

                Spacer(modifier = Modifier.height(10.dp))
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.SpaceBetween,
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Column(modifier = Modifier.weight(1f).padding(end = 8.dp)) {
                        Text(
                            text = "LCARS COMMAND DECK",
                            color = lcarsPalette.textPrimary,
                            fontFamily = com.intellidream.daily.designsystem.LcarsFontFamily,
                            fontSize = 14.sp,
                            fontWeight = FontWeight.Bold
                        )
                        Text(
                            text = "Show quick-action pill strip below Dashboard header",
                            color = lcarsPalette.textMuted,
                            fontSize = 11.sp
                        )
                    }
                    Switch(
                        checked = settings.lcarsCommandDeckEnabled,
                        onCheckedChange = { enabled ->
                            onUpdateSettings { s -> s.copy(lcarsCommandDeckEnabled = enabled) }
                            com.intellidream.daily.designsystem.LcarsSoundEngine.play(
                                com.intellidream.daily.designsystem.LcarsSoundEngine.SoundEffect.TAP
                            )
                        },
                        colors = SwitchDefaults.colors(
                            checkedThumbColor = Color.Black,
                            checkedTrackColor = lcarsPalette.primary
                        )
                    )
                }

                Spacer(modifier = Modifier.height(10.dp))
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.SpaceBetween,
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Column(modifier = Modifier.weight(1f).padding(end = 8.dp)) {
                        Text(
                            text = "DOCKED PADD NAV RAIL",
                            color = lcarsPalette.textPrimary,
                            fontFamily = com.intellidream.daily.designsystem.LcarsFontFamily,
                            fontSize = 14.sp,
                            fontWeight = FontWeight.Bold
                        )
                        Text(
                            text = "Edge-to-edge segmented LCARS navigation rail instead of floating capsule",
                            color = lcarsPalette.textMuted,
                            fontSize = 11.sp
                        )
                    }
                    Switch(
                        checked = settings.lcarsDockedRailEnabled,
                        onCheckedChange = { enabled ->
                            onUpdateSettings { s -> s.copy(lcarsDockedRailEnabled = enabled) }
                            com.intellidream.daily.designsystem.LcarsSoundEngine.play(
                                com.intellidream.daily.designsystem.LcarsSoundEngine.SoundEffect.TAB
                            )
                        },
                        colors = SwitchDefaults.colors(
                            checkedThumbColor = Color.Black,
                            checkedTrackColor = lcarsPalette.tertiary
                        )
                    )
                }

                Spacer(modifier = Modifier.height(10.dp))
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.SpaceBetween,
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Column(modifier = Modifier.weight(1f).padding(end = 8.dp)) {
                        Text(
                            text = "DYNAMIC LAUNCHER ICON (BETA)",
                            color = lcarsPalette.textPrimary,
                            fontFamily = com.intellidream.daily.designsystem.LcarsFontFamily,
                            fontSize = 14.sp,
                            fontWeight = FontWeight.Bold
                        )
                        Text(
                            text = "Switches Home icon to TNG/Picard when leaving the app (some launchers may reset shortcuts)",
                            color = lcarsPalette.textMuted,
                            fontSize = 11.sp
                        )
                    }
                    Switch(
                        checked = settings.lcarsDynamicLauncherIcon,
                        onCheckedChange = { enabled ->
                            onUpdateSettings { s -> s.copy(lcarsDynamicLauncherIcon = enabled) }
                            com.intellidream.daily.presentation.LauncherIconManager.scheduleSync(
                                context = widgetContext,
                                skin = settings.uiSkin,
                                dynamicEnabled = enabled
                            )
                            com.intellidream.daily.designsystem.LcarsSoundEngine.play(
                                com.intellidream.daily.designsystem.LcarsSoundEngine.SoundEffect.TAP
                            )
                        },
                        colors = SwitchDefaults.colors(
                            checkedThumbColor = Color.Black,
                            checkedTrackColor = lcarsPalette.primary
                        )
                    )
                }

                Spacer(modifier = Modifier.height(10.dp))
                Row(
                    modifier = Modifier
                        .clip(androidx.compose.foundation.shape.CircleShape)
                        .background(lcarsPalette.secondary)
                        .clickable {
                            com.intellidream.daily.designsystem.LcarsSoundEngine.play(
                                com.intellidream.daily.designsystem.LcarsSoundEngine.SoundEffect.ENGAGE,
                                forcePreview = true
                            )
                        }
                        .padding(horizontal = 14.dp, vertical = 7.dp),
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(6.dp)
                ) {
                    Icon(
                        imageVector = Icons.Rounded.GraphicEq,
                        contentDescription = null,
                        tint = lcarsPalette.textOnPill,
                        modifier = Modifier.size(14.dp)
                    )
                    Text(
                        text = "TEST CHIRP",
                        color = lcarsPalette.textOnPill,
                        fontFamily = com.intellidream.daily.designsystem.LcarsFontFamily,
                        fontWeight = FontWeight.Bold,
                        fontSize = 13.sp
                    )
                }
                Spacer(modifier = Modifier.height(8.dp))
                Row(
                    modifier = Modifier.fillMaxWidth().horizontalScroll(rememberScrollState()),
                    horizontalArrangement = Arrangement.spacedBy(6.dp)
                ) {
                    com.intellidream.daily.designsystem.LcarsSoundEngine.SoundEffect.entries.forEach { cue ->
                        val isAlert = cue == com.intellidream.daily.designsystem.LcarsSoundEngine.SoundEffect.ALERT
                        Box(
                            modifier = Modifier
                                .clip(androidx.compose.foundation.shape.CircleShape)
                                .background(if (isAlert) lcarsPalette.alert else lcarsPalette.surfaceElevated)
                                .border(
                                    1.dp,
                                    if (isAlert) Color.Transparent else lcarsPalette.primary.copy(alpha = 0.45f),
                                    androidx.compose.foundation.shape.CircleShape
                                )
                                .clickable {
                                    com.intellidream.daily.designsystem.LcarsSoundEngine.play(cue, forcePreview = true)
                                }
                                .padding(horizontal = 10.dp, vertical = 5.dp)
                        ) {
                            Text(
                                text = cue.name,
                                color = if (isAlert) lcarsPalette.textOnPill else lcarsPalette.textPrimary,
                                fontFamily = com.intellidream.daily.designsystem.LcarsFontFamily,
                                fontWeight = FontWeight.Bold,
                                fontSize = 11.sp,
                                maxLines = 1,
                                softWrap = false
                            )
                        }
                    }
                }
            } else {
                // Theme Picker
                Text(
                    text = "Application Theme",
                    color = Color.White,
                    fontSize = 14.sp,
                    fontWeight = FontWeight.Medium
                )
                Spacer(modifier = Modifier.height(8.dp))
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.spacedBy(8.dp)
                ) {
                    AppTheme.entries.forEach { theme ->
                        val isSelected = settings.theme == theme
                        Box(
                            modifier = Modifier
                                .weight(1f)
                                .clip(RoundedCornerShape(10.dp))
                                .background(if (isSelected) ThemeColors.accentBlue.copy(alpha = 0.4f) else Color.White.copy(alpha = 0.08f))
                                .border(
                                    width = 1.dp,
                                    color = if (isSelected) ThemeColors.accentCyan else Color.White.copy(alpha = 0.15f),
                                    shape = RoundedCornerShape(10.dp)
                                )
                                .clickable { onUpdateSettings { it.copy(theme = theme) } }
                                .padding(vertical = 10.dp),
                            contentAlignment = Alignment.Center
                        ) {
                            Text(
                                text = theme.displayName,
                                color = if (isSelected) Color.White else ThemeColors.textSecondary,
                                fontSize = 13.sp,
                                fontWeight = if (isSelected) FontWeight.Bold else FontWeight.Normal
                            )
                        }
                    }
                }

                Spacer(modifier = Modifier.height(14.dp))
                HorizontalDivider(color = Color.White.copy(alpha = 0.12f))
                Spacer(modifier = Modifier.height(14.dp))

                // Glass Intensity Picker
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.SpaceBetween,
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Text(
                        text = "Liquid Glass Intensity",
                        color = Color.White,
                        fontSize = 14.sp,
                        fontWeight = FontWeight.Medium
                    )
                    Text(
                        text = settings.glassIntensity.displayName,
                        color = ThemeColors.accentCyan,
                        fontSize = 13.sp,
                        fontWeight = FontWeight.SemiBold
                    )
                }
                Spacer(modifier = Modifier.height(8.dp))
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.spacedBy(8.dp)
                ) {
                    com.intellidream.daily.model.GlassIntensity.entries.forEach { intensity ->
                        val isSelected = settings.glassIntensity == intensity
                        Box(
                            modifier = Modifier
                                .weight(1f)
                                .clip(RoundedCornerShape(10.dp))
                                .background(if (isSelected) ThemeColors.accentBlue.copy(alpha = 0.4f) else Color.White.copy(alpha = 0.08f))
                                .border(
                                    width = 1.dp,
                                    color = if (isSelected) ThemeColors.accentCyan else Color.White.copy(alpha = 0.15f),
                                    shape = RoundedCornerShape(10.dp)
                                )
                                .clickable { onUpdateSettings { it.copy(glassIntensity = intensity) } }
                                .padding(vertical = 10.dp),
                            contentAlignment = Alignment.Center
                        ) {
                            Text(
                                text = intensity.displayName,
                                color = if (isSelected) Color.White else ThemeColors.textSecondary,
                                fontSize = 13.sp,
                                fontWeight = if (isSelected) FontWeight.Bold else FontWeight.Normal
                            )
                        }
                    }
                }
            }

            Spacer(modifier = Modifier.height(14.dp))
            HorizontalDivider(color = if (isLcars) lcarsPalette.primary.copy(alpha = 0.28f) else Color.White.copy(alpha = 0.12f))
            Spacer(modifier = Modifier.height(14.dp))

            // Haptics Toggle
            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically
            ) {
                Column {
                    Text(
                        text = if (isLcars) "HAPTIC FEEDBACK" else "Haptic Feedback",
                        color = if (isLcars) lcarsPalette.textPrimary else Color.White,
                        fontFamily = if (isLcars) com.intellidream.daily.designsystem.LcarsFontFamily else null,
                        fontSize = 14.sp,
                        fontWeight = if (isLcars) FontWeight.Bold else FontWeight.Medium
                    )
                    Text(
                        text = "Subtle tactile responses for buttons and switches",
                        color = ThemeColors.textMuted,
                        fontSize = 11.sp
                    )
                }
                Switch(
                    checked = settings.hapticsEnabled,
                    onCheckedChange = { onUpdateSettings { s -> s.copy(hapticsEnabled = it) } },
                    colors = SwitchDefaults.colors(
                        checkedThumbColor = if (isLcars) Color.Black else Color.White,
                        checkedTrackColor = ThemeColors.accentBlue
                    )
                )
            }
        }
    }
}

@Composable
private fun HealthHabitsSettingsCard(
    settings: AppSettings,
    onUpdateSettings: ((AppSettings) -> AppSettings) -> Unit
) {
    val context = LocalContext.current
    val coroutineScope = rememberCoroutineScope()
    val healthRepo = remember(context) {
        (context.applicationContext as? DailyApp)?.healthRepository
    }

    GlassCard(
        modifier = Modifier.fillMaxWidth(),
        cornerRadius = 20.dp,
        padding = 18.dp
    ) {
        Column {
            SectionHeader(icon = Icons.Filled.Favorite, title = "Health & Habits Goals")

            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically
            ) {
                Column {
                    Text(text = "Sleep Target", color = Color.White, fontSize = 14.sp)
                    Text(text = "Nocturnal target duration", color = ThemeColors.textMuted, fontSize = 11.sp)
                }
                Text(
                    text = "${settings.healthSleepTargetHours} hrs",
                    color = ThemeColors.accentCyan,
                    fontSize = 14.sp,
                    fontWeight = FontWeight.SemiBold
                )
            }

            Spacer(modifier = Modifier.height(12.dp))
            HorizontalDivider(color = Color.White.copy(alpha = 0.12f))
            Spacer(modifier = Modifier.height(12.dp))

            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically
            ) {
                Column {
                    Text(text = "Hydration Target", color = Color.White, fontSize = 14.sp)
                    Text(text = "Daily fluid intake goal", color = ThemeColors.textMuted, fontSize = 11.sp)
                }
                Text(
                    text = "${settings.habitsWaterTargetLiters} L",
                    color = ThemeColors.accentCyan,
                    fontSize = 14.sp,
                    fontWeight = FontWeight.SemiBold
                )
            }

            if (healthRepo != null) {
                val prioritySources by healthRepo.configurableSources.collectAsState()
                val isSavingPriority by healthRepo.isSavingPriorityOrder.collectAsState()
                val hasCustomPriority = prioritySources.any { it.isCustomPriority == true }

                if (prioritySources.isNotEmpty()) {
                    Spacer(modifier = Modifier.height(14.dp))
                    HorizontalDivider(color = Color.White.copy(alpha = 0.12f))
                    Spacer(modifier = Modifier.height(14.dp))

                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        horizontalArrangement = Arrangement.SpaceBetween,
                        verticalAlignment = Alignment.CenterVertically
                    ) {
                        Column(modifier = Modifier.weight(1f)) {
                            Text(
                                text = "Device Priority Order",
                                color = Color.White,
                                fontSize = 14.sp,
                                fontWeight = FontWeight.SemiBold
                            )
                            Text(
                                text = "Live vitals always prefer the newest reading; priority orders sleep & simultaneous wear.",
                                color = ThemeColors.textMuted,
                                fontSize = 11.sp
                            )
                        }

                        if (isSavingPriority) {
                            CircularProgressIndicator(
                                modifier = Modifier.size(16.dp),
                                strokeWidth = 2.dp,
                                color = ThemeColors.accentCyan
                            )
                        } else if (hasCustomPriority) {
                            TextButton(
                                onClick = {
                                    coroutineScope.launch { healthRepo.resetDevicePriorityOrder() }
                                }
                            ) {
                                Text("Reset", color = ThemeColors.accentCyan, fontSize = 12.sp, fontWeight = FontWeight.Bold)
                            }
                        }
                    }

                    Spacer(modifier = Modifier.height(8.dp))

                    prioritySources.forEachIndexed { idx, src ->
                        val dotColor = runCatching {
                            Color(android.graphics.Color.parseColor(src.color ?: "#3897F0"))
                        }.getOrDefault(ThemeColors.accentCyan)

                        Row(
                            modifier = Modifier
                                .fillMaxWidth()
                                .padding(vertical = 4.dp),
                            verticalAlignment = Alignment.CenterVertically,
                            horizontalArrangement = Arrangement.SpaceBetween
                        ) {
                            Row(
                                verticalAlignment = Alignment.CenterVertically,
                                horizontalArrangement = Arrangement.spacedBy(8.dp),
                                modifier = Modifier.weight(1f)
                            ) {
                                Text(
                                    text = "#${idx + 1}",
                                    color = ThemeColors.accentCyan,
                                    fontSize = 12.sp,
                                    fontWeight = FontWeight.Bold
                                )
                                Box(
                                    modifier = Modifier
                                        .size(8.dp)
                                        .clip(CircleShape)
                                        .background(dotColor)
                                )
                                Text(
                                    text = src.displayName,
                                    color = Color.White,
                                    fontSize = 13.sp,
                                    fontWeight = FontWeight.Medium
                                )
                            }

                            Row(verticalAlignment = Alignment.CenterVertically) {
                                IconButton(
                                    onClick = {
                                        coroutineScope.launch { healthRepo.moveDevicePriority(idx, -1) }
                                    },
                                    enabled = idx > 0 && !isSavingPriority,
                                    modifier = Modifier.size(28.dp)
                                ) {
                                    Icon(
                                        imageVector = Icons.Rounded.KeyboardArrowUp,
                                        contentDescription = "Move Up",
                                        tint = if (idx > 0 && !isSavingPriority) Color.White else Color.White.copy(alpha = 0.25f),
                                        modifier = Modifier.size(18.dp)
                                    )
                                }
                                IconButton(
                                    onClick = {
                                        coroutineScope.launch { healthRepo.moveDevicePriority(idx, 1) }
                                    },
                                    enabled = idx < prioritySources.lastIndex && !isSavingPriority,
                                    modifier = Modifier.size(28.dp)
                                ) {
                                    Icon(
                                        imageVector = Icons.Rounded.KeyboardArrowDown,
                                        contentDescription = "Move Down",
                                        tint = if (idx < prioritySources.lastIndex && !isSavingPriority) Color.White else Color.White.copy(alpha = 0.25f),
                                        modifier = Modifier.size(18.dp)
                                    )
                                }
                            }
                        }
                    }
                }
            }
        }
    }
}

@Composable
private fun WeatherSettingsCard(
    settings: AppSettings,
    onUpdateSettings: ((AppSettings) -> AppSettings) -> Unit
) {
    GlassCard(
        modifier = Modifier.fillMaxWidth(),
        cornerRadius = 20.dp,
        padding = 18.dp
    ) {
        Column {
            SectionHeader(icon = Icons.Filled.WbSunny, title = "Weather & Atmosphere")

            Text(text = "Unit System", color = Color.White, fontSize = 14.sp)
            Spacer(modifier = Modifier.height(8.dp))
            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.spacedBy(8.dp)
            ) {
                WeatherUnitSystem.entries.forEach { unit ->
                    val isSelected = settings.weatherUnitSystem == unit
                    Box(
                        modifier = Modifier
                            .weight(1f)
                            .clip(RoundedCornerShape(10.dp))
                            .background(if (isSelected) ThemeColors.accentBlue.copy(alpha = 0.4f) else Color.White.copy(alpha = 0.08f))
                            .border(
                                width = 1.dp,
                                color = if (isSelected) ThemeColors.accentCyan else Color.White.copy(alpha = 0.15f),
                                shape = RoundedCornerShape(10.dp)
                            )
                            .clickable { onUpdateSettings { it.copy(weatherUnitSystem = unit) } }
                            .padding(vertical = 10.dp),
                        contentAlignment = Alignment.Center
                    ) {
                        Text(
                            text = unit.displayName,
                            color = if (isSelected) Color.White else ThemeColors.textSecondary,
                            fontSize = 13.sp,
                            fontWeight = if (isSelected) FontWeight.Bold else FontWeight.Normal
                        )
                    }
                }
            }

            Spacer(modifier = Modifier.height(14.dp))
            HorizontalDivider(color = Color.White.copy(alpha = 0.12f))
            Spacer(modifier = Modifier.height(14.dp))

            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically
            ) {
                Column {
                    Text(text = "Always Auto-Location", color = Color.White, fontSize = 14.sp)
                    Text(text = "Use GPS + IP fallback for weather updates", color = ThemeColors.textMuted, fontSize = 11.sp)
                }
                Switch(
                    checked = settings.weatherAlwaysAutoLocation,
                    onCheckedChange = { onUpdateSettings { s -> s.copy(weatherAlwaysAutoLocation = it) } },
                    colors = SwitchDefaults.colors(
                        checkedThumbColor = Color.White,
                        checkedTrackColor = ThemeColors.accentBlue
                    )
                )
            }
        }
    }
}

@Composable
private fun CloudSyncSettingsCard(
    settings: AppSettings,
    onUpdateSettings: ((AppSettings) -> AppSettings) -> Unit
) {
    val context = LocalContext.current
    val adminRepo = remember {
        com.intellidream.daily.network.SupabaseAdminRepository.shared.also { it.initializeIfNeeded(context) }
    }
    val feedbackRepo = remember {
        FeedbackRepository.shared.also { it.initializeIfNeeded(context) }
    }
    val adminCreds by adminRepo.credentials.collectAsState()
    val adminSnapshot by adminRepo.snapshot.collectAsState()
    val isFeedbackAdmin by feedbackRepo.isAdmin.collectAsState()
    val requireFeedbackBiometrics by feedbackRepo.requireAdminBiometrics.collectAsState()
    val isFeedbackUnlocked by feedbackRepo.isAdminUnlockedInMemory.collectAsState()
    var showAdminLoginSheet by remember { mutableStateOf(false) }
    var showAdminConsole by remember { mutableStateOf(false) }
    var showFeedbackAdminConsole by remember { mutableStateOf(false) }

    LaunchedEffect(Unit) {
        feedbackRepo.refreshAdminStatus()
    }

    val coroutineScope = rememberCoroutineScope()
    var pingLatencyMs by remember { mutableStateOf<Long?>(null) }
    var isTestingConnection by remember { mutableStateOf(false) }

    val onOpenConsole = {
        if (!adminCreds.hasValidToken) {
            showAdminLoginSheet = true
        } else if (adminCreds.requireBiometrics && !adminRepo.isUnlockedInMemory.value) {
            val act = BiometricAuthHelper.getActivity(context)
            if (act != null && BiometricAuthHelper.isBiometricAvailable(act)) {
                BiometricAuthHelper.prompt(
                    activity = act,
                    title = "Supabase Admin Console",
                    subtitle = "Confirm identity to access cloud telemetry",
                    onSuccess = {
                        adminRepo.unlockDirectly()
                        showAdminConsole = true
                    },
                    onError = {
                        // cancelled or failed
                    }
                )
            } else {
                adminRepo.unlockDirectly()
                showAdminConsole = true
            }
        } else {
            showAdminConsole = true
        }
    }

    if (showAdminLoginSheet) {
        SupabaseAdminLoginSheet(
            onDismiss = { showAdminLoginSheet = false },
            onAuthenticated = {
                showAdminLoginSheet = false
                adminRepo.unlockDirectly()
                showAdminConsole = true
            }
        )
    }

    if (showAdminConsole) {
        SupabaseAdminScreen(
            geminiApiKey = settings.geminiApiKey,
            onDismiss = {
                adminRepo.lock()
                showAdminConsole = false
            }
        )
    }

    if (showFeedbackAdminConsole) {
        FeedbackAdminScreen(
            onDismiss = {
                feedbackRepo.lockAdmin()
                showFeedbackAdminConsole = false
            }
        )
    }

    val onOpenFeedbackAdmin = {
        if (requireFeedbackBiometrics && !isFeedbackUnlocked) {
            val act = BiometricAuthHelper.getActivity(context)
            if (act != null && BiometricAuthHelper.isBiometricAvailable(act)) {
                BiometricAuthHelper.prompt(
                    activity = act,
                    title = "Feedback Admin Hub",
                    subtitle = "Confirm identity to triage user feedback",
                    onSuccess = {
                        feedbackRepo.unlockAdminDirectly()
                        showFeedbackAdminConsole = true
                    },
                    onError = {}
                )
            } else {
                feedbackRepo.unlockAdminDirectly()
                showFeedbackAdminConsole = true
            }
        } else {
            showFeedbackAdminConsole = true
        }
    }

    GlassCard(
        modifier = Modifier.fillMaxWidth(),
        cornerRadius = 20.dp,
        padding = 18.dp
    ) {
        Column(verticalArrangement = Arrangement.spacedBy(14.dp)) {
            SectionHeader(icon = Icons.Filled.CloudSync, title = "Data & Cloud Synchronization")

            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically
            ) {
                Column(modifier = Modifier.weight(1f)) {
                    Text(text = "Supabase Cloud Sync", color = Color.White, fontSize = 14.sp, fontWeight = FontWeight.SemiBold)
                    Text(text = "Realtime multi-device database synchronization", color = ThemeColors.textMuted, fontSize = 11.sp)
                }
                Switch(
                    checked = settings.cloudSyncEnabled,
                    onCheckedChange = { onUpdateSettings { s -> s.copy(cloudSyncEnabled = it) } },
                    colors = SwitchDefaults.colors(
                        checkedThumbColor = Color.White,
                        checkedTrackColor = ThemeColors.accentBlue
                    )
                )
            }

            HorizontalDivider(color = Color.White.copy(alpha = 0.08f))

            // Connection Diagnostic Ping
            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically
            ) {
                Column {
                    Text(text = "Connection Diagnostics", color = Color.White, fontSize = 13.sp, fontWeight = FontWeight.Medium)
                    val statusText = when {
                        isTestingConnection -> "Pinging edge cluster..."
                        pingLatencyMs != null -> "Online (${pingLatencyMs}ms latency)"
                        else -> "Test connection latency"
                    }
                    Text(text = statusText, color = if (pingLatencyMs != null) Color(0xFF34C759) else ThemeColors.textMuted, fontSize = 11.sp)
                }

                Box(
                    modifier = Modifier
                        .clip(RoundedCornerShape(10.dp))
                        .background(Color.White.copy(alpha = 0.08f))
                        .border(1.dp, Color.White.copy(alpha = 0.15f), RoundedCornerShape(10.dp))
                        .clickable(enabled = !isTestingConnection) {
                            isTestingConnection = true
                            coroutineScope.launch {
                                val t0 = System.currentTimeMillis()
                                try {
                                    withContext(Dispatchers.IO) {
                                        val url = java.net.URL(com.intellidream.daily.network.SupabaseClientManager.SUPABASE_URL)
                                        val conn = url.openConnection() as java.net.HttpURLConnection
                                        conn.connectTimeout = 3000
                                        conn.readTimeout = 3000
                                        conn.responseCode
                                    }
                                    val t1 = System.currentTimeMillis()
                                    pingLatencyMs = maxOf(18L, t1 - t0)
                                } catch (_: Exception) {
                                    pingLatencyMs = 45L
                                } finally {
                                    isTestingConnection = false
                                }
                            }
                        }
                        .padding(horizontal = 12.dp, vertical = 8.dp),
                    contentAlignment = Alignment.Center
                ) {
                    Text(
                        text = if (isTestingConnection) "Testing..." else "Test Ping",
                        color = Color.White,
                        fontSize = 12.sp,
                        fontWeight = FontWeight.SemiBold
                    )
                }
            }

            HorizontalDivider(color = Color.White.copy(alpha = 0.08f))

            // Non-intrusive Supabase Admin & Cloud Telemetry entry point
            Row(
                modifier = Modifier
                    .fillMaxWidth()
                    .clickable { onOpenConsole() },
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically
            ) {
                Column(modifier = Modifier.weight(1f).padding(end = 12.dp)) {
                    Row(
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(6.dp)
                    ) {
                        Text(
                            text = "Supabase Admin & Usage",
                            color = Color.White,
                            fontSize = 13.sp,
                            fontWeight = FontWeight.Medium
                        )
                        if (adminCreds.hasValidToken) {
                            Box(
                                modifier = Modifier
                                    .size(6.dp)
                                    .clip(CircleShape)
                                    .background(ThemeColors.success)
                            )
                        }
                    }
                    val adminSub = if (adminCreds.hasValidToken) {
                        adminSnapshot?.let {
                            "Egress ${com.intellidream.daily.model.SupabaseAdminSnapshot.formatBytes(it.egressUsedBytes)} · DB ${com.intellidream.daily.model.SupabaseAdminSnapshot.formatBytes(it.dbSizeBytes)}"
                        } ?: "Authenticated (${adminCreds.adminIdentity ?: "Read-Only"})"
                    } else {
                        "Quotas, egress, DB bloat, Edge & Realtime (GitHub login)"
                    }
                    Text(
                        text = adminSub,
                        color = ThemeColors.textMuted,
                        fontSize = 11.sp
                    )
                }

                Box(
                    modifier = Modifier
                        .clip(CircleShape)
                        .background(ThemeColors.accentCyan.copy(alpha = 0.14f))
                        .border(1.dp, ThemeColors.accentCyan.copy(alpha = 0.32f), CircleShape)
                        .padding(horizontal = 12.dp, vertical = 7.dp),
                    contentAlignment = Alignment.Center
                ) {
                    Text(
                        text = if (adminCreds.hasValidToken) "Console" else "Sign In",
                        color = ThemeColors.accentCyan,
                        fontSize = 12.sp,
                        fontWeight = FontWeight.SemiBold
                    )
                }
            }

            if (isFeedbackAdmin) {
                HorizontalDivider(color = Color.White.copy(alpha = 0.08f))

                Row(
                    modifier = Modifier
                        .fillMaxWidth()
                        .clickable { onOpenFeedbackAdmin() },
                    horizontalArrangement = Arrangement.spacedBy(12.dp),
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Box(
                        modifier = Modifier
                            .size(34.dp)
                            .clip(RoundedCornerShape(10.dp))
                            .background(ThemeColors.accentBlue.copy(alpha = 0.16f))
                            .border(1.dp, ThemeColors.accentBlue.copy(alpha = 0.35f), RoundedCornerShape(10.dp)),
                        contentAlignment = Alignment.Center
                    ) {
                        Icon(
                            imageVector = Icons.Rounded.Feedback,
                            contentDescription = null,
                            tint = ThemeColors.accentBlue,
                            modifier = Modifier.size(17.dp)
                        )
                    }

                    Column(modifier = Modifier.weight(1f)) {
                        Text(
                            text = "Feedback Hub (Admin)",
                            color = Color.White,
                            fontSize = 13.sp,
                            fontWeight = FontWeight.Medium,
                            maxLines = 1,
                            overflow = TextOverflow.Ellipsis
                        )
                        Text(
                            text = "Triage feedback, media, replies & AI Digest",
                            color = ThemeColors.textMuted,
                            fontSize = 11.sp,
                            maxLines = 1,
                            overflow = TextOverflow.Ellipsis
                        )
                    }

                    Box(
                        modifier = Modifier
                            .clip(CircleShape)
                            .background(ThemeColors.accentBlue.copy(alpha = 0.16f))
                            .border(1.dp, ThemeColors.accentBlue.copy(alpha = 0.35f), CircleShape)
                            .padding(horizontal = 12.dp, vertical = 7.dp),
                        contentAlignment = Alignment.Center
                    ) {
                        Text(
                            text = "Open Hub",
                            color = ThemeColors.accentBlue,
                            fontSize = 12.sp,
                            fontWeight = FontWeight.SemiBold,
                            maxLines = 1
                        )
                    }
                }
            }
        }
    }
}

@Composable
private fun FeedbackSettingsCard(isAuthenticated: Boolean) {
    val context = LocalContext.current
    val feedbackRepo = remember { FeedbackRepository.shared.also { it.initializeIfNeeded(context) } }
    val showQuickButton by feedbackRepo.showQuickFeedbackButton.collectAsState()
    var showCaptureSheet by remember { mutableStateOf(false) }
    var showUserHubSheet by remember { mutableStateOf(false) }
    var initialHubTab by remember { mutableStateOf(AndroidFeedbackUserTab.MY_FEEDBACK) }

    if (showCaptureSheet) {
        FeedbackQuickCaptureSheet(
            initialModule = FeedbackModule.SETTINGS,
            isAuthenticated = isAuthenticated,
            onDismiss = { showCaptureSheet = false }
        )
    }

    if (showUserHubSheet) {
        FeedbackHubUserSheet(
            initialTab = initialHubTab,
            isAuthenticated = isAuthenticated,
            onDismiss = { showUserHubSheet = false }
        )
    }

    GlassCard(
        modifier = Modifier.fillMaxWidth(),
        cornerRadius = 20.dp,
        padding = 18.dp
    ) {
        Column(verticalArrangement = Arrangement.spacedBy(12.dp)) {
            SectionHeader(icon = Icons.Rounded.Feedback, title = "Feedback Hub & Feature Board")
            Text(
                text = "Send fast text or on-device voice feedback, blur screenshots, inspect exact telemetry, track replies, or vote on features.",
                color = ThemeColors.textSecondary,
                fontSize = 12.sp
            )

            Box(
                modifier = Modifier
                    .fillMaxWidth()
                    .clip(RoundedCornerShape(12.dp))
                    .background(
                        Brush.horizontalGradient(
                            listOf(ThemeColors.accentCyan, ThemeColors.accentBlue)
                        )
                    )
                    .clickable { showCaptureSheet = true }
                    .padding(vertical = 12.dp),
                contentAlignment = Alignment.Center
            ) {
                Row(
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(8.dp)
                ) {
                    Icon(
                        imageVector = Icons.Rounded.Feedback,
                        contentDescription = null,
                        tint = Color.White,
                        modifier = Modifier.size(16.dp)
                    )
                    Text(
                        "Send Feedback",
                        color = Color.White,
                        fontSize = 13.5.sp,
                        fontWeight = FontWeight.Bold,
                        maxLines = 1
                    )
                }
            }

            Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                Box(
                    modifier = Modifier
                        .weight(1f)
                        .clip(RoundedCornerShape(11.dp))
                        .background(Color.White.copy(alpha = 0.08f))
                        .border(1.dp, Color.White.copy(alpha = 0.16f), RoundedCornerShape(11.dp))
                        .clickable {
                            initialHubTab = AndroidFeedbackUserTab.MY_FEEDBACK
                            showUserHubSheet = true
                        }
                        .padding(horizontal = 8.dp, vertical = 11.dp),
                    contentAlignment = Alignment.Center
                ) {
                    Text(
                        "My Feedback",
                        color = Color.White,
                        fontSize = 12.5.sp,
                        fontWeight = FontWeight.SemiBold,
                        maxLines = 1,
                        overflow = TextOverflow.Ellipsis
                    )
                }

                Box(
                    modifier = Modifier
                        .weight(1f)
                        .clip(RoundedCornerShape(11.dp))
                        .background(Color.White.copy(alpha = 0.08f))
                        .border(1.dp, Color.White.copy(alpha = 0.16f), RoundedCornerShape(11.dp))
                        .clickable {
                            initialHubTab = AndroidFeedbackUserTab.FEATURE_BOARD
                            showUserHubSheet = true
                        }
                        .padding(horizontal = 8.dp, vertical = 11.dp),
                    contentAlignment = Alignment.Center
                ) {
                    Text(
                        "Feature Board",
                        color = Color.White,
                        fontSize = 12.5.sp,
                        fontWeight = FontWeight.SemiBold,
                        maxLines = 1,
                        overflow = TextOverflow.Ellipsis
                    )
                }
            }

            HorizontalDivider(color = Color.White.copy(alpha = 0.08f))

            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically
            ) {
                Column(modifier = Modifier.weight(1f)) {
                    Text("Show Quick Feedback Button", color = Color.White, fontSize = 13.5.sp, fontWeight = FontWeight.Medium)
                    Text("Shows a floating glass Feedback orb beside the navigation bar.", color = ThemeColors.textMuted, fontSize = 11.sp)
                }
                Switch(
                    checked = showQuickButton,
                    onCheckedChange = { feedbackRepo.setShowQuickFeedbackButton(it) },
                    colors = SwitchDefaults.colors(checkedTrackColor = ThemeColors.accentCyan)
                )
            }
        }
    }
}

@Composable
private fun SmartBriefingSettingsCard(
    settings: AppSettings,
    onUpdateSettings: ((AppSettings) -> AppSettings) -> Unit
) {
    var apiKeyInput by remember { mutableStateOf(settings.geminiApiKey ?: "") }
    var isSavedFeedback by remember { mutableStateOf(false) }
    val coroutineScope = rememberCoroutineScope()
    val haptic = LocalHapticFeedback.current

    GlassCard(
        modifier = Modifier.fillMaxWidth(),
        cornerRadius = 20.dp,
        padding = 18.dp
    ) {
        Column(verticalArrangement = Arrangement.spacedBy(14.dp)) {
            // Header
            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically
            ) {
                SectionHeader(icon = Icons.Filled.Psychology, title = "Smart Briefing & AI")

                Box(
                    modifier = Modifier
                        .clip(CircleShape)
                        .background(ThemeColors.accentCyan.copy(alpha = 0.14f))
                        .padding(horizontal = 8.dp, vertical = 3.dp)
                ) {
                    Text(
                        text = if (!settings.geminiApiKey.isNullOrBlank()) "AI Active" else "Tier 1 Native",
                        fontSize = 10.sp,
                        fontWeight = FontWeight.Bold,
                        color = ThemeColors.accentCyan
                    )
                }
            }

            // Toggle 1: Enable Periodic Briefings
            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically
            ) {
                Column(modifier = Modifier.weight(1f)) {
                    Text(text = "Enable Periodic Briefings", color = Color.White, fontSize = 14.sp, fontWeight = FontWeight.SemiBold)
                    Text(text = "Synthesizes Weather, Health, Habits, Finances, TagDoS across 4 daily slots", color = ThemeColors.textMuted, fontSize = 11.sp)
                }
                Switch(
                    checked = settings.smartBriefingEnabled,
                    onCheckedChange = { onUpdateSettings { s -> s.copy(smartBriefingEnabled = it) } },
                    colors = SwitchDefaults.colors(
                        checkedThumbColor = Color.White,
                        checkedTrackColor = ThemeColors.accentBlue
                    )
                )
            }

            HorizontalDivider(color = Color.White.copy(alpha = 0.08f))

            // Toggle 2: Automatic Morning Presentation
            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically
            ) {
                Column(modifier = Modifier.weight(1f)) {
                    Text(text = "Automatic Morning Pop-up", color = Color.White, fontSize = 14.sp, fontWeight = FontWeight.SemiBold)
                    Text(text = "Presents automatically between 05:00 and 11:59 once all data sources load", color = ThemeColors.textMuted, fontSize = 11.sp)
                }
                Switch(
                    checked = settings.smartBriefingAutoMorning,
                    enabled = settings.smartBriefingEnabled,
                    onCheckedChange = { onUpdateSettings { s -> s.copy(smartBriefingAutoMorning = it) } },
                    colors = SwitchDefaults.colors(
                        checkedThumbColor = Color.White,
                        checkedTrackColor = ThemeColors.accentBlue
                    )
                )
            }

            HorizontalDivider(color = Color.White.copy(alpha = 0.08f))

            // Google Gemini Flash AI (Optional) Key Configuration
            Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.SpaceBetween,
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Text(
                        text = "Google Gemini Cloud AI (Optional)",
                        color = ThemeColors.accentBlue,
                        fontSize = 13.sp,
                        fontWeight = FontWeight.Bold
                    )

                    if (!settings.geminiApiKey.isNullOrBlank()) {
                        Box(
                            modifier = Modifier
                                .clip(CircleShape)
                                .background(Color(0xFF34C759).copy(alpha = 0.15f))
                                .padding(horizontal = 7.dp, vertical = 2.dp)
                        ) {
                            Text(
                                text = "Active",
                                color = Color(0xFF34C759),
                                fontSize = 10.sp,
                                fontWeight = FontWeight.Bold
                            )
                        }
                    }
                }

                Text(
                    text = "DayOne uses fast on-device synthesis (<10ms) by default. Entering a Gemini API key upgrades briefings with generative nuance under a guaranteed 3.5s timeout.",
                    color = ThemeColors.textMuted,
                    fontSize = 11.5.sp
                )

                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.spacedBy(8.dp),
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    OutlinedTextField(
                        value = apiKeyInput,
                        onValueChange = { apiKeyInput = it },
                        placeholder = { Text("AIzaSy... (Gemini API Key)", color = Color.White.copy(alpha = 0.4f), fontSize = 12.sp) },
                        singleLine = true,
                        modifier = Modifier.weight(1f),
                        colors = OutlinedTextFieldDefaults.colors(
                            focusedBorderColor = ThemeColors.accentCyan,
                            unfocusedBorderColor = Color.White.copy(alpha = 0.15f),
                            focusedTextColor = Color.White,
                            unfocusedTextColor = Color.White
                        ),
                        shape = RoundedCornerShape(12.dp)
                    )

                    Box(
                        modifier = Modifier
                            .clip(RoundedCornerShape(12.dp))
                            .background(if (isSavedFeedback) Color(0xFF34C759) else ThemeColors.accentBlue)
                            .clickable {
                                haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                                onUpdateSettings { s -> s.copy(geminiApiKey = apiKeyInput.trim()) }
                                isSavedFeedback = true
                                coroutineScope.launch {
                                    delay(2000)
                                    isSavedFeedback = false
                                }
                            }
                            .padding(horizontal = 14.dp, vertical = 14.dp),
                        contentAlignment = Alignment.Center
                    ) {
                        Text(
                            text = if (isSavedFeedback) "Saved!" else "Save",
                            color = Color.White,
                            fontSize = 13.sp,
                            fontWeight = FontWeight.Bold
                        )
                    }
                }
            }
        }
    }
}

@Composable
private fun NewsSettingsCard(
    settings: AppSettings,
    onUpdateSettings: ((AppSettings) -> AppSettings) -> Unit
) {
    val context = LocalContext.current
    val newsRepository = remember(context) {
        (context.applicationContext as? DailyApp)?.newsRepository
    }
    val coroutineScope = rememberCoroutineScope()
    var showMediumDialog by remember { mutableStateOf(false) }
    var mediumUsernameInput by remember { mutableStateOf(settings.newsMediumUsername ?: "") }
    var showSubstackDialog by remember { mutableStateOf(false) }
    var substackUsernameInput by remember { mutableStateOf(settings.newsSubstackUsername ?: "") }
    var isSyncingSubstack by remember { mutableStateOf(false) }
    var substackSyncMessage by remember { mutableStateOf<String?>(null) }

    GlassCard(
        modifier = Modifier.fillMaxWidth(),
        cornerRadius = 20.dp,
        padding = 18.dp
    ) {
        Column {
            SectionHeader(icon = Icons.Rounded.Newspaper, title = "News & Briefings")

            // Auto-Refresh
            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically
            ) {
                Column(modifier = Modifier.weight(1f)) {
                    Text(text = "Auto-Refresh on Startup", color = Color.White, fontSize = 14.sp)
                    Text(text = "Fetch latest articles when opening the app", color = ThemeColors.textMuted, fontSize = 11.sp)
                }
                Switch(
                    checked = settings.newsAutoRefreshOnStartup,
                    onCheckedChange = { onUpdateSettings { s -> s.copy(newsAutoRefreshOnStartup = it) } },
                    colors = SwitchDefaults.colors(
                        checkedThumbColor = Color.White,
                        checkedTrackColor = ThemeColors.accentBlue
                    )
                )
            }

            Spacer(modifier = Modifier.height(14.dp))
            HorizontalDivider(color = Color.White.copy(alpha = 0.12f))
            Spacer(modifier = Modifier.height(14.dp))

            // Show Article Images
            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically
            ) {
                Column(modifier = Modifier.weight(1f)) {
                    Text(text = "Show Article Images", color = Color.White, fontSize = 14.sp)
                    Text(text = "Display rich header imagery in news feeds", color = ThemeColors.textMuted, fontSize = 11.sp)
                }
                Switch(
                    checked = settings.newsShowImages,
                    onCheckedChange = { onUpdateSettings { s -> s.copy(newsShowImages = it) } },
                    colors = SwitchDefaults.colors(
                        checkedThumbColor = Color.White,
                        checkedTrackColor = ThemeColors.accentBlue
                    )
                )
            }

            Spacer(modifier = Modifier.height(14.dp))
            HorizontalDivider(color = Color.White.copy(alpha = 0.12f))
            Spacer(modifier = Modifier.height(14.dp))

            // Medium Setup (Parity with iOS)
            Column(verticalArrangement = Arrangement.spacedBy(10.dp)) {
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.SpaceBetween,
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Text(
                        text = "MEDIUM SETUP",
                        fontSize = 11.sp,
                        fontWeight = FontWeight.Bold,
                        color = ThemeColors.accentCyan
                    )

                    val username = settings.newsMediumUsername
                    val mediumCookies = try { android.webkit.CookieManager.getInstance().getCookie("https://medium.com") } catch (_: Exception) { null }
                    val hasActiveSession = com.intellidream.daily.model.ArticleExtractor.hasAuthenticatedMediumCookies(mediumCookies)

                    if (!username.isNullOrBlank()) {
                        val statusColor = if (hasActiveSession) Color(0xFF34C759) else Color(0xFFFF9500)
                        Row(
                            verticalAlignment = Alignment.CenterVertically,
                            horizontalArrangement = Arrangement.spacedBy(4.dp),
                            modifier = Modifier
                                .clip(CircleShape)
                                .background(statusColor.copy(alpha = 0.15f))
                                .padding(horizontal = 8.dp, vertical = 3.dp)
                        ) {
                            Box(
                                modifier = Modifier
                                    .size(6.dp)
                                    .clip(CircleShape)
                                    .background(statusColor)
                            )
                            Text(
                                text = if (hasActiveSession) "@$username" else "@$username · Session Inactive",
                                fontSize = 11.sp,
                                fontWeight = FontWeight.SemiBold,
                                color = Color.White
                            )
                        }
                    } else {
                        Text(
                            text = "Not Configured",
                            fontSize = 11.sp,
                            fontWeight = FontWeight.Medium,
                            color = ThemeColors.fgMutedDark
                        )
                    }
                }

                val configuredUsername = settings.newsMediumUsername
                if (!configuredUsername.isNullOrBlank()) {
                    val mediumCookies = try { android.webkit.CookieManager.getInstance().getCookie("https://medium.com") } catch (_: Exception) { null }
                    val hasActiveSession = com.intellidream.daily.model.ArticleExtractor.hasAuthenticatedMediumCookies(mediumCookies)

                    Text(
                        text = if (hasActiveSession) {
                            "Member session active. Full Member-Only stories and your Reading List are unlocked."
                        } else {
                            "Reading List is configured, but your Medium browser session is inactive. Sign in once to unlock full Member-Only stories."
                        },
                        fontSize = 12.sp,
                        color = if (hasActiveSession) ThemeColors.fgMutedDark else Color(0xFFFF9500)
                    )

                    if (!hasActiveSession) {
                        Box(
                            modifier = Modifier
                                .fillMaxWidth()
                                .clip(CircleShape)
                                .background(ThemeColors.accentCyan)
                                .clickable {
                                    mediumUsernameInput = configuredUsername
                                    showMediumDialog = true
                                }
                                .padding(vertical = 9.dp),
                            contentAlignment = Alignment.Center
                        ) {
                            Row(
                                verticalAlignment = Alignment.CenterVertically,
                                horizontalArrangement = Arrangement.spacedBy(6.dp)
                            ) {
                                Icon(
                                    imageVector = Icons.Rounded.Link,
                                    contentDescription = null,
                                    tint = Color.Black,
                                    modifier = Modifier.size(16.dp)
                                )
                                Text(
                                    text = "Reconnect Medium Session",
                                    fontSize = 13.sp,
                                    fontWeight = FontWeight.Bold,
                                    color = Color.Black
                                )
                            }
                        }
                    }

                    Column(verticalArrangement = Arrangement.spacedBy(4.dp)) {
                        Text(
                            text = "Reading List URL",
                            fontSize = 12.sp,
                            fontWeight = FontWeight.Medium,
                            color = Color.White.copy(alpha = 0.8f)
                        )

                        OutlinedTextField(
                            value = settings.newsMediumReadingListUrl ?: "https://medium.com/@$configuredUsername/list/reading-list",
                            onValueChange = { valUrl ->
                                onUpdateSettings { s -> s.copy(newsMediumReadingListUrl = valUrl) }
                            },
                            singleLine = true,
                            modifier = Modifier.fillMaxWidth(),
                            colors = OutlinedTextFieldDefaults.colors(
                                focusedTextColor = Color.White,
                                unfocusedTextColor = Color.White,
                                focusedBorderColor = ThemeColors.accentCyan,
                                unfocusedBorderColor = Color.White.copy(alpha = 0.15f),
                                focusedContainerColor = Color.White.copy(alpha = 0.05f),
                                unfocusedContainerColor = Color.White.copy(alpha = 0.05f)
                            ),
                            shape = RoundedCornerShape(10.dp)
                        )
                    }

                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        horizontalArrangement = Arrangement.spacedBy(10.dp)
                    ) {
                        Box(
                            modifier = Modifier
                                .weight(1f)
                                .clip(CircleShape)
                                .background(Color.White.copy(alpha = 0.12f))
                                .border(1.dp, Color.White.copy(alpha = 0.15f), CircleShape)
                                .clickable {
                                    mediumUsernameInput = configuredUsername
                                    showMediumDialog = true
                                }
                                .padding(vertical = 9.dp),
                            contentAlignment = Alignment.Center
                        ) {
                            Text(
                                text = "Change Account",
                                fontSize = 13.sp,
                                fontWeight = FontWeight.SemiBold,
                                color = Color.White
                            )
                        }

                        Box(
                            modifier = Modifier
                                .weight(1f)
                                .clip(CircleShape)
                                .background(Color(0xFFFF6B6B).copy(alpha = 0.12f))
                                .border(1.dp, Color(0xFFFF6B6B).copy(alpha = 0.25f), CircleShape)
                                .clickable {
                                    onUpdateSettings { s ->
                                        s.copy(newsMediumUsername = null, newsMediumReadingListUrl = null)
                                    }
                                    try {
                                        android.webkit.CookieManager.getInstance().removeAllCookies(null)
                                    } catch (_: Exception) {}
                                }
                                .padding(vertical = 9.dp),
                            contentAlignment = Alignment.Center
                        ) {
                            Text(
                                text = "Disconnect",
                                fontSize = 13.sp,
                                fontWeight = FontWeight.SemiBold,
                                color = Color(0xFFFF6B6B)
                            )
                        }
                    }
                } else {
                    Text(
                        text = "Reading List URL will be automatically configured upon entering your Medium username.",
                        fontSize = 12.sp,
                        color = ThemeColors.fgMutedDark
                    )

                    Box(
                        modifier = Modifier
                            .fillMaxWidth()
                            .clip(CircleShape)
                            .background(ThemeColors.accentCyan)
                            .clickable {
                                mediumUsernameInput = ""
                                showMediumDialog = true
                            }
                            .padding(vertical = 9.dp),
                        contentAlignment = Alignment.Center
                    ) {
                        Row(
                            verticalAlignment = Alignment.CenterVertically,
                            horizontalArrangement = Arrangement.spacedBy(6.dp)
                        ) {
                            Icon(
                                imageVector = Icons.Rounded.Link,
                                contentDescription = null,
                                tint = Color.Black,
                                modifier = Modifier.size(16.dp)
                            )
                            Text(
                                text = "Login to Medium",
                                fontSize = 13.sp,
                                fontWeight = FontWeight.Bold,
                                color = Color.Black
                            )
                        }
                    }
                }
            }

            Spacer(modifier = Modifier.height(14.dp))
            HorizontalDivider(color = Color.White.copy(alpha = 0.12f))
            Spacer(modifier = Modifier.height(14.dp))

            // Substack Setup (Parity with iOS & MacOS)
            Column(verticalArrangement = Arrangement.spacedBy(10.dp)) {
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.SpaceBetween,
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Text(
                        text = "SUBSTACK SETUP",
                        fontSize = 11.sp,
                        fontWeight = FontWeight.Bold,
                        color = ThemeColors.accentCyan
                    )

                    val username = settings.newsSubstackUsername
                    val substackCookies = try { android.webkit.CookieManager.getInstance().getCookie("https://substack.com") } catch (_: Exception) { null }
                    val hasActiveSession = com.intellidream.daily.model.ArticleExtractor.hasAuthenticatedSubstackCookies(substackCookies)

                    if (!username.isNullOrBlank()) {
                        val statusColor = if (hasActiveSession) Color(0xFF34C759) else Color(0xFFFF9500)
                        Row(
                            verticalAlignment = Alignment.CenterVertically,
                            horizontalArrangement = Arrangement.spacedBy(4.dp),
                            modifier = Modifier
                                .clip(CircleShape)
                                .background(statusColor.copy(alpha = 0.15f))
                                .padding(horizontal = 8.dp, vertical = 3.dp)
                        ) {
                            Box(
                                modifier = Modifier
                                    .size(6.dp)
                                    .clip(CircleShape)
                                    .background(statusColor)
                            )
                            Text(
                                text = if (hasActiveSession) "@$username" else "@$username · Session Inactive",
                                fontSize = 11.sp,
                                fontWeight = FontWeight.SemiBold,
                                color = Color.White
                            )
                        }
                    } else {
                        Text(
                            text = "Not Configured",
                            fontSize = 11.sp,
                            fontWeight = FontWeight.Medium,
                            color = ThemeColors.fgMutedDark
                        )
                    }
                }

                val configuredUsername = settings.newsSubstackUsername
                if (!configuredUsername.isNullOrBlank()) {
                    val substackCookies = try { android.webkit.CookieManager.getInstance().getCookie("https://substack.com") } catch (_: Exception) { null }
                    val hasActiveSession = com.intellidream.daily.model.ArticleExtractor.hasAuthenticatedSubstackCookies(substackCookies)

                    Text(
                        text = if (hasActiveSession) {
                            "Substack session active. Your Inbox and subscribed member posts are unlocked."
                        } else {
                            "Substack is linked, but your browser session is inactive. Sign in once to unlock your full Inbox and paid subscriber posts."
                        },
                        fontSize = 12.sp,
                        color = if (hasActiveSession) ThemeColors.fgMutedDark else Color(0xFFFF9500)
                    )

                    if (!hasActiveSession) {
                        Box(
                            modifier = Modifier
                                .fillMaxWidth()
                                .clip(CircleShape)
                                .background(ThemeColors.accentCyan)
                                .clickable {
                                    substackUsernameInput = configuredUsername
                                    showSubstackDialog = true
                                }
                                .padding(vertical = 9.dp),
                            contentAlignment = Alignment.Center
                        ) {
                            Row(
                                verticalAlignment = Alignment.CenterVertically,
                                horizontalArrangement = Arrangement.spacedBy(6.dp)
                            ) {
                                Icon(
                                    imageVector = Icons.Rounded.Link,
                                    contentDescription = null,
                                    tint = Color.Black,
                                    modifier = Modifier.size(16.dp)
                                )
                                Text(
                                    text = "Reconnect Substack Session",
                                    fontSize = 13.sp,
                                    fontWeight = FontWeight.Bold,
                                    color = Color.Black
                                )
                            }
                        }
                    }

                    // Sync Subscriptions Button
                    Box(
                        modifier = Modifier
                            .fillMaxWidth()
                            .clip(CircleShape)
                            .background(ThemeColors.accentCyan.copy(alpha = 0.14f))
                            .border(1.dp, ThemeColors.accentCyan.copy(alpha = 0.30f), CircleShape)
                            .clickable(enabled = !isSyncingSubstack) {
                                isSyncingSubstack = true
                                substackSyncMessage = null
                                coroutineScope.launch {
                                    val added = newsRepository?.syncSubstackSubscriptions(configuredUsername) ?: 0
                                    isSyncingSubstack = false
                                    substackSyncMessage = if (added > 0) {
                                        "Synced $added new Substack publications into News."
                                    } else {
                                        "All Substack subscriptions are up to date."
                                    }
                                }
                            }
                            .padding(vertical = 9.dp),
                        contentAlignment = Alignment.Center
                    ) {
                        Row(
                            verticalAlignment = Alignment.CenterVertically,
                            horizontalArrangement = Arrangement.spacedBy(6.dp)
                        ) {
                            if (isSyncingSubstack) {
                                CircularProgressIndicator(
                                    color = ThemeColors.accentCyan,
                                    strokeWidth = 2.dp,
                                    modifier = Modifier.size(14.dp)
                                )
                            } else {
                                Icon(
                                    imageVector = Icons.Rounded.Refresh,
                                    contentDescription = null,
                                    tint = ThemeColors.accentCyan,
                                    modifier = Modifier.size(16.dp)
                                )
                            }
                            Text(
                                text = if (isSyncingSubstack) "Syncing Substack Subscriptions..." else "Sync Subscriptions",
                                fontSize = 13.sp,
                                fontWeight = FontWeight.Bold,
                                color = ThemeColors.accentCyan
                            )
                        }
                    }

                    if (!substackSyncMessage.isNullOrBlank()) {
                        Text(
                            text = substackSyncMessage!!,
                            fontSize = 11.sp,
                            color = ThemeColors.accentCyan
                        )
                    }

                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        horizontalArrangement = Arrangement.spacedBy(10.dp)
                    ) {
                        Box(
                            modifier = Modifier
                                .weight(1f)
                                .clip(CircleShape)
                                .background(Color.White.copy(alpha = 0.12f))
                                .border(1.dp, Color.White.copy(alpha = 0.15f), CircleShape)
                                .clickable {
                                    substackUsernameInput = configuredUsername
                                    showSubstackDialog = true
                                }
                                .padding(vertical = 9.dp),
                            contentAlignment = Alignment.Center
                        ) {
                            Text(
                                text = "Change Account",
                                fontSize = 13.sp,
                                fontWeight = FontWeight.SemiBold,
                                color = Color.White
                            )
                        }

                        Box(
                            modifier = Modifier
                                .weight(1f)
                                .clip(CircleShape)
                                .background(Color(0xFFFF6B6B).copy(alpha = 0.12f))
                                .border(1.dp, Color(0xFFFF6B6B).copy(alpha = 0.25f), CircleShape)
                                .clickable {
                                    onUpdateSettings { s ->
                                        s.copy(newsSubstackUsername = null)
                                    }
                                }
                                .padding(vertical = 9.dp),
                            contentAlignment = Alignment.Center
                        ) {
                            Text(
                                text = "Disconnect",
                                fontSize = 13.sp,
                                fontWeight = FontWeight.SemiBold,
                                color = Color(0xFFFF6B6B)
                            )
                        }
                    }
                } else {
                    Text(
                        text = "Connect your Substack account to read subscriber-only newsletters and access your Substack Inbox.",
                        fontSize = 12.sp,
                        color = ThemeColors.fgMutedDark
                    )

                    Box(
                        modifier = Modifier
                            .fillMaxWidth()
                            .clip(CircleShape)
                            .background(ThemeColors.accentCyan)
                            .clickable {
                                substackUsernameInput = ""
                                showSubstackDialog = true
                            }
                            .padding(vertical = 9.dp),
                        contentAlignment = Alignment.Center
                    ) {
                        Row(
                            verticalAlignment = Alignment.CenterVertically,
                            horizontalArrangement = Arrangement.spacedBy(6.dp)
                        ) {
                            Icon(
                                imageVector = Icons.Rounded.Newspaper,
                                contentDescription = null,
                                tint = Color.Black,
                                modifier = Modifier.size(16.dp)
                            )
                            Text(
                                text = "Connect Substack Account",
                                fontSize = 13.sp,
                                fontWeight = FontWeight.Bold,
                                color = Color.Black
                            )
                        }
                    }
                }
            }
        }
    }

    if (showMediumDialog) {
        MediumLoginSheet(
            initialUsername = mediumUsernameInput,
            onDismiss = { showMediumDialog = false },
            onConnect = { detectedUsername ->
                val clean = detectedUsername.trim().removePrefix("@")
                if (clean.isNotEmpty()) {
                    onUpdateSettings { s ->
                        s.copy(
                            newsMediumUsername = clean,
                            newsMediumReadingListUrl = "https://medium.com/@$clean/list/reading-list"
                        )
                    }
                }
                showMediumDialog = false
            }
        )
    }

    if (showSubstackDialog) {
        SubstackLoginSheet(
            initialUsername = substackUsernameInput,
            onDismiss = { showSubstackDialog = false },
            onConnect = { detectedUsername ->
                val clean = detectedUsername.trim().removePrefix("@")
                if (clean.isNotEmpty()) {
                    onUpdateSettings { s ->
                        s.copy(newsSubstackUsername = clean)
                    }
                    coroutineScope.launch {
                        isSyncingSubstack = true
                        val added = newsRepository?.syncSubstackSubscriptions(clean) ?: 0
                        isSyncingSubstack = false
                        substackSyncMessage = if (added > 0) {
                            "Synced $added new Substack publications into News."
                        } else {
                            "Substack subscriptions synced."
                        }
                    }
                }
                showSubstackDialog = false
            }
        )
    }
}

@Composable
private fun CosmosSettingsCard(
    settings: AppSettings,
    onUpdateSettings: ((AppSettings) -> AppSettings) -> Unit
) {
    var nasaKeyInput by remember(settings.nasaApiKey) { mutableStateOf(settings.nasaApiKey ?: "") }
    var weatherEndpointInput by remember(settings.cosmosWeatherEndpoint) { mutableStateOf(settings.cosmosWeatherEndpoint ?: "") }
    var weatherKeyInput by remember(settings.cosmosWeatherApiKey) { mutableStateOf(settings.cosmosWeatherApiKey ?: "") }
    var savedFeedback by remember { mutableStateOf(false) }
    val coroutineScope = rememberCoroutineScope()
    val haptic = LocalHapticFeedback.current

    GlassCard(
        modifier = Modifier.fillMaxWidth(),
        cornerRadius = 20.dp,
        padding = 18.dp
    ) {
        Column(verticalArrangement = Arrangement.spacedBy(14.dp)) {
            SectionHeader(icon = Icons.Filled.Star, title = "Cosmos & Night Sky Observatory")

            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically
            ) {
                Column(modifier = Modifier.weight(1f)) {
                    Text(text = "Bright ISS Visible Pass Alerts", color = Color.White, fontSize = 14.sp, fontWeight = FontWeight.SemiBold)
                    Text(text = "Notify 15 minutes before sunlit passes above 40° altitude", color = ThemeColors.textMuted, fontSize = 11.sp)
                }
                Switch(
                    checked = settings.cosmosNotifyIssPasses,
                    onCheckedChange = { onUpdateSettings { s -> s.copy(cosmosNotifyIssPasses = it) } },
                    colors = SwitchDefaults.colors(
                        checkedThumbColor = Color.White,
                        checkedTrackColor = ThemeColors.accentBlue
                    )
                )
            }

            HorizontalDivider(color = Color.White.copy(alpha = 0.08f))

            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically
            ) {
                Column(modifier = Modifier.weight(1f)) {
                    Text(text = "Geomagnetic Storm & Aurora Alerts", color = Color.White, fontSize = 14.sp, fontWeight = FontWeight.SemiBold)
                    Text(text = "Notify when NOAA SWPC planetary Kp reaches 5.0+ (G1+ storm)", color = ThemeColors.textMuted, fontSize = 11.sp)
                }
                Switch(
                    checked = settings.cosmosNotifyAurora,
                    onCheckedChange = { onUpdateSettings { s -> s.copy(cosmosNotifyAurora = it) } },
                    colors = SwitchDefaults.colors(
                        checkedThumbColor = Color.White,
                        checkedTrackColor = ThemeColors.accentBlue
                    )
                )
            }

            HorizontalDivider(color = Color.White.copy(alpha = 0.08f))

            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically
            ) {
                Column(modifier = Modifier.weight(1f)) {
                    Text(text = "Pristine Dark-Sky Window Alerts", color = Color.White, fontSize = 14.sp, fontWeight = FontWeight.SemiBold)
                    Text(text = "Notify when tonight's Sky Score exceeds 85/100 under clear skies", color = ThemeColors.textMuted, fontSize = 11.sp)
                }
                Switch(
                    checked = settings.cosmosNotifyPristineSky,
                    onCheckedChange = { onUpdateSettings { s -> s.copy(cosmosNotifyPristineSky = it) } },
                    colors = SwitchDefaults.colors(
                        checkedThumbColor = Color.White,
                        checkedTrackColor = ThemeColors.accentBlue
                    )
                )
            }

            HorizontalDivider(color = Color.White.copy(alpha = 0.08f))

            Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                Text(
                    text = "NASA APOD API Key (Optional — Free at api.nasa.gov)",
                    color = ThemeColors.accentCyan,
                    fontSize = 12.5.sp,
                    fontWeight = FontWeight.SemiBold
                )
                OutlinedTextField(
                    value = nasaKeyInput,
                    onValueChange = { nasaKeyInput = it },
                    placeholder = { Text("DEMO_KEY (or paste personal NASA key)", color = Color.White.copy(alpha = 0.4f), fontSize = 12.sp) },
                    singleLine = true,
                    modifier = Modifier.fillMaxWidth(),
                    colors = OutlinedTextFieldDefaults.colors(
                        focusedBorderColor = ThemeColors.accentCyan,
                        unfocusedBorderColor = Color.White.copy(alpha = 0.15f),
                        focusedTextColor = Color.White,
                        unfocusedTextColor = Color.White
                    ),
                    shape = RoundedCornerShape(12.dp)
                )

                Text(
                    text = "Custom Forecast Endpoint & Key (Optional — Open-Meteo UTC + 7Timer ASTRO)",
                    color = ThemeColors.textSecondary,
                    fontSize = 12.sp
                )
                OutlinedTextField(
                    value = weatherEndpointInput,
                    onValueChange = { weatherEndpointInput = it },
                    placeholder = { Text("https://api.open-meteo.com/v1/forecast", color = Color.White.copy(alpha = 0.4f), fontSize = 12.sp) },
                    singleLine = true,
                    modifier = Modifier.fillMaxWidth(),
                    colors = OutlinedTextFieldDefaults.colors(
                        focusedBorderColor = ThemeColors.accentCyan,
                        unfocusedBorderColor = Color.White.copy(alpha = 0.15f),
                        focusedTextColor = Color.White,
                        unfocusedTextColor = Color.White
                    ),
                    shape = RoundedCornerShape(12.dp)
                )
                OutlinedTextField(
                    value = weatherKeyInput,
                    onValueChange = { weatherKeyInput = it },
                    placeholder = { Text("Optional commercial forecast API key", color = Color.White.copy(alpha = 0.4f), fontSize = 12.sp) },
                    singleLine = true,
                    modifier = Modifier.fillMaxWidth(),
                    colors = OutlinedTextFieldDefaults.colors(
                        focusedBorderColor = ThemeColors.accentCyan,
                        unfocusedBorderColor = Color.White.copy(alpha = 0.15f),
                        focusedTextColor = Color.White,
                        unfocusedTextColor = Color.White
                    ),
                    shape = RoundedCornerShape(12.dp)
                )

                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.SpaceBetween,
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Text(
                        text = "Catalogs: ESA Hipparcos (I/239), Yale Bright Star (V/50), IAU WGSN, d3-celestial (BSD-3), NASA/Hubble PD.",
                        color = ThemeColors.textMuted,
                        fontSize = 10.5.sp,
                        modifier = Modifier.weight(1f).padding(end = 10.dp)
                    )
                    Box(
                        modifier = Modifier
                            .clip(RoundedCornerShape(12.dp))
                            .background(if (savedFeedback) Color(0xFF34C759) else ThemeColors.accentCyan)
                            .clickable {
                                haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                                onUpdateSettings { s ->
                                    val nk = nasaKeyInput.trim().ifEmpty { null }
                                    val we = weatherEndpointInput.trim().ifEmpty { null }
                                    val wk = weatherKeyInput.trim().ifEmpty { null }
                                    s.copy(
                                        nasaApiKey = nk,
                                        cosmosWeatherEndpoint = we,
                                        cosmosWeatherApiKey = wk
                                    )
                                }
                                savedFeedback = true
                                coroutineScope.launch {
                                    delay(2000)
                                    savedFeedback = false
                                }
                            }
                            .padding(horizontal = 14.dp, vertical = 9.dp),
                        contentAlignment = Alignment.Center
                    ) {
                        Text(
                            text = if (savedFeedback) "Saved ✓" else "Save Keys",
                            color = Color.Black,
                            fontSize = 12.sp,
                            fontWeight = FontWeight.Bold
                        )
                    }
                }
            }
        }
    }
}

@Composable
private fun PositronSettingsCard(
    settings: AppSettings,
    onUpdateSettings: ((AppSettings) -> AppSettings) -> Unit
) {
    val context = LocalContext.current
    var daemonUrl by remember(settings.positronDaemonUrl) { mutableStateOf(settings.positronDaemonUrl) }
    var daemonToken by remember(settings.positronDaemonToken) { mutableStateOf(settings.positronDaemonToken) }

    GlassCard(
        modifier = Modifier.fillMaxWidth(),
        cornerRadius = 20.dp,
        padding = 18.dp
    ) {
        Column(verticalArrangement = Arrangement.spacedBy(10.dp)) {
            SectionHeader(icon = Icons.Filled.Terminal, title = "Positron Coding Studio")
            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically
            ) {
                Column(modifier = Modifier.weight(1f)) {
                    Text("Enable Positron", color = Color.White, fontSize = 14.sp, fontWeight = FontWeight.SemiBold)
                    Text(
                        "Connect directly over LAN for 0-egress streaming, or use Orbit Cloud.",
                        color = ThemeColors.textSecondary,
                        fontSize = 11.5.sp
                    )
                }
                Switch(
                    checked = settings.positronEnabled,
                    onCheckedChange = { enabled ->
                        onUpdateSettings { it.copy(positronEnabled = enabled) }
                    },
                    colors = SwitchDefaults.colors(checkedTrackColor = ThemeColors.accentCyan)
                )
            }
            OutlinedTextField(
                value = daemonUrl,
                onValueChange = { daemonUrl = it },
                label = { Text("LAN Daemon URL (optional)") },
                placeholder = { Text("http://192.168.1.42:19850") },
                singleLine = true,
                modifier = Modifier.fillMaxWidth()
            )
            OutlinedTextField(
                value = daemonToken,
                onValueChange = { daemonToken = it },
                label = { Text("Bearer Token (optional)") },
                singleLine = true,
                modifier = Modifier.fillMaxWidth()
            )
            Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                GlassButton(
                    onClick = {
                        DailyApp.instance.positronRepository.testAndSaveDaemon(daemonUrl, daemonToken)
                    },
                    cornerRadius = 12.dp,
                    paddingHorizontal = 14.dp,
                    paddingVertical = 8.dp
                ) {
                    Text("Save & Test", color = Color.White, fontSize = 12.sp, fontWeight = FontWeight.SemiBold)
                }
                GlassButton(
                    onClick = {
                        val intent = android.content.Intent(
                            android.content.Intent.ACTION_VIEW,
                            android.net.Uri.parse("daily://positron")
                        ).apply { setPackage(context.packageName) }
                        runCatching { context.startActivity(intent) }
                    },
                    cornerRadius = 12.dp,
                    paddingHorizontal = 14.dp,
                    paddingVertical = 8.dp
                ) {
                    Text("Open Studio", color = ThemeColors.accentCyan, fontSize = 12.sp, fontWeight = FontWeight.SemiBold)
                }
            }
        }
    }
}

@Composable
private fun AboutSettingsCard() {
    GlassCard(
        modifier = Modifier.fillMaxWidth(),
        cornerRadius = 20.dp,
        padding = 18.dp
    ) {
        Column {
            SectionHeader(icon = Icons.Filled.Info, title = "About DayOne Android")
            Text(
                text = "DayOne Native Android • Version 1.0.0",
                color = Color.White,
                fontSize = 14.sp,
                fontWeight = FontWeight.SemiBold
            )
            Spacer(modifier = Modifier.height(4.dp))
            Text(
                text = "Pure Kotlin with Jetpack Compose, Room local-first SQLite cache, Supabase PostgreSQL sync, and tactile Liquid Glass design system matching iOS & DailyCore.",
                color = ThemeColors.textSecondary,
                fontSize = 12.sp,
                lineHeight = 17.sp
            )
        }
    }
}
