using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Daily.Linux.Controls;
using Daily.Linux.Services;
using Daily.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Daily.Linux.Views;

/// <summary>
/// Full macOS-parity Settings Studio with 7-pill section switcher:
/// Account | Appearance | Features | Smart AI | Widgets | Loreen Veil | Diagnostics.
/// </summary>
public partial class SettingsView : UserControl
{
    private bool _loadingSettings;
    private bool _loreenPeeking;
    private bool _signOutArmed;
    private DispatcherTimer? _signOutResetTimer;
    private string _activeSection = "account";
    private AppUiSkin _skin = AppUiSkin.LiquidGlass;
    private readonly LinuxUserAvatarService _avatar;
    private readonly LinuxLocalAiService _localAi;
    private readonly LinuxWidgetHostService _widgets;
    private readonly IHabitsService _habits;
    private readonly LinuxDesktopIntegrationService _desktopIntegration;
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

    public SettingsView()
    {
        InitializeComponent();
        _avatar = App.Services.GetRequiredService<LinuxUserAvatarService>();
        _localAi = App.Services.GetRequiredService<LinuxLocalAiService>();
        _widgets = App.Services.GetRequiredService<LinuxWidgetHostService>();
        _habits = App.Services.GetRequiredService<IHabitsService>();
        _desktopIntegration = App.Services.GetRequiredService<LinuxDesktopIntegrationService>();
        _avatar.AvatarChanged += bmp => Dispatcher.UIThread.Post(() => ApplyAvatar(bmp));

        BackBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.ChevronLeft, 15, Brushes.White, 2.2);
        RenderSectionTabs();
        LoadSettingsIntoControls();
        RefreshAccountSummary();
    }

    private void RenderSectionTabs()
    {
        SectionTabsPanel.Children.Clear();
        var defs = new (string Id, string Label)[]
        {
            ("account", "Account"),
            ("appearance", "Appearance"),
            ("features", "Features"),
            ("ai", "Smart AI"),
            ("widgets", "Widgets"),
            ("loreen", "Loreen Veil"),
            ("diagnostics", "Diagnostics")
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
                Padding = new Thickness(12, 5),
                FontSize = 12,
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
                SectionSmartAi.IsVisible = id == "ai";
                SectionWidgets.IsVisible = id == "widgets";
                SectionLoreen.IsVisible = id == "loreen";
                SectionDiagnostics.IsVisible = id == "diagnostics";
                SettingsScroll.ScrollToHome();
                RenderSectionTabs();
                try
                {
                    if (id == "ai") await ProbeOllamaAsync();
                    if (id == "diagnostics") await RefreshDiagnosticsAsync();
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
            CloseToTrayCheck.IsChecked = s.CloseToTray;
            LaunchAtLoginCheck.IsChecked = LinuxDesktopIntegrationService.IsLaunchAtLoginEnabled();
            SyncIconCheck.IsChecked = s.SyncAppIconWithSkin;
            LcarsSfxCheck.IsChecked = s.LcarsSoundEffectsEnabled;
            LcarsSfxNavCheck.IsChecked = s.LcarsSoundNavEnabled;
            LcarsSfxActionsCheck.IsChecked = s.LcarsSoundActionsEnabled;
            LcarsSfxAlertsCheck.IsChecked = s.LcarsSoundAlertsEnabled;
            LcarsVolumeSlider.Value = Math.Clamp(s.LcarsSoundVolume, 0.15, 1.0);
            LcarsVolumePctText.Text = $"{Math.Round(LcarsVolumeSlider.Value * 100):0}%";
            LcarsCodesCheck.IsChecked = s.LcarsPanelCodesEnabled;
            LcarsDeckCheck.IsChecked = s.LcarsCommandDeckEnabled;
            DualPaneCheck.IsChecked = s.UseDualPaneWorkspace;

            // Features
            WeatherAutoLocCheck.IsChecked = s.WeatherAlwaysAutoLocation;
            WeatherUnitsCombo.SelectedIndex = string.Equals(s.UnitSystem, "imperial", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            NewsThemeCombo.SelectedIndex = string.Equals(s.NewsReaderTheme, "sepia", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            PrismEngineCombo.SelectedIndex = s.PrismSearchEngine switch
            {
                "duckduckgo" => 1,
                "brave" => 2,
                "perplexity" => 3,
                _ => 0
            };
            PrismVerticalTabsCheck.IsChecked = s.PrismVerticalTabs;
            WaterTargetSlider.Value = Math.Clamp(s.HabitsWaterTargetLiters, 1.0, 5.0);
            WaterTargetLabel.Text = $"{WaterTargetSlider.Value:0.00} L / day";
            SmokesBaselineSlider.Value = Math.Clamp(s.HabitsSmokesBaseline, 1, 30);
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
            NewsFontScaleSlider.Value = Math.Clamp(s.NewsReaderFontScale, 0.8, 1.5);
            NewsFontScaleLabel.Text = $"{NewsFontScaleSlider.Value:0.0}x";

            ShowWeatherCheck.IsChecked = DashboardWidgetCatalog.IsVisible(s, DashboardWidgetCatalog.Weather);
            ShowHabitsCheck.IsChecked = DashboardWidgetCatalog.IsVisible(s, DashboardWidgetCatalog.Habits);
            ShowHealthCheck.IsChecked = DashboardWidgetCatalog.IsVisible(s, DashboardWidgetCatalog.Health);
            ShowFinancesCheck.IsChecked = DashboardWidgetCatalog.IsVisible(s, DashboardWidgetCatalog.Finances);
            ShowTagdosCheck.IsChecked = DashboardWidgetCatalog.IsVisible(s, DashboardWidgetCatalog.TagdosNotes);
            ShowCosmosCheck.IsChecked = DashboardWidgetCatalog.IsVisible(s, DashboardWidgetCatalog.Cosmos);
            ShowNewsCheck.IsChecked = DashboardWidgetCatalog.IsVisible(s, DashboardWidgetCatalog.News);
            ShowPoesisCheck.IsChecked = DashboardWidgetCatalog.IsVisible(s, DashboardWidgetCatalog.Poesis);
            ShowStressCheck.IsChecked = DashboardWidgetCatalog.IsVisible(s, DashboardWidgetCatalog.Stress);
            ShowPositronCheck.IsChecked = DashboardWidgetCatalog.IsVisible(s, DashboardWidgetCatalog.Positron);

            // Smart AI (Phase 5)
            BriefingEnabledCheck.IsChecked = s.SmartBriefingEnabled;
            BriefingAutoMorningCheck.IsChecked = s.SmartBriefingAutoMorning;
            BriefingNotifyCheck.IsChecked = s.SmartBriefingNotifications;
            OllamaUrlBox.Text = s.OllamaBaseUrl;
            GeminiKeyBox.Text = s.GeminiApiKey;

            // Widgets & Glance (v2 — 11-Widget Gallery)
            GlanceTrayClickCheck.IsChecked = s.GlanceOpenOnTrayClick;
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

            HighlightNavButtons(s.NavStyle);

            StoragePathsText.Text =
                $"DB:       {LinuxStoragePaths.DatabasePath}\n" +
                $"Settings: {LinuxStoragePaths.SettingsFilePath}\n" +
                $"Cache:    {LinuxStoragePaths.CacheDir}\n" +
                $"IPC Sock: {LinuxStoragePaths.IpcSocketPath}";

            var desktop = App.Services.GetRequiredService<LinuxDesktopIntegrationService>();
            DesktopIntegrationText.Text = desktop.LastStatus ?? (desktop.IsDesktopFileRegistered
                ? $"Registered {desktop.DesktopFilePath}"
                : "Pending desktop entry registration");

            UpdateLoreenPreview();
        }
        finally
        {
            _loadingSettings = false;
        }
    }

    public void RefreshAccountSummary()
    {
        var auth = App.Services.GetRequiredService<LinuxAuthService>();
        if (auth.IsAuthenticated)
        {
            var name = auth.CurrentUserDisplayName ?? auth.CurrentUserEmail ?? "User";
            AccountAvatarText.Text = name[..1].ToUpperInvariant();
            AccountProviderDot.Background = new SolidColorBrush(Color.Parse("#00E676"));
            AccountStatusText.Text =
                $"{name} ({auth.CurrentUserEmail})\n" +
                $"User ID: {auth.CurrentUserId}\n" +
                $"Session store: 0600 XDG JSON + GNOME Keyring mirror (zero-prompt)";
            OpenLoginBtn.IsVisible = false;
            SignOutBtn.IsVisible = true;
            SyncNowBtn.IsVisible = true;
            RefreshAvatarBtn.IsVisible = true;
        }
        else
        {
            AccountAvatarText.Text = "D";
            AccountProviderDot.Background = new SolidColorBrush(Color.Parse("#64748B"));
            AccountStatusText.Text = "Not signed in (offline mode). Sign in to enable incremental Supabase sync across your devices.";
            OpenLoginBtn.IsVisible = true;
            SignOutBtn.IsVisible = false;
            SyncNowBtn.IsVisible = false;
            RefreshAvatarBtn.IsVisible = false;
        }
        ApplyAvatar(_avatar.CurrentAvatar);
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

    public void ApplySkin(AppUiSkin skin)
    {
        _skin = skin;
        bool isLcars = skin.IsLcars();
        LcarsHeaderRule.IsVisible = isLcars;
        SettingsHeaderTitle.Text = isLcars ? "SYSTEMS // CONFIG" : "Settings";
        SettingsHeaderSubtitle.Text = isLcars ? "PREFERENCES · AI · WIDGETS · CLOUD" : "Preferences, Smart AI, Widgets & Diagnostics";

        var cards = new[]
        {
            AccountCard, StorageCard, SkinCard, NavCard, SfxCard, FeaturesCard, DashCardsCard, AboutCard,
            BriefingSettingsCard, OllamaCard, GeminiCard, GlanceSettingsCard, WidgetsCard, GnomeExtCard, LoreenCard,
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

    private void HighlightNavButtons(string style)
    {
        bool sidebar = string.Equals(style, "Sidebar", StringComparison.OrdinalIgnoreCase);
        NavCapsuleBtn.BorderBrush = new SolidColorBrush(Color.Parse(!sidebar ? "#00E5FF" : "#26FFFFFF"));
        NavCapsuleBtn.Background = new SolidColorBrush(Color.Parse(!sidebar ? "#2400E5FF" : "#14FFFFFF"));
        NavSidebarBtn.BorderBrush = new SolidColorBrush(Color.Parse(sidebar ? "#00E5FF" : "#26FFFFFF"));
        NavSidebarBtn.Background = new SolidColorBrush(Color.Parse(sidebar ? "#2400E5FF" : "#14FFFFFF"));
    }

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
        catch (Exception ex)
        {
            OllamaPullStatusText.Text = $"Pull failed: {ex.Message}";
        }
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

    public async Task RefreshDiagnosticsAsync(double lastFps = 0, double lastFrameMs = 0, string webViewStatus = "Lazy / idle")
    {
        DiagStatusText.Text = "Probing system...";
        var snap = await LinuxDiagnosticsService.CaptureAsync();
        var top = TopLevel.GetTopLevel(this);
        var scaling = top?.RenderScaling ?? 1.0;
        var dip = top?.Bounds.Size ?? new Size(1200, 800);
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
    private void OnBackClick(object? sender, RoutedEventArgs e) => NavigateBackRequested?.Invoke();
    private void OnOpenLoginClick(object? sender, RoutedEventArgs e) => OpenLoginRequested?.Invoke();
    private void OnSyncNowClick(object? sender, RoutedEventArgs e) => SyncNowRequested?.Invoke();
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
            _signOutResetTimer.Tick += (_, _) =>
            {
                _signOutArmed = false;
                SignOutBtn.Content = "Sign Out";
                _signOutResetTimer?.Stop();
            };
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
        catch (Exception ex)
        {
            AccountStatusText.Text = $"Sign out warning: {ex.Message}";
        }
    }

    private void OnCloseToTrayChanged(object? sender, RoutedEventArgs e) { if (!_loadingSettings) LinuxSettingsService.Update(s => s.CloseToTray = CloseToTrayCheck.IsChecked == true); }

    private void OnLaunchAtLoginChanged(object? sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        var enabled = LaunchAtLoginCheck.IsChecked == true;
        var (ok, msg) = _desktopIntegration.SetLaunchAtLogin(enabled);
        DesktopIntegrationText.Text = msg;
        if (ok) LinuxSettingsService.Update(s => s.LaunchAtLogin = enabled);
    }

    private void OnSkinGlassClick(object? sender, RoutedEventArgs e) => App.Services.GetRequiredService<LinuxSkinManager>().SetSkin(AppUiSkin.LiquidGlass);
    private void OnSkinClassicClick(object? sender, RoutedEventArgs e) { App.Services.GetRequiredService<LinuxSkinManager>().SetSkin(AppUiSkin.LcarsClassic); LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Engage); }
    private void OnSkinPicardClick(object? sender, RoutedEventArgs e) { App.Services.GetRequiredService<LinuxSkinManager>().SetSkin(AppUiSkin.LcarsPicard); LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Engage); }

    private void OnSyncIconChanged(object? sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        LinuxSettingsService.Update(s => s.SyncAppIconWithSkin = SyncIconCheck.IsChecked == true);
        var sm = App.Services.GetRequiredService<LinuxSkinManager>();
        sm.SyncDesktopIconPreference();
        if (Application.Current is App app)
            app.UpdateTrayIconForSkin(sm.CurrentSkin);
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
    private void OnTestChirpClick(object? sender, RoutedEventArgs e) => LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Engage, forcePreview: true);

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
            s.PrismVerticalTabs = PrismVerticalTabsCheck.IsChecked == true;
        });
        PreferencesChanged?.Invoke();
    }

    private void OnHabitsTargetChanged(object? sender, Avalonia.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        if (_loadingSettings) return;
        var water = Math.Round(WaterTargetSlider.Value, 2);
        var smokes = Math.Round(SmokesBaselineSlider.Value, 0);
        WaterTargetLabel.Text = $"{water:0.00} L / day";
        SmokesBaselineLabel.Text = $"{smokes:0} / day";
        LinuxSettingsService.Update(s =>
        {
            s.HabitsWaterTargetLiters = water;
            s.HabitsSmokesBaseline = smokes;
        });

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
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[Settings] Goal sync warning: {ex.Message}");
        }
    }

    private void OnSaveSmokesEconomicsClick(object? sender, RoutedEventArgs e)
    {
        var costText = (SmokesPackCostBox.Text ?? "").Trim().Replace(',', '.');
        var cost = double.TryParse(costText, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var c) && c > 0 ? c : 26.50;
        var perPack = int.TryParse((SmokesPerPackBox.Text ?? "").Trim(), out var pp) && pp > 0 ? pp : 20;
        var currency = (SmokesCurrencyCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "RON";
        LinuxSettingsService.Update(s =>
        {
            s.SmokesPackCost = cost;
            s.SmokesPerPack = perPack;
            s.SmokesCurrency = currency;
        });
        PreferencesChanged?.Invoke();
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
            DashboardWidgetCatalog.ApplyLegacyFlagChange(s, DashboardWidgetCatalog.Habits, ShowHabitsCheck.IsChecked == true);
            DashboardWidgetCatalog.ApplyLegacyFlagChange(s, DashboardWidgetCatalog.Health, ShowHealthCheck.IsChecked == true);
            DashboardWidgetCatalog.ApplyLegacyFlagChange(s, DashboardWidgetCatalog.Finances, ShowFinancesCheck.IsChecked == true);
            DashboardWidgetCatalog.ApplyLegacyFlagChange(s, DashboardWidgetCatalog.TagdosNotes, ShowTagdosCheck.IsChecked == true);
            DashboardWidgetCatalog.ApplyLegacyFlagChange(s, DashboardWidgetCatalog.Cosmos, ShowCosmosCheck.IsChecked == true);
            DashboardWidgetCatalog.ApplyLegacyFlagChange(s, DashboardWidgetCatalog.News, ShowNewsCheck.IsChecked == true);
            DashboardWidgetCatalog.ApplyLegacyFlagChange(s, DashboardWidgetCatalog.Poesis, ShowPoesisCheck.IsChecked == true);
            DashboardWidgetCatalog.ApplyLegacyFlagChange(s, DashboardWidgetCatalog.Stress, ShowStressCheck.IsChecked == true);
            DashboardWidgetCatalog.ApplyLegacyFlagChange(s, DashboardWidgetCatalog.Positron, ShowPositronCheck.IsChecked == true);
        });
        DashboardVisibilityChanged?.Invoke();
    }

    // Phase 5: Smart AI & Briefings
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
        LinuxSettingsService.Update(s =>
        {
            s.OllamaBaseUrl = url;
            s.GeminiApiKey = key;
        });
        OllamaPullStatusText.Text = "Saved AI endpoint & key settings.";
    }

    // Phase 6: DayOne Glance & Desktop Widgets
    private void OnOpenGlanceClick(object? sender, RoutedEventArgs e) => (Application.Current as App)?.ShowGlanceWindow();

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
                szBtn.Click += (_, _) =>
                {
                    _widgets.SetWidgetSize(kind, szCaptured);
                    Dispatcher.UIThread.Post(BuildWidgetGallery);
                };
                sizeRow.Children.Add(szBtn);
            }
            sizeRow.Children.Add(new TextBlock
            {
                Text = curSize,
                FontSize = 10,
                Foreground = new SolidColorBrush(Color.Parse("#8FA3B8")),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(4, 0, 0, 0)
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

    private void OnHideAllWidgetsClick(object? sender, RoutedEventArgs e)
    {
        _widgets.DisableAllWidgets();
        Dispatcher.UIThread.Post(BuildWidgetGallery);
    }

    private void OnResetWidgetPositionsClick(object? sender, RoutedEventArgs e) => _widgets.ResetWidgetPositions();

    private async void OnRefreshSnapshotClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            await _widgets.RefreshAllWidgetsAsync();
            GnomeExtStatusText.Text = $"Refreshed snapshot at {DateTime.Now:HH:mm:ss}";
        }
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
        LinuxSettingsService.Update(s =>
        {
            s.LoreenVeilUnlocked = LoreenUnlockCheck.IsChecked == true;
            s.LoreenVeilEnabled = LoreenEnableCheck.IsChecked == true;
            s.LoreenVeilApplyToTagdos = LoreenTagdosCheck.IsChecked == true;
            s.LoreenVeilApplyToNotes = LoreenNotesCheck.IsChecked == true;
            s.LoreenVeilApplyToPoesis = LoreenPoesisCheck.IsChecked == true;
        });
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
