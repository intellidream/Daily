using System.Text.Json;

namespace Daily.Linux.Services;

public sealed class LinuxAppSettings
{
    public string UiSkin { get; set; } = AppUiSkinExtensions.LiquidGlassKey;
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
    public double HabitsSmokesBaseline { get; set; } = 10;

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

    public int WindowWidth { get; set; } = 1200;
    public int WindowHeight { get; set; } = 800;

    // Phase 4: Orbit Constellation & Positron
    public string? OrbitDeviceKey { get; set; }
    public string PositronDaemonUrl { get; set; } = "http://127.0.0.1:19850";
    public string? PositronDaemonToken { get; set; }
    public string? PositronDefaultNodeKey { get; set; }
    public string PositronDefaultProvider { get; set; } = "antigravity";
    public string PositronDefaultModel { get; set; } = "gemini-3-pro";
    public string PositronDefaultMode { get; set; } = "safe-worktree";

    // Polish Sprint 6 v2: News Reader & Prism Research Studio preferences
    public string NewsReaderTheme { get; set; } = "dark"; // "dark" | "sepia"
    public double NewsReaderFontScale { get; set; } = 1.0; // 0.8 .. 1.5
    public string PrismSearchEngine { get; set; } = "google"; // "google" | "duckduckgo" | "brave" | "perplexity"
    public bool PrismVerticalTabs { get; set; } = false;
    public bool PrismSideStudioFloating { get; set; } = false;

    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsLoreenVeilActive => LoreenVeilUnlocked && LoreenVeilEnabled;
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
}
