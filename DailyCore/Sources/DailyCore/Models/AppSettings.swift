import Foundation

/// Application-wide user preferences and settings, mirroring the WinUI AppSettings schema
/// and synchronized across Apple platforms (iOS, macOS, and watchOS) via App Groups.
public struct AppSettings: Codable, Equatable, Sendable {
    // MARK: - Appearance & Tactile Glass
    public var theme: AppTheme = .dark
    public var glassIntensity: GlassIntensity = .medium
    public var hapticsEnabled: Bool = true
    public var uiSkin: AppUISkin = .liquidGlass
    public var lcarsSoundEffectsEnabled: Bool = false
    public var lcarsSoundVolume: Double = 0.85
    public var lcarsSoundNavEnabled: Bool = true
    public var lcarsSoundActionsEnabled: Bool = true
    public var lcarsSoundAlertsEnabled: Bool = true
    public var lcarsPanelCodesEnabled: Bool = true
    public var lcarsCommandDeckEnabled: Bool = true
    public var lcarsDockedRailEnabled: Bool = false
    public var syncAppIconWithSkin: Bool = true
    
    // MARK: - Weather Preferences
    public var weatherAlwaysAutoLocation: Bool = false
    public var weatherUnitSystem: WeatherUnitSystem = .metric
    public var weatherWindUnit: String = "m/s"
    public var weatherPressureUnit: String = "hpa"
    public var weatherShowSunrise: Bool = true
    public var weatherShowHumidity: Bool = true
    
    // MARK: - Health & Vitals
    public var healthMockDataEnabled: Bool = false
    public var healthSleepTargetHours: Double = 8.0
    
    // MARK: - Habits Tracking
    public var habitsWaterTargetLiters: Double = 2.0
    public var habitsRemindersEnabled: Bool = true
    
    // MARK: - News Configuration
    public var newsAutoRefreshOnStartup: Bool = true
    public var newsShowImages: Bool = true
    public var newsMediumUsername: String? = nil
    public var newsMediumReadingListUrl: String? = nil
    public var newsSubstackUsername: String? = nil
    
    // MARK: - Cloud & Sync
    public var cloudSyncEnabled: Bool = true
    public var lastSyncTimestamp: Date? = nil
    public var watchSyncFrequency: Int = 15
    
    // MARK: - Smart Periodic Briefing & Summary
    public var smartBriefingEnabled: Bool = true
    public var smartBriefingAutoMorning: Bool = true
    public var geminiApiKey: String? = nil

    // MARK: - Cosmos & Night Sky Observatory
    public var nasaApiKey: String? = nil
    public var cosmosWeatherEndpoint: String? = nil
    public var cosmosWeatherApiKey: String? = nil
    public var cosmosNotifyIssPasses: Bool = false
    public var cosmosNotifyAurora: Bool = false
    public var cosmosNotifyPristineSky: Bool = false
    public var macMenuBarShowNightSky: Bool = false

    // MARK: - Prism Assisted Web Studio
    public var prismSearchEngine: PrismSearchEngine = .google
    public var prismShieldEnabled: Bool = true
    public var prismShieldAllowlist: [String] = []
    public var prismClipboardDetectEnabled: Bool = true
    public var prismTabSleepMinutes: Int = 15
    public var prismVerticalTabsEnabled: Bool = false
    public var prismVerticalTabsPinned: Bool = true
    public var prismOpenNewTabsInBackground: Bool = false

    // MARK: - Loreen Veil (Visual Privacy Shield for Tagdos & Notes)
    public var loreenVeilUnlocked: Bool = false
    public var loreenVeilEnabled: Bool = false
    public var loreenVeilApplyToTagdos: Bool = true
    public var loreenVeilApplyToNotes: Bool = true
    public var loreenVeilApplyToPoesis: Bool = true
    public var loreenVeilApplyToWidgets: Bool = false
    public var loreenVeilRequireBiometricsForPeek: Bool = false

    // MARK: - Positron (Integrated Agentic Coding Studio)
    public var positronEnabled: Bool = true
    public var positronDaemonURL: String = "http://127.0.0.1:19850"
    public var positronDaemonToken: String = ""
    public var positronDefaultProvider: String = "antigravity"
    public var positronDefaultModel: String = "gemini-4-neon-high"
    public var positronDefaultMode: String = "safe-worktree"
    
    // MARK: - Dashboard Layout
    public var dashboardWidgets: [DashboardWidgetConfig] = DashboardWidgetConfig.defaultLayout
    
    public var isLoreenVeilActiveForTagdos: Bool {
        loreenVeilUnlocked && loreenVeilEnabled && loreenVeilApplyToTagdos
    }
    
    public var isLoreenVeilActiveForNotes: Bool {
        loreenVeilUnlocked && loreenVeilEnabled && loreenVeilApplyToNotes
    }
    
    public var isLoreenVeilActiveForPoesis: Bool {
        loreenVeilUnlocked && loreenVeilEnabled && loreenVeilApplyToPoesis
    }
    
    public var isLoreenVeilActiveForWidgets: Bool {
        loreenVeilUnlocked && loreenVeilEnabled && loreenVeilApplyToWidgets
    }
    
    public init() {}
    
    enum CodingKeys: String, CodingKey {
        case theme, glassIntensity, hapticsEnabled, uiSkin, lcarsSoundEffectsEnabled
        case lcarsSoundVolume, lcarsSoundNavEnabled, lcarsSoundActionsEnabled, lcarsSoundAlertsEnabled, lcarsPanelCodesEnabled
        case lcarsCommandDeckEnabled, lcarsDockedRailEnabled, syncAppIconWithSkin
        case weatherAlwaysAutoLocation, weatherUnitSystem, weatherWindUnit, weatherPressureUnit, weatherShowSunrise, weatherShowHumidity
        case healthMockDataEnabled, healthSleepTargetHours
        case habitsWaterTargetLiters, habitsRemindersEnabled
        case newsAutoRefreshOnStartup, newsShowImages, newsMediumUsername, newsMediumReadingListUrl, newsSubstackUsername
        case cloudSyncEnabled, lastSyncTimestamp, watchSyncFrequency
        case smartBriefingEnabled, smartBriefingAutoMorning, geminiApiKey
        case nasaApiKey, cosmosWeatherEndpoint, cosmosWeatherApiKey
        case cosmosNotifyIssPasses, cosmosNotifyAurora, cosmosNotifyPristineSky, macMenuBarShowNightSky
        case prismSearchEngine, prismShieldEnabled, prismShieldAllowlist, prismClipboardDetectEnabled, prismTabSleepMinutes, prismVerticalTabsEnabled, prismVerticalTabsPinned, prismOpenNewTabsInBackground
        case loreenVeilUnlocked, loreenVeilEnabled, loreenVeilApplyToTagdos, loreenVeilApplyToNotes, loreenVeilApplyToPoesis, loreenVeilApplyToWidgets, loreenVeilRequireBiometricsForPeek
        case positronEnabled, positronDaemonURL, positronDaemonToken, positronDefaultProvider, positronDefaultModel, positronDefaultMode
        case dashboardWidgets
    }
    
    public init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        self.theme = try c.decodeIfPresent(AppTheme.self, forKey: .theme) ?? .dark
        self.glassIntensity = try c.decodeIfPresent(GlassIntensity.self, forKey: .glassIntensity) ?? .medium
        self.hapticsEnabled = try c.decodeIfPresent(Bool.self, forKey: .hapticsEnabled) ?? true
        self.uiSkin = try c.decodeIfPresent(AppUISkin.self, forKey: .uiSkin) ?? .liquidGlass
        self.lcarsSoundEffectsEnabled = try c.decodeIfPresent(Bool.self, forKey: .lcarsSoundEffectsEnabled) ?? false
        self.lcarsSoundVolume = try c.decodeIfPresent(Double.self, forKey: .lcarsSoundVolume) ?? 0.85
        self.lcarsSoundNavEnabled = try c.decodeIfPresent(Bool.self, forKey: .lcarsSoundNavEnabled) ?? true
        self.lcarsSoundActionsEnabled = try c.decodeIfPresent(Bool.self, forKey: .lcarsSoundActionsEnabled) ?? true
        self.lcarsSoundAlertsEnabled = try c.decodeIfPresent(Bool.self, forKey: .lcarsSoundAlertsEnabled) ?? true
        self.lcarsPanelCodesEnabled = try c.decodeIfPresent(Bool.self, forKey: .lcarsPanelCodesEnabled) ?? true
        self.lcarsCommandDeckEnabled = try c.decodeIfPresent(Bool.self, forKey: .lcarsCommandDeckEnabled) ?? true
        self.lcarsDockedRailEnabled = try c.decodeIfPresent(Bool.self, forKey: .lcarsDockedRailEnabled) ?? false
        self.syncAppIconWithSkin = try c.decodeIfPresent(Bool.self, forKey: .syncAppIconWithSkin) ?? true
        self.weatherAlwaysAutoLocation = try c.decodeIfPresent(Bool.self, forKey: .weatherAlwaysAutoLocation) ?? false
        self.weatherUnitSystem = try c.decodeIfPresent(WeatherUnitSystem.self, forKey: .weatherUnitSystem) ?? .metric
        self.weatherWindUnit = try c.decodeIfPresent(String.self, forKey: .weatherWindUnit) ?? "m/s"
        self.weatherPressureUnit = try c.decodeIfPresent(String.self, forKey: .weatherPressureUnit) ?? "hpa"
        self.weatherShowSunrise = try c.decodeIfPresent(Bool.self, forKey: .weatherShowSunrise) ?? true
        self.weatherShowHumidity = try c.decodeIfPresent(Bool.self, forKey: .weatherShowHumidity) ?? true
        self.healthMockDataEnabled = try c.decodeIfPresent(Bool.self, forKey: .healthMockDataEnabled) ?? false
        self.healthSleepTargetHours = try c.decodeIfPresent(Double.self, forKey: .healthSleepTargetHours) ?? 8.0
        self.habitsWaterTargetLiters = try c.decodeIfPresent(Double.self, forKey: .habitsWaterTargetLiters) ?? 2.0
        self.habitsRemindersEnabled = try c.decodeIfPresent(Bool.self, forKey: .habitsRemindersEnabled) ?? true
        self.newsAutoRefreshOnStartup = try c.decodeIfPresent(Bool.self, forKey: .newsAutoRefreshOnStartup) ?? true
        self.newsShowImages = try c.decodeIfPresent(Bool.self, forKey: .newsShowImages) ?? true
        self.newsMediumUsername = try c.decodeIfPresent(String.self, forKey: .newsMediumUsername)
        self.newsMediumReadingListUrl = try c.decodeIfPresent(String.self, forKey: .newsMediumReadingListUrl)
        self.newsSubstackUsername = try c.decodeIfPresent(String.self, forKey: .newsSubstackUsername)
        self.cloudSyncEnabled = try c.decodeIfPresent(Bool.self, forKey: .cloudSyncEnabled) ?? true
        self.lastSyncTimestamp = try c.decodeIfPresent(Date.self, forKey: .lastSyncTimestamp)
        self.watchSyncFrequency = try c.decodeIfPresent(Int.self, forKey: .watchSyncFrequency) ?? 15
        self.smartBriefingEnabled = try c.decodeIfPresent(Bool.self, forKey: .smartBriefingEnabled) ?? true
        self.smartBriefingAutoMorning = try c.decodeIfPresent(Bool.self, forKey: .smartBriefingAutoMorning) ?? true
        self.geminiApiKey = try c.decodeIfPresent(String.self, forKey: .geminiApiKey)
        self.nasaApiKey = try c.decodeIfPresent(String.self, forKey: .nasaApiKey)
        self.cosmosWeatherEndpoint = try c.decodeIfPresent(String.self, forKey: .cosmosWeatherEndpoint)
        self.cosmosWeatherApiKey = try c.decodeIfPresent(String.self, forKey: .cosmosWeatherApiKey)
        self.cosmosNotifyIssPasses = try c.decodeIfPresent(Bool.self, forKey: .cosmosNotifyIssPasses) ?? false
        self.cosmosNotifyAurora = try c.decodeIfPresent(Bool.self, forKey: .cosmosNotifyAurora) ?? false
        self.cosmosNotifyPristineSky = try c.decodeIfPresent(Bool.self, forKey: .cosmosNotifyPristineSky) ?? false
        self.macMenuBarShowNightSky = try c.decodeIfPresent(Bool.self, forKey: .macMenuBarShowNightSky) ?? false
        self.prismSearchEngine = try c.decodeIfPresent(PrismSearchEngine.self, forKey: .prismSearchEngine) ?? .google
        self.prismShieldEnabled = try c.decodeIfPresent(Bool.self, forKey: .prismShieldEnabled) ?? true
        self.prismShieldAllowlist = try c.decodeIfPresent([String].self, forKey: .prismShieldAllowlist) ?? []
        self.prismClipboardDetectEnabled = try c.decodeIfPresent(Bool.self, forKey: .prismClipboardDetectEnabled) ?? true
        self.prismTabSleepMinutes = try c.decodeIfPresent(Int.self, forKey: .prismTabSleepMinutes) ?? 15
        self.prismVerticalTabsEnabled = try c.decodeIfPresent(Bool.self, forKey: .prismVerticalTabsEnabled) ?? false
        self.prismVerticalTabsPinned = try c.decodeIfPresent(Bool.self, forKey: .prismVerticalTabsPinned) ?? true
        self.prismOpenNewTabsInBackground = try c.decodeIfPresent(Bool.self, forKey: .prismOpenNewTabsInBackground) ?? false
        self.loreenVeilUnlocked = try c.decodeIfPresent(Bool.self, forKey: .loreenVeilUnlocked) ?? false
        self.loreenVeilEnabled = try c.decodeIfPresent(Bool.self, forKey: .loreenVeilEnabled) ?? false
        self.loreenVeilApplyToTagdos = try c.decodeIfPresent(Bool.self, forKey: .loreenVeilApplyToTagdos) ?? true
        self.loreenVeilApplyToNotes = try c.decodeIfPresent(Bool.self, forKey: .loreenVeilApplyToNotes) ?? true
        self.loreenVeilApplyToPoesis = try c.decodeIfPresent(Bool.self, forKey: .loreenVeilApplyToPoesis) ?? true
        self.loreenVeilApplyToWidgets = try c.decodeIfPresent(Bool.self, forKey: .loreenVeilApplyToWidgets) ?? false
        self.loreenVeilRequireBiometricsForPeek = try c.decodeIfPresent(Bool.self, forKey: .loreenVeilRequireBiometricsForPeek) ?? false
        self.positronEnabled = try c.decodeIfPresent(Bool.self, forKey: .positronEnabled) ?? true
        self.positronDaemonURL = try c.decodeIfPresent(String.self, forKey: .positronDaemonURL) ?? "http://127.0.0.1:19850"
        self.positronDaemonToken = try c.decodeIfPresent(String.self, forKey: .positronDaemonToken) ?? ""
        self.positronDefaultProvider = try c.decodeIfPresent(String.self, forKey: .positronDefaultProvider) ?? "antigravity"
        self.positronDefaultModel = try c.decodeIfPresent(String.self, forKey: .positronDefaultModel) ?? "gemini-4-neon-high"
        self.positronDefaultMode = try c.decodeIfPresent(String.self, forKey: .positronDefaultMode) ?? "safe-worktree"
        
        let loadedWidgets = try c.decodeIfPresent([DashboardWidgetConfig].self, forKey: .dashboardWidgets)
        if let loadedWidgets = loadedWidgets, !loadedWidgets.isEmpty {
            var configured = loadedWidgets
            for defaultWidget in DashboardWidgetConfig.defaultLayout {
                if !configured.contains(where: { $0.id == defaultWidget.id }) {
                    configured.append(defaultWidget)
                }
            }
            self.dashboardWidgets = configured
        } else {
            self.dashboardWidgets = DashboardWidgetConfig.defaultLayout
        }
    }
    
    public func encode(to encoder: Encoder) throws {
        var c = encoder.container(keyedBy: CodingKeys.self)
        try c.encode(theme, forKey: .theme)
        try c.encode(glassIntensity, forKey: .glassIntensity)
        try c.encode(hapticsEnabled, forKey: .hapticsEnabled)
        try c.encode(uiSkin, forKey: .uiSkin)
        try c.encode(lcarsSoundEffectsEnabled, forKey: .lcarsSoundEffectsEnabled)
        try c.encode(lcarsSoundVolume, forKey: .lcarsSoundVolume)
        try c.encode(lcarsSoundNavEnabled, forKey: .lcarsSoundNavEnabled)
        try c.encode(lcarsSoundActionsEnabled, forKey: .lcarsSoundActionsEnabled)
        try c.encode(lcarsSoundAlertsEnabled, forKey: .lcarsSoundAlertsEnabled)
        try c.encode(lcarsPanelCodesEnabled, forKey: .lcarsPanelCodesEnabled)
        try c.encode(lcarsCommandDeckEnabled, forKey: .lcarsCommandDeckEnabled)
        try c.encode(lcarsDockedRailEnabled, forKey: .lcarsDockedRailEnabled)
        try c.encode(syncAppIconWithSkin, forKey: .syncAppIconWithSkin)
        try c.encode(weatherAlwaysAutoLocation, forKey: .weatherAlwaysAutoLocation)
        try c.encode(weatherUnitSystem, forKey: .weatherUnitSystem)
        try c.encode(weatherWindUnit, forKey: .weatherWindUnit)
        try c.encode(weatherPressureUnit, forKey: .weatherPressureUnit)
        try c.encode(weatherShowSunrise, forKey: .weatherShowSunrise)
        try c.encode(weatherShowHumidity, forKey: .weatherShowHumidity)
        try c.encode(healthMockDataEnabled, forKey: .healthMockDataEnabled)
        try c.encode(healthSleepTargetHours, forKey: .healthSleepTargetHours)
        try c.encode(habitsWaterTargetLiters, forKey: .habitsWaterTargetLiters)
        try c.encode(habitsRemindersEnabled, forKey: .habitsRemindersEnabled)
        try c.encode(newsAutoRefreshOnStartup, forKey: .newsAutoRefreshOnStartup)
        try c.encode(newsShowImages, forKey: .newsShowImages)
        try c.encodeIfPresent(newsMediumUsername, forKey: .newsMediumUsername)
        try c.encodeIfPresent(newsMediumReadingListUrl, forKey: .newsMediumReadingListUrl)
        try c.encodeIfPresent(newsSubstackUsername, forKey: .newsSubstackUsername)
        try c.encode(cloudSyncEnabled, forKey: .cloudSyncEnabled)
        try c.encodeIfPresent(lastSyncTimestamp, forKey: .lastSyncTimestamp)
        try c.encode(watchSyncFrequency, forKey: .watchSyncFrequency)
        try c.encode(smartBriefingEnabled, forKey: .smartBriefingEnabled)
        try c.encode(smartBriefingAutoMorning, forKey: .smartBriefingAutoMorning)
        try c.encodeIfPresent(geminiApiKey, forKey: .geminiApiKey)
        try c.encodeIfPresent(nasaApiKey, forKey: .nasaApiKey)
        try c.encodeIfPresent(cosmosWeatherEndpoint, forKey: .cosmosWeatherEndpoint)
        try c.encodeIfPresent(cosmosWeatherApiKey, forKey: .cosmosWeatherApiKey)
        try c.encode(cosmosNotifyIssPasses, forKey: .cosmosNotifyIssPasses)
        try c.encode(cosmosNotifyAurora, forKey: .cosmosNotifyAurora)
        try c.encode(cosmosNotifyPristineSky, forKey: .cosmosNotifyPristineSky)
        try c.encode(macMenuBarShowNightSky, forKey: .macMenuBarShowNightSky)
        try c.encode(prismSearchEngine, forKey: .prismSearchEngine)
        try c.encode(prismShieldEnabled, forKey: .prismShieldEnabled)
        try c.encode(prismShieldAllowlist, forKey: .prismShieldAllowlist)
        try c.encode(prismClipboardDetectEnabled, forKey: .prismClipboardDetectEnabled)
        try c.encode(prismTabSleepMinutes, forKey: .prismTabSleepMinutes)
        try c.encode(prismVerticalTabsEnabled, forKey: .prismVerticalTabsEnabled)
        try c.encode(prismVerticalTabsPinned, forKey: .prismVerticalTabsPinned)
        try c.encode(prismOpenNewTabsInBackground, forKey: .prismOpenNewTabsInBackground)
        try c.encode(loreenVeilUnlocked, forKey: .loreenVeilUnlocked)
        try c.encode(loreenVeilEnabled, forKey: .loreenVeilEnabled)
        try c.encode(loreenVeilApplyToTagdos, forKey: .loreenVeilApplyToTagdos)
        try c.encode(loreenVeilApplyToNotes, forKey: .loreenVeilApplyToNotes)
        try c.encode(loreenVeilApplyToPoesis, forKey: .loreenVeilApplyToPoesis)
        try c.encode(loreenVeilApplyToWidgets, forKey: .loreenVeilApplyToWidgets)
        try c.encode(loreenVeilRequireBiometricsForPeek, forKey: .loreenVeilRequireBiometricsForPeek)
        try c.encode(positronEnabled, forKey: .positronEnabled)
        try c.encode(positronDaemonURL, forKey: .positronDaemonURL)
        try c.encode(positronDaemonToken, forKey: .positronDaemonToken)
        try c.encode(positronDefaultProvider, forKey: .positronDefaultProvider)
        try c.encode(positronDefaultModel, forKey: .positronDefaultModel)
        try c.encode(positronDefaultMode, forKey: .positronDefaultMode)
        try c.encode(dashboardWidgets, forKey: .dashboardWidgets)
    }
}

public enum AppTheme: String, Codable, CaseIterable, Sendable {
    case system = "system"
    case dark = "dark"
    case light = "light"
    
    public var displayName: String {
        switch self {
        case .system: return "System"
        case .dark: return "Dark"
        case .light: return "Light"
        }
    }
}

/// Selectable visual interface engine & chrome shell preset (strictly local, zero Supabase Egress).
public enum AppUISkin: String, Codable, CaseIterable, Identifiable, Sendable {
    case liquidGlass = "liquidGlass"
    case lcarsClassic = "lcarsClassic"
    case lcarsPicard = "lcarsPicard"
    
    public var id: String { rawValue }
    
    public var isLcars: Bool {
        self != .liquidGlass
    }
    
    public var displayName: String {
        switch self {
        case .liquidGlass: return "Liquid Glass"
        case .lcarsClassic: return "LCARS Classic"
        case .lcarsPicard: return "LCARS Modern"
        }
    }
    
    public var subtitle: String {
        switch self {
        case .liquidGlass: return "Translucent acrylic & ambient glass"
        case .lcarsClassic: return "TNG amber, peach & lavender on OLED black"
        case .lcarsPicard: return "Picard cyan, gold & cobalt on OLED black"
        }
    }
    
    public var shortTag: String {
        switch self {
        case .liquidGlass: return "GLASS"
        case .lcarsClassic: return "TNG"
        case .lcarsPicard: return "PICARD"
        }
    }
}

/// Thread-safe lock-protected mirror of the active `AppUISkin` so static design-token
/// accessors (`ThemeColors`) can resolve skin-aware values safely across isolation domains.
public enum ActiveUISkinCache {
    private static let lock = NSLock()
    nonisolated(unsafe) private static var _current: AppUISkin = .liquidGlass
    
    public static var current: AppUISkin {
        get {
            lock.lock()
            defer { lock.unlock() }
            return _current
        }
        set {
            lock.lock()
            _current = newValue
            lock.unlock()
        }
    }
}

public enum GlassIntensity: String, Codable, CaseIterable, Sendable {
    case subtle = "subtle"
    case medium = "medium"
    case high = "high"
    
    public var displayName: String {
        switch self {
        case .subtle: return "Subtle"
        case .medium: return "Medium"
        case .high: return "Prominent"
        }
    }
    
    public var blurOpacity: Double {
        switch self {
        case .subtle: return 0.12
        case .medium: return 0.20
        case .high: return 0.32
        }
    }
}

public enum WeatherUnitSystem: String, Codable, CaseIterable, Sendable {
    case metric = "metric"
    case imperial = "imperial"
    
    public var displayName: String {
        switch self {
        case .metric: return "Metric (°C, m/s)"
        case .imperial: return "Imperial (°F, mph)"
        }
    }
    
    public var temperatureSymbol: String {
        switch self {
        case .metric: return "°C"
        case .imperial: return "°F"
        }
    }
}
