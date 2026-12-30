using System.Text.Json;
using Avalonia.Threading;
using Daily.Linux.Views;
using Daily.Services;
using Daily.Services.Finances;
using Daily_WinUI.Services.Cosmos;

namespace Daily.Linux.Services;

public sealed class LinuxWidgetSnapshot
{
    public string UpdatedLocal { get; set; } = DateTime.Now.ToString("HH:mm");
    public string DateLabel { get; set; } = DateTime.Today.ToString("ddd, MMM d");
    public string TempLabel { get; set; } = "--°";
    public string CityName { get; set; } = "DayOne";
    public string WeatherCondition { get; set; } = "Offline";
    public double WaterLiters { get; set; }
    public double WaterTargetLiters { get; set; } = 2.0;
    public int SmokesCount { get; set; }
    public string SmokesSummary { get; set; } = "Smoke-Free Today! 🌟";
    public string StepsLabel { get; set; } = "-- steps";
    public string RhrLabel { get; set; } = "-- bpm";
    public string MoonDescription { get; set; } = "Moon Phase";
    public int MoonIllumPct { get; set; }
    public int ActiveTagCount { get; set; }
    public List<string> TopTagdos { get; set; } = [];
    public int OrbitOnlineCount { get; set; }
    public string NetWorthRonLabel { get; set; } = "-- RON";
    public string NetWorthEurLabel { get; set; } = "-- EUR";
    public string SleepDurationLabel { get; set; } = "--h --m";
    public string SleepScoreLabel { get; set; } = "--";
    public string ReadinessLabel { get; set; } = "--";
    public string StressLabel { get; set; } = "-- / 100";
    public string StressBand { get; set; } = "No sample";
    public string HrvLabel { get; set; } = "-- ms";
}

/// <summary>
/// Phase 6 Desktop Widgets host service:
/// - Manages persistent translucent DesktopWidgetWindow instances (glance, habits, weather_cosmos, tagdos, money, sleep, stress).
/// - Exports ~/.cache/Daily/widget_snapshot.json on every refresh (zero extra Supabase egress).
/// - Installs optional GNOME Shell 45–50 ESM top-bar companion extension reading the snapshot JSON.
/// </summary>
public sealed class LinuxWidgetHostService
{
    public static readonly string[] AllWidgetKinds = ["glance", "habits", "weather_cosmos", "tagdos", "money", "sleep", "stress"];
    public static string SnapshotFilePath => Path.Combine(LinuxStoragePaths.CacheDir, "widget_snapshot.json");
    public static string GnomeExtensionDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        ".local", "share", "gnome-shell", "extensions", "daily-widgets@intellidream.com");

    private readonly LinuxWeatherService _weather;
    private readonly LinuxHealthService _health;
    private readonly IHabitsService _habits;
    private readonly ITagdosService _tagdos;
    private readonly IFinancesService _finances;
    private readonly LinuxOrbitConstellationService _orbit;
    private readonly LinuxSkinManager _skinManager;

    private readonly Dictionary<string, DesktopWidgetWindow> _windows = new(StringComparer.OrdinalIgnoreCase);
    private LinuxWidgetSnapshot _latestSnapshot = new();
    private AppUiSkin _currentSkin = AppUiSkin.LiquidGlass;
    private DispatcherTimer? _periodicTimer;
    private DispatcherTimer? _debounceTimer;

    public event Action<string>? OpenRouteRequested;

    public LinuxWidgetHostService(
        LinuxWeatherService weather,
        LinuxHealthService health,
        IHabitsService habits,
        ITagdosService tagdos,
        IFinancesService finances,
        LinuxOrbitConstellationService orbit,
        LinuxSkinManager skinManager)
    {
        _weather = weather;
        _health = health;
        _habits = habits;
        _tagdos = tagdos;
        _finances = finances;
        _orbit = orbit;
        _skinManager = skinManager;
        _currentSkin = skinManager.CurrentSkin;

        _habits.OnHabitsUpdated += ScheduleDebouncedRefresh;
        _tagdos.DataChanged += (_, _) => ScheduleDebouncedRefresh();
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

    public bool IsWidgetEnabled(string kind)
    {
        var s = LinuxSettingsService.Load();
        return s.EnabledWidgets.TryGetValue(kind, out var p) && p.Enabled;
    }

    public bool HasAnyVisibleWidget => _windows.Count > 0;

    public void RestoreEnabledWidgets()
    {
        var s = LinuxSettingsService.Load();
        foreach (var kind in AllWidgetKinds)
        {
            if (s.EnabledWidgets.TryGetValue(kind, out var p) && p.Enabled)
                ShowWidgetInternal(kind, p);
        }
        _ = RefreshAllWidgetsAsync();
    }

    public void SetWidgetEnabled(string kind, bool enabled)
    {
        LinuxSettingsService.Update(s =>
        {
            if (!s.EnabledWidgets.TryGetValue(kind, out var p))
            {
                p = DefaultPlacement(kind);
                s.EnabledWidgets[kind] = p;
            }
            p.Enabled = enabled;
        });

        Dispatcher.UIThread.Post(() =>
        {
            if (enabled)
            {
                var p = LinuxSettingsService.Load().EnabledWidgets.GetValueOrDefault(kind) ?? DefaultPlacement(kind);
                ShowWidgetInternal(kind, p);
                _ = RefreshAllWidgetsAsync();
            }
            else if (_windows.Remove(kind, out var win))
            {
                win.Close();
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
                SetWidgetEnabled("glance", true);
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
            }
        });
    }

    public void UpdateOptions(bool alwaysOnTop, bool locked)
    {
        LinuxSettingsService.Update(s =>
        {
            s.WidgetsAlwaysOnTop = alwaysOnTop;
            s.WidgetsLockPositions = locked;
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
            OrbitOnlineCount = _orbit.FleetDevices.Count(d => d.IsOnline)
        };

        try
        {
            var wx = await _weather.GetWeatherForSavedOrDetectedAsync(forceRefresh: false).ConfigureAwait(false);
            if (wx != null)
            {
                snap.TempLabel = $"{wx.Temperature:0}{wx.TempUnitSymbol}";
                snap.CityName = wx.CityName;
                snap.WeatherCondition = wx.Description;
            }
        }
        catch { }

        try
        {
            var waterGoal = await _habits.GetGoalAsync("water").ConfigureAwait(false);
            var waterLogs = await _habits.GetLogsAsync("water", DateTime.Today).ConfigureAwait(false);
            var waterMl = waterLogs.Sum(l => l.Unit?.Equals("L", StringComparison.OrdinalIgnoreCase) == true ? l.Value * 1000 : l.Value);
            snap.WaterLiters = waterMl / 1000.0;
            snap.WaterTargetLiters = Math.Max(0.5, waterGoal.TargetValue > 0
                ? (waterGoal.Unit?.Equals("L", StringComparison.OrdinalIgnoreCase) == true ? waterGoal.TargetValue : waterGoal.TargetValue / 1000.0)
                : s.HabitsWaterTargetLiters);

            var smokeLogs = await _habits.GetLogsAsync("smokes", DateTime.Today).ConfigureAwait(false);
            snap.SmokesCount = (int)Math.Round(smokeLogs.Sum(l => Math.Max(1, l.Value)));
            snap.SmokesSummary = snap.SmokesCount == 0 ? "Smoke-Free Today! 🌟" : $"{snap.SmokesCount} logged today";
        }
        catch { }

        try
        {
            var hs = await _health.GetDailySummaryAsync(DateTime.Today, forceRefresh: false).ConfigureAwait(false);
            if (hs != null)
            {
                snap.StepsLabel = hs.Steps.HasValue ? $"{hs.Steps:N0} steps" : "-- steps";
                var latestBpm = hs.Summary?.Cardiovascular?.IntradayHeartRate?.LastOrDefault()?.Bpm;
                var bpm = latestBpm > 0 ? latestBpm : hs.Rhr;
                snap.RhrLabel = bpm.HasValue && bpm > 0 ? $"{bpm:0} bpm" : "-- bpm";

                if (hs.SleepAsleepS.HasValue && hs.SleepAsleepS.Value > 0)
                {
                    var ts = TimeSpan.FromSeconds(hs.SleepAsleepS.Value);
                    snap.SleepDurationLabel = $"{(int)ts.TotalHours}h {ts.Minutes}m";
                }
                if (hs.SleepScore.HasValue)
                    snap.SleepScoreLabel = $"{hs.SleepScore.Value}";
                var rScore = hs.Summary?.Readiness?.Score;
                snap.ReadinessLabel = rScore.HasValue ? $"{Math.Round((double)rScore.Value):0}" : (hs.SleepScore.HasValue ? $"S {hs.SleepScore.Value}" : "--");

                if (hs.StressAvg.HasValue)
                {
                    snap.StressLabel = $"{hs.StressAvg.Value} / 100";
                    snap.StressBand = hs.StressAvg.Value <= 35 ? "Calm" : (hs.StressAvg.Value <= 65 ? "Balanced" : "Elevated");
                }
                snap.HrvLabel = hs.HrvSdnn.HasValue ? $"{hs.HrvSdnn.Value:0} ms" : "-- ms";
            }
        }
        catch { }

        try
        {
            var ledger = await _finances.GetSmartLedgerAsync(false).ConfigureAwait(false);
            if (ledger != null && !string.IsNullOrWhiteSpace(ledger.LedgerText))
            {
                var parsed = SmartLedgerParser.Parse(ledger.LedgerText);
                snap.NetWorthRonLabel = $"{parsed.NetWorth:N0} RON";
                snap.NetWorthEurLabel = $"{parsed.NetWorthEUR:N0} EUR";
            }
        }
        catch { }

        try
        {
            var moon = AstronomyService.Shared.GetMoonPhase(DateTime.UtcNow, s.LastLatitude ?? 44.4323, s.LastLongitude ?? 26.1063);
            snap.MoonDescription = moon.Description;
            snap.MoonIllumPct = moon.IlluminationPercent;
        }
        catch { }

        try
        {
            var streams = await _tagdos.GetStreamsAsync().ConfigureAwait(false);
            var pills = streams.FirstOrDefault()?.Clusters.SelectMany(c => c.Pills).Where(p => !p.IsCompleted).ToList() ?? [];
            snap.ActiveTagCount = pills.Count;
            snap.TopTagdos = pills.Take(5).Select(p => p.Text).ToList();
        }
        catch { }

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
        var win = new DesktopWidgetWindow(kind, placement.X, placement.Y, s.WidgetsAlwaysOnTop, s.WidgetsLockPositions);
        win.ApplySkin(_currentSkin);
        win.RenderSnapshot(_latestSnapshot);
        win.OpenRouteRequested += route => OpenRouteRequested?.Invoke(route);
        win.HideRequested += k => SetWidgetEnabled(k, false);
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
            }
        };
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
        win.QuickWaterRequested += async () =>
        {
            try
            {
                await _habits.AddLogAsync("water", 250, "ml", DateTime.UtcNow, "{\"drink\":\"Water\"}");
                await RefreshAllWidgetsAsync();
            }
            catch (Exception ex) { Console.Error.WriteLine($"[WidgetHost] QuickWater error: {ex.Message}"); }
        };
        win.QuickSmokeRequested += async () =>
        {
            try
            {
                await _habits.AddLogAsync("smokes", 1, "unit", DateTime.UtcNow, "{\"type\":\"Cigarette\"}");
                await RefreshAllWidgetsAsync();
            }
            catch (Exception ex) { Console.Error.WriteLine($"[WidgetHost] QuickSmoke error: {ex.Message}"); }
        };

        _windows[kind] = win;
        win.Show();
    }

    private static WidgetPlacement DefaultPlacement(string kind) => kind switch
    {
        "habits" => new WidgetPlacement { Enabled = true, X = 48, Y = 264 },
        "weather_cosmos" => new WidgetPlacement { Enabled = true, X = 48, Y = 436 },
        "tagdos" => new WidgetPlacement { Enabled = true, X = 48, Y = 620 },
        "money" => new WidgetPlacement { Enabled = true, X = 392, Y = 72 },
        "sleep" => new WidgetPlacement { Enabled = true, X = 392, Y = 234 },
        "stress" => new WidgetPlacement { Enabled = true, X = 392, Y = 400 },
        _ => new WidgetPlacement { Enabled = true, X = 48, Y = 72 }
    };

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

    /// <summary>
    /// Installs a lightweight GNOME Shell 45–49 ESM top-bar companion extension reading
    /// ~/.cache/Daily/widget_snapshot.json locally (zero network egress).
    /// </summary>
    public static async Task<(bool Ok, string Message)> InstallGnomeCompanionExtensionAsync()
    {
        try
        {
            Directory.CreateDirectory(GnomeExtensionDir);

            var metadata = """
            {
              "uuid": "daily-widgets@intellidream.com",
              "name": "DayOne Glance Companion",
              "description": "Reads ~/.cache/Daily/widget_snapshot.json and displays live DayOne hydration, weather, and quick actions in the GNOME top bar.",
              "shell-version": ["45", "46", "47", "48", "49", "50"],
              "version": 1,
              "url": "https://intellidream.com"
            }
            """;

            var extensionJs = """
            import GLib from 'gi://GLib';
            import Gio from 'gi://Gio';
            import St from 'gi://St';
            import Clutter from 'gi://Clutter';
            import * as Main from 'resource:///org/gnome/shell/ui/main.js';
            import * as PanelMenu from 'resource:///org/gnome/shell/ui/panelMenu.js';
            import * as PopupMenu from 'resource:///org/gnome/shell/ui/popupMenu.js';
            import {Extension} from 'resource:///org/gnome/shell/extensions/extension.js';

            const SNAPSHOT_PATH = GLib.build_filenamev([GLib.get_home_dir(), '.cache', 'Daily', 'widget_snapshot.json']);

            export default class DayOneGlanceExtension extends Extension {
                enable() {
                    this._indicator = new PanelMenu.Button(0.0, 'DayOne Glance', false);
                    this._label = new St.Label({
                        text: 'DayOne',
                        y_align: Clutter.ActorAlign.CENTER
                    });
                    this._indicator.add_child(this._label);

                    this._summaryItem = new PopupMenu.PopupMenuItem('Waiting for DayOne snapshot...', {reactive: false});
                    this._indicator.menu.addMenuItem(this._summaryItem);
                    this._indicator.menu.addMenuItem(new PopupMenu.PopupSeparatorMenuItem());

                    const openGlance = new PopupMenu.PopupMenuItem('Open DayOne Glance');
                    openGlance.connect('activate', () => GLib.spawn_command_line_async('gio open daily://glance'));
                    this._indicator.menu.addMenuItem(openGlance);

                    const openBrief = new PopupMenu.PopupMenuItem('Open Smart Briefing');
                    openBrief.connect('activate', () => GLib.spawn_command_line_async('gio open daily://briefing'));
                    this._indicator.menu.addMenuItem(openBrief);

                    const openApp = new PopupMenu.PopupMenuItem('Open Full DayOne');
                    openApp.connect('activate', () => GLib.spawn_command_line_async('gio open daily://dashboard'));
                    this._indicator.menu.addMenuItem(openApp);

                    Main.panel.addToStatusArea(this.uuid, this._indicator);
                    this._refresh();
                    this._timer = GLib.timeout_add_seconds(GLib.PRIORITY_DEFAULT, 30, () => {
                        this._refresh();
                        return GLib.SOURCE_CONTINUE;
                    });
                }

                _refresh() {
                    try {
                        const file = Gio.File.new_for_path(SNAPSHOT_PATH);
                        if (!file.query_exists(null)) return;
                        const [ok, bytes] = file.load_contents(null);
                        if (!ok) return;
                        const text = new TextDecoder().decode(bytes);
                        const snap = JSON.parse(text);
                        this._label.set_text(`${snap.TempLabel ?? '--°'} · ${(snap.WaterLiters ?? 0).toFixed(1)}L`);
                        this._summaryItem.label.set_text(
                            `${snap.CityName ?? 'DayOne'} | ${snap.SmokesSummary ?? ''} | ${snap.ActiveTagCount ?? 0} tags`
                        );
                    } catch (_) {}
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

            await File.WriteAllTextAsync(Path.Combine(GnomeExtensionDir, "metadata.json"), metadata).ConfigureAwait(false);
            await File.WriteAllTextAsync(Path.Combine(GnomeExtensionDir, "extension.js"), extensionJs).ConfigureAwait(false);
            return (true, $"Installed at {GnomeExtensionDir}. Enable via: gnome-extensions enable daily-widgets@intellidream.com (re-login on Wayland if newly added).");
        }
        catch (Exception ex)
        {
            return (false, $"Install failed: {ex.Message}");
        }
    }
}
