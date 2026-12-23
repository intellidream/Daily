package com.intellidream.daily.presentation.dashboard

import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.horizontalScroll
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
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.AccountBalanceWallet
import androidx.compose.material.icons.rounded.ArrowDownward
import androidx.compose.material.icons.rounded.ArrowUpward
import androidx.compose.material.icons.rounded.Check
import androidx.compose.material.icons.rounded.CheckCircle
import androidx.compose.material.icons.rounded.Favorite
import androidx.compose.material.icons.rounded.Feed
import androidx.compose.material.icons.rounded.Settings
import androidx.compose.material.icons.rounded.Tune
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.material3.pulltorefresh.PullToRefreshBox
import androidx.compose.material3.pulltorefresh.PullToRefreshDefaults
import androidx.compose.material3.pulltorefresh.rememberPullToRefreshState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.key
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import kotlinx.coroutines.launch
import androidx.compose.ui.graphics.Color
import com.intellidream.daily.model.AstronomyService
import com.intellidream.daily.model.CelestialBody
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.compose.ui.platform.LocalConfiguration
import androidx.compose.ui.platform.LocalHapticFeedback
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.intellidream.daily.designsystem.GlassCard
import com.intellidream.daily.designsystem.GlassIntensity
import com.intellidream.daily.designsystem.ThemeColors
import com.intellidream.daily.model.AppSettings
import com.intellidream.daily.model.DashboardRow
import com.intellidream.daily.model.DashboardRowBuilder
import com.intellidream.daily.model.DashboardWidgetConfig
import com.intellidream.daily.model.DashboardWidgetSize
import com.intellidream.daily.model.DashboardWidgetType
import com.intellidream.daily.model.ensureCanonicalWidgets
import com.intellidream.daily.model.ForecastItem
import com.intellidream.daily.model.ForecastResponse
import com.intellidream.daily.model.UserProfile
import com.intellidream.daily.model.WeatherResponse
import com.intellidream.daily.presentation.briefing.SmartBriefingBottomSheet

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun DashboardView(
    userProfile: UserProfile?,
    settings: AppSettings,
    weather: WeatherResponse?,
    forecast: ForecastResponse?,
    hourlyForecasts: List<ForecastItem>,
    locationName: String,
    isWeatherLoading: Boolean,
    habitsRepository: com.intellidream.daily.database.HabitsRepository,
    healthRepository: com.intellidream.daily.health.HealthDataRepository,
    smartLedgerRepository: com.intellidream.daily.database.SmartLedgerRepository,
    financeDataRepository: com.intellidream.daily.database.FinanceDataRepository,
    tagdosRepository: com.intellidream.daily.database.TagdosRepository = com.intellidream.daily.DailyApp.instance.tagdosRepository,
    newsRepository: com.intellidream.daily.database.NewsRepository = com.intellidream.daily.DailyApp.instance.newsRepository,
    prismRepository: com.intellidream.daily.database.PrismRepository = com.intellidream.daily.DailyApp.instance.prismRepository,
    positronRepository: com.intellidream.daily.database.PositronRepository = com.intellidream.daily.DailyApp.instance.positronRepository,
    smartBriefingRepository: com.intellidream.daily.briefing.SmartBriefingRepository,
    onRefreshWeather: () -> Unit,
    onOpenCustomize: () -> Unit,
    onOpenSettings: () -> Unit,
    onUpdateSettings: ((AppSettings) -> AppSettings) -> Unit = {},
    onNavigateToHabits: () -> Unit = {},
    onNavigateToHealth: () -> Unit = {},
    onNavigateToFinances: () -> Unit = {},
    onNavigateToTagdos: () -> Unit = {},
    onNavigateToPoesis: (autoDictate: Boolean) -> Unit = {},
    onNavigateToNews: () -> Unit = {},
    onNavigateToWeather: () -> Unit = {},
    onNavigateToCosmos: () -> Unit = {},
    onNavigateToPrism: () -> Unit = {},
    onNavigateToPositron: (autoVoice: Boolean) -> Unit = {},
    onOpenConstellation: (() -> Unit)? = null,
    forceSingleColumn: Boolean = false,
    onBriefingClick: (() -> Unit)? = null,
    modifier: Modifier = Modifier
) {
    val constellationDevices by com.intellidream.daily.DailyApp.instance.orbitConstellationService.devices.collectAsStateWithLifecycle()
    val constellationConnected by com.intellidream.daily.DailyApp.instance.orbitConstellationService.isConnected.collectAsStateWithLifecycle()
    val onlineConstellationCount = remember(constellationDevices) { constellationDevices.count { it.isOnline } }
    val visibleWidgets = remember(settings.dashboardWidgets) {
        settings.ensureCanonicalWidgets().dashboardWidgets.filter { it.isVisible }
    }
    val rows = remember(visibleWidgets) {
        DashboardRowBuilder.buildRows(visibleWidgets)
    }

    var showBriefingSheet by remember { mutableStateOf(false) }

    // Real-time Cosmos calculations for dashboard card using canonical live telemetry & Bortle grid
    val cosmosLiveRepo = remember { com.intellidream.daily.DailyApp.instance.cosmosLiveRepository }
    val liveConditions by cosmosLiveRepo.stargazingConditions.collectAsStateWithLifecycle()

    // Trigger initial or location-driven Cosmos telemetry refresh
    LaunchedEffect(weather?.coord?.lat, weather?.coord?.lon) {
        val lat = weather?.coord?.lat ?: 44.4323
        val lon = weather?.coord?.lon ?: 26.1063
        cosmosLiveRepo.refreshCosmosData(lat, lon, force = false)
    }

    val cosmosData = remember(weather, liveConditions) {
        val lat = weather?.coord?.lat ?: 44.4323
        val lon = weather?.coord?.lon ?: 26.1063
        val conditions = liveConditions ?: cosmosLiveRepo.computeConditions(lat, lon, weather)
        val moon = AstronomyService.moonPhase(observerLatitude = lat, observerLongitude = lon)
        val planets = CelestialBody.majorPlanets.filter {
            AstronomyService.coordinates(it, lat, lon).isVisible
        }
        Triple(conditions, moon, planets)
    }

    val haptic = LocalHapticFeedback.current
    val coroutineScope = rememberCoroutineScope()
    var isRefreshing by remember { mutableStateOf(false) }
    val pullRefreshState = rememberPullToRefreshState()

    fun updateWidgetSize(widgetId: String, newSize: DashboardWidgetSize) {
        onUpdateSettings { s ->
            s.copy(
                dashboardWidgets = s.dashboardWidgets.map {
                    if (it.id == widgetId) it.copy(size = newSize) else it
                }
            )
        }
    }

    fun moveWidget(widgetId: String, delta: Int) {
        onUpdateSettings { s ->
            val list = s.dashboardWidgets.toMutableList()
            val index = list.indexOfFirst { it.id == widgetId }
            val target = index + delta
            if (index >= 0 && target in list.indices) {
                val item = list.removeAt(index)
                list.add(target, item)
            }
            s.copy(dashboardWidgets = list)
        }
    }

    val configuration = LocalConfiguration.current
    val isFoldableOrTablet = configuration.screenWidthDp >= 600 && !forceSingleColumn

    val renderWidget: @Composable (DashboardWidgetConfig, () -> Unit) -> Unit = { config, onLongClick ->
        DashboardWidgetRenderer(
            config = config,
            weather = weather,
            forecast = forecast,
            hourlyForecasts = hourlyForecasts,
            locationName = locationName,
            isWeatherLoading = isWeatherLoading,
            settings = settings,
            habitsRepository = habitsRepository,
            healthRepository = healthRepository,
            smartLedgerRepository = smartLedgerRepository,
            financeDataRepository = financeDataRepository,
            tagdosRepository = tagdosRepository,
            newsRepository = newsRepository,
            prismRepository = prismRepository,
            positronRepository = positronRepository,
            onRefreshWeather = onRefreshWeather,
            onNavigateToHabits = onNavigateToHabits,
            onNavigateToHealth = onNavigateToHealth,
            onNavigateToFinances = onNavigateToFinances,
            onNavigateToTagdos = onNavigateToTagdos,
            onNavigateToPoesis = onNavigateToPoesis,
            onNavigateToNews = onNavigateToNews,
            onNavigateToWeather = onNavigateToWeather,
            onNavigateToCosmos = onNavigateToCosmos,
            onNavigateToPrism = onNavigateToPrism,
            onNavigateToPositron = onNavigateToPositron,
            cosmosConditions = cosmosData.first,
            cosmosMoon = cosmosData.second,
            cosmosVisiblePlanets = cosmosData.third,
            onLongClick = onLongClick
        )
    }

    PullToRefreshBox(
        isRefreshing = isRefreshing,
        onRefresh = {
            haptic.performHapticFeedback(HapticFeedbackType.LongPress)
            isRefreshing = true
            coroutineScope.launch {
                try {
                    onRefreshWeather()
                    val lat = weather?.coord?.lat ?: 44.4323
                    val lon = weather?.coord?.lon ?: 26.1063
                    cosmosLiveRepo.refreshCosmosData(lat, lon, force = true)
                    habitsRepository.syncLogs(habitsRepository.currentUserId)
                    healthRepository.loadDataForSelectedDate(forceRefresh = true)
                    tagdosRepository.syncWithSupabase()
                    newsRepository.loadAllNews(forceRefresh = true)
                    prismRepository.syncWithSupabase(prismRepository.currentUserId)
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
                containerColor = ThemeColors.panelElevated,
                color = ThemeColors.accentCyan
            )
        },
        modifier = modifier.fillMaxSize()
    ) {
        Column(
            modifier = Modifier
                .fillMaxSize()
                .verticalScroll(rememberScrollState())
                .padding(top = 8.dp, bottom = 110.dp),
            verticalArrangement = Arrangement.spacedBy(14.dp)
        ) {
            // 1. Signature Liquid Glass Header Greeting with Live Sync Avatar, Date Badge & Actions
            HeaderGreetingView(
                userProfile = userProfile,
                onAvatarTapped = onOpenSettings,
                onCustomizeTapped = onOpenCustomize,
                onBriefingTapped = {
                    if (onBriefingClick != null) {
                        onBriefingClick()
                    } else {
                        showBriefingSheet = true
                    }
                },
                onConstellationTapped = onOpenConstellation,
                constellationOnlineCount = onlineConstellationCount,
                constellationConnected = constellationConnected
            )

            // LCARS Command Deck (strictly local toggle, zero extra Egress)
            val isLcars = com.intellidream.daily.designsystem.LocalDailySkin.current.isLcars
            if (isLcars && settings.lcarsCommandDeckEnabled) {
                val p = com.intellidream.daily.designsystem.LocalLcarsPalette.current
                val pillShape = remember { RoundedCornerShape(topStart = 14.dp, bottomStart = 14.dp, topEnd = 3.dp, bottomEnd = 3.dp) }
                Row(
                    modifier = Modifier
                        .fillMaxWidth()
                        .horizontalScroll(rememberScrollState()),
                    horizontalArrangement = Arrangement.spacedBy(6.dp)
                ) {
                    @Composable
                    fun deckPill(label: String, color: Color, onClick: () -> Unit) {
                        Box(
                            modifier = Modifier
                                .background(color, pillShape)
                                .clickable { onClick() }
                                .padding(horizontal = 12.dp, vertical = 7.dp),
                            contentAlignment = Alignment.Center
                        ) {
                            Text(
                                text = label,
                                color = p.textOnPill,
                                fontFamily = com.intellidream.daily.designsystem.LcarsFontFamily,
                                fontSize = 11.5.sp,
                                fontWeight = FontWeight.Bold,
                                maxLines = 1,
                                softWrap = false
                            )
                        }
                    }
                    deckPill("+150 ML", p.primary) {
                        com.intellidream.daily.designsystem.LcarsSoundEngine.play(com.intellidream.daily.designsystem.LcarsSoundEngine.SoundEffect.CONFIRM)
                        haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                        habitsRepository.logWater(com.intellidream.daily.model.WaterPreset.SMALL_WATER, 1, 150.0)
                    }
                    deckPill("+1 SMOKE", p.alert) {
                        com.intellidream.daily.designsystem.LcarsSoundEngine.play(com.intellidream.daily.designsystem.LcarsSoundEngine.SoundEffect.ALERT)
                        haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                        habitsRepository.logSmoke(com.intellidream.daily.model.SmokePreset.CIGARETTE, 1, 1)
                    }
                    deckPill("HEALTH", p.secondary) {
                        com.intellidream.daily.designsystem.LcarsSoundEngine.play(com.intellidream.daily.designsystem.LcarsSoundEngine.SoundEffect.TAB)
                        onNavigateToHealth()
                    }
                    deckPill("MONEY", p.tertiary) {
                        com.intellidream.daily.designsystem.LcarsSoundEngine.play(com.intellidream.daily.designsystem.LcarsSoundEngine.SoundEffect.TAB)
                        onNavigateToFinances()
                    }
                    deckPill("TAGDOS", p.quaternary) {
                        com.intellidream.daily.designsystem.LcarsSoundEngine.play(com.intellidream.daily.designsystem.LcarsSoundEngine.SoundEffect.TAB)
                        onNavigateToTagdos()
                    }
                }
            }

            // 2. Coalesced Rows with Foldable Dual-Column & Phone Layout Support
            if (isFoldableOrTablet) {
                val (leftRows, rightRows) = remember(visibleWidgets) {
                    val leftWidgets = visibleWidgets.filterIndexed { index, _ -> index % 2 == 0 }
                    val rightWidgets = visibleWidgets.filterIndexed { index, _ -> index % 2 == 1 }
                    DashboardRowBuilder.buildRows(leftWidgets) to DashboardRowBuilder.buildRows(rightWidgets)
                }

                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.spacedBy(16.dp),
                    verticalAlignment = Alignment.Top
                ) {
                    Column(
                        modifier = Modifier.weight(1f),
                        verticalArrangement = Arrangement.spacedBy(14.dp)
                    ) {
                        leftRows.forEach { row ->
                            key(row.id) {
                                DashboardRowItem(
                                    row = row,
                                    visibleWidgets = visibleWidgets,
                                    onUpdateWidgetSize = ::updateWidgetSize,
                                    onMoveWidget = ::moveWidget,
                                    onOpenCustomize = onOpenCustomize,
                                    renderWidget = renderWidget
                                )
                            }
                        }
                    }

                    Column(
                        modifier = Modifier.weight(1f),
                        verticalArrangement = Arrangement.spacedBy(14.dp)
                    ) {
                        rightRows.forEach { row ->
                            key(row.id) {
                                DashboardRowItem(
                                    row = row,
                                    visibleWidgets = visibleWidgets,
                                    onUpdateWidgetSize = ::updateWidgetSize,
                                    onMoveWidget = ::moveWidget,
                                    onOpenCustomize = onOpenCustomize,
                                    renderWidget = renderWidget
                                )
                            }
                        }
                    }
                }
            } else {
                rows.forEach { row ->
                    key(row.id) {
                        DashboardRowItem(
                            row = row,
                            visibleWidgets = visibleWidgets,
                            onUpdateWidgetSize = ::updateWidgetSize,
                            onMoveWidget = ::moveWidget,
                            onOpenCustomize = onOpenCustomize,
                            renderWidget = renderWidget
                        )
                    }
                }
            }
        }
    }

    val shouldAutoShowBriefing by smartBriefingRepository.shouldPresentMorningAutomatically.collectAsStateWithLifecycle()
    LaunchedEffect(shouldAutoShowBriefing) {
        if (shouldAutoShowBriefing) {
            if (onBriefingClick != null) {
                onBriefingClick()
            } else {
                showBriefingSheet = true
            }
        }
    }

    // Smart Briefing Modal Sheet (compact phone mode only; on foldable, onBriefingClick routes to right pane)
    if (showBriefingSheet && onBriefingClick == null) {
        SmartBriefingBottomSheet(
            repository = smartBriefingRepository,
            userProfile = userProfile,
            settings = settings,
            weather = weather,
            locationName = locationName,
            healthRepository = healthRepository,
            habitsRepository = habitsRepository,
            smartLedgerRepository = smartLedgerRepository,
            tagdosRepository = tagdosRepository,
            newsRepository = newsRepository,
            onDismiss = { showBriefingSheet = false }
        )
    }
}

@Composable
private fun WidgetWithContextMenu(
    config: DashboardWidgetConfig,
    allWidgets: List<DashboardWidgetConfig>,
    onUpdateSize: (DashboardWidgetSize) -> Unit,
    onMoveUp: () -> Unit,
    onMoveDown: () -> Unit,
    onOpenCustomize: () -> Unit,
    content: @Composable (onLongClick: () -> Unit) -> Unit
) {
    var isExpanded by remember { mutableStateOf(false) }
    val haptic = LocalHapticFeedback.current
    val index = allWidgets.indexOfFirst { it.id == config.id }

    Box {
        content {
            haptic.performHapticFeedback(HapticFeedbackType.LongPress)
            isExpanded = true
        }

        if (isExpanded) {
            DropdownMenu(
                expanded = true,
                onDismissRequest = { isExpanded = false },
                modifier = Modifier
                    .background(ThemeColors.panelElevated)
                    .border(1.dp, Color.White.copy(alpha = 0.20f), RoundedCornerShape(14.dp))
            ) {
            Text(
                text = "WIDGET SIZE",
                fontSize = 10.sp,
                fontWeight = FontWeight.Bold,
                color = ThemeColors.accentCyan,
                modifier = Modifier.padding(horizontal = 14.dp, vertical = 6.dp)
            )

            DashboardWidgetSize.entries.forEach { size ->
                DropdownMenuItem(
                    text = {
                        Row(
                            modifier = Modifier.fillMaxWidth(),
                            horizontalArrangement = Arrangement.SpaceBetween,
                            verticalAlignment = Alignment.CenterVertically
                        ) {
                            Text(
                                text = size.displayName,
                                color = Color.White,
                                fontSize = 14.sp
                            )
                            if (config.size == size) {
                                Icon(
                                    imageVector = Icons.Rounded.Check,
                                    contentDescription = null,
                                    tint = ThemeColors.accentCyan,
                                    modifier = Modifier.size(16.dp)
                                )
                            }
                        }
                    },
                    onClick = {
                        isExpanded = false
                        onUpdateSize(size)
                    }
                )
            }

            HorizontalDivider(
                color = Color.White.copy(alpha = 0.12f),
                modifier = Modifier.padding(vertical = 4.dp)
            )

            Text(
                text = "ORDER",
                fontSize = 10.sp,
                fontWeight = FontWeight.Bold,
                color = ThemeColors.textSecondary,
                modifier = Modifier.padding(horizontal = 14.dp, vertical = 6.dp)
            )

            if (index > 0) {
                DropdownMenuItem(
                    leadingIcon = {
                        Icon(
                            imageVector = Icons.Rounded.ArrowUpward,
                            contentDescription = null,
                            tint = Color.White,
                            modifier = Modifier.size(16.dp)
                        )
                    },
                    text = { Text("Move Up", color = Color.White, fontSize = 14.sp) },
                    onClick = {
                        isExpanded = false
                        onMoveUp()
                    }
                )
            }

            if (index < allWidgets.size - 1) {
                DropdownMenuItem(
                    leadingIcon = {
                        Icon(
                            imageVector = Icons.Rounded.ArrowDownward,
                            contentDescription = null,
                            tint = Color.White,
                            modifier = Modifier.size(16.dp)
                        )
                    },
                    text = { Text("Move Down", color = Color.White, fontSize = 14.sp) },
                    onClick = {
                        isExpanded = false
                        onMoveDown()
                    }
                )
            }

            HorizontalDivider(
                color = Color.White.copy(alpha = 0.12f),
                modifier = Modifier.padding(vertical = 4.dp)
            )

            DropdownMenuItem(
                leadingIcon = {
                    Icon(
                        imageVector = Icons.Rounded.Tune,
                        contentDescription = null,
                        tint = ThemeColors.accentCyan,
                        modifier = Modifier.size(16.dp)
                    )
                },
                text = { Text("Customize Dashboard...", color = Color.White, fontSize = 14.sp) },
                onClick = {
                    isExpanded = false
                    onOpenCustomize()
                }
            )
            }
        }
    }
}

@Composable
private fun DashboardRowItem(
    row: DashboardRow,
    visibleWidgets: List<DashboardWidgetConfig>,
    onUpdateWidgetSize: (String, DashboardWidgetSize) -> Unit,
    onMoveWidget: (String, Int) -> Unit,
    onOpenCustomize: () -> Unit,
    renderWidget: @Composable (DashboardWidgetConfig, () -> Unit) -> Unit
) {
    when (row) {
        is DashboardRow.Full -> {
            WidgetWithContextMenu(
                config = row.config,
                allWidgets = visibleWidgets,
                onUpdateSize = { newSize -> onUpdateWidgetSize(row.config.id, newSize) },
                onMoveUp = { onMoveWidget(row.config.id, -1) },
                onMoveDown = { onMoveWidget(row.config.id, 1) },
                onOpenCustomize = onOpenCustomize
            ) { onLongClick ->
                renderWidget(row.config, onLongClick)
            }
        }
        is DashboardRow.Pair -> {
            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.spacedBy(14.dp)
            ) {
                Box(modifier = Modifier.weight(1f)) {
                    WidgetWithContextMenu(
                        config = row.left,
                        allWidgets = visibleWidgets,
                        onUpdateSize = { newSize -> onUpdateWidgetSize(row.left.id, newSize) },
                        onMoveUp = { onMoveWidget(row.left.id, -1) },
                        onMoveDown = { onMoveWidget(row.left.id, 1) },
                        onOpenCustomize = onOpenCustomize
                    ) { onLongClick ->
                        renderWidget(row.left, onLongClick)
                    }
                }
                Box(modifier = Modifier.weight(1f)) {
                    WidgetWithContextMenu(
                        config = row.right,
                        allWidgets = visibleWidgets,
                        onUpdateSize = { newSize -> onUpdateWidgetSize(row.right.id, newSize) },
                        onMoveUp = { onMoveWidget(row.right.id, -1) },
                        onMoveDown = { onMoveWidget(row.right.id, 1) },
                        onOpenCustomize = onOpenCustomize
                    ) { onLongClick ->
                        renderWidget(row.right, onLongClick)
                    }
                }
            }
        }
        is DashboardRow.TallWithSmalls -> {
            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.spacedBy(14.dp)
            ) {
                Box(modifier = Modifier.weight(1f)) {
                    WidgetWithContextMenu(
                        config = row.tall,
                        allWidgets = visibleWidgets,
                        onUpdateSize = { newSize -> onUpdateWidgetSize(row.tall.id, newSize) },
                        onMoveUp = { onMoveWidget(row.tall.id, -1) },
                        onMoveDown = { onMoveWidget(row.tall.id, 1) },
                        onOpenCustomize = onOpenCustomize
                    ) { onLongClick ->
                        renderWidget(row.tall, onLongClick)
                    }
                }
                Column(
                    modifier = Modifier.weight(1f),
                    verticalArrangement = Arrangement.spacedBy(14.dp)
                ) {
                    row.smalls.forEach { smallConfig ->
                        WidgetWithContextMenu(
                            config = smallConfig,
                            allWidgets = visibleWidgets,
                            onUpdateSize = { newSize -> onUpdateWidgetSize(smallConfig.id, newSize) },
                            onMoveUp = { onMoveWidget(smallConfig.id, -1) },
                            onMoveDown = { onMoveWidget(smallConfig.id, 1) },
                            onOpenCustomize = onOpenCustomize
                        ) { onLongClick ->
                            renderWidget(smallConfig, onLongClick)
                        }
                    }
                }
            }
        }
        is DashboardRow.SingleSmall -> {
            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.spacedBy(14.dp)
            ) {
                Box(modifier = Modifier.weight(1f)) {
                    WidgetWithContextMenu(
                        config = row.config,
                        allWidgets = visibleWidgets,
                        onUpdateSize = { newSize -> onUpdateWidgetSize(row.config.id, newSize) },
                        onMoveUp = { onMoveWidget(row.config.id, -1) },
                        onMoveDown = { onMoveWidget(row.config.id, 1) },
                        onOpenCustomize = onOpenCustomize
                    ) { onLongClick ->
                        renderWidget(row.config, onLongClick)
                    }
                }
                Spacer(modifier = Modifier.weight(1f))
            }
        }
    }
}

@Composable
private fun DashboardWidgetRenderer(
    config: DashboardWidgetConfig,
    weather: WeatherResponse?,
    forecast: ForecastResponse?,
    hourlyForecasts: List<ForecastItem>,
    locationName: String,
    isWeatherLoading: Boolean,
    settings: AppSettings,
    habitsRepository: com.intellidream.daily.database.HabitsRepository,
    healthRepository: com.intellidream.daily.health.HealthDataRepository,
    smartLedgerRepository: com.intellidream.daily.database.SmartLedgerRepository,
    financeDataRepository: com.intellidream.daily.database.FinanceDataRepository,
    tagdosRepository: com.intellidream.daily.database.TagdosRepository,
    newsRepository: com.intellidream.daily.database.NewsRepository,
    prismRepository: com.intellidream.daily.database.PrismRepository,
    positronRepository: com.intellidream.daily.database.PositronRepository,
    onRefreshWeather: () -> Unit,
    onNavigateToHabits: () -> Unit,
    onNavigateToHealth: () -> Unit,
    onNavigateToFinances: () -> Unit,
    onNavigateToTagdos: () -> Unit,
    onNavigateToPoesis: (autoDictate: Boolean) -> Unit = {},
    onNavigateToNews: () -> Unit,
    onNavigateToWeather: () -> Unit,
    onNavigateToCosmos: () -> Unit = {},
    onNavigateToPrism: () -> Unit = {},
    onNavigateToPositron: (autoVoice: Boolean) -> Unit = {},
    cosmosConditions: com.intellidream.daily.model.StargazingConditions? = null,
    cosmosMoon: com.intellidream.daily.model.MoonPhaseInfo? = null,
    cosmosVisiblePlanets: List<com.intellidream.daily.model.CelestialBody> = emptyList(),
    onLongClick: () -> Unit
) {
    when (config.id) {
        DashboardWidgetType.Weather.id -> {
            WeatherDashboardCard(
                size = config.size,
                weather = weather,
                forecast = forecast,
                hourlyForecasts = hourlyForecasts,
                locationName = locationName,
                isLoading = isWeatherLoading,
                settings = settings,
                onTap = onNavigateToWeather,
                onLongClick = onLongClick
            )
        }
        DashboardWidgetType.Habits.id -> {
            HabitsDashboardCard(
                size = config.size,
                repository = habitsRepository,
                onOpenHub = onNavigateToHabits,
                onLongClick = onLongClick
            )
        }
        DashboardWidgetType.News.id -> {
            NewsDashboardCard(
                size = config.size,
                repository = newsRepository,
                settings = settings,
                onTap = onNavigateToNews,
                onLongClick = onLongClick
            )
        }
        DashboardWidgetType.Health.id -> {
            HealthDashboardCard(
                size = config.size,
                repository = healthRepository,
                onOpenHub = onNavigateToHealth,
                onLongClick = onLongClick
            )
        }
        DashboardWidgetType.Finances.id -> {
            FinancesDashboardCard(
                size = config.size,
                smartLedgerRepository = smartLedgerRepository,
                financeDataRepository = financeDataRepository,
                onOpenHub = onNavigateToFinances,
                onLongClick = onLongClick
            )
        }
        DashboardWidgetType.Stress.id -> {
            StressDashboardCard(
                size = config.size,
                repository = healthRepository,
                onTap = {
                    healthRepository.setActiveSubTab(com.intellidream.daily.model.HealthSubTab.STRESS)
                    onNavigateToHealth()
                },
                onLongClick = onLongClick
            )
        }
        DashboardWidgetType.TagdosNotes.id -> {
            TagdosNotesDashboardCard(
                size = config.size,
                repository = tagdosRepository,
                onNavigateToHub = onNavigateToTagdos,
                onLongClick = onLongClick
            )
        }
        DashboardWidgetType.Poesis.id -> {
            com.intellidream.daily.presentation.poesis.PoesisDashboardCard(
                size = config.size,
                isLoreenVeilGlobal = settings.isLoreenVeilActiveForPoesis,
                onTap = { onNavigateToPoesis(false) },
                onDictate = { onNavigateToPoesis(true) }
            )
        }
        DashboardWidgetType.Cosmos.id -> {
            CosmosDashboardCard(
                size = config.size,
                conditions = cosmosConditions,
                moon = cosmosMoon,
                visiblePlanets = cosmosVisiblePlanets,
                settings = settings,
                latitude = weather?.coord?.lat ?: 44.4323,
                longitude = weather?.coord?.lon ?: 26.1063,
                onTap = onNavigateToCosmos,
                onLongClick = onLongClick
            )
        }
        DashboardWidgetType.Prism.id -> {
            PrismDashboardCard(
                size = config.size,
                repository = prismRepository,
                onOpenHub = onNavigateToPrism,
                onLongClick = onLongClick
            )
        }
        DashboardWidgetType.Positron.id -> {
            PositronDashboardCard(
                size = config.size,
                repository = positronRepository,
                onOpenStudio = onNavigateToPositron,
                onLongClick = onLongClick
            )
        }
        else -> {
            PlaceholderHubCard(
                title = config.id.replaceFirstChar { it.uppercase() },
                subtitle = "Widget",
                icon = Icons.Rounded.Settings,
                iconTint = ThemeColors.accentCyan,
                size = config.size,
                settings = settings,
                onLongClick = onLongClick
            )
        }
    }
}

@Composable
private fun PlaceholderHubCard(
    title: String,
    subtitle: String,
    icon: ImageVector,
    iconTint: Color,
    size: DashboardWidgetSize,
    settings: AppSettings,
    onLongClick: () -> Unit
) {
    val cardHeight = when (size) {
        DashboardWidgetSize.Small -> 155.dp
        DashboardWidgetSize.Wide -> 160.dp
        DashboardWidgetSize.Tall, DashboardWidgetSize.Large -> 324.dp
    }

    val glassIntensity = when (settings.glassIntensity) {
        com.intellidream.daily.model.GlassIntensity.Subtle -> GlassIntensity.Subtle
        com.intellidream.daily.model.GlassIntensity.Medium -> GlassIntensity.Medium
        com.intellidream.daily.model.GlassIntensity.Prominent -> GlassIntensity.Prominent
    }

    GlassCard(
        modifier = Modifier
            .fillMaxWidth()
            .height(cardHeight),
        cornerRadius = 20.dp,
        padding = 18.dp,
        intensity = glassIntensity,
        onLongClick = onLongClick
    ) {
        Column(
            modifier = Modifier.fillMaxSize(),
            verticalArrangement = Arrangement.SpaceBetween
        ) {
            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically
            ) {
                Row(verticalAlignment = Alignment.CenterVertically) {
                    Icon(
                        imageVector = icon,
                        contentDescription = null,
                        tint = iconTint,
                        modifier = Modifier.size(18.dp)
                    )
                    Spacer(modifier = Modifier.width(8.dp))
                    Text(
                        text = title,
                        color = Color.White,
                        fontSize = 15.sp,
                        fontWeight = FontWeight.SemiBold
                    )
                }
            }

            Column {
                Text(
                    text = subtitle,
                    color = ThemeColors.textSecondary,
                    fontSize = 13.sp
                )
                Spacer(modifier = Modifier.height(4.dp))
                Text(
                    text = "Tactile Liquid Glass · 100% Native",
                    color = ThemeColors.textMuted,
                    fontSize = 11.sp
                )
            }
        }
    }
}
