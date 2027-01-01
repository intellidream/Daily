using System.Runtime.InteropServices;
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
using Microsoft.Extensions.DependencyInjection;

namespace Daily.Linux.Views;

/// <summary>
/// Full macOS-parity Settings Studio with 9-pill section switcher:
/// Account | Appearance | Features | Cosmos | Orbit | Smart AI | Widgets | Loreen Veil | Data &amp; Diag.
/// </summary>
public partial class SettingsView : UserControl
{
    private bool _loadingSettings;
    private bool _loreenPeeking;
    private bool _signOutArmed;
    private bool _resetArmed;
    private DispatcherTimer? _signOutResetTimer;
    private DispatcherTimer? _resetArmTimer;
    private string _activeSection = "account";
    private string _selectedWatchPlatform = "watchOS";
    private AppUiSkin _skin = AppUiSkin.LiquidGlass;

    private readonly LinuxUserAvatarService _avatar;
    private readonly LinuxLocalAiService _localAi;
    private readonly LinuxWidgetHostService _widgets;
    private readonly IHabitsService _habits;
    private readonly LinuxDesktopIntegrationService _desktopIntegration;
    private readonly LinuxOrbitConstellationService _orbit;
    private readonly LinuxOrbitWatchService _orbitWatch;
    private readonly LinuxPositronService _positron;
    private readonly LinuxHealthService _health;

    private DispatcherTimer? _goalSaveTimer;
    private CancellationTokenSource? _pullCts;
    private bool _pullInProgress;

    public event Action? NavigateBackRequested;
    public event Action? OpenLoginRequested;
    public event Action? SyncNowRequested;
    public event Action? SignedOut;
    public event Action<string>? NavStyleChanged;
    public event Action<bool>? DualPaneChanged;
    public event Action? LoreenStateChanged;
    public event Action? DashboardVisibilityChanged;
    public event Action? OpenBriefingRequested;
    public event Action? PreferencesChanged;
    public event Action? CustomizeDashboardRequested;
    public event Action? OpenOrbitRequested;
    public event Action? SettingsResetRequested;

    public SettingsView()
    {
        InitializeComponent();
        _avatar = App.Services.GetRequiredService<LinuxUserAvatarService>();
        _localAi = App.Services.GetRequiredService<LinuxLocalAiService>();
        _widgets = App.Services.GetRequiredService<LinuxWidgetHostService>();
        _habits = App.Services.GetRequiredService<IHabitsService>();
        _desktopIntegration = App.Services.GetRequiredService<LinuxDesktopIntegrationService>();
        _orbit = App.Services.GetRequiredService<LinuxOrbitConstellationService>();
        _orbitWatch = App.Services.GetRequiredService<LinuxOrbitWatchService>();
        _positron = App.Services.GetRequiredService<LinuxPositronService>();
        _health = App.Services.GetRequiredService<LinuxHealthService>();

        _avatar.AvatarChanged += bmp => Dispatcher.UIThread.Post(() => ApplyAvatar(bmp));
        _orbitWatch.Changed += () => Dispatcher.UIThread.Post(RenderPairedWatches);
        _orbit.StateChanged += () => Dispatcher.UIThread.Post(UpdateOrbitFleetSummary);

        BackBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.ChevronLeft, 15, Brushes.White, 2.2);
        AboutArchText.Text = $".NET 10 / Avalonia 12.2.2 · {RuntimeInformation.ProcessArchitecture}";

        BuildLoreenCodex();
        RenderSectionTabs();
        LoadSettingsIntoControls();
        RefreshAccountSummary();
        ApplyAboutLogo(_skin);
    }

    private void RenderSectionTabs()
    {
        SectionTabsPanel.Children.Clear();
        var defs = new (string Id, string Label)[]
        {
            ("account", "Account"),
            ("appearance", "Appearance"),
            ("features", "Features"),
            ("cosmos", "Cosmos"),
            ("orbit", "Orbit"),
            ("ai", "Smart AI"),
            ("widgets", "Widgets"),
            ("loreen", "Loreen Veil"),
            ("diagnostics", "Data & Diag")
        };
        bool isLcars = _skin.IsLcars();
        var lp = LcarsPalette.ForSkin(_skin);

        foreach (var (id, label) in defs)
        {
            bool active = _activeSection == id;
            var btn = new Button
            {
                Content = label,
                CornerRadius = new CornerRadius(12),
                Margin = new Thickness(2),
                Padding = new Thickness(10, 4.5),
                FontSize = 11.5,
                FontWeight = active ? FontWeight.Bold : FontWeight.Medium,
                Foreground = active ? (isLcars ? Brushes.Black : Brushes.White) : new SolidColorBrush(Color.Parse("#A8BDD3")),
                Background = active ? (isLcars ? new SolidColorBrush(lp.Primary) : new SolidColorBrush(Color.Parse("#4400E5FF"))) : Brushes.Transparent,
                BorderThickness = new Thickness(0)
            };
            btn.Click += async (_, _) =>
            {
                _activeSection = id;
                SectionAccount.IsVisible = id == "account";
                SectionAppearance.IsVisible = id == "appearance";
                SectionFeatures.IsVisible = id == "features";
                SectionCosmos.IsVisible = id == "cosmos";
                SectionOrbit.IsVisible = id == "orbit";
                SectionSmartAi.IsVisible = id == "ai";
                SectionWidgets.IsVisible = id == "widgets";
                SectionLoreen.IsVisible = id == "loreen";
                SectionDiagnostics.IsVisible = id == "diagnostics";
                SettingsScroll.ScrollToHome();
                RenderSectionTabs();
                try
                {
                    if (id == "orbit") await _orbitWatch.LoadPairedWatchesAsync();
                    if (id == "ai") await ProbeOllamaAsync();
                    if (id == "diagnostics") await RefreshDiagnosticsAsync();
                    if (id == "features") await BuildDevicePriorityListAsync();
                }
                catch { }
            };
            SectionTabsPanel.Children.Add(btn);
        }
    }

    public void LoadSettingsIntoControls()
    {
        _loadingSettings = true;
        try
        {
            var s = LinuxSettingsService.Load();
            DashboardWidgetCatalog.EnsureInitialized(s);

            // Desktop & Appearance
            CloseToTrayCheck.IsChecked = s.CloseToTray;
            var autostartOn = LinuxDesktopIntegrationService.IsLaunchAtLoginEnabled();
            LaunchAtLoginCheck.IsChecked = autostartOn;
            LaunchStatusDot.Fill = new SolidColorBrush(Color.Parse(autostartOn ? "#00E676" : "#64748B"));
            SyncIconCheck.IsChecked = s.SyncAppIconWithSkin;
            HighlightGlassIntensity(s.GlassIntensity);
            LcarsSfxCheck.IsChecked = s.LcarsSoundEffectsEnabled;
            LcarsSfxNavCheck.IsChecked = s.LcarsSoundNavEnabled;
            LcarsSfxActionsCheck.IsChecked = s.LcarsSoundActionsEnabled;
            LcarsSfxAlertsCheck.IsChecked = s.LcarsSoundAlertsEnabled;
            LcarsVolumeSlider.Value = Math.Clamp(s.LcarsSoundVolume, 0.15, 1.0);
            LcarsVolumePctText.Text = $"{Math.Round(LcarsVolumeSlider.Value * 100):0}%";
            LcarsCodesCheck.IsChecked = s.LcarsPanelCodesEnabled;
            LcarsDeckCheck.IsChecked = s.LcarsCommandDeckEnabled;
            DualPaneCheck.IsChecked = s.UseDualPaneWorkspace;
            HighlightNavButtons(s.NavStyle);

            // Features
            WeatherAutoLocCheck.IsChecked = s.WeatherAlwaysAutoLocation;
            WeatherUnitsCombo.SelectedIndex = string.Equals(s.UnitSystem, "imperial", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            SleepTargetSlider.Value = Math.Clamp(s.HealthSleepTargetHours, 6.0, 10.0);
            SleepTargetLabel.Text = $"{SleepTargetSlider.Value:0.0}h";
            WaterTargetSlider.Value = Math.Clamp(s.HabitsWaterTargetLiters, 1.0, 5.0);
            WaterTargetLabel.Text = $"{WaterTargetSlider.Value:0.00} L / day";
            HabitsRemindersCheck.IsChecked = s.HabitsRemindersEnabled;
            SmokesBaselineSlider.Value = Math.Clamp(s.HabitsSmokesBaseline, 1, 100);
            SmokesBaselineLabel.Text = $"{SmokesBaselineSlider.Value:0} / day";
            SmokesPackCostBox.Text = s.SmokesPackCost.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
            SmokesPerPackBox.Text = s.SmokesPerPack.ToString();
            SmokesCurrencyCombo.SelectedIndex = s.SmokesCurrency?.ToUpperInvariant() switch
            {
                "EUR" => 1,
                "USD" => 2,
                "GBP" => 3,
                _ => 0
            };
            NewsAutoRefreshCheck.IsChecked = s.NewsAutoRefreshOnStartup;
            NewsShowImagesCheck.IsChecked = s.NewsShowImages;
            NewsThemeCombo.SelectedIndex = string.Equals(s.NewsReaderTheme, "sepia", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            NewsFontScaleSlider.Value = Math.Clamp(s.NewsReaderFontScale, 0.8, 1.5);
            NewsFontScaleLabel.Text = $"{NewsFontScaleSlider.Value:0.0}x";
            MediumUserBox.Text = s.NewsMediumUsername ?? "";
            MediumListUrlBox.Text = s.NewsMediumReadingListUrl ?? "";
            SubstackUserBox.Text = s.NewsSubstackUsername ?? "";
            PrismEngineCombo.SelectedIndex = s.PrismSearchEngine switch
            {
                "duckduckgo" => 1,
                "brave" => 2,
                "perplexity" => 3,
                _ => 0
            };
            PrismVerticalTabsCheck.IsChecked = s.PrismVerticalTabs;

            // Positron
            PositronUrlBox.Text = s.PositronDaemonUrl;
            PositronTokenBox.Text = s.PositronDaemonToken ?? "";
            PositronModelBox.Text = s.PositronDefaultModel;
            PositronProviderCombo.SelectedIndex = s.PositronDefaultProvider switch
            {
                "gemini" => 1,
                "claude" => 2,
                "ollama" => 3,
                _ => 0
            };
            PositronModeCombo.SelectedIndex = s.PositronDefaultMode switch
            {
                "read-only" => 1,
                "direct" => 2,
                _ => 0
            };

            // Dashboard Card Visibility (12 cards)
            ShowWeatherCheck.IsChecked = DashboardWidgetCatalog.IsVisible(s, DashboardWidgetCatalog.Weather);
            ShowCosmosCheck.IsChecked = DashboardWidgetCatalog.IsVisible(s, DashboardWidgetCatalog.Cosmos);
            ShowNewsCheck.IsChecked = DashboardWidgetCatalog.IsVisible(s, DashboardWidgetCatalog.News);
            ShowHealthCheck.IsChecked = DashboardWidgetCatalog.IsVisible(s, DashboardWidgetCatalog.Health);
            ShowStressCheck.IsChecked = DashboardWidgetCatalog.IsVisible(s, DashboardWidgetCatalog.Stress);
            ShowHabitsCheck.IsChecked = DashboardWidgetCatalog.IsVisible(s, DashboardWidgetCatalog.Habits);
            ShowFinancesCheck.IsChecked = DashboardWidgetCatalog.IsVisible(s, DashboardWidgetCatalog.Finances);
            ShowTagdosCheck.IsChecked = DashboardWidgetCatalog.IsVisible(s, DashboardWidgetCatalog.TagdosNotes);
            ShowPoesisCheck.IsChecked = DashboardWidgetCatalog.IsVisible(s, DashboardWidgetCatalog.Poesis);
            ShowPrismCheck.IsChecked = DashboardWidgetCatalog.IsVisible(s, DashboardWidgetCatalog.Prism);
            ShowPositronCheck.IsChecked = DashboardWidgetCatalog.IsVisible(s, DashboardWidgetCatalog.Positron);
            ShowOrbitCheck.IsChecked = DashboardWidgetCatalog.IsVisible(s, DashboardWidgetCatalog.SystemOrbit);

            // Cosmos Observatory
            CosmosIssCheck.IsChecked = s.CosmosNotifyIssPasses;
            CosmosAuroraCheck.IsChecked = s.CosmosNotifyAurora;
            CosmosPristineCheck.IsChecked = s.CosmosNotifyPristineSky;
            CosmosNasaKeyBox.Text = s.NasaApiKey ?? "";
            CosmosEndpointBox.Text = s.CosmosWeatherEndpoint ?? "";
            CosmosWeatherKeyBox.Text = s.CosmosWeatherApiKey ?? "";

            // Orbit Watch
            WatchSyncFreqCombo.SelectedIndex = s.OrbitWatchSyncFrequency switch
            {
                "15m" => 1,
                "30m" => 2,
                "manual" => 3,
                _ => 0
            };
            HighlightWatchPlatformButtons();
            RenderPairedWatches();
            UpdateOrbitFleetSummary();

            // Smart AI
            BriefingEnabledCheck.IsChecked = s.SmartBriefingEnabled;
            BriefingAutoMorningCheck.IsChecked = s.SmartBriefingAutoMorning;
            BriefingNotifyCheck.IsChecked = s.SmartBriefingNotifications;
            OllamaUrlBox.Text = s.OllamaBaseUrl;
            GeminiKeyBox.Text = s.GeminiApiKey;
            GeminiActiveBadge.IsVisible = !string.IsNullOrWhiteSpace(s.GeminiApiKey);

            // Widgets & Glance
            GlanceTrayClickCheck.IsChecked = s.GlanceOpenOnTrayClick;
            TopBarModeCombo.SelectedIndex = s.TopBarDisplayMode switch
            {
                "monochrome" => 1,
                "weather" => 2,
                "heart_rate" => 3,
                "icon_and_vitals" => 4,
                "icon_and_cosmos" => 5,
                _ => 0
            };
            WidgetsTopmostCheck.IsChecked = s.WidgetsAlwaysOnTop;
            WidgetsLockCheck.IsChecked = s.WidgetsLockPositions;
            BuildWidgetGallery();
            UpdateGnomeExtensionBadge();
            WidgetSnapshotPathText.Text = LinuxWidgetHostService.SnapshotFilePath;

            // Loreen Veil
            LoreenUnlockCheck.IsChecked = s.LoreenVeilUnlocked;
            LoreenEnableCheck.IsChecked = s.LoreenVeilEnabled;
            LoreenTagdosCheck.IsChecked = s.LoreenVeilApplyToTagdos;
            LoreenNotesCheck.IsChecked = s.LoreenVeilApplyToNotes;
            LoreenPoesisCheck.IsChecked = s.LoreenVeilApplyToPoesis;
            LoreenWidgetsCheck.IsChecked = s.LoreenVeilApplyToWidgets;
            UpdateLoreenStatusBadge(s);
            UpdateLoreenPreview();

            // Data & Sync
            CloudSyncEnabledCheck.IsChecked = s.CloudSyncEnabled;
            StoragePathsText.Text =
                $"DB:       {LinuxStoragePaths.DatabasePath}\n" +
                $"Settings: {LinuxStoragePaths.SettingsFilePath}\n" +
                $"Cache:    {LinuxStoragePaths.CacheDir}\n" +
                $"IPC Sock: {LinuxStoragePaths.IpcSocketPath}";
            UpdateSyncStatusSummary(s);

            var desktop = App.Services.GetRequiredService<LinuxDesktopIntegrationService>();
            DesktopIntegrationText.Text = desktop.LastStatus ?? (desktop.IsDesktopFileRegistered
                ? $"Registered {desktop.DesktopFilePath}"
                : "Pending desktop entry registration");
        }
        finally
        {
            _loadingSettings = false;
        }
    }

    public void RefreshAccountSummary()
    {
        var auth = App.Services.GetRequiredService<LinuxAuthService>();
        var s = LinuxSettingsService.Load();
        if (auth.IsAuthenticated)
        {
            var name = auth.CurrentUserDisplayName ?? auth.CurrentUserEmail ?? "User";
            AccountDisplayNameText.Text = name;
            AccountAvatarText.Text = name[..1].ToUpperInvariant();
            AccountProviderDot.Background = new SolidColorBrush(Color.Parse("#00E676"));
            AccountProviderText.Text = "Signed In";
            AccountProviderText.Foreground = new SolidColorBrush(Color.Parse("#34D399"));
            AccountProviderBadge.Background = new SolidColorBrush(Color.Parse("#2200E676"));
            AccountStatusText.Text = $"{auth.CurrentUserEmail}\nUser ID: {auth.CurrentUserId}";
            OpenLoginBtn.IsVisible = false;
            SignOutBtn.IsVisible = true;
            SyncNowBtn.IsVisible = true;
            RefreshAvatarBtn.IsVisible = true;
        }
        else
        {
            AccountDisplayNameText.Text = "Offline / Guest Mode";
            AccountAvatarText.Text = "D";
            AccountProviderDot.Background = new SolidColorBrush(Color.Parse("#F59E0B"));
            AccountProviderText.Text = "Local Only";
            AccountProviderText.Foreground = new SolidColorBrush(Color.Parse("#FBBF24"));
            AccountProviderBadge.Background = new SolidColorBrush(Color.Parse("#22F59E0B"));
            AccountStatusText.Text = "Sign in to enable incremental Supabase sync across your devices.";
            OpenLoginBtn.IsVisible = true;
            SignOutBtn.IsVisible = false;
            SyncNowBtn.IsVisible = false;
            RefreshAvatarBtn.IsVisible = false;
        }
        UpdateSyncStatusSummary(s);
        ApplyAvatar(_avatar.CurrentAvatar);
    }

    private void UpdateSyncStatusSummary(LinuxAppSettings s)
    {
        var auth = App.Services.GetRequiredService<LinuxAuthService>();
        bool online = auth.IsAuthenticated && !App.IsPausedForPower;
        DataSyncPillText.Text = App.IsPausedForPower ? "Paused" : (online ? "Online" : "Offline");
        DataSyncPillText.Foreground = new SolidColorBrush(Color.Parse(online ? "#34D399" : (App.IsPausedForPower ? "#FBBF24" : "#94A3B8")));
        DataSyncPill.Background = new SolidColorBrush(Color.Parse(online ? "#2200E676" : (App.IsPausedForPower ? "#22F59E0B" : "#2264748B")));

        if (s.LastSyncUtc.HasValue)
        {
            var local = s.LastSyncUtc.Value.ToLocalTime();
            var label = $"Last cloud sync: {local:MMM d, HH:mm:ss}";
            AccountLastSyncText.Text = label;
            DataSyncLastText.Text = label;
        }
        else
        {
            AccountLastSyncText.Text = online ? "Cloud sync ready" : "";
            DataSyncLastText.Text = "Connected to local SQLite WAL & Supabase Cloud";
        }
    }

    private void ApplyAvatar(Bitmap? bmp)
    {
        if (bmp != null)
        {
            AccountAvatarImage.Source = bmp;
            AccountAvatarImage.IsVisible = true;
            AccountAvatarText.IsVisible = false;
        }
        else
        {
            AccountAvatarImage.IsVisible = false;
            AccountAvatarText.IsVisible = true;
        }
    }

    private void ApplyAboutLogo(AppUiSkin skin)
    {
        try
        {
            var uri = LinuxSkinManager.GetOrbitIconUri(skin);
            using var stream = AssetLoader.Open(new Uri(uri));
            AboutLogoImage.Source = new Bitmap(stream);
        }
        catch { }
    }

    public void ApplySkin(AppUiSkin skin)
    {
        _skin = skin;
        bool isLcars = skin.IsLcars();
        LcarsHeaderRule.IsVisible = isLcars;
        SettingsHeaderTitle.Text = isLcars ? "SYSTEMS // CONFIG" : "Settings";
        SettingsHeaderSubtitle.Text = isLcars ? "PREFERENCES · ORBIT · COSMOS · AI" : "Preferences, Orbit, Cosmos, Smart AI, Widgets & Diagnostics";
        GlassIntensityPanel.IsVisible = !isLcars;
        LcarsOledBanner.IsVisible = isLcars;
        ApplyAboutLogo(skin);

        var cards = new[]
        {
            AccountCard, AboutCard, StorageCard, SkinCard, NavCard, SfxCard, FeaturesCard, DashCardsCard,
            CosmosCard, OrbitSettingsCard, BriefingSettingsCard, OllamaCard, GeminiCard,
            GlanceSettingsCard, WidgetsCard, GnomeExtCard, LoreenCard,
            DiagCardOs, DiagCardDisplay, DiagCardGpu, DiagCardSqlite, DiagCardDbus, DiagCardHardware, DiagCardReport
        };

        var lp = LcarsPalette.ForSkin(skin);
        if (isLcars)
        {
            LcarsBadge.Background = new SolidColorBrush(lp.Primary);
            LcarsBar.Background = new SolidColorBrush(lp.Accent);
            foreach (var c in cards)
            {
                c.Classes.Remove("glassCard");
                if (!c.Classes.Contains("lcarsCard")) c.Classes.Add("lcarsCard");
                c.BorderBrush = new SolidColorBrush(lp.Primary);
            }
        }
        else
        {
            foreach (var c in cards)
            {
                c.Classes.Remove("lcarsCard");
                if (!c.Classes.Contains("glassCard")) c.Classes.Add("glassCard");
                c.ClearValue(Border.BorderBrushProperty);
            }
        }

        SkinGlassBtn.BorderBrush = new SolidColorBrush(Color.Parse(skin == AppUiSkin.LiquidGlass ? "#00E5FF" : "#26FFFFFF"));
        SkinGlassBtn.BorderThickness = new Thickness(skin == AppUiSkin.LiquidGlass ? 2 : 1);
        SkinClassicBtn.BorderBrush = new SolidColorBrush(Color.Parse(skin == AppUiSkin.LcarsClassic ? "#FF9900" : "#55FF9900"));
        SkinClassicBtn.BorderThickness = new Thickness(skin == AppUiSkin.LcarsClassic ? 2 : 1);
        SkinPicardBtn.BorderBrush = new SolidColorBrush(Color.Parse(skin == AppUiSkin.LcarsPicard ? "#55CCFF" : "#5555CCFF"));
        SkinPicardBtn.BorderThickness = new Thickness(skin == AppUiSkin.LcarsPicard ? 2 : 1);
        RenderSectionTabs();
    }

    private void HighlightGlassIntensity(string? intensity)
    {
        var norm = (intensity ?? "Standard").Trim();
        GlassIntensityValueText.Text = norm;
        void Style(Button b, bool active)
        {
            b.Background = new SolidColorBrush(Color.Parse(active ? "#3300E5FF" : "#14FFFFFF"));
            b.BorderBrush = new SolidColorBrush(Color.Parse(active ? "#8800E5FF" : "#26FFFFFF"));
            b.Foreground = active ? Brushes.White : new SolidColorBrush(Color.Parse("#A8BDD3"));
        }
        Style(GlassSubtleBtn, norm.Equals("Subtle", StringComparison.OrdinalIgnoreCase));
        Style(GlassStandardBtn, norm.Equals("Standard", StringComparison.OrdinalIgnoreCase) || (!norm.Equals("Subtle", StringComparison.OrdinalIgnoreCase) && !norm.Equals("Vibrant", StringComparison.OrdinalIgnoreCase)));
        Style(GlassVibrantBtn, norm.Equals("Vibrant", StringComparison.OrdinalIgnoreCase));
    }

    private void HighlightNavButtons(string style)
    {
        bool sidebar = string.Equals(style, "Sidebar", StringComparison.OrdinalIgnoreCase);
        NavCapsuleBtn.BorderBrush = new SolidColorBrush(Color.Parse(!sidebar ? "#00E5FF" : "#26FFFFFF"));
        NavCapsuleBtn.Background = new SolidColorBrush(Color.Parse(!sidebar ? "#2400E5FF" : "#14FFFFFF"));
        NavSidebarBtn.BorderBrush = new SolidColorBrush(Color.Parse(sidebar ? "#00E5FF" : "#26FFFFFF"));
        NavSidebarBtn.Background = new SolidColorBrush(Color.Parse(sidebar ? "#2400E5FF" : "#14FFFFFF"));
    }

    // ── Device Priority Order (Health) ─────────────────────────────────────

    private async Task BuildDevicePriorityListAsync()
    {
        DevicePriorityPanel.Children.Clear();
        var s = LinuxSettingsService.Load();
        var order = s.HealthDevicePriorityOrder.ToList();
        try
        {
            var sum = await _health.GetDailySummaryAsync(DateTime.Today, forceRefresh: false);
            var detected = sum?.Summary?.Sources?
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList() ?? [];
            foreach (var d in detected)
                if (!order.Contains(d, StringComparer.OrdinalIgnoreCase))
                    order.Add(d);
        }
        catch { }

        if (order.Count == 0)
        {
            DevicePriorityPanel.Children.Add(new TextBlock
            {
                Text = "No wearable sources detected for today yet. Once Health telemetry syncs, you can rank devices here.",
                FontSize = 11.5,
                Foreground = new SolidColorBrush(Color.Parse("#8FA3B8")),
                TextWrapping = TextWrapping.Wrap
            });
            return;
        }

        for (int i = 0; i < order.Count; i++)
        {
            int idx = i;
            var name = order[i];
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto"), ColumnSpacing = 8 };
            row.Children.Add(new TextBlock
            {
                Text = $"#{i + 1}", FontFamily = new FontFamily("monospace"), FontSize = 11, FontWeight = FontWeight.Bold,
                Foreground = new SolidColorBrush(Color.Parse(i == 0 ? "#00E5FF" : "#94A3B8")),
                Width = 26, VerticalAlignment = VerticalAlignment.Center
            });
            var nameTb = new TextBlock { Text = name, FontSize = 12.5, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(nameTb, 1); row.Children.Add(nameTb);

            var up = new Button { Classes = { "pill" }, Content = "↑", Padding = new Thickness(8, 2), FontSize = 11, IsEnabled = i > 0 };
            up.Click += async (_, _) =>
            {
                (order[idx], order[idx - 1]) = (order[idx - 1], order[idx]);
                LinuxSettingsService.Update(st => st.HealthDevicePriorityOrder = order);
                await BuildDevicePriorityListAsync();
            };
            Grid.SetColumn(up, 2); row.Children.Add(up);

            var dn = new Button { Classes = { "pill" }, Content = "↓", Padding = new Thickness(8, 2), FontSize = 11, IsEnabled = i < order.Count - 1 };
            dn.Click += async (_, _) =>
            {
                (order[idx], order[idx + 1]) = (order[idx + 1], order[idx]);
                LinuxSettingsService.Update(st => st.HealthDevicePriorityOrder = order);
                await BuildDevicePriorityListAsync();
            };
            Grid.SetColumn(dn, 3); row.Children.Add(dn);

            DevicePriorityPanel.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(11, 7),
                Background = new SolidColorBrush(Color.Parse("#14FFFFFF")),
                BorderBrush = new SolidColorBrush(Color.Parse("#22FFFFFF")),
                BorderThickness = new Thickness(1),
                Child = row
            });
        }
    }

    private async void OnResetDevicePriorityClick(object? sender, RoutedEventArgs e)
    {
        LinuxSettingsService.Update(s => s.HealthDevicePriorityOrder = []);
        await BuildDevicePriorityListAsync();
    }

    // ── Orbit Paired Watches ───────────────────────────────────────────────

    private void UpdateOrbitFleetSummary()
    {
        var online = _orbit.FleetDevices.Count(d => d.IsOnline);
        OrbitFleetSummaryText.Text = $"Direct-to-Cloud Wearable Link · {online} active Orbit device{(online == 1 ? "" : "s")} online";
    }

    private void RenderPairedWatches()
    {
        PairedWatchesPanel.Children.Clear();
        var list = _orbitWatch.PairedWatches;
        if (list.Count == 0)
        {
            PairedWatchesPanel.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(13, 10),
                Background = new SolidColorBrush(Color.Parse("#0DFFFFFF")),
                BorderBrush = new SolidColorBrush(Color.Parse("#1AFFFFFF")),
                BorderThickness = new Thickness(1),
                Child = new TextBlock
                {
                    Text = "No smartwatches linked yet. Open DayOne Orbit on your watch to see its 6-digit PIN and link below.",
                    FontSize = 11.5, Foreground = new SolidColorBrush(Color.Parse("#94A3B8")), TextWrapping = TextWrapping.Wrap
                }
            });
            return;
        }

        foreach (var w in list)
        {
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 12 };
            g.Children.Add(new Border
            {
                Width = 34, Height = 34, CornerRadius = new CornerRadius(17),
                Background = new SolidColorBrush(Color.Parse("#2200E5FF")),
                Child = VectorIcons.CreateStrokeIcon(VectorIcons.Watch, 16, new SolidColorBrush(Color.Parse("#00E5FF")), 1.8)
            });

            var meta = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 1 };
            meta.Children.Add(new TextBlock { Text = $"{w.DeviceName}  ·  {w.Platform}", FontSize = 13, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White });
            meta.Children.Add(new TextBlock
            {
                Text = w.PairedAt.HasValue ? $"Paired {w.PairedAt.Value.ToLocalTime():MMM d, yyyy HH:mm}" : "Active cloud link",
                FontSize = 10.5, Foreground = new SolidColorBrush(Color.Parse("#94A3B8"))
            });
            Grid.SetColumn(meta, 1); g.Children.Add(meta);

            var unpair = new Button
            {
                Classes = { "pill" }, Content = "Unpair", Padding = new Thickness(11, 4), FontSize = 11,
                Background = new SolidColorBrush(Color.Parse("#24FF453A")), Foreground = new SolidColorBrush(Color.Parse("#FF9E98"))
            };
            var wid = w.Id;
            unpair.Click += async (_, _) =>
            {
                var (_, msg) = await _orbitWatch.UnpairWatchAsync(wid);
                WatchPairStatusText.Text = msg;
            };
            Grid.SetColumn(unpair, 2); g.Children.Add(unpair);

            PairedWatchesPanel.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(12, 9),
                Background = new SolidColorBrush(Color.Parse("#14FFFFFF")),
                BorderBrush = new SolidColorBrush(Color.Parse("#22FFFFFF")),
                BorderThickness = new Thickness(1),
                Child = g
            });
        }
    }

    private void HighlightWatchPlatformButtons()
    {
        bool ios = _selectedWatchPlatform == "watchOS";
        WatchOsBtn.Background = new SolidColorBrush(Color.Parse(ios ? "#3300E5FF" : "#14FFFFFF"));
        WatchOsBtn.BorderBrush = new SolidColorBrush(Color.Parse(ios ? "#8800E5FF" : "#26FFFFFF"));
        WearOsBtn.Background = new SolidColorBrush(Color.Parse(!ios ? "#3300E5FF" : "#14FFFFFF"));
        WearOsBtn.BorderBrush = new SolidColorBrush(Color.Parse(!ios ? "#8800E5FF" : "#26FFFFFF"));
    }

    private void OnSelectWatchOsClick(object? sender, RoutedEventArgs e) { _selectedWatchPlatform = "watchOS"; HighlightWatchPlatformButtons(); }
    private void OnSelectWearOsClick(object? sender, RoutedEventArgs e) { _selectedWatchPlatform = "wearOS"; HighlightWatchPlatformButtons(); }
    private async void OnRefreshWatchesClick(object? sender, RoutedEventArgs e) { await _orbitWatch.LoadPairedWatchesAsync(); }
    private void OnOpenOrbitClick(object? sender, RoutedEventArgs e) => OpenOrbitRequested?.Invoke();

    private async void OnLinkWatchClick(object? sender, RoutedEventArgs e)
    {
        LinkWatchBtn.IsEnabled = false;
        WatchPairStatusText.Text = "Linking smartwatch...";
        try
        {
            var (ok, msg) = await _orbitWatch.PairWatchAsync(WatchPinBox.Text ?? "", _selectedWatchPlatform);
            WatchPairStatusText.Text = msg;
            WatchPairStatusText.Foreground = new SolidColorBrush(Color.Parse(ok ? "#34D399" : "#FF9E98"));
            if (ok) WatchPinBox.Text = "";
        }
        finally { LinkWatchBtn.IsEnabled = true; }
    }

    private void OnWatchSyncFreqChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_loadingSettings) return;
        var freq = (WatchSyncFreqCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "realtime";
        LinuxSettingsService.Update(s => s.OrbitWatchSyncFrequency = freq);
    }

    // ── Loreen Script Codex ────────────────────────────────────────────────

    private void BuildLoreenCodex()
    {
        LoreenCodexGrid.Children.Clear();
        var loreenFont = Application.Current?.Resources["LoreenFont"] as FontFamily;
        var chars = "ABCDEFGHIJKLMNOPQRSTUVWXYZĂÂÎȘȚ".ToCharArray();
        foreach (var ch in chars)
        {
            var cell = new Border
            {
                Width = 52, Height = 54, Margin = new Thickness(0, 0, 6, 6),
                CornerRadius = new CornerRadius(9),
                Background = new SolidColorBrush(Color.Parse("#14FFFFFF")),
                BorderBrush = new SolidColorBrush(Color.Parse("#22FFFFFF")),
                BorderThickness = new Thickness(1),
                Child = new StackPanel
                {
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Spacing = 1,
                    Children =
                    {
                        new TextBlock { Text = ch.ToString(), FontSize = 20, FontFamily = loreenFont ?? FontFamily.Default, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center },
                        new TextBlock { Text = ch.ToString(), FontSize = 9.5, FontFamily = new FontFamily("monospace"), Foreground = new SolidColorBrush(Color.Parse("#94A3B8")), HorizontalAlignment = HorizontalAlignment.Center }
                    }
                }
            };
            LoreenCodexGrid.Children.Add(cell);
        }
    }

    private void OnToggleLoreenCodexClick(object? sender, RoutedEventArgs e)
    {
        LoreenCodexCard.IsVisible = !LoreenCodexCard.IsVisible;
        LoreenCodexToggleBtn.Content = LoreenCodexCard.IsVisible ? "Codex Reference ▴" : "Codex Reference ▾";
    }

    private void OnRelockLoreenClick(object? sender, RoutedEventArgs e)
    {
        LinuxSettingsService.Update(s =>
        {
            s.LoreenVeilUnlocked = false;
            s.LoreenVeilEnabled = false;
        });
        LoadSettingsIntoControls();
        LoreenStateChanged?.Invoke();
    }

    private void UpdateLoreenStatusBadge(LinuxAppSettings s)
    {
        if (!s.LoreenVeilUnlocked)
        {
            LoreenStatusText.Text = "Locked";
            LoreenStatusText.Foreground = new SolidColorBrush(Color.Parse("#C4B5FD"));
            LoreenStatusPill.Background = new SolidColorBrush(Color.Parse("#22AF52DE"));
        }
        else if (s.LoreenVeilEnabled)
        {
            LoreenStatusText.Text = "Active";
            LoreenStatusText.Foreground = new SolidColorBrush(Color.Parse("#34D399"));
            LoreenStatusPill.Background = new SolidColorBrush(Color.Parse("#2200E676"));
        }
        else
        {
            LoreenStatusText.Text = "Ready";
            LoreenStatusText.Foreground = new SolidColorBrush(Color.Parse("#00E5FF"));
            LoreenStatusPill.Background = new SolidColorBrush(Color.Parse("#2200E5FF"));
        }
    }

    // ── Smart AI / Ollama ──────────────────────────────────────────────────

    private async Task ProbeOllamaAsync()
    {
        OllamaStatusText.Text = "Probing Ollama daemon...";
        var st = await _localAi.ProbeOllamaAsync();
        OllamaStatusDot.Fill = new SolidColorBrush(Color.Parse(st.IsOnline ? "#00E676" : "#F59E0B"));
        OllamaStatusText.Text = st.Summary;
        _loadingSettings = true;
        try
        {
            OllamaModelCombo.ItemsSource = st.Models;
            if (!string.IsNullOrWhiteSpace(st.ActiveModel))
                OllamaModelCombo.SelectedItem = st.ActiveModel;
        }
        finally { _loadingSettings = false; }
    }

    private async Task PullModelAsync(string modelName)
    {
        if (_pullInProgress) return;
        _pullInProgress = true;
        SetPullButtonsEnabled(false);
        _pullCts?.Cancel();
        _pullCts?.Dispose();
        _pullCts = new CancellationTokenSource();
        OllamaPullStatusText.Text = $"Starting pull for {modelName}...";
        try
        {
            var (ok, msg) = await _localAi.PullModelAsync(
                modelName,
                p => Dispatcher.UIThread.Post(() => OllamaPullStatusText.Text = p),
                _pullCts.Token);
            OllamaPullStatusText.Text = ok ? $"OK: {msg}" : msg;
            await ProbeOllamaAsync();
        }
        catch (Exception ex) { OllamaPullStatusText.Text = $"Pull failed: {ex.Message}"; }
        finally
        {
            _pullInProgress = false;
            SetPullButtonsEnabled(true);
            _pullCts?.Dispose();
            _pullCts = null;
        }
    }

    private void SetPullButtonsEnabled(bool enabled)
    {
        PullLlamaBtn.IsEnabled = enabled;
        PullQwenBtn.IsEnabled = enabled;
        PullGemmaBtn.IsEnabled = enabled;
        CancelPullBtn.IsVisible = !enabled;
    }

    private void OnCancelPullClick(object? sender, RoutedEventArgs e) => _pullCts?.Cancel();

    // ── Diagnostics & Data ─────────────────────────────────────────────────

    public async Task RefreshDiagnosticsAsync(double lastFps = 0, double lastFrameMs = 0, string webViewStatus = "Lazy / idle")
    {
        DiagStatusText.Text = "Probing system...";
        var snap = await LinuxDiagnosticsService.CaptureAsync();
        var top = TopLevel.GetTopLevel(this);
        var scaling = top?.RenderScaling ?? 1.0;
        var dip = top?.Bounds.Size ?? new Size(1120, 780);
        var px = new PixelSize((int)Math.Round(dip.Width * scaling), (int)Math.Round(dip.Height * scaling));

        DiagOsText.Text =
            $"OS: {snap.OsPrettyName}\nID/Ver: {snap.OsId} {snap.OsVersion}\nKernel: {snap.KernelRelease}\nArch: {snap.Architecture}\nRuntime: {snap.DotNetVersion}\nglibc: {snap.GlibcVersion}";
        DiagDisplayText.Text =
            $"Session: {snap.SessionType} ({snap.CurrentDesktop})\nWAYLAND_DISPLAY: {snap.WaylandDisplay}\nDISPLAY: {snap.X11Display}\nBackend: {snap.ActiveBackend}\nScaling: {scaling:0.00}x ({px.Width}×{px.Height} px)";
        DiagGpuText.Text =
            $"{(snap.Gpus.Count > 0 ? string.Join("\n", snap.Gpus) : "None detected")}\nNVIDIA: {snap.NvidiaDriver}\nVulkan ICDs: {snap.VulkanIcdCount}\nDMABUF: {snap.WebKitDmabufEnv} ({snap.GpuGuardStatus})\nWebKitGTK 4.1={YesNo(snap.HasWebKit41)} · 6.0={YesNo(snap.HasWebKit60)} · WPE={YesNo(snap.HasWpeWebKit)}";
        DiagSqliteText.Text =
            $"DB: {snap.SqlitePath}\nJournal: {snap.SqliteJournalMode} · quick_check: {snap.SqliteQuickCheck}\nRound-trip: {snap.SqliteRoundTripMs:0.00} ms\nOllama (:11434): {snap.OllamaStatus}\nPositron (:19850): {snap.PositronStatus}";
        DiagDbusText.Text =
            $"Session Bus: {YesNo(snap.SessionBusConnected)} · System Bus: {YesNo(snap.SystemBusConnected)}\n" +
            $"Notifications: {YesNo(snap.HasNotifications)} (GNOME Banners={snap.GnomeBannersSetting})\n" +
            $"Keyring: {YesNo(snap.HasSecretsKeyring)} · ScreenSaver: {YesNo(snap.HasScreenSaver)} · Tray: {YesNo(snap.HasStatusNotifierTray)}\n" +
            $"UPower: {YesNo(snap.HasUPower)} · login1: {YesNo(snap.HasLogin1)} · Avahi: {YesNo(snap.HasAvahi)}";
        DiagHardwareText.Text =
            $"Battery: {snap.BatterySummary}\nAudio: {snap.AudioVolumeSummary}\nMPRIS2: {(snap.ActiveMprisPlayers.Count == 0 ? "none active" : string.Join(", ", snap.ActiveMprisPlayers))}";

        var skin = App.Services.GetRequiredService<LinuxSkinManager>().CurrentSkin;
        ReportTextBox.Text = LinuxDiagnosticsService.FormatReport(snap, scaling, px, dip, lastFps, lastFrameMs, skin.ToString(), webViewStatus);
        DiagStatusText.Text = $"Updated {DateTime.Now:HH:mm:ss}";
    }

    private static string YesNo(bool v) => v ? "YES" : "NO";

    // ── Event Handlers ─────────────────────────────────────────────────────

    private void OnBackClick(object? sender, RoutedEventArgs e) => NavigateBackRequested?.Invoke();
    private void OnOpenLoginClick(object? sender, RoutedEventArgs e) => OpenLoginRequested?.Invoke();
    private void OnSyncNowClick(object? sender, RoutedEventArgs e) => SyncNowRequested?.Invoke();
    private void OnCustomizeDashboardClick(object? sender, RoutedEventArgs e) => CustomizeDashboardRequested?.Invoke();

    private async void OnRefreshAvatarClick(object? sender, RoutedEventArgs e)
    {
        try { await _avatar.RefreshAvatarAsync(force: true); }
        catch (Exception ex) { AccountStatusText.Text = $"Avatar refresh warning: {ex.Message}"; }
    }

    private async void OnSignOutClick(object? sender, RoutedEventArgs e)
    {
        if (!_signOutArmed)
        {
            _signOutArmed = true;
            SignOutBtn.Content = "Confirm Sign Out?";
            _signOutResetTimer?.Stop();
            _signOutResetTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
            _signOutResetTimer.Tick += (_, _) => { _signOutArmed = false; SignOutBtn.Content = "Sign Out"; _signOutResetTimer?.Stop(); };
            _signOutResetTimer.Start();
            return;
        }
        _signOutResetTimer?.Stop();
        _signOutArmed = false;
        SignOutBtn.Content = "Sign Out";
        LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Back);
        try
        {
            await App.Services.GetRequiredService<LinuxAuthService>().SignOutAsync();
            _avatar.ClearAvatar();
            RefreshAccountSummary();
            SignedOut?.Invoke();
        }
        catch (Exception ex) { AccountStatusText.Text = $"Sign out warning: {ex.Message}"; }
    }

    private void OnCloudSyncPrefChanged(object? sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        LinuxSettingsService.Update(s => s.CloudSyncEnabled = CloudSyncEnabledCheck.IsChecked == true);
    }

    private void OnClearCacheClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            long freed = 0;
            if (Directory.Exists(LinuxStoragePaths.CacheDir))
            {
                foreach (var file in Directory.GetFiles(LinuxStoragePaths.CacheDir, "*.*", SearchOption.AllDirectories))
                {
                    try { var len = new FileInfo(file).Length; File.Delete(file); freed += len; } catch { }
                }
            }
            DataActionStatusText.Text = $"Cleared local cache ({freed / 1024.0:0.0} KB freed).";
        }
        catch (Exception ex) { DataActionStatusText.Text = $"Cache clear warning: {ex.Message}"; }
    }

    private void OnResetDefaultsClick(object? sender, RoutedEventArgs e)
    {
        if (!_resetArmed)
        {
            _resetArmed = true;
            ResetDefaultsBtn.Content = "Click Again to Reset All";
            _resetArmTimer?.Stop();
            _resetArmTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
            _resetArmTimer.Tick += (_, _) => { _resetArmed = false; ResetDefaultsBtn.Content = "Reset All Settings to Defaults"; _resetArmTimer?.Stop(); };
            _resetArmTimer.Start();
            return;
        }
        _resetArmTimer?.Stop();
        _resetArmed = false;
        ResetDefaultsBtn.Content = "Reset All Settings to Defaults";
        LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Alert);
        LinuxSettingsService.ResetToDefaults();
        App.Services.GetRequiredService<LinuxSkinManager>().SetSkin(AppUiSkin.LiquidGlass);
        LoadSettingsIntoControls();
        DataActionStatusText.Text = "All settings restored to factory defaults.";
        SettingsResetRequested?.Invoke();
    }

    private void OnCloseToTrayChanged(object? sender, RoutedEventArgs e) { if (!_loadingSettings) LinuxSettingsService.Update(s => s.CloseToTray = CloseToTrayCheck.IsChecked == true); }

    private void OnLaunchAtLoginChanged(object? sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        var enabled = LaunchAtLoginCheck.IsChecked == true;
        var (ok, msg) = _desktopIntegration.SetLaunchAtLogin(enabled);
        DesktopIntegrationText.Text = msg;
        LaunchStatusDot.Fill = new SolidColorBrush(Color.Parse(enabled && ok ? "#00E676" : "#64748B"));
        if (ok) LinuxSettingsService.Update(s => s.LaunchAtLogin = enabled);
    }

    private void OnSkinGlassClick(object? sender, RoutedEventArgs e) => App.Services.GetRequiredService<LinuxSkinManager>().SetSkin(AppUiSkin.LiquidGlass);
    private void OnSkinClassicClick(object? sender, RoutedEventArgs e) { App.Services.GetRequiredService<LinuxSkinManager>().SetSkin(AppUiSkin.LcarsClassic); LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Engage); }
    private void OnSkinPicardClick(object? sender, RoutedEventArgs e) { App.Services.GetRequiredService<LinuxSkinManager>().SetSkin(AppUiSkin.LcarsPicard); LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Engage); }

    private void SetGlassIntensity(string level)
    {
        LinuxSettingsService.Update(s => s.GlassIntensity = level);
        HighlightGlassIntensity(level);
        PreferencesChanged?.Invoke();
    }
    private void OnGlassSubtleClick(object? sender, RoutedEventArgs e) => SetGlassIntensity("Subtle");
    private void OnGlassStandardClick(object? sender, RoutedEventArgs e) => SetGlassIntensity("Standard");
    private void OnGlassVibrantClick(object? sender, RoutedEventArgs e) => SetGlassIntensity("Vibrant");

    private void OnSyncIconChanged(object? sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        LinuxSettingsService.Update(s => s.SyncAppIconWithSkin = SyncIconCheck.IsChecked == true);
        var sm = App.Services.GetRequiredService<LinuxSkinManager>();
        sm.SyncDesktopIconPreference();
        if (Application.Current is App app) app.UpdateTrayIconForSkin(sm.CurrentSkin);
        PreferencesChanged?.Invoke();
    }

    private void OnNavCapsuleClick(object? sender, RoutedEventArgs e) { LinuxSettingsService.Update(s => s.NavStyle = "FloatingCapsule"); HighlightNavButtons("FloatingCapsule"); LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Tab); NavStyleChanged?.Invoke("FloatingCapsule"); }
    private void OnNavSidebarClick(object? sender, RoutedEventArgs e) { LinuxSettingsService.Update(s => s.NavStyle = "Sidebar"); HighlightNavButtons("Sidebar"); LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Tab); NavStyleChanged?.Invoke("Sidebar"); }

    private void OnLcarsDisplayChanged(object? sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        LinuxSettingsService.Update(s =>
        {
            s.LcarsPanelCodesEnabled = LcarsCodesCheck.IsChecked == true;
            s.LcarsCommandDeckEnabled = LcarsDeckCheck.IsChecked == true;
        });
        DashboardVisibilityChanged?.Invoke();
        PreferencesChanged?.Invoke();
    }

    private void OnLcarsSfxChanged(object? sender, RoutedEventArgs e) { if (!_loadingSettings) LinuxSettingsService.Update(s => s.LcarsSoundEffectsEnabled = LcarsSfxCheck.IsChecked == true); }
    private void OnLcarsSfxCatChanged(object? sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        LinuxSettingsService.Update(s =>
        {
            s.LcarsSoundNavEnabled = LcarsSfxNavCheck.IsChecked == true;
            s.LcarsSoundActionsEnabled = LcarsSfxActionsCheck.IsChecked == true;
            s.LcarsSoundAlertsEnabled = LcarsSfxAlertsCheck.IsChecked == true;
        });
    }
    private void OnLcarsVolumeChanged(object? sender, Avalonia.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        if (_loadingSettings) return;
        LcarsVolumePctText.Text = $"{Math.Round(e.NewValue * 100):0}%";
        LinuxSettingsService.Update(s => s.LcarsSoundVolume = e.NewValue);
    }

    private void OnCueTapClick(object? sender, RoutedEventArgs e) => LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Tap, forcePreview: true);
    private void OnCueTabClick(object? sender, RoutedEventArgs e) => LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Tab, forcePreview: true);
    private void OnCueConfirmClick(object? sender, RoutedEventArgs e) => LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Confirm, forcePreview: true);
    private void OnCueBackClick(object? sender, RoutedEventArgs e) => LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Back, forcePreview: true);
    private void OnCueScanClick(object? sender, RoutedEventArgs e) => LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Scan, forcePreview: true);
    private void OnCueEngageClick(object? sender, RoutedEventArgs e) => LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Engage, forcePreview: true);
    private void OnCueAlertClick(object? sender, RoutedEventArgs e) => LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Alert, forcePreview: true);

    private void OnWorkspacePrefChanged(object? sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        bool dual = DualPaneCheck.IsChecked == true;
        LinuxSettingsService.Update(s => s.UseDualPaneWorkspace = dual);
        DualPaneChanged?.Invoke(dual);
    }

    private void OnFeaturePrefChanged(object? sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        LinuxSettingsService.Update(s =>
        {
            s.WeatherAlwaysAutoLocation = WeatherAutoLocCheck.IsChecked == true;
            s.HabitsRemindersEnabled = HabitsRemindersCheck.IsChecked == true;
            s.NewsAutoRefreshOnStartup = NewsAutoRefreshCheck.IsChecked == true;
            s.NewsShowImages = NewsShowImagesCheck.IsChecked == true;
            s.PrismVerticalTabs = PrismVerticalTabsCheck.IsChecked == true;
        });
        PreferencesChanged?.Invoke();
    }

    private void OnSleepTargetChanged(object? sender, Avalonia.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        if (_loadingSettings) return;
        var hours = Math.Round(SleepTargetSlider.Value * 2.0) / 2.0;
        SleepTargetLabel.Text = $"{hours:0.0}h";
        LinuxSettingsService.Update(s => s.HealthSleepTargetHours = hours);
    }

    private void OnHabitsTargetChanged(object? sender, Avalonia.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        if (_loadingSettings) return;
        var water = Math.Round(WaterTargetSlider.Value, 2);
        var smokes = Math.Round(SmokesBaselineSlider.Value, 0);
        WaterTargetLabel.Text = $"{water:0.00} L / day";
        SmokesBaselineLabel.Text = $"{smokes:0} / day";
        LinuxSettingsService.Update(s => { s.HabitsWaterTargetLiters = water; s.HabitsSmokesBaseline = smokes; });

        _goalSaveTimer ??= new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
        _goalSaveTimer.Stop();
        _goalSaveTimer.Tick -= OnPersistHabitsGoalsTick;
        _goalSaveTimer.Tick += OnPersistHabitsGoalsTick;
        _goalSaveTimer.Start();
    }

    private async void OnPersistHabitsGoalsTick(object? sender, EventArgs e)
    {
        _goalSaveTimer?.Stop();
        try
        {
            var s = LinuxSettingsService.Load();
            await _habits.UpdateGoalAsync("water", Math.Round(s.HabitsWaterTargetLiters * 1000.0), "ml");
            await _habits.UpdateGoalAsync("smokes", Math.Max(1, Math.Round(s.HabitsSmokesBaseline)), "unit");
            PreferencesChanged?.Invoke();
        }
        catch (Exception ex) { Console.Error.WriteLine($"[Settings] Goal sync warning: {ex.Message}"); }
    }

    private void OnSaveSmokesEconomicsClick(object? sender, RoutedEventArgs e)
    {
        var costText = (SmokesPackCostBox.Text ?? "").Trim().Replace(',', '.');
        var cost = double.TryParse(costText, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var c) && c > 0 ? c : 26.50;
        var perPack = int.TryParse((SmokesPerPackBox.Text ?? "").Trim(), out var pp) && pp > 0 ? pp : 20;
        var currency = (SmokesCurrencyCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "RON";
        LinuxSettingsService.Update(s => { s.SmokesPackCost = cost; s.SmokesPerPack = perPack; s.SmokesCurrency = currency; });
        PreferencesChanged?.Invoke();
    }

    private void OnSaveNewsAccountsClick(object? sender, RoutedEventArgs e)
    {
        LinuxSettingsService.Update(s =>
        {
            var mu = (MediumUserBox.Text ?? "").Trim().TrimStart('@');
            var ml = (MediumListUrlBox.Text ?? "").Trim();
            var su = (SubstackUserBox.Text ?? "").Trim().TrimStart('@');
            s.NewsMediumUsername = string.IsNullOrEmpty(mu) ? null : mu;
            s.NewsMediumReadingListUrl = string.IsNullOrEmpty(ml) ? null : ml;
            s.NewsSubstackUsername = string.IsNullOrEmpty(su) ? null : su;
        });
        PreferencesChanged?.Invoke();
    }

    private void OnDisconnectNewsAccountsClick(object? sender, RoutedEventArgs e)
    {
        MediumUserBox.Text = "";
        MediumListUrlBox.Text = "";
        SubstackUserBox.Text = "";
        OnSaveNewsAccountsClick(sender, e);
    }

    private async void OnSavePositronClick(object? sender, RoutedEventArgs e)
    {
        var url = string.IsNullOrWhiteSpace(PositronUrlBox.Text) ? "http://127.0.0.1:19850" : PositronUrlBox.Text.Trim();
        var tok = (PositronTokenBox.Text ?? "").Trim();
        var prov = (PositronProviderCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "antigravity";
        var model = string.IsNullOrWhiteSpace(PositronModelBox.Text) ? "gemini-3-pro" : PositronModelBox.Text.Trim();
        var mode = (PositronModeCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "safe-worktree";
        LinuxSettingsService.Update(s =>
        {
            s.PositronDaemonUrl = url;
            s.PositronDaemonToken = string.IsNullOrEmpty(tok) ? null : tok;
            s.PositronDefaultProvider = prov;
            s.PositronDefaultModel = model;
            s.PositronDefaultMode = mode;
        });
        PositronStatusText.Text = "Saved Positron config. Testing daemon...";
        try
        {
            await _positron.RefreshAsync();
            PositronStatusText.Text = _positron.LanConnected ? $"Connected to {url}" : $"Saved (daemon currently {_positron.ConnectionLabel}).";
        }
        catch (Exception ex) { PositronStatusText.Text = $"Saved (probe: {ex.Message})"; }
    }

    private void OnCosmosPrefChanged(object? sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        LinuxSettingsService.Update(s =>
        {
            s.CosmosNotifyIssPasses = CosmosIssCheck.IsChecked == true;
            s.CosmosNotifyAurora = CosmosAuroraCheck.IsChecked == true;
            s.CosmosNotifyPristineSky = CosmosPristineCheck.IsChecked == true;
        });
    }

    private void OnSaveCosmosKeysClick(object? sender, RoutedEventArgs e)
    {
        LinuxSettingsService.Update(s =>
        {
            var nk = (CosmosNasaKeyBox.Text ?? "").Trim();
            var ep = (CosmosEndpointBox.Text ?? "").Trim();
            var wk = (CosmosWeatherKeyBox.Text ?? "").Trim();
            s.NasaApiKey = string.IsNullOrEmpty(nk) ? null : nk;
            s.CosmosWeatherEndpoint = string.IsNullOrEmpty(ep) ? null : ep;
            s.CosmosWeatherApiKey = string.IsNullOrEmpty(wk) ? null : wk;
        });
        CosmosSaveBtn.Content = "Saved ✓";
        var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        t.Tick += (_, _) => { CosmosSaveBtn.Content = "Save Keys"; t.Stop(); };
        t.Start();
    }

    private void OnNewsFontScaleChanged(object? sender, Avalonia.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        if (_loadingSettings) return;
        var scale = Math.Round(NewsFontScaleSlider.Value, 1);
        NewsFontScaleLabel.Text = $"{scale:0.0}x";
        LinuxSettingsService.Update(s => s.NewsReaderFontScale = scale);
        PreferencesChanged?.Invoke();
    }

    private void OnWorkspaceComboChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_loadingSettings) return;
        var units = (WeatherUnitsCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "metric";
        var theme = (NewsThemeCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "dark";
        var eng = (PrismEngineCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "google";
        LinuxSettingsService.Update(s => { s.UnitSystem = units; s.NewsReaderTheme = theme; s.PrismSearchEngine = eng; });
        PreferencesChanged?.Invoke();
    }

    private void OnDashboardVisibilityChanged(object? sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        LinuxSettingsService.Update(s =>
        {
            DashboardWidgetCatalog.ApplyLegacyFlagChange(s, DashboardWidgetCatalog.Weather, ShowWeatherCheck.IsChecked == true);
            DashboardWidgetCatalog.ApplyLegacyFlagChange(s, DashboardWidgetCatalog.Cosmos, ShowCosmosCheck.IsChecked == true);
            DashboardWidgetCatalog.ApplyLegacyFlagChange(s, DashboardWidgetCatalog.News, ShowNewsCheck.IsChecked == true);
            DashboardWidgetCatalog.ApplyLegacyFlagChange(s, DashboardWidgetCatalog.Health, ShowHealthCheck.IsChecked == true);
            DashboardWidgetCatalog.ApplyLegacyFlagChange(s, DashboardWidgetCatalog.Stress, ShowStressCheck.IsChecked == true);
            DashboardWidgetCatalog.ApplyLegacyFlagChange(s, DashboardWidgetCatalog.Habits, ShowHabitsCheck.IsChecked == true);
            DashboardWidgetCatalog.ApplyLegacyFlagChange(s, DashboardWidgetCatalog.Finances, ShowFinancesCheck.IsChecked == true);
            DashboardWidgetCatalog.ApplyLegacyFlagChange(s, DashboardWidgetCatalog.TagdosNotes, ShowTagdosCheck.IsChecked == true);
            DashboardWidgetCatalog.ApplyLegacyFlagChange(s, DashboardWidgetCatalog.Poesis, ShowPoesisCheck.IsChecked == true);
            DashboardWidgetCatalog.ApplyLegacyFlagChange(s, DashboardWidgetCatalog.Prism, ShowPrismCheck.IsChecked == true);
            DashboardWidgetCatalog.ApplyLegacyFlagChange(s, DashboardWidgetCatalog.Positron, ShowPositronCheck.IsChecked == true);
            DashboardWidgetCatalog.ApplyLegacyFlagChange(s, DashboardWidgetCatalog.SystemOrbit, ShowOrbitCheck.IsChecked == true);
        });
        DashboardVisibilityChanged?.Invoke();
    }

    private void OnBriefingPrefChanged(object? sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        LinuxSettingsService.Update(s =>
        {
            s.SmartBriefingEnabled = BriefingEnabledCheck.IsChecked == true;
            s.SmartBriefingAutoMorning = BriefingAutoMorningCheck.IsChecked == true;
            s.SmartBriefingNotifications = BriefingNotifyCheck.IsChecked == true;
        });
        DashboardVisibilityChanged?.Invoke();
    }

    private async void OnPreviewBriefingClick(object? sender, RoutedEventArgs e) => OpenBriefingRequested?.Invoke();
    private async void OnProbeOllamaClick(object? sender, RoutedEventArgs e) { try { await ProbeOllamaAsync(); } catch { } }
    private async void OnPullLlamaClick(object? sender, RoutedEventArgs e) => await PullModelAsync("llama3.2:3b");
    private async void OnPullQwenClick(object? sender, RoutedEventArgs e) => await PullModelAsync("qwen2.5:3b");
    private async void OnPullGemmaClick(object? sender, RoutedEventArgs e) => await PullModelAsync("gemma3:4b");

    private void OnOllamaModelChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_loadingSettings) return;
        var model = OllamaModelCombo.SelectedItem?.ToString();
        if (!string.IsNullOrWhiteSpace(model))
            LinuxSettingsService.Update(s => s.OllamaPreferredModel = model);
    }

    private void OnSaveAiSettingsClick(object? sender, RoutedEventArgs e)
    {
        var url = string.IsNullOrWhiteSpace(OllamaUrlBox.Text) ? "http://127.0.0.1:11434" : OllamaUrlBox.Text.Trim();
        var key = GeminiKeyBox.Text?.Trim() ?? "";
        LinuxSettingsService.Update(s => { s.OllamaBaseUrl = url; s.GeminiApiKey = key; });
        GeminiActiveBadge.IsVisible = !string.IsNullOrWhiteSpace(key);
        OllamaPullStatusText.Text = "Saved AI endpoint & key settings.";
    }

    // Widgets & Glance
    private void OnOpenGlanceClick(object? sender, RoutedEventArgs e) => (Application.Current as App)?.ShowGlanceWindow();

    private void OnTopBarModeChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_loadingSettings) return;
        var mode = (TopBarModeCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "icon_and_weather";
        LinuxSettingsService.Update(s => s.TopBarDisplayMode = mode);
    }

    private void OnWidgetPrefChanged(object? sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        bool trayGlance = GlanceTrayClickCheck.IsChecked == true;
        bool top = WidgetsTopmostCheck.IsChecked == true;
        bool locked = WidgetsLockCheck.IsChecked == true;
        LinuxSettingsService.Update(s => s.GlanceOpenOnTrayClick = trayGlance);
        _widgets.UpdateOptions(top, locked);
    }

    private void BuildWidgetGallery()
    {
        WidgetGalleryPanel.Children.Clear();
        (string Kind, string Icon, string Title, string Sub, string Hex)[] catalog =
        [
            ("combined", VectorIcons.Sparkles, "Executive Brief", "4-metric matrix + TagDoS & Moon", "#00E5FF"),
            ("bubbles", VectorIcons.Drop, "Hydration & Bubbles", "Stratified wave orb + quick logs", "#38BDF8"),
            ("smokes", VectorIcons.Wind, "Smokes & Lungs", "Anatomical lungs + Cig/Heat/Breathe", "#FB7185"),
            ("tagdos", VectorIcons.Tagdos, "TagDoS Focus", "Interactive pills with ✓ complete", "#AF52DE"),
            ("weather", VectorIcons.Cloud, "Weather", "Temp, H/L & 5-slot hourly forecast", "#38BDF8"),
            ("cosmos", VectorIcons.Moon, "Night Sky Cosmos", "Vector moon disc, Bortle & Sky Score", "#FDE047"),
            ("money", VectorIcons.Wallet, "Money & Net Worth", "RON/EUR net worth + cashflow bar", "#10B981"),
            ("readiness", VectorIcons.Heart, "Readiness", "Score ring + Recovery/Sleep/Body", "#00E676"),
            ("sleep", VectorIcons.Moon, "Sleep", "Score ring + Deep/REM/Light stages", "#818CF8"),
            ("stress", VectorIcons.Heart, "Stress & HRV", "Balance gauge + Breathe shortcut", "#A78BFA"),
            ("poesis", VectorIcons.BookOpen, "Personal Log (Poesis)", "Latest verse or journal reflection", "#C4B5FD")
        ];

        foreach (var item in catalog)
        {
            var placement = _widgets.GetWidgetPlacement(item.Kind);
            var enabled = _widgets.IsWidgetEnabled(item.Kind);
            var curSize = placement.Size is "Small" or "Large" ? placement.Size : "Medium";
            var accent = Color.Parse(item.Hex);

            var card = new Border
            {
                Width = 266,
                Margin = new Thickness(0, 0, 10, 10),
                Padding = new Thickness(12, 10),
                CornerRadius = new CornerRadius(14),
                Background = new SolidColorBrush(Color.Parse(enabled ? "#2000E5FF" : "#12FFFFFF")),
                BorderBrush = new SolidColorBrush(enabled ? accent : Color.Parse("#22FFFFFF")) { Opacity = enabled ? 0.65 : 1.0 },
                BorderThickness = new Thickness(1)
            };

            var stack = new StackPanel { Spacing = 8 };
            var top = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 8 };
            top.Children.Add(new Border
            {
                Width = 28, Height = 28, CornerRadius = new CornerRadius(9),
                Background = new SolidColorBrush(accent) { Opacity = 0.16 },
                Child = VectorIcons.CreateStrokeIcon(item.Icon, 14, new SolidColorBrush(accent), 1.9)
            });

            var meta = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 1 };
            meta.Children.Add(new TextBlock { Text = item.Title, FontSize = 12, FontWeight = FontWeight.Bold, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis });
            meta.Children.Add(new TextBlock { Text = item.Sub, FontSize = 10, Foreground = new SolidColorBrush(Color.Parse("#94A3B8")), TextTrimming = TextTrimming.CharacterEllipsis });
            Grid.SetColumn(meta, 1);
            top.Children.Add(meta);

            var toggle = new CheckBox { IsChecked = enabled, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0) };
            var kind = item.Kind;
            toggle.IsCheckedChanged += (_, _) =>
            {
                if (_loadingSettings) return;
                _widgets.SetWidgetEnabled(kind, toggle.IsChecked == true);
                Dispatcher.UIThread.Post(BuildWidgetGallery);
            };
            Grid.SetColumn(toggle, 2);
            top.Children.Add(toggle);
            stack.Children.Add(top);

            var sizeRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5 };
            foreach (var sz in new[] { "Small", "Medium", "Large" })
            {
                var active = string.Equals(curSize, sz, StringComparison.OrdinalIgnoreCase);
                var szBtn = new Button
                {
                    Content = sz[..1],
                    Width = 30, Height = 22, Padding = new Thickness(0),
                    CornerRadius = new CornerRadius(6),
                    FontSize = 10, FontWeight = FontWeight.Bold,
                    HorizontalContentAlignment = HorizontalAlignment.Center,
                    VerticalContentAlignment = VerticalAlignment.Center,
                    Background = new SolidColorBrush(active ? accent : Color.Parse("#14FFFFFF")) { Opacity = active ? 0.35 : 1.0 },
                    BorderBrush = new SolidColorBrush(active ? accent : Color.Parse("#24FFFFFF")),
                    BorderThickness = new Thickness(1),
                    Foreground = active ? Brushes.White : new SolidColorBrush(Color.Parse("#94A3B8"))
                };
                var szCaptured = sz;
                szBtn.Click += (_, _) => { _widgets.SetWidgetSize(kind, szCaptured); Dispatcher.UIThread.Post(BuildWidgetGallery); };
                sizeRow.Children.Add(szBtn);
            }
            sizeRow.Children.Add(new TextBlock
            {
                Text = curSize, FontSize = 10, Foreground = new SolidColorBrush(Color.Parse("#8FA3B8")),
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0)
            });
            stack.Children.Add(sizeRow);
            card.Child = stack;
            WidgetGalleryPanel.Children.Add(card);
        }
    }

    private void UpdateGnomeExtensionBadge()
    {
        bool enabled = LinuxWidgetHostService.IsGnomeCompanionExtensionEnabled();
        GnomeExtBadgeText.Text = enabled ? "Active" : "Not Enabled";
        GnomeExtBadgeText.Foreground = new SolidColorBrush(Color.Parse(enabled ? "#34D399" : "#FBBF24"));
        GnomeExtBadge.Background = new SolidColorBrush(Color.Parse(enabled ? "#2200E676" : "#22F59E0B"));
    }

    private void OnHideAllWidgetsClick(object? sender, RoutedEventArgs e) { _widgets.DisableAllWidgets(); Dispatcher.UIThread.Post(BuildWidgetGallery); }
    private void OnResetWidgetPositionsClick(object? sender, RoutedEventArgs e) => _widgets.ResetWidgetPositions();

    private async void OnRefreshSnapshotClick(object? sender, RoutedEventArgs e)
    {
        try { await _widgets.RefreshAllWidgetsAsync(); GnomeExtStatusText.Text = $"Refreshed snapshot at {DateTime.Now:HH:mm:ss}"; }
        catch (Exception ex) { GnomeExtStatusText.Text = $"Snapshot warning: {ex.Message}"; }
    }

    private async void OnInstallGnomeExtClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            var (_, msg) = await LinuxWidgetHostService.InstallGnomeCompanionExtensionAsync();
            GnomeExtStatusText.Text = msg;
            UpdateGnomeExtensionBadge();
            (Application.Current as App)?.RefreshTrayVisibility();
        }
        catch (Exception ex) { GnomeExtStatusText.Text = $"Install error: {ex.Message}"; }
    }

    // Loreen Veil
    private void OnLoreenSettingChanged(object? sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        var updated = LinuxSettingsService.Update(s =>
        {
            s.LoreenVeilUnlocked = LoreenUnlockCheck.IsChecked == true;
            s.LoreenVeilEnabled = LoreenEnableCheck.IsChecked == true;
            s.LoreenVeilApplyToTagdos = LoreenTagdosCheck.IsChecked == true;
            s.LoreenVeilApplyToNotes = LoreenNotesCheck.IsChecked == true;
            s.LoreenVeilApplyToPoesis = LoreenPoesisCheck.IsChecked == true;
            s.LoreenVeilApplyToWidgets = LoreenWidgetsCheck.IsChecked == true;
        });
        UpdateLoreenStatusBadge(updated);
        UpdateLoreenPreview();
        LoreenStateChanged?.Invoke();
    }

    private void OnLoreenPeekDown(object? sender, PointerPressedEventArgs e) { _loreenPeeking = true; UpdateLoreenPreview(); }
    private void OnLoreenPeekUp(object? sender, PointerReleasedEventArgs e) { _loreenPeeking = false; UpdateLoreenPreview(); }

    private void UpdateLoreenPreview()
    {
        var s = LinuxSettingsService.Load();
        if (s.IsLoreenVeilActive && !_loreenPeeking && Application.Current?.Resources["LoreenFont"] is FontFamily loreen)
        {
            LoreenPreviewText.FontFamily = loreen;
            LoreenPreviewText.LetterSpacing = 1.2;
        }
        else
        {
            LoreenPreviewText.FontFamily = FontFamily.Default;
            LoreenPreviewText.LetterSpacing = 0;
        }
    }

    private async void OnRefreshDiagnosticsClick(object? sender, RoutedEventArgs e)
    {
        try { await RefreshDiagnosticsAsync(); }
        catch (Exception ex) { DiagStatusText.Text = $"Probe error: {ex.Message}"; }
    }

    private async void OnTestNotificationClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            var dbus = App.Services.GetRequiredService<LinuxDBusService>();
            var (ok, detail) = await dbus.SendNotificationAsync("DayOne Daily", $"Persistent D-Bus notification check OK ({SpikeLaunchContext.BackendMode})", urgency: 1);
            DiagStatusText.Text = ok ? $"OK: {detail}" : $"FAIL: {detail}";
        }
        catch (Exception ex) { DiagStatusText.Text = $"FAIL: {ex.Message}"; }
    }

    private async void OnCopyReportClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(ReportTextBox.Text)) await RefreshDiagnosticsAsync();
            var ok = await LinuxClipboardHelper.SetTextUtf8Async(TopLevel.GetTopLevel(this), ReportTextBox.Text ?? string.Empty);
            DiagStatusText.Text = ok ? "Copied UTF-8 Markdown report!" : "Clipboard unavailable";
        }
        catch (Exception ex) { DiagStatusText.Text = $"Copy error: {ex.Message}"; }
    }
}
