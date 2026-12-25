package com.intellidream.daily.model

import kotlinx.serialization.Serializable

@Serializable
enum class AppTheme(val value: String, val displayName: String) {
    System("system", "System"),
    Dark("dark", "Dark"),
    Light("light", "Light")
}

@Serializable
enum class AppUiSkin(
    val value: String,
    val displayName: String,
    val subtitle: String,
    val shortTag: String
) {
    LiquidGlass("liquidGlass", "Liquid Glass", "Translucent acrylic & ambient glass", "GLASS"),
    LcarsClassic("lcarsClassic", "LCARS Classic", "TNG amber, peach & lavender on OLED black", "TNG"),
    LcarsPicard("lcarsPicard", "LCARS Modern", "Picard cyan, gold & cobalt on OLED black", "PICARD");

    val isLcars: Boolean
        get() = this != LiquidGlass
}

/**
 * Thread-safe volatile mirror of the active local-only LCARS UI skin and sound preference
 * so non-Composable helpers and ThemeColors getters resolve instantaneously (zero Supabase Egress).
 */
object ActiveUiSkinCache {
    @Volatile
    var current: AppUiSkin = AppUiSkin.LiquidGlass

    @Volatile
    var soundEffectsEnabled: Boolean = false

    @Volatile
    var soundVolume: Float = 0.85f

    @Volatile
    var soundNavEnabled: Boolean = true

    @Volatile
    var soundActionsEnabled: Boolean = true

    @Volatile
    var soundAlertsEnabled: Boolean = true

    @Volatile
    var panelCodesEnabled: Boolean = true

    @Volatile
    var commandDeckEnabled: Boolean = true

    @Volatile
    var dockedRailEnabled: Boolean = false
}

@Serializable
enum class GlassIntensity(val value: String, val displayName: String, val blurOpacity: Float) {
    Subtle("subtle", "Subtle", 0.12f),
    Medium("medium", "Medium", 0.20f),
    Prominent("high", "Prominent", 0.32f)
}

@Serializable
enum class WeatherUnitSystem(val value: String, val displayName: String, val tempSymbol: String) {
    Metric("metric", "Metric (°C, m/s)", "°C"),
    Imperial("imperial", "Imperial (°F, mph)", "°F")
}

@Serializable
enum class DashboardWidgetSize(val value: String, val displayName: String, val columnSpan: Int, val rowSpan: Int) {
    Small("1x1", "Small", 1, 1),
    Wide("2x1", "Wide", 2, 1),
    Tall("1x2", "Tall", 1, 2),
    Large("2x2", "Large", 2, 2)
}

@Serializable
enum class DashboardWidgetType(val id: String, val title: String) {
    Weather("weather", "Weather & Atmosphere"),
    News("news", "News & Briefings"),
    Health("health", "Health & Vitals"),
    Stress("stress", "Stress & Mind Balance"),
    Habits("habits", "Habits & Cravings"),
    Finances("finances", "Finances & Markets"),
    TagdosNotes("tagdos_notes", "Tagdos & Notes"),
    Poesis("poesis", "Poesis & Journal"),
    Cosmos("cosmos", "Cosmos & Observatory"),
    Prism("prism", "Prism & Web Studio"),
    Positron("positron", "Positron Studio")
}

@Serializable
data class DashboardWidgetConfig(
    val id: String,
    val size: DashboardWidgetSize = DashboardWidgetSize.Wide,
    val isVisible: Boolean = true
) {
    companion object {
        val defaultLayout: List<DashboardWidgetConfig> = listOf(
            DashboardWidgetConfig(DashboardWidgetType.Weather.id, DashboardWidgetSize.Wide, true),
            DashboardWidgetConfig(DashboardWidgetType.Cosmos.id, DashboardWidgetSize.Wide, true),
            DashboardWidgetConfig(DashboardWidgetType.News.id, DashboardWidgetSize.Wide, true),
            DashboardWidgetConfig(DashboardWidgetType.Health.id, DashboardWidgetSize.Wide, true),
            DashboardWidgetConfig(DashboardWidgetType.Habits.id, DashboardWidgetSize.Wide, true),
            DashboardWidgetConfig(DashboardWidgetType.Finances.id, DashboardWidgetSize.Wide, true),
            DashboardWidgetConfig(DashboardWidgetType.TagdosNotes.id, DashboardWidgetSize.Wide, true),
            DashboardWidgetConfig(DashboardWidgetType.Poesis.id, DashboardWidgetSize.Wide, true),
            DashboardWidgetConfig(DashboardWidgetType.Prism.id, DashboardWidgetSize.Wide, true),
            DashboardWidgetConfig(DashboardWidgetType.Positron.id, DashboardWidgetSize.Wide, true)
        )
    }
}

@Serializable
data class AppSettings(
    // Appearance & Glass (strictly local DataStore, zero Supabase Egress)
    val isGuestMode: Boolean = false,
    val theme: AppTheme = AppTheme.Dark,
    val glassIntensity: GlassIntensity = GlassIntensity.Medium,
    val hapticsEnabled: Boolean = true,
    val uiSkin: AppUiSkin = AppUiSkin.LiquidGlass,
    val lcarsSoundEffectsEnabled: Boolean = false,
    val lcarsSoundVolume: Float = 0.85f,
    val lcarsSoundNavEnabled: Boolean = true,
    val lcarsSoundActionsEnabled: Boolean = true,
    val lcarsSoundAlertsEnabled: Boolean = true,
    val lcarsPanelCodesEnabled: Boolean = true,
    val lcarsCommandDeckEnabled: Boolean = true,
    val lcarsDockedRailEnabled: Boolean = false,
    val lcarsDynamicLauncherIcon: Boolean = false,

    // Weather Preferences
    val weatherAlwaysAutoLocation: Boolean = false,
    val weatherUnitSystem: WeatherUnitSystem = WeatherUnitSystem.Metric,
    val weatherWindUnit: String = "m/s",
    val weatherPressureUnit: String = "hpa",
    val weatherShowSunrise: Boolean = true,
    val weatherShowHumidity: Boolean = true,

    // Health & Vitals
    val healthMockDataEnabled: Boolean = false,
    val healthSleepTargetHours: Double = 8.0,

    // Habits Tracking
    val habitsWaterTargetLiters: Double = 2.0,
    val habitsRemindersEnabled: Boolean = true,

    // News Configuration
    val newsAutoRefreshOnStartup: Boolean = true,
    val newsShowImages: Boolean = true,
    val newsMediumUsername: String? = null,
    val newsMediumReadingListUrl: String? = null,
    val newsSubstackUsername: String? = null,

    // Cloud & Sync
    val cloudSyncEnabled: Boolean = true,
    val lastSyncTimestamp: Long? = null,
    val watchSyncFrequency: Int = 15,

    // Smart Periodic Briefing
    val smartBriefingEnabled: Boolean = true,
    val smartBriefingAutoMorning: Boolean = true,
    val geminiApiKey: String? = null,

    // Cosmos & Night Sky Observatory
    val nasaApiKey: String? = null,
    val cosmosWeatherEndpoint: String? = null,
    val cosmosWeatherApiKey: String? = null,
    val cosmosNotifyIssPasses: Boolean = false,
    val cosmosNotifyAurora: Boolean = false,
    val cosmosNotifyPristineSky: Boolean = false,

    // Prism Assisted Web Studio
    val prismSearchEngine: String = "google",
    val prismShieldEnabled: Boolean = true,
    val prismShieldAllowlist: List<String> = emptyList(),
    val prismClipboardDetectEnabled: Boolean = true,
    val prismTabSleepMinutes: Int = 15,
    val prismVerticalTabsEnabled: Boolean = false,
    val prismVerticalTabsPinned: Boolean = true,
    val prismOpenNewTabsInBackground: Boolean = false,

    // Positron Agentic Coding Studio
    val positronEnabled: Boolean = true,
    val positronDaemonUrl: String = "",
    val positronDaemonToken: String = "",
    val positronDefaultModel: String = "gemini-3-pro",
    val positronDefaultMode: String = "safe-worktree",
    val positronDefaultNodeKey: String = "",

    // Loreen Veil (Visual Privacy Shield for Tagdos & Notes)
    val loreenVeilUnlocked: Boolean = false,
    val loreenVeilEnabled: Boolean = false,
    val loreenVeilApplyToTagdos: Boolean = true,
    val loreenVeilApplyToNotes: Boolean = true,
    val loreenVeilApplyToPoesis: Boolean = true,
    val loreenVeilApplyToWidgets: Boolean = false,
    val loreenVeilRequireBiometricsForPeek: Boolean = false,

    // Dashboard Layout
    val dashboardWidgets: List<DashboardWidgetConfig> = DashboardWidgetConfig.defaultLayout
) {
    val isLoreenVeilActiveForTagdos: Boolean
        get() = loreenVeilUnlocked && loreenVeilEnabled && loreenVeilApplyToTagdos

    val isLoreenVeilActiveForNotes: Boolean
        get() = loreenVeilUnlocked && loreenVeilEnabled && loreenVeilApplyToNotes

    val isLoreenVeilActiveForPoesis: Boolean
        get() = loreenVeilUnlocked && loreenVeilEnabled && loreenVeilApplyToPoesis

    val isLoreenVeilActiveForWidgets: Boolean
        get() = loreenVeilUnlocked && loreenVeilEnabled && loreenVeilApplyToWidgets
}

fun AppSettings.ensureCanonicalWidgets(): AppSettings {
    val existingIds = dashboardWidgets.map { it.id }.toSet()
    val missing = DashboardWidgetConfig.defaultLayout.filter { it.id !in existingIds }
    if (missing.isEmpty()) return this

    val list = dashboardWidgets.toMutableList()
    val weatherIdx = list.indexOfFirst { it.id == DashboardWidgetType.Weather.id }
    missing.forEach { cfg ->
        if (cfg.id == DashboardWidgetType.Cosmos.id && weatherIdx >= 0) {
            list.add(weatherIdx + 1, cfg)
        } else {
            list.add(cfg)
        }
    }
    return copy(dashboardWidgets = list)
}
