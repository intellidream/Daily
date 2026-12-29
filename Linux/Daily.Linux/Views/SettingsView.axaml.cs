using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Daily.Linux.Controls;
using Daily.Linux.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Daily.Linux.Views;

/// <summary>
/// Polished macOS-parity Settings Studio with 5-pill section switcher, visual Skin cards,
/// Navigation shell cards, Loreen Veil cipher studio, Workspace prefs, and Phase 0 Diagnostics.
/// </summary>
public partial class SettingsView : UserControl
{
    private bool _loadingSettings;
    private bool _loreenPeeking;
    private string _activeSection = "account";
    private AppUiSkin _skin = AppUiSkin.LiquidGlass;

    public event Action? NavigateBackRequested;
    public event Action? OpenLoginRequested;
    public event Action? SyncNowRequested;
    public event Action? SignedOut;
    public event Action<string>? NavStyleChanged;
    public event Action<bool>? DualPaneChanged;
    public event Action? LoreenStateChanged;

    public SettingsView()
    {
        InitializeComponent();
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
            ("account", "Account & Sync"),
            ("appearance", "Appearance"),
            ("loreen", "Loreen Veil"),
            ("workspace", "Workspace"),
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
                SectionLoreen.IsVisible = id == "loreen";
                SectionWorkspace.IsVisible = id == "workspace";
                SectionDiagnostics.IsVisible = id == "diagnostics";
                RenderSectionTabs();
                if (id == "diagnostics") await RefreshDiagnosticsAsync();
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
            SyncIconCheck.IsChecked = s.SyncAppIconWithSkin;
            LcarsSfxCheck.IsChecked = s.LcarsSoundEffectsEnabled;
            LcarsVolumeSlider.Value = Math.Clamp(s.LcarsSoundVolume, 0.15, 1.0);
            LoreenUnlockCheck.IsChecked = s.LoreenVeilUnlocked;
            LoreenEnableCheck.IsChecked = s.LoreenVeilEnabled;
            LoreenTagdosCheck.IsChecked = s.LoreenVeilApplyToTagdos;
            LoreenNotesCheck.IsChecked = s.LoreenVeilApplyToNotes;
            LoreenPoesisCheck.IsChecked = s.LoreenVeilApplyToPoesis;
            DualPaneCheck.IsChecked = s.UseDualPaneWorkspace;

            NewsThemeCombo.SelectedIndex = string.Equals(s.NewsReaderTheme, "sepia", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            PrismEngineCombo.SelectedIndex = s.PrismSearchEngine switch
            {
                "duckduckgo" => 1,
                "brave" => 2,
                "perplexity" => 3,
                _ => 0
            };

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
            AccountStatusText.Text =
                $"{name} ({auth.CurrentUserEmail})\n" +
                $"User ID: {auth.CurrentUserId}\n" +
                $"Session store: 0600 XDG JSON + GNOME Keyring mirror (zero-prompt)";
            OpenLoginBtn.IsVisible = false;
            SignOutBtn.IsVisible = true;
            SyncNowBtn.IsVisible = true;
        }
        else
        {
            AccountAvatarText.Text = "D";
            AccountStatusText.Text = "Not signed in (offline mode). Sign in to enable incremental Supabase sync across your devices.";
            OpenLoginBtn.IsVisible = true;
            SignOutBtn.IsVisible = false;
            SyncNowBtn.IsVisible = false;
        }
    }

    public void ApplySkin(AppUiSkin skin)
    {
        _skin = skin;
        bool isLcars = skin.IsLcars();
        LcarsHeaderRule.IsVisible = isLcars;
        SettingsHeaderTitle.Text = isLcars ? "SYSTEMS // CONFIG" : "Settings";
        SettingsHeaderSubtitle.Text = isLcars ? "PREFERENCES · AUDIO · CLOUD LINK" : "Preferences, Appearance & Diagnostics";

        var cards = new[]
        {
            AccountCard, StorageCard, SkinCard, NavCard, SfxCard, LoreenCard, WorkspaceCard, AboutCard,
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
                c.BorderBrush = new SolidColorBrush(Color.Parse("#2AFFFFFF"));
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

    private async void OnSignOutClick(object? sender, RoutedEventArgs e)
    {
        LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Back);
        await App.Services.GetRequiredService<LinuxAuthService>().SignOutAsync();
        RefreshAccountSummary();
        SignedOut?.Invoke();
    }

    private void OnCloseToTrayChanged(object? sender, RoutedEventArgs e) { if (!_loadingSettings) LinuxSettingsService.Update(s => s.CloseToTray = CloseToTrayCheck.IsChecked == true); }
    private void OnSkinGlassClick(object? sender, RoutedEventArgs e) => App.Services.GetRequiredService<LinuxSkinManager>().SetSkin(AppUiSkin.LiquidGlass);
    private void OnSkinClassicClick(object? sender, RoutedEventArgs e) { App.Services.GetRequiredService<LinuxSkinManager>().SetSkin(AppUiSkin.LcarsClassic); LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Engage); }
    private void OnSkinPicardClick(object? sender, RoutedEventArgs e) { App.Services.GetRequiredService<LinuxSkinManager>().SetSkin(AppUiSkin.LcarsPicard); LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Engage); }

    private void OnSyncIconChanged(object? sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        LinuxSettingsService.Update(s => s.SyncAppIconWithSkin = SyncIconCheck.IsChecked == true);
        App.Services.GetRequiredService<LinuxSkinManager>().SyncDesktopIconPreference();
    }

    private void OnNavCapsuleClick(object? sender, RoutedEventArgs e) { LinuxSettingsService.Update(s => s.NavStyle = "FloatingCapsule"); HighlightNavButtons("FloatingCapsule"); LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Tab); NavStyleChanged?.Invoke("FloatingCapsule"); }
    private void OnNavSidebarClick(object? sender, RoutedEventArgs e) { LinuxSettingsService.Update(s => s.NavStyle = "Sidebar"); HighlightNavButtons("Sidebar"); LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Tab); NavStyleChanged?.Invoke("Sidebar"); }

    private void OnLcarsSfxChanged(object? sender, RoutedEventArgs e) { if (!_loadingSettings) LinuxSettingsService.Update(s => s.LcarsSoundEffectsEnabled = LcarsSfxCheck.IsChecked == true); }
    private void OnLcarsVolumeChanged(object? sender, Avalonia.Controls.Primitives.RangeBaseValueChangedEventArgs e) { if (!_loadingSettings) LinuxSettingsService.Update(s => s.LcarsSoundVolume = e.NewValue); }
    private void OnTestChirpClick(object? sender, RoutedEventArgs e) => LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Engage, forcePreview: true);

    private void OnWorkspacePrefChanged(object? sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        bool dual = DualPaneCheck.IsChecked == true;
        LinuxSettingsService.Update(s => s.UseDualPaneWorkspace = dual);
        DualPaneChanged?.Invoke(dual);
    }

    private void OnWorkspaceComboChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_loadingSettings) return;
        var theme = (NewsThemeCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "dark";
        var eng = (PrismEngineCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "google";
        LinuxSettingsService.Update(s => { s.NewsReaderTheme = theme; s.PrismSearchEngine = eng; });
    }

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

    private async void OnRefreshDiagnosticsClick(object? sender, RoutedEventArgs e) => await RefreshDiagnosticsAsync();

    private async void OnTestNotificationClick(object? sender, RoutedEventArgs e)
    {
        var dbus = App.Services.GetRequiredService<LinuxDBusService>();
        var (ok, detail) = await dbus.SendNotificationAsync("DayOne Daily", $"Persistent D-Bus notification check OK ({SpikeLaunchContext.BackendMode})", urgency: 1);
        DiagStatusText.Text = ok ? $"OK: {detail}" : $"FAIL: {detail}";
    }

    private async void OnCopyReportClick(object? sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(ReportTextBox.Text)) await RefreshDiagnosticsAsync();
        var ok = await LinuxClipboardHelper.SetTextUtf8Async(TopLevel.GetTopLevel(this), ReportTextBox.Text ?? string.Empty);
        DiagStatusText.Text = ok ? "Copied UTF-8 Markdown report!" : "Clipboard unavailable";
    }
}
