package com.intellidream.daily.presentation.habits

import androidx.compose.animation.AnimatedVisibility
import androidx.compose.animation.expandVertically
import androidx.compose.animation.fadeIn
import androidx.compose.animation.fadeOut
import androidx.compose.animation.shrinkVertically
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
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.rounded.ArrowBack
import androidx.compose.material.icons.automirrored.rounded.KeyboardArrowLeft
import androidx.compose.material.icons.automirrored.rounded.KeyboardArrowRight
import androidx.compose.material.icons.rounded.AutoAwesome
import androidx.compose.material.icons.rounded.CalendarMonth
import androidx.compose.material.icons.rounded.CalendarToday
import androidx.compose.material.icons.rounded.DeleteOutline
import androidx.compose.material.icons.rounded.Inbox
import androidx.compose.material.icons.rounded.KeyboardArrowDown
import androidx.compose.material.icons.rounded.KeyboardArrowLeft
import androidx.compose.material.icons.rounded.KeyboardArrowUp
import androidx.compose.material.icons.rounded.LocalFireDepartment
import androidx.compose.material.icons.rounded.WaterDrop
import androidx.compose.ui.graphics.Brush
import androidx.compose.material3.DatePicker
import androidx.compose.material3.DatePickerDialog
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.rememberDatePickerState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import kotlinx.coroutines.launch
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.material3.pulltorefresh.PullToRefreshBox
import androidx.compose.material3.pulltorefresh.PullToRefreshDefaults
import androidx.compose.material3.pulltorefresh.rememberPullToRefreshState
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.compose.ui.platform.LocalHapticFeedback
import com.intellidream.daily.database.HabitsRepository
import com.intellidream.daily.designsystem.DailyLiquidLoadingIndicator
import com.intellidream.daily.designsystem.GlassCard
import com.intellidream.daily.designsystem.LcarsFontFamily
import com.intellidream.daily.designsystem.LcarsSegmentedRule
import com.intellidream.daily.designsystem.LcarsSoundEngine
import com.intellidream.daily.designsystem.LocalDailySkin
import com.intellidream.daily.designsystem.LocalLcarsPalette
import com.intellidream.daily.designsystem.ThemeColors
import com.intellidream.daily.model.HabitConsistencyCell
import com.intellidream.daily.model.HabitLogRecord
import com.intellidream.daily.model.HabitTrendDay
import com.intellidream.daily.model.HabitType
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun HabitsMainView(
    repository: HabitsRepository,
    onNavigateBack: () -> Unit,
    modifier: Modifier = Modifier,
    horizontalPadding: androidx.compose.ui.unit.Dp = 20.dp
) {
    val activeHabit by repository.activeHabit.collectAsState()
    val waterGoal by repository.waterGoal.collectAsState()
    val smokesSettings by repository.smokesSettings.collectAsState()

    val waterTotalToday by repository.waterTotalToday.collectAsState()
    val smokesTotalToday by repository.smokesTotalToday.collectAsState()

    val waterLogs by repository.selectedDateWaterLogs.collectAsState()
    val smokesLogs by repository.selectedDateSmokesLogs.collectAsState()

    val waterBreakdown by repository.waterDrinkBreakdown.collectAsState()
    val smokesBreakdown by repository.smokesTypeBreakdown.collectAsState()

    val waterHistory by repository.waterSevenDayHistory.collectAsState()
    val smokesHistory by repository.smokesSevenDayHistory.collectAsState()

    val waterHeatmap by repository.waterConsistencyHeatmap.collectAsState()
    val smokesHeatmap by repository.smokesConsistencyHeatmap.collectAsState()

    val smokesFinancials by repository.smokesFinancials.collectAsState()

    var showGuidanceSheet by remember { mutableStateOf(false) }
    var showDatePickerDialog by remember { mutableStateOf(false) }
    var isTimelineExpanded by remember { mutableStateOf(true) }
    var selectedHeatmapCell by remember { mutableStateOf<HabitConsistencyCell?>(null) }

    val currentLogs = if (activeHabit == HabitType.WATER) waterLogs else smokesLogs
    val isToday = repository.isSelectedDateToday()
    val dateTitle = repository.getFormattedDateTitle()

    val haptic = LocalHapticFeedback.current
    val coroutineScope = rememberCoroutineScope()
    var isRefreshing by remember { mutableStateOf(false) }
    val pullRefreshState = rememberPullToRefreshState()

    LaunchedEffect(activeHabit) {
        repository.syncLogs()
    }

    val habitIndex = if (activeHabit == HabitType.WATER) 0 else 1

    val isLcarsTop = LocalDailySkin.current.isLcars
    val pTop = LocalLcarsPalette.current

    PullToRefreshBox(
        isRefreshing = isRefreshing,
        onRefresh = {
            haptic.performHapticFeedback(HapticFeedbackType.LongPress)
            isRefreshing = true
            coroutineScope.launch {
                try {
                    repository.syncLogs()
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
                containerColor = if (isLcarsTop) pTop.surfaceElevated else ThemeColors.panelElevated,
                color = if (isLcarsTop) pTop.primary else ThemeColors.accentCyan
            )
        },
        modifier = modifier
            .fillMaxSize()
            .then(if (isLcarsTop) Modifier.background(Color.Black) else Modifier)
    ) {
        Column(
            modifier = Modifier
                .fillMaxSize()
                .padding(horizontal = horizontalPadding)
                .verticalScroll(rememberScrollState()),
            horizontalAlignment = Alignment.CenterHorizontally
        ) {
        // Top Header Day Navigator & Actions
        Column(
            modifier = Modifier
                .fillMaxWidth()
                .padding(vertical = 12.dp),
            verticalArrangement = Arrangement.spacedBy(if (isLcarsTop) 6.dp else 0.dp)
        ) {
            Row(
                modifier = Modifier.fillMaxWidth(),
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.SpaceBetween
            ) {
                if (isLcarsTop) {
                    val backShape = remember {
                        RoundedCornerShape(topStart = 16.dp, bottomStart = 16.dp, topEnd = 3.dp, bottomEnd = 3.dp)
                    }
                    Row(
                        modifier = Modifier
                            .height(32.dp)
                            .clip(backShape)
                            .background(pTop.primary)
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
                            tint = pTop.textOnPill,
                            modifier = Modifier.size(16.dp)
                        )
                        Text(
                            text = "BACK",
                            color = pTop.textOnPill,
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
                            .clickable(onClick = onNavigateBack),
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

                // Date Navigator
                val navShape = if (isLcarsTop) RoundedCornerShape(6.dp) else CircleShape
                val btnShape = if (isLcarsTop) RoundedCornerShape(4.dp) else CircleShape
                Row(
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(if (isLcarsTop) 6.dp else 8.dp),
                    modifier = Modifier
                        .clip(navShape)
                        .background(if (isLcarsTop) pTop.surfaceElevated else Color.White.copy(alpha = 0.06f))
                        .border(1.dp, if (isLcarsTop) pTop.secondary.copy(alpha = 0.4f) else Color.White.copy(alpha = 0.10f), navShape)
                        .padding(horizontal = if (isLcarsTop) 6.dp else 10.dp, vertical = if (isLcarsTop) 3.dp else 5.dp)
                ) {
                    Box(
                        modifier = Modifier
                            .size(if (isLcarsTop) 24.dp else 26.dp)
                            .clip(btnShape)
                            .background(if (isLcarsTop) pTop.secondary else Color.White.copy(alpha = 0.08f))
                            .clickable {
                                if (isLcarsTop) LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.TAP)
                                repository.goToPreviousDay()
                            },
                        contentAlignment = Alignment.Center
                    ) {
                        Icon(
                            imageVector = Icons.AutoMirrored.Rounded.KeyboardArrowLeft,
                            contentDescription = "Previous Day",
                            tint = if (isLcarsTop) pTop.textOnPill else Color.White,
                            modifier = Modifier.size(14.dp)
                        )
                    }

                    Row(
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(6.dp),
                        modifier = Modifier
                            .clip(btnShape)
                            .clickable {
                                if (isLcarsTop) LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.TAP)
                                showDatePickerDialog = true
                            }
                            .padding(horizontal = 6.dp, vertical = 2.dp)
                    ) {
                        Icon(
                            imageVector = Icons.Rounded.CalendarToday,
                            contentDescription = "Select Date",
                            tint = if (isLcarsTop) pTop.primary else ThemeColors.accentCyan,
                            modifier = Modifier.size(12.dp)
                        )
                        Text(
                            text = if (isLcarsTop) dateTitle.uppercase(Locale.getDefault()) else dateTitle,
                            fontFamily = if (isLcarsTop) LcarsFontFamily else null,
                            fontSize = 13.sp,
                            fontWeight = FontWeight.Bold,
                            color = if (isLcarsTop) pTop.textPrimary else Color.White
                        )
                    }

                    if (!isToday) {
                        Box(
                            modifier = Modifier
                                .clip(btnShape)
                                .background(if (isLcarsTop) pTop.primary else ThemeColors.accentCyan.copy(alpha = 0.18f))
                                .clickable {
                                    if (isLcarsTop) LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.CONFIRM)
                                    repository.goToToday()
                                }
                                .padding(horizontal = 7.dp, vertical = 3.dp)
                        ) {
                            Text(
                                text = if (isLcarsTop) "TODAY" else "Today",
                                fontFamily = if (isLcarsTop) LcarsFontFamily else null,
                                fontSize = 10.sp,
                                fontWeight = FontWeight.Bold,
                                color = if (isLcarsTop) pTop.textOnPill else ThemeColors.accentCyan
                            )
                        }

                        Box(
                            modifier = Modifier
                                .size(if (isLcarsTop) 24.dp else 26.dp)
                                .clip(btnShape)
                                .background(if (isLcarsTop) pTop.secondary else Color.White.copy(alpha = 0.08f))
                                .clickable {
                                    if (isLcarsTop) LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.TAP)
                                    repository.goToNextDay()
                                },
                            contentAlignment = Alignment.Center
                        ) {
                            Icon(
                                imageVector = Icons.AutoMirrored.Rounded.KeyboardArrowRight,
                                contentDescription = "Next Day",
                                tint = if (isLcarsTop) pTop.textOnPill else Color.White,
                                modifier = Modifier.size(14.dp)
                            )
                        }
                    } else {
                        Box(
                            modifier = Modifier.size(if (isLcarsTop) 24.dp else 26.dp),
                            contentAlignment = Alignment.Center
                        ) {
                            Icon(
                                imageVector = Icons.AutoMirrored.Rounded.KeyboardArrowRight,
                                contentDescription = null,
                                tint = if (isLcarsTop) pTop.textMuted.copy(alpha = 0.35f) else Color.White.copy(alpha = 0.2f),
                                modifier = Modifier.size(14.dp)
                            )
                        }
                    }
                }

                // Right Guidance Button
                if (isLcarsTop) {
                    val guideShape = remember {
                        RoundedCornerShape(topStart = 3.dp, bottomStart = 3.dp, topEnd = 16.dp, bottomEnd = 16.dp)
                    }
                    Row(
                        modifier = Modifier
                            .height(32.dp)
                            .clip(guideShape)
                            .background(pTop.tertiary)
                            .clickable {
                                LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.TAP)
                                showGuidanceSheet = true
                            }
                            .padding(horizontal = 10.dp),
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(4.dp)
                    ) {
                        Icon(
                            imageVector = Icons.Rounded.AutoAwesome,
                            contentDescription = "Guidance",
                            tint = pTop.textOnPill,
                            modifier = Modifier.size(14.dp)
                        )
                        Text(
                            text = "LOG",
                            fontFamily = LcarsFontFamily,
                            fontSize = 11.sp,
                            fontWeight = FontWeight.Bold,
                            color = pTop.textOnPill
                        )
                    }
                } else {
                    Box(
                        modifier = Modifier
                            .size(36.dp)
                            .clip(CircleShape)
                            .background(Color.White.copy(alpha = 0.08f))
                            .border(1.dp, Color.White.copy(alpha = 0.12f), CircleShape)
                            .clickable { showGuidanceSheet = true },
                        contentAlignment = Alignment.Center
                    ) {
                        Icon(
                            imageVector = Icons.Rounded.AutoAwesome,
                            contentDescription = "Guidance",
                            tint = ThemeColors.accentCyan,
                            modifier = Modifier.size(18.dp)
                        )
                    }
                }
            }
            if (isLcarsTop) {
                LcarsSegmentedRule(
                    palette = pTop,
                    height = 14.dp,
                    label = "LIFE SUPPORT // BIO",
                    rightEndCap = true,
                    modifier = Modifier.fillMaxWidth()
                )
            }
        }

        Spacer(modifier = Modifier.height(16.dp))

        // Habit Switcher: Bubbles vs Smokes
        val isLcars = com.intellidream.daily.designsystem.LocalDailySkin.current.isLcars
        val p = com.intellidream.daily.designsystem.LocalLcarsPalette.current
        val leftShape = remember { RoundedCornerShape(topStart = 16.dp, bottomStart = 16.dp, topEnd = 3.dp, bottomEnd = 3.dp) }
        val rightShape = remember { RoundedCornerShape(topStart = 3.dp, bottomStart = 3.dp, topEnd = 16.dp, bottomEnd = 16.dp) }
        Row(
            modifier = Modifier
                .fillMaxWidth()
                .clip(if (isLcars) RoundedCornerShape(16.dp) else CircleShape)
                .background(if (isLcars) Color.Black else Color.White.copy(alpha = 0.06f))
                .border(1.dp, if (isLcars) Color.Transparent else Color.White.copy(alpha = 0.10f), CircleShape)
                .padding(4.dp),
            horizontalArrangement = Arrangement.spacedBy(if (isLcars) 4.dp else 8.dp)
        ) {
            val isWater = activeHabit == HabitType.WATER
            Box(
                modifier = Modifier
                    .weight(1f)
                    .clip(if (isLcars) leftShape else CircleShape)
                    .then(
                        if (isLcars) {
                            Modifier
                                .background(if (isWater) p.primary else p.surfaceElevated)
                                .border(1.dp, if (isWater) Color.Transparent else p.borderSubtle, leftShape)
                        } else if (isWater) {
                            Modifier
                                .background(
                                    Brush.horizontalGradient(
                                        listOf(ThemeColors.accentBlue, ThemeColors.accentCyan)
                                    )
                                )
                                .border(1.dp, Color.White.copy(alpha = 0.35f), CircleShape)
                        } else Modifier
                    )
                    .clickable {
                        if (isLcars) com.intellidream.daily.designsystem.LcarsSoundEngine.play(com.intellidream.daily.designsystem.LcarsSoundEngine.SoundEffect.TAB)
                        repository.switchHabit(HabitType.WATER)
                    }
                    .padding(vertical = 10.dp),
                contentAlignment = Alignment.Center
            ) {
                Row(
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(6.dp)
                ) {
                    Icon(
                        imageVector = Icons.Rounded.WaterDrop,
                        contentDescription = null,
                        tint = if (isLcars) (if (isWater) p.textOnPill else p.primary) else (if (isWater) Color.White else Color.White.copy(alpha = 0.60f)),
                        modifier = Modifier.size(16.dp)
                    )
                    Text(
                        text = if (isLcars) "BUBBLES" else "Bubbles",
                        fontFamily = if (isLcars) com.intellidream.daily.designsystem.LcarsFontFamily else null,
                        fontSize = 13.sp,
                        fontWeight = FontWeight.Bold,
                        color = if (isLcars) (if (isWater) p.textOnPill else p.primary) else (if (isWater) Color.White else Color.White.copy(alpha = 0.60f))
                    )
                }
            }

            val isSmokes = activeHabit == HabitType.SMOKES
            Box(
                modifier = Modifier
                    .weight(1f)
                    .clip(if (isLcars) rightShape else CircleShape)
                    .then(
                        if (isLcars) {
                            Modifier
                                .background(if (isSmokes) p.alert else p.surfaceElevated)
                                .border(1.dp, if (isSmokes) Color.Transparent else p.borderSubtle, rightShape)
                        } else if (isSmokes) {
                            Modifier
                                .background(
                                    Brush.horizontalGradient(
                                        listOf(Color(0xFF00FFB2).copy(alpha = 0.85f), ThemeColors.accentBlue)
                                    )
                                )
                                .border(1.dp, Color.White.copy(alpha = 0.35f), CircleShape)
                        } else Modifier
                    )
                    .clickable {
                        if (isLcars) com.intellidream.daily.designsystem.LcarsSoundEngine.play(com.intellidream.daily.designsystem.LcarsSoundEngine.SoundEffect.TAB)
                        repository.switchHabit(HabitType.SMOKES)
                    }
                    .padding(vertical = 10.dp),
                contentAlignment = Alignment.Center
            ) {
                Row(
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(6.dp)
                ) {
                    Icon(
                        imageVector = Icons.Rounded.LocalFireDepartment,
                        contentDescription = null,
                        tint = if (isLcars) (if (isSmokes) p.textOnPill else p.alert) else (if (isSmokes) Color.White else Color.White.copy(alpha = 0.60f)),
                        modifier = Modifier.size(16.dp)
                    )
                    Text(
                        text = if (isLcars) "SMOKES" else "Smokes",
                        fontFamily = if (isLcars) com.intellidream.daily.designsystem.LcarsFontFamily else null,
                        fontSize = 13.sp,
                        fontWeight = FontWeight.Bold,
                        color = if (isLcars) (if (isSmokes) p.textOnPill else p.alert) else (if (isSmokes) Color.White else Color.White.copy(alpha = 0.60f))
                    )
                }
            }
        }

        Spacer(modifier = Modifier.height(16.dp))

        // Hero Visual Gauge
        if (activeHabit == HabitType.WATER) {
            WaterProgressWaveView(
                currentMl = waterTotalToday,
                goalMl = waterGoal,
                drinkBreakdown = waterBreakdown
            )
        } else {
            SmokesLungsGaugeView(
                countToday = smokesTotalToday,
                baselineCount = smokesSettings.baselineDailyCount,
                lastSmokeDate = smokesFinancials.lastSmokeDate,
                lastSmokeType = smokesFinancials.lastSmokeType,
                isToday = isToday,
                smokeBreakdown = smokesBreakdown
            )
        }

        Spacer(modifier = Modifier.height(20.dp))

        // Quick Logging Grid
        HabitQuickActionGrid(
            habitType = activeHabit,
            onLogWater = { preset, multiplier ->
                repository.logWater(preset, multiplier)
            },
            onLogCustomWater = { amount, _ ->
                repository.logWater(com.intellidream.daily.model.WaterPreset.GLASS, 1, amount)
            },
            onLogSmoke = { preset, multiplier ->
                repository.logSmoke(preset, multiplier)
            },
            onOpenCravingEmergency = {
                showGuidanceSheet = true
            }
        )

        Spacer(modifier = Modifier.height(16.dp))

        // Daily Logs Timeline (Collapsible)
        GlassCard(
            modifier = Modifier.fillMaxWidth(),
            cornerRadius = 16.dp,
            padding = 14.dp
        ) {
            Column(modifier = Modifier.fillMaxWidth()) {
                Row(
                    modifier = Modifier
                        .fillMaxWidth()
                        .clickable { isTimelineExpanded = !isTimelineExpanded },
                    horizontalArrangement = Arrangement.SpaceBetween,
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Text(
                        text = "TIMELINE (${currentLogs.size})",
                        fontSize = 11.sp,
                        fontWeight = FontWeight.Bold,
                        color = ThemeColors.textSecondary,
                        letterSpacing = 1.sp
                    )

                    Icon(
                        imageVector = if (isTimelineExpanded) Icons.Rounded.KeyboardArrowUp else Icons.Rounded.KeyboardArrowDown,
                        contentDescription = null,
                        tint = ThemeColors.textSecondary,
                        modifier = Modifier.size(18.dp)
                    )
                }

                AnimatedVisibility(
                    visible = isTimelineExpanded,
                    enter = fadeIn() + expandVertically(),
                    exit = fadeOut() + shrinkVertically()
                ) {
                    Column(
                        modifier = Modifier.padding(top = 10.dp),
                        verticalArrangement = Arrangement.spacedBy(8.dp)
                    ) {
                        if (currentLogs.isEmpty()) {
                            Row(
                                modifier = Modifier
                                    .fillMaxWidth()
                                    .padding(vertical = 16.dp),
                                horizontalArrangement = Arrangement.Center,
                                verticalAlignment = Alignment.CenterVertically
                            ) {
                                Column(
                                    horizontalAlignment = Alignment.CenterHorizontally,
                                    verticalArrangement = Arrangement.spacedBy(6.dp)
                                ) {
                                    Icon(
                                        imageVector = Icons.Rounded.Inbox,
                                        contentDescription = null,
                                        tint = ThemeColors.fgMutedDark,
                                        modifier = Modifier.size(24.dp)
                                    )
                                    Text(
                                        text = "No entries logged for this date",
                                        fontSize = 13.sp,
                                        color = ThemeColors.fgMutedDark
                                    )
                                }
                            }
                        } else {
                            val timeFormat = SimpleDateFormat("HH:mm", Locale.US)
                            currentLogs.forEach { log ->
                                Row(
                                    modifier = Modifier
                                        .fillMaxWidth()
                                        .clip(RoundedCornerShape(10.dp))
                                        .background(Color.White.copy(alpha = 0.04f))
                                        .padding(horizontal = 10.dp, vertical = 8.dp),
                                    verticalAlignment = Alignment.CenterVertically,
                                    horizontalArrangement = Arrangement.SpaceBetween
                                ) {
                                    Row(
                                        verticalAlignment = Alignment.CenterVertically,
                                        horizontalArrangement = Arrangement.spacedBy(8.dp)
                                    ) {
                                        Text(
                                            text = timeFormat.format(Date(log.loggedAt)),
                                            fontSize = 11.sp,
                                            fontWeight = FontWeight.SemiBold,
                                            color = ThemeColors.textSecondary
                                        )

                                        Box(
                                            modifier = Modifier
                                                .size(8.dp)
                                                .clip(CircleShape)
                                                .background(
                                                    Color(android.graphics.Color.parseColor(log.specificIconColorHex))
                                                )
                                        )

                                        Text(
                                            text = log.displayTitleWithMultiplier,
                                            fontSize = 13.sp,
                                            fontWeight = FontWeight.SemiBold,
                                            color = Color.White
                                        )
                                    }

                                    Row(
                                        verticalAlignment = Alignment.CenterVertically,
                                        horizontalArrangement = Arrangement.spacedBy(6.dp)
                                    ) {
                                        Text(
                                            text = if (log.habitType == "water") "+${log.value.toInt()} ml" else "+${log.value.toInt()}",
                                            fontSize = 12.sp,
                                            fontWeight = FontWeight.Bold,
                                            color = Color(android.graphics.Color.parseColor(log.specificIconColorHex))
                                        )

                                        Box(
                                            modifier = Modifier
                                                .size(28.dp)
                                                .clip(CircleShape)
                                                .background(Color.White.copy(alpha = 0.06f))
                                                .clickable { repository.deleteLog(log.id) },
                                            contentAlignment = Alignment.Center
                                        ) {
                                            Icon(
                                                imageVector = Icons.Rounded.DeleteOutline,
                                                contentDescription = "Delete",
                                                tint = Color.White.copy(alpha = 0.5f),
                                                modifier = Modifier.size(14.dp)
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

        Spacer(modifier = Modifier.height(16.dp))

        // Smokes Financial Metrics Card
        if (activeHabit == HabitType.SMOKES) {
            GlassCard(
                modifier = Modifier.fillMaxWidth(),
                cornerRadius = 16.dp,
                padding = 14.dp
            ) {
                Column(modifier = Modifier.fillMaxWidth()) {
                    Text(
                        text = "FINANCIAL & CLINICAL GAINS",
                        fontSize = 11.sp,
                        fontWeight = FontWeight.Bold,
                        color = ThemeColors.textSecondary,
                        letterSpacing = 1.sp
                    )

                    Spacer(modifier = Modifier.height(10.dp))

                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        horizontalArrangement = Arrangement.SpaceBetween
                    ) {
                        Column {
                            Text(
                                text = "MONEY SAVED",
                                fontSize = 9.sp,
                                fontWeight = FontWeight.Bold,
                                color = ThemeColors.textSecondary
                            )
                            Text(
                                text = smokesFinancials.moneySavedFormatted,
                                fontSize = 18.sp,
                                fontWeight = FontWeight.Bold,
                                color = Color(0xFF00FFB2)
                            )
                        }

                        Column {
                            Text(
                                text = "CIGS AVOIDED",
                                fontSize = 9.sp,
                                fontWeight = FontWeight.Bold,
                                color = ThemeColors.textSecondary
                            )
                            Text(
                                text = "${smokesFinancials.cigsAvoided}",
                                fontSize = 18.sp,
                                fontWeight = FontWeight.Bold,
                                color = Color.White
                            )
                        }

                        Column {
                            Text(
                                text = "LIFE REGAINED",
                                fontSize = 9.sp,
                                fontWeight = FontWeight.Bold,
                                color = ThemeColors.textSecondary
                            )
                            Text(
                                text = smokesFinancials.lifeRegainedFormatted,
                                fontSize = 18.sp,
                                fontWeight = FontWeight.Bold,
                                color = ThemeColors.accentCyan
                            )
                        }
                    }
                }
            }

            Spacer(modifier = Modifier.height(16.dp))
        }

        // 7-Day Performance Bar Chart
        val trendDays = if (activeHabit == HabitType.WATER) waterHistory else smokesHistory
        val goalValue = if (activeHabit == HabitType.WATER) waterGoal else smokesSettings.baselineDailyCount.toDouble()
        val maxTrendValue = maxOf(
            trendDays.maxOfOrNull { it.value } ?: 0.0,
            goalValue,
            1.0
        )

        GlassCard(
            modifier = Modifier.fillMaxWidth(),
            cornerRadius = 16.dp,
            padding = 14.dp
        ) {
            Column(modifier = Modifier.fillMaxWidth()) {
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.SpaceBetween,
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Column(verticalArrangement = Arrangement.spacedBy(2.dp)) {
                        Text(
                            text = "7-DAY PERFORMANCE",
                            fontSize = 11.sp,
                            fontWeight = FontWeight.Bold,
                            color = ThemeColors.textSecondary,
                            letterSpacing = 1.sp
                        )
                        Text(
                            text = if (activeHabit == HabitType.WATER) "Hydration Volume" else "Tobacco Reduction",
                            fontSize = 14.sp,
                            fontWeight = FontWeight.Bold,
                            color = Color.White
                        )
                    }

                    Row(
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(4.dp)
                    ) {
                        Box(
                            modifier = Modifier
                                .size(6.dp)
                                .clip(CircleShape)
                                .background(if (activeHabit == HabitType.WATER) ThemeColors.accentCyan else Color(0xFFFFB800))
                        )
                        Text(
                            text = if (activeHabit == HabitType.WATER) "Goal: ${goalValue.toInt()} ml" else "Limit: ${goalValue.toInt()}",
                            fontSize = 11.sp,
                            fontWeight = FontWeight.SemiBold,
                            color = ThemeColors.textSecondary
                        )
                    }
                }

                Spacer(modifier = Modifier.height(14.dp))

                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.SpaceEvenly,
                    verticalAlignment = Alignment.Bottom
                ) {
                    trendDays.forEach { day ->
                        val hasValue = day.value > 0.0
                        val barHeight = if (hasValue) {
                            ((day.value / maxTrendValue) * 90.0).dp.coerceIn(6.dp, 90.dp)
                        } else {
                            0.dp
                        }
                        val barBrush = if (activeHabit == HabitType.WATER) {
                            Brush.verticalGradient(
                                colors = listOf(ThemeColors.accentBlue, ThemeColors.accentCyan)
                            )
                        } else {
                            if (day.value <= goalValue) {
                                Brush.verticalGradient(
                                    colors = listOf(Color(0xFF00E5FF), Color(0xFF00FFB2))
                                )
                            } else {
                                Brush.verticalGradient(
                                    colors = listOf(Color(0xFFFF9500), Color(0xFFFF3B30))
                                )
                            }
                        }

                        Column(
                            horizontalAlignment = Alignment.CenterHorizontally,
                            verticalArrangement = Arrangement.spacedBy(6.dp)
                        ) {
                            val labelText = if (hasValue) "${day.value.toInt()}" else "-"

                            Text(
                                text = labelText,
                                fontSize = 9.sp,
                                fontWeight = FontWeight.Bold,
                                color = if (hasValue) (if (day.isGoalMet) Color(0xFF00FFB2) else Color.White.copy(alpha = 0.8f)) else ThemeColors.textSecondary
                            )

                            // Bar track container matching iOS 90dp height
                            Box(
                                modifier = Modifier
                                    .width(22.dp)
                                    .height(90.dp)
                                    .clip(RoundedCornerShape(6.dp))
                                    .background(Color.White.copy(alpha = 0.06f)),
                                contentAlignment = Alignment.BottomCenter
                            ) {
                                if (hasValue) {
                                    Box(
                                        modifier = Modifier
                                            .fillMaxWidth()
                                            .height(barHeight)
                                            .clip(RoundedCornerShape(6.dp))
                                            .background(barBrush)
                                    )
                                }
                            }

                            Text(
                                text = day.dayLabel,
                                fontSize = 11.sp,
                                fontWeight = FontWeight.SemiBold,
                                color = if (hasValue) Color.White else ThemeColors.textSecondary
                            )
                        }
                    }
                }
            }
        }

        Spacer(modifier = Modifier.height(16.dp))

        // 112-Day Consistency Heatmap (16 Weeks)
        val heatmapCells = if (activeHabit == HabitType.WATER) waterHeatmap else smokesHeatmap
        GlassCard(
            modifier = Modifier.fillMaxWidth(),
            cornerRadius = 16.dp,
            padding = 14.dp
        ) {
            Column(modifier = Modifier.fillMaxWidth()) {
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.SpaceBetween,
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Column(verticalArrangement = Arrangement.spacedBy(2.dp)) {
                        Text(
                            text = "112-DAY CONSISTENCY HEATMAP",
                            fontSize = 11.sp,
                            fontWeight = FontWeight.Bold,
                            color = ThemeColors.textSecondary,
                            letterSpacing = 1.sp
                        )
                        Text(
                            text = if (activeHabit == HabitType.WATER) "Hydration Consistency (16 Weeks)" else "Tobacco Discipline (16 Weeks)",
                            fontSize = 13.sp,
                            fontWeight = FontWeight.Bold,
                            color = Color.White
                        )
                    }

                    // Intensity scale legend matching iOS
                    Row(
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(3.dp)
                    ) {
                        Text(
                            text = if (activeHabit == HabitType.WATER) "Less" else "Low",
                            fontSize = 9.sp,
                            color = ThemeColors.textSecondary
                        )
                        for (level in 0..4) {
                            val legendColor = if (activeHabit == HabitType.WATER) {
                                when (level) {
                                    4 -> Color(0xFF00FFB2)
                                    3 -> ThemeColors.accentBlue.copy(alpha = 0.85f)
                                    2 -> ThemeColors.accentCyan.copy(alpha = 0.55f)
                                    1 -> ThemeColors.accentCyan.copy(alpha = 0.30f)
                                    else -> Color.White.copy(alpha = 0.06f)
                                }
                            } else {
                                when (level) {
                                    4 -> Color(0xFFFF3B30)
                                    3 -> Color(0xFFFF9500)
                                    2 -> Color(0xFFFFB800)
                                    1 -> Color(0xFF00FFB2)
                                    else -> Color.White.copy(alpha = 0.06f)
                                }
                            }
                            Box(
                                modifier = Modifier
                                    .size(7.dp)
                                    .clip(RoundedCornerShape(2.dp))
                                    .background(legendColor)
                            )
                        }
                        Text(
                            text = if (activeHabit == HabitType.WATER) "More" else "High",
                            fontSize = 9.sp,
                            color = ThemeColors.textSecondary
                        )
                    }
                }

                // Interactive detail pill if cell tapped
                AnimatedVisibility(
                    visible = selectedHeatmapCell != null,
                    enter = fadeIn() + expandVertically(),
                    exit = fadeOut() + shrinkVertically()
                ) {
                    selectedHeatmapCell?.let { cell ->
                        Column {
                            Spacer(modifier = Modifier.height(10.dp))
                            Box(
                                modifier = Modifier
                                    .fillMaxWidth()
                                    .clip(RoundedCornerShape(10.dp))
                                    .background(Color.White.copy(alpha = 0.08f))
                                    .padding(horizontal = 12.dp, vertical = 8.dp)
                            ) {
                                Row(
                                    modifier = Modifier.fillMaxWidth(),
                                    horizontalArrangement = Arrangement.SpaceBetween,
                                    verticalAlignment = Alignment.CenterVertically
                                ) {
                                    Column(verticalArrangement = Arrangement.spacedBy(2.dp)) {
                                        Text(
                                            text = cell.tooltip,
                                            fontSize = 12.sp,
                                            fontWeight = FontWeight.SemiBold,
                                            color = Color.White
                                        )

                                        val statusTag = if (activeHabit == HabitType.WATER) {
                                            if (cell.isGoalMet) "Goal Met ✓" to Color(0xFF00FFB2) else "Under Goal" to ThemeColors.textSecondary
                                        } else {
                                            if (cell.value <= 0.0) {
                                                "Smoke Free ✨" to Color(0xFF00FFB2)
                                            } else if (cell.isGoalMet) {
                                                "Under Limit ✓" to Color(0xFF00FFB2)
                                            } else {
                                                "Over Limit ✕" to Color(0xFFFF3B30)
                                            }
                                        }

                                        Text(
                                            text = statusTag.first,
                                            fontSize = 11.sp,
                                            fontWeight = FontWeight.Bold,
                                            color = statusTag.second
                                        )
                                    }

                                    Box(
                                        modifier = Modifier
                                            .clip(CircleShape)
                                            .background(ThemeColors.accentCyan.copy(alpha = 0.15f))
                                            .border(1.dp, ThemeColors.accentCyan.copy(alpha = 0.35f), CircleShape)
                                            .clickable {
                                                repository.selectDate(cell.date)
                                            }
                                            .padding(horizontal = 10.dp, vertical = 5.dp)
                                    ) {
                                        Text(
                                            text = "View Day →",
                                            fontSize = 11.sp,
                                            fontWeight = FontWeight.Bold,
                                            color = ThemeColors.accentCyan
                                        )
                                    }
                                }
                            }
                        }
                    }
                }

                Spacer(modifier = Modifier.height(12.dp))

                // Heatmap Grid: 16 columns of 7 days (horizontal scroll with trailing anchor matching iOS)
                val weeks = heatmapCells.chunked(7)
                val heatmapScrollState = rememberScrollState()
                LaunchedEffect(weeks.size) {
                    if (weeks.isNotEmpty()) {
                        heatmapScrollState.scrollTo(heatmapScrollState.maxValue)
                    }
                }
                Row(
                    modifier = Modifier
                        .fillMaxWidth()
                        .horizontalScroll(heatmapScrollState)
                        .padding(vertical = 4.dp),
                    horizontalArrangement = Arrangement.spacedBy(3.5.dp)
                ) {
                    weeks.forEach { week ->
                        Column(verticalArrangement = Arrangement.spacedBy(3.5.dp)) {
                            week.forEach { cell ->
                                val cellColor = if (activeHabit == HabitType.WATER) {
                                    when (cell.intensityLevel) {
                                        4 -> Color(0xFF00FFB2)
                                        3 -> ThemeColors.accentBlue.copy(alpha = 0.85f)
                                        2 -> ThemeColors.accentCyan.copy(alpha = 0.55f)
                                        1 -> ThemeColors.accentCyan.copy(alpha = 0.30f)
                                        else -> Color.White.copy(alpha = 0.06f)
                                    }
                                } else {
                                    when (cell.intensityLevel) {
                                        4 -> Color(0xFFFF3B30)
                                        3 -> Color(0xFFFF9500)
                                        2 -> Color(0xFFFFB800)
                                        1 -> Color(0xFF00FFB2)
                                        else -> Color.White.copy(alpha = 0.06f)
                                    }
                                }

                                val isSelected = selectedHeatmapCell?.dateKey == cell.dateKey

                                Box(
                                    modifier = Modifier
                                        .size(12.dp)
                                        .clip(RoundedCornerShape(3.dp))
                                        .background(cellColor)
                                        .then(
                                            if (isSelected) Modifier.border(1.5.dp, Color.White, RoundedCornerShape(3.dp))
                                            else Modifier
                                        )
                                        .clickable {
                                            selectedHeatmapCell = if (selectedHeatmapCell?.dateKey == cell.dateKey) null else cell
                                        }
                                )
                            }
                        }
                    }
                }
            }
        }

        Spacer(modifier = Modifier.height(100.dp)) // Space for bottom navigation capsule
    }
}

    // Guidance Sheet Modal
    if (showGuidanceSheet) {
        HabitGuidanceSheet(
            initialHabit = activeHabit,
            onDismiss = { showGuidanceSheet = false }
        )
    }

    // Material 3 Date Picker Dialog
    if (showDatePickerDialog) {
        val datePickerState = rememberDatePickerState()
        DatePickerDialog(
            onDismissRequest = { showDatePickerDialog = false },
            confirmButton = {
                TextButton(
                    onClick = {
                        datePickerState.selectedDateMillis?.let { millis ->
                            repository.selectDate(millis)
                        }
                        showDatePickerDialog = false
                    }
                ) {
                    Text("Select", color = ThemeColors.accentCyan, fontWeight = FontWeight.Bold)
                }
            },
            dismissButton = {
                TextButton(onClick = { showDatePickerDialog = false }) {
                    Text("Cancel", color = ThemeColors.textSecondary)
                }
            }
        ) {
            DatePicker(state = datePickerState)
        }
    }
}
