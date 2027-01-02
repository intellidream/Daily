using System.Diagnostics;
using System.IO.Compression;
using System.Text.Json;
using Avalonia.Threading;
using Daily.Linux.Controls;
using Daily.Linux.Views;
using Daily.Models;
using Daily.Services;
using Daily.Services.Finances;
using Daily_WinUI.Services.Cosmos;

namespace Daily.Linux.Services;

public sealed record WidgetHourlySlot(string TimeLabel, string TempLabel, string Description, double PopPct);

public sealed record WidgetKeyVal(string Label, string Value, string AccentHex);

public sealed record WidgetTagdoItem(string Id, string StreamId, string Title, string StreamName, string HexColor);

public sealed record WidgetAgendaItem(string Id, string Title, string TimeLabel, string CountdownLabel, string ColorHex, bool IsTodo, bool IsNow, string SourceName);

public sealed class LinuxWidgetSnapshot
{
    public string UpdatedLocal { get; set; } = DateTime.Now.ToString("HH:mm");
    public string DateLabel { get; set; } = DateTime.Today.ToString("ddd, MMM d");

    // Weather
    public string TempLabel { get; set; } = "--°";
    public string FeelsLikeLabel { get; set; } = "Feels --°";
    public string HighLowLabel { get; set; } = "H:--° L:--°";
    public string HumidityLabel { get; set; } = "--%";
    public string WindLabel { get; set; } = "-- m/s";
    public string CityName { get; set; } = "DayOne";
    public string WeatherCondition { get; set; } = "Offline";
    public List<WidgetHourlySlot> HourlyForecast { get; set; } = [];

    // Hydration / Bubbles
    public double WaterLiters { get; set; }
    public double WaterTargetLiters { get; set; } = 2.0;
    public double WaterMl { get; set; }
    public double CoffeeMl { get; set; }
    public double TeaMl { get; set; }
    public double OtherDrinkMl { get; set; }
    public double WaterTargetMl { get; set; } = 2000;
    public List<double> Water7DayMl { get; set; } = [];
    public List<string> Water7DayLabels { get; set; } = [];

    // Smokes / Cravings
    public int SmokesCount { get; set; }
    public int SmokesGoal { get; set; } = 40;
    public int CigCount { get; set; }
    public int HeatCount { get; set; }
    public string CravingFreeLabel { get; set; } = "Smoke-Free Today!";
    public string SmokesSummary { get; set; } = "Smoke-Free Today!";

    // Health / Readiness / Sleep / Stress
    public string StepsLabel { get; set; } = "-- steps";
    public string RhrLabel { get; set; } = "-- bpm";
    public int ReadinessScore { get; set; }
    public string ReadinessLabel { get; set; } = "--";
    public string ReadinessStatus { get; set; } = "Unavailable";
    public int RecoverySubScore { get; set; }
    public int SleepSubScore { get; set; }
    public int BodySubScore { get; set; }
    public string SleepDurationLabel { get; set; } = "--h --m";
    public int SleepScore { get; set; }
    public string SleepScoreLabel { get; set; } = "--";
    public int SleepDeepMin { get; set; }
    public int SleepRemMin { get; set; }
    public int SleepLightMin { get; set; }
    public int SleepAwakeMin { get; set; }
    public int? StressAvg { get; set; }
    public string StressLabel { get; set; } = "-- / 100";
    public string StressBand { get; set; } = "No sample";
    public string HrvLabel { get; set; } = "-- ms";

    // Cosmos
    public string MoonDescription { get; set; } = "Moon Phase";
    public int MoonIllumPct { get; set; }
    public double MoonIlluminatedFraction { get; set; } = 0.5;
    public bool MoonIsWaxing { get; set; } = true;
    public string MoonAgeLabel { get; set; } = "Age --d";
    public string SunriseLabel { get; set; } = "--:--";
    public string SunsetLabel { get; set; } = "--:--";
    public string DarknessLabel { get; set; } = "--:--";
    public string SkyScoreLabel { get; set; } = "--";
    public string BortleLabel { get; set; } = "Bortle --";

    // Money / SmartLedger
    public string NetWorthRonLabel { get; set; } = "-- RON";
    public string NetWorthEurLabel { get; set; } = "-- EUR";
    public decimal IncomeRon { get; set; }
    public decimal ExpenseRon { get; set; }
    public string IncomeRonLabel { get; set; } = "--";
    public string ExpenseRonLabel { get; set; } = "--";
    public List<WidgetKeyVal> TopLedgerCategories { get; set; } = [];

    // TagDoS
    public int ActiveTagCount { get; set; }
    public List<string> TopTagdos { get; set; } = [];
    public List<WidgetTagdoItem> TopTagdoItems { get; set; } = [];

    // Poesis
    public string LatestPoesisTitle { get; set; } = "No entries yet";
    public string LatestPoesisExcerpt { get; set; } = "Open Poesis to capture a verse or reflection.";
    public string LatestPoesisDate { get; set; } = "";
    public string LatestPoesisKind { get; set; } = "Journal";

    // Calendar & Agenda
    public int TodayEventCount { get; set; }
    public int OpenTodoCount { get; set; }
    public List<WidgetAgendaItem> UpcomingAgenda { get; set; } = [];

    // Orbit
    public int OrbitOnlineCount { get; set; }

    // Live desktop widgets state (consumed by top-bar checkmark)
    public bool HasVisibleWidgets { get; set; }
}

/// <summary>
/// Desktop Widgets v2 host service (macOS &amp; WinUI 11-widget parity):
/// - Manages persistent translucent, interactive, resizable DesktopWidgetWindow instances.
/// - Serves exclusively from local SQLite / in-memory caches (zero extra Supabase egress).
/// - Installs &amp; manages the Ubuntu/GNOME Shell 45–50 single-click Top-Bar Glance extension.
/// </summary>
public sealed class LinuxWidgetHostService
{
    public const string GnomeExtensionUuid = "daily-widgets@intellidream.com";

    public static readonly string[] AllWidgetKinds =
    [
        "combined", "calendar", "bubbles", "smokes", "tagdos", "weather",
        "cosmos", "money", "readiness", "sleep", "stress", "poesis"
    ];

    public static string SnapshotFilePath => Path.Combine(LinuxStoragePaths.CacheDir, "widget_snapshot.json");
    public static string GnomeExtensionDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        ".local", "share", "gnome-shell", "extensions", GnomeExtensionUuid);

    private readonly LinuxWeatherService _weather;
    private readonly LinuxHealthService _health;
    private readonly IHabitsService _habits;
    private readonly ITagdosService _tagdos;
    private readonly IFinancesService _finances;
    private readonly IPoesisService _poesis;
    private readonly LinuxCalendarService _calendar;
    private readonly LinuxOrbitConstellationService _orbit;
    private readonly LinuxSkinManager _skinManager;

    private readonly Dictionary<string, DesktopWidgetWindow> _windows = new(StringComparer.OrdinalIgnoreCase);
    private LinuxWidgetSnapshot _latestSnapshot = new();
    private AppUiSkin _currentSkin = AppUiSkin.LiquidGlass;
    private DispatcherTimer? _periodicTimer;
    private DispatcherTimer? _debounceTimer;

    public event Action<string>? OpenRouteRequested;
    public event Action? WidgetsVisibilityChanged;

    public LinuxWidgetHostService(
        LinuxWeatherService weather,
        LinuxHealthService health,
        IHabitsService habits,
        ITagdosService tagdos,
        IFinancesService finances,
        IPoesisService poesis,
        LinuxCalendarService calendar,
        LinuxOrbitConstellationService orbit,
        LinuxSkinManager skinManager)
    {
        _weather = weather;
        _health = health;
        _habits = habits;
        _tagdos = tagdos;
        _finances = finances;
        _poesis = poesis;
        _calendar = calendar;
        _orbit = orbit;
        _skinManager = skinManager;
        _currentSkin = skinManager.CurrentSkin;

        _habits.OnHabitsUpdated += ScheduleDebouncedRefresh;
        _tagdos.DataChanged += (_, _) => ScheduleDebouncedRefresh();
        _calendar.EventsChanged += ScheduleDebouncedRefresh;
        _orbit.StateChanged += ScheduleDebouncedRefresh;

        Dispatcher.UIThread.Post(() =>
        {
            _periodicTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(5) };
            _periodicTimer.Tick += (_, _) =>
            {
                if (!App.IsPausedForPower && !App.IsExiting)
                    _ = RefreshAllWidgetsAsync();
            };
            _periodicTimer.Start();
        });
    }

    private void ScheduleDebouncedRefresh()
    {
        if (App.IsExiting || App.IsPausedForPower) return;
        Dispatcher.UIThread.Post(() =>
        {
            _debounceTimer ??= new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(800) };
            _debounceTimer.Stop();
            _debounceTimer.Tick -= OnDebounceRefreshTick;
            _debounceTimer.Tick += OnDebounceRefreshTick;
            _debounceTimer.Start();
        });
    }

    private void OnDebounceRefreshTick(object? sender, EventArgs e)
    {
        _debounceTimer?.Stop();
        _ = RefreshAllWidgetsAsync();
    }

    public WidgetPlacement GetWidgetPlacement(string kind)
    {
        var norm = WidgetPlacement.NormalizeKind(kind);
        var s = LinuxSettingsService.Load();
        if (s.EnabledWidgets.TryGetValue(norm, out var p))
            return p;
        return DefaultPlacement(norm);
    }

    public bool IsWidgetEnabled(string kind)
    {
        var norm = WidgetPlacement.NormalizeKind(kind);
        var s = LinuxSettingsService.Load();
        return s.EnabledWidgets.TryGetValue(norm, out var p) && p.Enabled;
    }

    public bool HasAnyVisibleWidget => _windows.Count > 0;

    private void NotifyWidgetsVisibilityChanged()
    {
        _latestSnapshot.HasVisibleWidgets = _windows.Count > 0;
        WriteSnapshotJson(_latestSnapshot);
        WidgetsVisibilityChanged?.Invoke();
    }

    public void RestoreEnabledWidgets()
    {
        // Migrate legacy widget keys cleanly if present
        bool migrated = false;
        LinuxSettingsService.Update(s =>
        {
            foreach (var (legacy, canonical) in new[]
            {
                ("glance", "combined"),
                ("habits", "bubbles"),
                ("weather_cosmos", "weather")
            })
            {
                if (s.EnabledWidgets.Remove(legacy, out var oldP))
                {
                    if (!s.EnabledWidgets.ContainsKey(canonical))
                        s.EnabledWidgets[canonical] = oldP;
                    migrated = true;
                }
            }
        });
        _ = migrated;

        var settings = LinuxSettingsService.Load();
        foreach (var kind in AllWidgetKinds)
        {
            if (settings.EnabledWidgets.TryGetValue(kind, out var p) && p.Enabled)
                ShowWidgetInternal(kind, p);
        }
        NotifyWidgetsVisibilityChanged();
        _ = RefreshAllWidgetsAsync();
    }

    public void SetWidgetEnabled(string kind, bool enabled)
    {
        var norm = WidgetPlacement.NormalizeKind(kind);
        LinuxSettingsService.Update(s =>
        {
            if (!s.EnabledWidgets.TryGetValue(norm, out var p))
            {
                p = DefaultPlacement(norm);
                s.EnabledWidgets[norm] = p;
            }
            p.Enabled = enabled;
        });

        Dispatcher.UIThread.Post(() =>
        {
            if (enabled)
            {
                var p = GetWidgetPlacement(norm);
                ShowWidgetInternal(norm, p);
                NotifyWidgetsVisibilityChanged();
                _ = RefreshAllWidgetsAsync();
            }
            else if (_windows.Remove(norm, out var win))
            {
                win.Close();
                NotifyWidgetsVisibilityChanged();
            }
        });
    }

    public void SetWidgetSize(string kind, string size)
    {
        var norm = WidgetPlacement.NormalizeKind(kind);
        var cleanSize = size is "Small" or "Large" ? size : "Medium";
        LinuxSettingsService.Update(s =>
        {
            if (!s.EnabledWidgets.TryGetValue(norm, out var p))
            {
                p = DefaultPlacement(norm);
                s.EnabledWidgets[norm] = p;
            }
            p.Size = cleanSize;
            p.CustomWidth = null;
            p.CustomHeight = null;
        });

        Dispatcher.UIThread.Post(() =>
        {
            if (_windows.TryGetValue(norm, out var win))
                win.ApplyPresetSize(cleanSize);
        });
    }

    public void SetWidgetCustomBounds(string kind, int width, int height)
    {
        var norm = WidgetPlacement.NormalizeKind(kind);
        LinuxSettingsService.Update(s =>
        {
            if (!s.EnabledWidgets.TryGetValue(norm, out var p))
            {
                p = DefaultPlacement(norm);
                s.EnabledWidgets[norm] = p;
            }
            p.CustomWidth = width;
            p.CustomHeight = height;
            p.Size = DesktopWidgetViewBuilder.InferSizePreset(width, height);
        });
    }

    public void SetWidgetOpacity(string kind, double opacity)
    {
        var norm = WidgetPlacement.NormalizeKind(kind);
        var clamped = Math.Clamp(opacity, 0.45, 1.0);
        LinuxSettingsService.Update(s =>
        {
            if (!s.EnabledWidgets.TryGetValue(norm, out var p))
            {
                p = DefaultPlacement(norm);
                s.EnabledWidgets[norm] = p;
            }
            p.Opacity = clamped;
        });
        Dispatcher.UIThread.Post(() =>
        {
            if (_windows.TryGetValue(norm, out var win))
                win.SetWidgetOpacity(clamped);
        });
    }

    public void SetWidgetLock(string kind, bool locked)
    {
        var norm = WidgetPlacement.NormalizeKind(kind);
        LinuxSettingsService.Update(s =>
        {
            if (!s.EnabledWidgets.TryGetValue(norm, out var p))
            {
                p = DefaultPlacement(norm);
                s.EnabledWidgets[norm] = p;
            }
            p.IsLocked = locked;
        });
        Dispatcher.UIThread.Post(() =>
        {
            if (_windows.TryGetValue(norm, out var win))
            {
                var p = GetWidgetPlacement(norm);
                var s = LinuxSettingsService.Load();
                win.UpdateOptions(p.AlwaysOnTop ?? s.WidgetsAlwaysOnTop, locked);
            }
        });
    }

    public void SetWidgetTopmost(string kind, bool topmost)
    {
        var norm = WidgetPlacement.NormalizeKind(kind);
        LinuxSettingsService.Update(s =>
        {
            if (!s.EnabledWidgets.TryGetValue(norm, out var p))
            {
                p = DefaultPlacement(norm);
                s.EnabledWidgets[norm] = p;
            }
            p.AlwaysOnTop = topmost;
        });
        Dispatcher.UIThread.Post(() =>
        {
            if (_windows.TryGetValue(norm, out var win))
            {
                var p = GetWidgetPlacement(norm);
                var s = LinuxSettingsService.Load();
                win.UpdateOptions(topmost, p.IsLocked ?? s.WidgetsLockPositions);
            }
        });
    }

    public void ToggleAnyWidget()
    {
        if (_windows.Count > 0)
        {
            var current = _windows.Keys.ToList();
            LinuxSettingsService.Update(s => s.LastEnabledWidgets = current);
            foreach (var k in current)
                SetWidgetEnabled(k, false);
        }
        else
        {
            var restore = LinuxSettingsService.Load().LastEnabledWidgets;
            if (restore != null && restore.Count > 0)
            {
                foreach (var k in restore)
                    SetWidgetEnabled(k, true);
            }
            else
            {
                SetWidgetEnabled("combined", true);
                SetWidgetEnabled("bubbles", true);
            }
        }
    }

    public void ResetWidgetPositions()
    {
        LinuxSettingsService.Update(s =>
        {
            foreach (var kind in AllWidgetKinds)
            {
                var def = DefaultPlacement(kind);
                if (s.EnabledWidgets.TryGetValue(kind, out var existing))
                {
                    existing.X = def.X;
                    existing.Y = def.Y;
                    existing.CustomWidth = null;
                    existing.CustomHeight = null;
                }
                else
                {
                    s.EnabledWidgets[kind] = def;
                }
            }
        });

        Dispatcher.UIThread.Post(() =>
        {
            foreach (var (kind, win) in _windows)
            {
                var def = DefaultPlacement(kind);
                win.Position = new Avalonia.PixelPoint(def.X, def.Y);
                win.ApplyPresetSize(GetWidgetPlacement(kind).Size);
            }
        });
    }

    public void UpdateOptions(bool alwaysOnTop, bool locked)
    {
        LinuxSettingsService.Update(s =>
        {
            s.WidgetsAlwaysOnTop = alwaysOnTop;
            s.WidgetsLockPositions = locked;
            foreach (var p in s.EnabledWidgets.Values)
            {
                p.AlwaysOnTop = null;
                p.IsLocked = null;
            }
        });
        Dispatcher.UIThread.Post(() =>
        {
            foreach (var win in _windows.Values)
                win.UpdateOptions(alwaysOnTop, locked);
        });
    }

    public void ApplySkin(AppUiSkin skin)
    {
        _currentSkin = skin;
        Dispatcher.UIThread.Post(() =>
        {
            foreach (var win in _windows.Values)
                win.ApplySkin(skin);
        });
    }

    public async Task RefreshAllWidgetsAsync()
    {
        var s = LinuxSettingsService.Load();
        var snap = new LinuxWidgetSnapshot
        {
            UpdatedLocal = DateTime.Now.ToString("HH:mm"),
            DateLabel = DateTime.Today.ToString("ddd, MMM d"),
            WaterTargetLiters = Math.Max(0.5, s.HabitsWaterTargetLiters),
            WaterTargetMl = Math.Max(500, s.HabitsWaterTargetLiters * 1000),
            OrbitOnlineCount = _orbit.FleetDevices.Count(d => d.IsOnline),
            HasVisibleWidgets = _windows.Count > 0
        };

        // 1. Weather
        try
        {
            var wx = await _weather.GetWeatherForSavedOrDetectedAsync(forceRefresh: false).ConfigureAwait(false);
            if (wx != null)
            {
                snap.TempLabel = $"{wx.Temperature:0}{wx.TempUnitSymbol}";
                snap.FeelsLikeLabel = $"Feels {wx.FeelsLike:0}{wx.TempUnitSymbol}";
                snap.HighLowLabel = $"H:{wx.TempMax:0}° L:{wx.TempMin:0}°";
                snap.HumidityLabel = $"{wx.Humidity}%";
                snap.WindLabel = $"{wx.WindSpeed:0.0} {wx.WindUnitLabel}";
                snap.CityName = wx.CityName;
                snap.WeatherCondition = wx.Description;
                snap.HourlyForecast = wx.Hourly.Take(5)
                    .Select(h => new WidgetHourlySlot(
                        h.TimeLocal.ToString("HH:mm"),
                        $"{h.Temp:0}°",
                        h.Description,
                        h.PopPercent))
                    .ToList();
            }
        }
        catch { }

        // 2. Hydration & Smokes
        try
        {
            var waterGoal = await _habits.GetGoalAsync("water").ConfigureAwait(false);
            var targetMl = Math.Max(500, waterGoal.TargetValue > 0
                ? (waterGoal.Unit?.Equals("L", StringComparison.OrdinalIgnoreCase) == true ? waterGoal.TargetValue * 1000 : waterGoal.TargetValue)
                : s.HabitsWaterTargetLiters * 1000);
            snap.WaterTargetMl = targetMl;
            snap.WaterTargetLiters = targetMl / 1000.0;

            var waterLogs = await _habits.GetLogsAsync("water", DateTime.Today).ConfigureAwait(false);
            double wMl = 0, cMl = 0, tMl = 0, oMl = 0;
            foreach (var log in waterLogs)
            {
                var ml = log.Unit?.Equals("L", StringComparison.OrdinalIgnoreCase) == true ? log.Value * 1000 : log.Value;
                var drink = ExtractJsonString(log.Metadata, "drink") ?? "Water";
                if (drink.Contains("coffee", StringComparison.OrdinalIgnoreCase)) cMl += ml;
                else if (drink.Contains("tea", StringComparison.OrdinalIgnoreCase)) tMl += ml;
                else if (drink.Contains("water", StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(drink)) wMl += ml;
                else oMl += ml;
            }
            snap.WaterMl = wMl;
            snap.CoffeeMl = cMl;
            snap.TeaMl = tMl;
            snap.OtherDrinkMl = oMl;
            snap.WaterLiters = (wMl + cMl + tMl + oMl) / 1000.0;

            try
            {
                var hist = await _habits.GetHistoryAsync("water", DateTime.Today.AddDays(-6), DateTime.Today).ConfigureAwait(false);
                var map = hist.GroupBy(h => h.Date.Date).ToDictionary(g => g.Key, g => g.Sum(x => x.TotalValue));
                for (int i = 6; i >= 0; i--)
                {
                    var d = DateTime.Today.AddDays(-i);
                    snap.Water7DayLabels.Add(d.ToString("ddd")[..2]);
                    snap.Water7DayMl.Add(map.TryGetValue(d, out var v) ? v : (i == 0 ? snap.WaterLiters * 1000 : 0));
                }
            }
            catch { }

            var smokesGoal = await _habits.GetGoalAsync("smokes").ConfigureAwait(false);
            snap.SmokesGoal = (int)Math.Max(1, smokesGoal.TargetValue > 0 ? smokesGoal.TargetValue : s.HabitsSmokesBaseline);
            var smokeLogs = await _habits.GetLogsAsync("smokes", DateTime.Today).ConfigureAwait(false);
            int cig = 0, heat = 0, total = 0;
            DateTime? lastSmokeUtc = null;
            foreach (var log in smokeLogs)
            {
                var cnt = (int)Math.Round(Math.Max(1, log.Value));
                total += cnt;
                var kind = ExtractJsonString(log.Metadata, "type") ?? "Cigarette";
                if (kind.Contains("heat", StringComparison.OrdinalIgnoreCase)) heat += cnt;
                else cig += cnt;
                var ts = log.LoggedAt;
                if (ts != default && (lastSmokeUtc == null || ts > lastSmokeUtc))
                    lastSmokeUtc = ts;
            }
            snap.SmokesCount = total;
            snap.CigCount = cig;
            snap.HeatCount = heat;
            if (total == 0)
            {
                snap.CravingFreeLabel = "Smoke-Free Today! 🌟";
                snap.SmokesSummary = "Smoke-Free Today! 🌟";
            }
            else
            {
                var elapsed = lastSmokeUtc.HasValue ? DateTime.UtcNow - (lastSmokeUtc.Value.Kind == DateTimeKind.Utc ? lastSmokeUtc.Value : lastSmokeUtc.Value.ToUniversalTime()) : TimeSpan.Zero;
                var ago = elapsed.TotalHours >= 1 ? $"{(int)elapsed.TotalHours}h {elapsed.Minutes}m" : $"{Math.Max(0, (int)elapsed.TotalMinutes)}m";
                snap.CravingFreeLabel = $"Last {ago} ago";
                snap.SmokesSummary = $"{total} / {snap.SmokesGoal} logged today";
            }
        }
        catch { }

        // 3. Health (Readiness, Sleep, Stress, Vitals)
        try
        {
            var hs = await _health.GetDailySummaryAsync(DateTime.Today, forceRefresh: false).ConfigureAwait(false);
            if (hs != null)
            {
                snap.StepsLabel = hs.Steps.HasValue ? $"{hs.Steps:N0} steps" : "-- steps";
                var latestBpm = hs.Summary?.Cardiovascular?.IntradayHeartRate?.LastOrDefault()?.Bpm;
                var bpm = latestBpm > 0 ? latestBpm : hs.Rhr;
                snap.RhrLabel = bpm.HasValue && bpm > 0 ? $"{bpm:0} bpm" : "-- bpm";

                var readi = hs.Summary?.Readiness;
                if (readi != null && readi.HasData)
                {
                    snap.ReadinessScore = readi.Score;
                    snap.ReadinessLabel = $"{readi.Score}";
                    snap.ReadinessStatus = string.IsNullOrWhiteSpace(readi.Status) ? "Ready" : readi.Status;
                    snap.RecoverySubScore = readi.Pillars?.Recovery?.Score ?? 0;
                    snap.SleepSubScore = readi.Pillars?.Sleep?.Score ?? 0;
                    snap.BodySubScore = readi.Pillars?.BodyBalance?.Score ?? 0;
                }
                else if (hs.SleepScore.HasValue)
                {
                    snap.ReadinessScore = hs.SleepScore.Value;
                    snap.ReadinessLabel = $"S {hs.SleepScore.Value}";
                    snap.ReadinessStatus = "Sleep Est.";
                }

                if (hs.SleepAsleepS.HasValue && hs.SleepAsleepS.Value > 0)
                {
                    var ts = TimeSpan.FromSeconds(hs.SleepAsleepS.Value);
                    snap.SleepDurationLabel = $"{(int)ts.TotalHours}h {ts.Minutes}m";
                }
                if (hs.SleepScore.HasValue)
                {
                    snap.SleepScore = hs.SleepScore.Value;
                    snap.SleepScoreLabel = $"{hs.SleepScore.Value}";
                }
                if (hs.Summary?.Sleep?.PrimarySession is { } sl)
                {
                    snap.SleepDeepMin = sl.DeepSeconds / 60;
                    snap.SleepRemMin = sl.RemSeconds / 60;
                    snap.SleepLightMin = sl.LightSeconds / 60;
                    snap.SleepAwakeMin = sl.AwakeSeconds / 60;
                }

                snap.StressAvg = hs.StressAvg;
                if (hs.StressAvg.HasValue)
                {
                    snap.StressLabel = $"{hs.StressAvg.Value} / 100";
                    snap.StressBand = hs.StressAvg.Value <= 35 ? "Calm" : (hs.StressAvg.Value <= 65 ? "Balanced" : "Elevated");
                }
                snap.HrvLabel = hs.HrvSdnn.HasValue ? $"{hs.HrvSdnn.Value:0} ms" : "-- ms";
            }
        }
        catch { }

        // 4. Finances / SmartLedger
        try
        {
            var ledger = await _finances.GetSmartLedgerAsync(false).ConfigureAwait(false);
            if (ledger != null && !string.IsNullOrWhiteSpace(ledger.LedgerText))
            {
                var parsed = SmartLedgerParser.Parse(ledger.LedgerText);
                snap.NetWorthRonLabel = $"{parsed.NetWorth:N0} RON";
                snap.NetWorthEurLabel = $"{parsed.NetWorthEUR:N0} EUR";
                snap.IncomeRon = parsed.IncomingTotal;
                snap.ExpenseRon = parsed.OutgoingTotal;
                snap.IncomeRonLabel = $"{parsed.IncomingTotal:N0} Lei";
                snap.ExpenseRonLabel = $"{parsed.OutgoingTotal:N0} Lei";
                snap.TopLedgerCategories = parsed.Sections
                    .Where(sec => sec.TotalCalculated != 0)
                    .Take(4)
                    .Select(sec => new WidgetKeyVal(
                        sec.Name,
                        $"{sec.TotalCalculated:N0} Lei",
                        sec.Name.Contains("Incoming", StringComparison.OrdinalIgnoreCase) || sec.Name.Contains("Depo", StringComparison.OrdinalIgnoreCase)
                            ? "#34D399"
                            : (sec.Name.Contains("Dentist", StringComparison.OrdinalIgnoreCase) || sec.Name.Contains("Out", StringComparison.OrdinalIgnoreCase) ? "#FB7185" : "#38BDF8")))
                    .ToList();
            }
        }
        catch { }

        // 5. Cosmos (Moon, Twilight, Bortle, Sky Score)
        try
        {
            var lat = s.LastLatitude ?? 44.4323;
            var lon = s.LastLongitude ?? 26.1063;
            var utc = DateTime.UtcNow;
            var moon = AstronomyService.Shared.GetMoonPhase(utc, lat, lon);
            snap.MoonDescription = moon.Description;
            snap.MoonIllumPct = moon.IlluminationPercent;
            snap.MoonIlluminatedFraction = moon.IlluminatedFraction;
            snap.MoonIsWaxing = moon.IsWaxing;
            snap.MoonAgeLabel = $"Age {moon.AgeDays:0.0}d";

            var sun = AstronomyService.Shared.GetSunTimes(utc, lat, lon);
            snap.SunriseLabel = sun.SunriseUtc?.ToLocalTime().ToString("HH:mm") ?? "--:--";
            snap.SunsetLabel = sun.SunsetUtc?.ToLocalTime().ToString("HH:mm") ?? "--:--";
            snap.DarknessLabel = sun.DuskAstronomicalUtc?.ToLocalTime().ToString("HH:mm") ?? "--:--";

            var bortle = CosmosCatalogRepository.Shared.GetBortleClass(lat, lon);
            var cond = AstronomyService.Shared.EvaluateStargazingConditions(lat, lon, utc, bortleClass: bortle);
            snap.SkyScoreLabel = $"{cond.Score}";
            snap.BortleLabel = $"Bortle {cond.LightPollutionBortle}";
        }
        catch { }

        // 6. TagDoS
        try
        {
            var streams = await _tagdos.GetStreamsAsync().ConfigureAwait(false);
            var items = new List<WidgetTagdoItem>();
            int activeTotal = 0;
            foreach (var st in streams)
            {
                var stName = string.IsNullOrWhiteSpace(st.DisplayTitle) ? "Stream" : st.DisplayTitle;
                foreach (var pill in st.AllPills.Where(p => !p.IsCompleted))
                {
                    activeTotal++;
                    if (items.Count < 8)
                    {
                        var hex = pill.Type == TagDoPillType.Urgent ? "#FF453A"
                            : (pill.Type == TagDoPillType.Financial ? "#34D399"
                            : (pill.Type == TagDoPillType.TemporalOrMetric ? "#FBBF24" : "#AF52DE"));
                        items.Add(new WidgetTagdoItem(pill.Id, st.Id, pill.Text, stName, hex));
                    }
                }
            }
            snap.ActiveTagCount = activeTotal;
            snap.TopTagdoItems = items;
            snap.TopTagdos = items.Take(5).Select(i => i.Title).ToList();
        }
        catch { }

        // 7. Poesis
        try
        {
            var entries = await _poesis.GetActiveEntriesAsync().ConfigureAwait(false);
            var latest = entries.OrderByDescending(e => e.IsPinned)
                .ThenByDescending(e => e.UpdatedAtIso)
                .FirstOrDefault();
            if (latest != null)
            {
                snap.LatestPoesisTitle = latest.DisplayTitle;
                var rawBody = !string.IsNullOrWhiteSpace(latest.Excerpt) ? latest.Excerpt : (latest.Body ?? "");
                var cleanLines = rawBody.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).Take(4);
                snap.LatestPoesisExcerpt = string.Join("\n", cleanLines);
                snap.LatestPoesisKind = char.ToUpperInvariant(latest.EntryKind[0]) + latest.EntryKind[1..];
                snap.LatestPoesisDate = DateTime.TryParse(latest.WrittenAtIso, out var dt)
                    ? dt.ToString("MMM d")
                    : "";
            }
        }
        catch { }

        // 8. Calendar & Agenda
        try
        {
            var agenda = await _calendar.GetUpcomingAgendaItemsAsync(maxItems: 6, daysAhead: 7).ConfigureAwait(false);
            var todayEvents = await _calendar.GetEventsForDayAsync(DateTime.Today).ConfigureAwait(false);
            var todos = await _calendar.GetTodosAsync().ConfigureAwait(false);
            snap.TodayEventCount = todayEvents.Count;
            snap.OpenTodoCount = todos.Count(t => !t.IsCompleted);
            snap.UpcomingAgenda = agenda
                .Select(i => new WidgetAgendaItem(i.Id, i.Title, i.TimeLabel, i.CountdownLabel, i.ColorHex, i.IsTodo, i.IsNow, i.SourceName))
                .ToList();
        }
        catch { }

        snap.HasVisibleWidgets = _windows.Count > 0;
        _latestSnapshot = snap;
        WriteSnapshotJson(snap);

        foreach (var win in _windows.Values)
            win.RenderSnapshot(snap);
    }

    public void CloseAll()
    {
        _periodicTimer?.Stop();
        _debounceTimer?.Stop();
        Dispatcher.UIThread.Post(() =>
        {
            foreach (var win in _windows.Values.ToList())
                win.Close();
            _windows.Clear();
        });
    }

    private void ShowWidgetInternal(string kind, WidgetPlacement placement)
    {
        if (_windows.ContainsKey(kind)) return;
        var s = LinuxSettingsService.Load();
        bool topmost = placement.AlwaysOnTop ?? s.WidgetsAlwaysOnTop;
        bool locked = placement.IsLocked ?? s.WidgetsLockPositions;

        var win = new DesktopWidgetWindow(
            kind,
            placement.X,
            placement.Y,
            placement.Size,
            placement.CustomWidth,
            placement.CustomHeight,
            placement.Opacity,
            topmost,
            locked);

        win.ApplySkin(_currentSkin);
        win.RenderSnapshot(_latestSnapshot);

        win.OpenRouteRequested += route => OpenRouteRequested?.Invoke(route);
        win.HideRequested += k => SetWidgetEnabled(k, false);
        win.SizePresetRequested += (k, sz) => SetWidgetSize(k, sz);
        win.OpacityChangeRequested += (k, op) => SetWidgetOpacity(k, op);
        win.LockToggleRequested += (k, lk) => SetWidgetLock(k, lk);
        win.TopmostToggleRequested += (k, tm) => SetWidgetTopmost(k, tm);
        win.WidgetResized += (k, w, h) => SetWidgetCustomBounds(k, w, h);
        win.WidgetPositionChanged += (k, x, y) => LinuxSettingsService.Update(st =>
        {
            if (!st.EnabledWidgets.TryGetValue(k, out var pl))
            {
                pl = DefaultPlacement(k);
                st.EnabledWidgets[k] = pl;
            }
            pl.X = x;
            pl.Y = y;
        });
        win.Closed += (_, _) =>
        {
            _windows.Remove(kind);
            if (!App.IsExiting)
            {
                LinuxSettingsService.Update(st =>
                {
                    if (st.EnabledWidgets.TryGetValue(kind, out var pl))
                        pl.Enabled = false;
                });
                NotifyWidgetsVisibilityChanged();
            }
        };

        win.QuickDrinkRequested += async (ml, drink) =>
        {
            try
            {
                await _habits.AddLogAsync("water", ml, "ml", DateTime.UtcNow, $"{{\"drink\":\"{drink}\"}}");
                LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Confirm);
                await RefreshAllWidgetsAsync();
            }
            catch (Exception ex) { Console.Error.WriteLine($"[WidgetHost] QuickDrink error: {ex.Message}"); }
        };
        win.QuickSmokeTypeRequested += async smokeType =>
        {
            try
            {
                await _habits.AddLogAsync("smokes", 1, "unit", DateTime.UtcNow, $"{{\"type\":\"{smokeType}\"}}");
                LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Alert);
                await RefreshAllWidgetsAsync();
            }
            catch (Exception ex) { Console.Error.WriteLine($"[WidgetHost] QuickSmoke error: {ex.Message}"); }
        };
        win.CompleteTodoRequested += async todoId =>
        {
            try
            {
                await _calendar.ToggleTodoCompletedAsync(todoId);
                LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Confirm);
                await RefreshAllWidgetsAsync();
            }
            catch (Exception ex) { Console.Error.WriteLine($"[WidgetHost] CompleteTodo error: {ex.Message}"); }
        };
        win.CompleteTagdoRequested += async (streamId, pillId) =>
        {
            try
            {
                var streams = await _tagdos.GetStreamsAsync();
                var st = streams.FirstOrDefault(x => x.Id == streamId);
                if (st != null)
                {
                    TagdosParser.TogglePillCompletion(st, pillId);
                    await _tagdos.UpdateStreamRawTextAsync(st.Id, TagdosParser.SerializeStream(st));
                    LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Confirm);
                    await RefreshAllWidgetsAsync();
                }
            }
            catch (Exception ex) { Console.Error.WriteLine($"[WidgetHost] CompleteTagdo error: {ex.Message}"); }
        };

        _windows[kind] = win;
        win.Show();
    }

    public void DisableAllWidgets()
    {
        var active = _windows.Keys.ToList();
        LinuxSettingsService.Update(s =>
        {
            foreach (var p in s.EnabledWidgets.Values)
                p.Enabled = false;
        });
        Dispatcher.UIThread.Post(() =>
        {
            foreach (var k in active)
            {
                if (_windows.Remove(k, out var win))
                    win.Close();
            }
            NotifyWidgetsVisibilityChanged();
        });
    }

    public static WidgetPlacement DefaultPlacement(string kind) => kind switch
    {
        "combined" => new WidgetPlacement { Enabled = false, X = 48, Y = 64, Size = "Medium" },
        "bubbles" => new WidgetPlacement { Enabled = false, X = 48, Y = 272, Size = "Medium" },
        "smokes" => new WidgetPlacement { Enabled = false, X = 48, Y = 480, Size = "Medium" },
        "tagdos" => new WidgetPlacement { Enabled = false, X = 48, Y = 688, Size = "Medium" },
        "weather" => new WidgetPlacement { Enabled = false, X = 448, Y = 64, Size = "Medium" },
        "cosmos" => new WidgetPlacement { Enabled = false, X = 448, Y = 272, Size = "Small" },
        "money" => new WidgetPlacement { Enabled = false, X = 656, Y = 272, Size = "Small" },
        "readiness" => new WidgetPlacement { Enabled = false, X = 448, Y = 480, Size = "Medium" },
        "sleep" => new WidgetPlacement { Enabled = false, X = 448, Y = 688, Size = "Medium" },
        "stress" => new WidgetPlacement { Enabled = false, X = 848, Y = 64, Size = "Medium" },
        "poesis" => new WidgetPlacement { Enabled = false, X = 848, Y = 272, Size = "Medium" },
        "calendar" => new WidgetPlacement { Enabled = false, X = 848, Y = 480, Size = "Medium" },
        _ => new WidgetPlacement { Enabled = false, X = 48, Y = 64, Size = "Medium" }
    };

    private static string? ExtractJsonString(string? json, string key)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty(key, out var prop) && prop.ValueKind == JsonValueKind.String)
                return prop.GetString();
        }
        catch { }
        return null;
    }

    private static void WriteSnapshotJson(LinuxWidgetSnapshot snap)
    {
        try
        {
            LinuxStoragePaths.EnsureDirectories();
            var tmp = SnapshotFilePath + ".tmp";
            var json = JsonSerializer.Serialize(snap, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(tmp, json);
            File.Move(tmp, SnapshotFilePath, overwrite: true);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[WidgetHost] Snapshot write warning: {ex.Message}");
        }
    }

    public static bool IsGnomeCompanionExtensionEnabled()
    {
        if (!OperatingSystem.IsLinux()) return false;
        try
        {
            var psi = new ProcessStartInfo("gnome-extensions", "list --enabled")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false
            };
            using var proc = Process.Start(psi);
            if (proc == null) return false;
            if (!proc.WaitForExit(1500))
            {
                try { proc.Kill(); } catch { }
                return false;
            }
            var output = proc.StandardOutput.ReadToEnd();
            return output.Split('\n').Any(line => line.Trim().Equals(GnomeExtensionUuid, StringComparison.Ordinal));
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Installs &amp; enables the Ubuntu / Zorin OS GNOME Shell Single-Click Top-Bar Glance extension:
    /// - Supports both GNOME Shell 45–50 (ESM, Ubuntu 24.04/26.04/26.10, Zorin 18) and GNOME 42–44 (legacy GJS, Zorin 17).
    /// - Subclasses PanelMenu.Button overriding vfunc_event() so single left-click toggles Glance immediately
    ///   over the Unix IPC socket without EVER opening a dropdown menu; right-click opens the minimal 4-item menu.
    /// - Automatically adds the UUID to org.gnome.shell enabled-extensions so Wayland loads it on next login.
    /// </summary>
    public static async Task<(bool Ok, string Message)> InstallGnomeCompanionExtensionAsync()
    {
        try
        {
            Directory.CreateDirectory(GnomeExtensionDir);
            var gnomeMajor = await DetectGnomeShellMajorAsync().ConfigureAwait(false);
            bool useLegacy = gnomeMajor is > 0 and < 45;

            var metadata = useLegacy
                ? """
                {
                  "uuid": "daily-widgets@intellidream.com",
                  "name": "DayOne Glance (Single-Click)",
                  "description": "Single left-click opens DayOne Glance like macOS MenuBarExtra; right-click opens quick actions. Zero extra network egress.",
                  "shell-version": ["42", "43", "44"],
                  "version": 3,
                  "url": "https://intellidream.com"
                }
                """
                : """
                {
                  "uuid": "daily-widgets@intellidream.com",
                  "name": "DayOne Glance (Single-Click)",
                  "description": "Single left-click opens DayOne Glance like macOS MenuBarExtra; right-click opens quick actions. Zero extra network egress.",
                  "shell-version": ["45", "46", "47", "48", "49", "50"],
                  "version": 3,
                  "url": "https://intellidream.com"
                }
                """;

            var extensionJs = useLegacy ? BuildLegacyGnomeExtensionJs() : BuildModernGnomeExtensionJs();

            await File.WriteAllTextAsync(Path.Combine(GnomeExtensionDir, "metadata.json"), metadata).ConfigureAwait(false);
            await File.WriteAllTextAsync(Path.Combine(GnomeExtensionDir, "extension.js"), extensionJs).ConfigureAwait(false);

            // Package bundle zip and invoke gnome-extensions install --force + enable
            var zipPath = Path.Combine(Path.GetTempPath(), $"{GnomeExtensionUuid}.zip");
            try
            {
                if (File.Exists(zipPath)) File.Delete(zipPath);
                ZipFile.CreateFromDirectory(GnomeExtensionDir, zipPath);
                await RunToolAsync("gnome-extensions", $"install --force \"{zipPath}\"").ConfigureAwait(false);
            }
            catch { }
            finally
            {
                try { if (File.Exists(zipPath)) File.Delete(zipPath); } catch { }
            }

            await RunToolAsync("gnome-extensions", $"enable {GnomeExtensionUuid}").ConfigureAwait(false);
            await EnsureInGsettingsEnabledExtensionsAsync(GnomeExtensionUuid).ConfigureAwait(false);

            var activeNow = IsGnomeCompanionExtensionEnabled();
            var verNote = useLegacy ? $"GNOME {gnomeMajor} legacy" : $"GNOME {(gnomeMajor > 0 ? gnomeMajor.ToString() : "45–50")} ESM";
            if (activeNow)
                return (true, $"Single-Click DayOne Glance ({verNote}) is installed & ACTIVE in the top bar!");
            return (true, $"Installed & auto-enabled ({verNote})! Log out & back in once on Wayland so GNOME loads the native icon and hides the old menu icon.");
        }
        catch (Exception ex)
        {
            return (false, $"Install failed: {ex.Message}");
        }
    }

    private static async Task<int> DetectGnomeShellMajorAsync()
    {
        var (ok, output) = await RunToolAsync("gnome-shell", "--version").ConfigureAwait(false);
        if (!ok || string.IsNullOrWhiteSpace(output)) return 46;
        var match = System.Text.RegularExpressions.Regex.Match(output, @"(\d+)");
        return match.Success && int.TryParse(match.Groups[1].Value, out var major) ? major : 46;
    }

    private static async Task EnsureInGsettingsEnabledExtensionsAsync(string uuid)
    {
        try
        {
            var (ok, cur) = await RunToolAsync("gsettings", "get org.gnome.shell enabled-extensions").ConfigureAwait(false);
            if (!ok) return;
            var trimmed = cur.Trim();
            if (trimmed.Contains($"'{uuid}'", StringComparison.Ordinal)) return;

            var items = new List<string>();
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(trimmed, @"'([^']+)'"))
                items.Add($"'{m.Groups[1].Value}'");
            items.Add($"'{uuid}'");

            var newList = "[" + string.Join(", ", items) + "]";
            var psi = new ProcessStartInfo("gsettings")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false
            };
            psi.ArgumentList.Add("set");
            psi.ArgumentList.Add("org.gnome.shell");
            psi.ArgumentList.Add("enabled-extensions");
            psi.ArgumentList.Add(newList);
            using var p = Process.Start(psi);
            if (p != null) await p.WaitForExitAsync().ConfigureAwait(false);
        }
        catch { }
    }

    private static string BuildModernGnomeExtensionJs() => """
        import GLib from 'gi://GLib';
        import Gio from 'gi://Gio';
        import St from 'gi://St';
        import Clutter from 'gi://Clutter';
        import GObject from 'gi://GObject';
        import * as Main from 'resource:///org/gnome/shell/ui/main.js';
        import * as PanelMenu from 'resource:///org/gnome/shell/ui/panelMenu.js';
        import * as PopupMenu from 'resource:///org/gnome/shell/ui/popupMenu.js';
        import {Extension} from 'resource:///org/gnome/shell/extensions/extension.js';

        const ICON_PATH = GLib.build_filenamev([GLib.get_home_dir(), '.local', 'share', 'icons', 'hicolor', '256x256', 'apps', 'daily.png']);
        const SNAPSHOT_PATH = GLib.build_filenamev([GLib.get_home_dir(), '.cache', 'Daily', 'widget_snapshot.json']);

        function readWidgetsActive() {
            try {
                const f = Gio.File.new_for_path(SNAPSHOT_PATH);
                if (!f.query_exists(null)) return false;
                const [ok, bytes] = f.load_contents(null);
                if (!ok) return false;
                const snap = JSON.parse(new TextDecoder().decode(bytes));
                return snap.HasVisibleWidgets === true;
            } catch (_) {
                return false;
            }
        }

        function getIpcSocketPath() {
            const user = GLib.get_user_name().replace(/[^a-zA-Z0-9_-]/g, '_');
            return GLib.build_filenamev([GLib.get_user_runtime_dir(), `daily-linux-${user}-ipc.sock`]);
        }

        function sendIpcUri(uri) {
            try {
                const sockPath = getIpcSocketPath();
                const sockFile = Gio.File.new_for_path(sockPath);
                if (sockFile.query_exists(null)) {
                    const addr = Gio.UnixSocketAddress.new(sockPath);
                    const client = new Gio.SocketClient();
                    client.set_timeout(1);
                    const conn = client.connect(addr, null);
                    const out = conn.get_output_stream();
                    const bytes = new TextEncoder().encode(`uri:${uri}\n`);
                    out.write_all(bytes, null);
                    out.flush(null);
                    try { conn.close(null); } catch (_) {}
                    return true;
                }
            } catch (_) {}
            try {
                if (uri !== 'daily://quit')
                    GLib.spawn_command_line_async(`gio open ${uri}`);
            } catch (_) {}
            return false;
        }

        const DayOneGlanceButton = GObject.registerClass(
        class DayOneGlanceButton extends PanelMenu.Button {
            _init() {
                super._init(0.5, 'DayOne Glance', false);
                this._box = new St.BoxLayout({style_class: 'panel-status-menu-box'});
                this._icon = new St.Icon({
                    icon_size: 18,
                    y_align: Clutter.ActorAlign.CENTER
                });
                this._fallbackLabel = new St.Label({
                    text: 'D',
                    y_align: Clutter.ActorAlign.CENTER
                });
                this.updateIcon();
                this._box.add_child(this._icon);
                this._box.add_child(this._fallbackLabel);
                this.add_child(this._box);

                const glanceItem = new PopupMenu.PopupMenuItem('Glance');
                glanceItem.connect('activate', () => sendIpcUri('daily://glance'));
                this.menu.addMenuItem(glanceItem);

                const orbitItem = new PopupMenu.PopupMenuItem('Orbit');
                orbitItem.connect('activate', () => sendIpcUri('daily://dashboard'));
                this.menu.addMenuItem(orbitItem);

                this.menu.addMenuItem(new PopupMenu.PopupSeparatorMenuItem());

                this._widgetsItem = new PopupMenu.PopupMenuItem('Widgets');
                this._widgetsItem.setOrnament(readWidgetsActive() ? PopupMenu.Ornament.CHECK : PopupMenu.Ornament.NONE);
                this._widgetsItem.connect('activate', () => sendIpcUri('daily://widgets'));
                this.menu.addMenuItem(this._widgetsItem);

                this.menu.addMenuItem(new PopupMenu.PopupSeparatorMenuItem());

                const exitItem = new PopupMenu.PopupMenuItem('Exit');
                exitItem.connect('activate', () => sendIpcUri('daily://quit'));
                this.menu.addMenuItem(exitItem);

                this.menu.connect('open-state-changed', (_menu, isOpen) => {
                    if (isOpen && this._widgetsItem)
                        this._widgetsItem.setOrnament(readWidgetsActive() ? PopupMenu.Ornament.CHECK : PopupMenu.Ornament.NONE);
                });
            }

            vfunc_event(event) {
                const type = event.type();
                if (type === Clutter.EventType.BUTTON_PRESS) {
                    const btn = event.get_button();
                    if (btn === Clutter.BUTTON_PRIMARY) {
                        if (this.menu && this.menu.isOpen)
                            this.menu.close();
                        if (Main.panel.menuManager.activeMenu)
                            Main.panel.menuManager._closeMenu(true, Main.panel.menuManager.activeMenu);
                        sendIpcUri('daily://glance');
                        return Clutter.EVENT_STOP;
                    }
                    if (btn === Clutter.BUTTON_SECONDARY) {
                        if (this._widgetsItem)
                            this._widgetsItem.setOrnament(readWidgetsActive() ? PopupMenu.Ornament.CHECK : PopupMenu.Ornament.NONE);
                        this.menu.toggle();
                        return Clutter.EVENT_STOP;
                    }
                }
                if (type === Clutter.EventType.TOUCH_BEGIN) {
                    sendIpcUri('daily://glance');
                    return Clutter.EVENT_STOP;
                }
                return Clutter.EVENT_PROPAGATE;
            }

            updateIcon() {
                try {
                    const f = Gio.File.new_for_path(ICON_PATH);
                    if (f.query_exists(null)) {
                        this._icon.gicon = new Gio.FileIcon({file: f});
                        this._icon.show();
                        this._fallbackLabel.hide();
                        return;
                    }
                } catch (_) {}
                this._icon.hide();
                this._fallbackLabel.show();
            }
        });

        export default class DayOneGlanceExtension extends Extension {
            enable() {
                this._indicator = new DayOneGlanceButton();
                Main.panel.addToStatusArea(this.uuid, this._indicator);
                this._timer = GLib.timeout_add_seconds(GLib.PRIORITY_DEFAULT, 30, () => {
                    this._indicator?.updateIcon();
                    return GLib.SOURCE_CONTINUE;
                });
            }

            disable() {
                if (this._timer) {
                    GLib.source_remove(this._timer);
                    this._timer = null;
                }
                if (this._indicator) {
                    this._indicator.destroy();
                    this._indicator = null;
                }
            }
        }
        """;

    private static string BuildLegacyGnomeExtensionJs() => """
        const {GLib, Gio, St, Clutter, GObject} = imports.gi;
        const Main = imports.ui.main;
        const PanelMenu = imports.ui.panelMenu;
        const PopupMenu = imports.ui.popupMenu;
        const ByteArray = imports.byteArray;

        const ICON_PATH = GLib.build_filenamev([GLib.get_home_dir(), '.local', 'share', 'icons', 'hicolor', '256x256', 'apps', 'daily.png']);
        const SNAPSHOT_PATH = GLib.build_filenamev([GLib.get_home_dir(), '.cache', 'Daily', 'widget_snapshot.json']);

        function readWidgetsActive() {
            try {
                const f = Gio.File.new_for_path(SNAPSHOT_PATH);
                if (!f.query_exists(null)) return false;
                const [ok, bytes] = f.load_contents(null);
                if (!ok) return false;
                const snap = JSON.parse(ByteArray.toString(bytes));
                return snap.HasVisibleWidgets === true;
            } catch (_) {
                return false;
            }
        }

        function getIpcSocketPath() {
            const user = GLib.get_user_name().replace(/[^a-zA-Z0-9_-]/g, '_');
            return GLib.build_filenamev([GLib.get_user_runtime_dir(), `daily-linux-${user}-ipc.sock`]);
        }

        function sendIpcUri(uri) {
            try {
                const sockPath = getIpcSocketPath();
                const sockFile = Gio.File.new_for_path(sockPath);
                if (sockFile.query_exists(null)) {
                    const addr = Gio.UnixSocketAddress.new(sockPath);
                    const client = new Gio.SocketClient();
                    client.set_timeout(1);
                    const conn = client.connect(addr, null);
                    const out = conn.get_output_stream();
                    const bytes = ByteArray.fromString(`uri:${uri}\n`);
                    out.write_all(bytes, null);
                    out.flush(null);
                    try { conn.close(null); } catch (_) {}
                    return true;
                }
            } catch (_) {}
            try {
                if (uri !== 'daily://quit')
                    GLib.spawn_command_line_async(`gio open ${uri}`);
            } catch (_) {}
            return false;
        }

        const DayOneGlanceButton = GObject.registerClass(
        class DayOneGlanceButton extends PanelMenu.Button {
            _init() {
                super._init(0.5, 'DayOne Glance', false);
                this._box = new St.BoxLayout({style_class: 'panel-status-menu-box'});
                this._icon = new St.Icon({
                    icon_size: 18,
                    y_align: Clutter.ActorAlign.CENTER
                });
                this._fallbackLabel = new St.Label({
                    text: 'D',
                    y_align: Clutter.ActorAlign.CENTER
                });
                this.updateIcon();
                this._box.add_child(this._icon);
                this._box.add_child(this._fallbackLabel);
                this.add_child(this._box);

                const glanceItem = new PopupMenu.PopupMenuItem('Glance');
                glanceItem.connect('activate', () => sendIpcUri('daily://glance'));
                this.menu.addMenuItem(glanceItem);

                const orbitItem = new PopupMenu.PopupMenuItem('Orbit');
                orbitItem.connect('activate', () => sendIpcUri('daily://dashboard'));
                this.menu.addMenuItem(orbitItem);

                this.menu.addMenuItem(new PopupMenu.PopupSeparatorMenuItem());

                this._widgetsItem = new PopupMenu.PopupMenuItem('Widgets');
                this._widgetsItem.setOrnament(readWidgetsActive() ? PopupMenu.Ornament.CHECK : PopupMenu.Ornament.NONE);
                this._widgetsItem.connect('activate', () => sendIpcUri('daily://widgets'));
                this.menu.addMenuItem(this._widgetsItem);

                this.menu.addMenuItem(new PopupMenu.PopupSeparatorMenuItem());

                const exitItem = new PopupMenu.PopupMenuItem('Exit');
                exitItem.connect('activate', () => sendIpcUri('daily://quit'));
                this.menu.addMenuItem(exitItem);

                this.menu.connect('open-state-changed', (_menu, isOpen) => {
                    if (isOpen && this._widgetsItem)
                        this._widgetsItem.setOrnament(readWidgetsActive() ? PopupMenu.Ornament.CHECK : PopupMenu.Ornament.NONE);
                });
            }

            vfunc_event(event) {
                const type = event.type();
                if (type === Clutter.EventType.BUTTON_PRESS) {
                    const btn = event.get_button();
                    if (btn === Clutter.BUTTON_PRIMARY) {
                        if (this.menu && this.menu.isOpen)
                            this.menu.close();
                        if (Main.panel.menuManager.activeMenu)
                            Main.panel.menuManager._closeMenu(true, Main.panel.menuManager.activeMenu);
                        sendIpcUri('daily://glance');
                        return Clutter.EVENT_STOP;
                    }
                    if (btn === Clutter.BUTTON_SECONDARY) {
                        if (this._widgetsItem)
                            this._widgetsItem.setOrnament(readWidgetsActive() ? PopupMenu.Ornament.CHECK : PopupMenu.Ornament.NONE);
                        this.menu.toggle();
                        return Clutter.EVENT_STOP;
                    }
                }
                if (type === Clutter.EventType.TOUCH_BEGIN) {
                    sendIpcUri('daily://glance');
                    return Clutter.EVENT_STOP;
                }
                return Clutter.EVENT_PROPAGATE;
            }

            updateIcon() {
                try {
                    const f = Gio.File.new_for_path(ICON_PATH);
                    if (f.query_exists(null)) {
                        this._icon.gicon = new Gio.FileIcon({file: f});
                        this._icon.show();
                        this._fallbackLabel.hide();
                        return;
                    }
                } catch (_) {}
                this._icon.hide();
                this._fallbackLabel.show();
            }
        });

        let _indicator = null;
        let _timer = null;

        function init() {}

        function enable() {
            _indicator = new DayOneGlanceButton();
            Main.panel.addToStatusArea('daily-widgets@intellidream.com', _indicator);
            _timer = GLib.timeout_add_seconds(GLib.PRIORITY_DEFAULT, 30, () => {
                if (_indicator) _indicator.updateIcon();
                return GLib.SOURCE_CONTINUE;
            });
        }

        function disable() {
            if (_timer) {
                GLib.source_remove(_timer);
                _timer = null;
            }
            if (_indicator) {
                _indicator.destroy();
                _indicator = null;
            }
        }
        """;

    private static async Task<(bool Ok, string Output)> RunToolAsync(string file, string args)
    {
        try
        {
            var psi = new ProcessStartInfo(file, args)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false
            };
            using var p = Process.Start(psi);
            if (p == null) return (false, "not found");
            var stdout = await p.StandardOutput.ReadToEndAsync().ConfigureAwait(false);
            var stderr = await p.StandardError.ReadToEndAsync().ConfigureAwait(false);
            await p.WaitForExitAsync().ConfigureAwait(false);
            return (p.ExitCode == 0, string.IsNullOrWhiteSpace(stderr) ? stdout : stderr);
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }
}
