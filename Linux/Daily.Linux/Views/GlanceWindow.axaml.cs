using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Daily.Linux.Controls;
using Daily.Linux.Services;
using Daily.Models;
using Daily.Services;
using Daily_WinUI.Services.Cosmos;
using Microsoft.Extensions.DependencyInjection;

namespace Daily.Linux.Views;

/// <summary>
/// Frameless translucent DayOne Glance companion popover matching MacOS/Daily/Views/MenuBar/MenuBarCompanionView.swift.
/// Hardened for Linux X11/Wayland: Closing→Hide, Escape &amp; Deactivated auto-hide, WorkingArea height clamp,
/// full try/catch on async actions, live Habits/Orbit subscriptions, and LCARS inner card styling.
/// </summary>
public partial class GlanceWindow : Window
{
    private readonly LinuxAuthService _auth;
    private readonly LinuxUserAvatarService _avatar;
    private readonly LinuxWeatherService _weather;
    private readonly LinuxHealthService _health;
    private readonly IHabitsService _habits;
    private readonly ITagdosService _tagdos;
    private readonly LinuxCalendarService _calendar;
    private readonly LinuxOrbitConstellationService _orbit;
    private readonly LinuxSystemControlService _sysControl;
    private readonly LinuxWidgetHostService _widgets;
    private string _entryMode = "note";
    private AppUiSkin _skin = AppUiSkin.LiquidGlass;
    private bool _orbitExpanded;
    private string? _preferredMediaDeviceKey;
    private OrbitConstellationDevice? _activeMediaDevice;
    private DateTime _shownAtUtc = DateTime.MinValue;
    private DispatcherTimer? _feedbackTimer;

    public event Action<string>? OpenFullAppRequested;
    public event Action? OpenBriefingRequested;
    public event Action? ToggleVeilRequested;
    public event Action? ExitAppRequested;

    public GlanceWindow()
    {
        InitializeComponent();
        _auth = App.Services.GetRequiredService<LinuxAuthService>();
        _avatar = App.Services.GetRequiredService<LinuxUserAvatarService>();
        _weather = App.Services.GetRequiredService<LinuxWeatherService>();
        _health = App.Services.GetRequiredService<LinuxHealthService>();
        _habits = App.Services.GetRequiredService<IHabitsService>();
        _tagdos = App.Services.GetRequiredService<ITagdosService>();
        _calendar = App.Services.GetRequiredService<LinuxCalendarService>();
        _orbit = App.Services.GetRequiredService<LinuxOrbitConstellationService>();
        _sysControl = App.Services.GetRequiredService<LinuxSystemControlService>();
        _widgets = App.Services.GetRequiredService<LinuxWidgetHostService>();

        _avatar.AvatarChanged += OnAvatarChanged;
        _habits.OnHabitsUpdated += OnLiveHabitsUpdated;
        _calendar.EventsChanged += OnLiveCalendarUpdated;
        _orbit.StateChanged += OnLiveOrbitUpdated;

        Closing += OnWindowClosing;
        Deactivated += OnWindowDeactivated;
        KeyDown += OnWindowKeyDown;
        Opened += (_, _) => Dispatcher.UIThread.Post(() => PositionNearTopRight());

        MountIcons();
        BuildQuickJumpGrid();
        UpdateEntryModeButtons();
        ApplyAvatar(_avatar.CurrentAvatar);
        ApplySkin(App.Services.GetRequiredService<LinuxSkinManager>().CurrentSkin);
        PositionNearTopRight();
    }

    private void OnAvatarChanged(Bitmap? bmp) => Dispatcher.UIThread.Post(() => ApplyAvatar(bmp));
    private void OnLiveHabitsUpdated() { if (IsVisible) Dispatcher.UIThread.Post(() => _ = RefreshHabitsAsync()); }
    private void OnLiveCalendarUpdated() { if (IsVisible) Dispatcher.UIThread.Post(() => _ = RefreshCalendarPreviewAsync()); }
    private void OnLiveOrbitUpdated()
    {
        if (!IsVisible) return;
        Dispatcher.UIThread.Post(() =>
        {
            OrbitStatusText.Text = $"Orbit Mesh · {_orbit.FleetDevices.Count(d => d.IsOnline)} online";
            if (_orbitExpanded) RenderOrbitExpandedDevices();
        });
    }

    private void OnWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        if (!App.IsExiting)
        {
            e.Cancel = true;
            Hide();
            return;
        }
        _avatar.AvatarChanged -= OnAvatarChanged;
        _habits.OnHabitsUpdated -= OnLiveHabitsUpdated;
        _calendar.EventsChanged -= OnLiveCalendarUpdated;
        _orbit.StateChanged -= OnLiveOrbitUpdated;
        _feedbackTimer?.Stop();
    }

    private void OnWindowDeactivated(object? sender, EventArgs e)
    {
        // Guard 350ms after Show() so X11/Wayland focus handoff doesn't dismiss immediately.
        if (!IsVisible) return;
        if ((DateTime.UtcNow - _shownAtUtc).TotalMilliseconds < 350) return;
        Hide();
    }

    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Hide();
            e.Handled = true;
        }
    }

    private void MountIcons()
    {
        var white = Brushes.White;
        VeilToggleBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Veil, 12, white, 1.9);
        WeatherCondIconHost.Child = VectorIcons.CreateStrokeIcon(VectorIcons.Cloud, 20, new SolidColorBrush(Color.Parse("#BAE6FD")), 1.9);
        VitalsHeartIconHost.Child = VectorIcons.CreateFillIcon(VectorIcons.Heart, 18, new SolidColorBrush(Color.Parse("#FF2D55")));
        VitalsStepsIconHost.Child = VectorIcons.CreateStrokeIcon(VectorIcons.Activity, 10, new SolidColorBrush(Color.Parse("#00E5FF")), 2.0);
        MediaPrevBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.SkipPrev, 9.5, white, 1.9);
        MediaPlayBtn.Content = VectorIcons.CreateFillIcon(VectorIcons.Play, 9.5, new SolidColorBrush(Color.Parse("#00E5FF")));
        MediaNextBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.SkipNext, 10, white, 1.9);
        MuteBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Volume, 10, white, 1.9);
        OrbitExpandBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.ArrowDown, 10.5, new SolidColorBrush(Color.Parse("#00E5FF")), 2.0);
    }

    private void BuildQuickJumpGrid()
    {
        QuickJumpGrid.Children.Clear();
        bool isLcars = _skin.IsLcars();
        var lp = LcarsPalette.ForSkin(_skin);
        var items = new (string Label, string Route)[]
        {
            ("Home", "dashboard"), ("Habits", "habits"), ("Health", "health"), ("TagDoS", "tagdos"),
            ("Money", "finances"), ("News", "news"), ("Prism", "prism"), ("Brief", "briefing")
        };
        foreach (var (label, route) in items)
        {
            var b = new Button
            {
                Content = isLcars ? label.ToUpperInvariant() : label,
                Margin = new Thickness(2),
                Padding = new Thickness(0, 7),
                HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
                HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Center,
                CornerRadius = new CornerRadius(isLcars ? 6 : 10),
                Background = isLcars
                    ? new SolidColorBrush(route == "briefing" ? lp.Primary : lp.SurfaceElevated)
                    : new SolidColorBrush(Color.Parse(route == "briefing" ? "#2400E5FF" : "#12FFFFFF")),
                BorderBrush = isLcars
                    ? new SolidColorBrush(lp.Primary) { Opacity = 0.6 }
                    : new SolidColorBrush(Color.Parse(route == "briefing" ? "#5500E5FF" : "#20FFFFFF")),
                BorderThickness = new Thickness(1),
                Foreground = isLcars && route == "briefing" ? Brushes.Black : Brushes.White,
                FontSize = isLcars ? 10.5 : 11,
                FontWeight = FontWeight.SemiBold
            };
            b.Click += (_, _) =>
            {
                Hide();
                if (route == "briefing") OpenBriefingRequested?.Invoke();
                else OpenFullAppRequested?.Invoke(route);
            };
            QuickJumpGrid.Children.Add(b);
        }
    }

    public void PositionNearTopRight(Window? anchorWindow = null)
    {
        try
        {
            Screen? screen = null;
            if (anchorWindow != null)
                screen = Screens.ScreenFromWindow(anchorWindow);
            screen ??= Screens.Primary;
            if (screen == null) return;

            var wa = screen.WorkingArea;
            var bounds = screen.Bounds;
            var scale = screen.Scaling <= 0 ? 1.0 : screen.Scaling;
            int rightEdge = Math.Min(wa.X + wa.Width, bounds.X + bounds.Width);
            int bottomEdge = Math.Min(wa.Y + wa.Height, bounds.Y + bounds.Height);
            int availH = Math.Max(360, bottomEdge - Math.Max(wa.Y, bounds.Y));
            int maxDipH = Math.Max(360, (int)(availH / scale) - 40);
            Height = Math.Min(754, maxDipH);

            double effectiveW = Bounds.Width > 100 ? Bounds.Width : (double.IsNaN(Width) ? 368 : Width);
            int wPx = (int)Math.Round(effectiveW * scale);
            int marginPx = (int)Math.Round(16 * scale);
            int minX = Math.Max(wa.X, bounds.X) + marginPx;
            int maxX = Math.Max(minX, rightEdge - wPx - marginPx);
            int targetX = Math.Clamp(rightEdge - wPx - marginPx, minX, maxX);
            int targetY = Math.Max(wa.Y, bounds.Y) + marginPx;
            Position = new PixelPoint(targetX, targetY);
        }
        catch { }
    }

    public void MarkShown() => _shownAtUtc = DateTime.UtcNow;

    public void ApplySkin(AppUiSkin skin)
    {
        _skin = skin;
        bool isLcars = skin.IsLcars();
        var lp = LcarsPalette.ForSkin(skin);
        var lcarsFont = Application.Current?.Resources["LcarsFont"] as FontFamily;
        LcarsHeaderRule.IsVisible = isLcars;
        VeilToggleBtn.IsVisible = LinuxSettingsService.Load().LoreenVeilUnlocked;

        var tiles = new[] { WeatherTile, VitalsTile, CosmosTile, CalendarTile, OrbitTile, HydrationTile, SmokesTile, TagdosTile };

        if (isLcars)
        {
            OuterShell.Background = Brushes.Black;
            OuterShell.BorderBrush = new SolidColorBrush(lp.Primary);
            OuterShell.CornerRadius = new CornerRadius(14);
            LcarsRuleCap.Background = new SolidColorBrush(lp.Primary);
            LcarsRuleBar.Background = new SolidColorBrush(lp.Accent);
            LcarsStardateText.Text = $"SD {LcarsStardate.NowString()}";
            TitleText.Text = "DAYONE GLANCE";
            TitleText.Foreground = new SolidColorBrush(lp.Primary);
            TitleText.FontFamily = lcarsFont ?? FontFamily.Default;

            foreach (var t in tiles)
            {
                t.Background = new SolidColorBrush(lp.SurfaceElevated);
                t.BorderBrush = new SolidColorBrush(lp.Primary) { Opacity = 0.55 };
                t.CornerRadius = new CornerRadius(10, 3, 3, 10);
            }
            WeatherLabel.Foreground = new SolidColorBrush(lp.Primary);
            VitalsLabel.Foreground = new SolidColorBrush(lp.Highlight);
            HydrationLabel.Foreground = new SolidColorBrush(lp.Secondary);
            SmokesLabel.Foreground = new SolidColorBrush(lp.Accent);
            TagdosLabel.Foreground = new SolidColorBrush(lp.Primary);
            CalendarGlanceLabel.Foreground = new SolidColorBrush(lp.Accent);
            GlanceNextTimePill.Background = new SolidColorBrush(lp.Secondary);
            GlanceNextTimeText.Foreground = Brushes.Black;
            OrbitStatusText.Foreground = new SolidColorBrush(lp.Highlight);
            GlanceNowPlayingRow.Background = new SolidColorBrush(lp.Surface);
            GlanceNowPlayingRow.BorderBrush = new SolidColorBrush(lp.Primary) { Opacity = 0.65 };
            MediaSourceText.Foreground = new SolidColorBrush(lp.Accent);
            GlanceSkyScorePill.Background = new SolidColorBrush(lp.Info);
            GlanceSkyScoreText.Foreground = Brushes.Black;
            OrbitExpandBtn.Background = new SolidColorBrush(lp.Primary);
            OrbitVeilAllBtn.Background = new SolidColorBrush(lp.Primary);
            OrbitVeilAllBtn.BorderBrush = Brushes.Transparent;
            OrbitVeilAllBtn.Foreground = Brushes.Black;
            WaterBarFill.Background = new SolidColorBrush(lp.Info);
        }
        else
        {
            OuterShell.Background = new SolidColorBrush(Color.Parse("#EE081020"));
            OuterShell.BorderBrush = new SolidColorBrush(Color.Parse("#4400E5FF"));
            OuterShell.CornerRadius = new CornerRadius(22);
            TitleText.Text = "DayOne Glance";
            TitleText.Foreground = Brushes.White;
            TitleText.FontFamily = FontFamily.Default;

            foreach (var t in tiles)
            {
                t.Background = new SolidColorBrush(Color.Parse("#14FFFFFF"));
                t.BorderBrush = new SolidColorBrush(Color.Parse("#22FFFFFF"));
                t.CornerRadius = new CornerRadius(13);
            }
            WeatherLabel.Foreground = new SolidColorBrush(Color.Parse("#00E5FF"));
            VitalsLabel.Foreground = new SolidColorBrush(Color.Parse("#FF2D55"));
            HydrationLabel.Foreground = new SolidColorBrush(Color.Parse("#00E5FF"));
            SmokesLabel.Foreground = new SolidColorBrush(Color.Parse("#00FFB2"));
            TagdosLabel.Foreground = new SolidColorBrush(Color.Parse("#AF52DE"));
            CalendarGlanceLabel.Foreground = new SolidColorBrush(Color.Parse("#38BDF8"));
            GlanceNextTimePill.Background = new SolidColorBrush(Color.Parse("#2238BDF8"));
            GlanceNextTimeText.Foreground = new SolidColorBrush(Color.Parse("#7DD3FC"));
            OrbitStatusText.Foreground = new SolidColorBrush(Color.Parse("#34D399"));
            GlanceNowPlayingRow.Background = new SolidColorBrush(Color.Parse("#1600E5FF"));
            GlanceNowPlayingRow.BorderBrush = new SolidColorBrush(Color.Parse("#3300E5FF"));
            MediaSourceText.Foreground = new SolidColorBrush(Color.Parse("#7DD3FC"));
            GlanceSkyScorePill.Background = new SolidColorBrush(Color.Parse("#2238BDF8"));
            GlanceSkyScoreText.Foreground = new SolidColorBrush(Color.Parse("#38BDF8"));
            OrbitExpandBtn.Background = new SolidColorBrush(Color.Parse("#1A00E5FF"));
            OrbitVeilAllBtn.Background = new SolidColorBrush(Color.Parse("#2200E5FF"));
            OrbitVeilAllBtn.BorderBrush = new SolidColorBrush(Color.Parse("#4C00E5FF"));
            OrbitVeilAllBtn.Foreground = new SolidColorBrush(Color.Parse("#00E5FF"));
            WaterBarFill.Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
                GradientStops =
                [
                    new GradientStop(Color.Parse("#4A9EFF"), 0.0),
                    new GradientStop(Color.Parse("#00E5FF"), 1.0)
                ]
            };
        }

        BuildQuickJumpGrid();
    }

    private void ApplyAvatar(Bitmap? bmp)
    {
        var first = _auth.CurrentUserFirstName;
        AvatarInitialText.Text = string.IsNullOrWhiteSpace(first) ? "D" : first[..1].ToUpperInvariant();
        if (bmp != null)
        {
            AvatarImage.Source = bmp;
            AvatarImage.IsVisible = true;
            AvatarInitialText.IsVisible = false;
        }
        else
        {
            AvatarImage.IsVisible = false;
            AvatarInitialText.IsVisible = true;
        }
    }

    public async Task RefreshDataAsync()
    {
        MarkShown();
        VeilToggleBtn.IsVisible = LinuxSettingsService.Load().LoreenVeilUnlocked;
        ApplyAvatar(_avatar.CurrentAvatar);

        int? cloudPct = null;
        try
        {
            var wx = await _weather.GetWeatherForSavedOrDetectedAsync(forceRefresh: false);
            if (wx != null)
            {
                cloudPct = wx.Clouds;
                WeatherTempText.Text = $"{wx.Temperature:0}{wx.TempUnitSymbol}";
                WeatherCityText.Text = $"{wx.CityName}";
                var desc = (wx.Description ?? wx.Condition ?? "").ToLowerInvariant();
                var (wIcon, wHex) = desc switch
                {
                    var d when d.Contains("thunder") || d.Contains("storm") => (VectorIcons.Bolt, "#FBBF24"),
                    var d when d.Contains("rain") || d.Contains("drizzle") || d.Contains("shower") => (VectorIcons.Drop, "#38BDF8"),
                    var d when d.Contains("snow") || d.Contains("sleet") => (VectorIcons.Sparkles, "#E0F2FE"),
                    var d when d.Contains("mist") || d.Contains("fog") || d.Contains("wind") => (VectorIcons.Wind, "#94A3B8"),
                    var d when d.Contains("clear") || d.Contains("sun") => (VectorIcons.Sun, "#FDE047"),
                    _ => (VectorIcons.Cloud, "#BAE6FD")
                };
                WeatherCondIconHost.Child = VectorIcons.CreateStrokeIcon(wIcon, 20, new SolidColorBrush(Color.Parse(wHex)), 1.9);
            }
        }
        catch { }

        try
        {
            var hs = await _health.GetDailySummaryAsync(DateTime.Today, forceRefresh: false);
            if (hs != null)
            {
                var latestBpm = hs.Summary?.Cardiovascular?.IntradayHeartRate?.LastOrDefault()?.Bpm;
                var bpm = latestBpm > 0 ? latestBpm : hs.Rhr;
                HealthBpmText.Text = bpm.HasValue && bpm > 0 ? $"{bpm:0} bpm" : "-- bpm";
                HealthStepsText.Text = hs.Steps.HasValue ? $"{hs.Steps:N0}" : "--";
            }
        }
        catch { }

        try
        {
            var s = LinuxSettingsService.Load();
            var lat = s.LastLatitude ?? 44.4323;
            var lon = s.LastLongitude ?? 26.1063;
            var now = DateTime.UtcNow;
            var moon = AstronomyService.Shared.GetMoonPhase(now, lat, lon);
            var bortle = CosmosCatalogRepository.Shared.IsLoaded ? CosmosCatalogRepository.Shared.GetBortleClass(lat, lon) : 5;
            var cond = AstronomyService.Shared.EvaluateStargazingConditions(lat, lon, now, cloudCoverTotal: cloudPct, bortleClass: bortle);

            GlanceMoonCanvas.Update(moon.IlluminatedFraction, moon.IsWaxing, nightVision: false);
            CosmosMoonText.Text = moon.Description;
            CosmosSubText.Text = $"{moon.IlluminationPercent}% illuminated · Bortle {bortle}";
            GlanceSkyScoreText.Text = $"{cond.Score} {cond.Quality}";
            var sCol = cond.Score >= 80 ? "#34D399" : (cond.Score >= 60 ? "#38BDF8" : (cond.Score >= 40 ? "#FBBF24" : "#FF6B6B"));
            GlanceSkyScoreText.Foreground = new SolidColorBrush(Color.Parse(sCol));
            GlanceSkyScorePill.Background = new SolidColorBrush(Color.Parse(sCol)) { Opacity = 0.18 };
        }
        catch { }

        try
        {
            var online = _orbit.FleetDevices.Count(d => d.IsOnline);
            OrbitStatusText.Text = $"Orbit Mesh · {online} online";
            var remote = _orbit.FleetDevices.FirstOrDefault(d => !d.IsLocalDevice && d.IsOnline);
            OrbitSubText.Text = remote != null ? $"{remote.DisplayName} ({remote.State.DisplayLabel()})" : "Cross-device continuity & veil";
            UpdateOrbitVeilLabel();
            if (_orbitExpanded) RenderOrbitExpandedDevices();
            await RefreshNowPlayingStripAsync();
        }
        catch { }

        await RefreshCalendarPreviewAsync();
        await RefreshHabitsAsync();
    }

    private async Task RefreshCalendarPreviewAsync()
    {
        try
        {
            GlanceCalIconHost.Child = VectorIcons.CreateStrokeIcon(VectorIcons.Calendar, 14, new SolidColorBrush(Color.Parse("#38BDF8")), 2.0);
            var items = await _calendar.GetUpcomingAgendaItemsAsync(maxItems: 1, daysAhead: 3);
            if (items.Count == 0)
            {
                GlanceNextEventText.Text = "Clear schedule today";
                GlanceNextTimeText.Text = "Open ›";
            }
            else
            {
                var next = items[0];
                GlanceNextEventText.Text = next.Title;
                GlanceNextTimeText.Text = next.CountdownLabel;
            }
        }
        catch { }
    }

    private async Task RefreshHabitsAsync()
    {
        try
        {
            var s = LinuxSettingsService.Load();
            var waterGoal = await _habits.GetGoalAsync("water");
            var targetMl = waterGoal.TargetValue > 0
                ? (waterGoal.Unit?.Equals("L", StringComparison.OrdinalIgnoreCase) == true ? waterGoal.TargetValue * 1000 : waterGoal.TargetValue)
                : Math.Max(500, s.HabitsWaterTargetLiters * 1000);
            var waterLogs = await _habits.GetLogsAsync("water", DateTime.Today);
            double waterMl = waterLogs.Sum(l => l.Unit?.Equals("L", StringComparison.OrdinalIgnoreCase) == true ? l.Value * 1000 : l.Value);
            WaterSummaryText.Text = $"{waterMl:N0} / {targetMl:N0} ml";
            WaterBarFill.Width = Math.Max(4, Math.Clamp(waterMl / Math.Max(1, targetMl), 0, 1) * 308);

            var smokesGoal = await _habits.GetGoalAsync("smokes");
            var baseline = Math.Max(1.0, smokesGoal.TargetValue > 0 ? smokesGoal.TargetValue : s.HabitsSmokesBaseline);
            var smokeLogs = await _habits.GetLogsAsync("smokes", DateTime.Today);
            double smokes = smokeLogs.Sum(l => Math.Max(1, l.Value));
            SmokesStatusText.Text = smokes <= 0 ? "Smoke-Free Today! 🌟" : $"{smokes:0} / {baseline:0} logged today";
            var over = smokes > baseline;
            SmokesBarFill.Background = new SolidColorBrush(Color.Parse(over ? "#FF453A" : (smokes >= baseline * 0.8 ? "#FFB800" : "#00FFB2")));
            SmokesBarFill.Width = Math.Max(4, Math.Clamp(smokes / baseline, 0, 1) * 308);
        }
        catch { }
    }

    private void UpdateEntryModeButtons()
    {
        bool note = _entryMode == "note";
        ModeNoteBtn.Background = new SolidColorBrush(Color.Parse(note ? "#44AF52DE" : "#14FFFFFF"));
        ModeNoteBtn.Foreground = note ? Brushes.White : new SolidColorBrush(Color.Parse("#A8BDD3"));
        ModeTagBtn.Background = new SolidColorBrush(Color.Parse(!note ? "#44AF52DE" : "#14FFFFFF"));
        ModeTagBtn.Foreground = !note ? Brushes.White : new SolidColorBrush(Color.Parse("#A8BDD3"));
    }

    private void OnHeaderDragPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            BeginMoveDrag(e);
    }

    private void OnToggleVeilClick(object? sender, RoutedEventArgs e) => ToggleVeilRequested?.Invoke();
    private void OnOpenFullAppClick(object? sender, RoutedEventArgs e) { Hide(); OpenFullAppRequested?.Invoke("dashboard"); }
    private void OnHideClick(object? sender, RoutedEventArgs e) => Hide();
    private void OnJumpWeatherClick(object? sender, RoutedEventArgs e) { Hide(); OpenFullAppRequested?.Invoke("weather"); }
    private void OnJumpHealthClick(object? sender, RoutedEventArgs e) { Hide(); OpenFullAppRequested?.Invoke("health"); }
    private void OnJumpBreatheClick(object? sender, RoutedEventArgs e) { Hide(); OpenFullAppRequested?.Invoke("health/stress"); }
    private void OnJumpCosmosClick(object? sender, RoutedEventArgs e) { Hide(); OpenFullAppRequested?.Invoke("cosmos"); }
    private void OnJumpCalendarClick(object? sender, RoutedEventArgs e) { Hide(); OpenFullAppRequested?.Invoke("calendar"); }

    private async Task RefreshNowPlayingStripAsync()
    {
        var activeFleet = OrbitConstellationEngine.SelectActiveMediaDevice(_orbit.FleetDevices, _preferredMediaDeviceKey);
        if (activeFleet?.NowPlaying?.HasContent == true)
        {
            _activeMediaDevice = activeFleet;
            _preferredMediaDeviceKey = activeFleet.DeviceKey;
            var np = activeFleet.NowPlaying;
            MediaTitleText.Text = np.DisplayLine;
            var appPart = !string.IsNullOrWhiteSpace(np.App) ? $"{np.App} · " : "";
            var count = _orbit.FleetDevices.Count(d => d.IsOnline && d.NowPlaying?.HasContent == true);
            MediaSourceText.Text = $"{appPart}{activeFleet.DisplayName}{(count > 1 ? $" ({count} ›)" : "")}";
            MediaPlayBtn.Content = VectorIcons.CreateFillIcon(
                np.IsPlaying ? VectorIcons.Pause : VectorIcons.Play,
                9.5, new SolidColorBrush(_skin.IsLcars() ? LcarsPalette.ForSkin(_skin).Primary : Color.Parse("#00E5FF")));
            MuteBtn.IsVisible = activeFleet.Capabilities.CanVolume;
            GlanceNowPlayingRow.IsVisible = true;
            return;
        }

        // Fallback: local MPRIS2 player before Orbit presence refreshes
        var players = await _sysControl.GetActivePlayersAsync();
        var p = players.FirstOrDefault(x =>
            string.Equals(x.PlaybackStatus, "Playing", StringComparison.OrdinalIgnoreCase)
            || string.Equals(x.PlaybackStatus, "Paused", StringComparison.OrdinalIgnoreCase));
        if (p != null && (!string.IsNullOrWhiteSpace(p.Title) || !string.IsNullOrWhiteSpace(p.Identity)))
        {
            _activeMediaDevice = null;
            MediaTitleText.Text = string.IsNullOrWhiteSpace(p.Title) ? p.Identity : (string.IsNullOrWhiteSpace(p.Artist) ? p.Title : $"{p.Title} — {p.Artist}");
            MediaSourceText.Text = $"{p.Identity} · Local";
            MediaPlayBtn.Content = VectorIcons.CreateFillIcon(
                string.Equals(p.PlaybackStatus, "Playing", StringComparison.OrdinalIgnoreCase) ? VectorIcons.Pause : VectorIcons.Play,
                9.5, new SolidColorBrush(_skin.IsLcars() ? LcarsPalette.ForSkin(_skin).Primary : Color.Parse("#00E5FF")));
            MuteBtn.IsVisible = true;
            GlanceNowPlayingRow.IsVisible = true;
            return;
        }

        _activeMediaDevice = null;
        GlanceNowPlayingRow.IsVisible = false;
    }

    private async void OnCycleMediaDeviceClick(object? sender, RoutedEventArgs e)
    {
        var list = _orbit.FleetDevices.Where(d => d.IsOnline && d.NowPlaying?.HasContent == true).ToList();
        if (list.Count <= 1) return;
        int idx = list.FindIndex(d => string.Equals(d.DeviceKey, _preferredMediaDeviceKey, StringComparison.OrdinalIgnoreCase));
        _preferredMediaDeviceKey = list[(idx + 1) % list.Count].DeviceKey;
        await RefreshNowPlayingStripAsync();
    }

    private async Task DispatchGlanceMediaAsync(string op)
    {
        var target = _activeMediaDevice;
        if (target != null && !target.IsLocalDevice)
        {
            await _orbit.SendCommandAsync(target.DeviceKey, "media_toggle", new() { ["op"] = op });
        }
        else
        {
            var localOp = op switch { "previous" => "prev", "play_pause" => "playpause", _ => op };
            await _sysControl.SendMediaCommandAsync(localOp);
            _ = _orbit.NotifyLocalMediaChangedAsync();
            await RefreshNowPlayingStripAsync();
        }
    }

    private async void OnMediaPrevClick(object? sender, RoutedEventArgs e) => await RunSafeAsync(() => DispatchGlanceMediaAsync("previous"));
    private async void OnMediaPlayClick(object? sender, RoutedEventArgs e) => await RunSafeAsync(() => DispatchGlanceMediaAsync("play_pause"));
    private async void OnMediaNextClick(object? sender, RoutedEventArgs e) => await RunSafeAsync(() => DispatchGlanceMediaAsync("next"));
    private async void OnMuteClick(object? sender, RoutedEventArgs e)
    {
        await RunSafeAsync(async () =>
        {
            var target = _activeMediaDevice;
            if (target != null && !target.IsLocalDevice)
                await _orbit.SendCommandAsync(target.DeviceKey, "volume_set", new() { ["muted"] = "toggle" });
            else
                await _sysControl.ToggleMuteAsync();
        });
    }

    private void OnToggleOrbitExpandClick(object? sender, RoutedEventArgs e)
    {
        _orbitExpanded = !_orbitExpanded;
        OrbitExpandedPanel.IsVisible = _orbitExpanded;
        OrbitExpandBtn.Content = VectorIcons.CreateStrokeIcon(
            _orbitExpanded ? VectorIcons.ArrowUp : VectorIcons.ArrowDown,
            10.5, new SolidColorBrush(Color.Parse("#00E5FF")), 2.0);
        if (_orbitExpanded) RenderOrbitExpandedDevices();
    }

    private void UpdateOrbitVeilLabel()
    {
        var veiled = LinuxSettingsService.Load().IsLoreenVeilActive;
        OrbitVeilAllBtn.Content = veiled ? "Unveil All" : "Veil All";
    }

    private void RenderOrbitExpandedDevices()
    {
        OrbitDevicesListPanel.Children.Clear();
        var devs = _orbit.FleetDevices.Take(5).ToList();
        if (devs.Count == 0)
        {
            OrbitDevicesListPanel.Children.Add(new TextBlock
            {
                Text = "No Constellation peers discovered yet.",
                FontSize = 10,
                Foreground = new SolidColorBrush(Color.Parse("#80FFFFFF"))
            });
            return;
        }
        foreach (var dev in devs)
        {
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"), ColumnSpacing = 6 };
            row.Children.Add(new TextBlock
            {
                Text = dev.DisplayName,
                FontSize = 10.5,
                Foreground = dev.IsOnline ? Brushes.White : new SolidColorBrush(Color.Parse("#80FFFFFF")),
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            if (dev.BatteryPct.HasValue)
            {
                var batTb = new TextBlock
                {
                    Text = $"{dev.BatteryPct.Value}%",
                    FontSize = 10,
                    FontWeight = FontWeight.SemiBold,
                    Foreground = new SolidColorBrush(Color.Parse(dev.BatteryPct.Value <= 15 ? "#FF453A" : "#9FB3C8"))
                };
                Grid.SetColumn(batTb, 1);
                row.Children.Add(batTb);
            }
            var stTb = new TextBlock
            {
                Text = dev.IsOnline ? "Online" : "Offline",
                FontSize = 9.5,
                FontWeight = FontWeight.Bold,
                Foreground = new SolidColorBrush(Color.Parse(dev.IsOnline ? "#34D399" : "#64748B"))
            };
            Grid.SetColumn(stTb, 2);
            row.Children.Add(stTb);
            OrbitDevicesListPanel.Children.Add(row);
        }
    }

    private async void OnOrbitVeilAllClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            var nextVeil = !LinuxSettingsService.Load().IsLoreenVeilActive;
            var res = await _orbit.SendCommandAsync("all", "loreen_veil_set", new Dictionary<string, string>
            {
                ["enabled"] = nextVeil ? "true" : "false"
            });
            ToggleVeilRequested?.Invoke();
            UpdateOrbitVeilLabel();
            ShowSaved(res.Ok ? $"Broadcasted Veil={(nextVeil ? "ON" : "OFF")}" : res.Message);
        }
        catch (Exception ex) { ShowSaved($"Veil broadcast failed: {ex.Message}"); }
    }

    private async void OnOrbitDropClipboardClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            var raw = (await LinuxClipboardHelper.GetTextUtf8Async(this))?.Trim() ?? "";
            if (string.IsNullOrWhiteSpace(raw))
            {
                ShowSaved("Clipboard is empty");
                return;
            }
            bool isUrl = raw.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || raw.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
            var res = await _orbit.SendDropAsync("all", isUrl ? "link" : "clipboard_text",
                isUrl ? "Clipboard Link" : "Clipboard Text",
                isUrl ? raw : null,
                raw);
            ShowSaved(res.Ok ? "Dropped clipboard to Fleet!" : res.Message);
        }
        catch (Exception ex) { ShowSaved($"Drop failed: {ex.Message}"); }
    }

    private async void OnCoffee100Click(object? sender, RoutedEventArgs e) => await LogHabitAsync("water", 100, "ml", "{\"drink\":\"Coffee\"}");
    private async void OnWater150Click(object? sender, RoutedEventArgs e) => await LogHabitAsync("water", 150, "ml", "{\"drink\":\"Water\"}");
    private async void OnWater250Click(object? sender, RoutedEventArgs e) => await LogHabitAsync("water", 250, "ml", "{\"drink\":\"Water\"}");
    private async void OnWater500Click(object? sender, RoutedEventArgs e) => await LogHabitAsync("water", 500, "ml", "{\"drink\":\"Water\"}");
    private async void OnSmokeAddClick(object? sender, RoutedEventArgs e) => await LogHabitAsync("smokes", 1, "unit", "{\"type\":\"Cigarette\"}");
    private async void OnHeatAddClick(object? sender, RoutedEventArgs e) => await LogHabitAsync("smokes", 1, "unit", "{\"type\":\"Heated Tobacco\"}");

    private async Task LogHabitAsync(string type, double value, string unit, string metadataJson)
    {
        try
        {
            await _habits.AddLogAsync(type, value, unit, DateTime.UtcNow, metadataJson);
            LinuxLcarsSoundEngine.Play(type == "smokes" ? LcarsSoundEffect.Alert : LcarsSoundEffect.Confirm);
            await RefreshHabitsAsync();
        }
        catch (Exception ex) { ShowSaved($"Log error: {ex.Message}"); }
    }

    private async Task RunSafeAsync(Func<Task> action)
    {
        try { await action(); }
        catch (Exception ex) { ShowSaved($"Action failed: {ex.Message}"); }
    }

    private void OnModeNoteClick(object? sender, RoutedEventArgs e) { _entryMode = "note"; UpdateEntryModeButtons(); }
    private void OnModeTagClick(object? sender, RoutedEventArgs e) { _entryMode = "tagdo"; UpdateEntryModeButtons(); }
    private void OnQuickEntryKeyDown(object? sender, KeyEventArgs e) { if (e.Key == Key.Enter) { OnQuickSaveClick(sender, e); e.Handled = true; } }

    private async void OnQuickSaveClick(object? sender, RoutedEventArgs e)
    {
        var txt = QuickEntryBox.Text?.Trim();
        if (string.IsNullOrWhiteSpace(txt)) return;

        try
        {
            if (_entryMode == "note")
            {
                await _tagdos.CreateQuickNoteAsync(txt.Length > 40 ? txt[..40] : txt, txt);
                QuickEntryBox.Text = "";
                ShowSaved("Saved Quick Note to TagDoS");
            }
            else
            {
                var streams = await _tagdos.GetStreamsAsync();
                var s1 = streams.FirstOrDefault();
                if (s1 != null)
                {
                    var updated = string.IsNullOrWhiteSpace(s1.RawText) ? txt : $"{s1.RawText}\n{txt}";
                    await _tagdos.UpdateStreamRawTextAsync(s1.Id, updated);
                    QuickEntryBox.Text = "";
                    ShowSaved("Added TagDo pill to Stream 1");
                }
                else
                {
                    // Match macOS fallback: save as Quick Note instead of losing input
                    await _tagdos.CreateQuickNoteAsync(txt.Length > 40 ? txt[..40] : txt, txt);
                    QuickEntryBox.Text = "";
                    ShowSaved("No stream found — saved as Quick Note");
                }
            }
        }
        catch (Exception ex)
        {
            ShowSaved($"Save failed: {ex.Message}");
        }
    }

    private void ShowSaved(string msg)
    {
        SaveFeedbackText.Text = msg;
        SaveFeedbackText.IsVisible = true;
        _feedbackTimer ??= new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.2) };
        _feedbackTimer.Stop();
        _feedbackTimer.Tick -= OnFeedbackTick;
        _feedbackTimer.Tick += OnFeedbackTick;
        _feedbackTimer.Start();
    }

    private void OnFeedbackTick(object? sender, EventArgs e)
    {
        SaveFeedbackText.IsVisible = false;
        _feedbackTimer?.Stop();
    }

    private void OnToggleWidgetsClick(object? sender, RoutedEventArgs e) => _widgets.ToggleAnyWidget();
    private void OnExitClick(object? sender, RoutedEventArgs e) => ExitAppRequested?.Invoke();
}
