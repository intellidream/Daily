using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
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

    private string _activePage = "dashboard";
    private bool _sidebarOpen;
    private bool _dualPaneEnabled = true;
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
        _orbitService = App.Services.GetRequiredService<LinuxOrbitConstellationService>();

        var settings = LinuxSettingsService.Load();
        _sidebarOpen = string.Equals(settings.NavStyle, "Sidebar", StringComparison.OrdinalIgnoreCase);
        _dualPaneEnabled = settings.UseDualPaneWorkspace;

        MountChromeIcons();

        _skinManager.SkinChanged += skin => Dispatcher.UIThread.Post(() => ApplySkin(skin));
        _habitsService.OnHabitsUpdated += () => Dispatcher.UIThread.Post(() => _ = RefreshHabitsUiAsync());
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
            SettingsPanel.RefreshAccountSummary();
            UpdateUserProfileChrome();
            NavigateTo("dashboard");
            _ = InitializeAuthenticatedSyncAsync();
        };
        LoginOverlay.ContinueOfflineRequested += () => NavigateTo("dashboard");

        MasterDashboard.NavigateRequested += NavigateTo;
        MasterDashboard.SyncRequested += TriggerManualSync;
        MasterDashboard.VeilToggleRequested += ToggleLoreenVeil;
        MasterDashboard.SettingsRequested += () => NavigateTo("settings");
        CompanionPane.NavigateRequested += NavigateTo;

        SettingsPanel.OpenLoginRequested += () => NavigateTo("login");
        SettingsPanel.SyncNowRequested += TriggerManualSync;
        SettingsPanel.SignedOut += () =>
        {
            UpdateSyncBadge();
            UpdateUserProfileChrome();
        };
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

        NewsPanel.OpenInPrismRequested += (url, title) =>
        {
            NavigateTo("prism");
            _ = PrismPanel.OpenUrlAsync(url, title);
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

        _orbitService.NavigateRequested += mod => Dispatcher.UIThread.Post(() => NavigateTo(mod));
        _orbitService.PrismBeamRequested += (url, title) => Dispatcher.UIThread.Post(() =>
        {
            NavigateTo("prism");
            _ = PrismPanel.OpenUrlAsync(url, title);
        });
        _orbitService.LoreenVeilRequested += () => Dispatcher.UIThread.Post(ToggleLoreenVeil);

        if (Application.Current is App app)
        {
            app.PowerPauseChanged += paused => Dispatcher.UIThread.Post(() =>
            {
                if (paused)
                {
                    _sessionGuardian.StopBackgroundGuardian();
                    _ = _orbitService.StopAsync();
                }
                else if (_authService.IsAuthenticated)
                {
                    _sessionGuardian.StartBackgroundGuardian();
                    _ = _orbitService.StartAsync();
                }
                UpdateSyncBadge();
                SetFooter(paused ? "System locked/sleeping — sync paused (0 egress)." : "System resumed — sync active.");
            });
        }

        ApplySkin(_skinManager.CurrentSkin);
        UpdateWorkspaceLayout();

        KeyDown += OnGlobalKeyDown;
        Resized += (_, _) => { UpdateScalingFooter(); UpdateWorkspaceLayout(); };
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

        TopVeilBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Veil, 14, white);
        TopSyncBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Sync, 14, white);
        TopSettingsBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Settings, 14, white);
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
        else
        {
            NavigateTo("login");
        }

        _ = MasterDashboard.RefreshAllCardsAsync(forceNetwork: false);
        _ = CompanionPane.RefreshAsync();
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
            if (LcarsStrip.IsVisible)
                LcarsStardateText.Text = $"STARDATE {LcarsStardate.NowString()}";
        };
        _stardateTimer.Start();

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
        var isLcars = skin.IsLcars();
        CanvasBackdrop.Skin = skin;
        MasterDashboard.ApplySkin(skin);
        CompanionPane.ApplySkin(skin);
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
            CapsuleLcarsLeftCap.IsVisible = true;
            CapsuleLcarsRightCap.IsVisible = true;
            CapsuleLcarsLeftCap.Background = new SolidColorBrush(p.Secondary);
            CapsuleLcarsRightCap.Background = new SolidColorBrush(p.Accent);

            LiquidGlassCardStyle.ApplyTo(HabitsControlCard, skin, 20);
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
            CapsuleLcarsLeftCap.IsVisible = false;
            CapsuleLcarsRightCap.IsVisible = false;

            LiquidGlassCardStyle.ApplyTo(HabitsControlCard, skin, 20);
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
        NavSidebar.IsVisible = _sidebarOpen && _activePage != "login";

        var isLogin = _activePage == "login";
        var isFullBleed = _activePage is "cosmos" or "positron" or "login";
        var wideEnough = Bounds.Width <= 0 || Bounds.Width >= 960;
        var showDual = _dualPaneEnabled && wideEnough && !isFullBleed;

        DualPaneToggleBtn.Content = VectorIcons.CreateStrokeIcon(
            VectorIcons.DualPane, 15,
            new SolidColorBrush(Color.Parse(_dualPaneEnabled ? "#00E5FF" : "#D9FFFFFF")));

        var masterCol = WorkspaceGrid.ColumnDefinitions[0];
        var dividerCol = WorkspaceGrid.ColumnDefinitions[1];
        var detailCol = WorkspaceGrid.ColumnDefinitions[2];

        if (isLogin)
        {
            masterCol.Width = new GridLength(0);
            dividerCol.Width = new GridLength(0);
            detailCol.Width = new GridLength(1, GridUnitType.Star);
            MasterPane.IsVisible = false;
            WorkspaceDivider.IsVisible = false;
            DetailPane.IsVisible = true;
            FloatingCapsule.IsVisible = false;
        }
        else if (showDual)
        {
            masterCol.Width = new GridLength(450);
            dividerCol.Width = new GridLength(_skinManager.CurrentSkin.IsLcars() ? 3 : 1);
            detailCol.Width = new GridLength(1, GridUnitType.Star);
            MasterPane.IsVisible = true;
            WorkspaceDivider.IsVisible = true;
            DetailPane.IsVisible = true;
            CompanionPane.IsVisible = _activePage == "dashboard";
            Grid.SetColumn(FloatingCapsule, 0);
            Grid.SetColumnSpan(FloatingCapsule, 1);
            FloatingCapsule.IsVisible = !_sidebarOpen;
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
            FloatingCapsule.IsVisible = !_sidebarOpen;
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
            FloatingCapsule.IsVisible = !_sidebarOpen && !isFullBleed;
        }
    }

    private void OnToggleSidebarClick(object? sender, RoutedEventArgs e)
    {
        _sidebarOpen = !_sidebarOpen;
        LinuxSettingsService.Update(s => s.NavStyle = _sidebarOpen ? "Sidebar" : "FloatingCapsule");
        LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Tab);
        UpdateWorkspaceLayout();
    }

    private void OnToggleDualPaneClick(object? sender, RoutedEventArgs e)
    {
        _dualPaneEnabled = !_dualPaneEnabled;
        LinuxSettingsService.Update(s => s.UseDualPaneWorkspace = _dualPaneEnabled);
        LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Confirm);
        UpdateWorkspaceLayout();
    }

    public void NavigateTo(string page)
    {
        _activePage = page.ToLowerInvariant();
        LinuxLcarsSoundEngine.Play(_activePage == "dashboard" ? LcarsSoundEffect.Back : LcarsSoundEffect.Tab);

        LoginOverlay.IsVisible = _activePage == "login";
        HabitsPage.IsVisible = _activePage == "habits";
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

        LcarsBadgeText.Text = _activePage.ToUpperInvariant();
        UpdateWorkspaceLayout();
        RebuildSidebarItems();
        RebuildCapsuleTabs();

        if (_activePage == "dashboard")
        {
            _ = MasterDashboard.RefreshAllCardsAsync(false);
            _ = CompanionPane.RefreshAsync();
        }
        if (_activePage == "habits") _ = RefreshHabitsUiAsync();
        if (_activePage == "health") _ = HealthPanel.LoadDateAsync(forceRefresh: false);
        if (_activePage == "tagdos") _ = TagdosPanel.LoadAsync();
        if (_activePage == "finances") _ = FinancesPanel.EnsureLoadedAsync();
        if (_activePage == "weather") _ = WeatherPanel.EnsureLoadedAsync();
        if (_activePage == "cosmos") _ = CosmosPanel.EnsureLoadedAsync();
        if (_activePage == "prism") _ = PrismPanel.EnsureLoadedAsync();
        if (_activePage == "poesis") _ = PoesisPanel.EnsureLoadedAsync();
        if (_activePage == "news") _ = NewsPanel.EnsureLoadedAsync();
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
        if (target.Contains("cosmos")) NavigateTo("cosmos");
        else if (target.Contains("prism")) NavigateTo("prism");
        else if (target.Contains("poesis")) NavigateTo("poesis");
        else if (target.Contains("news")) NavigateTo("news");
        else if (target.Contains("calendar")) NavigateTo("calendar");
        else if (target.Contains("orbit") || target.Contains("constellation") || target.Contains("multicam")) NavigateTo("orbit");
        else if (target.Contains("positron")) NavigateTo("positron");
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
                await _syncService.SyncAsync(SyncScope.All);
                Dispatcher.UIThread.Post(() =>
                {
                    UpdateSyncBadge();
                    SetFooter($"Synced with Supabase at {DateTime.Now:HH:mm:ss}");
                    _ = MasterDashboard.RefreshAllCardsAsync(true);
                    _ = CompanionPane.RefreshAsync();
                    if (_activePage == "habits") _ = RefreshHabitsUiAsync();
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
        PoesisPanel.ApplyLoreenVeil();
        MasterDashboard.ApplyLoreenVeil();
        LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Scan);
        SetFooter(updated.IsLoreenVeilActive ? "Loreen Veil ENABLED" : "Loreen Veil DISABLED");
    }

    private void UpdateUserProfileChrome()
    {
        var first = _authService.CurrentUserFirstName;
        var name = string.IsNullOrWhiteSpace(first) ? "Offline User" : first;
        SidebarUserNameText.Text = name;
        SidebarUserEmailText.Text = _authService.IsAuthenticated ? (_authService.CurrentUserEmail ?? "Signed in") : "Sign in via Settings";
        SidebarAvatarInitial.Text = name[..1].ToUpperInvariant();
        MasterDashboard.UpdateGreeting();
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
        var s = RenderScaling;
        var px = new PixelSize((int)Math.Round(Bounds.Width * s), (int)Math.Round(Bounds.Height * s));
        FooterScalingText.Text = $"{s:0.00}x | {px.Width}x{px.Height}px | {SpikeLaunchContext.BackendMode}";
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

            HabitsSummaryText.Text =
                $"Today ({today:yyyy-MM-dd}): Water = {waterDisplayMl:0} ml / {targetMl:N0} ml ({waterLogs.Count} entries) | Smokes = {smokeLogs.Count} entries";

            var lines = waterLogs.Concat(smokeLogs)
                .OrderByDescending(l => l.LoggedAt)
                .Take(20)
                .Select(l => $"{l.LoggedAt.ToLocalTime():HH:mm}  {l.HabitType,-7}  {l.Value} {l.Unit}")
                .ToList();
            HabitsLogsListText.Text = lines.Count == 0
                ? "No habit entries logged today yet."
                : string.Join("\n", lines);
        }
        catch (Exception ex) { HabitsSummaryText.Text = $"Habits read warning: {ex.Message}"; }
    }

    private async Task AddHabitAsync(string type, double value, string unit)
    {
        try
        {
            await _habitsService.AddLogAsync(type, value, unit, DateTime.UtcNow);
            LinuxLcarsSoundEngine.Play(type == "smokes" ? LcarsSoundEffect.Alert : LcarsSoundEffect.Confirm);
            await RefreshHabitsUiAsync();
            await MasterDashboard.RefreshHabitsCardAsync();
            SetFooter($"Logged {value} {unit} ({type}) to local SQLite.");
        }
        catch (Exception ex) { SetFooter($"Habit log error: {ex.Message}"); }
    }

    private void OnGlobalKeyDown(object? sender, KeyEventArgs e)
    {
        var ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        var shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);

        if (e.Key == Key.Escape && _dualPaneEnabled && _activePage != "dashboard" && _activePage != "login")
        {
            NavigateTo("dashboard");
            e.Handled = true;
            return;
        }
        if (!ctrl) return;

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
            case Key.OemComma: NavigateTo("settings"); e.Handled = true; break;
            case Key.R: TriggerManualSync(); e.Handled = true; break;
            case Key.Q: (Application.Current as App)?.RequestExplicitExit(); e.Handled = true; break;
        }
    }

    private void SetFooter(string text) => FooterStatusText.Text = text;

    private void OnNavOrbitClick(object? sender, RoutedEventArgs e) => NavigateTo("orbit");
    private void OnOpenSettingsClick(object? sender, RoutedEventArgs e) => NavigateTo("settings");
    private void OnQuickVeilClick(object? sender, RoutedEventArgs e) => ToggleLoreenVeil();
    private void OnQuickSyncClick(object? sender, RoutedEventArgs e) => TriggerManualSync();

    private async void OnAddCoffee100Click(object? sender, RoutedEventArgs e) => await AddHabitAsync("water", 100, "ml");
    private async void OnAddWater150Click(object? sender, RoutedEventArgs e) => await AddHabitAsync("water", 150, "ml");
    private async void OnAddWater250Click(object? sender, RoutedEventArgs e) => await AddHabitAsync("water", 250, "ml");
    private async void OnAddWater500Click(object? sender, RoutedEventArgs e) => await AddHabitAsync("water", 500, "ml");
    private async void OnAddSmoke1Click(object? sender, RoutedEventArgs e) => await AddHabitAsync("smokes", 1, "unit");
    private async void OnRefreshHabitsClick(object? sender, RoutedEventArgs e) => await RefreshHabitsUiAsync();
}
