using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Daily.Linux.Controls;
using Daily.Linux.Services;
using Daily.Services;
using Daily_WinUI.Services.Cosmos;
using Microsoft.Extensions.DependencyInjection;

namespace Daily.Linux.Views;

/// <summary>
/// Frameless translucent DayOne Glance companion popover matching MacOS/Daily/Views/MenuBar/MenuBarCompanionView.swift.
/// </summary>
public partial class GlanceWindow : Window
{
    private readonly LinuxAuthService _auth;
    private readonly LinuxUserAvatarService _avatar;
    private readonly LinuxWeatherService _weather;
    private readonly LinuxHealthService _health;
    private readonly IHabitsService _habits;
    private readonly ITagdosService _tagdos;
    private readonly LinuxOrbitConstellationService _orbit;
    private readonly LinuxSystemControlService _sysControl;
    private readonly LinuxWidgetHostService _widgets;
    private string _entryMode = "note";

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
        _orbit = App.Services.GetRequiredService<LinuxOrbitConstellationService>();
        _sysControl = App.Services.GetRequiredService<LinuxSystemControlService>();
        _widgets = App.Services.GetRequiredService<LinuxWidgetHostService>();

        _avatar.AvatarChanged += bmp => Dispatcher.UIThread.Post(() => ApplyAvatar(bmp));

        MountIcons();
        BuildQuickJumpGrid();
        UpdateEntryModeButtons();
        ApplyAvatar(_avatar.CurrentAvatar);
        ApplySkin(App.Services.GetRequiredService<LinuxSkinManager>().CurrentSkin);
        PositionNearTopRight();
    }

    private void MountIcons()
    {
        var white = Brushes.White;
        VeilToggleBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Veil, 12, white, 1.9);
        MoonIconHost.Content = VectorIcons.CreateFillIcon(VectorIcons.Moon, 16, new SolidColorBrush(Color.Parse("#FDE047")));
        MediaPlayBtn.Content = VectorIcons.CreateFillIcon(VectorIcons.Play, 10, new SolidColorBrush(Color.Parse("#00E5FF")));
        MediaNextBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.SkipNext, 11, white, 1.9);
        MuteBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Volume, 11, white, 1.9);
    }

    private void BuildQuickJumpGrid()
    {
        QuickJumpGrid.Children.Clear();
        var items = new (string Label, string Route)[]
        {
            ("Home", "dashboard"), ("Habits", "habits"), ("Health", "health"), ("TagDoS", "tagdos"),
            ("Money", "finances"), ("News", "news"), ("Prism", "prism"), ("Brief", "briefing")
        };
        foreach (var (label, route) in items)
        {
            var b = new Button
            {
                Content = label,
                Margin = new Thickness(2),
                Padding = new Thickness(0, 7),
                HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
                HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Center,
                CornerRadius = new CornerRadius(10),
                Background = new SolidColorBrush(Color.Parse(route == "briefing" ? "#2400E5FF" : "#12FFFFFF")),
                BorderBrush = new SolidColorBrush(Color.Parse(route == "briefing" ? "#5500E5FF" : "#20FFFFFF")),
                BorderThickness = new Thickness(1),
                Foreground = Brushes.White,
                FontSize = 11,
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

    public void PositionNearTopRight()
    {
        try
        {
            var screen = Screens.Primary;
            if (screen == null) return;
            var wa = screen.WorkingArea;
            var scale = screen.Scaling <= 0 ? 1.0 : screen.Scaling;
            int wPx = (int)Math.Round(Width * scale);
            Position = new PixelPoint(
                Math.Max(wa.X, wa.X + wa.Width - wPx - (int)(16 * scale)),
                wa.Y + (int)(16 * scale));
        }
        catch { }
    }

    public void ApplySkin(AppUiSkin skin)
    {
        bool isLcars = skin.IsLcars();
        var lp = LcarsPalette.ForSkin(skin);
        LcarsHeaderRule.IsVisible = isLcars;
        if (isLcars)
        {
            OuterShell.Background = Brushes.Black;
            OuterShell.BorderBrush = new SolidColorBrush(lp.Primary);
            LcarsRuleCap.Background = new SolidColorBrush(lp.Primary);
            LcarsRuleBar.Background = new SolidColorBrush(lp.Accent);
            LcarsStardateText.Text = $"SD {LcarsStardate.NowString()}";
            TitleText.Text = "DAYONE GLANCE";
            TitleText.Foreground = new SolidColorBrush(lp.Primary);
        }
        else
        {
            OuterShell.Background = new SolidColorBrush(Color.Parse("#EE081020"));
            OuterShell.BorderBrush = new SolidColorBrush(Color.Parse("#4400E5FF"));
            TitleText.Text = "DayOne Glance";
            TitleText.Foreground = Brushes.White;
        }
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
        ApplyAvatar(_avatar.CurrentAvatar);

        // Weather
        try
        {
            var wx = await _weather.GetWeatherForSavedOrDetectedAsync(forceRefresh: false);
            if (wx != null)
            {
                WeatherTempText.Text = $"{wx.Temperature:0}{wx.TempUnitSymbol}";
                WeatherCityText.Text = $"{wx.CityName} · {wx.Condition}";
            }
        }
        catch { }

        // Health
        try
        {
            var hs = await _health.GetDailySummaryAsync(DateTime.Today, forceRefresh: false);
            if (hs != null)
            {
                HealthBpmText.Text = hs.Rhr.HasValue && hs.Rhr > 0 ? $"{hs.Rhr:0} bpm" : "-- bpm";
                HealthStepsText.Text = hs.Steps.HasValue ? $"{hs.Steps:N0} steps" : "-- steps";
            }
        }
        catch { }

        // Cosmos Moon
        try
        {
            var s = LinuxSettingsService.Load();
            var moon = AstronomyService.Shared.GetMoonPhase(DateTime.UtcNow, s.LastLatitude ?? 44.4323, s.LastLongitude ?? 26.1063);
            CosmosMoonText.Text = moon.Description;
            CosmosIllumText.Text = $"{moon.IlluminationPercent}%";
        }
        catch { }

        // Orbit & Media
        try
        {
            var online = _orbit.FleetDevices.Count(d => d.IsOnline);
            OrbitStatusText.Text = $"Orbit Mesh · {online} online";
            var players = await _sysControl.GetActivePlayersAsync();
            var p = players.FirstOrDefault();
            MediaTitleText.Text = p != null ? (string.IsNullOrWhiteSpace(p.Title) ? p.Identity : p.Title) : "No MPRIS2 player";
        }
        catch { }

        // Habits
        await RefreshHabitsAsync();
    }

    private async Task RefreshHabitsAsync()
    {
        try
        {
            var target = Math.Max(0.5, LinuxSettingsService.Load().HabitsWaterTargetLiters);
            var water = await _habits.GetDailyProgressAsync("water", DateTime.Today);
            if (water > 20) water /= 1000.0;
            WaterSummaryText.Text = $"{water:0.00} / {target:0.0} L";
            WaterBarFill.Width = Math.Max(4, Math.Clamp(water / target, 0, 1) * 308);

            var smokes = await _habits.GetDailyProgressAsync("smokes", DateTime.Today);
            SmokesStatusText.Text = smokes <= 0 ? "Smoke-Free Today! 🌟" : $"{smokes:0} logged today";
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
    private void OnJumpCosmosClick(object? sender, RoutedEventArgs e) { Hide(); OpenFullAppRequested?.Invoke("cosmos"); }

    private async void OnMediaPlayClick(object? sender, RoutedEventArgs e) => await _sysControl.SendMediaCommandAsync("playpause");
    private async void OnMediaNextClick(object? sender, RoutedEventArgs e) => await _sysControl.SendMediaCommandAsync("next");
    private async void OnMuteClick(object? sender, RoutedEventArgs e) => await _sysControl.ToggleMuteAsync();

    private async void OnWater150Click(object? sender, RoutedEventArgs e) { await _habits.AddLogAsync("water", 150, "ml", DateTime.Now); await RefreshHabitsAsync(); }
    private async void OnWater250Click(object? sender, RoutedEventArgs e) { await _habits.AddLogAsync("water", 250, "ml", DateTime.Now); await RefreshHabitsAsync(); }
    private async void OnWater500Click(object? sender, RoutedEventArgs e) { await _habits.AddLogAsync("water", 500, "ml", DateTime.Now); await RefreshHabitsAsync(); }
    private async void OnSmokeAddClick(object? sender, RoutedEventArgs e) { await _habits.AddLogAsync("smokes", 1, "cig", DateTime.Now); await RefreshHabitsAsync(); }

    private void OnModeNoteClick(object? sender, RoutedEventArgs e) { _entryMode = "note"; UpdateEntryModeButtons(); }
    private void OnModeTagClick(object? sender, RoutedEventArgs e) { _entryMode = "tagdo"; UpdateEntryModeButtons(); }
    private void OnQuickEntryKeyDown(object? sender, KeyEventArgs e) { if (e.Key == Key.Enter) { OnQuickSaveClick(sender, e); e.Handled = true; } }

    private async void OnQuickSaveClick(object? sender, RoutedEventArgs e)
    {
        var txt = QuickEntryBox.Text?.Trim();
        if (string.IsNullOrWhiteSpace(txt)) return;
        QuickEntryBox.Text = "";
        if (_entryMode == "note")
        {
            await _tagdos.CreateQuickNoteAsync(txt.Length > 40 ? txt[..40] : txt, txt);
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
                ShowSaved("Added TagDo pill to Stream 1");
            }
        }
    }

    private void ShowSaved(string msg)
    {
        SaveFeedbackText.Text = msg;
        SaveFeedbackText.IsVisible = true;
        var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.2) };
        t.Tick += (_, _) => { SaveFeedbackText.IsVisible = false; t.Stop(); };
        t.Start();
    }

    private void OnToggleWidgetsClick(object? sender, RoutedEventArgs e) => _widgets.ToggleAnyWidget();
    private void OnExitClick(object? sender, RoutedEventArgs e) => ExitAppRequested?.Invoke();
}
