using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Daily.Linux.Services;

namespace Daily.Linux;

public partial class MainWindow : Window
{
    private DiagnosticSnapshot? _lastSnapshot;
    private SpikeSkin _activeSkin = SpikeSkin.LiquidGlass;
    private double _lastFps;
    private double _lastFrameMs;
    private NativeWebView? _webView;
    private string _webViewStatus = "Not mounted yet";
    private bool _loreenVeiled;
    private bool _loreenPeeking;

    public MainWindow()
    {
        InitializeComponent();

        CosmosCanvas.FrameMetricsUpdated += metrics =>
        {
            _lastFps = metrics.Fps;
            _lastFrameMs = metrics.FrameMs;
            Dispatcher.UIThread.Post(() =>
            {
                CosmosMetricsText.Text = $"{metrics.Fps:0.0} FPS · {metrics.FrameMs:0.00} ms/frame · {metrics.StarCount:N0} stars (drag to pan)";
            });
        };

        Opened += async (_, _) =>
        {
            ApplySkin(SpikeSkin.LiquidGlass);
            UpdateWindowMetrics();
            await RefreshDiagnosticsAsync();
        };

        Resized += (_, _) => UpdateWindowMetrics();
        ScalingChanged += (_, _) => UpdateWindowMetrics();
    }

    private static double ComputeStardate(DateTime utc)
    {
        var start = new DateTime(utc.Year, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var next = new DateTime(utc.Year + 1, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var fraction = (utc - start).TotalSeconds / (next - start).TotalSeconds;
        return (utc.Year - 1978) * 1000.0 + fraction * 1000.0;
    }

    public void ApplySkin(SpikeSkin skin)
    {
        _activeSkin = skin;
        CosmosCanvas.Skin = skin;

        // Swap Orbit icon for header, window & tray
        try
        {
            var iconUri = App.GetOrbitIconUri(skin);
            using var s1 = AssetLoader.Open(new Uri(iconUri));
            HeaderOrbitIcon.Source = new Bitmap(s1);
            using var s2 = AssetLoader.Open(new Uri(iconUri));
            Icon = new WindowIcon(s2);
        }
        catch { }

        if (Application.Current is App app)
            app.UpdateTrayIconForSkin(skin);

        var cards = new[] { CardOs, CardDisplay, CardGpu, CardSqlite, CardDbus, CardHardware, CardReport, ScalingCard, TypographyCard, WidgetConceptCard };
        var lcarsFont = Application.Current?.Resources["LcarsFont"] as FontFamily;

        if (skin == SpikeSkin.LiquidGlass)
        {
            Background = new SolidColorBrush(Color.Parse("#0B1120"));
            LcarsStrip.IsVisible = false;
            HeaderTitleText.FontFamily = FontFamily.Default;
            HeaderTitleText.Text = "DayOne Daily — Linux Native Phase 0 Spike";
            HeaderSubtitleText.Foreground = new SolidColorBrush(Color.Parse("#9FB3C8"));

            foreach (var c in cards)
            {
                c.Classes.Remove("lcarsCard");
                if (!c.Classes.Contains("glassCard")) c.Classes.Add("glassCard");
                c.BorderBrush = new SolidColorBrush(Color.Parse("#3AFFFFFF"));
            }
        }
        else
        {
            var isClassic = skin == SpikeSkin.LcarsClassic;
            var primary = Color.Parse(isClassic ? "#FF9900" : "#55CCFF");
            var secondary = Color.Parse(isClassic ? "#CC99CC" : "#F5A623");
            var cap = Color.Parse(isClassic ? "#99CCFF" : "#4F8BFF");

            Background = new SolidColorBrush(Colors.Black);
            LcarsStrip.IsVisible = true;
            LcarsElbow.Background = new SolidColorBrush(primary);
            LcarsRule.Background = new SolidColorBrush(secondary);
            LcarsOnlineCap.Background = new SolidColorBrush(cap);
            LcarsBadgeText.Text = isClassic ? "DAYONE // LCARS TNG" : "DAYONE // LCARS PICARD";
            LcarsStardateText.Foreground = new SolidColorBrush(cap);
            LcarsStardateText.Text = $"STARDATE {ComputeStardate(DateTime.UtcNow):0.0}";

            if (lcarsFont != null)
                HeaderTitleText.FontFamily = lcarsFont;
            HeaderTitleText.Text = isClassic ? "LINUX OPERATIONS // PHASE 0 DIAGNOSTIC" : "LCARS DIAGNOSTIC CONSOLE // LINUX";
            HeaderSubtitleText.Foreground = new SolidColorBrush(primary);

            foreach (var c in cards)
            {
                c.Classes.Remove("glassCard");
                if (!c.Classes.Contains("lcarsCard")) c.Classes.Add("lcarsCard");
                c.BorderBrush = new SolidColorBrush(primary);
            }
        }

        UpdateReportBox();
    }

    private void UpdateWindowMetrics()
    {
        var scaling = RenderScaling;
        var dip = Bounds.Size;
        var px = new PixelSize((int)Math.Round(dip.Width * scaling), (int)Math.Round(dip.Height * scaling));

        ScalingInfoText.Text =
            $"RenderScaling: {scaling:0.00}x  ·  Window DIP: {dip.Width:0} × {dip.Height:0}  ·  Physical px: {px.Width} × {px.Height}  ·  Backend: {SpikeLaunchContext.BackendMode}";
        FooterScalingText.Text = $"{scaling:0.00}x · {px.Width}×{px.Height}px · {SpikeLaunchContext.BackendMode}";
    }

    private async Task RefreshDiagnosticsAsync()
    {
        ActionStatusText.Text = "Probing system...";
        FooterStatusText.Text = "Running non-blocking Linux diagnostics...";

        var snap = await LinuxDiagnosticsService.CaptureAsync();
        _lastSnapshot = snap;

        DiagOsText.Text =
            $"OS: {snap.OsPrettyName}\nID/Ver: {snap.OsId} {snap.OsVersion}\nKernel: {snap.KernelRelease}\nArch: {snap.Architecture}\nRuntime: {snap.DotNetVersion}\nglibc: {snap.GlibcVersion}";

        DiagDisplayText.Text =
            $"Session: {snap.SessionType} ({snap.CurrentDesktop})\nWAYLAND_DISPLAY: {snap.WaylandDisplay}\nDISPLAY: {snap.X11Display}\nBackend: {snap.ActiveBackend}\nScaling: {RenderScaling:0.00}x";

        var gpuLines = snap.Gpus.Count > 0 ? string.Join("\n", snap.Gpus) : "None detected";
        DiagGpuText.Text =
            $"{gpuLines}\nNVIDIA Driver: {snap.NvidiaDriver}\nVulkan ICDs: {snap.VulkanIcdCount}\nDMABUF env: {snap.WebKitDmabufEnv}\nGuard: {snap.GpuGuardStatus}\nWebKitGTK 4.1={YesNo(snap.HasWebKit41)} · 6.0={YesNo(snap.HasWebKit60)} · WPE WebKit={YesNo(snap.HasWpeWebKit)} · GTK3={YesNo(snap.HasGtk3)} · GTK4={YesNo(snap.HasGtk4)}";

        DiagSqliteText.Text =
            $"DB: {snap.SqlitePath}\nJournal: {snap.SqliteJournalMode} · quick_check: {snap.SqliteQuickCheck}\nRound-trip: {snap.SqliteRoundTripMs:0.00} ms" +
            (snap.SqliteError != null ? $"\nError: {snap.SqliteError}" : "") +
            $"\nOllama (:11434): {snap.OllamaStatus}\nPositron (:19850): {snap.PositronStatus}";

        DiagDbusText.Text =
            $"Session Bus: {YesNo(snap.SessionBusConnected)} · System Bus: {YesNo(snap.SystemBusConnected)}\n" +
            $"Notifications: {YesNo(snap.HasNotifications)} (GNOME Banners={snap.GnomeBannersSetting})\n" +
            $"Keyring (libsecret): {YesNo(snap.HasSecretsKeyring)}\n" +
            $"ScreenSaver: {YesNo(snap.HasScreenSaver)} · MutterIdle: {YesNo(snap.HasMutterIdleMonitor)}\n" +
            $"Tray (StatusNotifier): {YesNo(snap.HasStatusNotifierTray)}\n" +
            $"UPower: {YesNo(snap.HasUPower)} · login1: {YesNo(snap.HasLogin1)} · Avahi: {YesNo(snap.HasAvahi)}";

        var mprisText = snap.ActiveMprisPlayers.Count == 0 ? "None active" : string.Join(", ", snap.ActiveMprisPlayers);
        DiagHardwareText.Text =
            $"Battery: {snap.BatterySummary}\nAudio: {snap.AudioVolumeSummary}\nMPRIS2 Players: {mprisText}";

        if (SpikeLaunchContext.UseWayland && !snap.HasWpeWebKit && OperatingSystem.IsLinux())
        {
            WebHintText.Text =
                "Native Wayland (--wayland) requires WPE WebKit:\nsudo apt update && sudo apt install -y libwpewebkit-2.0-1 libwpebackend-fdo-1.0-1\nOr launch via ./run.sh (X11/XWayland) to use preinstalled WebKitGTK.";
        }
        else if (!snap.HasWebKit41 && !snap.HasWebKit60 && OperatingSystem.IsLinux())
        {
            WebHintText.Text = "WebKitGTK missing! Install via:\nsudo apt update && sudo apt install -y libwebkit2gtk-4.1-0";
        }
        else if (snap.HasWebKit41 || snap.HasWebKit60 || snap.HasWpeWebKit)
        {
            WebHintText.Text =
                $"WebKit detected (GTK 4.1={YesNo(snap.HasWebKit41)}, GTK 6.0={YesNo(snap.HasWebKit60)}, WPE={YesNo(snap.HasWpeWebKit)}). Ready to mount!";
        }

        UpdateReportBox();
        ActionStatusText.Text = $"Updated {DateTime.Now:HH:mm:ss}";
        FooterStatusText.Text = $"Last probe: {snap.OsPrettyName} · {snap.Architecture} · {snap.ActiveBackend}";
    }

    private void UpdateReportBox()
    {
        if (_lastSnapshot == null) return;
        var dip = Bounds.Size;
        var px = new PixelSize((int)Math.Round(dip.Width * RenderScaling), (int)Math.Round(dip.Height * RenderScaling));
        ReportTextBox.Text = LinuxDiagnosticsService.FormatReport(
            _lastSnapshot, RenderScaling, px, dip, _lastFps, _lastFrameMs, _activeSkin.ToString(), _webViewStatus);
    }

    private static string YesNo(bool v) => v ? "YES" : "NO";

    // Header skin buttons
    private void OnSkinGlassClick(object? sender, RoutedEventArgs e) => ApplySkin(SpikeSkin.LiquidGlass);
    private void OnSkinClassicClick(object? sender, RoutedEventArgs e) => ApplySkin(SpikeSkin.LcarsClassic);
    private void OnSkinPicardClick(object? sender, RoutedEventArgs e) => ApplySkin(SpikeSkin.LcarsPicard);

    // Diagnostics tab
    private async void OnRefreshDiagnosticsClick(object? sender, RoutedEventArgs e) => await RefreshDiagnosticsAsync();

    private async void OnTestNotificationClick(object? sender, RoutedEventArgs e)
    {
        var (ok, detail) = await LinuxNotificationService.SendTestNotificationAsync(
            "DayOne Daily — Phase 0 Spike",
            $"Desktop notification check OK ({SpikeLaunchContext.BackendMode})",
            urgency: 2);
        var msg = ok ? $"OK: {detail}" : $"FAIL: {detail}";
        ActionStatusText.Text = msg;
        FooterStatusText.Text = msg;
    }

    private async void OnCopyReportClick(object? sender, RoutedEventArgs e)
    {
        UpdateReportBox();
        if (Clipboard != null && !string.IsNullOrEmpty(ReportTextBox.Text))
        {
            await Clipboard.SetTextAsync(ReportTextBox.Text);
            ActionStatusText.Text = "Markdown report copied to clipboard!";
        }
    }

    // Cosmos tab
    private void OnCosmosToggleClick(object? sender, RoutedEventArgs e)
    {
        CosmosCanvas.IsPlaying = !CosmosCanvas.IsPlaying;
        CosmosToggleBtn.Content = CosmosCanvas.IsPlaying ? "Pause" : "Play";
    }

    private void OnCosmosStars800Click(object? sender, RoutedEventArgs e) => CosmosCanvas.StarCount = 800;
    private void OnCosmosStars1500Click(object? sender, RoutedEventArgs e) => CosmosCanvas.StarCount = 1500;
    private void OnCosmosStars3000Click(object? sender, RoutedEventArgs e) => CosmosCanvas.StarCount = 3000;

    // Prism WebKitGTK tab (lazy mount)
    private void OnMountWebViewClick(object? sender, RoutedEventArgs e)
    {
        if (_webView != null)
        {
            NavigateWebView(WebUrlBox.Text);
            return;
        }

        try
        {
            _webView = new NativeWebView();
            _webView.NavigationCompleted += (_, args) =>
            {
                Dispatcher.UIThread.Post(() =>
                {
                    _webViewStatus = args.IsSuccess ? $"Loaded OK ({WebUrlBox.Text})" : $"Navigation error ({WebUrlBox.Text})";
                    WebStatusText.Text = _webViewStatus;
                    UpdateReportBox();
                });
            };
            WebHostBorder.Child = _webView;
            _webViewStatus = "Mounted NativeWebView (WebKitGTK)";
            WebStatusText.Text = _webViewStatus;
            NavigateWebView(WebUrlBox.Text);
            UpdateReportBox();
        }
        catch (Exception ex)
        {
            _webView = null;
            _webViewStatus = $"Mount FAILED: {ex.GetType().Name}: {ex.Message}";
            WebStatusText.Text = _webViewStatus;
            WebHintText.Text =
                $"{_webViewStatus}\n\nTry:\n1. sudo apt install -y libwebkit2gtk-4.1-0\n2. Launch with ./run.sh --disable-dmabuf\n3. Launch with ./run.sh --x11";
            WebHostBorder.Child = WebPlaceholder;
            UpdateReportBox();
        }
    }

    private void OnUnmountWebViewClick(object? sender, RoutedEventArgs e)
    {
        if (_webView == null) return;
        WebHostBorder.Child = WebPlaceholder;
        _webView = null;
        _webViewStatus = "Unmounted cleanly";
        WebStatusText.Text = _webViewStatus;
        UpdateReportBox();
    }

    private void NavigateWebView(string? urlText)
    {
        if (_webView == null || string.IsNullOrWhiteSpace(urlText)) return;
        var raw = urlText.Trim();
        if (!raw.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            && !raw.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            raw = "https://" + raw;
        }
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

    private void OnWebBackClick(object? sender, RoutedEventArgs e)
    {
        if (_webView?.CanGoBack == true) _webView.GoBack();
    }

    private void OnWebForwardClick(object? sender, RoutedEventArgs e)
    {
        if (_webView?.CanGoForward == true) _webView.GoForward();
    }

    private void OnWebReloadClick(object? sender, RoutedEventArgs e) => _webView?.Refresh();

    private void OnPresetExampleClick(object? sender, RoutedEventArgs e)
    {
        WebUrlBox.Text = "https://example.com";
        if (_webView == null) OnMountWebViewClick(sender, e);
        else NavigateWebView(WebUrlBox.Text);
    }

    private void OnPresetMediumClick(object? sender, RoutedEventArgs e)
    {
        WebUrlBox.Text = "https://medium.com";
        if (_webView == null) OnMountWebViewClick(sender, e);
        else NavigateWebView(WebUrlBox.Text);
    }

    private void OnPresetSubstackClick(object? sender, RoutedEventArgs e)
    {
        WebUrlBox.Text = "https://substack.com";
        if (_webView == null) OnMountWebViewClick(sender, e);
        else NavigateWebView(WebUrlBox.Text);
    }

    private void OnPresetWebGlClick(object? sender, RoutedEventArgs e)
    {
        WebUrlBox.Text = "https://get.webgl.org/";
        if (_webView == null) OnMountWebViewClick(sender, e);
        else NavigateWebView(WebUrlBox.Text);
    }

    // Loreen Veil font check
    private void OnLoreenVeilChanged(object? sender, RoutedEventArgs e)
    {
        _loreenVeiled = LoreenVeilToggle.IsChecked == true;
        LoreenVeilToggle.Content = _loreenVeiled ? "Loreen Veil: ON" : "Loreen Veil: OFF";
        UpdateLoreenSampleFont();
    }

    private void OnLoreenPeekDown(object? sender, PointerPressedEventArgs e)
    {
        _loreenPeeking = true;
        UpdateLoreenSampleFont();
    }

    private void OnLoreenPeekUp(object? sender, PointerReleasedEventArgs e)
    {
        _loreenPeeking = false;
        UpdateLoreenSampleFont();
    }

    private void UpdateLoreenSampleFont()
    {
        var showVeil = _loreenVeiled && !_loreenPeeking;
        if (showVeil && Application.Current?.Resources["LoreenFont"] is FontFamily loreen)
        {
            LoreenSampleText.FontFamily = loreen;
            LoreenSampleText.LetterSpacing = 1.2;
        }
        else
        {
            LoreenSampleText.FontFamily = FontFamily.Default;
            LoreenSampleText.LetterSpacing = 0;
        }
    }
}
