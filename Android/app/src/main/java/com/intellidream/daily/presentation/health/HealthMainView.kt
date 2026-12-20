package com.intellidream.daily.presentation.health

import android.content.Intent
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.compose.animation.AnimatedContent
import androidx.compose.animation.core.tween
import androidx.compose.animation.fadeIn
import androidx.compose.animation.fadeOut
import androidx.compose.animation.togetherWith
import androidx.compose.ui.platform.LocalContext
import androidx.health.connect.client.HealthConnectClient
import androidx.health.connect.client.PermissionController
import com.intellidream.daily.designsystem.GlassCard
import com.intellidream.daily.designsystem.GlassIntensity
import androidx.compose.runtime.rememberCoroutineScope
import kotlinx.coroutines.launch
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.grid.GridCells
import androidx.compose.foundation.lazy.grid.LazyVerticalGrid
import androidx.compose.foundation.lazy.grid.items
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import android.app.DatePickerDialog
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.rounded.KeyboardArrowLeft
import androidx.compose.material.icons.automirrored.rounded.KeyboardArrowRight
import androidx.compose.material.icons.rounded.Bedtime
import androidx.compose.material.icons.rounded.CalendarToday
import androidx.compose.material.icons.rounded.Check
import androidx.compose.material.icons.rounded.ChevronRight
import androidx.compose.material.icons.rounded.Devices
import androidx.compose.material.icons.rounded.Edit
import androidx.compose.material.icons.rounded.Favorite
import androidx.compose.material.icons.rounded.KeyboardArrowDown
import androidx.compose.material.icons.rounded.KeyboardArrowUp
import androidx.compose.material.icons.rounded.Tune
import androidx.compose.material.icons.rounded.Watch
import androidx.compose.ui.text.style.TextOverflow
import com.intellidream.daily.designsystem.MonkeyMascotView
import com.intellidream.daily.designsystem.MonkeySize
import com.intellidream.daily.model.HealthSourceRecord
import com.intellidream.daily.model.MonkeyMood
import com.intellidream.daily.model.StressAnalysisResult
import com.intellidream.daily.model.StressLevel
import com.intellidream.daily.designsystem.DailyLiquidLoadingIndicator
import com.intellidream.daily.designsystem.LcarsFontFamily
import com.intellidream.daily.designsystem.LcarsSegmentedRule
import com.intellidream.daily.designsystem.LcarsSoundEngine
import com.intellidream.daily.designsystem.LocalDailySkin
import com.intellidream.daily.designsystem.LocalLcarsPalette
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.TextButton
import androidx.compose.material3.pulltorefresh.PullToRefreshBox
import androidx.compose.material3.pulltorefresh.PullToRefreshDefaults
import androidx.compose.material3.pulltorefresh.rememberPullToRefreshState
import androidx.compose.ui.input.nestedscroll.nestedScroll
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.compose.ui.platform.LocalHapticFeedback
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.intellidream.daily.designsystem.GlassCard
import com.intellidream.daily.designsystem.ThemeColors
import com.intellidream.daily.health.HealthDataRepository
import com.intellidream.daily.model.DeviceSource
import com.intellidream.daily.model.HealthMetricType
import com.intellidream.daily.model.HealthSubTab
import com.intellidream.daily.model.SleepSession
import java.text.SimpleDateFormat
import java.util.Calendar
import java.util.Date
import java.util.Locale
import kotlin.math.min
import kotlin.math.roundToInt

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun HealthMainView(
    repository: HealthDataRepository,
    onNavigateBack: () -> Unit,
    modifier: Modifier = Modifier,
    horizontalPadding: androidx.compose.ui.unit.Dp = 20.dp
) {
    val activeSubTab by repository.activeSubTab.collectAsStateWithLifecycle()
    val selectedDateMillis by repository.selectedDate.collectAsStateWithLifecycle()
    val selectedDeviceSource by repository.selectedDeviceSource.collectAsStateWithLifecycle()
    val availableSources by repository.availableSources.collectAsStateWithLifecycle()
    val configurableSources by repository.configurableSources.collectAsStateWithLifecycle()

    val context = LocalContext.current
    val coroutineScope = rememberCoroutineScope()
    var hasHealthPermissions by remember { mutableStateOf(true) }
    var showPriorityDialog by remember { mutableStateOf(false) }

    LaunchedEffect(Unit) {
        if (repository.healthConnectManager.isAvailable) {
            hasHealthPermissions = repository.healthConnectManager.hasAllPermissions()
        }
    }

    val requestPermissionsLauncher = rememberLauncherForActivityResult(
        PermissionController.createRequestPermissionResultContract()
    ) { grantedPermissions ->
        if (grantedPermissions.isNotEmpty()) {
            hasHealthPermissions = true
            repository.loadDataForSelectedDate(forceRefresh = true)
        }
    }

    val haptic = LocalHapticFeedback.current
    var isRefreshing by remember { mutableStateOf(false) }
    val pullRefreshState = rememberPullToRefreshState()

    val tabs = HealthSubTab.entries
    val currentTabIndex = tabs.indexOf(activeSubTab)

    val isLcars = LocalDailySkin.current.isLcars
    val p = LocalLcarsPalette.current

    PullToRefreshBox(
        isRefreshing = isRefreshing,
        onRefresh = {
            haptic.performHapticFeedback(HapticFeedbackType.LongPress)
            isRefreshing = true
            coroutineScope.launch {
                try {
                    repository.loadDataForSelectedDate(forceRefresh = true)
                } finally {
                    isRefreshing = false
                }
            }
        },
        state = pullRefreshState,
        indicator = {
            PullToRefreshDefaults.Indicator(
                state = pullRefreshState,
                isRefreshing = isRefreshing,
                modifier = Modifier.align(Alignment.TopCenter),
                containerColor = if (isLcars) p.surfaceElevated else ThemeColors.panelElevated,
                color = if (isLcars) p.primary else ThemeColors.accentCyan
            )
        },
        modifier = modifier
            .fillMaxSize()
            .then(
                if (isLcars) Modifier.background(Color.Black)
                else Modifier.background(ThemeColors.backgroundGradient)
            )
    ) {
        Column(modifier = Modifier.fillMaxSize()) {
            // Header Bar
            HeaderBar(
                selectedDateMillis = selectedDateMillis,
                selectedDeviceSource = selectedDeviceSource,
                availableSources = availableSources,
                hasConfigurableSources = configurableSources.isNotEmpty(),
                onNavigateBack = onNavigateBack,
                onPrevDay = { repository.prevDay() },
                onNextDay = { repository.nextDay() },
                onJumpToday = { repository.jumpToToday() },
                onSelectDate = { repository.changeDate(it) },
                onSelectSource = { repository.setDeviceFilter(it) },
                onOpenPrioritySettings = { showPriorityDialog = true },
                modifier = Modifier
                    .fillMaxWidth()
                    .padding(horizontal = horizontalPadding, vertical = 12.dp)
            )

            // Scrollable Content
            LazyColumn(
                modifier = Modifier.fillMaxSize(),
                contentPadding = PaddingValues(horizontal = horizontalPadding, vertical = 4.dp),
                verticalArrangement = Arrangement.spacedBy(16.dp)
            ) {
                // Sub-Tab Switcher
                item(key = "sub_tab_switcher") {
                    SubTabSwitcher(
                        activeTab = activeSubTab,
                        onTabSelected = { repository.setActiveSubTab(it) }
                    )
                }

                // Health Connect Permission Banner
                if (repository.healthConnectManager.isAvailable && !hasHealthPermissions) {
                    item(key = "health_connect_banner") {
                        GlassCard(
                            modifier = Modifier.fillMaxWidth(),
                            cornerRadius = 16.dp,
                            padding = 16.dp,
                            intensity = GlassIntensity.Medium
                        ) {
                            Row(
                                modifier = Modifier.fillMaxWidth(),
                                verticalAlignment = Alignment.CenterVertically,
                                horizontalArrangement = Arrangement.SpaceBetween
                            ) {
                                Row(
                                    verticalAlignment = Alignment.CenterVertically,
                                    horizontalArrangement = Arrangement.spacedBy(10.dp),
                                    modifier = Modifier.weight(1f)
                                ) {
                                    Box(
                                        modifier = Modifier
                                            .size(36.dp)
                                            .clip(CircleShape)
                                            .background(ThemeColors.accentCyan.copy(alpha = 0.16f)),
                                        contentAlignment = Alignment.Center
                                    ) {
                                        Icon(
                                            imageVector = Icons.Rounded.Favorite,
                                            contentDescription = null,
                                            tint = ThemeColors.accentCyan,
                                            modifier = Modifier.size(18.dp)
                                        )
                                    }
                                    Column {
                                        Text(
                                            text = "Sync Health Connect",
                                            fontSize = 14.sp,
                                            fontWeight = FontWeight.Bold,
                                            color = Color.White
                                        )
                                        Text(
                                            text = "Grant access to steps, heart rate & sleep",
                                            fontSize = 11.sp,
                                            color = ThemeColors.textSecondary
                                        )
                                    }
                                }

                                Box(
                                    modifier = Modifier
                                        .clip(RoundedCornerShape(10.dp))
                                        .background(ThemeColors.accentCyan.copy(alpha = 0.20f))
                                        .border(1.dp, ThemeColors.accentCyan.copy(alpha = 0.40f), RoundedCornerShape(10.dp))
                                        .clickable {
                                            try {
                                                requestPermissionsLauncher.launch(repository.healthConnectManager.requiredPermissions)
                                            } catch (_: Exception) {
                                                try {
                                                    val intent = Intent(HealthConnectClient.ACTION_HEALTH_CONNECT_SETTINGS)
                                                    context.startActivity(intent)
                                                } catch (_: Exception) {}
                                            }
                                        }
                                        .padding(horizontal = 12.dp, vertical = 8.dp),
                                    contentAlignment = Alignment.Center
                                ) {
                                    Text(
                                        text = "Grant Access",
                                        fontSize = 12.sp,
                                        fontWeight = FontWeight.Bold,
                                        color = ThemeColors.accentCyan
                                    )
                                }
                            }
                        }
                    }
                }

                // Sub-Tab Content
                item(key = "sub_tab_content") {
                    AnimatedContent(
                        targetState = activeSubTab,
                        transitionSpec = {
                            fadeIn(animationSpec = tween(220)) togetherWith fadeOut(animationSpec = tween(180))
                        },
                        label = "SubTabAnimation"
                    ) { tab ->
                        when (tab) {
                            HealthSubTab.OVERVIEW -> HealthOverviewTabContent(repository = repository)
                            HealthSubTab.READINESS -> HealthReadinessTabContent(repository = repository)
                            HealthSubTab.SLEEP -> HealthSleepTabContent(repository = repository)
                            HealthSubTab.STRESS -> HealthStressTabContent(repository = repository)
                            HealthSubTab.VITALS -> HealthVitalsTabContent(repository = repository)
                            HealthSubTab.TRENDS -> HealthTrendsTabContent(repository = repository)
                        }
                    }
                }

                // Bottom padding for capsule navigation bar
                item(key = "bottom_spacer") {
                    Spacer(modifier = Modifier.height(110.dp))
                }
            }
        }

        if (showPriorityDialog) {
            val isSavingPriorityOrder by repository.isSavingPriorityOrder.collectAsStateWithLifecycle()
            DevicePriorityDialog(
                sources = configurableSources,
                isSaving = isSavingPriorityOrder,
                onMove = { idx, dir ->
                    coroutineScope.launch { repository.moveDevicePriority(idx, dir) }
                },
                onReset = {
                    coroutineScope.launch { repository.resetDevicePriorityOrder() }
                },
                onDismiss = { showPriorityDialog = false }
            )
        }

        HealthLoadingOverlay(
            repository = repository,
            modifier = Modifier.align(Alignment.Center)
        )
    }
}

// MARK: - Header Bar

@Composable
private fun HeaderBar(
    selectedDateMillis: Long,
    selectedDeviceSource: DeviceSource?,
    availableSources: List<DeviceSource>,
    hasConfigurableSources: Boolean,
    onNavigateBack: () -> Unit,
    onPrevDay: () -> Unit,
    onNextDay: () -> Unit,
    onJumpToday: () -> Unit,
    onSelectDate: (Long) -> Unit,
    onSelectSource: (DeviceSource?) -> Unit,
    onOpenPrioritySettings: () -> Unit,
    modifier: Modifier = Modifier
) {
    val isLcars = LocalDailySkin.current.isLcars
    val p = LocalLcarsPalette.current
    Column(
        modifier = modifier,
        verticalArrangement = Arrangement.spacedBy(if (isLcars) 6.dp else 0.dp)
    ) {
        Row(
            modifier = Modifier.fillMaxWidth(),
            verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.SpaceBetween
        ) {
            // Back Button
            if (isLcars) {
                val backShape = remember {
                    RoundedCornerShape(topStart = 16.dp, bottomStart = 16.dp, topEnd = 3.dp, bottomEnd = 3.dp)
                }
                Row(
                    modifier = Modifier
                        .height(32.dp)
                        .clip(backShape)
                        .background(p.primary)
                        .clickable {
                            LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.BACK)
                            onNavigateBack()
                        }
                        .padding(horizontal = 11.dp),
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(3.dp)
                ) {
                    Icon(
                        imageVector = Icons.AutoMirrored.Rounded.KeyboardArrowLeft,
                        contentDescription = "Back",
                        tint = p.textOnPill,
                        modifier = Modifier.size(16.dp)
                    )
                    Text(
                        text = "BACK",
                        color = p.textOnPill,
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
                        .clickable { onNavigateBack() },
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

            // Centered Date Navigator
            DayNavigatorBar(
                selectedDateMillis = selectedDateMillis,
                onPrevDay = onPrevDay,
                onNextDay = onNextDay,
                onJumpToday = onJumpToday,
                onSelectDate = onSelectDate
            )

            // Device Selector Menu
            DeviceSelectorMenu(
                selectedSource = selectedDeviceSource,
                availableSources = availableSources,
                hasConfigurableSources = hasConfigurableSources,
                onSelectSource = onSelectSource,
                onOpenPrioritySettings = onOpenPrioritySettings
            )
        }
        if (isLcars) {
            LcarsSegmentedRule(
                palette = p,
                height = 14.dp,
                label = "BIOMETRICS // SICKBAY",
                rightEndCap = true,
                modifier = Modifier.fillMaxWidth()
            )
        }
    }
}

@Composable
private fun DayNavigatorBar(
    selectedDateMillis: Long,
    onPrevDay: () -> Unit,
    onNextDay: () -> Unit,
    onJumpToday: () -> Unit,
    onSelectDate: (Long) -> Unit
) {
    val context = LocalContext.current
    val isToday = isSameDay(selectedDateMillis, System.currentTimeMillis())

    val showDatePicker = {
        val cal = Calendar.getInstance().apply { timeInMillis = selectedDateMillis }
        DatePickerDialog(
            context,
            { _, year, month, dayOfMonth ->
                val newCal = Calendar.getInstance().apply {
                    set(Calendar.YEAR, year)
                    set(Calendar.MONTH, month)
                    set(Calendar.DAY_OF_MONTH, dayOfMonth)
                    set(Calendar.HOUR_OF_DAY, 12)
                    set(Calendar.MINUTE, 0)
                }
                onSelectDate(newCal.timeInMillis)
            },
            cal.get(Calendar.YEAR),
            cal.get(Calendar.MONTH),
            cal.get(Calendar.DAY_OF_MONTH)
        ).show()
    }

    val isLcars = LocalDailySkin.current.isLcars
    val p = LocalLcarsPalette.current
    val navShape = if (isLcars) RoundedCornerShape(6.dp) else CircleShape
    val btnShape = if (isLcars) RoundedCornerShape(4.dp) else CircleShape

    Row(
        verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.spacedBy(if (isLcars) 6.dp else 8.dp),
        modifier = Modifier
            .clip(navShape)
            .background(if (isLcars) p.surfaceElevated else Color.White.copy(alpha = 0.06f))
            .border(1.dp, if (isLcars) p.secondary.copy(alpha = 0.4f) else Color.White.copy(alpha = 0.1f), navShape)
            .padding(horizontal = if (isLcars) 6.dp else 10.dp, vertical = if (isLcars) 3.dp else 5.dp)
    ) {
        // Prev Day Button
        Box(
            modifier = Modifier
                .size(if (isLcars) 24.dp else 26.dp)
                .clip(btnShape)
                .background(if (isLcars) p.secondary else Color.White.copy(alpha = 0.08f))
                .clickable {
                    if (isLcars) LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.TAP)
                    onPrevDay()
                },
            contentAlignment = Alignment.Center
        ) {
            Icon(
                imageVector = Icons.AutoMirrored.Rounded.KeyboardArrowLeft,
                contentDescription = "Previous Day",
                tint = if (isLcars) p.textOnPill else Color.White,
                modifier = Modifier.size(14.dp)
            )
        }

        // Calendar Button with Icon and Date Title
        Row(
            verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.spacedBy(6.dp),
            modifier = Modifier
                .clip(btnShape)
                .clickable {
                    if (isLcars) LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.TAP)
                    showDatePicker()
                }
                .padding(horizontal = 6.dp, vertical = 2.dp)
        ) {
            Icon(
                imageVector = Icons.Rounded.CalendarToday,
                contentDescription = "Select Date",
                tint = if (isLcars) p.primary else ThemeColors.accentCyan,
                modifier = Modifier.size(12.dp)
            )

            Text(
                text = if (isLcars) formatDayTitle(selectedDateMillis).uppercase(Locale.getDefault()) else formatDayTitle(selectedDateMillis),
                fontFamily = if (isLcars) LcarsFontFamily else null,
                fontSize = 13.sp,
                fontWeight = FontWeight.Bold,
                color = if (isLcars) p.textPrimary else Color.White
            )
        }

        if (!isToday) {
            // Jump to Today
            Box(
                modifier = Modifier
                    .clip(btnShape)
                    .background(if (isLcars) p.primary else ThemeColors.accentCyan.copy(alpha = 0.18f))
                    .clickable {
                        if (isLcars) LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.CONFIRM)
                        onJumpToday()
                    }
                    .padding(horizontal = 7.dp, vertical = 3.dp)
            ) {
                Text(
                    text = if (isLcars) "TODAY" else "Today",
                    fontFamily = if (isLcars) LcarsFontFamily else null,
                    fontSize = 10.sp,
                    fontWeight = FontWeight.Bold,
                    color = if (isLcars) p.textOnPill else ThemeColors.accentCyan
                )
            }

            // Next Day Button
            Box(
                modifier = Modifier
                    .size(if (isLcars) 24.dp else 26.dp)
                    .clip(btnShape)
                    .background(if (isLcars) p.secondary else Color.White.copy(alpha = 0.08f))
                    .clickable {
                        if (isLcars) LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.TAP)
                        onNextDay()
                    },
                contentAlignment = Alignment.Center
            ) {
                Icon(
                    imageVector = Icons.AutoMirrored.Rounded.KeyboardArrowRight,
                    contentDescription = "Next Day",
                    tint = if (isLcars) p.textOnPill else Color.White,
                    modifier = Modifier.size(14.dp)
                )
            }
        } else {
            Box(
                modifier = Modifier.size(if (isLcars) 24.dp else 26.dp),
                contentAlignment = Alignment.Center
            ) {
                Icon(
                    imageVector = Icons.AutoMirrored.Rounded.KeyboardArrowRight,
                    contentDescription = null,
                    tint = if (isLcars) p.textMuted.copy(alpha = 0.35f) else Color.White.copy(alpha = 0.2f),
                    modifier = Modifier.size(14.dp)
                )
            }
        }
    }
}

@Composable
private fun DeviceSelectorMenu(
    selectedSource: DeviceSource?,
    availableSources: List<DeviceSource>,
    hasConfigurableSources: Boolean,
    onSelectSource: (DeviceSource?) -> Unit,
    onOpenPrioritySettings: () -> Unit
) {
    var expanded by remember { mutableStateOf(false) }
    val isFiltered = selectedSource != null
    val activeColor = selectedSource?.let {
        runCatching { Color(android.graphics.Color.parseColor(it.colorHex)) }.getOrNull()
    } ?: ThemeColors.accentCyan

    val isLcars = LocalDailySkin.current.isLcars
    val p = LocalLcarsPalette.current
    val srcShape = remember {
        RoundedCornerShape(topStart = 3.dp, bottomStart = 3.dp, topEnd = 16.dp, bottomEnd = 16.dp)
    }

    Box {
        if (isLcars) {
            Row(
                modifier = Modifier
                    .height(32.dp)
                    .clip(srcShape)
                    .background(if (isFiltered) p.tertiary else p.secondary)
                    .clickable {
                        LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.TAP)
                        expanded = true
                    }
                    .padding(horizontal = 10.dp),
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(4.dp)
            ) {
                Icon(
                    imageVector = if (selectedSource != null) getDeviceIcon(selectedSource.iconType) else Icons.Rounded.Devices,
                    contentDescription = "Device Selector",
                    tint = p.textOnPill,
                    modifier = Modifier.size(14.dp)
                )
                Text(
                    text = if (isFiltered) "SRC" else "ALL",
                    fontFamily = LcarsFontFamily,
                    fontSize = 11.sp,
                    fontWeight = FontWeight.Bold,
                    color = p.textOnPill
                )
            }
        } else {
            Box(
                modifier = Modifier
                    .size(36.dp)
                    .clip(CircleShape)
                    .background(if (isFiltered) activeColor.copy(alpha = 0.2f) else Color.White.copy(alpha = 0.08f))
                    .border(
                        1.dp,
                        if (isFiltered) activeColor.copy(alpha = 0.6f) else Color.White.copy(alpha = 0.12f),
                        CircleShape
                    )
                    .clickable { expanded = true },
                contentAlignment = Alignment.Center
            ) {
                Icon(
                    imageVector = if (selectedSource != null) getDeviceIcon(selectedSource.iconType) else Icons.Rounded.Devices,
                    contentDescription = "Device Selector",
                    tint = if (isFiltered) activeColor else Color.White.copy(alpha = 0.85f),
                    modifier = Modifier.size(16.dp)
                )
            }
        }

        DropdownMenu(
            expanded = expanded,
            onDismissRequest = { expanded = false },
            modifier = Modifier.background(ThemeColors.panelElevated)
        ) {
            DropdownMenuItem(
                text = { Text("All Devices", color = Color.White, fontWeight = FontWeight.SemiBold) },
                leadingIcon = {
                    Icon(
                        imageVector = Icons.Rounded.Devices,
                        contentDescription = null,
                        tint = ThemeColors.accentCyan,
                        modifier = Modifier.size(18.dp)
                    )
                },
                trailingIcon = {
                    if (selectedSource == null) {
                        Icon(Icons.Rounded.Check, contentDescription = null, tint = ThemeColors.accentCyan)
                    }
                },
                onClick = {
                    expanded = false
                    onSelectSource(null)
                }
            )

            HorizontalDivider(color = Color.White.copy(alpha = 0.1f))

            availableSources.forEach { source ->
                val sourceColor = runCatching { Color(android.graphics.Color.parseColor(source.colorHex)) }.getOrDefault(ThemeColors.accentCyan)
                DropdownMenuItem(
                    text = {
                        Row(
                            verticalAlignment = Alignment.CenterVertically,
                            horizontalArrangement = Arrangement.spacedBy(8.dp)
                        ) {
                            Box(
                                modifier = Modifier
                                    .size(8.dp)
                                    .clip(CircleShape)
                                    .background(sourceColor)
                            )
                            Text(source.displayName, color = Color.White, fontWeight = FontWeight.Medium)
                        }
                    },
                    leadingIcon = {
                        Icon(
                            imageVector = getDeviceIcon(source.iconType),
                            contentDescription = null,
                            tint = sourceColor,
                            modifier = Modifier.size(18.dp)
                        )
                    },
                    trailingIcon = {
                        if (selectedSource == source) {
                            Icon(Icons.Rounded.Check, contentDescription = null, tint = sourceColor)
                        }
                    },
                    onClick = {
                        expanded = false
                        onSelectSource(source)
                    }
                )
            }

            if (hasConfigurableSources) {
                HorizontalDivider(color = Color.White.copy(alpha = 0.1f))
                DropdownMenuItem(
                    text = {
                        Text(
                            text = "Device Priority...",
                            color = ThemeColors.accentCyan,
                            fontWeight = FontWeight.SemiBold
                        )
                    },
                    leadingIcon = {
                        Icon(
                            imageVector = Icons.Rounded.Tune,
                            contentDescription = null,
                            tint = ThemeColors.accentCyan,
                            modifier = Modifier.size(18.dp)
                        )
                    },
                    onClick = {
                        expanded = false
                        onOpenPrioritySettings()
                    }
                )
            }
        }
    }
}

@Composable
private fun DevicePriorityDialog(
    sources: List<HealthSourceRecord>,
    isSaving: Boolean,
    onMove: (Int, Int) -> Unit,
    onReset: () -> Unit,
    onDismiss: () -> Unit
) {
    val hasCustom = sources.any { it.isCustomPriority }
    AlertDialog(
        onDismissRequest = onDismiss,
        containerColor = ThemeColors.panelElevated,
        titleContentColor = Color.White,
        textContentColor = Color.White,
        title = {
            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically
            ) {
                Text(
                    text = "Device Priority",
                    fontSize = 18.sp,
                    fontWeight = FontWeight.Bold,
                    color = Color.White
                )
                if (isSaving) {
                    CircularProgressIndicator(
                        modifier = Modifier.size(16.dp),
                        strokeWidth = 2.dp,
                        color = ThemeColors.accentCyan
                    )
                } else if (hasCustom) {
                    TextButton(onClick = onReset) {
                        Text("Reset", color = ThemeColors.accentCyan, fontSize = 13.sp, fontWeight = FontWeight.Bold)
                    }
                }
            }
        },
        text = {
            Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                Text(
                    text = "Live heart rate and stress always use the newest reading from the device you are currently wearing. Priority order governs primary sleep, resting baselines, and simultaneous wear.",
                    fontSize = 12.sp,
                    color = ThemeColors.fgMutedDark
                )

                Spacer(modifier = Modifier.height(4.dp))

                sources.forEachIndexed { idx, src ->
                    val dotColor = runCatching {
                        Color(android.graphics.Color.parseColor(src.color ?: "#3897F0"))
                    }.getOrDefault(ThemeColors.accentCyan)

                    Row(
                        modifier = Modifier
                            .fillMaxWidth()
                            .clip(RoundedCornerShape(10.dp))
                            .background(Color.White.copy(alpha = 0.06f))
                            .padding(horizontal = 10.dp, vertical = 6.dp),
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
                                fontSize = 12.sp,
                                fontWeight = FontWeight.Bold,
                                color = ThemeColors.accentCyan
                            )
                            Box(
                                modifier = Modifier
                                    .size(8.dp)
                                    .clip(CircleShape)
                                    .background(dotColor)
                            )
                            Text(
                                text = src.displayName,
                                fontSize = 13.sp,
                                fontWeight = FontWeight.SemiBold,
                                color = Color.White,
                                maxLines = 1,
                                overflow = TextOverflow.Ellipsis
                            )
                        }

                        Row(verticalAlignment = Alignment.CenterVertically) {
                            IconButton(
                                onClick = { onMove(idx, -1) },
                                enabled = idx > 0 && !isSaving,
                                modifier = Modifier.size(28.dp)
                            ) {
                                Icon(
                                    imageVector = Icons.Rounded.KeyboardArrowUp,
                                    contentDescription = "Move Up",
                                    tint = if (idx > 0 && !isSaving) Color.White else Color.White.copy(alpha = 0.25f),
                                    modifier = Modifier.size(18.dp)
                                )
                            }
                            IconButton(
                                onClick = { onMove(idx, 1) },
                                enabled = idx < sources.lastIndex && !isSaving,
                                modifier = Modifier.size(28.dp)
                            ) {
                                Icon(
                                    imageVector = Icons.Rounded.KeyboardArrowDown,
                                    contentDescription = "Move Down",
                                    tint = if (idx < sources.lastIndex && !isSaving) Color.White else Color.White.copy(alpha = 0.25f),
                                    modifier = Modifier.size(18.dp)
                                )
                            }
                        }
                    }
                }
            }
        },
        confirmButton = {
            TextButton(onClick = onDismiss) {
                Text("Done", color = ThemeColors.accentCyan, fontWeight = FontWeight.Bold)
            }
        }
    )
}

// MARK: - Sub-Tab Switcher

@Composable
private fun SubTabSwitcher(
    activeTab: HealthSubTab,
    onTabSelected: (HealthSubTab) -> Unit
) {
    val isLcars = LocalDailySkin.current.isLcars
    val p = LocalLcarsPalette.current
    val lcarsTabShape = remember {
        RoundedCornerShape(topStart = 12.dp, bottomStart = 12.dp, topEnd = 3.dp, bottomEnd = 3.dp)
    }
    Row(
        modifier = Modifier
            .fillMaxWidth()
            .then(
                if (isLcars) Modifier
                else Modifier
                    .clip(CircleShape)
                    .background(Color.White.copy(alpha = 0.05f))
                    .border(1.dp, Color.White.copy(alpha = 0.08f), CircleShape)
                    .padding(4.dp)
            ),
        horizontalArrangement = Arrangement.spacedBy(4.dp)
    ) {
        HealthSubTab.entries.forEachIndexed { idx, tab ->
            val isSelected = activeTab == tab
            val tabColor = p.pillColor(idx)
            if (isLcars) {
                Row(
                    modifier = Modifier
                        .weight(1f)
                        .height(34.dp)
                        .clip(lcarsTabShape)
                        .background(if (isSelected) tabColor else p.surfaceElevated)
                        .clickable {
                            LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.TAB)
                            onTabSelected(tab)
                        },
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    if (!isSelected) {
                        Box(
                            modifier = Modifier
                                .width(4.dp)
                                .height(34.dp)
                                .background(tabColor)
                        )
                    }
                    Box(
                        modifier = Modifier.weight(1f),
                        contentAlignment = Alignment.Center
                    ) {
                        Text(
                            text = tab.shortTitle.uppercase(Locale.getDefault()),
                            fontFamily = LcarsFontFamily,
                            fontSize = 11.sp,
                            fontWeight = FontWeight.Bold,
                            maxLines = 1,
                            softWrap = false,
                            overflow = TextOverflow.Ellipsis,
                            color = if (isSelected) p.textOnPill else p.textPrimary
                        )
                    }
                }
            } else {
                Box(
                    modifier = Modifier
                        .weight(1f)
                        .clip(CircleShape)
                        .background(if (isSelected) Color.White.copy(alpha = 0.12f) else Color.Transparent)
                        .clickable { onTabSelected(tab) }
                        .padding(vertical = 8.dp),
                    contentAlignment = Alignment.Center
                ) {
                    Text(
                        text = tab.shortTitle,
                        fontSize = 11.sp,
                        fontWeight = FontWeight.SemiBold,
                        maxLines = 1,
                        softWrap = false,
                        overflow = TextOverflow.Ellipsis,
                        color = if (isSelected) Color.White else Color.White.copy(alpha = 0.6f)
                    )
                }
            }
        }
    }
}

// MARK: - Overview Section

@Composable
private fun OverviewSection(
    totalSteps: Int,
    totalActiveCalories: Double,
    averageBpm: Double,
    latestBpm: Double? = null,
    stepsSourceDevice: String? = null,
    hourlySteps: List<com.intellidream.daily.model.HourlyStepBucket>,
    primarySleep: SleepSession?,
    stressAnalysis: StressAnalysisResult?,
    readinessAnalysis: com.intellidream.daily.model.ReadinessSummary? = null,
    currentStressScore: Int,
    currentStressLevel: StressLevel,
    currentVitals: Map<HealthMetricType, com.intellidream.daily.model.VitalMetricRecord>,
    onOpenReadinessStudio: () -> Unit = {},
    onOpenSleepStudio: () -> Unit,
    onOpenStressStudio: () -> Unit
) {
    Column(verticalArrangement = Arrangement.spacedBy(16.dp)) {
        // Activity Hero Dual Rings Card
        ActivityHeroCard(
            totalSteps = totalSteps,
            totalActiveCalories = totalActiveCalories,
            averageBpm = averageBpm,
            latestBpm = latestBpm,
            stepsSourceDevice = stepsSourceDevice
        )

        // Hourly Step Cadence
        HourlyStepsHistogramView(
            totalSteps = totalSteps,
            hourlySteps = hourlySteps,
            sourceDevice = stepsSourceDevice
        )

        // Clinical Readiness Preview Card (Tap opens Readiness Studio)
        ReadinessOverviewPreviewCard(
            analysis = readinessAnalysis,
            onClick = onOpenReadinessStudio
        )

        // Sleep Preview Card (Tap opens Sleep Studio)
        if (primarySleep != null) {
            SleepOverviewPreviewCard(
                session = primarySleep,
                onClick = onOpenSleepStudio
            )
        }

        // Stress & Autonomic Tone Preview Card (Tap opens Stress Studio)
        StressOverviewPreviewCard(
            analysis = stressAnalysis,
            stressScore = currentStressScore,
            stressLevel = currentStressLevel,
            sourceName = currentVitals[HealthMetricType.STRESS]?.sourceDevice,
            onClick = onOpenStressStudio
        )

        // Primary Vitals Grid
        VitalsGrid(currentVitals = currentVitals)
    }
}

@Composable
private fun ActivityHeroCard(
    totalSteps: Int,
    totalActiveCalories: Double,
    averageBpm: Double,
    latestBpm: Double? = null,
    stepsSourceDevice: String? = null
) {
    GlassCard(
        modifier = Modifier.fillMaxWidth(),
        cornerRadius = 22.dp,
        padding = 20.dp
    ) {
        Row(
            modifier = Modifier.fillMaxWidth(),
            verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.spacedBy(20.dp)
        ) {
            // Dual Concentric Activity Rings
            Box(
                contentAlignment = Alignment.Center,
                modifier = Modifier.size(90.dp)
            ) {
                // Outer Steps Ring
                CircularProgressIndicator(
                    progress = { 1f },
                    modifier = Modifier.size(90.dp),
                    color = Color.White.copy(alpha = 0.08f),
                    strokeWidth = 10.dp
                )
                CircularProgressIndicator(
                    progress = { min(1f, totalSteps.toFloat() / 10_000f) },
                    modifier = Modifier.size(90.dp),
                    color = ThemeColors.accentCyan,
                    strokeWidth = 10.dp,
                    strokeCap = StrokeCap.Round
                )

                // Inner Calories Ring
                CircularProgressIndicator(
                    progress = { 1f },
                    modifier = Modifier.size(66.dp),
                    color = Color.White.copy(alpha = 0.05f),
                    strokeWidth = 8.dp
                )
                CircularProgressIndicator(
                    progress = { min(1f, totalActiveCalories.toFloat() / 550f) },
                    modifier = Modifier.size(66.dp),
                    color = Color(0xFFFF7043),
                    strokeWidth = 8.dp,
                    strokeCap = StrokeCap.Round
                )

                // Center Pulsing Heart
                Icon(
                    imageVector = Icons.Rounded.Favorite,
                    contentDescription = null,
                    tint = ThemeColors.accentPink,
                    modifier = Modifier.size(16.dp)
                )
            }

            Column(
                modifier = Modifier.weight(1f),
                verticalArrangement = Arrangement.spacedBy(10.dp)
            ) {
                Column(verticalArrangement = Arrangement.spacedBy(3.dp)) {
                    Row(
                        verticalAlignment = Alignment.Bottom,
                        horizontalArrangement = Arrangement.spacedBy(4.dp)
                    ) {
                        Text(
                            text = "$totalSteps",
                            fontSize = 26.sp,
                            fontWeight = FontWeight.Bold,
                            color = Color.White
                        )
                        Text(
                            text = "/ 10,000 steps",
                            fontSize = 12.sp,
                            fontWeight = FontWeight.SemiBold,
                            color = ThemeColors.fgMutedDark,
                            modifier = Modifier.padding(bottom = 3.dp)
                        )
                    }

                    if (!stepsSourceDevice.isNullOrEmpty()) {
                        DeviceOriginBadge(device = stepsSourceDevice, compact = true)
                    }
                }

                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.spacedBy(16.dp)
                ) {
                    Column(verticalArrangement = Arrangement.spacedBy(1.dp)) {
                        Text(
                            text = "Active Calories",
                            fontSize = 10.sp,
                            fontWeight = FontWeight.Medium,
                            color = ThemeColors.fgMutedDark
                        )
                        Text(
                            text = "${totalActiveCalories.roundToInt()} kcal",
                            fontSize = 14.sp,
                            fontWeight = FontWeight.Bold,
                            color = Color(0xFFFF7043)
                        )
                    }

                    Column(verticalArrangement = Arrangement.spacedBy(1.dp)) {
                        Text(
                            text = "Current BPM",
                            fontSize = 10.sp,
                            fontWeight = FontWeight.Medium,
                            color = ThemeColors.fgMutedDark
                        )
                        val displayBpm = latestBpm ?: if (averageBpm > 0) averageBpm else null
                        Text(
                            text = if (displayBpm != null && displayBpm > 0) "${displayBpm.roundToInt()} bpm" else "--",
                            fontSize = 14.sp,
                            fontWeight = FontWeight.Bold,
                            color = ThemeColors.accentPink
                        )
                    }
                }
            }
        }
    }
}

@Composable
private fun ReadinessOverviewPreviewCard(
    analysis: com.intellidream.daily.model.ReadinessSummary?,
    onClick: () -> Unit
) {
    val hasData = analysis?.hasData == true
    val score = analysis?.score ?: 0
    val statusColor = remember(analysis?.statusEnum?.colorHex, hasData) {
        if (hasData && analysis != null) {
            runCatching { Color(android.graphics.Color.parseColor(analysis.statusEnum.colorHex)) }
                .getOrDefault(ThemeColors.accentCyan)
        } else {
            ThemeColors.fgMutedDark
        }
    }

    GlassCard(
        modifier = Modifier.fillMaxWidth(),
        cornerRadius = 18.dp,
        padding = 16.dp,
        onClick = onClick
    ) {
        Row(
            modifier = Modifier.fillMaxWidth(),
            verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.SpaceBetween
        ) {
            Row(
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(12.dp),
                modifier = Modifier.weight(1f)
            ) {
                Box(
                    modifier = Modifier.size(44.dp),
                    contentAlignment = Alignment.Center
                ) {
                    CircularProgressIndicator(
                        progress = { 1f },
                        modifier = Modifier.fillMaxSize(),
                        color = Color.White.copy(alpha = 0.08f),
                        strokeWidth = 4.dp
                    )
                    if (hasData) {
                        CircularProgressIndicator(
                            progress = { (score.toFloat() / 100f).coerceIn(0f, 1f) },
                            modifier = Modifier.fillMaxSize(),
                            color = statusColor,
                            strokeWidth = 4.dp,
                            strokeCap = StrokeCap.Round
                        )
                    }
                    Text(
                        text = if (hasData) "$score" else "--",
                        fontSize = 13.5.sp,
                        fontWeight = FontWeight.Bold,
                        color = if (hasData) Color.White else ThemeColors.fgMutedDark
                    )
                }

                Column(verticalArrangement = Arrangement.spacedBy(2.dp)) {
                    Row(
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(6.dp)
                    ) {
                        Text(
                            text = "CLINICAL READINESS",
                            fontSize = 10.sp,
                            fontWeight = FontWeight.Bold,
                            color = statusColor
                        )
                        if (hasData && !analysis?.primarySourceDevice.isNullOrEmpty()) {
                            DeviceOriginBadge(device = analysis!!.primarySourceDevice!!, compact = true)
                        }
                    }
                    if (hasData && analysis != null) {
                        Text(
                            text = "${analysis.status} • ${analysis.headline}",
                            fontSize = 14.5.sp,
                            fontWeight = FontWeight.Bold,
                            color = Color.White,
                            maxLines = 1,
                            overflow = TextOverflow.Ellipsis
                        )
                        val rec = if (analysis.pillars.recovery.hasData) "${analysis.pillars.recovery.score}" else "--"
                        val slp = if (analysis.pillars.sleep.hasData) "${analysis.pillars.sleep.score}" else "--"
                        val body = if (analysis.pillars.bodyBalance.hasData) "${analysis.pillars.bodyBalance.score}" else "--"
                        Text(
                            text = "Rec $rec • Slp $slp • Body $body",
                            fontSize = 11.5.sp,
                            fontWeight = FontWeight.Medium,
                            color = ThemeColors.fgMutedDark
                        )
                    } else {
                        Text(
                            text = "Calibrating",
                            fontSize = 16.sp,
                            fontWeight = FontWeight.Bold,
                            color = Color.White
                        )
                        Text(
                            text = "Tap to inspect Recovery, Sleep & Body Balance",
                            fontSize = 11.5.sp,
                            color = ThemeColors.fgMutedDark
                        )
                    }
                }
            }

            Icon(
                imageVector = Icons.Rounded.ChevronRight,
                contentDescription = null,
                tint = ThemeColors.fgMutedDark,
                modifier = Modifier.size(18.dp)
            )
        }
    }
}

@Composable
private fun SleepOverviewPreviewCard(
    session: SleepSession,
    onClick: () -> Unit
) {
    GlassCard(
        modifier = Modifier.fillMaxWidth(),
        cornerRadius = 18.dp,
        padding = 16.dp,
        onClick = onClick
    ) {
        Row(
            modifier = Modifier.fillMaxWidth(),
            verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.SpaceBetween
        ) {
            Row(
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(12.dp)
            ) {
                Box(
                    modifier = Modifier
                        .size(42.dp)
                        .clip(CircleShape)
                        .background(ThemeColors.accentPurple.copy(alpha = 0.18f)),
                    contentAlignment = Alignment.Center
                ) {
                    Icon(
                        imageVector = Icons.Rounded.Bedtime,
                        contentDescription = null,
                        tint = ThemeColors.accentPurple,
                        modifier = Modifier.size(18.dp)
                    )
                }

                Column(verticalArrangement = Arrangement.spacedBy(2.dp)) {
                    Row(
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(8.dp)
                    ) {
                        Text(
                            text = "LAST NIGHT'S SLEEP",
                            fontSize = 10.sp,
                            fontWeight = FontWeight.Bold,
                            color = ThemeColors.accentPurple
                        )
                        if (!session.sourceDevice.isNullOrEmpty()) {
                            DeviceOriginBadge(device = session.sourceDevice, compact = true)
                        }
                    }
                    Text(
                        text = session.totalAsleepFormatted,
                        fontSize = 20.sp,
                        fontWeight = FontWeight.Bold,
                        color = Color.White
                    )
                    Text(
                        text = "${session.sleepScore} Score • ${session.sleepQualityRating}",
                        fontSize = 12.sp,
                        fontWeight = FontWeight.Medium,
                        color = ThemeColors.fgMutedDark
                    )
                }
            }

            Icon(
                imageVector = Icons.Rounded.ChevronRight,
                contentDescription = null,
                tint = ThemeColors.fgMutedDark,
                modifier = Modifier.size(18.dp)
            )
        }
    }
}

@Composable
private fun StressOverviewPreviewCard(
    analysis: StressAnalysisResult?,
    stressScore: Int,
    stressLevel: StressLevel,
    sourceName: String?,
    onClick: () -> Unit
) {
    val hasData = analysis != null || stressScore > 0
    val levelColor = if (hasData) {
        try {
            Color(android.graphics.Color.parseColor(stressLevel.hexColor))
        } catch (_: Exception) {
            ThemeColors.accentCyan
        }
    } else {
        ThemeColors.fgMutedDark
    }
    val mood = analysis?.monkeyMood ?: if (hasData) MonkeyMood.fromLevel(stressLevel) else MonkeyMood.ZEN

    GlassCard(
        modifier = Modifier.fillMaxWidth(),
        cornerRadius = 18.dp,
        padding = 16.dp,
        onClick = onClick
    ) {
        Row(
            modifier = Modifier.fillMaxWidth(),
            verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.SpaceBetween
        ) {
            Row(
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(14.dp),
                modifier = Modifier.weight(1f)
            ) {
                MonkeyMascotView(
                    mood = mood,
                    size = MonkeySize.MINI,
                    animated = false,
                    modifier = Modifier.size(44.dp)
                )

                Column(verticalArrangement = Arrangement.spacedBy(2.dp)) {
                    Row(
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(6.dp)
                    ) {
                        Text(
                            text = "STRESS & AUTONOMIC BALANCE",
                            fontSize = 10.sp,
                            fontWeight = FontWeight.Bold,
                            color = if (hasData) levelColor else ThemeColors.fgMutedDark
                        )
                        if (!sourceName.isNullOrEmpty()) {
                            DeviceOriginBadge(device = sourceName, compact = true)
                        }
                    }

                    if (hasData) {
                        Row(
                            verticalAlignment = Alignment.Bottom,
                            horizontalArrangement = Arrangement.spacedBy(6.dp)
                        ) {
                            Text(
                                text = "$stressScore",
                                fontSize = 20.sp,
                                fontWeight = FontWeight.Bold,
                                color = Color.White
                            )
                            Text(
                                text = "• ${stressLevel.displayName}",
                                fontSize = 13.sp,
                                fontWeight = FontWeight.SemiBold,
                                color = levelColor
                            )
                            Text(
                                text = "(${mood.displayName})",
                                fontSize = 11.sp,
                                fontWeight = FontWeight.Medium,
                                color = ThemeColors.fgMutedDark
                            )
                        }
                        Text(
                            text = mood.adviceQuote,
                            fontSize = 11.sp,
                            fontWeight = FontWeight.Medium,
                            color = Color.White.copy(alpha = 0.75f),
                            maxLines = 1,
                            overflow = TextOverflow.Ellipsis
                        )
                    } else {
                        Row(
                            verticalAlignment = Alignment.Bottom,
                            horizontalArrangement = Arrangement.spacedBy(6.dp)
                        ) {
                            Text(
                                text = "--",
                                fontSize = 20.sp,
                                fontWeight = FontWeight.Bold,
                                color = Color.White.copy(alpha = 0.5f)
                            )
                            Text(
                                text = "No Telemetry",
                                fontSize = 13.sp,
                                fontWeight = FontWeight.SemiBold,
                                color = ThemeColors.fgMutedDark
                            )
                        }
                        Text(
                            text = "Wear your smartwatch to track autonomic stress and HRV",
                            fontSize = 11.sp,
                            fontWeight = FontWeight.Medium,
                            color = ThemeColors.fgMutedDark,
                            maxLines = 1,
                            overflow = TextOverflow.Ellipsis
                        )
                    }
                }
            }

            Icon(
                imageVector = Icons.Rounded.ChevronRight,
                contentDescription = null,
                tint = ThemeColors.fgMutedDark,
                modifier = Modifier.size(18.dp)
            )
        }
    }
}

@Composable
private fun VitalsGrid(
    currentVitals: Map<HealthMetricType, com.intellidream.daily.model.VitalMetricRecord>
) {
    val displayedTiles = listOf(
        Pair(HealthMetricType.HEART_RATE, ThemeColors.accentPink),
        Pair(HealthMetricType.RESTING_HEART_RATE, ThemeColors.accentPink),
        Pair(HealthMetricType.HRV_SDNN, ThemeColors.accentCyan),
        Pair(HealthMetricType.OXYGEN_SATURATION, ThemeColors.accentBlue),
        Pair(HealthMetricType.RESPIRATORY_RATE, ThemeColors.accentCyan),
        Pair(HealthMetricType.BLOOD_PRESSURE_SYSTOLIC, Color(0xFFFF6666)),
        Pair(HealthMetricType.STRESS, Color(0xFFFFB300)),
        Pair(HealthMetricType.HYDRATION, ThemeColors.accentCyan),
        Pair(HealthMetricType.WEIGHT, ThemeColors.accentPurple)
    )

    fun resolveRecord(metric: HealthMetricType): com.intellidream.daily.model.VitalMetricRecord? {
        return if (metric == HealthMetricType.HRV_SDNN) {
            currentVitals[HealthMetricType.HRV_SDNN] ?: currentVitals[HealthMetricType.HRV_RMSSD]
        } else {
            currentVitals[metric]
        }
    }

    Column(verticalArrangement = Arrangement.spacedBy(12.dp)) {
        for (i in displayedTiles.indices step 2) {
            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.spacedBy(12.dp)
            ) {
                val (metric1, tint1) = displayedTiles[i]
                VitalMetricTile(
                    modifier = Modifier.weight(1f),
                    metricType = metric1,
                    record = resolveRecord(metric1),
                    tint = tint1
                )

                if (i + 1 < displayedTiles.size) {
                    val (metric2, tint2) = displayedTiles[i + 1]
                    VitalMetricTile(
                        modifier = Modifier.weight(1f),
                        metricType = metric2,
                        record = resolveRecord(metric2),
                        tint = tint2
                    )
                } else {
                    Spacer(modifier = Modifier.weight(1f))
                }
            }
        }
    }
}

// MARK: - Vitals Section

@Composable
private fun VitalsSection(
    averageBpm: Double,
    restingBpm: Double,
    minBpm: Double,
    maxBpm: Double,
    latestBpm: Double?,
    latestBpmAt: Long?,
    latestBpmSource: String?,
    intradayHeartRate: List<com.intellidream.daily.model.IntradayHeartRatePoint>,
    heartRateZones: Map<com.intellidream.daily.model.HeartRateZone, Int>,
    currentVitals: Map<HealthMetricType, com.intellidream.daily.model.VitalMetricRecord>
) {
    Column(verticalArrangement = Arrangement.spacedBy(16.dp)) {
        HeartRateCurveView(
            averageBpm = averageBpm,
            restingBpm = restingBpm,
            minBpm = minBpm,
            maxBpm = maxBpm,
            latestBpm = latestBpm,
            latestBpmAt = latestBpmAt,
            latestBpmSource = latestBpmSource,
            intradayHeartRate = intradayHeartRate,
            heartRateZones = heartRateZones
        )

        Text(
            text = "ALL SENSOR VITALS",
            fontSize = 11.sp,
            fontWeight = FontWeight.Bold,
            color = ThemeColors.accentCyan,
            modifier = Modifier.padding(start = 4.dp, top = 4.dp)
        )

        VitalsGrid(currentVitals = currentVitals)
    }
}

// Helpers
private fun formatDayTitle(dateMillis: Long): String {
    val cal = Calendar.getInstance()
    val todayStart = getMidnight(System.currentTimeMillis())
    val dateStart = getMidnight(dateMillis)

    return when (dateStart) {
        todayStart -> "Today, ${SimpleDateFormat("MMM d", Locale.getDefault()).format(Date(dateMillis))}"
        todayStart - 86400000L -> "Yesterday, ${SimpleDateFormat("MMM d", Locale.getDefault()).format(Date(dateMillis))}"
        else -> SimpleDateFormat("EEEE, MMM d", Locale.getDefault()).format(Date(dateMillis))
    }
}

private fun getMidnight(time: Long): Long {
    val cal = Calendar.getInstance().apply {
        timeInMillis = time
        set(Calendar.HOUR_OF_DAY, 0)
        set(Calendar.MINUTE, 0)
        set(Calendar.SECOND, 0)
        set(Calendar.MILLISECOND, 0)
    }
    return cal.timeInMillis
}

private fun isSameDay(time1: Long, time2: Long): Boolean = getMidnight(time1) == getMidnight(time2)

// MARK: - Scoped Per-Tab StateFlow Collectors (avoids recomposing inactive tabs & parent HealthMainView)

@Composable
private fun HealthLoadingOverlay(
    repository: HealthDataRepository,
    modifier: Modifier = Modifier
) {
    val isLoading by repository.isLoading.collectAsStateWithLifecycle()
    if (!isLoading) return
    val currentVitals by repository.currentVitals.collectAsStateWithLifecycle()
    if (currentVitals.isEmpty()) {
        DailyLiquidLoadingIndicator(
            label = "Syncing Health Telemetry...",
            modifier = modifier
        )
    }
}

@Composable
private fun HealthOverviewTabContent(repository: HealthDataRepository) {
    val totalSteps by repository.totalStepsToday.collectAsStateWithLifecycle()
    val totalActiveCalories by repository.totalActiveCalories.collectAsStateWithLifecycle()
    val averageBpm by repository.averageBpm.collectAsStateWithLifecycle()
    val latestBpm by repository.latestBpm.collectAsStateWithLifecycle()
    val stepsSourceDevice by repository.stepsSourceDevice.collectAsStateWithLifecycle()
    val hourlySteps by repository.hourlySteps.collectAsStateWithLifecycle()
    val primarySleep by repository.primarySleepSession.collectAsStateWithLifecycle()
    val stressAnalysis by repository.stressAnalysis.collectAsStateWithLifecycle()
    val readinessAnalysis by repository.readinessAnalysis.collectAsStateWithLifecycle()
    val currentStressScore by repository.currentStressScore.collectAsStateWithLifecycle()
    val currentStressLevel by repository.currentStressLevel.collectAsStateWithLifecycle()
    val currentVitals by repository.currentVitals.collectAsStateWithLifecycle()

    OverviewSection(
        totalSteps = totalSteps,
        totalActiveCalories = totalActiveCalories,
        averageBpm = averageBpm,
        latestBpm = latestBpm,
        stepsSourceDevice = stepsSourceDevice,
        hourlySteps = hourlySteps,
        primarySleep = primarySleep,
        stressAnalysis = stressAnalysis,
        readinessAnalysis = readinessAnalysis,
        currentStressScore = currentStressScore,
        currentStressLevel = currentStressLevel,
        currentVitals = currentVitals,
        onOpenReadinessStudio = { repository.setActiveSubTab(HealthSubTab.READINESS) },
        onOpenSleepStudio = { repository.setActiveSubTab(HealthSubTab.SLEEP) },
        onOpenStressStudio = { repository.setActiveSubTab(HealthSubTab.STRESS) }
    )
}

@Composable
private fun HealthReadinessTabContent(repository: HealthDataRepository) {
    val readinessAnalysis by repository.readinessAnalysis.collectAsStateWithLifecycle()
    ReadinessStudioView(readiness = readinessAnalysis)
}

@Composable
private fun HealthSleepTabContent(repository: HealthDataRepository) {
    val primarySleep by repository.primarySleepSession.collectAsStateWithLifecycle()
    val sleepVerdict by repository.sleepRecoveryVerdict.collectAsStateWithLifecycle()
    val readinessAnalysis by repository.readinessAnalysis.collectAsStateWithLifecycle()
    val sleepAIContext by repository.sleepAIContext.collectAsStateWithLifecycle()
    val sleepTips by repository.sleepActionableTips.collectAsStateWithLifecycle()
    val daytimeNaps by repository.daytimeNaps.collectAsStateWithLifecycle()

    SleepStudioView(
        session = primarySleep,
        verdict = sleepVerdict,
        readinessOverride = readinessAnalysis?.takeIf { it.hasData }?.score,
        aiContext = sleepAIContext,
        tips = sleepTips,
        daytimeNaps = daytimeNaps
    )
}

@Composable
private fun HealthStressTabContent(repository: HealthDataRepository) {
    val currentStressScore by repository.currentStressScore.collectAsStateWithLifecycle()
    val currentStressLevel by repository.currentStressLevel.collectAsStateWithLifecycle()
    val stressAnalysis by repository.stressAnalysis.collectAsStateWithLifecycle()
    val intradayStress by repository.intradayStress.collectAsStateWithLifecycle()
    val primarySleep by repository.primarySleepSession.collectAsStateWithLifecycle()
    val currentVitals by repository.currentVitals.collectAsStateWithLifecycle()

    StressStudioView(
        stressScore = currentStressScore,
        stressLevel = currentStressLevel,
        stressAnalysis = stressAnalysis,
        intradayStress = intradayStress,
        primarySleep = primarySleep,
        sourceDevice = currentVitals[HealthMetricType.STRESS]?.sourceDevice
    )
}

@Composable
private fun HealthVitalsTabContent(repository: HealthDataRepository) {
    val averageBpm by repository.averageBpm.collectAsStateWithLifecycle()
    val restingBpm by repository.restingBpm.collectAsStateWithLifecycle()
    val minBpm by repository.minBpm.collectAsStateWithLifecycle()
    val maxBpm by repository.maxBpm.collectAsStateWithLifecycle()
    val latestBpm by repository.latestBpm.collectAsStateWithLifecycle()
    val latestBpmAt by repository.latestBpmAt.collectAsStateWithLifecycle()
    val latestBpmSource by repository.latestBpmSource.collectAsStateWithLifecycle()
    val intradayHeartRate by repository.intradayHeartRate.collectAsStateWithLifecycle()
    val heartRateZones by repository.heartRateZones.collectAsStateWithLifecycle()
    val currentVitals by repository.currentVitals.collectAsStateWithLifecycle()

    VitalsSection(
        averageBpm = averageBpm,
        restingBpm = restingBpm,
        minBpm = minBpm,
        maxBpm = maxBpm,
        latestBpm = latestBpm,
        latestBpmAt = latestBpmAt,
        latestBpmSource = latestBpmSource,
        intradayHeartRate = intradayHeartRate,
        heartRateZones = heartRateZones,
        currentVitals = currentVitals
    )
}

@Composable
private fun HealthTrendsTabContent(repository: HealthDataRepository) {
    val historicalTrends by repository.historicalTrends.collectAsStateWithLifecycle()
    HealthTrendsView(historicalTrends = historicalTrends)
}
