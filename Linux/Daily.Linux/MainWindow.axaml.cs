using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Daily.Linux.Services;
using Daily.Services;
using Daily.Services.Auth;
using Microsoft.Extensions.DependencyInjection;

namespace Daily.Linux;

public partial class MainWindow : Window
{
    private readonly LinuxSkinManager _skinManager;
    private readonly LinuxAuthService _authService;
    private readonly IDatabaseService _dbService;
    private readonly ISyncService _syncService;
    private readonly IHabitsService _habitsService;
    private readonly ISupabaseSessionGuardian _sessionGuardian;

    private string _activePage = "dashboard";
    private string _navStyle = "FloatingCapsule";
    private double _lastFps;
    private double _lastFrameMs;
    private NativeWebView? _webView;
    private string _webViewStatus = "Idle (not mounted)";
    private DispatcherTimer? _stardateTimer;
    private DispatcherTimer? _periodicSyncTimer;
    private bool _coreInitialized;

    public MainWindow()
    {
        InitializeComponent();

        _skinManager = App.Services.GetRequiredService<LinuxSkinManager>();
        _authService = App.Services.GetRequiredService<LinuxAuthService>();
        _dbService = App.Services.GetRequiredService<IDatabaseService>();
        _syncService = App.Services.GetRequiredService<ISyncService>();
        _habitsService = App.Services.GetRequiredService<IHabitsService>();
        _sessionGuardian = App.Services.GetRequiredService<ISupabaseSessionGuardian>();

        _skinManager.SkinChanged += skin => Dispatcher.UIThread.Post(() => ApplySkin(skin));

        _habitsService.OnHabitsUpdated += () => Dispatcher.UIThread.Post(() => _ = RefreshHabitsUiAsync());

        _authService.AddStateChangedListener((sender, state) =>
        {
            Dispatcher.UIThread.Post(() =>
            {
                SettingsPanel.RefreshAccountSummary();
                UpdateSyncBadge();
                if (state == Supabase.Gotrue.Constants.AuthState.SignedIn)
                {
                    _ = InitializeAuthenticatedSyncAsync();
                }
            });
        });

        LoginOverlay.Authenticated += () =>
        {
            SettingsPanel.RefreshAccountSummary();
            NavigateTo("dashboard");
            _ = InitializeAuthenticatedSyncAsync();
        };
        LoginOverlay.ContinueOfflineRequested += () => NavigateTo("dashboard");

        SettingsPanel.OpenLoginRequested += () => NavigateTo("login");
        SettingsPanel.SyncNowRequested += TriggerManualSync;
        SettingsPanel.SignedOut += () =>
        {
            UpdateSyncBadge();
            UpdateGreeting();
        };
        SettingsPanel.NavStyleChanged += ApplyNavStyle;
        SettingsPanel.LoreenStateChanged += () =>
        {
            TagdosPanel.ApplyLoreenVeil();
            SetFooter("Loreen Veil settings updated.");
        };

        WeatherPanel.WeatherUpdated += w => Dispatcher.UIThread.Post(() =>
        {
            DashWeatherTileText.Text = $"{w.CityName}: {w.Temperature:0}{w.TempUnitSymbol} · {w.Condition}";
        });

        CosmosCanvas.FrameMetricsUpdated += metrics =>
        {
            _lastFps = metrics.Fps;
            _lastFrameMs = metrics.FrameMs;
            Dispatcher.UIThread.Post(() =>
            {
                CosmosMetricsText.Text = $"{metrics.Fps:0.0} FPS · {metrics.FrameMs:0.00} ms/frame · {metrics.StarCount:N0} stars (drag to pan)";
            });
        };

        if (Application.Current is App app)
        {
            app.PowerPauseChanged += paused => Dispatcher.UIThread.Post(() =>
            {
                if (paused) _sessionGuardian.StopBackgroundGuardian();
                else if (_authService.IsAuthenticated) _sessionGuardian.StartBackgroundGuardian();

                UpdateSyncBadge();
                SetFooter(paused ? "System locked/sleeping — sync paused (0 egress)." : "System resumed — sync active.");
            });
        }

        var settings = LinuxSettingsService.Load();
        _navStyle = settings.NavStyle;
        ApplyNavStyle(_navStyle);
        ApplySkin(_skinManager.CurrentSkin);

        KeyDown += OnGlobalKeyDown;
        Resized += (_, _) => UpdateScalingFooter();
        ScalingChanged += (_, _) => UpdateScalingFooter();
        Closing += OnWindowClosing;
        Opened += async (_, _) => await OnWindowOpenedAsync();
    }

    private async Task OnWindowOpenedAsync()
    {
        UpdateScalingFooter();
        StartTimers();

        try
        {
            await _dbService.InitializeAsync();
            SetFooter($"SQLite WAL ready: {LinuxStoragePaths.DatabasePath}");
        }
        catch (Exception ex)
        {
            SetFooter($"SQLite init error: {ex.Message}");
        }

        // Hydrate persisted Supabase session (zero-prompt)
        try
        {
            var hydrated = await _sessionGuardian.HydrateOrRefreshOnStartupAsync();
            if (hydrated && _authService.IsAuthenticated)
            {
                _sessionGuardian.StartBackgroundGuardian();
                SetFooter($"Restored session for {_authService.CurrentUserEmail}");
            }
            else if (_authService.IsAuthenticated)
            {
                SetFooter("Offline with cached session.");
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[MainWindow] Session restore warning: {ex.Message}");
        }

        UpdateGreeting();
        UpdateSyncBadge();
        SettingsPanel.RefreshAccountSummary();
        _ = RefreshSystemCardAsync();

        if (_authService.IsAuthenticated)
        {
            NavigateTo("dashboard");
            await InitializeAuthenticatedSyncAsync();
        }
        else
        {
            // Keep Dashboard fast & accessible or show LoginOverlay cleanly
            NavigateTo("login");
        }
    }

    private async Task InitializeAuthenticatedSyncAsync()
    {
        if (_coreInitialized)
        {
            TriggerManualSync();
            return;
        }
        _coreInitialized = true;

        try
        {
            await _habitsService.InitializeAsync(forceRecreateRealtime: false);
            await RefreshHabitsUiAsync();
            TriggerManualSync();
        }
        catch (Exception ex)
        {
            SetFooter($"Sync init warning: {ex.Message}");
        }
    }

    private void StartTimers()
    {
        _stardateTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        _stardateTimer.Tick += (_, _) =>
        {
            if (LcarsStrip.IsVisible)
                LcarsStardateText.Text = $"STARDATE {LcarsStardate.NowString()}";
        };
        _stardateTimer.Start();

        // 15-minute fallback sync cadence (matches Daily pillar 3 anti-egress policy; pauses on sleep/lock!)
        _periodicSyncTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(15) };
        _periodicSyncTimer.Tick += (_, _) =>
        {
            if (!App.IsPausedForPower && _authService.IsAuthenticated)
                TriggerManualSync();
        };
        _periodicSyncTimer.Start();
    }

    private void OnWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        if (App.IsExiting) return;
        if (LinuxSettingsService.Load().CloseToTray)
        {
            e.Cancel = true;
            Hide();
        }
    }

    public void ApplySkin(AppUiSkin skin)
    {
        CosmosCanvas.Skin = skin;
        LoginOverlay.ApplySkin(skin);
        SettingsPanel.ApplySkin(skin);
        HealthPanel.ApplySkin(skin);
        TagdosPanel.ApplySkin(skin);
        FinancesPanel.ApplySkin(skin);
        WeatherPanel.ApplySkin(skin);

        try
        {
            var settings = LinuxSettingsService.Load();
            var iconSkin = settings.SyncAppIconWithSkin ? skin : AppUiSkin.LiquidGlass;
            var iconUri = LinuxSkinManager.GetOrbitIconUri(iconSkin);
            using var s1 = AssetLoader.Open(new Uri(iconUri));
            HeaderOrbitIcon.Source = new Bitmap(s1);
            using var s2 = AssetLoader.Open(new Uri(iconUri));
            Icon = new WindowIcon(s2);
        }
        catch { }

        if (Application.Current is App app)
            app.UpdateTrayIconForSkin(skin);

        var cards = new[] { DashHabitsCard, DashSystemCard, HabitsControlCard, PlaceholderCard };
        var lcarsFont = Application.Current?.Resources["LcarsFont"] as FontFamily;

        if (!skin.IsLcars())
        {
            Background = new SolidColorBrush(Color.Parse("#0B1120"));
            LcarsStrip.IsVisible = false;
            HeaderTitleText.FontFamily = FontFamily.Default;
            HeaderTitleText.Text = "DayOne Daily";
            HeaderSubtitleText.Foreground = new SolidColorBrush(Color.Parse("#9FB3C8"));
            FloatingCapsule.Background = new SolidColorBrush(Color.Parse("#CC0F172A"));
            FloatingCapsule.BorderBrush = new SolidColorBrush(Color.Parse("#40FFFFFF"));
            FloatingCapsule.CornerRadius = new CornerRadius(26);

            foreach (var c in cards)
            {
                c.Classes.Remove("lcarsCard");
                if (!c.Classes.Contains("glassCard")) c.Classes.Add("glassCard");
                c.BorderBrush = new SolidColorBrush(Color.Parse("#32FFFFFF"));
            }
        }
        else
        {
            var p = LcarsPalette.ForSkin(skin);
            Background = new SolidColorBrush(Colors.Black);
            LcarsStrip.IsVisible = true;
            LcarsElbow.Background = new SolidColorBrush(p.Primary);
            LcarsRule.Background = new SolidColorBrush(p.Accent);
            LcarsStatusCap.Background = new SolidColorBrush(p.Highlight);
            LcarsBadgeText.Text = skin == AppUiSkin.LcarsClassic ? "DAYONE // LCARS TNG" : "DAYONE // LCARS PICARD";
            LcarsStardateText.Foreground = new SolidColorBrush(p.Highlight);
            LcarsStardateText.Text = $"STARDATE {LcarsStardate.NowString()}";

            if (lcarsFont != null) HeaderTitleText.FontFamily = lcarsFont;
            HeaderTitleText.Text = skin == AppUiSkin.LcarsClassic ? "COMMAND DECK // LINUX" : "OPERATIONS CONSOLE // LINUX";
            HeaderSubtitleText.Foreground = new SolidColorBrush(p.Primary);
            FloatingCapsule.Background = new SolidColorBrush(Colors.Black);
            FloatingCapsule.BorderBrush = new SolidColorBrush(p.Primary);
            FloatingCapsule.CornerRadius = new CornerRadius(6, 22, 22, 6);

            foreach (var c in cards)
            {
                c.Classes.Remove("glassCard");
                if (!c.Classes.Contains("lcarsCard")) c.Classes.Add("lcarsCard");
                c.BorderBrush = new SolidColorBrush(p.Primary);
            }
        }

        UpdateSyncBadge();
        UpdateGreeting();
    }

    private void ApplyNavStyle(string navStyle)
    {
        _navStyle = string.Equals(navStyle, "Sidebar", StringComparison.OrdinalIgnoreCase)
            ? "Sidebar"
            : "FloatingCapsule";

        var showSidebar = _navStyle == "Sidebar";
        NavSidebar.IsVisible = showSidebar;
        FloatingCapsule.IsVisible = !showSidebar && _activePage != "login";
    }

    private void OnToggleSidebarClick(object? sender, RoutedEventArgs e)
    {
        var next = NavSidebar.IsVisible ? "FloatingCapsule" : "Sidebar";
        LinuxSettingsService.Update(s => s.NavStyle = next);
        LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Tab);
        ApplyNavStyle(next);
    }

    public void NavigateTo(string page)
    {
        _activePage = page.ToLowerInvariant();
        LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Tab);

        LoginOverlay.IsVisible = _activePage == "login";
        DashboardPage.IsVisible = _activePage == "dashboard";
        HabitsPage.IsVisible = _activePage == "habits";
        HealthPanel.IsVisible = _activePage == "health";
        TagdosPanel.IsVisible = _activePage == "tagdos";
        FinancesPanel.IsVisible = _activePage == "finances";
        WeatherPanel.IsVisible = _activePage == "weather";
        CosmosPage.IsVisible = _activePage == "cosmos";
        PrismPage.IsVisible = _activePage == "prism";
        SettingsPanel.IsVisible = _activePage == "settings";

        var isPlaceholder = _activePage is "calendar" or "news" or "poesis";
        PlaceholderPage.IsVisible = isPlaceholder;

        FloatingCapsule.IsVisible = _navStyle == "FloatingCapsule" && _activePage != "login";

        if (isPlaceholder)
        {
            var (title, desc) = _activePage switch
            {
                "calendar" => ("📅 Calendar", "Phase 3 — Custom Avalonia Month/Week/Day/Agenda view + optional Evolution Data Server / CalDAV sync."),
                "news" => ("📰 News & Media Intelligence", "Phase 3 — Reused RssFeedService, StoryClusterEngine, Medium/Substack via persistent WebKitGTK."),
                "poesis" => ("✒️ Poesis (Personal Log // Folio)", "Phase 3 — Reused PoesisService + literary themes + Loreen Veil + optional whisper.cpp offline RO/EN dictation."),
                _ => ("DayOne Hub", "Coming soon.")
            };
            PlaceholderTitleText.Text = title;
            PlaceholderBodyText.Text = desc;
        }

        if (_activePage is "dashboard" or "habits")
            _ = RefreshHabitsUiAsync();

        if (_activePage == "health")
            _ = HealthPanel.LoadDateAsync(forceRefresh: false);

        if (_activePage == "tagdos")
            _ = TagdosPanel.LoadAsync();

        if (_activePage == "finances")
            _ = FinancesPanel.EnsureLoadedAsync();

        if (_activePage == "weather")
            _ = WeatherPanel.EnsureLoadedAsync();

        if (_activePage == "settings")
        {
            SettingsPanel.RefreshAccountSummary();
            SettingsPanel.LoadSettingsIntoControls();
        }
    }

    public void HandleDeepLink(string rawUri)
    {
        if (!Uri.TryCreate(rawUri, UriKind.Absolute, out var uri)) return;
        var target = (uri.Host + uri.AbsolutePath).Trim('/').ToLowerInvariant();
        if (target.Contains("cosmos")) NavigateTo("cosmos");
        else if (target.Contains("prism")) NavigateTo("prism");
        else if (target.Contains("poesis")) NavigateTo("poesis");
        else if (target.Contains("habits")) NavigateTo("habits");
        else if (target.Contains("health")) NavigateTo("health");
        else if (target.Contains("tagdos")) NavigateTo("tagdos");
        else if (target.Contains("finances")) NavigateTo("finances");
        else if (target.Contains("weather")) NavigateTo("weather");
        else if (target.Contains("settings")) NavigateTo("settings");
        else NavigateTo("dashboard");
    }

    public void TriggerManualSync()
    {
        if (!_authService.IsAuthenticated)
        {
            SetFooter("Offline mode — sign in via Settings to sync with Supabase.");
            return;
        }

        if (App.IsPausedForPower)
        {
            SetFooter("Sync skipped — system is sleeping/locked.");
            return;
        }

        SyncBadgeText.Text = "Syncing...";
        LcarsStatusCapText.Text = "SYNC";
        _ = Task.Run(async () =>
        {
            try
            {
                await _syncService.SyncAsync(SyncScope.Habits | SyncScope.Preferences | SyncScope.Finances | SyncScope.Tagdos);
                Dispatcher.UIThread.Post(() =>
                {
                    UpdateSyncBadge();
                    SetFooter($"Synced with Supabase at {DateTime.Now:HH:mm:ss}");
                    _ = RefreshHabitsUiAsync();
                    if (_activePage == "health") _ = HealthPanel.LoadDateAsync(true);
                    if (_activePage == "tagdos") _ = TagdosPanel.LoadAsync();
                });
            }
            catch (Exception ex)
            {
                Dispatcher.UIThread.Post(() =>
                {
                    UpdateSyncBadge();
                    SetFooter($"Sync error: {ex.Message}");
                });
            }
        });
    }

    public void ToggleLoreenVeil()
    {
        var updated = LinuxSettingsService.Update(s =>
        {
            if (!s.LoreenVeilUnlocked) s.LoreenVeilUnlocked = true;
            s.LoreenVeilEnabled = !s.LoreenVeilEnabled;
        });
        SettingsPanel.LoadSettingsIntoControls();
        TagdosPanel.ApplyLoreenVeil();
        LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Scan);
        SetFooter(updated.IsLoreenVeilActive ? "Loreen Veil ENABLED" : "Loreen Veil DISABLED");
    }

    private void UpdateGreeting()
    {
        var hour = DateTime.Now.Hour;
        var salutation = hour < 12 ? "Good morning" : (hour < 18 ? "Good afternoon" : "Good evening");
        var first = _authService.CurrentUserFirstName;
        GreetingText.Text = string.IsNullOrWhiteSpace(first) ? salutation : $"{salutation}, {first}";
        HeaderSubtitleText.Text = _authService.IsAuthenticated
            ? $"{_authService.CurrentUserEmail} · {_skinManager.CurrentSkin.DisplayName()}"
            : $"Offline mode · {_skinManager.CurrentSkin.DisplayName()}";
    }

    private void UpdateSyncBadge()
    {
        if (App.IsPausedForPower)
        {
            SyncBadgeText.Text = "Paused (Sleep)";
            LcarsStatusCapText.Text = "SLEEP";
        }
        else if (_authService.IsAuthenticated)
        {
            SyncBadgeText.Text = "Online";
            LcarsStatusCapText.Text = "ONLINE";
        }
        else
        {
            SyncBadgeText.Text = "Offline";
            LcarsStatusCapText.Text = "OFFLINE";
        }
    }

    private void UpdateScalingFooter()
    {
        var s = RenderScaling;
        var px = new PixelSize((int)Math.Round(Bounds.Width * s), (int)Math.Round(Bounds.Height * s));
        FooterScalingText.Text = $"{s:0.00}x · {px.Width}×{px.Height}px · {SpikeLaunchContext.BackendMode}";
    }

    private async Task RefreshSystemCardAsync()
    {
        var snap = await LinuxDiagnosticsService.CaptureAsync();
        DashSystemText.Text =
            $"{snap.OsPrettyName} ({snap.Architecture})\n" +
            $"Battery: {snap.BatterySummary}\n" +
            $"Audio: {snap.AudioVolumeSummary}\n" +
            $"WebKitGTK 4.1={(snap.HasWebKit41 ? "YES" : "NO")} · WPE={(snap.HasWpeWebKit ? "YES" : "NO")}";

        if (SpikeLaunchContext.UseWayland && !snap.HasWpeWebKit && OperatingSystem.IsLinux())
            WebHintText.Text = "Native Wayland (--wayland) needs WPE WebKit. Launch via ./run.sh (X11/XWayland) to use preinstalled WebKitGTK.";
    }

    private async Task RefreshHabitsUiAsync()
    {
        try
        {
            var today = DateTime.Today;
            var waterGoal = await _habitsService.GetGoalAsync("water");
            var waterTotal = await _habitsService.GetDailyProgressAsync("water", today);
            var smokeLogs = await _habitsService.GetLogsAsync("smokes", today);
            var waterLogs = await _habitsService.GetLogsAsync("water", today);

            var targetMl = waterGoal.TargetValue > 0
                ? (waterGoal.Unit?.Equals("L", StringComparison.OrdinalIgnoreCase) == true ? waterGoal.TargetValue * 1000 : waterGoal.TargetValue)
                : LinuxSettingsService.Load().HabitsWaterTargetLiters * 1000;

            var waterDisplayMl = waterGoal.Unit?.Equals("L", StringComparison.OrdinalIgnoreCase) == true
                ? waterTotal * 1000
                : waterTotal;

            DashWaterValueText.Text = $"{waterDisplayMl:0} ml";
            DashWaterGoalText.Text = $"Target: {targetMl:N0} ml";
            DashSmokesValueText.Text = $"{smokeLogs.Count}";
            DashSmokesHintText.Text = smokeLogs.Count == 0 ? "Smoke-Free Today! 🌟" : $"{smokeLogs.Count} logged today";

            HabitsSummaryText.Text =
                $"Today ({today:yyyy-MM-dd}): Water = {waterDisplayMl:0} ml / {targetMl:N0} ml ({waterLogs.Count} entries) · Smokes = {smokeLogs.Count} entries";

            var lines = waterLogs.Concat(smokeLogs)
                .OrderByDescending(l => l.LoggedAt)
                .Take(16)
                .Select(l => $"{l.LoggedAt.ToLocalTime():HH:mm}  {l.HabitType,-7}  {l.Value} {l.Unit}")
                .ToList();
            HabitsLogsListText.Text = lines.Count == 0
                ? "No habit entries logged today yet."
                : string.Join("\n", lines);
        }
        catch (Exception ex)
        {
            HabitsSummaryText.Text = $"Habits read warning: {ex.Message}";
        }
    }

    private async Task AddHabitAsync(string type, double value, string unit)
    {
        try
        {
            await _habitsService.AddLogAsync(type, value, unit, DateTime.UtcNow);
            LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Confirm);
            await RefreshHabitsUiAsync();
            SetFooter($"Logged {value} {unit} ({type}) to local SQLite" + (_authService.IsAuthenticated ? " + queued Supabase push." : " (offline)."));
        }
        catch (Exception ex)
        {
            SetFooter($"Habit log error: {ex.Message}");
        }
    }

    private void OnGlobalKeyDown(object? sender, KeyEventArgs e)
    {
        var ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        var shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        if (!ctrl) return;

        switch (e.Key)
        {
            case Key.D1: NavigateTo("dashboard"); e.Handled = true; break;
            case Key.D2: NavigateTo("habits"); e.Handled = true; break;
            case Key.D3: NavigateTo("health"); e.Handled = true; break;
            case Key.D4: NavigateTo("calendar"); e.Handled = true; break;
            case Key.D5: NavigateTo("weather"); e.Handled = true; break;
            case Key.D6: NavigateTo("finances"); e.Handled = true; break;
            case Key.D7: NavigateTo("news"); e.Handled = true; break;
            case Key.D8: NavigateTo("tagdos"); e.Handled = true; break;
            case Key.D9: NavigateTo("cosmos"); e.Handled = true; break;
            case Key.D0: NavigateTo("prism"); e.Handled = true; break;
            case Key.L when shift: NavigateTo("poesis"); e.Handled = true; break;
            case Key.V when shift: ToggleLoreenVeil(); e.Handled = true; break;
            case Key.OemComma: NavigateTo("settings"); e.Handled = true; break;
            case Key.R: TriggerManualSync(); e.Handled = true; break;
            case Key.Q: (Application.Current as App)?.RequestExplicitExit(); e.Handled = true; break;
        }
    }

    private void SetFooter(string text) => FooterStatusText.Text = text;

    // Navigation buttons
    private void OnNavDashboardClick(object? sender, RoutedEventArgs e) => NavigateTo("dashboard");
    private void OnNavHabitsClick(object? sender, RoutedEventArgs e) => NavigateTo("habits");
    private void OnNavHealthClick(object? sender, RoutedEventArgs e) => NavigateTo("health");
    private void OnNavCalendarClick(object? sender, RoutedEventArgs e) => NavigateTo("calendar");
    private void OnNavWeatherClick(object? sender, RoutedEventArgs e) => NavigateTo("weather");
    private void OnNavFinancesClick(object? sender, RoutedEventArgs e) => NavigateTo("finances");
    private void OnNavNewsClick(object? sender, RoutedEventArgs e) => NavigateTo("news");
    private void OnNavTagdosClick(object? sender, RoutedEventArgs e) => NavigateTo("tagdos");
    private void OnNavCosmosClick(object? sender, RoutedEventArgs e) => NavigateTo("cosmos");
    private void OnNavPrismClick(object? sender, RoutedEventArgs e) => NavigateTo("prism");
    private void OnNavPoesisClick(object? sender, RoutedEventArgs e) => NavigateTo("poesis");
    private void OnOpenSettingsClick(object? sender, RoutedEventArgs e) => NavigateTo("settings");

    private async void OnOpenDiagnosticsClick(object? sender, RoutedEventArgs e)
    {
        NavigateTo("settings");
        await SettingsPanel.RefreshDiagnosticsAsync(_lastFps, _lastFrameMs, _webViewStatus);
    }

    // Header quick actions
    private void OnQuickVeilClick(object? sender, RoutedEventArgs e) => ToggleLoreenVeil();
    private void OnQuickSyncClick(object? sender, RoutedEventArgs e) => TriggerManualSync();
    private async void OnRefreshSystemCardClick(object? sender, RoutedEventArgs e) => await RefreshSystemCardAsync();

    private async void OnQuickNotifyClick(object? sender, RoutedEventArgs e)
    {
        var dbus = App.Services.GetRequiredService<LinuxDBusService>();
        var (ok, detail) = await dbus.SendNotificationAsync("DayOne Daily", "Persistent D-Bus notification check OK!");
        SetFooter(ok ? $"OK: {detail}" : $"FAIL: {detail}");
    }

    // Habits quick actions
    private async void OnAddWater250Click(object? sender, RoutedEventArgs e) => await AddHabitAsync("water", 250, "ml");
    private async void OnAddWater500Click(object? sender, RoutedEventArgs e) => await AddHabitAsync("water", 500, "ml");
    private async void OnAddSmoke1Click(object? sender, RoutedEventArgs e) => await AddHabitAsync("smokes", 1, "unit");
    private async void OnRefreshHabitsClick(object? sender, RoutedEventArgs e) => await RefreshHabitsUiAsync();

    // Cosmos controls
    private void OnCosmosToggleClick(object? sender, RoutedEventArgs e)
    {
        CosmosCanvas.IsPlaying = !CosmosCanvas.IsPlaying;
        CosmosToggleBtn.Content = CosmosCanvas.IsPlaying ? "Pause" : "Play";
    }
    private void OnCosmosStars800Click(object? sender, RoutedEventArgs e) => CosmosCanvas.StarCount = 800;
    private void OnCosmosStars1500Click(object? sender, RoutedEventArgs e) => CosmosCanvas.StarCount = 1500;
    private void OnCosmosStars3000Click(object? sender, RoutedEventArgs e) => CosmosCanvas.StarCount = 3000;

    // Lazy Prism WebKitGTK controls
    private void OnMountWebViewClick(object? sender, RoutedEventArgs e)
    {
        if (_webView != null) { NavigateWebView(WebUrlBox.Text); return; }
        try
        {
            _webView = new NativeWebView();
            _webView.NavigationCompleted += (_, args) =>
            {
                Dispatcher.UIThread.Post(() =>
                {
                    _webViewStatus = args.IsSuccess ? $"Loaded OK ({WebUrlBox.Text})" : $"Navigation error ({WebUrlBox.Text})";
                    WebStatusText.Text = _webViewStatus;
                });
            };
            WebHostBorder.Child = _webView;
            _webViewStatus = "Mounted NativeWebView";
            WebStatusText.Text = _webViewStatus;
            NavigateWebView(WebUrlBox.Text);
        }
        catch (Exception ex)
        {
            _webView = null;
            _webViewStatus = $"Mount FAILED: {ex.GetType().Name}: {ex.Message}";
            WebStatusText.Text = _webViewStatus;
            WebHintText.Text = $"{_webViewStatus}\nTry ./run.sh (X11/XWayland) or install libwebkit2gtk-4.1-0.";
            WebHostBorder.Child = WebPlaceholder;
        }
    }

    private void OnUnmountWebViewClick(object? sender, RoutedEventArgs e)
    {
        if (_webView == null) return;
        WebHostBorder.Child = WebPlaceholder;
        _webView = null;
        _webViewStatus = "Unmounted cleanly";
        WebStatusText.Text = _webViewStatus;
    }

    private void NavigateWebView(string? urlText)
    {
        if (_webView == null || string.IsNullOrWhiteSpace(urlText)) return;
        var raw = urlText.Trim();
        if (!raw.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            && !raw.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            raw = "https://" + raw;
        if (Uri.TryCreate(raw, UriKind.Absolute, out var uri))
        {
            WebUrlBox.Text = uri.ToString();
            _webView.Source = uri;
            WebStatusText.Text = $"Loading {uri}...";
        }
    }

    private void OnWebGoClick(object? sender, RoutedEventArgs e) => NavigateWebView(WebUrlBox.Text);
    private void OnWebUrlKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            if (_webView == null) OnMountWebViewClick(sender, e);
            else NavigateWebView(WebUrlBox.Text);
        }
    }
    private void OnWebBackClick(object? sender, RoutedEventArgs e) { if (_webView?.CanGoBack == true) _webView.GoBack(); }
    private void OnWebForwardClick(object? sender, RoutedEventArgs e) { if (_webView?.CanGoForward == true) _webView.GoForward(); }
    private void OnWebReloadClick(object? sender, RoutedEventArgs e) => _webView?.Refresh();
    private void OnPresetExampleClick(object? sender, RoutedEventArgs e) { WebUrlBox.Text = "https://example.com"; OnMountWebViewClick(sender, e); }
    private void OnPresetMediumClick(object? sender, RoutedEventArgs e) { WebUrlBox.Text = "https://medium.com"; OnMountWebViewClick(sender, e); }
    private void OnPresetSubstackClick(object? sender, RoutedEventArgs e) { WebUrlBox.Text = "https://substack.com"; OnMountWebViewClick(sender, e); }
    private void OnPresetWebGlClick(object? sender, RoutedEventArgs e) { WebUrlBox.Text = "https://get.webgl.org/"; OnMountWebViewClick(sender, e); }
}
