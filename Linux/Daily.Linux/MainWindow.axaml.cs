using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Daily.Linux.Controls;
using Daily.Linux.Services;
using Daily.Services;
using Daily.Services.Auth;
using Microsoft.Extensions.DependencyInjection;

namespace Daily.Linux;

public partial class MainWindow : Window
{
    private sealed record NavDef(string Id, string Label, string IconPath, string Shortcut, bool IsPrimary);

    private static readonly NavDef[] AllNavItems =
    [
        new("dashboard", "Dashboard", VectorIcons.Dashboard, "^1", true),
        new("finances", "Money", VectorIcons.Finances, "^2", true),
        new("tagdos", "TagDoS", VectorIcons.Tagdos, "^3", true),
        new("poesis", "Poesis", VectorIcons.Poesis, "^⇧L", false),
        new("health", "Health", VectorIcons.Health, "^4", true),
        new("habits", "Habits", VectorIcons.Habits, "^5", true),
        new("calendar", "Calendar", VectorIcons.Calendar, "^6", false),
        new("weather", "Weather", VectorIcons.Weather, "^7", false),
        new("news", "News", VectorIcons.News, "^8", false),
        new("cosmos", "Cosmos", VectorIcons.Cosmos, "^9", false),
        new("prism", "Prism", VectorIcons.Prism, "^0", false),
        new("orbit", "Orbit", VectorIcons.Orbit, "^⇧O", false),
        new("positron", "Positron", VectorIcons.Positron, "^⇧P", false),
        new("settings", "Settings", VectorIcons.Settings, "^,", false)
    ];

    private readonly LinuxSkinManager _skinManager;
    private readonly LinuxAuthService _authService;
    private readonly IDatabaseService _dbService;
    private readonly ISyncService _syncService;
    private readonly IHabitsService _habitsService;
    private readonly ISupabaseSessionGuardian _sessionGuardian;
    private readonly LinuxOrbitConstellationService _orbitService;
    private readonly LinuxUserAvatarService _avatarService;
    private readonly LinuxSmartBriefingService _briefingService;
    private readonly LinuxWidgetHostService _widgetHost;

    private string _activePage = "dashboard";
    private bool _sidebarOpen;
    private bool _dualPaneEnabled = true;
    private double _masterPaneWidth = 440;
    private DispatcherTimer? _toastTimer;
    private bool _prismFullResearchMode;
    private bool _poesisFullStudioMode;
    private bool _newsFullReaderMode;
    private bool _calendarFullStudioMode;
    private bool _bubbleExpandedInFullBleed;
    private int _syncInFlight;
    private DateTime _lastSyncStartedUtc = DateTime.MinValue;
    private DispatcherTimer? _stardateTimer;
    private DispatcherTimer? _periodicSyncTimer;
    private DispatcherTimer? _boundsSaveTimer;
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
        _orbitService = App.Services.GetRequiredService<LinuxOrbitConstellationService>();
        _avatarService = App.Services.GetRequiredService<LinuxUserAvatarService>();
        _briefingService = App.Services.GetRequiredService<LinuxSmartBriefingService>();
        _widgetHost = App.Services.GetRequiredService<LinuxWidgetHostService>();

        var settings = LinuxSettingsService.Load();
        _sidebarOpen = string.Equals(settings.NavStyle, "Sidebar", StringComparison.OrdinalIgnoreCase);
        _dualPaneEnabled = settings.UseDualPaneWorkspace;
        _masterPaneWidth = Math.Clamp(settings.MasterPaneWidth > 0 ? settings.MasterPaneWidth : 440, 420, 500);
        RestoreWindowBounds(settings);

        MountChromeIcons();

        _avatarService.AvatarChanged += bmp => Dispatcher.UIThread.Post(() => ApplyAvatarBitmaps(bmp));
        _skinManager.SkinChanged += skin => Dispatcher.UIThread.Post(() => ApplySkin(skin));
        _habitsService.OnHabitsUpdated += () => Dispatcher.UIThread.Post(() =>
        {
            _ = MasterDashboard.RefreshHabitsCardAsync();
            if (_activePage == "habits") _ = HabitsPanel.RefreshAsync();
        });
        _orbitService.StateChanged += () => Dispatcher.UIThread.Post(UpdateOrbitToolbarBadge);

        _authService.AddStateChangedListener((sender, state) =>
        {
            Dispatcher.UIThread.Post(() =>
            {
                SettingsPanel.RefreshAccountSummary();
                UpdateSyncBadge();
                UpdateUserProfileChrome();
                if (state == Supabase.Gotrue.Constants.AuthState.SignedIn)
                    _ = InitializeAuthenticatedSyncAsync();
            });
        });

        LoginOverlay.Authenticated += () =>
        {
            LinuxSettingsService.Update(s => s.GuestModeDismissedLogin = false);
            SettingsPanel.RefreshAccountSummary();
            UpdateUserProfileChrome();
            NavigateTo("dashboard");
            _ = InitializeAuthenticatedSyncAsync();
        };
        LoginOverlay.ContinueOfflineRequested += () =>
        {
            LinuxSettingsService.Update(s => s.GuestModeDismissedLogin = true);
            NavigateTo("dashboard");
        };

        MasterDashboard.NavigateRequested += NavigateTo;
        MasterDashboard.SyncRequested += TriggerManualSync;
        MasterDashboard.VeilToggleRequested += ToggleLoreenVeil;
        MasterDashboard.SettingsRequested += () => NavigateTo("settings");
        MasterDashboard.OpenBriefingRequested += () => OpenSmartBriefing(forceRefresh: false);
        MasterDashboard.OpenUrlInPrismRequested += (url, title) =>
        {
            NavigateTo("prism");
            _ = PrismPanel.OpenUrlAsync(url, title);
        };
        MasterDashboard.CustomizeRequested += OpenCustomizeDashboard;
        MasterDashboard.DashboardLayoutChanged += () => SettingsPanel.LoadSettingsIntoControls();

        CustomizeDashboardOverlay.LayoutChanged += () =>
        {
            MasterDashboard.RebuildModularLayout();
            SettingsPanel.LoadSettingsIntoControls();
        };
        CustomizeDashboardOverlay.ArrangeInlineRequested += () =>
        {
            if (_activePage != "dashboard" && !_dualPaneEnabled)
                NavigateTo("dashboard");
            MasterDashboard.SetInlineArrangeMode(true);
        };
        CustomizeDashboardOverlay.Closed += NotifyWebViewOverlays;

        BriefingOverlay.SaveToPoesisRequested += (title, body) =>
        {
            NavigateTo("poesis");
            _ = PoesisPanel.CreateEntryFromExternalAsync(title, body, "journal");
        };
        BriefingOverlay.SendToTagdosRequested += async (title, body) =>
        {
            try
            {
                var tagdos = App.Services.GetRequiredService<ITagdosService>();
                await tagdos.CreateQuickNoteAsync(title, body);
                NavigateTo("tagdos");
                SetFooter($"Saved '{title}' to TagDoS.");
            }
            catch (Exception ex) { SetFooter($"Briefing → TagDoS failed: {ex.Message}"); }
        };
        BriefingOverlay.Closed += () =>
        {
            NotifyWebViewOverlays();
            SetFooter("Smart Briefing dismissed.");
        };
        CompanionPane.NavigateRequested += NavigateTo;
        CompanionPane.OpenBriefingRequested += () => OpenSmartBriefing(false);
        HabitsPanel.NavigateBackRequested += () => NavigateTo("dashboard");
        HealthPanel.NavigateBackRequested += () => NavigateTo("dashboard");
        WeatherPanel.NavigateBackRequested += () => NavigateTo("dashboard");
        WeatherPanel.NavigateToCosmosRequested += () => NavigateTo("cosmos");
        CosmosPanel.NavigateBackRequested += () => NavigateTo("dashboard");
        CosmosPanel.NavigateToWeatherRequested += () => NavigateTo("weather");
        FinancesPanel.NavigateBackRequested += () => NavigateTo("dashboard");
        TagdosPanel.NavigateBackRequested += () => NavigateTo("dashboard");
        TagdosPanel.PromoteToPoesisRequested += (title, body) =>
        {
            NavigateTo("poesis");
            _ = PoesisPanel.CreateEntryFromExternalAsync(title, body, "journal");
        };

        SettingsPanel.NavigateBackRequested += () => NavigateTo("dashboard");
        SettingsPanel.OpenLoginRequested += () => NavigateTo("login");
        SettingsPanel.SyncNowRequested += TriggerManualSync;
        SettingsPanel.CustomizeDashboardRequested += OpenCustomizeDashboard;
        SettingsPanel.OpenOrbitRequested += () => NavigateTo("orbit");
        SettingsPanel.SettingsResetRequested += () =>
        {
            _dualPaneEnabled = true;
            _sidebarOpen = false;
            _masterPaneWidth = 440;
            ApplySkin(_skinManager.CurrentSkin);
            MasterDashboard.ApplyDashboardVisibility();
            MasterDashboard.ApplyLoreenVeil();
            TagdosPanel.ApplyLoreenVeil();
            PoesisPanel.ApplyLoreenVeil();
            UpdateWorkspaceLayout();
            _ = MasterDashboard.RefreshAllCardsAsync(false);
        };
        SettingsPanel.DualPaneChanged += enabled =>
        {
            _dualPaneEnabled = enabled;
            ApplyDualPaneWindowSizing(enabled);
            UpdateWorkspaceLayout();
        };
        SettingsPanel.SignedOut += () =>
        {
            _sessionGuardian.StopBackgroundGuardian();
            _ = _orbitService.StopAsync();
            _coreInitialized = false;
            LinuxSettingsService.Update(s => s.GuestModeDismissedLogin = false);
            (Application.Current as App)?.HideGlanceWindow();
            _avatarService.ClearAvatar();
            UpdateSyncBadge();
            UpdateUserProfileChrome();
            NavigateTo("login");
        };
        SettingsPanel.DashboardVisibilityChanged += () => MasterDashboard.ApplyDashboardVisibility();
        SettingsPanel.PreferencesChanged += () =>
        {
            CanvasBackdrop.GlassIntensity = LinuxSettingsService.Load().GlassIntensity;
            MasterDashboard.ApplySkin(_skinManager.CurrentSkin);
            MasterDashboard.ApplyDashboardVisibility();
            _ = MasterDashboard.RefreshAllCardsAsync(false);
            _ = _widgetHost.RefreshAllWidgetsAsync();
            if (_activePage == "habits") _ = HabitsPanel.RefreshAsync();
            if (_activePage == "weather") _ = WeatherPanel.EnsureLoadedAsync();
        };
        SettingsPanel.OpenBriefingRequested += () => OpenSmartBriefing(forceRefresh: false);
        SettingsPanel.NavStyleChanged += style =>
        {
            _sidebarOpen = string.Equals(style, "Sidebar", StringComparison.OrdinalIgnoreCase);
            UpdateWorkspaceLayout();
        };
        SettingsPanel.LoreenStateChanged += () =>
        {
            TagdosPanel.ApplyLoreenVeil();
            PoesisPanel.ApplyLoreenVeil();
            MasterDashboard.ApplyLoreenVeil();
            SetFooter("Loreen Veil settings updated.");
        };

        NewsPanel.NavigateBackRequested += () => NavigateTo("dashboard");
        NewsPanel.FullReaderModeChanged += full =>
        {
            _newsFullReaderMode = full;
            UpdateWorkspaceLayout();
        };
        NewsPanel.OpenInPrismRequested += (url, title) =>
        {
            NavigateTo("prism");
            _ = PrismPanel.OpenUrlAsync(url, title);
        };

        PrismPanel.NavigateBackRequested += () => NavigateTo("dashboard");
        PrismPanel.FullResearchModeChanged += full =>
        {
            _prismFullResearchMode = full;
            UpdateWorkspaceLayout();
        };
        PrismPanel.SendToTagdosRequested += async (title, url) =>
        {
            try
            {
                var tagdos = App.Services.GetRequiredService<ITagdosService>();
                await tagdos.CreateQuickNoteAsync(title, $"{url}\n\n#prism");
                NavigateTo("tagdos");
                SetFooter($"Sent '{title}' to TagDoS (#prism).");
            }
            catch (Exception ex) { SetFooter($"Send to TagDoS failed: {ex.Message}"); }
        };

        PrismPanel.SendToPoesisRequested += (title, body) =>
        {
            NavigateTo("poesis");
            _ = PoesisPanel.CreateEntryFromExternalAsync(title, body, "journal");
        };

        PoesisPanel.NavigateBackRequested += () => NavigateTo("dashboard");
        PoesisPanel.FullStudioModeChanged += full =>
        {
            _poesisFullStudioMode = full;
            UpdateWorkspaceLayout();
        };
        PoesisPanel.SendToTagdosRequested += async (title, body) =>
        {
            try
            {
                var tagdos = App.Services.GetRequiredService<ITagdosService>();
                await tagdos.CreateQuickNoteAsync(title, body);
                NavigateTo("tagdos");
                SetFooter($"Sent '{title}' to TagDoS.");
            }
            catch (Exception ex) { SetFooter($"Send to TagDoS failed: {ex.Message}"); }
        };

        CalendarPanel.NavigateBackRequested += () => NavigateTo("dashboard");
        CalendarPanel.FullWindowModeChanged += full =>
        {
            _calendarFullStudioMode = full;
            UpdateWorkspaceLayout();
        };
        CalendarPanel.OpenUrlRequested += (url, title) =>
        {
            NavigateTo("prism");
            _ = PrismPanel.OpenUrlAsync(url);
        };

        OrbitPanel.NavigateBackRequested += () => NavigateTo("dashboard");
        OrbitPanel.OpenInPrismRequested += (url, title) =>
        {
            NavigateTo("prism");
            _ = PrismPanel.OpenUrlAsync(url, title);
        };
        OrbitPanel.SendToTagdosRequested += async (title, body) =>
        {
            try
            {
                var tagdos = App.Services.GetRequiredService<ITagdosService>();
                await tagdos.CreateQuickNoteAsync(title, body);
                NavigateTo("tagdos");
                SetFooter($"Sent '{title}' to TagDoS.");
            }
            catch (Exception ex) { SetFooter($"Send to TagDoS failed: {ex.Message}"); }
        };

        PositronPanel.NavigateBackRequested += () => NavigateTo("dashboard");
        _orbitService.NavigateRequested += mod => Dispatcher.UIThread.Post(() => NavigateTo(mod));
        _orbitService.PrismBeamRequested += (url, title) => Dispatcher.UIThread.Post(() =>
        {
            NavigateTo("prism");
            _ = PrismPanel.OpenUrlAsync(url, title);
        });
        _orbitService.LoreenVeilRequested += () => Dispatcher.UIThread.Post(ToggleLoreenVeil);
        _orbitService.LoreenVeilSetRequested += enabled => Dispatcher.UIThread.Post(() =>
        {
            if (enabled.HasValue) SetLoreenVeil(enabled.Value);
            else ToggleLoreenVeil();
        });

        if (Application.Current is App app)
        {
            app.PowerPauseChanged += paused => Dispatcher.UIThread.Post(() =>
            {
                if (paused)
                {
                    _sessionGuardian.StopBackgroundGuardian();
                    _ = _orbitService.StopAsync();
                    try { App.Services.GetRequiredService<Supabase.Client>().Realtime.Disconnect(); } catch { }
                }
                else if (_authService.IsAuthenticated)
                {
                    _sessionGuardian.StartBackgroundGuardian();
                    _ = Task.Run(async () =>
                    {
                        try
                        {
                            await _sessionGuardian.EnsureValidSessionAsync(forceRefresh: false).ConfigureAwait(false);
                            await _sessionGuardian.EnsureRealtimeConnectedAsync().ConfigureAwait(false);
                            await _orbitService.StartAsync(forceRecreate: true).ConfigureAwait(false);
                        }
                        catch (Exception ex)
                        {
                            Console.Error.WriteLine($"[MainWindow] Power resume reconnect warning: {ex.Message}");
                        }
                    });
                }
                UpdateSyncBadge();
                SetFooter(paused ? "System locked/sleeping — sync paused (0 egress)." : "System resumed — sync active.");
            });
        }

        ApplySkin(_skinManager.CurrentSkin);
        UpdateWorkspaceLayout();

        KeyDown += OnGlobalKeyDown;
        Resized += (_, _) => { UpdateScalingFooter(); UpdateWorkspaceLayout(); ScheduleSaveWindowBounds(); };
        PositionChanged += (_, _) => ScheduleSaveWindowBounds();
        ScalingChanged += (_, _) => UpdateScalingFooter();
        Closing += OnWindowClosing;
        Opened += async (_, _) => await OnWindowOpenedAsync();
    }

    private void MountChromeIcons()
    {
        var white = new SolidColorBrush(Color.Parse("#D9FFFFFF"));
        var cyan = new SolidColorBrush(Color.Parse("#00E5FF"));
        SidebarToggleBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Sidebar, 15, white);
        SidebarCollapseBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Sidebar, 14, white);
        DualPaneToggleBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.DualPane, 15, _dualPaneEnabled ? cyan : white);
        OrbitToolbarIconHost.Child = VectorIcons.CreateStrokeIcon(VectorIcons.Orbit, 14, cyan);
        SidebarLogoHost.Child = VectorIcons.CreateFillIcon(VectorIcons.Sparkles, 15, cyan);

        TopGlanceBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Layers, 14, cyan);
        TopBriefingBtn.Content = VectorIcons.CreateFillIcon(VectorIcons.Sparkles, 13.5, new SolidColorBrush(Color.Parse("#FDE047")));
        RetractedNavBubbleBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Dashboard, 16, cyan);
        ApplyAvatarBitmaps(_avatarService.CurrentAvatar);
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
        catch (Exception ex) { SetFooter($"SQLite init error: {ex.Message}"); }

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
        catch (Exception ex) { Console.Error.WriteLine($"[MainWindow] Session restore warning: {ex.Message}"); }

        UpdateUserProfileChrome();
        UpdateSyncBadge();
        UpdateOrbitToolbarBadge();
        SettingsPanel.RefreshAccountSummary();

        if (_authService.IsAuthenticated)
        {
            NavigateTo("dashboard");
            await InitializeAuthenticatedSyncAsync();
        }
        else if (LinuxSettingsService.Load().GuestModeDismissedLogin)
        {
            NavigateTo("dashboard");
            SetFooter("Offline / Guest mode — sign in anytime via Settings.");
        }
        else
        {
            NavigateTo("login");
        }

        _ = MasterDashboard.RefreshAllCardsAsync(forceNetwork: false);
        _ = CompanionPane.RefreshAsync();
        _ = _avatarService.RefreshAvatarAsync();
        _ = _widgetHost.RefreshAllWidgetsAsync();

        if (_authService.IsAuthenticated && _briefingService.ShouldAutoPresentMorningBriefing())
        {
            await Task.Delay(600);
            OpenSmartBriefing(forceRefresh: false);
        }
        else if (_authService.IsAuthenticated && !App.IsPausedForPower)
        {
            _ = _briefingService.CheckAndSendScheduledBriefingNotificationAsync();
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
            await App.Services.GetRequiredService<IRssArticleService>().InitializeAsync();
            await _habitsService.InitializeAsync(forceRecreateRealtime: false);
            await MasterDashboard.RefreshHabitsCardAsync();
            _ = App.Services.GetRequiredService<LinuxNewsStore>().EnsureLoadedAsync(forceRefresh: false);
            _ = _avatarService.RefreshAvatarAsync();
            _ = _orbitService.StartAsync();
            TriggerManualSync();
        }
        catch (Exception ex) { SetFooter($"Sync init warning: {ex.Message}"); }
    }

    private void StartTimers()
    {
        _stardateTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        _stardateTimer.Tick += (_, _) =>
        {
            if (!App.IsPausedForPower && LcarsStrip.IsVisible)
                LcarsStardateText.Text = $"STARDATE {LcarsStardate.NowString()}";
        };
        _stardateTimer.Start();

        var calReminderTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(60) };
        calReminderTimer.Tick += (_, _) =>
        {
            if (App.IsPausedForPower) return;
            var cal = App.Services.GetRequiredService<LinuxCalendarService>();
            var dbus = App.Services.GetRequiredService<LinuxDBusService>();
            _ = cal.CheckAndFireDueRemindersAsync(dbus);
        };
        calReminderTimer.Start();

        _periodicSyncTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(15) };
        _periodicSyncTimer.Tick += (_, _) =>
        {
            if (!App.IsPausedForPower && _authService.IsAuthenticated && LinuxSettingsService.Load().CloudSyncEnabled)
            {
                TriggerManualSync();
                _ = _briefingService.CheckAndSendScheduledBriefingNotificationAsync();
            }
        };
        _periodicSyncTimer.Start();
    }

    private void RestoreWindowBounds(LinuxAppSettings settings)
    {
        try
        {
            if (settings.WindowWidth >= (int)MinWidth) Width = settings.WindowWidth;
            if (settings.WindowHeight >= (int)MinHeight) Height = settings.WindowHeight;
            if (settings.WindowX.HasValue && settings.WindowY.HasValue)
            {
                var pt = new PixelPoint(settings.WindowX.Value, settings.WindowY.Value);
                var screen = Screens.All.FirstOrDefault(s => s.WorkingArea.Contains(pt)) ?? Screens.Primary;
                if (screen != null && screen.WorkingArea.Contains(pt))
                {
                    WindowStartupLocation = WindowStartupLocation.Manual;
                    Position = pt;
                }
            }
            if (settings.WindowMaximized)
                WindowState = WindowState.Maximized;
        }
        catch { }
    }

    private void ScheduleSaveWindowBounds()
    {
        _boundsSaveTimer ??= new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _boundsSaveTimer.Stop();
        _boundsSaveTimer.Tick -= OnBoundsSaveTick;
        _boundsSaveTimer.Tick += OnBoundsSaveTick;
        _boundsSaveTimer.Start();
    }

    private void OnBoundsSaveTick(object? sender, EventArgs e)
    {
        _boundsSaveTimer?.Stop();
        SaveWindowBoundsNow();
    }

    private void SaveWindowBoundsNow()
    {
        try
        {
            bool max = WindowState == WindowState.Maximized;
            int w = (int)Math.Round(Width);
            int h = (int)Math.Round(Height);
            int x = Position.X;
            int y = Position.Y;
            LinuxSettingsService.Update(s =>
            {
                s.WindowMaximized = max;
                if (!max && w >= (int)MinWidth && h >= (int)MinHeight)
                {
                    s.WindowWidth = w;
                    s.WindowHeight = h;
                    s.WindowX = x;
                    s.WindowY = y;
                }
            });
        }
        catch { }
    }

    private void OnWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        SaveWindowBoundsNow();
        if (App.IsExiting) return;
        var keepAliveForWidgets = App.Services.GetRequiredService<LinuxWidgetHostService>().HasAnyVisibleWidget;
        if (LinuxSettingsService.Load().CloseToTray || keepAliveForWidgets)
        {
            e.Cancel = true;
            Hide();
            return;
        }

        (Application.Current as App)?.RequestExplicitExit();
    }

    public void ApplySkin(AppUiSkin skin)
    {
        var isLcars = skin.IsLcars();
        CanvasBackdrop.Skin = skin;
        CanvasBackdrop.GlassIntensity = LinuxSettingsService.Load().GlassIntensity;
        MasterDashboard.ApplySkin(skin);
        CompanionPane.ApplySkin(skin);
        HabitsPanel.ApplySkin(skin);
        LoginOverlay.ApplySkin(skin);
        SettingsPanel.ApplySkin(skin);
        HealthPanel.ApplySkin(skin);
        TagdosPanel.ApplySkin(skin);
        FinancesPanel.ApplySkin(skin);
        WeatherPanel.ApplySkin(skin);
        CosmosPanel.ApplySkin(skin);
        PrismPanel.ApplySkin(skin);
        PoesisPanel.ApplySkin(skin);
        NewsPanel.ApplySkin(skin);
        CalendarPanel.ApplySkin(skin);
        OrbitPanel.ApplySkin(skin);
        PositronPanel.ApplySkin(skin);
        BriefingOverlay.ApplySkin(skin);
        CustomizeDashboardOverlay.ApplySkin(skin);

        try
        {
            var settings = LinuxSettingsService.Load();
            var iconSkin = settings.SyncAppIconWithSkin ? skin : AppUiSkin.LiquidGlass;
            var iconUri = LinuxSkinManager.GetOrbitIconUri(iconSkin);
            using var s1 = AssetLoader.Open(new Uri(iconUri));
            Icon = new WindowIcon(s1);
        }
        catch { }

        if (Application.Current is App app)
            app.UpdateTrayIconForSkin(skin);

        if (isLcars)
        {
            var p = LcarsPalette.ForSkin(skin);
            Background = new SolidColorBrush(Colors.Black);
            LcarsStrip.IsVisible = true;
            LcarsElbow.Background = new SolidColorBrush(p.Primary);
            LcarsRule.Background = new SolidColorBrush(p.Accent);
            LcarsStatusCap.Background = new SolidColorBrush(p.Highlight);
            LcarsStardateText.Foreground = new SolidColorBrush(p.Highlight);
            LcarsStardateText.Text = $"STARDATE {LcarsStardate.NowString()}";
            LcarsBadgeText.Text = _activePage.ToUpperInvariant();

            NavSidebar.Background = new SolidColorBrush(Colors.Black);
            NavSidebar.BorderBrush = new SolidColorBrush(p.Primary);
            SidebarBrandText.Text = $"DAYONE // {skin.ShortLabel()}";
            if (Application.Current?.Resources["LcarsFont"] is FontFamily lf) SidebarBrandText.FontFamily = lf;
            SidebarBrandText.Foreground = new SolidColorBrush(p.Primary);
            SidebarTopDivider.Fill = new SolidColorBrush(p.Primary) { Opacity = 0.4 };

            GlassDividerLine.IsVisible = false;
            LcarsDividerConduit.IsVisible = true;

            FloatingCapsule.Background = new SolidColorBrush(Colors.Black);
            FloatingCapsule.BorderBrush = new SolidColorBrush(p.Primary);
            FloatingCapsule.BorderThickness = new Thickness(1.5);
            FloatingCapsule.BoxShadow = default;
            CapsuleBottomScrim.Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                GradientStops =
                [
                    new GradientStop(Color.Parse("#00000000"), 0.0),
                    new GradientStop(Color.Parse("#C0000000"), 0.58),
                    new GradientStop(Color.Parse("#F0000000"), 1.0)
                ]
            };
            CapsuleLcarsLeftCap.IsVisible = true;
            CapsuleLcarsRightCap.IsVisible = true;
            CapsuleLcarsLeftCap.Background = new SolidColorBrush(p.Secondary);
            CapsuleLcarsRightCap.Background = new SolidColorBrush(p.Accent);

            ActionToastPill.Background = Brushes.Black;
            ActionToastPill.BorderBrush = new SolidColorBrush(p.Primary);
            ActionToastPill.BorderThickness = new Thickness(1.5);
            ActionToastPill.CornerRadius = new CornerRadius(10, 3, 3, 10);
            ActionToastText.Foreground = new SolidColorBrush(p.Primary);
            ActionToastText.FontFamily = Application.Current?.Resources["LcarsFont"] as FontFamily ?? FontFamily.Default;
        }
        else
        {
            Background = new SolidColorBrush(Color.Parse("#030609"));
            LcarsStrip.IsVisible = false;

            NavSidebar.Background = new SolidColorBrush(Color.Parse("#CC070D19"));
            NavSidebar.BorderBrush = new SolidColorBrush(Color.Parse("#1AFFFFFF"));
            SidebarBrandText.Text = "DayOne";
            SidebarBrandText.FontFamily = FontFamily.Default;
            SidebarBrandText.Foreground = Brushes.White;
            SidebarTopDivider.Fill = new SolidColorBrush(Color.Parse("#1EFFFFFF"));

            GlassDividerLine.IsVisible = true;
            LcarsDividerConduit.IsVisible = false;

            FloatingCapsule.Background = new SolidColorBrush(Color.Parse("#B8050A14"));
            FloatingCapsule.BorderBrush = LiquidGlassCardStyle.GlassBorder;
            FloatingCapsule.BorderThickness = new Thickness(1);
            FloatingCapsule.BoxShadow = BoxShadows.Parse("0 8 20 0 #73000000");
            CapsuleBottomScrim.Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                GradientStops =
                [
                    new GradientStop(Color.Parse("#00030609"), 0.0),
                    new GradientStop(Color.Parse("#B8030609"), 0.58),
                    new GradientStop(Color.Parse("#EE030609"), 1.0)
                ]
            };
            CapsuleLcarsLeftCap.IsVisible = false;
            CapsuleLcarsRightCap.IsVisible = false;

            ActionToastPill.Background = new SolidColorBrush(Color.Parse("#E0081224"));
            ActionToastPill.BorderBrush = new SolidColorBrush(Color.Parse("#5500E5FF"));
            ActionToastPill.BorderThickness = new Thickness(1);
            ActionToastPill.CornerRadius = new CornerRadius(16);
            ActionToastText.Foreground = new SolidColorBrush(Color.Parse("#E2E8F0"));
            ActionToastText.FontFamily = FontFamily.Default;
        }

        RebuildSidebarItems();
        RebuildCapsuleTabs();
        UpdateSyncBadge();
    }

    private void RebuildSidebarItems()
    {
        SidebarItemsPanel.Children.Clear();
        var skin = _skinManager.CurrentSkin;
        var isLcars = skin.IsLcars();
        var p = LcarsPalette.ForSkin(skin);
        var lcarsFont = Application.Current?.Resources["LcarsFont"] as FontFamily;

        for (int i = 0; i < AllNavItems.Length; i++)
        {
            var item = AllNavItems[i];
            var isSel = _activePage == item.Id;

            IBrush iconColor = isLcars
                ? (isSel ? Brushes.Black : new SolidColorBrush(p.Primary))
                : (isSel ? Brushes.White : new SolidColorBrush(Color.Parse("#B0FFFFFF")));

            IBrush textColor = isLcars
                ? (isSel ? Brushes.Black : new SolidColorBrush(p.TextPrimary))
                : (isSel ? Brushes.White : new SolidColorBrush(Color.Parse("#D0FFFFFF")));

            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 10 };
            var icon = VectorIcons.CreateStrokeIcon(item.IconPath, 15, iconColor);
            Grid.SetColumn(icon, 0);
            row.Children.Add(icon);

            var lbl = new TextBlock
            {
                Text = isLcars ? item.Label.ToUpperInvariant() : item.Label,
                FontSize = isLcars ? 13 : 12.5,
                FontWeight = isSel ? FontWeight.Bold : FontWeight.Medium,
                FontFamily = (isLcars && lcarsFont != null) ? lcarsFont : FontFamily.Default,
                Foreground = textColor,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(lbl, 1);
            row.Children.Add(lbl);

            var sc = new TextBlock
            {
                Text = item.Shortcut,
                FontSize = 9.5,
                FontFamily = new FontFamily("monospace"),
                Foreground = isSel ? new SolidColorBrush(isLcars ? Color.Parse("#AA000000") : Color.Parse("#CCFFFFFF")) : new SolidColorBrush(Color.Parse("#66FFFFFF")),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(sc, 2);
            row.Children.Add(sc);

            var btn = new Button
            {
                Classes = { "sidebarItem" },
                Content = row
            };
            if (isSel)
            {
                btn.Background = isLcars
                    ? new SolidColorBrush(p.Primary)
                    : (Application.Current?.Resources["ActivePillGradient"] as IBrush ?? new SolidColorBrush(Color.Parse("#6600E5FF")));
                btn.CornerRadius = isLcars ? new CornerRadius(12, 3, 3, 12) : new CornerRadius(10);
            }
            btn.Click += (_, _) => NavigateTo(item.Id);
            SidebarItemsPanel.Children.Add(btn);
        }
    }

    private void RebuildCapsuleTabs()
    {
        CapsuleTabsPanel.Children.Clear();
        var skin = _skinManager.CurrentSkin;
        var isLcars = skin.IsLcars();
        var p = LcarsPalette.ForSkin(skin);
        var lcarsFont = Application.Current?.Resources["LcarsFont"] as FontFamily;

        var primary = AllNavItems.Where(x => x.IsPrimary).ToList();
        for (int i = 0; i < primary.Count; i++)
        {
            var item = primary[i];
            var isSel = _activePage == item.Id;

            IBrush iconColor = isLcars
                ? (isSel ? Brushes.Black : new SolidColorBrush(p.Primary))
                : (isSel ? Brushes.White : new SolidColorBrush(Color.Parse("#99FFFFFF")));

            var sp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(VectorIcons.CreateStrokeIcon(item.IconPath, 14, iconColor));
            if (isSel)
            {
                sp.Children.Add(new TextBlock
                {
                    Text = isLcars ? item.Label.ToUpperInvariant() : item.Label,
                    FontSize = isLcars ? 13 : 12.5,
                    FontWeight = FontWeight.Bold,
                    FontFamily = (isLcars && lcarsFont != null) ? lcarsFont : FontFamily.Default,
                    Foreground = isLcars ? Brushes.Black : Brushes.White,
                    VerticalAlignment = VerticalAlignment.Center
                });
            }

            var btn = new Button
            {
                Classes = { "navPill" },
                Content = sp,
                Padding = isSel ? new Thickness(13, 7) : new Thickness(10, 7),
                CornerRadius = isLcars ? new CornerRadius(4) : new CornerRadius(18)
            };
            ToolTip.SetTip(btn, $"{item.Label} ({item.Shortcut})");

            if (isSel)
            {
                btn.Background = isLcars
                    ? new SolidColorBrush(p.Primary)
                    : (Application.Current?.Resources["ActivePillGradient"] as IBrush ?? new SolidColorBrush(Color.Parse("#8800E5FF")));
                btn.BorderBrush = isLcars ? Brushes.Transparent : new SolidColorBrush(Color.Parse("#73FFFFFF"));
                btn.BorderThickness = new Thickness(isLcars ? 0 : 1);
            }
            else if (isLcars)
            {
                btn.Background = new SolidColorBrush(p.SurfaceElevated);
                btn.BorderBrush = new SolidColorBrush(p.Primary) { Opacity = 0.45 };
                btn.BorderThickness = new Thickness(1);
            }

            btn.Click += (_, _) => NavigateTo(item.Id);
            CapsuleTabsPanel.Children.Add(btn);
        }
    }

    private void UpdateWorkspaceLayout()
    {
        var isLogin = _activePage == "login";
        LeftChromeGroup.IsVisible = !isLogin;
        RightAppChromeGroup.IsVisible = !isLogin;
        NavSidebar.IsVisible = _sidebarOpen && !isLogin;
        SettingsPanel.Margin = new Thickness(12, 8, 12, _sidebarOpen ? 16 : 72);

        var isFullBleed = _activePage is "cosmos" or "positron" or "login"
                          || (_activePage == "prism" && _prismFullResearchMode)
                          || (_activePage == "poesis" && _poesisFullStudioMode)
                          || (_activePage == "news" && _newsFullReaderMode)
                          || (_activePage == "calendar" && _calendarFullStudioMode);
        var wideEnough = Bounds.Width <= 0 || Bounds.Width >= 860;
        var showDual = _dualPaneEnabled && wideEnough && !isFullBleed;

        DualPaneToggleBtn.Content = VectorIcons.CreateStrokeIcon(
            VectorIcons.DualPane, 15,
            new SolidColorBrush(Color.Parse(_dualPaneEnabled ? "#00E5FF" : "#D9FFFFFF")));

        var masterCol = WorkspaceGrid.ColumnDefinitions[0];
        var dividerCol = WorkspaceGrid.ColumnDefinitions[1];
        var detailCol = WorkspaceGrid.ColumnDefinitions[2];

        // Reset constraints before switching modes so Avalonia never fights a 0-width column
        masterCol.MinWidth = 0;
        masterCol.MaxWidth = double.PositiveInfinity;
        detailCol.MinWidth = 0;
        WorkspaceSplitter.IsVisible = false;

        RetractedNavBubbleBtn.IsVisible = !isLogin && !_sidebarOpen && isFullBleed;

        if (isLogin)
        {
            masterCol.Width = new GridLength(0);
            dividerCol.Width = new GridLength(0);
            detailCol.Width = new GridLength(1, GridUnitType.Star);
            MasterPane.IsVisible = false;
            WorkspaceDivider.IsVisible = false;
            DetailPane.IsVisible = true;
            FloatingCapsule.IsVisible = false;
            CapsuleBottomScrim.IsVisible = false;
        }
        else if (showDual)
        {
            _masterPaneWidth = Math.Clamp(_masterPaneWidth, 420, 500);
            masterCol.MinWidth = 420;
            masterCol.MaxWidth = 500;
            masterCol.Width = new GridLength(_masterPaneWidth);
            dividerCol.Width = new GridLength(5);
            detailCol.MinWidth = 440;
            detailCol.Width = new GridLength(1, GridUnitType.Star);
            MasterPane.IsVisible = true;
            WorkspaceDivider.IsVisible = true;
            WorkspaceSplitter.IsVisible = true;
            DetailPane.IsVisible = true;
            CompanionPane.IsVisible = _activePage == "dashboard";
            Grid.SetColumn(FloatingCapsule, 0);
            Grid.SetColumnSpan(FloatingCapsule, 1);
            Grid.SetColumn(CapsuleBottomScrim, 0);
            Grid.SetColumnSpan(CapsuleBottomScrim, 1);
            Grid.SetColumn(ActionToastPill, 0);
            Grid.SetColumnSpan(ActionToastPill, 1);
            FloatingCapsule.IsVisible = !_sidebarOpen;
            CapsuleBottomScrim.IsVisible = FloatingCapsule.IsVisible;
        }
        else if (_activePage == "dashboard")
        {
            masterCol.Width = new GridLength(1, GridUnitType.Star);
            dividerCol.Width = new GridLength(0);
            detailCol.Width = new GridLength(0);
            MasterPane.IsVisible = true;
            WorkspaceDivider.IsVisible = false;
            DetailPane.IsVisible = false;
            CompanionPane.IsVisible = false;
            Grid.SetColumn(FloatingCapsule, 0);
            Grid.SetColumnSpan(FloatingCapsule, 3);
            Grid.SetColumn(CapsuleBottomScrim, 0);
            Grid.SetColumnSpan(CapsuleBottomScrim, 3);
            Grid.SetColumn(ActionToastPill, 0);
            Grid.SetColumnSpan(ActionToastPill, 3);
            FloatingCapsule.IsVisible = !_sidebarOpen;
            CapsuleBottomScrim.IsVisible = FloatingCapsule.IsVisible;
        }
        else
        {
            masterCol.Width = new GridLength(0);
            dividerCol.Width = new GridLength(0);
            detailCol.Width = new GridLength(1, GridUnitType.Star);
            MasterPane.IsVisible = false;
            WorkspaceDivider.IsVisible = false;
            DetailPane.IsVisible = true;
            CompanionPane.IsVisible = false;
            Grid.SetColumn(FloatingCapsule, 0);
            Grid.SetColumnSpan(FloatingCapsule, 3);
            Grid.SetColumn(CapsuleBottomScrim, 0);
            Grid.SetColumnSpan(CapsuleBottomScrim, 3);
            Grid.SetColumn(ActionToastPill, 0);
            Grid.SetColumnSpan(ActionToastPill, 3);
            FloatingCapsule.IsVisible = !_sidebarOpen && (!isFullBleed || _bubbleExpandedInFullBleed);
            CapsuleBottomScrim.IsVisible = FloatingCapsule.IsVisible && !isFullBleed;
        }
    }

    private void OnRetractedNavBubbleClick(object? sender, RoutedEventArgs e)
    {
        _bubbleExpandedInFullBleed = !_bubbleExpandedInFullBleed;
        LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Tab);
        UpdateWorkspaceLayout();
    }

    private void OnToggleSidebarClick(object? sender, RoutedEventArgs e)
    {
        _sidebarOpen = !_sidebarOpen;
        LinuxSettingsService.Update(s => s.NavStyle = _sidebarOpen ? "Sidebar" : "FloatingCapsule");
        LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Tab);
        UpdateWorkspaceLayout();
    }

    private void OnWorkspaceSplitterDragCompleted(object? sender, VectorEventArgs e)
    {
        var w = Math.Clamp(WorkspaceGrid.ColumnDefinitions[0].ActualWidth, 420, 500);
        if (Math.Abs(w - _masterPaneWidth) >= 1)
        {
            _masterPaneWidth = w;
            LinuxSettingsService.Update(s => s.MasterPaneWidth = (int)Math.Round(w));
        }
    }

    private void ApplyDualPaneWindowSizing(bool enabled)
    {
        if (WindowState != WindowState.Normal) return;
        var wa = Screens.ScreenFromWindow(this)?.WorkingArea ?? Screens.Primary?.WorkingArea;
        var maxW = wa.HasValue ? (int)(wa.Value.Width / Math.Max(1.0, RenderScaling)) - 32 : 1120;
        if (enabled && Width < 860)
        {
            Width = Math.Max(900, Math.Min(1120, maxW));
        }
        else if (!enabled && Width > 650)
        {
            Width = 480;
        }
    }

    private void OnToggleDualPaneClick(object? sender, RoutedEventArgs e)
    {
        _dualPaneEnabled = !_dualPaneEnabled;
        LinuxSettingsService.Update(s => s.UseDualPaneWorkspace = _dualPaneEnabled);
        ApplyDualPaneWindowSizing(_dualPaneEnabled);
        if (_dualPaneEnabled && Bounds.Width < 860 && WindowState == WindowState.Maximized)
            SetFooter("Dual-Pane requires window width >= 860px.");
        LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Confirm);
        UpdateWorkspaceLayout();
    }

    public void NavigateTo(string page)
    {
        if (BriefingOverlay.IsVisible)
            BriefingOverlay.Dismiss();
        var prev = _activePage;
        var parts = (page ?? "dashboard").Trim('/').ToLowerInvariant().Split('/', 2);
        var root = string.IsNullOrWhiteSpace(parts[0]) ? "dashboard" : parts[0];
        var sub = parts.Length > 1 ? parts[1] : null;
        _activePage = root;
        _orbitService.SetActiveModule(root);
        _bubbleExpandedInFullBleed = false;
        if (prev == "health" && _activePage != "health")
            HealthPanel.StopTransientAnimations();
        if (prev == "cosmos" && _activePage != "cosmos")
            CosmosPanel.PauseWhenHidden();
        LinuxLcarsSoundEngine.Play(_activePage == "dashboard" ? LcarsSoundEffect.Back : LcarsSoundEffect.Tab);

        LoginOverlay.IsVisible = _activePage == "login";
        HabitsPanel.IsVisible = _activePage == "habits";
        HealthPanel.IsVisible = _activePage == "health";
        TagdosPanel.IsVisible = _activePage == "tagdos";
        FinancesPanel.IsVisible = _activePage == "finances";
        WeatherPanel.IsVisible = _activePage == "weather";
        CosmosPanel.IsVisible = _activePage == "cosmos";
        PrismPanel.IsVisible = _activePage == "prism";
        PoesisPanel.IsVisible = _activePage == "poesis";
        NewsPanel.IsVisible = _activePage == "news";
        CalendarPanel.IsVisible = _activePage == "calendar";
        OrbitPanel.IsVisible = _activePage == "orbit";
        PositronPanel.IsVisible = _activePage == "positron";
        SettingsPanel.IsVisible = _activePage == "settings";
        NotifyWebViewOverlays();

        LcarsBadgeText.Text = _activePage.ToUpperInvariant();
        UpdateWorkspaceLayout();
        RebuildSidebarItems();
        RebuildCapsuleTabs();

        if (_activePage == "dashboard")
        {
            _ = MasterDashboard.RefreshAllCardsAsync(false);
            _ = CompanionPane.RefreshAsync();
        }
        if (_activePage == "habits")
        {
            if (!string.IsNullOrEmpty(sub)) _ = HabitsPanel.SelectHabitAsync(sub);
            else _ = HabitsPanel.EnsureLoadedAsync();
        }
        if (_activePage == "health")
        {
            if (!string.IsNullOrEmpty(sub)) HealthPanel.SelectSubTab(sub);
            _ = HealthPanel.LoadDateAsync(forceRefresh: false);
        }
        if (_activePage == "tagdos") _ = TagdosPanel.LoadAsync();
        if (_activePage == "finances") _ = FinancesPanel.EnsureLoadedAsync();
        if (_activePage == "weather") _ = WeatherPanel.EnsureLoadedAsync();
        if (_activePage == "cosmos") _ = CosmosPanel.EnsureLoadedAsync();
        if (_activePage == "prism") _ = PrismPanel.EnsureLoadedAsync();
        if (_activePage == "poesis") _ = PoesisPanel.EnsureLoadedAsync();
        if (_activePage == "news")
        {
            _ = NewsPanel.EnsureLoadedAsync();
            if (string.Equals(sub, "read", StringComparison.OrdinalIgnoreCase))
                _ = NewsPanel.OpenFirstArticleForPreviewAsync();
            else if (sub is "readlater" or "favorites" or "lens" or "feed")
                _ = NewsPanel.SelectSubTabAsync(sub);
        }
        if (_activePage == "calendar") _ = CalendarPanel.EnsureLoadedAsync();
        if (_activePage == "orbit") _ = OrbitPanel.EnsureLoadedAsync();
        if (_activePage == "positron") _ = PositronPanel.EnsureLoadedAsync();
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
        var query = ParseQueryString(uri.Query);

        if (target.Contains("summary") || target.Contains("briefing"))
        {
            OpenSmartBriefing(false);
        }
        else if (target.Contains("glance"))
        {
            (Application.Current as App)?.ShowGlanceWindow();
        }
        else if (target.Contains("cosmos"))
        {
            NavigateTo("cosmos");
        }
        else if (target.Contains("prism"))
        {
            NavigateTo("prism");
            if (query.TryGetValue("url", out var url) && !string.IsNullOrWhiteSpace(url))
                _ = PrismPanel.OpenUrlAsync(url, query.GetValueOrDefault("title", url));
        }
        else if (target.Contains("poesis"))
        {
            NavigateTo("poesis");
        }
        else if (target.Contains("skin"))
        {
            var id = query.GetValueOrDefault("id", "liquid_glass");
            _skinManager.SetSkin(AppUiSkinExtensions.Parse(id), persist: false);
        }
        else if (target.Contains("news/readlater"))
        {
            NavigateTo("news/readlater");
        }
        else if (target.Contains("news/favorites"))
        {
            NavigateTo("news/favorites");
        }
        else if (target.Contains("news/read"))
        {
            NavigateTo("news/read");
        }
        else if (target.Contains("news"))
        {
            NavigateTo("news");
        }
        else if (target.Contains("calendar"))
        {
            NavigateTo("calendar");
        }
        else if (target.Contains("orbit") || target.Contains("constellation") || target.Contains("multicam"))
        {
            NavigateTo("orbit");
        }
        else if (target.Contains("positron"))
        {
            NavigateTo("positron");
        }
        else if (target.Contains("smoke"))
        {
            NavigateTo("habits/smokes");
        }
        else if (target.Contains("water") || target.Contains("bubble"))
        {
            NavigateTo("habits/water");
        }
        else if (target.Contains("habits"))
        {
            NavigateTo("habits");
        }
        else if (target.Contains("readiness"))
        {
            NavigateTo("health/readiness");
        }
        else if (target.Contains("sleep"))
        {
            NavigateTo("health/sleep");
        }
        else if (target.Contains("stress"))
        {
            NavigateTo("health/stress");
        }
        else if (target.Contains("health"))
        {
            NavigateTo("health");
        }
        else if (target.Contains("tagdos"))
        {
            NavigateTo("tagdos");
        }
        else if (target.Contains("finances") || target.Contains("money") || target.Contains("stock") || target.Contains("world"))
        {
            NavigateTo("finances");
        }
        else if (target.Contains("weather"))
        {
            NavigateTo("weather");
        }
        else if (target.Contains("settings"))
        {
            NavigateTo("settings");
        }
        else
        {
            NavigateTo("dashboard");
        }
    }

    private static Dictionary<string, string> ParseQueryString(string query)
    {
        var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(query)) return dict;
        var q = query.TrimStart('?');
        foreach (var pair in q.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var idx = pair.IndexOf('=');
            if (idx <= 0) continue;
            dict[Uri.UnescapeDataString(pair[..idx])] = Uri.UnescapeDataString(pair[(idx + 1)..]);
        }
        return dict;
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
        if ((DateTime.UtcNow - _lastSyncStartedUtc).TotalSeconds < 3.0)
            return;
        if (Interlocked.CompareExchange(ref _syncInFlight, 1, 0) != 0)
            return;

        _lastSyncStartedUtc = DateTime.UtcNow;
        SyncBadgeText.Text = "Syncing...";
        LcarsStatusCapText.Text = "SYNC";
        _ = Task.Run(async () =>
        {
            try
            {
                await _syncService.SyncAsync(SyncScope.All);
                try { await App.Services.GetRequiredService<LinuxPrismService>().SyncWithSupabaseAsync(force: true); } catch { }
                try { await App.Services.GetRequiredService<IPoesisService>().SyncWithSupabaseAsync(force: true); } catch { }
                try { await App.Services.GetRequiredService<LinuxCalendarService>().SyncAllCalendarsAsync(force: true); } catch { }
                LinuxSettingsService.Update(s => s.LastSyncUtc = DateTime.UtcNow);
                Dispatcher.UIThread.Post(() =>
                {
                    UpdateSyncBadge();
                    SettingsPanel.RefreshAccountSummary();
                    SetFooter($"Synced with Supabase at {DateTime.Now:HH:mm:ss}");
                    _ = MasterDashboard.RefreshAllCardsAsync(true);
                    _ = CompanionPane.RefreshAsync();
                    _ = _widgetHost.RefreshAllWidgetsAsync();
                    if (_activePage == "habits") _ = HabitsPanel.RefreshAsync();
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
            finally
            {
                Interlocked.Exchange(ref _syncInFlight, 0);
            }
        });
    }

    public void ToggleLoreenVeil()
    {
        var current = LinuxSettingsService.Load().LoreenVeilEnabled;
        SetLoreenVeil(!current);
    }

    public void SetLoreenVeil(bool enabled)
    {
        var updated = LinuxSettingsService.Update(s =>
        {
            if (!s.LoreenVeilUnlocked) s.LoreenVeilUnlocked = true;
            s.LoreenVeilEnabled = enabled;
        });
        SettingsPanel.LoadSettingsIntoControls();
        TagdosPanel.ApplyLoreenVeil();
        PoesisPanel.ApplyLoreenVeil();
        MasterDashboard.ApplyLoreenVeil();
        _orbitService.SetLoreenVeilState(updated.IsLoreenVeilActive);
        LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Scan);
        SetFooter(updated.IsLoreenVeilActive ? "Loreen Veil ENABLED" : "Loreen Veil DISABLED");
    }

    private void UpdateUserProfileChrome()
    {
        var first = _authService.CurrentUserFirstName;
        var name = string.IsNullOrWhiteSpace(first) ? "Offline User" : first;
        SidebarUserNameText.Text = name;
        SidebarUserEmailText.Text = _authService.IsAuthenticated ? (_authService.CurrentUserEmail ?? "Signed in") : "Sign in via Settings";
        var initial = name[..1].ToUpperInvariant();
        SidebarAvatarInitial.Text = initial;
        ApplyAvatarBitmaps(_avatarService.CurrentAvatar);
        MasterDashboard.UpdateGreeting();
    }

    private void ApplyAvatarBitmaps(Bitmap? bmp)
    {
        if (bmp != null)
        {
            SidebarAvatarImage.Source = bmp;
            SidebarAvatarImage.IsVisible = true;
            SidebarAvatarInitial.IsVisible = false;
        }
        else
        {
            SidebarAvatarImage.IsVisible = false;
            SidebarAvatarInitial.IsVisible = true;
        }
    }

    public void OpenCustomizeDashboard()
    {
        CustomizeDashboardOverlay.Present(_skinManager.CurrentSkin);
        NotifyWebViewOverlays();
    }

    public void OpenSmartBriefing(bool forceRefresh = false)
    {
        BriefingOverlay.ApplySkin(_skinManager.CurrentSkin);
        _ = BriefingOverlay.PresentAsync(forceRefresh);
        NotifyWebViewOverlays();
    }

    private void NotifyWebViewOverlays()
    {
        bool overlay = BriefingOverlay.IsVisible || CustomizeDashboardOverlay.IsVisible || LoginOverlay.IsVisible;
        NewsPanel.SetExternalOverlayActive(overlay);
        PrismPanel.SetExternalOverlayActive(overlay);
    }

    private void UpdateSyncBadge()
    {
        if (App.IsPausedForPower)
        {
            SyncBadgeText.Text = "Paused";
            SyncDot.Fill = new SolidColorBrush(Color.Parse("#F59E0B"));
            LcarsStatusCapText.Text = "SLEEP";
        }
        else if (_authService.IsAuthenticated)
        {
            SyncBadgeText.Text = "Online";
            SyncDot.Fill = new SolidColorBrush(Color.Parse("#00E676"));
            LcarsStatusCapText.Text = "ONLINE";
        }
        else
        {
            SyncBadgeText.Text = "Offline";
            SyncDot.Fill = new SolidColorBrush(Color.Parse("#64748B"));
            LcarsStatusCapText.Text = "OFFLINE";
        }
    }

    private void UpdateOrbitToolbarBadge()
    {
        var online = _orbitService.FleetDevices.Count(d => d.IsOnline);
        var drops = _orbitService.IncomingDrops.Count;
        OrbitOnlineCountText.Text = drops > 0 ? $"{online} · {drops}" : $"{online}";
    }

    private void UpdateScalingFooter()
    {
        // Edge-to-edge macOS shell: scaling diagnostics live in Settings → Diagnostics.
    }

    private void OnGlobalKeyDown(object? sender, KeyEventArgs e)
    {
        var ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        var shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);

        if (LoginOverlay.IsVisible)
        {
            if (ctrl && e.Key == Key.Q)
            {
                (Application.Current as App)?.RequestExplicitExit();
                e.Handled = true;
            }
            return;
        }

        if (CustomizeDashboardOverlay.IsVisible && e.Key == Key.Escape)
        {
            CustomizeDashboardOverlay.Dismiss();
            e.Handled = true;
            return;
        }

        if (BriefingOverlay.IsVisible && e.Key == Key.Escape)
        {
            BriefingOverlay.Dismiss();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape && _dualPaneEnabled && _activePage != "dashboard" && _activePage != "login")
        {
            NavigateTo("dashboard");
            e.Handled = true;
            return;
        }
        if (!ctrl) return;

        if (_activePage == "prism" && e.Key == Key.D)
            return;

        switch (e.Key)
        {
            case Key.D1: NavigateTo("dashboard"); e.Handled = true; break;
            case Key.D2: NavigateTo("finances"); e.Handled = true; break;
            case Key.D3: NavigateTo("tagdos"); e.Handled = true; break;
            case Key.D4: NavigateTo("health"); e.Handled = true; break;
            case Key.D5: NavigateTo("habits"); e.Handled = true; break;
            case Key.D6: NavigateTo("calendar"); e.Handled = true; break;
            case Key.D7: NavigateTo("weather"); e.Handled = true; break;
            case Key.D8: NavigateTo("news"); e.Handled = true; break;
            case Key.D9: NavigateTo("cosmos"); e.Handled = true; break;
            case Key.D0: NavigateTo("prism"); e.Handled = true; break;
            case Key.S: OnToggleSidebarClick(sender, e); e.Handled = true; break;
            case Key.D: OnToggleDualPaneClick(sender, e); e.Handled = true; break;
            case Key.L when shift: NavigateTo("poesis"); e.Handled = true; break;
            case Key.O when shift: NavigateTo("orbit"); e.Handled = true; break;
            case Key.P when shift: NavigateTo("positron"); e.Handled = true; break;
            case Key.V when shift: ToggleLoreenVeil(); e.Handled = true; break;
            case Key.G when shift: (Application.Current as App)?.ToggleGlanceWindow(); e.Handled = true; break;
            case Key.B when shift: OpenSmartBriefing(false); e.Handled = true; break;
            case Key.OemComma: NavigateTo("settings"); e.Handled = true; break;
            case Key.R: TriggerManualSync(); e.Handled = true; break;
            case Key.Q: (Application.Current as App)?.RequestExplicitExit(); e.Handled = true; break;
        }
    }

    private void SetFooter(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;

        // Suppress routine startup/background telemetry so the shell stays clean edge-to-edge like macOS.
        if (text.StartsWith("SQLite WAL ready", StringComparison.OrdinalIgnoreCase) ||
            text.StartsWith("Restored session", StringComparison.OrdinalIgnoreCase) ||
            text.StartsWith("Synced with Supabase", StringComparison.OrdinalIgnoreCase) ||
            text.StartsWith("Offline with cached", StringComparison.OrdinalIgnoreCase) ||
            text.StartsWith("Offline / Guest mode", StringComparison.OrdinalIgnoreCase) ||
            text.StartsWith("Smart Briefing dismissed", StringComparison.OrdinalIgnoreCase))
        {
            Console.WriteLine($"[Daily.Linux] {text}");
            return;
        }

        // Only surface actionable/user-facing feedback as a transient auto-fading toast pill.
        bool showToast =
            text.StartsWith("Saved ", StringComparison.OrdinalIgnoreCase) ||
            text.StartsWith("Sent ", StringComparison.OrdinalIgnoreCase) ||
            text.StartsWith("Loreen Veil", StringComparison.OrdinalIgnoreCase) ||
            text.StartsWith("Dual-Pane requires", StringComparison.OrdinalIgnoreCase) ||
            text.StartsWith("Sync error", StringComparison.OrdinalIgnoreCase) ||
            text.StartsWith("Sync skipped", StringComparison.OrdinalIgnoreCase) ||
            text.StartsWith("Offline mode", StringComparison.OrdinalIgnoreCase) ||
            text.StartsWith("System locked", StringComparison.OrdinalIgnoreCase) ||
            text.StartsWith("System resumed", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("failed", StringComparison.OrdinalIgnoreCase);

        if (!showToast)
        {
            Console.WriteLine($"[Daily.Linux] {text}");
            return;
        }

        Dispatcher.UIThread.Post(() =>
        {
            ActionToastText.Text = text;
            ActionToastPill.IsVisible = true;
            _toastTimer ??= new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.8) };
            _toastTimer.Stop();
            _toastTimer.Tick -= OnToastTimerTick;
            _toastTimer.Tick += OnToastTimerTick;
            _toastTimer.Start();
        });
    }

    private void OnToastTimerTick(object? sender, EventArgs e)
    {
        _toastTimer?.Stop();
        ActionToastPill.IsVisible = false;
    }

    private void OnHeaderBarPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if (e.Source is Visual v)
        {
            if (v is Button or TextBox or ComboBox) return;
            if (v.FindAncestorOfType<Button>() != null || v.FindAncestorOfType<TextBox>() != null || v.FindAncestorOfType<ComboBox>() != null)
                return;
        }
        if (e.ClickCount >= 2)
        {
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
            return;
        }
        BeginMoveDrag(e);
    }

    private void OnWinMinimizeClick(object? sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void OnWinMaximizeClick(object? sender, RoutedEventArgs e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void OnWinCloseClick(object? sender, RoutedEventArgs e) => Close();

    private void OnNavOrbitClick(object? sender, RoutedEventArgs e) => NavigateTo("orbit");
    private void OnOpenSettingsClick(object? sender, RoutedEventArgs e) => NavigateTo("settings");
    private void OnToggleGlanceClick(object? sender, RoutedEventArgs e) => (Application.Current as App)?.ToggleGlanceWindow();
    private void OnOpenBriefingClick(object? sender, RoutedEventArgs e) => OpenSmartBriefing(false);
    private void OnQuickVeilClick(object? sender, RoutedEventArgs e) => ToggleLoreenVeil();
    private void OnQuickSyncClick(object? sender, RoutedEventArgs e) => TriggerManualSync();
}
