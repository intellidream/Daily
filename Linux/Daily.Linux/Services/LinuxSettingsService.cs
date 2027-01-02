using System.Text.Json;

namespace Daily.Linux.Services;

public sealed class LinuxAppSettings
{
    public string UiSkin { get; set; } = AppUiSkinExtensions.LiquidGlassKey;
    public string GlassIntensity { get; set; } = "Standard"; // "Subtle" | "Standard" | "Vibrant"
    public string NavStyle { get; set; } = "FloatingCapsule"; // "FloatingCapsule" | "Sidebar"
    public bool SidebarCollapsed { get; set; } = false;
    public bool LcarsSoundEffectsEnabled { get; set; } = false;
    public double LcarsSoundVolume { get; set; } = 0.85;
    public bool LcarsSoundNavEnabled { get; set; } = true;
    public bool LcarsSoundActionsEnabled { get; set; } = true;
    public bool LcarsSoundAlertsEnabled { get; set; } = true;
    public bool SyncAppIconWithSkin { get; set; } = true;
    public bool CloseToTray { get; set; } = true;
    public bool UseDualPaneWorkspace { get; set; } = true;
    public bool LcarsPanelCodesEnabled { get; set; } = true;
    public bool LcarsCommandDeckEnabled { get; set; } = true;
    public double HabitsWaterTargetLiters { get; set; } = 2.0;
    public bool HabitsRemindersEnabled { get; set; } = false;
    public double HabitsSmokesBaseline { get; set; } = 10;
    public int SmokesPerPack { get; set; } = 20;
    public double SmokesPackCost { get; set; } = 26.50;
    public string SmokesCurrency { get; set; } = "RON";
    public double HealthSleepTargetHours { get; set; } = 8.0;
    public List<string> HealthDevicePriorityOrder { get; set; } = [];
    public bool LaunchAtLogin { get; set; } = false;
    public bool LastLocationIsAuto { get; set; } = true;

    // Weather preferences
    public double? LastLatitude { get; set; }
    public double? LastLongitude { get; set; }
    public string? LastLocationName { get; set; }
    public string UnitSystem { get; set; } = "metric"; // "metric" | "imperial"

    // Loreen Veil (local visual privacy shield)
    public bool LoreenVeilUnlocked { get; set; } = false;
    public bool LoreenVeilEnabled { get; set; } = false;
    public bool LoreenVeilApplyToTagdos { get; set; } = true;
    public bool LoreenVeilApplyToNotes { get; set; } = true;
    public bool LoreenVeilApplyToPoesis { get; set; } = true;
    public bool LoreenVeilApplyToWidgets { get; set; } = true;

    public bool CloudSyncEnabled { get; set; } = true;
    public DateTime? LastSyncUtc { get; set; }

    public int WindowWidth { get; set; } = 1120;
    public int WindowHeight { get; set; } = 780;
    public int MasterPaneWidth { get; set; } = 440;
    public int? WindowX { get; set; }
    public int? WindowY { get; set; }
    public bool WindowMaximized { get; set; } = false;
    public bool GuestModeDismissedLogin { get; set; } = false;

    // Phase 4: Orbit Constellation & Positron
    public string? OrbitDeviceKey { get; set; }
    public string OrbitWatchSyncFrequency { get; set; } = "realtime"; // "realtime" | "15m" | "30m" | "manual"
    public string TopBarDisplayMode { get; set; } = "icon_and_weather";
    public string PositronDaemonUrl { get; set; } = "http://127.0.0.1:19850";
    public string? PositronDaemonToken { get; set; }
    public string? PositronDefaultNodeKey { get; set; }
    public string PositronDefaultProvider { get; set; } = "antigravity";
    public string PositronDefaultModel { get; set; } = "gemini-3-pro";
    public string PositronDefaultMode { get; set; } = "safe-worktree";

    // Polish Sprint 6 v2: News Reader & Prism Research Studio preferences
    public string NewsReaderTheme { get; set; } = "dark"; // "dark" | "sepia"
    public double NewsReaderFontScale { get; set; } = 1.0; // 0.8 .. 1.5
    public bool NewsAutoRefreshOnStartup { get; set; } = true;
    public bool NewsShowImages { get; set; } = true;
    public string? NewsMediumUsername { get; set; }
    public string? NewsMediumReadingListUrl { get; set; }
    public string? NewsSubstackUsername { get; set; }
    public string PrismSearchEngine { get; set; } = "google"; // "google" | "duckduckgo" | "brave" | "perplexity"
    public bool PrismVerticalTabs { get; set; } = false;
    public bool PrismSideStudioFloating { get; set; } = false;

    // Cosmos Observatory preferences
    public bool CosmosNotifyIssPasses { get; set; } = true;
    public bool CosmosNotifyAurora { get; set; } = true;
    public bool CosmosNotifyPristineSky { get; set; } = true;
    public string? NasaApiKey { get; set; }
    public string? CosmosWeatherEndpoint { get; set; }
    public string? CosmosWeatherApiKey { get; set; }

    // Features & Dashboard card visibility
    public bool WeatherAlwaysAutoLocation { get; set; } = true;
    public bool ShowDashboardWeather { get; set; } = true;
    public bool ShowDashboardHabits { get; set; } = true;
    public bool ShowDashboardHealth { get; set; } = true;
    public bool ShowDashboardFinances { get; set; } = true;
    public bool ShowDashboardTagdos { get; set; } = true;
    public bool ShowDashboardCosmos { get; set; } = true;
    public bool ShowDashboardNews { get; set; } = true;
    public bool ShowDashboardCalendar { get; set; } = true;
    public bool ShowDashboardPoesis { get; set; } = true;
    public bool ShowDashboardStress { get; set; } = true;
    public bool ShowDashboardPositron { get; set; } = true;
    public List<DashboardWidgetItemConfig>? DashboardWidgets { get; set; }

    // Phase 5: Smart Briefing & Local AI
    public bool SmartBriefingEnabled { get; set; } = true;
    public bool SmartBriefingAutoMorning { get; set; } = true;
    public bool SmartBriefingNotifications { get; set; } = true;
    public string OllamaBaseUrl { get; set; } = "http://127.0.0.1:11434";
    public string OllamaPreferredModel { get; set; } = "";
    public string GeminiApiKey { get; set; } = "";
    public string? LastAutoMorningBriefingDate { get; set; }
    public string? LastNotifiedBriefingKey { get; set; }

    // Phase 6: DayOne Glance & Desktop Widgets
    public bool GlanceOpenOnTrayClick { get; set; } = true;
    public bool WidgetsAlwaysOnTop { get; set; } = false;
    public bool WidgetsLockPositions { get; set; } = false;
    public Dictionary<string, WidgetPlacement> EnabledWidgets { get; set; } = new();
    public List<string> LastEnabledWidgets { get; set; } = [];

    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsLoreenVeilActive => LoreenVeilUnlocked && LoreenVeilEnabled;
}

public sealed class WidgetPlacement
{
    public bool Enabled { get; set; }
    public int X { get; set; } = 48;
    public int Y { get; set; } = 72;
    public string Size { get; set; } = "Medium"; // "Small" | "Medium" | "Large"
    public int? CustomWidth { get; set; }
    public int? CustomHeight { get; set; }
    public double Opacity { get; set; } = 0.92; // 0.45 .. 1.0
    public bool? IsLocked { get; set; }
    public bool? AlwaysOnTop { get; set; }

    public static string NormalizeKind(string kind) => (kind ?? "").Trim().ToLowerInvariant() switch
    {
        "glance" => "combined",
        "habits" => "bubbles",
        "weather_cosmos" => "weather",
        var k => k
    };
}

public static class LinuxSettingsService
{
    private static readonly object _sync = new();
    private static LinuxAppSettings? _cached;
    private static DateTime _cachedWriteUtc;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public static LinuxAppSettings Load()
    {
        lock (_sync)
        {
            var path = LinuxStoragePaths.SettingsFilePath;
            try
            {
                if (File.Exists(path))
                {
                    var writeUtc = File.GetLastWriteTimeUtc(path);
                    if (_cached != null && writeUtc == _cachedWriteUtc)
                        return _cached;

                    var json = File.ReadAllText(path);
                    var loaded = JsonSerializer.Deserialize<LinuxAppSettings>(json, JsonOptions);
                    if (loaded != null)
                    {
                        _cached = loaded;
                        _cachedWriteUtc = writeUtc;
                        return loaded;
                    }
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[LinuxSettings] Load warning: {ex.Message}");
            }

            _cached ??= new LinuxAppSettings();
            return _cached;
        }
    }

    public static void Save(LinuxAppSettings settings)
    {
        lock (_sync)
        {
            try
            {
                LinuxStoragePaths.EnsureDirectories();
                var path = LinuxStoragePaths.SettingsFilePath;
                var temp = path + $".{Environment.ProcessId}.tmp";
                var json = JsonSerializer.Serialize(settings, JsonOptions);
                File.WriteAllText(temp, json);
                LinuxStoragePaths.SetPrivateFilePermissions(temp);
                File.Move(temp, path, overwrite: true);
                LinuxStoragePaths.SetPrivateFilePermissions(path);
                _cached = settings;
                _cachedWriteUtc = File.GetLastWriteTimeUtc(path);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[LinuxSettings] Save warning: {ex.Message}");
            }
        }
    }

    public static LinuxAppSettings Update(Action<LinuxAppSettings> mutate)
    {
        lock (_sync)
        {
            var settings = Load();
            mutate(settings);
            Save(settings);
            return settings;
        }
    }

    public static LinuxAppSettings ResetToDefaults()
    {
        lock (_sync)
        {
            var prev = Load();
            var fresh = new LinuxAppSettings
            {
                OrbitDeviceKey = prev.OrbitDeviceKey,
                GuestModeDismissedLogin = prev.GuestModeDismissedLogin
            };
            Save(fresh);
            return fresh;
        }
    }
}
