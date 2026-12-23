package com.intellidream.daily

import android.content.Intent
import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.compose.BackHandler
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.core.splashscreen.SplashScreen.Companion.installSplashScreen
import androidx.compose.animation.Crossfade
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.statusBarsPadding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.widthIn
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.AccountBalanceWallet
import androidx.compose.material.icons.rounded.AutoAwesome
import androidx.compose.material.icons.rounded.Checklist
import androidx.compose.material.icons.rounded.Cloud
import androidx.compose.material.icons.rounded.Favorite
import androidx.compose.material.icons.rounded.Newspaper
import androidx.compose.material.icons.rounded.Settings
import androidx.compose.material.icons.rounded.Tune
import androidx.compose.material.icons.rounded.WaterDrop
import com.intellidream.daily.presentation.briefing.SmartBriefingBottomSheet
import com.intellidream.daily.presentation.foldable.DailyFoldableCompanionPane
import com.intellidream.daily.presentation.foldable.FoldableDetailHeader
import com.intellidream.daily.presentation.foldable.FoldableDragHandle
import com.intellidream.daily.presentation.foldable.SmartBriefingFoldablePane
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.lifecycle.lifecycleScope
import com.intellidream.daily.designsystem.DailyTheme
import com.intellidream.daily.designsystem.FloatingGlassCapsule
import com.intellidream.daily.designsystem.LcarsSoundEngine
import com.intellidream.daily.designsystem.LocalDailySkin
import com.intellidream.daily.designsystem.LocalLcarsPalette
import com.intellidream.daily.designsystem.GlassButton
import com.intellidream.daily.designsystem.GlassCard
import com.intellidream.daily.designsystem.GlassIntensity
import com.intellidream.daily.designsystem.NavigationTab
import com.intellidream.daily.designsystem.ThemeColors
import com.intellidream.daily.model.AppSettings
import com.intellidream.daily.model.AuthSessionState
import com.intellidream.daily.model.DailyForecastSummary
import com.intellidream.daily.model.LocationSource
import com.intellidream.daily.model.ForecastItem
import com.intellidream.daily.model.ForecastResponse
import com.intellidream.daily.model.UserProfile
import com.intellidream.daily.model.WeatherResponse
import androidx.compose.ui.platform.LocalConfiguration
import com.intellidream.daily.location.AndroidLocationManager
import com.intellidream.daily.network.WeatherRepository
import com.intellidream.daily.network.WeatherRepository.CoordinatesResult
import com.intellidream.daily.presentation.LoginScreen
import com.intellidream.daily.presentation.SettingsScreen
import com.intellidream.daily.presentation.BiometricAuthHelper
import com.intellidream.daily.presentation.feedback.AndroidFeedbackUserTab
import com.intellidream.daily.presentation.feedback.FeedbackAdminScreen
import com.intellidream.daily.presentation.feedback.FeedbackHubUserSheet
import com.intellidream.daily.presentation.feedback.FeedbackMediaHelper
import com.intellidream.daily.presentation.feedback.FeedbackQuickCaptureSheet
import com.intellidream.daily.presentation.feedback.QuickFeedbackFloatingOrb
import com.intellidream.daily.model.FeedbackModule
import com.intellidream.daily.network.FeedbackRepository
import com.intellidream.daily.presentation.dashboard.CustomizeDashboardScreen
import com.intellidream.daily.presentation.dashboard.DashboardView
import com.intellidream.daily.presentation.weather.WeatherDetailView
import kotlinx.coroutines.launch

class MainActivity : ComponentActivity() {
    private val authRepository by lazy { DailyApp.instance.authRepository }
    private val settingsRepository by lazy { DailyApp.instance.settingsRepository }
    private val weatherRepository by lazy { DailyApp.instance.weatherRepository }
    private val weatherCacheRepository by lazy { DailyApp.instance.weatherCacheRepository }
    private val habitsRepository by lazy { DailyApp.instance.habitsRepository }
    private val healthRepository by lazy { DailyApp.instance.healthRepository }
    private val smartLedgerRepository by lazy { DailyApp.instance.smartLedgerRepository }
    private val financeDataRepository by lazy { DailyApp.instance.financeDataRepository }
    private val tagdosRepository by lazy { DailyApp.instance.tagdosRepository }
    private val newsRepository by lazy { DailyApp.instance.newsRepository }
    private val prismRepository by lazy { DailyApp.instance.prismRepository }
    private val prismRemoteService by lazy { DailyApp.instance.prismRemoteService }
    private val positronRepository by lazy { DailyApp.instance.positronRepository }
    private val smartBriefingRepository by lazy { DailyApp.instance.smartBriefingRepository }

    private var selectedTab by mutableStateOf(NavigationTab.Dashboard)

    override fun onCreate(savedInstanceState: Bundle?) {
        installSplashScreen()
        super.onCreate(savedInstanceState)
        enableEdgeToEdge()

        // Wire resilient hardware GPS location provider
        weatherRepository.gpsLocationProvider = {
            if (AndroidLocationManager.hasLocationPermission(this@MainActivity)) {
                val coords = AndroidLocationManager.getCurrentCoordinates(this@MainActivity)
                if (coords != null) {
                    val municipality = AndroidLocationManager.reverseGeocode(this@MainActivity, coords.first, coords.second)
                    CoordinatesResult(
                        lat = coords.first,
                        lon = coords.second,
                        cityName = municipality ?: "Current Location",
                        source = LocationSource.GPS
                    )
                } else null
            } else null
        }

        // Wire cross-module hydration logging to Health Connect
        habitsRepository.onWaterLogged = { amountMl, timestamp ->
            lifecycleScope.launch {
                try {
                    healthRepository.healthConnectManager.writeHydrationRecord(amountMl, timestamp)
                } catch (_: Exception) {}
            }
        }

        handleIntentData(intent)
        processNavigationIntent(intent)

        setContent {
            val authState by authRepository.sessionState.collectAsStateWithLifecycle()
            val settings by settingsRepository.settings.collectAsStateWithLifecycle()
            val weather by weatherRepository.currentWeather.collectAsStateWithLifecycle()
            val forecast by weatherRepository.forecast.collectAsStateWithLifecycle()
            val hourlyForecasts by weatherRepository.hourlyForecasts.collectAsStateWithLifecycle()
            val dailySummaries by weatherRepository.dailySummaries.collectAsStateWithLifecycle()
            val locationName by weatherRepository.currentLocationName.collectAsStateWithLifecycle()
            val locationSource by weatherRepository.locationSource.collectAsStateWithLifecycle()
            val isAutoLocation by weatherRepository.isAutoLocation.collectAsStateWithLifecycle()
            val isWeatherLoading by weatherRepository.isLoading.collectAsStateWithLifecycle()
            val weatherError by weatherRepository.errorMessage.collectAsStateWithLifecycle()

            val scope = rememberCoroutineScope()
            var showSettings by remember { mutableStateOf(false) }
            var showCustomize by remember { mutableStateOf(false) }

            LaunchedEffect(settings.isGuestMode, authState) {
                if (settings.isGuestMode && authState is AuthSessionState.Unauthenticated) {
                    authRepository.signInAsGuest()
                }
            }

            // Re-fetch weather when unit system changes
            LaunchedEffect(settings.weatherUnitSystem) {
                weatherRepository.refreshWeather(
                    force = true,
                    unitSystem = settings.weatherUnitSystem,
                    onSuccess = { w, f, city, lat, lon ->
                        scope.launch { weatherCacheRepository.saveCache(w, f, city, lat, lon) }
                    }
                )
            }

            LaunchedEffect(authState.profile, weather) {
                if (authState.isAuthenticatedOrGuest && weather != null) {
                    val firstName = authState.profile?.firstName ?: "Friend"
                    val uid = authState.profile?.id ?: "guest"
                    smartBriefingRepository.checkAutomaticMorningPresentation(
                        settings = settings,
                        userName = firstName,
                        userId = uid,
                        weather = weather,
                        locationName = locationName,
                        healthRepository = healthRepository,
                        habitsRepository = habitsRepository,
                        smartLedgerRepository = smartLedgerRepository,
                        tagdosRepository = tagdosRepository,
                        newsRepository = newsRepository
                    )
                }
            }

            DailyTheme(
                skin = settings.uiSkin,
                soundEffectsEnabled = settings.lcarsSoundEffectsEnabled,
                soundVolume = settings.lcarsSoundVolume,
                soundNavEnabled = settings.lcarsSoundNavEnabled,
                soundActionsEnabled = settings.lcarsSoundActionsEnabled,
                soundAlertsEnabled = settings.lcarsSoundAlertsEnabled,
                panelCodesEnabled = settings.lcarsPanelCodesEnabled,
                commandDeckEnabled = settings.lcarsCommandDeckEnabled,
                dockedRailEnabled = settings.lcarsDockedRailEnabled
            ) {
            Crossfade(targetState = authState.isAuthenticatedOrGuest, label = "AuthCrossfade") { isAuthenticated ->
                if (!isAuthenticated) {
                    LoginScreen(
                        onGoogleSignInClick = { authRepository.launchGoogleSignIn(this@MainActivity) },
                        onGuestSignInClick = {
                            scope.launch {
                                settingsRepository.updateSettings { it.copy(isGuestMode = true) }
                                authRepository.signInAsGuest()
                            }
                        }
                    )
                } else {
                    val configuration = LocalConfiguration.current
                    val isFoldable = configuration.screenWidthDp >= 600

                    if (isFoldable) {
                        DailyRootScreen(
                            userProfile = authState.profile,
                            settings = settings,
                            weather = weather,
                            forecast = forecast,
                            hourlyForecasts = hourlyForecasts,
                            dailySummaries = dailySummaries,
                            locationName = locationName,
                            locationSource = locationSource,
                            isAutoLocation = isAutoLocation,
                            weatherError = weatherError,
                            isWeatherLoading = isWeatherLoading,
                            habitsRepository = habitsRepository,
                            healthRepository = healthRepository,
                            smartLedgerRepository = smartLedgerRepository,
                            financeDataRepository = financeDataRepository,
                            tagdosRepository = tagdosRepository,
                            newsRepository = newsRepository,
                            prismRepository = prismRepository,
                            prismRemoteService = prismRemoteService,
                            smartBriefingRepository = smartBriefingRepository,
                            weatherRepository = weatherRepository,
                            onRefreshWeather = {
                                LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.SCAN)
                                scope.launch {
                                    weatherRepository.refreshWeather(
                                        force = true,
                                        unitSystem = settings.weatherUnitSystem,
                                        onSuccess = { w, f, city, lat, lon ->
                                            scope.launch { weatherCacheRepository.saveCache(w, f, city, lat, lon) }
                                        }
                                    )
                                }
                            },
                            onSelectManualLocation = { lat, lon, name ->
                                scope.launch {
                                    weatherRepository.setManualLocation(lat, lon, name, settings.weatherUnitSystem) { w, f, city, lLat, lLon ->
                                        scope.launch { weatherCacheRepository.saveCache(w, f, city, lLat, lLon) }
                                    }
                                }
                            },
                            onResetToAutoLocation = {
                                scope.launch {
                                    weatherRepository.resetToAutoLocation(settings.weatherUnitSystem) { w, f, city, lLat, lLon ->
                                        scope.launch { weatherCacheRepository.saveCache(w, f, city, lLat, lLon) }
                                    }
                                }
                            },
                            selectedTab = selectedTab,
                            onSelectTab = {
                                LcarsSoundEngine.play(if (it == NavigationTab.Dashboard) LcarsSoundEngine.SoundEffect.BACK else LcarsSoundEngine.SoundEffect.TAB)
                                selectedTab = it
                            },
                            showSettings = showSettings,
                            onSetShowSettings = {
                                LcarsSoundEngine.play(if (it) LcarsSoundEngine.SoundEffect.TAP else LcarsSoundEngine.SoundEffect.BACK)
                                showSettings = it
                            },
                            showCustomize = showCustomize,
                            onSetShowCustomize = {
                                LcarsSoundEngine.play(if (it) LcarsSoundEngine.SoundEffect.TAP else LcarsSoundEngine.SoundEffect.BACK)
                                showCustomize = it
                            },
                            onSignOutClick = {
                                LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.ALERT)
                                scope.launch {
                                    settingsRepository.updateSettings { it.copy(isGuestMode = false) }
                                    authRepository.signOut()
                                    showSettings = false
                                }
                            },
                            onOpenCustomize = {
                                LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.TAP)
                                showCustomize = true
                            },
                            onOpenSettings = {
                                LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.TAP)
                                showSettings = true
                            },
                            onUpdateSettings = { transform ->
                                scope.launch { settingsRepository.updateSettings(transform) }
                            }
                        )
                    } else {
                        Crossfade(targetState = if (showCustomize) "customize" else if (showSettings) "settings" else "root", label = "ScreenCrossfade") { screen ->
                            when (screen) {
                                "customize" -> {
                                    BackHandler { showCustomize = false }
                                    CustomizeDashboardScreen(
                                        settings = settings,
                                        onUpdateSettings = { transform: (AppSettings) -> AppSettings ->
                                            scope.launch { settingsRepository.updateSettings(transform) }
                                        },
                                        onBackClick = { showCustomize = false }
                                    )
                                }
                                "settings" -> {
                                    BackHandler {
                                        LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.BACK)
                                        showSettings = false
                                    }
                                    SettingsScreen(
                                        settings = settings,
                                        userProfile = authState.profile,
                                        onUpdateSettings = { transform ->
                                            scope.launch { settingsRepository.updateSettings(transform) }
                                        },
                                        onSignOutClick = {
                                            LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.ALERT)
                                            scope.launch {
                                                settingsRepository.updateSettings { it.copy(isGuestMode = false) }
                                                authRepository.signOut()
                                                showSettings = false
                                            }
                                        },
                                        onBackClick = {
                                            LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.BACK)
                                            showSettings = false
                                        }
                                    )
                                }
                                else -> {
                                    DailyRootScreen(
                                        userProfile = authState.profile,
                                        settings = settings,
                                        weather = weather,
                                        forecast = forecast,
                                        hourlyForecasts = hourlyForecasts,
                                        dailySummaries = dailySummaries,
                                        locationName = locationName,
                                        locationSource = locationSource,
                                        isAutoLocation = isAutoLocation,
                                        weatherError = weatherError,
                                        isWeatherLoading = isWeatherLoading,
                                        habitsRepository = habitsRepository,
                                        healthRepository = healthRepository,
                                        smartLedgerRepository = smartLedgerRepository,
                                        financeDataRepository = financeDataRepository,
                                        tagdosRepository = tagdosRepository,
                                        newsRepository = newsRepository,
                                        prismRepository = prismRepository,
                                        prismRemoteService = prismRemoteService,
                                        smartBriefingRepository = smartBriefingRepository,
                                        weatherRepository = weatherRepository,
                                        onRefreshWeather = {
                                            scope.launch {
                                                weatherRepository.refreshWeather(
                                                    force = true,
                                                    unitSystem = settings.weatherUnitSystem,
                                                    onSuccess = { w, f, city, lat, lon ->
                                                        scope.launch { weatherCacheRepository.saveCache(w, f, city, lat, lon) }
                                                    }
                                                )
                                            }
                                        },
                                        onSelectManualLocation = { lat, lon, name ->
                                            scope.launch {
                                                weatherRepository.setManualLocation(lat, lon, name, settings.weatherUnitSystem) { w, f, city, lLat, lLon ->
                                                    scope.launch { weatherCacheRepository.saveCache(w, f, city, lLat, lLon) }
                                                }
                                            }
                                        },
                                        onResetToAutoLocation = {
                                            scope.launch {
                                                weatherRepository.resetToAutoLocation(settings.weatherUnitSystem) { w, f, city, lLat, lLon ->
                                                    scope.launch { weatherCacheRepository.saveCache(w, f, city, lLat, lLon) }
                                                }
                                            }
                                        },
                                        selectedTab = selectedTab,
                                        onSelectTab = { selectedTab = it },
                                        onOpenCustomize = { showCustomize = true },
                                        onOpenSettings = { showSettings = true },
                                        onUpdateSettings = { transform ->
                                            scope.launch { settingsRepository.updateSettings(transform) }
                                        }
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

    override fun onStart() {
        super.onStart()
        val isFoldable = resources.configuration.screenWidthDp >= 600
        DailyApp.instance.androidPresenceMonitor.onForegroundStarted(isFoldable)
    }

    override fun onStop() {
        super.onStop()
        DailyApp.instance.androidPresenceMonitor.onBackgroundStopped()
    }

    override fun onResume() {
        super.onResume()
        healthRepository.refreshIfStale()
        lifecycleScope.launch(kotlinx.coroutines.Dispatchers.IO) {
            newsRepository.refreshIfStale()
        }
        lifecycleScope.launch(kotlinx.coroutines.Dispatchers.IO) {
            DailyApp.instance.smartLedgerRepository.syncWithCloud()
        }
        lifecycleScope.launch(kotlinx.coroutines.Dispatchers.IO) {
            kotlinx.coroutines.delay(500L)
            com.intellidream.daily.glance.WidgetUpdateHelper.updateAllWidgets(this@MainActivity)
        }
    }

    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        setIntent(intent)
        handleIntentData(intent)
        processNavigationIntent(intent)
    }

    private fun processNavigationIntent(intent: Intent?) {
        if (intent == null) return

        intent.getStringExtra(EXTRA_PIN_WIDGET)?.let { widgetType ->
            val appWidgetManager = getSystemService(android.appwidget.AppWidgetManager::class.java)
            if (appWidgetManager?.isRequestPinAppWidgetSupported == true) {
                val receiverClass = when (widgetType.lowercase()) {
                    "smokes" -> com.intellidream.daily.glance.DailySmokesGlanceReceiver::class.java
                    "bubbles" -> com.intellidream.daily.glance.DailyBubblesGlanceReceiver::class.java
                    "sleep" -> com.intellidream.daily.glance.DailySleepGlanceReceiver::class.java
                    "stress" -> com.intellidream.daily.glance.DailyStressGlanceReceiver::class.java
                    "readiness" -> com.intellidream.daily.glance.DailyReadinessGlanceReceiver::class.java
                    "money" -> com.intellidream.daily.glance.DailyMoneyGlanceReceiver::class.java
                    "tagdos" -> com.intellidream.daily.glance.DailyTagdosGlanceReceiver::class.java
                    "poesis" -> com.intellidream.daily.glance.DailyPoesisGlanceReceiver::class.java
                    "cosmos" -> com.intellidream.daily.glance.DailyCosmosGlanceReceiver::class.java
                    else -> com.intellidream.daily.glance.DailyCombinedGlanceReceiver::class.java
                }
                val provider = android.content.ComponentName(this, receiverClass)
                appWidgetManager.requestPinAppWidget(provider, null, null)
            }
        }

        // 0. Android Share Sheet Target (Intent.ACTION_SEND -> Prism Studio)
        if (intent.action == Intent.ACTION_SEND) {
            val mime = intent.type ?: ""
            val subject = intent.getStringExtra(Intent.EXTRA_SUBJECT)
            when {
                mime.startsWith("text/") -> {
                    val sharedText = intent.getStringExtra(Intent.EXTRA_TEXT)?.trim().orEmpty()
                    if (sharedText.isNotEmpty()) {
                        val extractedUrl = Regex("""https?://[^\s)\]>]+""").find(sharedText)?.value
                        if (extractedUrl != null) {
                            prismRepository.requestOpenUrlInPrism(extractedUrl, subject)
                            val remainder = sharedText.replace(extractedUrl, "").trim()
                            if (remainder.length > 24 && remainder != subject) {
                                prismRepository.saveQuoteClip(
                                    quoteText = remainder,
                                    sourceUrl = extractedUrl,
                                    pageTitle = subject ?: extractedUrl,
                                    tags = listOf("shared")
                                )
                            }
                        } else {
                            prismRepository.saveQuoteClip(
                                quoteText = sharedText,
                                sourceUrl = "https://prism.daily.local/shared",
                                pageTitle = subject ?: "Shared Quote",
                                tags = listOf("shared")
                            )
                        }
                        selectedTab = NavigationTab.Prism
                    }
                    intent.action = Intent.ACTION_MAIN
                    return
                }
                mime.startsWith("image/") -> {
                    @Suppress("DEPRECATION")
                    val streamUri = if (android.os.Build.VERSION.SDK_INT >= android.os.Build.VERSION_CODES.TIRAMISU) {
                        intent.getParcelableExtra(Intent.EXTRA_STREAM, android.net.Uri::class.java)
                    } else {
                        intent.getParcelableExtra(Intent.EXTRA_STREAM) as? android.net.Uri
                    }
                    if (streamUri != null) {
                        lifecycleScope.launch {
                            val rawBytes = try {
                                contentResolver.openInputStream(streamUri)?.use { it.readBytes() }
                            } catch (_: Exception) {
                                null
                            }
                            if (rawBytes != null && rawBytes.isNotEmpty()) {
                                prismRepository.saveImageClip(
                                    rawBytes = rawBytes,
                                    sourceUrl = "https://prism.daily.local/shared-image",
                                    title = subject ?: "Shared Image",
                                    tags = listOf("shared")
                                )
                            }
                        }
                        selectedTab = NavigationTab.Prism
                    }
                    intent.action = Intent.ACTION_MAIN
                    return
                }
            }
        }

        // 1. Deep Link URI Handling (e.g. daily://prism, daily://habits/water, daily://health/sleep, daily://health/stress)
        intent.data?.let { uri ->
            if (uri.scheme == "daily") {
                val host = uri.host?.lowercase(java.util.Locale.ROOT) ?: ""
                val path = uri.path?.lowercase(java.util.Locale.ROOT) ?: ""
                when {
                    host.contains("habit") || path.contains("water") || path.contains("bubble") || path.contains("smoke") -> {
                        selectedTab = NavigationTab.Habits
                        if (path.contains("smoke") || host.contains("smoke")) {
                            habitsRepository.switchHabit(com.intellidream.daily.model.HabitType.SMOKES)
                        } else {
                            habitsRepository.switchHabit(com.intellidream.daily.model.HabitType.WATER)
                        }
                    }
                    host.contains("health") || path.contains("readiness") || path.contains("sleep") || path.contains("stress") -> {
                        selectedTab = NavigationTab.Health
                        if (path.contains("readiness")) {
                            healthRepository.setActiveSubTab(com.intellidream.daily.model.HealthSubTab.READINESS)
                        } else if (path.contains("sleep")) {
                            healthRepository.setActiveSubTab(com.intellidream.daily.model.HealthSubTab.SLEEP)
                        } else if (path.contains("stress")) {
                            healthRepository.setActiveSubTab(com.intellidream.daily.model.HealthSubTab.STRESS)
                        }
                    }
                    host.contains("finance") || host.contains("money") || path.contains("money") -> {
                        selectedTab = NavigationTab.Finances
                    }
                    host.contains("tagdos") || path.contains("tagdos") -> {
                        tagdosRepository.handleDeepLink(uri.toString())
                        selectedTab = NavigationTab.Tagdos
                    }
                    host.contains("poesis") || path.contains("poesis") || host.contains("personal-log") -> {
                        com.intellidream.daily.presentation.poesis.PoesisDeepLinkState.pendingEntryId = uri.getQueryParameter("entryId")
                        com.intellidream.daily.presentation.poesis.PoesisDeepLinkState.pendingAutoDictate = uri.getQueryParameter("action") == "dictate"
                        selectedTab = NavigationTab.Poesis
                    }
                    host.contains("weather") -> {
                        selectedTab = NavigationTab.Weather
                    }
                    host.contains("news") -> {
                        selectedTab = NavigationTab.News
                    }
                    host.contains("cosmos") || host.contains("sky") || path.contains("cosmos") || path.contains("sky") -> {
                        selectedTab = NavigationTab.Cosmos
                    }
                    host.contains("prism") || host.contains("web") || path.contains("prism") -> {
                        uri.getQueryParameter("url")?.takeIf { it.isNotBlank() }?.let { targetUrl ->
                            prismRepository.requestOpenUrlInPrism(targetUrl, uri.getQueryParameter("title"))
                        }
                        selectedTab = NavigationTab.Prism
                    }
                    host.contains("positron") || path.contains("positron") -> {
                        uri.getQueryParameter("prompt")?.takeIf { it.isNotBlank() }?.let { draft ->
                            positronRepository.stageDraft(draft)
                        }
                        if (path.contains("pair")) {
                            positronRepository.applyPairingUri(uri)
                        } else if (uri.getQueryParameter("voice") == "1") {
                            positronRepository.requestAutoDictate()
                        }
                        selectedTab = NavigationTab.Positron
                    }
                    else -> {
                        selectedTab = NavigationTab.Dashboard
                    }
                }
            }
        }

        // 2. Extra Keys Handling
        val tabKey = intent.getStringExtra(EXTRA_TARGET_TAB)
        if (tabKey != null) {
            val target = when (tabKey) {
                TAB_HEALTH -> NavigationTab.Health
                TAB_HABITS -> NavigationTab.Habits
                TAB_FINANCES -> NavigationTab.Finances
                TAB_TAGDOS -> NavigationTab.Tagdos
                TAB_WEATHER -> NavigationTab.Weather
                TAB_NEWS -> NavigationTab.News
                TAB_COSMOS -> NavigationTab.Cosmos
                TAB_PRISM -> NavigationTab.Prism
                TAB_POSITRON -> NavigationTab.Positron
                else -> NavigationTab.Dashboard
            }
            selectedTab = target

            intent.getStringExtra(EXTRA_HEALTH_SUBTAB)?.let { sub ->
                when (sub) {
                    "readiness" -> healthRepository.setActiveSubTab(com.intellidream.daily.model.HealthSubTab.READINESS)
                    "stress" -> healthRepository.setActiveSubTab(com.intellidream.daily.model.HealthSubTab.STRESS)
                    "sleep" -> healthRepository.setActiveSubTab(com.intellidream.daily.model.HealthSubTab.SLEEP)
                    "vitals" -> healthRepository.setActiveSubTab(com.intellidream.daily.model.HealthSubTab.VITALS)
                    "trends" -> healthRepository.setActiveSubTab(com.intellidream.daily.model.HealthSubTab.TRENDS)
                    else -> healthRepository.setActiveSubTab(com.intellidream.daily.model.HealthSubTab.OVERVIEW)
                }
            }

            intent.getStringExtra(EXTRA_HABIT_SUBTAB)?.let { sub ->
                when (sub) {
                    "smokes" -> habitsRepository.switchHabit(com.intellidream.daily.model.HabitType.SMOKES)
                    else -> habitsRepository.switchHabit(com.intellidream.daily.model.HabitType.WATER)
                }
            }
        }
    }

    private fun handleIntentData(intent: Intent?) {
        if (intent == null) return
        authRepository.handleIntent(intent)
        intent.data?.let { uri ->
            if (com.intellidream.daily.network.TagdosExternalTasksService.handleOAuthCallback(uri)) {
                return
            }
            if (uri.scheme == "com.intellidream.daily" && uri.host == "login-callback") {
                lifecycleScope.launch {
                    authRepository.handleAuthCallback(uri)
                }
            }
        }
    }

    companion object {
        const val EXTRA_TARGET_TAB = "extra_target_tab"
        const val EXTRA_HEALTH_SUBTAB = "extra_health_subtab"
        const val EXTRA_HABIT_SUBTAB = "extra_habit_subtab"
        const val EXTRA_PIN_WIDGET = "extra_pin_widget"

        const val TAB_DASHBOARD = "dashboard"
        const val TAB_HEALTH = "health"
        const val TAB_HABITS = "habits"
        const val TAB_FINANCES = "finances"
        const val TAB_TAGDOS = "tagdos"
        const val TAB_WEATHER = "weather"
        const val TAB_NEWS = "news"
        const val TAB_COSMOS = "cosmos"
        const val TAB_PRISM = "prism"
        const val TAB_POSITRON = "positron"
    }
}

@Composable
fun DailyRootScreen(
    userProfile: UserProfile?,
    settings: AppSettings,
    weather: WeatherResponse?,
    forecast: ForecastResponse?,
    hourlyForecasts: List<ForecastItem>,
    dailySummaries: List<DailyForecastSummary>,
    locationName: String,
    locationSource: LocationSource,
    isAutoLocation: Boolean,
    weatherError: String?,
    isWeatherLoading: Boolean,
    habitsRepository: com.intellidream.daily.database.HabitsRepository,
    healthRepository: com.intellidream.daily.health.HealthDataRepository,
    smartLedgerRepository: com.intellidream.daily.database.SmartLedgerRepository,
    financeDataRepository: com.intellidream.daily.database.FinanceDataRepository,
    tagdosRepository: com.intellidream.daily.database.TagdosRepository,
    newsRepository: com.intellidream.daily.database.NewsRepository,
    prismRepository: com.intellidream.daily.database.PrismRepository,
    prismRemoteService: com.intellidream.daily.network.PrismRemoteService,
    smartBriefingRepository: com.intellidream.daily.briefing.SmartBriefingRepository,
    weatherRepository: WeatherRepository,
    onRefreshWeather: () -> Unit,
    onSelectManualLocation: (Double, Double, String) -> Unit,
    onResetToAutoLocation: () -> Unit,
    selectedTab: NavigationTab = NavigationTab.Dashboard,
    onSelectTab: (NavigationTab) -> Unit = {},
    showSettings: Boolean = false,
    onSetShowSettings: ((Boolean) -> Unit)? = null,
    showCustomize: Boolean = false,
    onSetShowCustomize: ((Boolean) -> Unit)? = null,
    onSignOutClick: (() -> Unit)? = null,
    onOpenCustomize: () -> Unit,
    onOpenSettings: () -> Unit,
    onUpdateSettings: ((AppSettings) -> AppSettings) -> Unit = {}
) {
    val configuration = LocalConfiguration.current
    val isFoldable = configuration.screenWidthDp >= 600

    var showFoldableBriefing by remember { mutableStateOf(false) }
    var showFullSurfacePrism by remember { mutableStateOf(false) }
    var showFullSurfacePoesis by remember { mutableStateOf(false) }
    var showConstellationSheet by remember { mutableStateOf(false) }
    val pendingTagdosNav by tagdosRepository.pendingNavigation.collectAsStateWithLifecycle()
    val constellationService = DailyApp.instance.orbitConstellationService

    LaunchedEffect(Unit) {
        constellationService.onPrismBeamCommand = { url, title ->
            prismRepository.requestOpenUrlInPrism(url, title, openInNewTab = true)
            onSelectTab(NavigationTab.Prism)
        }
        constellationService.onScreenDirectorCommand = { module ->
            val target = when (module.lowercase()) {
                "dashboard" -> NavigationTab.Dashboard
                "finances", "money" -> NavigationTab.Finances
                "tagdos", "notes" -> NavigationTab.Tagdos
                "health" -> NavigationTab.Health
                "habits" -> NavigationTab.Habits
                "weather" -> NavigationTab.Weather
                "cosmos" -> NavigationTab.Cosmos
                "news" -> NavigationTab.News
                "prism" -> NavigationTab.Prism
                "positron", "code", "coding" -> NavigationTab.Positron
                else -> null
            }
            if (target != null) onSelectTab(target)
        }
    }

    LaunchedEffect(pendingTagdosNav) {
        if (pendingTagdosNav != null && selectedTab != NavigationTab.Tagdos) {
            onSelectTab(NavigationTab.Tagdos)
        }
    }

    LaunchedEffect(selectedTab) {
        if (selectedTab != NavigationTab.Prism) {
            showFullSurfacePrism = false
            showFullSurfacePoesis = false
        }
        DailyApp.instance.androidPresenceMonitor.refreshTelemetry(
            interaction = true,
            activeModule = selectedTab.name.lowercase()
        )
    }

    // Intercept back gestures: on foldable, collapse the right pane back to Companion/Dashboard
    BackHandler(enabled = isFoldable && (selectedTab != NavigationTab.Dashboard || showSettings || showCustomize || showFoldableBriefing || showFullSurfacePrism || showFullSurfacePoesis)) {
        if (showCustomize) onSetShowCustomize?.invoke(false)
        else if (showSettings) onSetShowSettings?.invoke(false)
        else if (showFoldableBriefing) showFoldableBriefing = false
        else if (showFullSurfacePrism) showFullSurfacePrism = false
        else if (showFullSurfacePoesis) showFullSurfacePoesis = false
        else onSelectTab(NavigationTab.Dashboard)
    }

    // On standard phone mode, back returns to Dashboard
    BackHandler(enabled = !isFoldable && selectedTab != NavigationTab.Dashboard) {
        onSelectTab(NavigationTab.Dashboard)
    }

    LaunchedEffect(userProfile) {
        val uid = userProfile?.id ?: "guest"
        newsRepository.currentUserId = uid
        prismRepository.currentUserId = uid
        habitsRepository.currentUserId = uid
        healthRepository.currentUserId = uid
        tagdosRepository.currentUserId = uid
        if (uid.isNotEmpty() && uid != "guest") {
            habitsRepository.syncLogs(uid)
            newsRepository.syncWithSupabase(uid)
            prismRepository.syncWithSupabase(uid)
            tagdosRepository.syncWithSupabase(uid)
        }
    }

    val context = androidx.compose.ui.platform.LocalContext.current
    val feedbackScope = rememberCoroutineScope()
    val feedbackRepo = remember { FeedbackRepository.shared.also { it.initializeIfNeeded(context) } }
    val showQuickFeedbackButton by feedbackRepo.showQuickFeedbackButton.collectAsStateWithLifecycle()
    val isFeedbackAdmin by feedbackRepo.isAdmin.collectAsStateWithLifecycle()
    val requireFeedbackBiometrics by feedbackRepo.requireAdminBiometrics.collectAsStateWithLifecycle()
    val isFeedbackUnlocked by feedbackRepo.isAdminUnlockedInMemory.collectAsStateWithLifecycle()

    var showFeedbackCaptureSheet by remember { mutableStateOf(false) }
    var suggestedFeedbackSnapshot by remember { mutableStateOf<ByteArray?>(null) }
    var showFeedbackUserHubSheet by remember { mutableStateOf(false) }
    var feedbackUserHubTab by remember { mutableStateOf(AndroidFeedbackUserTab.MY_FEEDBACK) }
    var showFeedbackAdminScreen by remember { mutableStateOf(false) }

    LaunchedEffect(userProfile?.id) {
        if (userProfile != null) {
            feedbackRepo.refreshAdminStatus(force = true)
        } else {
            feedbackRepo.resetOnSignOut()
        }
    }

    fun mapFeedbackModule(tab: NavigationTab): FeedbackModule = when (tab) {
        NavigationTab.Dashboard -> FeedbackModule.DASHBOARD
        NavigationTab.Finances -> FeedbackModule.FINANCES
        NavigationTab.Tagdos -> FeedbackModule.TAGDOS
        NavigationTab.Poesis -> FeedbackModule.OTHER
        NavigationTab.Health -> FeedbackModule.HEALTH
        NavigationTab.Habits -> FeedbackModule.HABITS
        NavigationTab.Weather -> FeedbackModule.WEATHER
        NavigationTab.Cosmos -> FeedbackModule.COSMOS
        NavigationTab.News -> FeedbackModule.NEWS
        NavigationTab.Prism -> FeedbackModule.PRISM
        NavigationTab.Positron -> FeedbackModule.OTHER
        NavigationTab.Settings -> FeedbackModule.SETTINGS
    }

    val openQuickFeedback: () -> Unit = {
        val act = BiometricAuthHelper.getActivity(context)
        feedbackScope.launch {
            suggestedFeedbackSnapshot = if (act != null) FeedbackMediaHelper.captureWindowJpeg(act) else null
            showFeedbackCaptureSheet = true
        }
    }

    val openFeedbackAdmin: () -> Unit = {
        if (requireFeedbackBiometrics && !isFeedbackUnlocked) {
            val act = BiometricAuthHelper.getActivity(context)
            if (act != null && BiometricAuthHelper.isBiometricAvailable(act)) {
                BiometricAuthHelper.prompt(
                    activity = act,
                    title = "Feedback Admin Hub",
                    subtitle = "Confirm identity to triage user feedback",
                    onSuccess = {
                        feedbackRepo.unlockAdminDirectly()
                        showFeedbackAdminScreen = true
                    },
                    onError = {}
                )
            } else {
                feedbackRepo.unlockAdminDirectly()
                showFeedbackAdminScreen = true
            }
        } else {
            showFeedbackAdminScreen = true
        }
    }

    val activeSkin = LocalDailySkin.current
    val lcarsPalette = LocalLcarsPalette.current
    Box(
        modifier = Modifier
            .fillMaxSize()
            .background(brush = if (activeSkin.isLcars) lcarsPalette.blackCanvasBrush else ThemeColors.backgroundGradient)
    ) {
        if (isFoldable && selectedTab == NavigationTab.Cosmos && !showCustomize && !showSettings) {
            // =========================================================================
            // FULL-SURFACE OBSERVATORY ON UNFOLDED DISPLAYS (58% Sky Dome / 42% Deck + Tabletop Flex)
            // =========================================================================
            com.intellidream.daily.cosmos.CosmosScreen(
                onNavigateBack = { onSelectTab(NavigationTab.Dashboard) },
                onNavigateToWeather = { onSelectTab(NavigationTab.Weather) },
                modifier = Modifier.fillMaxSize()
            )
        } else if (isFoldable && selectedTab == NavigationTab.Prism && showFullSurfacePrism && !showCustomize && !showSettings) {
            // =========================================================================
            // FULL-SURFACE RESEARCH SPLIT FOR PRISM ON UNFOLDED DISPLAYS (65% Web / 35% Co-Pilot & Vault)
            // =========================================================================
            com.intellidream.daily.presentation.prism.PrismMainView(
                prismRepository = prismRepository,
                prismRemoteService = prismRemoteService,
                tagdosRepository = tagdosRepository,
                newsRepository = newsRepository,
                settings = settings,
                onUpdateSettings = onUpdateSettings,
                isFullResearchModeExternal = true,
                onToggleFullResearchMode = { showFullSurfacePrism = false },
                onNavigateBack = {
                    showFullSurfacePrism = false
            showFullSurfacePoesis = false
                    onSelectTab(NavigationTab.Dashboard)
                },
                modifier = Modifier
                    .fillMaxSize()
                    .statusBarsPadding()
            )
        } else if (isFoldable && selectedTab == NavigationTab.Poesis && showFullSurfacePoesis && !showCustomize && !showSettings) {
            com.intellidream.daily.presentation.poesis.PoesisMainView(
                isLoreenVeilGlobal = settings.isLoreenVeilActiveForPoesis,
                initialEntryId = com.intellidream.daily.presentation.poesis.PoesisDeepLinkState.pendingEntryId,
                autoStartDictation = com.intellidream.daily.presentation.poesis.PoesisDeepLinkState.pendingAutoDictate,
                isFullStudioModeExternal = true,
                onToggleFullStudioMode = { showFullSurfacePoesis = false },
                onNavigateBack = {
                    showFullSurfacePoesis = false
                    com.intellidream.daily.presentation.poesis.PoesisDeepLinkState.pendingEntryId = null
                    com.intellidream.daily.presentation.poesis.PoesisDeepLinkState.pendingAutoDictate = false
                    onSelectTab(NavigationTab.Dashboard)
                },
                modifier = Modifier
                    .fillMaxSize()
                    .statusBarsPadding()
            )
        } else if (isFoldable) {
            // =========================================================================
            // ADAPTIVE DUAL-PANE FOLDABLE / TABLET ARCHITECTURE (Galaxy Z Fold 8 & Foldables)
            // =========================================================================
            Row(
                modifier = Modifier
                    .fillMaxSize()
                    .statusBarsPadding(),
                verticalAlignment = Alignment.Top
            ) {
                // --- 1. Master Pane (Left): Dashboard & Anchored Capsule ---
                Box(
                    modifier = Modifier
                        .weight(1f)
                        .fillMaxHeight()
                        .padding(start = 16.dp, end = 12.dp, top = 4.dp)
                ) {
                    DashboardView(
                        userProfile = userProfile,
                        settings = settings,
                        weather = weather,
                        forecast = forecast,
                        hourlyForecasts = hourlyForecasts,
                        locationName = locationName,
                        isWeatherLoading = isWeatherLoading,
                        habitsRepository = habitsRepository,
                        healthRepository = healthRepository,
                        smartLedgerRepository = smartLedgerRepository,
                        financeDataRepository = financeDataRepository,
                        tagdosRepository = tagdosRepository,
                        newsRepository = newsRepository,
                        prismRepository = prismRepository,
                        smartBriefingRepository = smartBriefingRepository,
                        onRefreshWeather = onRefreshWeather,
                        onOpenCustomize = {
                            showFoldableBriefing = false
                            onSetShowSettings?.invoke(false)
                            onSetShowCustomize?.invoke(true)
                        },
                        onOpenSettings = {
                            showFoldableBriefing = false
                            onSetShowCustomize?.invoke(false)
                            onSetShowSettings?.invoke(true)
                        },
                        onOpenConstellation = { showConstellationSheet = true },
                        onUpdateSettings = onUpdateSettings,
                        onNavigateToHabits = {
                            showFoldableBriefing = false
                            onSetShowSettings?.invoke(false)
                            onSetShowCustomize?.invoke(false)
                            onSelectTab(NavigationTab.Habits)
                        },
                        onNavigateToHealth = {
                            showFoldableBriefing = false
                            onSetShowSettings?.invoke(false)
                            onSetShowCustomize?.invoke(false)
                            onSelectTab(NavigationTab.Health)
                        },
                        onNavigateToFinances = {
                            showFoldableBriefing = false
                            onSetShowSettings?.invoke(false)
                            onSetShowCustomize?.invoke(false)
                            onSelectTab(NavigationTab.Finances)
                        },
                        onNavigateToTagdos = {
                            showFoldableBriefing = false
                            onSetShowSettings?.invoke(false)
                            onSetShowCustomize?.invoke(false)
                            onSelectTab(NavigationTab.Tagdos)
                        },
                        onNavigateToPoesis = { autoDictate ->
                            showFoldableBriefing = false
                            onSetShowSettings?.invoke(false)
                            onSetShowCustomize?.invoke(false)
                            com.intellidream.daily.presentation.poesis.PoesisDeepLinkState.pendingAutoDictate = autoDictate
                            onSelectTab(NavigationTab.Poesis)
                        },
                        onNavigateToNews = {
                            showFoldableBriefing = false
                            onSetShowSettings?.invoke(false)
                            onSetShowCustomize?.invoke(false)
                            onSelectTab(NavigationTab.News)
                        },
                        onNavigateToWeather = {
                            showFoldableBriefing = false
                            onSetShowSettings?.invoke(false)
                            onSetShowCustomize?.invoke(false)
                            onSelectTab(NavigationTab.Weather)
                        },
                        onNavigateToCosmos = {
                            showFoldableBriefing = false
                            onSetShowSettings?.invoke(false)
                            onSetShowCustomize?.invoke(false)
                            onSelectTab(NavigationTab.Cosmos)
                        },
                        onNavigateToPrism = {
                            showFoldableBriefing = false
                            onSetShowSettings?.invoke(false)
                            onSetShowCustomize?.invoke(false)
                            onSelectTab(NavigationTab.Prism)
                        },
                        onNavigateToPositron = { autoVoice ->
                            showFoldableBriefing = false
                            onSetShowSettings?.invoke(false)
                            onSetShowCustomize?.invoke(false)
                            if (autoVoice) DailyApp.instance.positronRepository.requestAutoDictate()
                            onSelectTab(NavigationTab.Positron)
                        },
                        forceSingleColumn = true,
                        onBriefingClick = {
                            onSetShowSettings?.invoke(false)
                            onSetShowCustomize?.invoke(false)
                            showFoldableBriefing = true
                        },
                        modifier = Modifier.fillMaxSize()
                    )

                    // Option A: Floating Glass Capsule anchored at bottom of Master pane
                    Row(
                        modifier = Modifier
                            .align(Alignment.BottomCenter)
                            .navigationBarsPadding()
                            .padding(bottom = 16.dp),
                        horizontalArrangement = Arrangement.spacedBy(10.dp),
                        verticalAlignment = Alignment.CenterVertically
                    ) {
                        FloatingGlassCapsule(
                            selectedTab = selectedTab,
                            onTabSelected = { tab ->
                                showFoldableBriefing = false
                                onSetShowSettings?.invoke(false)
                                onSetShowCustomize?.invoke(false)
                                onSelectTab(tab)
                            }
                        )
                        if (showQuickFeedbackButton) {
                            QuickFeedbackFloatingOrb(
                                isAdmin = isFeedbackAdmin,
                                onQuickCapture = openQuickFeedback,
                                onOpenMyFeedback = {
                                    feedbackUserHubTab = AndroidFeedbackUserTab.MY_FEEDBACK
                                    showFeedbackUserHubSheet = true
                                },
                                onOpenFeatureBoard = {
                                    feedbackUserHubTab = AndroidFeedbackUserTab.FEATURE_BOARD
                                    showFeedbackUserHubSheet = true
                                },
                                onOpenAdminHub = openFeedbackAdmin
                            )
                        }
                    }
                }

                // --- 2. Subtle Crease / Hinge Divider (or LCARS Vertical Conduit) ---
                if (activeSkin.isLcars) {
                    Column(
                        modifier = Modifier
                            .fillMaxHeight()
                            .width(4.dp),
                        verticalArrangement = Arrangement.spacedBy(3.dp)
                    ) {
                        Box(modifier = Modifier.fillMaxWidth().height(60.dp).background(lcarsPalette.primary))
                        Box(modifier = Modifier.fillMaxWidth().weight(1f).background(lcarsPalette.secondary))
                        Box(modifier = Modifier.fillMaxWidth().height(80.dp).background(lcarsPalette.tertiary))
                        Box(modifier = Modifier.fillMaxWidth().height(36.dp).background(lcarsPalette.quaternary))
                    }
                } else {
                    Box(
                        modifier = Modifier
                            .fillMaxHeight()
                            .width(1.dp)
                            .background(Color.White.copy(alpha = 0.08f))
                    )
                }

                // --- 3. Detail Pane (Right): Companion or Hub or Settings ---
                Box(
                    modifier = Modifier
                        .weight(1f)
                        .fillMaxHeight()
                        .padding(start = 12.dp, end = 16.dp, top = 4.dp)
                ) {
                    when {
                        showCustomize -> {
                            Column(modifier = Modifier.fillMaxSize()) {
                                FoldableDragHandle(onDismiss = { onSetShowCustomize?.invoke(false) })
                                CustomizeDashboardScreen(
                                    settings = settings,
                                    onUpdateSettings = onUpdateSettings,
                                    onBackClick = { onSetShowCustomize?.invoke(false) },
                                    horizontalPadding = 0.dp,
                                    applyStatusBarsPadding = false
                                )
                            }
                        }
                        showSettings -> {
                            Column(modifier = Modifier.fillMaxSize()) {
                                FoldableDragHandle(onDismiss = { onSetShowSettings?.invoke(false) })
                                SettingsScreen(
                                    settings = settings,
                                    userProfile = userProfile,
                                    onUpdateSettings = onUpdateSettings,
                                    onSignOutClick = { onSignOutClick?.invoke() },
                                    onBackClick = { onSetShowSettings?.invoke(false) },
                                    horizontalPadding = 0.dp,
                                    applyStatusBarsPadding = false
                                )
                            }
                        }
                        selectedTab == NavigationTab.Dashboard -> {
                            // Option B: Persistent Companion View
                            DailyFoldableCompanionPane(
                                userProfile = userProfile,
                                settings = settings,
                                weather = weather,
                                healthRepository = healthRepository,
                                habitsRepository = habitsRepository,
                                smartLedgerRepository = smartLedgerRepository,
                                financeDataRepository = financeDataRepository,
                                tagdosRepository = tagdosRepository,
                                newsRepository = newsRepository,
                                smartBriefingRepository = smartBriefingRepository,
                                onOpenHub = { tab ->
                                    showFoldableBriefing = false
                                    onSetShowSettings?.invoke(false)
                                    onSetShowCustomize?.invoke(false)
                                    onSelectTab(tab)
                                },
                                onOpenBriefing = {
                                    onSetShowSettings?.invoke(false)
                                    onSetShowCustomize?.invoke(false)
                                    showFoldableBriefing = true
                                },
                                onOpenNewsArticle = { _ ->
                                    onSelectTab(NavigationTab.News)
                                }
                            )
                        }
                        selectedTab == NavigationTab.Health -> {
                            Column(modifier = Modifier.fillMaxSize()) {
                                FoldableDragHandle(onDismiss = { onSelectTab(NavigationTab.Dashboard) })
                                com.intellidream.daily.presentation.health.HealthMainView(
                                    repository = healthRepository,
                                    onNavigateBack = { onSelectTab(NavigationTab.Dashboard) },
                                    horizontalPadding = 0.dp
                                )
                            }
                        }
                        selectedTab == NavigationTab.Habits -> {
                            Column(modifier = Modifier.fillMaxSize()) {
                                FoldableDragHandle(onDismiss = { onSelectTab(NavigationTab.Dashboard) })
                                com.intellidream.daily.presentation.habits.HabitsMainView(
                                    repository = habitsRepository,
                                    onNavigateBack = { onSelectTab(NavigationTab.Dashboard) },
                                    horizontalPadding = 0.dp
                                )
                            }
                        }
                        selectedTab == NavigationTab.Finances -> {
                            Column(modifier = Modifier.fillMaxSize()) {
                                FoldableDragHandle(onDismiss = { onSelectTab(NavigationTab.Dashboard) })
                                com.intellidream.daily.presentation.finances.FinancesMainView(
                                    smartLedgerRepository = smartLedgerRepository,
                                    financeDataRepository = financeDataRepository,
                                    onNavigateBack = { onSelectTab(NavigationTab.Dashboard) },
                                    horizontalPadding = 0.dp,
                                    applyStatusBarsPadding = false
                                )
                            }
                        }
                        selectedTab == NavigationTab.Tagdos -> {
                            Column(modifier = Modifier.fillMaxSize()) {
                                FoldableDragHandle(onDismiss = { onSelectTab(NavigationTab.Dashboard) })
                                com.intellidream.daily.presentation.tagdos.TagdosNotesHubView(
                                    repository = tagdosRepository,
                                    onNavigateBack = { onSelectTab(NavigationTab.Dashboard) },
                                    onOpenUrlInPrism = { url ->
                                        prismRepository.requestOpenUrlInPrism(url)
                                        onSelectTab(NavigationTab.Prism)
                                    },
                                    horizontalPadding = 0.dp,
                                    applyStatusBarsPadding = false
                                )
                            }
                        }
                        selectedTab == NavigationTab.Poesis -> {
                            Column(modifier = Modifier.fillMaxSize()) {
                                FoldableDragHandle(onDismiss = { onSelectTab(NavigationTab.Dashboard) })
                                com.intellidream.daily.presentation.poesis.PoesisMainView(
                                    isLoreenVeilGlobal = settings.isLoreenVeilActiveForPoesis,
                                    initialEntryId = com.intellidream.daily.presentation.poesis.PoesisDeepLinkState.pendingEntryId,
                                    autoStartDictation = com.intellidream.daily.presentation.poesis.PoesisDeepLinkState.pendingAutoDictate,
                                    isFullStudioModeExternal = false,
                                    onToggleFullStudioMode = { showFullSurfacePoesis = true },
                                    onNavigateBack = {
                                        com.intellidream.daily.presentation.poesis.PoesisDeepLinkState.pendingEntryId = null
                                        com.intellidream.daily.presentation.poesis.PoesisDeepLinkState.pendingAutoDictate = false
                                        onSelectTab(NavigationTab.Dashboard)
                                    }
                                )
                            }
                        }
                        selectedTab == NavigationTab.News -> {
                            Column(modifier = Modifier.fillMaxSize()) {
                                FoldableDragHandle(onDismiss = { onSelectTab(NavigationTab.Dashboard) })
                                com.intellidream.daily.presentation.news.NewsFeedView(
                                    repository = newsRepository,
                                    settings = settings,
                                    onNavigateBack = { onSelectTab(NavigationTab.Dashboard) },
                                    onOpenInPrism = { url, title ->
                                        prismRepository.requestOpenUrlInPrism(url, title)
                                        onSelectTab(NavigationTab.Prism)
                                    },
                                    horizontalPadding = 0.dp
                                )
                            }
                        }
                        selectedTab == NavigationTab.Weather -> {
                            Column(modifier = Modifier.fillMaxSize()) {
                                FoldableDragHandle(onDismiss = { onSelectTab(NavigationTab.Dashboard) })
                                WeatherDetailView(
                                    weather = weather,
                                    hourlyForecasts = hourlyForecasts,
                                    dailySummaries = dailySummaries,
                                    locationName = locationName,
                                    locationSource = locationSource,
                                    isAutoLocation = isAutoLocation,
                                    isLoading = isWeatherLoading,
                                    errorMessage = weatherError,
                                    settings = settings,
                                    weatherRepository = weatherRepository,
                                    onNavigateBack = { onSelectTab(NavigationTab.Dashboard) },
                                    onRefreshWeather = onRefreshWeather,
                                    onNavigateToCosmos = { onSelectTab(NavigationTab.Cosmos) },
                                    onSelectManualLocation = onSelectManualLocation,
                                    onResetToAutoLocation = onResetToAutoLocation,
                                    horizontalPadding = 0.dp
                                )
                            }
                        }
                        selectedTab == NavigationTab.Cosmos -> {
                            Column(modifier = Modifier.fillMaxSize()) {
                                FoldableDragHandle(onDismiss = { onSelectTab(NavigationTab.Dashboard) })
                                com.intellidream.daily.cosmos.CosmosScreen(
                                    onNavigateBack = { onSelectTab(NavigationTab.Dashboard) }
                                )
                            }
                        }
                        selectedTab == NavigationTab.Prism -> {
                            Column(modifier = Modifier.fillMaxSize()) {
                                FoldableDragHandle(onDismiss = { onSelectTab(NavigationTab.Dashboard) })
                                com.intellidream.daily.presentation.prism.PrismMainView(
                                    prismRepository = prismRepository,
                                    prismRemoteService = prismRemoteService,
                                    tagdosRepository = tagdosRepository,
                                    newsRepository = newsRepository,
                                    settings = settings,
                                    onUpdateSettings = onUpdateSettings,
                                    isFullResearchModeExternal = false,
                                    onToggleFullResearchMode = { showFullSurfacePrism = true },
                                    onNavigateBack = { onSelectTab(NavigationTab.Dashboard) },
                                    modifier = Modifier.fillMaxSize()
                                )
                            }
                        }
                        selectedTab == NavigationTab.Positron -> {
                            Column(modifier = Modifier.fillMaxSize()) {
                                FoldableDragHandle(onDismiss = { onSelectTab(NavigationTab.Dashboard) })
                                com.intellidream.daily.presentation.positron.PositronMainView(
                                    repository = DailyApp.instance.positronRepository,
                                    settings = settings,
                                    onNavigateBack = { onSelectTab(NavigationTab.Dashboard) },
                                    modifier = Modifier.fillMaxSize()
                                )
                            }
                        }
                    }
                }
            }

            // Centered Smart Briefing Modal for Foldable (matching NewsReaderSheet & HabitGuidanceSheet)
            if (showFoldableBriefing) {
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
                    onDismiss = { showFoldableBriefing = false }
                )
            }
        } else if (selectedTab == NavigationTab.Cosmos) {
            // Edge-to-edge 120Hz Sky Observatory on compact phones & folded cover screen
            com.intellidream.daily.cosmos.CosmosScreen(
                onNavigateBack = { onSelectTab(NavigationTab.Dashboard) },
                onNavigateToWeather = { onSelectTab(NavigationTab.Weather) },
                modifier = Modifier.fillMaxSize()
            )
        } else if (selectedTab == NavigationTab.Prism) {
            // Edge-to-edge Assisted Web Studio with Bottom Liquid Glass Thumb Omnibox on compact phones
            com.intellidream.daily.presentation.prism.PrismMainView(
                prismRepository = prismRepository,
                prismRemoteService = prismRemoteService,
                tagdosRepository = tagdosRepository,
                newsRepository = newsRepository,
                settings = settings,
                onUpdateSettings = onUpdateSettings,
                onNavigateBack = { onSelectTab(NavigationTab.Dashboard) },
                modifier = Modifier
                    .fillMaxSize()
                    .statusBarsPadding()
            )
        } else if (selectedTab == NavigationTab.Positron) {
            com.intellidream.daily.presentation.positron.PositronMainView(
                repository = DailyApp.instance.positronRepository,
                settings = settings,
                onNavigateBack = { onSelectTab(NavigationTab.Dashboard) },
                modifier = Modifier
                    .fillMaxSize()
                    .statusBarsPadding()
            )
        } else {
            // =========================================================================
            // STANDARD COMPACT PHONE ARCHITECTURE (< 600dp, e.g. Pixel 9 Pro or Folded Cover Screen)
            // =========================================================================
            val maxContentWidth = 760.dp
            Box(
                modifier = Modifier
                    .fillMaxSize()
                    .statusBarsPadding(),
                contentAlignment = Alignment.TopCenter
            ) {
                Box(
                    modifier = Modifier
                        .fillMaxSize()
                        .widthIn(max = maxContentWidth)
                ) {
                    when (selectedTab) {
                        NavigationTab.Dashboard -> {
                            DashboardView(
                                userProfile = userProfile,
                                settings = settings,
                                weather = weather,
                                forecast = forecast,
                                hourlyForecasts = hourlyForecasts,
                                locationName = locationName,
                                isWeatherLoading = isWeatherLoading,
                                habitsRepository = habitsRepository,
                                healthRepository = healthRepository,
                                smartLedgerRepository = smartLedgerRepository,
                                financeDataRepository = financeDataRepository,
                                tagdosRepository = tagdosRepository,
                                newsRepository = newsRepository,
                                prismRepository = prismRepository,
                                smartBriefingRepository = smartBriefingRepository,
                                onRefreshWeather = onRefreshWeather,
                                onOpenCustomize = onOpenCustomize,
                                onOpenSettings = onOpenSettings,
                                onUpdateSettings = onUpdateSettings,
                                onNavigateToHabits = { onSelectTab(NavigationTab.Habits) },
                                onNavigateToHealth = { onSelectTab(NavigationTab.Health) },
                                onNavigateToFinances = { onSelectTab(NavigationTab.Finances) },
                                onNavigateToTagdos = { onSelectTab(NavigationTab.Tagdos) },
                                onNavigateToPoesis = { autoDictate ->
                                    com.intellidream.daily.presentation.poesis.PoesisDeepLinkState.pendingAutoDictate = autoDictate
                                    onSelectTab(NavigationTab.Poesis)
                                },
                                onNavigateToNews = { onSelectTab(NavigationTab.News) },
                                onNavigateToWeather = { onSelectTab(NavigationTab.Weather) },
                                onNavigateToCosmos = { onSelectTab(NavigationTab.Cosmos) },
                                onNavigateToPrism = { onSelectTab(NavigationTab.Prism) },
                                onNavigateToPositron = { autoVoice ->
                                    if (autoVoice) DailyApp.instance.positronRepository.requestAutoDictate()
                                    onSelectTab(NavigationTab.Positron)
                                },
                                onOpenConstellation = { showConstellationSheet = true },
                                modifier = Modifier.padding(horizontal = 20.dp, vertical = 8.dp)
                            )
                        }
                        NavigationTab.Weather -> {
                            WeatherDetailView(
                                weather = weather,
                                hourlyForecasts = hourlyForecasts,
                                dailySummaries = dailySummaries,
                                locationName = locationName,
                                locationSource = locationSource,
                                isAutoLocation = isAutoLocation,
                                isLoading = isWeatherLoading,
                                errorMessage = weatherError,
                                settings = settings,
                                weatherRepository = weatherRepository,
                                onNavigateBack = { onSelectTab(NavigationTab.Dashboard) },
                                onRefreshWeather = onRefreshWeather,
                                onNavigateToCosmos = { onSelectTab(NavigationTab.Cosmos) },
                                onSelectManualLocation = onSelectManualLocation,
                                onResetToAutoLocation = onResetToAutoLocation
                            )
                        }
                        NavigationTab.Finances -> {
                            com.intellidream.daily.presentation.finances.FinancesMainView(
                                smartLedgerRepository = smartLedgerRepository,
                                financeDataRepository = financeDataRepository,
                                onNavigateBack = { onSelectTab(NavigationTab.Dashboard) }
                            )
                        }
                        NavigationTab.Habits -> {
                            com.intellidream.daily.presentation.habits.HabitsMainView(
                                repository = habitsRepository,
                                onNavigateBack = { onSelectTab(NavigationTab.Dashboard) }
                            )
                        }
                        NavigationTab.Health -> {
                            com.intellidream.daily.presentation.health.HealthMainView(
                                repository = healthRepository,
                                onNavigateBack = { onSelectTab(NavigationTab.Dashboard) }
                            )
                        }
                        NavigationTab.Tagdos -> {
                            com.intellidream.daily.presentation.tagdos.TagdosNotesHubView(
                                repository = tagdosRepository,
                                onNavigateBack = { onSelectTab(NavigationTab.Dashboard) },
                                onOpenUrlInPrism = { url ->
                                    prismRepository.requestOpenUrlInPrism(url)
                                    onSelectTab(NavigationTab.Prism)
                                }
                            )
                        }
                        NavigationTab.Poesis -> {
                            com.intellidream.daily.presentation.poesis.PoesisMainView(
                                isLoreenVeilGlobal = settings.isLoreenVeilActiveForPoesis,
                                initialEntryId = com.intellidream.daily.presentation.poesis.PoesisDeepLinkState.pendingEntryId,
                                autoStartDictation = com.intellidream.daily.presentation.poesis.PoesisDeepLinkState.pendingAutoDictate,
                                onNavigateBack = {
                                    com.intellidream.daily.presentation.poesis.PoesisDeepLinkState.pendingEntryId = null
                                    com.intellidream.daily.presentation.poesis.PoesisDeepLinkState.pendingAutoDictate = false
                                    onSelectTab(NavigationTab.Dashboard)
                                }
                            )
                        }
                        NavigationTab.News -> {
                            com.intellidream.daily.presentation.news.NewsFeedView(
                                repository = newsRepository,
                                settings = settings,
                                onNavigateBack = { onSelectTab(NavigationTab.Dashboard) },
                                onOpenInPrism = { url, title ->
                                    prismRepository.requestOpenUrlInPrism(url, title)
                                    onSelectTab(NavigationTab.Prism)
                                }
                            )
                        }
                        NavigationTab.Cosmos -> {
                            com.intellidream.daily.cosmos.CosmosScreen(
                                onNavigateBack = { onSelectTab(NavigationTab.Dashboard) },
                                onNavigateToWeather = { onSelectTab(NavigationTab.Weather) }
                            )
                        }
                        else -> {
                            Column(
                                modifier = Modifier
                                    .fillMaxSize()
                                    .padding(horizontal = 20.dp, vertical = 8.dp),
                                verticalArrangement = Arrangement.Top,
                                horizontalAlignment = Alignment.CenterHorizontally
                            ) {
                                Row(
                                    modifier = Modifier.fillMaxWidth(),
                                    horizontalArrangement = Arrangement.SpaceBetween,
                                    verticalAlignment = Alignment.CenterVertically
                                ) {
                                    Text(
                                        text = selectedTab.displayName,
                                        color = Color.White,
                                        fontSize = 24.sp,
                                        fontWeight = FontWeight.Bold
                                    )
                                    GlassButton(
                                        onClick = onOpenSettings,
                                        cornerRadius = 12.dp,
                                        paddingHorizontal = 10.dp,
                                        paddingVertical = 10.dp
                                    ) {
                                        Icon(
                                            imageVector = Icons.Rounded.Settings,
                                            contentDescription = "Settings",
                                            tint = Color.White,
                                            modifier = Modifier.size(20.dp)
                                        )
                                    }
                                }

                                Spacer(modifier = Modifier.height(24.dp))

                                GlassCard(
                                    modifier = Modifier.fillMaxWidth(),
                                    cornerRadius = 20.dp,
                                    padding = 24.dp,
                                    intensity = GlassIntensity.Medium
                                ) {
                                    Column {
                                        Text(
                                            text = "${selectedTab.displayName} Hub",
                                            color = ThemeColors.accentBlue,
                                            fontSize = 18.sp,
                                            fontWeight = FontWeight.Bold
                                        )
                                        Spacer(modifier = Modifier.height(8.dp))
                                        Text(
                                            text = "Full parity feature for ${selectedTab.displayName} is scheduled in upcoming phases with Room offline cache and Supabase realtime synchronization.",
                                            color = ThemeColors.textSecondary,
                                            fontSize = 14.sp,
                                            lineHeight = 20.sp
                                        )
                                    }
                                }
                            }
                        }
                    }
                }
            }

            // Floating Glass Capsule Navigation at the bottom (Centered on phone mode, hidden in immersive Cosmos)
            if (selectedTab != NavigationTab.Cosmos) {
                Row(
                    modifier = Modifier
                        .align(Alignment.BottomCenter)
                        .navigationBarsPadding()
                        .padding(bottom = 16.dp),
                    horizontalArrangement = Arrangement.spacedBy(10.dp),
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    FloatingGlassCapsule(
                        selectedTab = selectedTab,
                        onTabSelected = onSelectTab
                    )
                    if (showQuickFeedbackButton) {
                        QuickFeedbackFloatingOrb(
                            isAdmin = isFeedbackAdmin,
                            onQuickCapture = openQuickFeedback,
                            onOpenMyFeedback = {
                                feedbackUserHubTab = AndroidFeedbackUserTab.MY_FEEDBACK
                                showFeedbackUserHubSheet = true
                            },
                            onOpenFeatureBoard = {
                                feedbackUserHubTab = AndroidFeedbackUserTab.FEATURE_BOARD
                                showFeedbackUserHubSheet = true
                            },
                            onOpenAdminHub = openFeedbackAdmin
                        )
                    }
                }
            }

            com.intellidream.daily.presentation.constellation.ConstellationHandoffBanner(
                constellationService = constellationService,
                prismRepository = prismRepository,
                onOpenPrismUrl = { url, title ->
                    prismRepository.requestOpenUrlInPrism(url, title, openInNewTab = true)
                    onSelectTab(NavigationTab.Prism)
                },
                modifier = Modifier
                    .align(Alignment.TopCenter)
                    .statusBarsPadding()
                    .padding(top = 6.dp)
            )
        }

        val pendingCamReq by constellationService.pendingCameraRequest.collectAsStateWithLifecycle()
        if (pendingCamReq != null) {
            com.intellidream.daily.presentation.constellation.OrbitRemoteCameraDialog(
                request = pendingCamReq,
                constellationService = constellationService,
                onDismiss = { constellationService.clearPendingCameraRequest() }
            )
        }

        val isMultiCamPresented by constellationService.isMultiCamDirectorPresented.collectAsStateWithLifecycle()
        if (isMultiCamPresented) {
            com.intellidream.daily.presentation.constellation.OrbitCameraShareViewerDialog(
                constellationService = constellationService,
                onDismiss = { }
            )
        }

        if (showConstellationSheet) {
            com.intellidream.daily.presentation.constellation.ConstellationSheet(
                constellationService = constellationService,
                prismRepository = prismRepository,
                settings = settings,
                onSelectTab = onSelectTab,
                onDismiss = { showConstellationSheet = false }
            )
        }

        if (showFeedbackCaptureSheet) {
            FeedbackQuickCaptureSheet(
                initialModule = mapFeedbackModule(selectedTab),
                isAuthenticated = userProfile != null,
                suggestedSnapshotBytes = suggestedFeedbackSnapshot,
                onDismiss = { showFeedbackCaptureSheet = false }
            )
        }

        if (showFeedbackUserHubSheet) {
            FeedbackHubUserSheet(
                initialTab = feedbackUserHubTab,
                isAuthenticated = userProfile != null,
                onDismiss = { showFeedbackUserHubSheet = false }
            )
        }

        if (showFeedbackAdminScreen) {
            FeedbackAdminScreen(
                onDismiss = {
                    feedbackRepo.lockAdmin()
                    showFeedbackAdminScreen = false
                }
            )
        }
    }
}
