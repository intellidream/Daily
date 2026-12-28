using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Daily.Linux.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Daily.Linux.Views;

public partial class SettingsView : UserControl
{
    private DiagnosticSnapshot? _lastSnapshot;
    private bool _loadingSettings;
    private bool _loreenPeeking;

    public event Action? OpenLoginRequested;
    public event Action? SyncNowRequested;
    public event Action? SignedOut;
    public event Action<string>? NavStyleChanged;
    public event Action? LoreenStateChanged;

    public SettingsView()
    {
        InitializeComponent();
        LoadSettingsIntoControls();
        RefreshAccountSummary();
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
            AccountStatusText.Text =
                $"Signed in: {auth.CurrentUserDisplayName ?? auth.CurrentUserEmail} ({auth.CurrentUserEmail})\n" +
                $"User ID: {auth.CurrentUserId}\n" +
                $"Session store: 0600 XDG JSON + GNOME Keyring mirror (zero-prompt)";
            OpenLoginBtn.IsVisible = false;
            SignOutBtn.IsVisible = true;
            SyncNowBtn.IsVisible = true;
        }
        else
        {
            AccountStatusText.Text = "Not signed in (offline mode). Sign in to enable incremental Supabase sync for Habits & Settings.";
            OpenLoginBtn.IsVisible = true;
            SignOutBtn.IsVisible = false;
            SyncNowBtn.IsVisible = false;
        }
    }

    public void ApplySkin(AppUiSkin skin)
    {
        var cards = new[]
        {
            AccountCard, StorageCard, SkinCard, NavCard, SfxCard, LoreenCard,
            DiagCardOs, DiagCardDisplay, DiagCardGpu, DiagCardSqlite, DiagCardDbus, DiagCardHardware, DiagCardReport
        };

        if (skin.IsLcars())
        {
            var p = LcarsPalette.ForSkin(skin);
            foreach (var c in cards)
            {
                c.Classes.Remove("glassCard");
                if (!c.Classes.Contains("lcarsCard")) c.Classes.Add("lcarsCard");
                c.BorderBrush = new SolidColorBrush(p.Primary);
            }
        }
        else
        {
            foreach (var c in cards)
            {
                c.Classes.Remove("lcarsCard");
                if (!c.Classes.Contains("glassCard")) c.Classes.Add("glassCard");
                c.BorderBrush = new SolidColorBrush(Color.Parse("#32FFFFFF"));
            }
        }
    }

    public async Task RefreshDiagnosticsAsync(double lastFps = 0, double lastFrameMs = 0, string webViewStatus = "Lazy / idle")
    {
        DiagStatusText.Text = "Probing system...";
        var snap = await LinuxDiagnosticsService.CaptureAsync();
        _lastSnapshot = snap;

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

    private void OnOpenLoginClick(object? sender, RoutedEventArgs e) => OpenLoginRequested?.Invoke();
    private void OnSyncNowClick(object? sender, RoutedEventArgs e) => SyncNowRequested?.Invoke();

    private async void OnSignOutClick(object? sender, RoutedEventArgs e)
    {
        LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Back);
        var auth = App.Services.GetRequiredService<LinuxAuthService>();
        await auth.SignOutAsync();
        RefreshAccountSummary();
        SignedOut?.Invoke();
    }

    private void OnCloseToTrayChanged(object? sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        LinuxSettingsService.Update(s => s.CloseToTray = CloseToTrayCheck.IsChecked == true);
    }

    private void OnSkinGlassClick(object? sender, RoutedEventArgs e)
    {
        App.Services.GetRequiredService<LinuxSkinManager>().SetSkin(AppUiSkin.LiquidGlass);
    }

    private void OnSkinClassicClick(object? sender, RoutedEventArgs e)
    {
        App.Services.GetRequiredService<LinuxSkinManager>().SetSkin(AppUiSkin.LcarsClassic);
        LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Engage);
    }

    private void OnSkinPicardClick(object? sender, RoutedEventArgs e)
    {
        App.Services.GetRequiredService<LinuxSkinManager>().SetSkin(AppUiSkin.LcarsPicard);
        LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Engage);
    }

    private void OnSyncIconChanged(object? sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        LinuxSettingsService.Update(s => s.SyncAppIconWithSkin = SyncIconCheck.IsChecked == true);
        App.Services.GetRequiredService<LinuxSkinManager>().SyncDesktopIconPreference();
    }

    private void OnNavCapsuleClick(object? sender, RoutedEventArgs e)
    {
        LinuxSettingsService.Update(s => s.NavStyle = "FloatingCapsule");
        LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Tab);
        NavStyleChanged?.Invoke("FloatingCapsule");
    }

    private void OnNavSidebarClick(object? sender, RoutedEventArgs e)
    {
        LinuxSettingsService.Update(s => s.NavStyle = "Sidebar");
        LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Tab);
        NavStyleChanged?.Invoke("Sidebar");
    }

    private void OnLcarsSfxChanged(object? sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        LinuxSettingsService.Update(s => s.LcarsSoundEffectsEnabled = LcarsSfxCheck.IsChecked == true);
    }

    private void OnLcarsVolumeChanged(object? sender, Avalonia.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        if (_loadingSettings) return;
        LinuxSettingsService.Update(s => s.LcarsSoundVolume = e.NewValue);
    }

    private void OnTestChirpClick(object? sender, RoutedEventArgs e)
    {
        LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Engage, forcePreview: true);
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

    private void OnLoreenPeekDown(object? sender, PointerPressedEventArgs e)
    {
        _loreenPeeking = true;
        UpdateLoreenPreview();
    }

    private void OnLoreenPeekUp(object? sender, PointerReleasedEventArgs e)
    {
        _loreenPeeking = false;
        UpdateLoreenPreview();
    }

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
        var (ok, detail) = await dbus.SendNotificationAsync(
            "DayOne Daily",
            $"Persistent D-Bus notification check OK ({SpikeLaunchContext.BackendMode})",
            urgency: 1);
        DiagStatusText.Text = ok ? $"OK: {detail}" : $"FAIL: {detail}";
    }

    private async void OnCopyReportClick(object? sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(ReportTextBox.Text))
            await RefreshDiagnosticsAsync();

        var top = TopLevel.GetTopLevel(this);
        var ok = await LinuxClipboardHelper.SetTextUtf8Async(top, ReportTextBox.Text ?? string.Empty);
        DiagStatusText.Text = ok ? "Copied UTF-8 Markdown report!" : "Clipboard unavailable";
    }
}
