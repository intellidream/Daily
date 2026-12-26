using System.Text.Json;

namespace Daily_WinUI.Services;

public sealed class DetailWindowPosition
{
    public int X { get; set; }
    public int Y { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
}

public sealed class ModelExecutionHistory
{
    public string ModelId { get; set; } = string.Empty;
    public string Accelerator { get; set; } = string.Empty;
    public string Status { get; set; } = "Unknown"; // "Working", "Failed", "Unknown"
    public string LastExplanation { get; set; } = string.Empty;
    public System.DateTime LastAttempted { get; set; }
}

public sealed class AppSettings
{
    public List<ModelExecutionHistory> ModelExecutionHistories { get; set; } = new();
    public string LastExecutionExplanation { get; set; } = string.Empty;
    public double? LastLatitude { get; set; }
    public double? LastLongitude { get; set; }
    public string? LastLocationName { get; set; }
    /// <summary>True when the last loaded location came from auto-detection, not a manual search.</summary>
    public bool LastLocationWasAuto { get; set; }
    /// <summary>When true, always attempt GPS/IP auto-detection at startup and on manual refresh, ignoring any saved location.</summary>
    public bool AlwaysAutoLocation { get; set; } = false;
    public string GlassIntensity { get; set; } = "Medium";
    public string UiSkin { get; set; } = "LiquidGlass";
    public bool LcarsSoundEffectsEnabled { get; set; } = false;
    public double LcarsSoundVolume { get; set; } = 0.85;
    public bool LcarsSoundNavEnabled { get; set; } = true;
    public bool LcarsSoundActionsEnabled { get; set; } = true;
    public bool LcarsSoundAlertsEnabled { get; set; } = true;
    public bool LcarsPanelCodesEnabled { get; set; } = true;
    public bool LcarsCommandDeckEnabled { get; set; } = true;
    public bool SyncAppIconWithSkin { get; set; } = true;
    public string UnitSystem { get; set; } = "metric";
    public string WindUnit { get; set; } = "m/s";
    public string PressureUnit { get; set; } = "hpa";
    public bool ShowSunrise { get; set; } = true;
    public bool ShowHumidity { get; set; } = true;
    public List<SavedLocation> FavoriteLocations { get; set; } = new();
    public List<SavedLocation> RecentLocations { get; set; } = new();
    public int WindowX { get; set; }
    public int WindowY { get; set; }
    public int WindowWidth { get; set; }
    public int WindowHeight { get; set; }
    public bool HasWindowPosition { get; set; }
    public bool CloseToTray { get; set; } = true;
    public bool EnableSmartBriefing { get; set; } = true;
    public string? CachedBriefingJson { get; set; }
    public DateTime? CachedBriefingTime { get; set; }
    public bool LocalAiModelDownloaded { get; set; } = false;
    public string SelectedLocalAiModel { get; set; } = "llama32_1b";
    public string SelectedAiAccelerator { get; set; } = "Auto";
    public bool UseWindowsInternalAi { get; set; } = true;
    /// <summary>Saved position per detail page type name (e.g. "WeatherDetailPage").</summary>
    public Dictionary<string, DetailWindowPosition> DetailWindowPositions { get; set; } = new();

    // ── Smart Behavior Configurations ──
    public bool EnableSmartBehavior { get; set; } = true;
    public bool SyncSmartBehaviorToCloud { get; set; } = true;
    public bool HasCompletedInitialBehaviorPull { get; set; } = false;

    // ── News Configurations ──
    public bool AutoRefreshNewsOnStartup { get; set; } = true;
    public bool ShowNewsImages { get; set; } = true;
    public string? MediumUsername { get; set; }
    public string? MediumReadingListUrl { get; set; }
    public string? SubstackUsername { get; set; }

    // ── DayOne Orbit Configurations ──
    public int WatchSyncFrequency { get; set; } = 15;

    // ── Health Configurations ──
    public bool HealthMockDataEnabled { get; set; } = false;
    public double HealthSleepTargetHours { get; set; } = 8.0;

    // ── Habits Configurations ──
    public double HabitsWaterTargetLiters { get; set; } = 2.0;
    public bool HabitsRemindersEnabled { get; set; } = true;

    // ── Finances Configurations ──
    public string DefaultCurrency { get; set; } = "USD";
    public bool ShowFinanceStockChangeBadges { get; set; } = true;

    // ── Glass Widget Aging Configurations ──
    public bool WidgetAgingEnabled { get; set; } = true;
    public int WidgetAgingDurationSeconds { get; set; } = 30;
    public double WidgetAgingGrainIntensity { get; set; } = 50.0;

    // ── Desktop Widgets (Windows 11 Desktop Layer) ──
    public bool DesktopWidgetsEnabled { get; set; } = true;
    public bool DesktopWidgetsLocked { get; set; } = false;
    public string DesktopWidgetsConfigJson { get; set; } = string.Empty;
    public string DesktopWidgetsLifecycleMode { get; set; } = "Independent";
    public bool DesktopWidgetsAutoStartEnabled { get; set; } = false;
    public int DesktopWidgetsRefreshMinutes { get; set; } = 15;

    // ── Prism Assisted Web Studio Configurations ──
    public string PrismSearchEngine { get; set; } = "google";
    public bool PrismShieldEnabled { get; set; } = true;
    public List<string> PrismShieldAllowlist { get; set; } = new();
    public bool PrismClipboardDetectEnabled { get; set; } = true;
    public string? PrismGeminiApiKey { get; set; }
    public int PrismTabSleepMinutes { get; set; } = 15;
    public bool PrismVerticalTabsEnabled { get; set; } = false;
    public bool PrismVerticalTabsPinned { get; set; } = true;
    public bool PrismOpenNewTabsInBackground { get; set; } = false;

    // ── Positron Agentic Coding Studio Configurations ──
    public bool PositronEnabled { get; set; } = true;
    public string PositronDaemonUrl { get; set; } = "http://127.0.0.1:19850";
    public string PositronDaemonToken { get; set; } = string.Empty;
    public string PositronDefaultModel { get; set; } = "gemini-3-pro";
    public string PositronDefaultMode { get; set; } = "safe-worktree";
    public string PositronDefaultNodeKey { get; set; } = string.Empty;

    // ── Loreen Veil (Visual Privacy Shield for Tagdos & Notes) ──
    public bool LoreenVeilUnlocked { get; set; } = false;
    public bool LoreenVeilEnabled { get; set; } = false;
    public bool LoreenVeilApplyToTagdos { get; set; } = true;
    public bool LoreenVeilApplyToNotes { get; set; } = true;
    public bool LoreenVeilApplyToPoesis { get; set; } = true;
    public bool LoreenVeilApplyToWidgets { get; set; } = false;
    public bool LoreenVeilRequireBiometricsForPeek { get; set; } = false;

    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsLoreenVeilActiveForTagdos => LoreenVeilUnlocked && LoreenVeilEnabled && LoreenVeilApplyToTagdos;

    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsLoreenVeilActiveForNotes => LoreenVeilUnlocked && LoreenVeilEnabled && LoreenVeilApplyToNotes;
    public bool IsLoreenVeilActiveForPoesis => LoreenVeilUnlocked && LoreenVeilEnabled && LoreenVeilApplyToPoesis;

    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsLoreenVeilActiveForWidgets => LoreenVeilUnlocked && LoreenVeilEnabled && LoreenVeilApplyToWidgets;
}

public sealed class SavedLocation
{
    public string DisplayName { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Country { get; set; } = string.Empty;
    public string? State { get; set; }
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public string FavoriteCategory { get; set; } = "Travel";
    public bool IsPinned { get; set; }
}

public static class SettingsService
{
    private const string CrossProcessMutexName = @"Local\Daily_SettingsJson_FileMutex";

    private static string SettingsDir => Daily_WinUI.DesktopWidgets.DailyStoragePaths.SettingsDir;
    private static string SettingsPath => Daily_WinUI.DesktopWidgets.DailyStoragePaths.SettingsFilePath;

    private static readonly JsonSerializerOptions _jsonOptions = new() { WriteIndented = true };

    private static AppSettings? _cachedSettings;
    private static DateTime _cachedWriteUtc = DateTime.MinValue;
    private static string _cachedPath = string.Empty;
    private static readonly object _lock = new();

    public static event Action<AppSettings>? SettingsChanged;

    private static T WithCrossProcessLock<T>(Func<T> action)
    {
        Mutex? mutex = null;
        bool acquired = false;
        try
        {
            mutex = new Mutex(false, CrossProcessMutexName);
            try
            {
                acquired = mutex.WaitOne(2000);
            }
            catch (AbandonedMutexException)
            {
                acquired = true;
            }
            return action();
        }
        finally
        {
            if (acquired && mutex != null)
            {
                try { mutex.ReleaseMutex(); } catch { }
            }
            mutex?.Dispose();
        }
    }

    private static AppSettings ReadFromDiskUnsafe(string path, out DateTime writeUtc)
    {
        writeUtc = DateTime.MinValue;
        try
        {
            if (File.Exists(path))
            {
                writeUtc = File.GetLastWriteTimeUtc(path);
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var reader = new StreamReader(stream);
                var json = reader.ReadToEnd();
                return JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();
            }
        }
        catch { }

        return new AppSettings();
    }

    private static DateTime WriteToDiskAtomicUnsafe(string dir, string path, AppSettings settings)
    {
        try
        {
            Directory.CreateDirectory(dir);
            var tmpPath = $"{path}.{Environment.ProcessId}.tmp";
            var json = JsonSerializer.Serialize(settings, _jsonOptions);
            File.WriteAllText(tmpPath, json);
            File.Move(tmpPath, path, overwrite: true);
            return File.GetLastWriteTimeUtc(path);
        }
        catch
        {
            return DateTime.UtcNow;
        }
    }

    public static AppSettings Reload()
    {
        lock (_lock)
        {
            _cachedSettings = null;
            _cachedWriteUtc = DateTime.MinValue;
            return Load();
        }
    }

    public static AppSettings Load()
    {
        lock (_lock)
        {
            var path = SettingsPath;
            try
            {
                if (_cachedSettings != null && string.Equals(_cachedPath, path, StringComparison.OrdinalIgnoreCase))
                {
                    var currentWriteUtc = File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue;
                    if (currentWriteUtc == _cachedWriteUtc)
                    {
                        return _cachedSettings;
                    }
                }
            }
            catch { }

            var loaded = WithCrossProcessLock(() =>
            {
                var s = ReadFromDiskUnsafe(path, out var wUtc);
                return (Settings: s, WriteUtc: wUtc);
            });
            _cachedSettings = loaded.Settings;
            _cachedWriteUtc = loaded.WriteUtc;
            _cachedPath = path;
            return _cachedSettings;
        }
    }

    public static void Save(AppSettings settings)
    {
        lock (_lock)
        {
            var dir = SettingsDir;
            var path = SettingsPath;
            _cachedWriteUtc = WithCrossProcessLock(() => WriteToDiskAtomicUnsafe(dir, path, settings));
            _cachedSettings = settings;
            _cachedPath = path;
        }
        SettingsChanged?.Invoke(settings);
    }

    /// <summary>
    /// Atomically reads the latest settings.json under a cross-process mutex,
    /// applies the mutation, writes back atomically, and notifies listeners.
    /// Prevents concurrent updates from Daily.WinUI and Daily.WidgetsHost clobbering each other.
    /// </summary>
    public static AppSettings Update(Action<AppSettings> mutate)
    {
        AppSettings updated;
        lock (_lock)
        {
            var dir = SettingsDir;
            var path = SettingsPath;
            var result = WithCrossProcessLock(() =>
            {
                var fresh = ReadFromDiskUnsafe(path, out _);
                mutate(fresh);
                var writeUtc = WriteToDiskAtomicUnsafe(dir, path, fresh);
                return (fresh, writeUtc);
            });
            _cachedSettings = result.fresh;
            _cachedWriteUtc = result.writeUtc;
            _cachedPath = path;
            updated = result.fresh;
        }
        SettingsChanged?.Invoke(updated);
        return updated;
    }

    public static string GetModelDirectory(string modelId)
    {
        string folder = modelId switch
        {
            "llama32_1b" => "llama1b",
            "qwen25_15b" => "qwen15b",
            "gemma3_1b" => "gemma1b",
            "phi35_mini" => "phi35",
            _ => "llama1b"
        };
        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Daily.WinUI",
            "models",
            folder);
    }

    public static bool IsModelDownloaded(string modelId)
    {
        try
        {
            string dir = GetModelDirectory(modelId);
            string modelPath = Path.Combine(dir, "model.gguf");
            
            if (!Directory.Exists(dir) || !File.Exists(modelPath))
            {
                return false;
            }

            var info = new FileInfo(modelPath);
            return info.Length > 100000000; // Simple size check (>100MB) for valid GGUF download
        }
        catch
        {
            return false;
        }
    }

    public static string GetProcessorName()
    {
        try
        {
            using (var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0"))
            {
                if (key != null)
                {
                    return key.GetValue("ProcessorNameString")?.ToString() ?? "Unknown Processor";
                }
            }
        }
        catch { }
        return "Unknown Processor";
    }

    public static string? GetDetectedNpuName()
    {
        try
        {
            string name = GetProcessorName();
            if (!string.IsNullOrEmpty(name))
            {
                if (name.Contains("Snapdragon") || name.Contains("Qualcomm") || name.Contains("SQ3") || name.Contains("SQ2"))
                {
                    return "Qualcomm Hexagon NPU (45 TOPS)";
                }
                if ((name.Contains("Intel") || name.Contains("Core")) && 
                    (name.Contains("Ultra") || name.Contains("Lunar Lake") || name.Contains("Arrow Lake") || name.Contains("Meteor Lake")))
                {
                    return "Intel(R) AI Boost NPU (48 TOPS)";
                }
                if ((name.Contains("AMD") || name.Contains("Ryzen")) && 
                    (name.Contains("AI") || name.Contains("Strix") || name.Contains("Kraken") || name.Contains("Phoenix") ||
                     name.Contains("7840") || name.Contains("8840") || name.Contains("8940") ||
                     name.Contains("370") || name.Contains("365") || name.Contains("350")))
                {
                    return "AMD Ryzen AI NPU (50 TOPS)";
                }
            }
        }
        catch { }
        return null;
    }

    public static double ConvertSleepToHours(double value, string? unit)
    {
        if (value <= 0) return 0;
        
        if (string.IsNullOrEmpty(unit))
        {
            // Auto-detect based on magnitude
            if (value > 2000)
            {
                // Likely seconds (e.g. 25000s = 6.94h)
                return value / 3600.0;
            }
            else if (value > 24)
            {
                // Likely minutes (e.g. 450m = 7.5h)
                return value / 60.0;
            }
            return value; // Likely hours
        }

        var normalizedUnit = unit.ToLowerInvariant();
        if (normalizedUnit.Contains("sec") || normalizedUnit == "s")
        {
            return value / 3600.0;
        }
        if (normalizedUnit.Contains("min") || normalizedUnit == "m")
        {
            return value / 60.0;
        }
        if (normalizedUnit.Contains("hour") || normalizedUnit == "h")
        {
            return value;
        }
        
        // Guess fallback
        if (value > 2000) return value / 3600.0;
        if (value > 24) return value / 60.0;
        return value;
    }

    public static double ConvertSleepToMinutes(double value, string? unit)
    {
        return ConvertSleepToHours(value, unit) * 60.0;
    }
}
