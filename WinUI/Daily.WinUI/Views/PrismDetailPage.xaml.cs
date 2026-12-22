using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Daily.Models;
using Daily.Services;
using Daily_WinUI.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Navigation;
using Microsoft.Web.WebView2.Core;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Windows.ApplicationModel.DataTransfer;
using Windows.Foundation;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
using Windows.UI;

namespace Daily_WinUI.Views;

public sealed partial class PrismDetailPage : Page
{
    private const string DesktopEdgeUserAgent =
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36 Edg/131.0.0.0";

    private const string PrismObserverJs = @"
(function() {
    if (window.__prismWinUIObserver) return;
    window.__prismWinUIObserver = true;

    function post(payload) {
        try {
            if (window.chrome && window.chrome.webview) {
                window.chrome.webview.postMessage(JSON.stringify(payload));
            }
        } catch (e) {}
    }

    function sniffMeta() {
        try {
            var rss = document.querySelector('link[rel=""alternate""][type*=""rss""], link[rel=""alternate""][type*=""atom""], link[rel=""alternate""][type*=""feed+json""]');
            var rssUrl = rss ? rss.href : '';
            var rssTitle = rss ? (rss.title || document.title || '') : '';
            var host = (location.hostname || '').toLowerCase();
            if (!rssUrl && host.endsWith('.substack.com') && host !== 'www.substack.com' && host !== 'open.substack.com') {
                rssUrl = location.protocol + '//' + host + '/feed';
                rssTitle = document.title || host;
            }
            var og = document.querySelector('meta[property=""og:image""], meta[name=""twitter:image""]');
            post({
                kind: 'metadata',
                title: document.title || '',
                ogImage: og ? og.content : '',
                rssUrl: rssUrl,
                rssTitle: rssTitle
            });
        } catch (e) {}
    }
    sniffMeta();

    var selTimer = null;
    document.addEventListener('selectionchange', function() {
        clearTimeout(selTimer);
        selTimer = setTimeout(function() {
            try {
                var sel = window.getSelection();
                var txt = sel ? sel.toString().trim() : '';
                if (txt.length >= 3) {
                    post({ kind: 'selection', text: txt.slice(0, 4000) });
                } else {
                    post({ kind: 'selection_clear' });
                }
            } catch (e) {}
        }, 160);
    }, { passive: true });

    window.__prismExtractDomContext = function() {
        var sel = window.getSelection ? window.getSelection().toString().trim() : '';
        var mainEl = document.querySelector('article, main, [role=""main""]') || document.body;
        var text = mainEl ? (mainEl.innerText || '').replace(/\n{3,}/g, '\n\n').trim().slice(0, 15000) : '';
        return { title: document.title || '', url: location.href, selectedText: sel.slice(0, 3000), bodyText: text };
    };

    window.__prismCaptureImageDataUrl = async function(reqId, imgSrc) {
        var result = '';
        try {
            var resp = await fetch(imgSrc, { credentials: 'include' });
            if (resp.ok) {
                var blob = await resp.blob();
                result = await new Promise(function(resolve) {
                    var r = new FileReader();
                    r.onloadend = function() { resolve(typeof r.result === 'string' ? r.result : ''); };
                    r.onerror = function() { resolve(''); };
                    r.readAsDataURL(blob);
                });
            }
        } catch (e) {}
        if (!result) {
            try {
                var el = Array.from(document.querySelectorAll('img')).find(function(i) { return (i.currentSrc || i.src) === imgSrc; });
                if (el && el.naturalWidth > 0) {
                    var c = document.createElement('canvas');
                    c.width = el.naturalWidth;
                    c.height = el.naturalHeight;
                    var ctx = c.getContext('2d');
                    if (ctx) {
                        ctx.drawImage(el, 0, 0);
                        result = c.toDataURL('image/jpeg', 0.92);
                    }
                }
            } catch (e2) {}
        }
        post({ kind: 'capturedImage', reqId: reqId, dataUrl: result || '' });
    };

    if (!window.__prismAuxClickAttached) {
        window.__prismAuxClickAttached = true;
        document.addEventListener('auxclick', function(e) {
            if (e.button === 1) {
                var a = e.target && e.target.closest ? e.target.closest('a[href]') : null;
                if (a && a.href && /^https?:\/\//i.test(a.href)) {
                    e.preventDefault();
                    post({ kind: 'openLinkInNewTab', url: a.href });
                }
            }
        }, true);
    }
})();
";

    private readonly IPrismService _prismService;
    private readonly IRssFeedService _rssFeedService;

    private Task<CoreWebView2Environment?>? _webEnvInitTask;
    private CoreWebView2Environment? _sharedWebEnv;
    private readonly Dictionary<string, WebView2> _tabWebViews = new();
    private readonly HashSet<string> _tabsCurrentlyInitializing = new();
    private Microsoft.UI.Dispatching.DispatcherQueueTimer? _sleepSweepTimer;

    private string _currentUrl = string.Empty;
    private string? _lastOpenedVaultClipId;
    private string? _focusedVaultClipId;
    private readonly Dictionary<string, Border> _vaultClipCards = new();
    private readonly Dictionary<string, double> _tabZoomFactors = new();
    private string? _draggingTabId;
    private static readonly HttpClient _imageInspectorHttpClient = new() { Timeout = TimeSpan.FromSeconds(12) };
    private string _currentPageTitle = "Start Page";
    private string? _currentOgImageUrl;
    private string? _detectedRssUrl;
    private string? _detectedRssTitle;
    private string _selectedQuoteCandidate = string.Empty;
    private string _vaultFilterType = "all";
    private string _vaultScope = "all"; // "all", "unfiled", or folderId
    private bool _isVaultMultiSelect;
    private readonly HashSet<string> _selectedVaultClipIds = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, TaskCompletionSource<string>> _pendingImageCaptures = new();
    private bool _isStudioPaneOpen = true;
    private bool? _studioFloatOverride;
    private bool _isRetractableVerticalDrawerOpen;
    private bool _isReaderModeActive;
    private bool _isPhotoViewerTabActive;
    private bool _isLoadingWeb;

    private byte[]? _pendingCropPreviewPng;
    private Point? _cropDragStart;
    private Point? _cropDragCurrent;

    private readonly List<PrismCoPilotTurn> _turns = new();

    public PrismDetailPage()
    {
        InitializeComponent();
        _prismService = App.Current.Services.GetRequiredService<IPrismService>();
        _rssFeedService = App.Current.Services.GetRequiredService<IRssFeedService>();

        Loaded += PrismDetailPage_Loaded;
        Unloaded += PrismDetailPage_Unloaded;
        SizeChanged += PrismDetailPage_SizeChanged;
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        if (e.Parameter is string targetUrl && !string.IsNullOrWhiteSpace(targetUrl))
        {
            _prismService.RequestOpenUrlInPrism(targetUrl);
        }
    }

    private async void PrismDetailPage_Loaded(object sender, RoutedEventArgs e)
    {
        if (Frame != App.Current?.MainWindow?.RootFrame)
        {
            BackToDashboardButton.Visibility = Visibility.Collapsed;
            PopOutWindowButton.Visibility = Visibility.Collapsed;
        }

        _prismService.DataChanged -= OnPrismServiceDataChanged;
        _prismService.DataChanged += OnPrismServiceDataChanged;

        Daily_WinUI.Services.SkinManager.SkinChanged -= OnSkinChanged;
        Daily_WinUI.Services.SkinManager.SkinChanged += OnSkinChanged;
        ApplyLcarsChrome();

        await _prismService.EnsureLoadedAsync();
        UpdateSearchEngineBadge();
        await CheckSystemClipboardAsync();
        RefreshAllUiFromService();
        ApplyLayoutState();

        await EnsureSharedEnvironmentAsync();

        string? pending = _prismService.ConsumePendingUrlRequest();
        if (!string.IsNullOrWhiteSpace(pending))
        {
            NavigateActiveTabToUrl(pending);
        }
        else
        {
            await SyncViewportToActiveTabAsync();
        }
    }

    private void PrismDetailPage_Unloaded(object sender, RoutedEventArgs e)
    {
        Daily_WinUI.Services.SkinManager.SkinChanged -= OnSkinChanged;
        _sleepSweepTimer?.Stop();
        if (NavigationCacheMode != NavigationCacheMode.Required)
        {
            _prismService.DataChanged -= OnPrismServiceDataChanged;
        }
    }

    private void OnSkinChanged(Daily_WinUI.Services.AppUiSkin _)
    {
        DispatcherQueue?.TryEnqueue(ApplyLcarsChrome);
    }

    private void ApplyLcarsChrome()
    {
        bool isLcars = Daily_WinUI.Services.SkinManager.IsLcars;
        var p = Daily_WinUI.Services.SkinManager.CurrentPalette;
        Daily_WinUI.Services.LcarsHubChromeHelper.StyleRootGrid(RootGrid, isLcars, p);
        Daily_WinUI.Services.LcarsHubChromeHelper.StyleActionButton(TabScrollLeftButton, null, p.Secondary, isLcars, p);
        Daily_WinUI.Services.LcarsHubChromeHelper.StyleActionButton(TabScrollRightButton, null, p.Secondary, isLcars, p);
        Daily_WinUI.Services.LcarsHubChromeHelper.StyleActionButton(NewTabButton, null, p.Primary, isLcars, p);
        Daily_WinUI.Services.LcarsHubChromeHelper.ApplyRuleToHeaderGrid(HorizontalTabStripRow, "HOLO-VIEWER // PRISM", isLcars, p);
        if (StartPageContainer != null)
        {
            if (isLcars)
                StartPageContainer.Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(p.Canvas);
            else
                StartPageContainer.ClearValue(Control.BackgroundProperty);
        }
        if (VaultPaneGrid != null)
        {
            if (isLcars)
                VaultPaneGrid.Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(p.Canvas);
            else
                VaultPaneGrid.ClearValue(Panel.BackgroundProperty);
        }
        if (VaultBulkActionBar != null)
            Daily_WinUI.Services.LcarsHubChromeHelper.StyleSurfaceBorder(VaultBulkActionBar, p.Primary, isLcars, p, 10);
        if (VaultScopeAllBtn != null) VaultScopeAllBtn.Content = isLcars ? "ALL" : "All";
        if (VaultScopeUnfiledBtn != null) VaultScopeUnfiledBtn.Content = isLcars ? "UNFILED" : "Unfiled";
        if (VaultNewFolderBtn != null) VaultNewFolderBtn.Content = isLcars ? "+ FOLDER" : "+ Folder";
        if (VaultSelectModeBtn != null) VaultSelectModeBtn.Content = isLcars ? "SELECT" : "Select";
        Daily_WinUI.Services.LcarsHubChromeHelper.StyleActionButton(VaultScopeAllBtn, null, p.Primary, isLcars, p);
        Daily_WinUI.Services.LcarsHubChromeHelper.StyleActionButton(VaultScopeUnfiledBtn, null, p.Secondary, isLcars, p);
        Daily_WinUI.Services.LcarsHubChromeHelper.StyleActionButton(VaultNewFolderBtn, null, p.Info, isLcars, p);
        Daily_WinUI.Services.LcarsHubChromeHelper.StyleActionButton(VaultSelectModeBtn, null, p.Accent, isLcars, p);
        if (StudioVaultTabLabel != null)
        {
            StudioVaultTabLabel.Foreground = new Microsoft.UI.Xaml.Media.SolidColorBrush(
                isLcars ? p.Secondary : Windows.UI.Color.FromArgb(0xFF, 0x94, 0xA3, 0xB8));
            if (isLcars && Daily_WinUI.Services.LcarsHubChromeHelper.TryGetLcarsFont() is { } lf)
                StudioVaultTabLabel.FontFamily = lf;
        }
    }

    private void PrismDetailPage_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        ApplyLayoutState();
    }

    private void OnPrismServiceDataChanged(object? sender, EventArgs e)
    {
        DispatcherQueue?.TryEnqueue(async () =>
        {
            RefreshAllUiFromService();
            string? pending = _prismService.ConsumePendingUrlRequest();
            if (!string.IsNullOrWhiteSpace(pending))
            {
                NavigateActiveTabToUrl(pending);
            }
            else
            {
                await SyncViewportToActiveTabAsync();
            }
        });
    }

    public async Task RefreshFromTitleBarAsync()
    {
        await _prismService.SyncWithRemoteAsync();
        RefreshAllUiFromService();
    }

    // ── Pooled Multi-Tab WebView2 Engine & Configurable Sleep Manager ────

    private Task<CoreWebView2Environment?> EnsureSharedEnvironmentAsync()
    {
        if (_webEnvInitTask == null || _webEnvInitTask.IsFaulted || _webEnvInitTask.IsCanceled)
        {
            _webEnvInitTask = InitializeSharedEnvironmentAsync();
        }

        return _webEnvInitTask;
    }

    private async Task<CoreWebView2Environment?> InitializeSharedEnvironmentAsync()
    {
        try
        {
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string sharedUserDataFolder = Path.Combine(localAppData, "Daily.WinUI", "WebView2");
            Directory.CreateDirectory(sharedUserDataFolder);

            var envOptions = new CoreWebView2EnvironmentOptions();
            _sharedWebEnv = await CoreWebView2Environment.CreateWithOptionsAsync(null, sharedUserDataFolder, envOptions);
            return _sharedWebEnv;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[PrismDetailPage] WebView2 env init warning: {ex.Message}");
            return null;
        }
    }

    private async Task<WebView2?> GetOrCreateTabWebViewAsync(PrismTabState tab)
    {
        if (_tabWebViews.TryGetValue(tab.Id, out var existing))
        {
            return existing;
        }

        if (_tabsCurrentlyInitializing.Contains(tab.Id))
        {
            return null;
        }

        _tabsCurrentlyInitializing.Add(tab.Id);
        try
        {
            var env = await EnsureSharedEnvironmentAsync();
            if (env == null)
            {
                return null;
            }

            var wv = new WebView2
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                Visibility = Visibility.Collapsed
            };

            WebViewPoolGrid.Children.Add(wv);

            if (tab.IsPrivate)
            {
                var privateOptions = env.CreateCoreWebView2ControllerOptions();
                privateOptions.IsInPrivateModeEnabled = true;
                await wv.EnsureCoreWebView2Async(env, privateOptions);
            }
            else
            {
                await wv.EnsureCoreWebView2Async(env);
            }

            ConfigureCoreWebView(wv.CoreWebView2, tab.Id, tab.IsPrivate);
            _tabWebViews[tab.Id] = wv;
            _prismService.MarkTabHibernated(tab.Id, false);
            return wv;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[PrismDetailPage] Tab WebView2 init warning: {ex.Message}");
            return null;
        }
        finally
        {
            _tabsCurrentlyInitializing.Remove(tab.Id);
        }
    }

    private WebView2? ActiveWebViewControl
    {
        get
        {
            string? id = _prismService.ActiveTabId;
            return (id != null && _tabWebViews.TryGetValue(id, out var wv)) ? wv : null;
        }
    }

    private void SleepTab(string tabId)
    {
        if (string.Equals(tabId, _prismService.ActiveTabId, StringComparison.Ordinal))
        {
            return;
        }

        if (_tabWebViews.TryGetValue(tabId, out var wv))
        {
            _tabWebViews.Remove(tabId);
            try
            {
                WebViewPoolGrid.Children.Remove(wv);
                wv.Close();
            }
            catch { }
        }

        _prismService.MarkTabHibernated(tabId, true);
        UpdateSleepTimerState();
    }

    private void SleepAllInactiveTabs()
    {
        string? activeId = _prismService.ActiveTabId;
        var inactiveIds = _tabWebViews.Keys.Where(id => !string.Equals(id, activeId, StringComparison.Ordinal)).ToList();
        if (inactiveIds.Count == 0)
        {
            ShowToast("All inactive tabs are already sleeping");
            return;
        }

        foreach (string id in inactiveIds)
        {
            SleepTab(id);
        }

        RenderTabStrip();
        ApplyLayoutState();
        ShowToast($"Put {inactiveIds.Count} inactive {(inactiveIds.Count == 1 ? "tab" : "tabs")} to sleep");
    }

    private void EnforceTabSleepPolicy()
    {
        string? activeId = _prismService.ActiveTabId;
        var tabs = _prismService.Tabs;
        var validIds = new HashSet<string>(tabs.Select(t => t.Id));

        foreach (string goneId in _tabWebViews.Keys.Where(id => !validIds.Contains(id)).ToList())
        {
            if (_tabWebViews.TryGetValue(goneId, out var deadWv))
            {
                _tabWebViews.Remove(goneId);
                try
                {
                    WebViewPoolGrid.Children.Remove(deadWv);
                    deadWv.Close();
                }
                catch { }
            }
        }

        var settings = Daily_WinUI.Services.SettingsService.Load();
        int timeoutMinutes = settings.PrismTabSleepMinutes;
        if (timeoutMinutes > 0)
        {
            long cutoffMs = timeoutMinutes * 60_000L;
            long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            foreach (var tab in tabs)
            {
                if (!string.Equals(tab.Id, activeId, StringComparison.Ordinal) &&
                    _tabWebViews.ContainsKey(tab.Id) &&
                    now - tab.LastAccessedEpochMs >= cutoffMs)
                {
                    SleepTab(tab.Id);
                }
            }
        }

        if (_tabWebViews.Count > PrismTabState.DefaultMaxLiveWebViews)
        {
            var oldestInactive = tabs
                .Where(t => !string.Equals(t.Id, activeId, StringComparison.Ordinal) && _tabWebViews.ContainsKey(t.Id))
                .OrderBy(t => t.LastAccessedEpochMs)
                .ToList();

            foreach (var tab in oldestInactive)
            {
                if (_tabWebViews.Count <= PrismTabState.DefaultMaxLiveWebViews)
                {
                    break;
                }
                SleepTab(tab.Id);
            }
        }

        UpdateSleepTimerState();
    }

    private void UpdateSleepTimerState()
    {
        var settings = Daily_WinUI.Services.SettingsService.Load();
        bool shouldRun = _tabWebViews.Count > 1 && settings.PrismTabSleepMinutes > 0;
        if (shouldRun)
        {
            if (_sleepSweepTimer == null && DispatcherQueue != null)
            {
                _sleepSweepTimer = DispatcherQueue.CreateTimer();
                _sleepSweepTimer.Interval = TimeSpan.FromSeconds(60);
                _sleepSweepTimer.Tick += (_, _) => EnforceTabSleepPolicy();
            }
            if (_sleepSweepTimer != null && !_sleepSweepTimer.IsRunning)
            {
                _sleepSweepTimer.Start();
            }
        }
        else
        {
            _sleepSweepTimer?.Stop();
        }
    }

    private static bool IsWinUIOAuthUrl(string url)
    {
        return url.Contains("accounts.google.com", StringComparison.OrdinalIgnoreCase) ||
               url.Contains("github.com/login", StringComparison.OrdinalIgnoreCase) ||
               url.Contains("appleid.apple.com", StringComparison.OrdinalIgnoreCase) ||
               url.Contains("instagram.com", StringComparison.OrdinalIgnoreCase) ||
               url.Contains("threads.net", StringComparison.OrdinalIgnoreCase) ||
               url.Contains("threads.com", StringComparison.OrdinalIgnoreCase) ||
               url.Contains("facebook.com", StringComparison.OrdinalIgnoreCase) ||
               url.Contains("meta.com", StringComparison.OrdinalIgnoreCase) ||
               url.Contains("x.com", StringComparison.OrdinalIgnoreCase) ||
               url.Contains("twitter.com", StringComparison.OrdinalIgnoreCase) ||
               url.Contains("login.microsoftonline.com", StringComparison.OrdinalIgnoreCase) ||
               url.Contains("auth0.com", StringComparison.OrdinalIgnoreCase) ||
               url.Contains("oauth", StringComparison.OrdinalIgnoreCase) ||
               url.Contains("substack.com", StringComparison.OrdinalIgnoreCase) ||
               url.Contains("medium.com", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsWinUIOAuthCompletionUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return false;
        }

        return url.Contains("accounts.google.com/o/oauth2/approval", StringComparison.OrdinalIgnoreCase) ||
               url.Contains("facebook.com/dialog/close", StringComparison.OrdinalIgnoreCase) ||
               url.Contains("dialog/return/arbiter", StringComparison.OrdinalIgnoreCase) ||
               url.Contains("/oauth/callback", StringComparison.OrdinalIgnoreCase) ||
               url.Contains("close_window", StringComparison.OrdinalIgnoreCase);
    }

    private void ConfigureCoreWebView(CoreWebView2? core, string tabId, bool isPrivate)
    {
        if (core == null)
        {
            return;
        }

        core.Settings.UserAgent = DesktopEdgeUserAgent;
        core.Settings.AreDefaultScriptDialogsEnabled = true;
        core.Settings.IsStatusBarEnabled = false;

        core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
        core.WebResourceRequested += (_, args) =>
        {
            var settings = Daily_WinUI.Services.SettingsService.Load();
            if (PrismShieldRules.ShouldBlockRequest(
                    args.Request.Uri,
                    _currentUrl,
                    settings.PrismShieldEnabled,
                    settings.PrismShieldAllowlist))
            {
                args.Response = core.Environment.CreateWebResourceResponse(null, 204, "No Content", string.Empty);
            }
        };

        core.NavigationStarting += (_, args) =>
        {
            bool isActive = string.Equals(_prismService.ActiveTabId, tabId, StringComparison.Ordinal);
            if (!isActive)
            {
                return;
            }

            _isLoadingWeb = true;
            WebLoadProgressBar.Visibility = Visibility.Visible;
            WebReloadIcon.Glyph = "\uE711";
            FloatingSelectionPill.Visibility = Visibility.Collapsed;

            if (!string.IsNullOrWhiteSpace(args.Uri) && !args.Uri.Equals("about:blank", StringComparison.OrdinalIgnoreCase))
            {
                _currentUrl = args.Uri;
                OmniboxTextBox.Text = args.Uri;
                _prismService.UpdateActiveTabMetadata(url: args.Uri);
                UpdateShieldIndicator();
            }
        };

        core.NavigationCompleted += async (_, _) =>
        {
            bool isActive = string.Equals(_prismService.ActiveTabId, tabId, StringComparison.Ordinal);
            var tabState = _prismService.Tabs.FirstOrDefault(t => string.Equals(t.Id, tabId, StringComparison.Ordinal));
            string finishedUrl = core.Source ?? _currentUrl;
            string finishedTitle = !string.IsNullOrWhiteSpace(core.DocumentTitle) ? core.DocumentTitle : _currentPageTitle;

            if (isActive)
            {
                _isLoadingWeb = false;
                WebLoadProgressBar.Visibility = Visibility.Collapsed;
                WebReloadIcon.Glyph = "\uE72C";
                WebBackButton.IsEnabled = core.CanGoBack || _isReaderModeActive;
                WebForwardButton.IsEnabled = core.CanGoForward;

                if (!string.IsNullOrWhiteSpace(core.DocumentTitle))
                {
                    _currentPageTitle = core.DocumentTitle;
                    _prismService.UpdateActiveTabMetadata(title: core.DocumentTitle);
                    RenderTabStrip();
                }

                UpdateStandaloneImagePill();
                UpdateSaveBookmarkIndicator();
                UpdateZoomIndicator();
                if (_tabZoomFactors.TryGetValue(tabId, out double savedZoom) && Math.Abs(savedZoom - 1.0) > 0.01)
                {
                    try
                    {
                        await core.ExecuteScriptAsync($"document.documentElement.style.zoom='{savedZoom.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)}';");
                    }
                    catch { }
                }
                ApplyVaultFilter();
            }

            if (tabState != null && !string.IsNullOrWhiteSpace(finishedUrl))
            {
                _ = _prismService.RecordHistoryVisitAsync(finishedUrl, finishedTitle, tabState.IsPrivate);
            }

            try
            {
                await core.ExecuteScriptAsync(PrismObserverJs);
            }
            catch { }
        };

        core.DocumentTitleChanged += (_, _) =>
        {
            if (string.Equals(_prismService.ActiveTabId, tabId, StringComparison.Ordinal) &&
                !string.IsNullOrWhiteSpace(core.DocumentTitle))
            {
                _currentPageTitle = core.DocumentTitle;
                _prismService.UpdateActiveTabMetadata(title: core.DocumentTitle);
                RenderTabStrip();
            }
        };

        core.WebMessageReceived += (_, args) =>
        {
            if (!string.Equals(_prismService.ActiveTabId, tabId, StringComparison.Ordinal))
            {
                return;
            }

            try
            {
                string raw = args.TryGetWebMessageAsString();
                if (string.IsNullOrWhiteSpace(raw))
                {
                    return;
                }

                var msg = JObject.Parse(raw);
                string kind = msg["kind"]?.ToString() ?? string.Empty;
                switch (kind)
                {
                    case "metadata":
                        string title = msg["title"]?.ToString() ?? string.Empty;
                        if (!string.IsNullOrWhiteSpace(title))
                        {
                            _currentPageTitle = title;
                        }

                        _currentOgImageUrl = msg["ogImage"]?.ToString();
                        _detectedRssUrl = msg["rssUrl"]?.ToString();
                        _detectedRssTitle = msg["rssTitle"]?.ToString();
                        DetectedRssButton.Visibility = !string.IsNullOrWhiteSpace(_detectedRssUrl) ? Visibility.Visible : Visibility.Collapsed;
                        _prismService.UpdateActiveTabMetadata(
                            title: _currentPageTitle,
                            detectedRssUrl: string.IsNullOrWhiteSpace(_detectedRssUrl) ? null : _detectedRssUrl,
                            detectedRssTitle: string.IsNullOrWhiteSpace(_detectedRssTitle) ? null : _detectedRssTitle);
                        break;

                    case "selection":
                        string sel = msg["text"]?.ToString() ?? string.Empty;
                        if (sel.Length >= 3)
                        {
                            _selectedQuoteCandidate = sel;
                            FloatingSelectionPill.Visibility = Visibility.Visible;
                        }
                        break;

                    case "selection_clear":
                        FloatingSelectionPill.Visibility = Visibility.Collapsed;
                        break;

                    case "capturedImage":
                        string reqId = msg["reqId"]?.ToString() ?? string.Empty;
                        string dataUrl = msg["dataUrl"]?.ToString() ?? string.Empty;
                        if (!string.IsNullOrEmpty(reqId) && _pendingImageCaptures.TryRemove(reqId, out var tcs))
                        {
                            tcs.TrySetResult(dataUrl);
                        }
                        break;

                    case "openLinkInNewTab":
                        string midUrl = msg["url"]?.ToString() ?? string.Empty;
                        if (!string.IsNullOrWhiteSpace(midUrl))
                        {
                            bool openFg = !Daily_WinUI.Services.SettingsService.Load().PrismOpenNewTabsInBackground;
                            _prismService.OpenNewTab(midUrl, isPrivate: isPrivate, selectImmediately: openFg);
                            if (!openFg)
                            {
                                ShowToast("Opened in Background Tab");
                            }
                            else
                            {
                                var syncTask = SyncViewportToActiveTabAsync();
                            }
                        }
                        break;
                }
            }
            catch { }
        };

        // Native right-click link & image actions inside Prism (Open in New/Background/Private Tab + Save Image to Vault)
        core.ContextMenuRequested += (_, args) =>
        {
            for (int i = args.MenuItems.Count - 1; i >= 0; i--)
            {
                string itemName = args.MenuItems[i].Name;
                if (itemName == "openLinkInNewWindow" || itemName == "saveImageAs" || itemName == "saveLinkAs")
                {
                    args.MenuItems.RemoveAt(i);
                }
            }

            int insertIndex = 0;

            if (args.ContextMenuTarget.HasLinkUri && !string.IsNullOrWhiteSpace(args.ContextMenuTarget.LinkUri))
            {
                string linkUri = args.ContextMenuTarget.LinkUri;
                var openNewTabItem = core.Environment.CreateContextMenuItem(
                    "Open Link in New Prism Tab",
                    null,
                    CoreWebView2ContextMenuItemKind.Command);
                openNewTabItem.CustomItemSelected += (_, _) =>
                {
                    DispatcherQueue?.TryEnqueue(() =>
                    {
                        bool selectFg = !Daily_WinUI.Services.SettingsService.Load().PrismOpenNewTabsInBackground;
                        _prismService.OpenNewTab(linkUri, isPrivate: isPrivate, selectImmediately: selectFg);
                        if (!selectFg) ShowToast("Opened in Background Tab");
                    });
                };
                args.MenuItems.Insert(insertIndex++, openNewTabItem);

                var openBgTabItem = core.Environment.CreateContextMenuItem(
                    "Open Link in Background Tab",
                    null,
                    CoreWebView2ContextMenuItemKind.Command);
                openBgTabItem.CustomItemSelected += (_, _) =>
                {
                    DispatcherQueue?.TryEnqueue(() =>
                    {
                        _prismService.OpenNewTab(linkUri, isPrivate: isPrivate, selectImmediately: false);
                        ShowToast("Opened in Background Tab");
                    });
                };
                args.MenuItems.Insert(insertIndex++, openBgTabItem);

                var openPrivTabItem = core.Environment.CreateContextMenuItem(
                    "Open Link in Private Tab",
                    null,
                    CoreWebView2ContextMenuItemKind.Command);
                openPrivTabItem.CustomItemSelected += (_, _) =>
                {
                    DispatcherQueue?.TryEnqueue(() =>
                    {
                        _prismService.OpenNewTab(linkUri, isPrivate: true, selectImmediately: true);
                    });
                };
                args.MenuItems.Insert(insertIndex++, openPrivTabItem);

                var saveLinkItem = core.Environment.CreateContextMenuItem(
                    "Save Link to Prism Vault",
                    null,
                    CoreWebView2ContextMenuItemKind.Command);
                saveLinkItem.CustomItemSelected += async (_, _) =>
                {
                    await _prismService.SaveLinkClipAsync(linkUri, PrismSearchEngineHelper.ExtractCleanDomain(linkUri), _currentOgImageUrl);
                    DispatcherQueue?.TryEnqueue(() => ShowToast("Saved Link to Prism Vault"));
                };
                args.MenuItems.Insert(insertIndex++, saveLinkItem);
            }

            bool hasImgSource = !string.IsNullOrWhiteSpace(args.ContextMenuTarget.SourceUri) &&
                (args.ContextMenuTarget.Kind == CoreWebView2ContextMenuTargetKind.Image || args.ContextMenuTarget.HasSourceUri);
            if (hasImgSource)
            {
                string imgSrc = args.ContextMenuTarget.SourceUri;
                var saveImgItem = core.Environment.CreateContextMenuItem(
                    "Save Image to Prism Vault",
                    null,
                    CoreWebView2ContextMenuItemKind.Command);
                saveImgItem.CustomItemSelected += async (_, _) =>
                {
                    await CaptureAndSaveImageToVaultAsync(core, imgSrc, _currentPageTitle);
                };
                args.MenuItems.Insert(insertIndex++, saveImgItem);

                var saveCopyItem = core.Environment.CreateContextMenuItem(
                    "Save Copy",
                    null,
                    CoreWebView2ContextMenuItemKind.Command);
                saveCopyItem.CustomItemSelected += async (_, _) =>
                {
                    var bytes = await CaptureImageBytesAsync(core, imgSrc);
                    if (bytes == null || bytes.Length == 0)
                    {
                        DispatcherQueue?.TryEnqueue(() => ShowToast("Could not capture image copy"));
                        return;
                    }
                    DispatcherQueue?.TryEnqueue(async () =>
                    {
                        try
                        {
                            var picker = new Windows.Storage.Pickers.FileSavePicker
                            {
                                SuggestedFileName = Regex.Replace(string.IsNullOrWhiteSpace(_currentPageTitle) ? "prism_image" : _currentPageTitle, @"[^\w\-]+", "_"),
                                SuggestedStartLocation = Windows.Storage.Pickers.PickerLocationId.PicturesLibrary
                            };
                            picker.FileTypeChoices.Add("PNG Image", new List<string> { ".png" });
                            picker.FileTypeChoices.Add("JPEG Image", new List<string> { ".jpg" });
                            var hwnd = GetHostWindowHandle();
                            if (hwnd != IntPtr.Zero)
                            {
                                WinRT.Interop.InitializeWithWindow.Initialize(picker, hwnd);
                            }
                            var file = await picker.PickSaveFileAsync();
                            if (file != null)
                            {
                                await Windows.Storage.FileIO.WriteBytesAsync(file, bytes);
                                ShowToast($"Saved Copy to {file.Name}");
                            }
                        }
                        catch (Exception ex)
                        {
                            ShowToast($"Save Copy failed: {ex.Message}");
                        }
                    });
                };
                args.MenuItems.Insert(insertIndex++, saveCopyItem);

                var openImgTabItem = core.Environment.CreateContextMenuItem(
                    "Open Image in New Prism Tab",
                    null,
                    CoreWebView2ContextMenuItemKind.Command);
                openImgTabItem.CustomItemSelected += (_, _) =>
                {
                    DispatcherQueue?.TryEnqueue(() =>
                    {
                        bool selectFg = !Daily_WinUI.Services.SettingsService.Load().PrismOpenNewTabsInBackground;
                        _prismService.OpenNewTab(imgSrc, title: "Image", isPrivate: isPrivate, selectImmediately: selectFg);
                        if (!selectFg) ShowToast("Opened Image in Background Tab");
                    });
                };
                args.MenuItems.Insert(insertIndex++, openImgTabItem);

                var inspectImgItem = core.Environment.CreateContextMenuItem(
                    "Inspect Image (Zoom / Rotate / Crop)",
                    null,
                    CoreWebView2ContextMenuItemKind.Command);
                inspectImgItem.CustomItemSelected += (_, _) =>
                {
                    DispatcherQueue?.TryEnqueue(() =>
                    {
                        var inspectorTask = OpenEphemeralImageInspectorDialogAsync(imgSrc, _currentPageTitle, captureCore: core);
                    });
                };
                args.MenuItems.Insert(insertIndex++, inspectImgItem);
            }
        };

        // Intercept browser image downloads into Prism Vault rather than external Downloads folder
        core.DownloadStarting += async (_, args) =>
        {
            string dlUri = args.DownloadOperation?.Uri ?? string.Empty;
            string mime = args.DownloadOperation?.MimeType ?? string.Empty;
            string lowerNoQuery = dlUri.Split('?')[0].ToLowerInvariant();
            bool isImage = mime.StartsWith("image/", StringComparison.OrdinalIgnoreCase) ||
                lowerNoQuery.EndsWith(".jpg") || lowerNoQuery.EndsWith(".jpeg") ||
                lowerNoQuery.EndsWith(".png") || lowerNoQuery.EndsWith(".webp") ||
                lowerNoQuery.EndsWith(".gif") || lowerNoQuery.EndsWith(".avif") ||
                lowerNoQuery.EndsWith(".heic") || lowerNoQuery.EndsWith(".bmp");
            if (isImage && !string.IsNullOrWhiteSpace(dlUri))
            {
                args.Cancel = true;
                args.Handled = true;
                await CaptureAndSaveImageToVaultAsync(core, dlUri, _currentPageTitle);
            }
        };

        // OAuth / SSO popup delegation + target="_blank" new tab routing
        core.NewWindowRequested += async (_, args) =>
        {
            if (string.IsNullOrWhiteSpace(args.Uri))
            {
                return;
            }

            string target = args.Uri;
            bool isSsoFlow = IsWinUIOAuthUrl(target);

            if (!isSsoFlow || isPrivate)
            {
                args.Handled = true;
                bool selectFg = !Daily_WinUI.Services.SettingsService.Load().PrismOpenNewTabsInBackground;
                _prismService.OpenNewTab(target, isPrivate: isPrivate, selectImmediately: selectFg);
                if (selectFg)
                {
                    await SyncViewportToActiveTabAsync();
                }
                else
                {
                    ShowToast("Opened in Background Tab");
                }
                return;
            }

            var deferral = args.GetDeferral();
            try
            {
                OAuthPopupOverlay.Visibility = Visibility.Visible;
                if (_sharedWebEnv != null && OAuthPopupWebView.CoreWebView2 == null)
                {
                    await OAuthPopupWebView.EnsureCoreWebView2Async(_sharedWebEnv);
                    OAuthPopupWebView.CoreWebView2.Settings.UserAgent = DesktopEdgeUserAgent;
                    OAuthPopupWebView.CoreWebView2.WindowCloseRequested += (_, _) =>
                    {
                        OAuthPopupOverlay.Visibility = Visibility.Collapsed;
                        ActiveWebViewControl?.CoreWebView2?.Reload();
                    };
                    OAuthPopupWebView.CoreWebView2.NavigationCompleted += (_, _) =>
                    {
                        if (IsWinUIOAuthCompletionUrl(OAuthPopupWebView.CoreWebView2?.Source))
                        {
                            OAuthPopupOverlay.Visibility = Visibility.Collapsed;
                            ActiveWebViewControl?.CoreWebView2?.Reload();
                        }
                    };
                }

                if (OAuthPopupWebView.CoreWebView2 != null)
                {
                    args.NewWindow = OAuthPopupWebView.CoreWebView2;
                    args.Handled = true;
                }
            }
            catch
            {
                OAuthPopupOverlay.Visibility = Visibility.Collapsed;
            }
            finally
            {
                deferral.Complete();
            }
        };
    }

    // ── Viewport & Layout State Synchronization ───────────────────────────────

    private void RefreshAllUiFromService()
    {
        RenderTabStrip();
        SpeedDialGridView.ItemsSource = _prismService.PinnedSites;

        var recent = _prismService.Clips.Take(5).ToList();
        StartPageRecentItemsControl.ItemsSource = recent;
        StartPageRecentPanel.Visibility = recent.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        string? clipCandidate = _prismService.ClipboardCandidateUrl;
        if (!string.IsNullOrWhiteSpace(clipCandidate))
        {
            ClipboardUrlText.Text = clipCandidate;
            ClipboardBanner.Visibility = Visibility.Visible;
        }
        else
        {
            ClipboardBanner.Visibility = Visibility.Collapsed;
        }

        int totalClips = _prismService.Clips.Count;
        StudioVaultTabLabel.Text = $"💎 Vault ({totalClips})";
        StudioButtonCountText.Text = totalClips > 0 ? $"Studio ({totalClips})" : "Studio";

        if (ReopenClosedTabMenuItem != null)
        {
            ReopenClosedTabMenuItem.IsEnabled = _prismService.RecentlyClosedTabs.Count > 0;
        }

        int trashCount = _prismService.TrashedClips.Count + _prismService.TrashedFolders.Count + _prismService.TrashedPinnedSites.Count;
        if (StudioTrashBtn != null)
        {
            ToolTipService.SetToolTip(StudioTrashBtn, trashCount > 0 ? $"Vault Trash ({trashCount})" : "Vault Trash (Recently Deleted)");
        }
        if (StudioTrashIcon != null)
        {
            StudioTrashIcon.Foreground = new SolidColorBrush(trashCount > 0 ? Color.FromArgb(255, 248, 113, 113) : Colors.White);
        }
        if (VaultTrashMenuItem != null)
        {
            VaultTrashMenuItem.Text = trashCount > 0 ? $"Vault Trash ({trashCount})" : "Vault Trash";
        }

        ApplyVaultFilter();
        UpdateShieldIndicator();
        ApplyLayoutState();
    }

    private void ApplyLayoutState()
    {
        if (HorizontalTabStripRow == null || MainWorkspaceGrid == null)
        {
            return;
        }

        var settings = Daily_WinUI.Services.SettingsService.Load();
        double width = ActualWidth > 0 ? ActualWidth : 1200;
        bool useVerticalTabs = settings.PrismVerticalTabsEnabled;
        bool canPinVertical = width >= 920;
        bool isFixedVertical = useVerticalTabs && canPinVertical && settings.PrismVerticalTabsPinned;
        bool isFloatingVertical = useVerticalTabs && !isFixedVertical;

        HorizontalTabStripRow.Visibility = useVerticalTabs ? Visibility.Collapsed : Visibility.Visible;
        VerticalTabsBadgeCount.Text = _prismService.Tabs.Count.ToString();
        VerticalTabsBadgeCount.Visibility = (isFloatingVertical && !_isRetractableVerticalDrawerOpen)
            ? Visibility.Visible
            : Visibility.Collapsed;

        VerticalTabsToggleButton.Background = new SolidColorBrush(
            useVerticalTabs ? Color.FromArgb(44, 0, 229, 255) : Color.FromArgb(20, 255, 255, 255));
        VerticalTabsToggleIcon.Foreground = new SolidColorBrush(
            useVerticalTabs ? Color.FromArgb(255, 0, 229, 255) : Colors.White);

        ToggleVerticalTabsMenuItem.Text = useVerticalTabs ? "Use Horizontal Tab Bar" : "Use Vertical Tabs Sidebar";
        ToggleVerticalPinMenuItem.IsEnabled = useVerticalTabs && canPinVertical;
        ToggleVerticalPinMenuItem.Text = settings.PrismVerticalTabsPinned ? "Float / Retract Sidebar" : "Pin Left Sidebar Fixed";
        SleepInactiveNowMenuItem.IsEnabled = _tabWebViews.Count > 1;
        VerticalSleepBadgeText.Text = PrismTabState.FormatShortSleepLabel(settings.PrismTabSleepMinutes);

        // Configure Vertical Tabs Border (Docked Col 0 vs Floating Left Overlay Card)
        if (isFixedVertical)
        {
            VerticalTabsColumn.Width = new GridLength(226);
            VerticalTabsSplitterColumn.Width = new GridLength(1);
            VerticalTabsSplitterLine.Visibility = Visibility.Visible;
            VerticalTabsBackdrop.Visibility = Visibility.Collapsed;
            VerticalTabsBorder.Visibility = Visibility.Visible;
            VerticalTabsCloseDrawerButton.Visibility = Visibility.Collapsed;

            Grid.SetColumn(VerticalTabsBorder, 0);
            Grid.SetColumnSpan(VerticalTabsBorder, 1);
            VerticalTabsBorder.Width = double.NaN;
            VerticalTabsBorder.HorizontalAlignment = HorizontalAlignment.Stretch;
            VerticalTabsBorder.Margin = new Thickness(0);
            VerticalTabsBorder.CornerRadius = new CornerRadius(0);
            VerticalTabsBorder.BorderThickness = new Thickness(0);
        }
        else if (isFloatingVertical && _isRetractableVerticalDrawerOpen)
        {
            VerticalTabsColumn.Width = new GridLength(0);
            VerticalTabsSplitterColumn.Width = new GridLength(0);
            VerticalTabsSplitterLine.Visibility = Visibility.Collapsed;
            VerticalTabsBackdrop.Visibility = Visibility.Visible;
            VerticalTabsBorder.Visibility = Visibility.Visible;
            VerticalTabsCloseDrawerButton.Visibility = Visibility.Visible;

            Grid.SetColumn(VerticalTabsBorder, 0);
            Grid.SetColumnSpan(VerticalTabsBorder, 5);
            VerticalTabsBorder.Width = 256;
            VerticalTabsBorder.HorizontalAlignment = HorizontalAlignment.Left;
            VerticalTabsBorder.Margin = new Thickness(12);
            VerticalTabsBorder.CornerRadius = new CornerRadius(16);
            VerticalTabsBorder.BorderBrush = new SolidColorBrush(Color.FromArgb(42, 255, 255, 255));
            VerticalTabsBorder.BorderThickness = new Thickness(1);
        }
        else
        {
            VerticalTabsColumn.Width = new GridLength(0);
            VerticalTabsSplitterColumn.Width = new GridLength(0);
            VerticalTabsSplitterLine.Visibility = Visibility.Collapsed;
            VerticalTabsBackdrop.Visibility = Visibility.Collapsed;
            VerticalTabsBorder.Visibility = Visibility.Collapsed;
        }

        VerticalTabsPinIcon.Foreground = new SolidColorBrush(
            isFixedVertical ? Color.FromArgb(255, 0, 229, 255) : Color.FromArgb(200, 255, 255, 255));
        VerticalTabsPinButton.Visibility = canPinVertical ? Visibility.Visible : Visibility.Collapsed;

        // Configure Studio Pane (Docked Col 4 vs Floating Right Overlay Card)
        bool canDockStudio = width >= 880;
        bool isFloatingStudio = !canDockStudio || (_studioFloatOverride ?? false);
        ToggleStudioFloatMenuItem.IsEnabled = canDockStudio;
        ToggleStudioFloatMenuItem.Text = isFloatingStudio ? "Dock Studio Pane" : "Float Studio Pane";
        if (OpenNewTabsInBackgroundMenuItem != null)
        {
            OpenNewTabsInBackgroundMenuItem.IsChecked = settings.PrismOpenNewTabsInBackground;
        }
        if (PinPhotosTabMenuItem != null)
        {
            PinPhotosTabMenuItem.IsChecked = _prismService.IsPhotoViewerPinned;
        }
        if (LocalOnlyVaultMenuItem != null)
        {
            LocalOnlyVaultMenuItem.IsChecked = _prismService.IsLocalOnlyMode;
        }
        UpdateVaultPrivacyToggleButton();
        StudioFloatToggleBtn.Visibility = canDockStudio ? Visibility.Visible : Visibility.Collapsed;
        StudioFloatToggleIcon.Glyph = isFloatingStudio ? "\uE8A1" : "\uE8A7";

        if (!_isStudioPaneOpen)
        {
            StudioSplitterColumn.Width = new GridLength(0);
            StudioPaneColumn.Width = new GridLength(0);
            StudioSplitterLine.Visibility = Visibility.Collapsed;
            StudioFloatingBackdrop.Visibility = Visibility.Collapsed;
            StudioPaneRoot.Visibility = Visibility.Collapsed;
        }
        else if (isFloatingStudio)
        {
            StudioSplitterColumn.Width = new GridLength(0);
            StudioPaneColumn.Width = new GridLength(0);
            StudioSplitterLine.Visibility = Visibility.Collapsed;
            StudioFloatingBackdrop.Visibility = Visibility.Visible;
            StudioPaneRoot.Visibility = Visibility.Visible;

            Grid.SetColumn(StudioPaneRoot, 0);
            Grid.SetColumnSpan(StudioPaneRoot, 5);
            StudioPaneRoot.Width = Math.Min(380, Math.Max(290, width - 32));
            StudioPaneRoot.HorizontalAlignment = HorizontalAlignment.Right;
            StudioPaneRoot.Margin = new Thickness(12);
            StudioPaneRoot.CornerRadius = new CornerRadius(16);
            StudioPaneRoot.BorderBrush = new SolidColorBrush(Color.FromArgb(42, 255, 255, 255));
            StudioPaneRoot.BorderThickness = new Thickness(1);
        }
        else
        {
            StudioSplitterColumn.Width = new GridLength(1);
            StudioPaneColumn.Width = new GridLength(35, GridUnitType.Star);
            StudioSplitterLine.Visibility = Visibility.Visible;
            StudioFloatingBackdrop.Visibility = Visibility.Collapsed;
            StudioPaneRoot.Visibility = Visibility.Visible;

            Grid.SetColumn(StudioPaneRoot, 4);
            Grid.SetColumnSpan(StudioPaneRoot, 1);
            StudioPaneRoot.Width = double.NaN;
            StudioPaneRoot.HorizontalAlignment = HorizontalAlignment.Stretch;
            StudioPaneRoot.Margin = new Thickness(0);
            StudioPaneRoot.CornerRadius = new CornerRadius(0);
            StudioPaneRoot.BorderThickness = new Thickness(0);
        }
    }

    private MenuFlyout BuildTabContextMenu(PrismTabState tab, bool isActive)
    {
        var flyout = new MenuFlyout();

        var dupItem = new MenuFlyoutItem { Text = "Duplicate Tab" };
        dupItem.Click += (_, _) => _prismService.DuplicateTab(tab.Id);
        flyout.Items.Add(dupItem);

        if (!isActive && !tab.IsHibernated && !tab.IsStartPage)
        {
            var sleepItem = new MenuFlyoutItem { Text = "Put Tab to Sleep" };
            sleepItem.Click += (_, _) =>
            {
                SleepTab(tab.Id);
                RenderTabStrip();
                ApplyLayoutState();
                ShowToast("Tab put to sleep");
            };
            flyout.Items.Add(sleepItem);
        }

        if (_prismService.Tabs.Count > 1)
        {
            var tabsList = _prismService.Tabs;
            int tabIdx = -1;
            for (int i = 0; i < tabsList.Count; i++)
            {
                if (string.Equals(tabsList[i].Id, tab.Id, StringComparison.Ordinal))
                {
                    tabIdx = i;
                    break;
                }
            }
            if (tabIdx > 0)
            {
                var moveLeft = new MenuFlyoutItem { Text = "Move Tab Earlier" };
                moveLeft.Click += (_, _) =>
                {
                    _prismService.MoveTabByOffset(tab.Id, -1);
                    RenderTabStrip();
                };
                flyout.Items.Add(moveLeft);
            }
            if (tabIdx >= 0 && tabIdx + 1 < tabsList.Count)
            {
                var moveRight = new MenuFlyoutItem { Text = "Move Tab Later" };
                moveRight.Click += (_, _) =>
                {
                    _prismService.MoveTabByOffset(tab.Id, 1);
                    RenderTabStrip();
                };
                flyout.Items.Add(moveRight);
            }

            flyout.Items.Add(new MenuFlyoutSeparator());

            var closeItem = new MenuFlyoutItem { Text = "Close Tab" };
            closeItem.Click += (_, _) =>
            {
                _prismService.CloseTab(tab.Id);
                _ = SyncViewportToActiveTabAsync();
            };
            flyout.Items.Add(closeItem);

            var closeOthersItem = new MenuFlyoutItem { Text = "Close Other Tabs" };
            closeOthersItem.Click += (_, _) =>
            {
                _prismService.CloseOtherTabs(tab.Id);
                _ = SyncViewportToActiveTabAsync();
            };
            flyout.Items.Add(closeOthersItem);
        }

        return flyout;
    }

    private void RenderTabStrip()
    {
        TabPillsPanel.Children.Clear();
        VerticalTabsListPanel.Children.Clear();
        string? activeId = _prismService.ActiveTabId;
        var tabs = _prismService.Tabs;

        VerticalTabsHeaderCount.Text = $"Tabs ({tabs.Count})";
        VerticalTabsLiveCountText.Text = $"{_tabWebViews.Count} live";

        int activeIdx = 0;
        for (int i = 0; i < tabs.Count; i++)
        {
            if (tabs[i].Id == activeId)
            {
                activeIdx = i;
                break;
            }
        }

        if (TabScrollLeftButton != null && TabScrollRightButton != null)
        {
            bool multi = tabs.Count > 1;
            TabScrollLeftButton.Visibility = multi ? Visibility.Visible : Visibility.Collapsed;
            TabScrollRightButton.Visibility = multi ? Visibility.Visible : Visibility.Collapsed;
            TabScrollLeftButton.IsEnabled = activeIdx > 0;
            TabScrollRightButton.IsEnabled = activeIdx + 1 < tabs.Count;
        }

        Button? activePillButton = null;

        // Pinnable Non-Closable Photo Viewer Tab (index 0 in Horizontal & Vertical tab bars; 0 MB WebView2 RAM)
        if (_prismService.IsPhotoViewerPinned)
        {
            var hPhotoStack = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, VerticalAlignment = VerticalAlignment.Center };
            hPhotoStack.Children.Add(new FontIcon
            {
                Glyph = "\uEB9F",
                FontFamily = new FontFamily("Segoe Fluent Icons"),
                FontSize = 11,
                Foreground = new SolidColorBrush(_isPhotoViewerTabActive ? Colors.Black : Color.FromArgb(255, 0, 229, 255))
            });
            hPhotoStack.Children.Add(new TextBlock
            {
                Text = "Photos",
                FontSize = 11.5,
                FontWeight = Microsoft.UI.Text.FontWeights.Bold,
                Foreground = new SolidColorBrush(_isPhotoViewerTabActive ? Colors.Black : Colors.White),
                VerticalAlignment = VerticalAlignment.Center
            });
            var hPhotoFlyout = new MenuFlyout();
            var hPopOutItem = new MenuFlyoutItem { Text = "Open Photo Viewer in Separate Window" };
            hPopOutItem.Click += OpenPhotoViewerWindow_Click;
            hPhotoFlyout.Items.Add(hPopOutItem);
            hPhotoFlyout.Items.Add(new MenuFlyoutSeparator());
            var hUnpinItem = new MenuFlyoutItem { Text = "Unpin Photos Tab" };
            hUnpinItem.Click += (_, _) => UnpinPhotosTab();
            hPhotoFlyout.Items.Add(hUnpinItem);
            var hPhotoBtn = new Button
            {
                Content = hPhotoStack,
                Height = 30,
                Padding = new Thickness(11, 0, 11, 0),
                CornerRadius = new CornerRadius(15),
                CanDrag = false,
                AllowDrop = false,
                Background = new SolidColorBrush(_isPhotoViewerTabActive ? Color.FromArgb(255, 0, 229, 255) : Color.FromArgb(28, 255, 255, 255)),
                BorderBrush = new SolidColorBrush(_isPhotoViewerTabActive ? Color.FromArgb(255, 0, 229, 255) : Color.FromArgb(72, 0, 229, 255)),
                BorderThickness = new Thickness(1),
                ContextFlyout = hPhotoFlyout
            };
            hPhotoBtn.Click += (_, _) => OpenPhotoViewerTab();
            TabPillsPanel.Children.Add(hPhotoBtn);

            var vPhotoGrid = new Grid { ColumnSpacing = 8 };
            vPhotoGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            vPhotoGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            vPhotoGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var vPhotoIcon = new FontIcon
            {
                Glyph = "\uEB9F",
                FontFamily = new FontFamily("Segoe Fluent Icons"),
                FontSize = 12,
                Foreground = new SolidColorBrush(_isPhotoViewerTabActive ? Colors.Black : Color.FromArgb(255, 0, 229, 255)),
                VerticalAlignment = VerticalAlignment.Center
            };
            var vPhotoText = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center };
            vPhotoText.Children.Add(new TextBlock
            {
                Text = "Photos",
                FontSize = 11.5,
                FontWeight = Microsoft.UI.Text.FontWeights.Bold,
                Foreground = new SolidColorBrush(_isPhotoViewerTabActive ? Colors.Black : Colors.White)
            });
            vPhotoText.Children.Add(new TextBlock
            {
                Text = "Vault & Local",
                FontSize = 9.5,
                Foreground = new SolidColorBrush(_isPhotoViewerTabActive ? Color.FromArgb(180, 0, 0, 0) : Color.FromArgb(120, 255, 255, 255))
            });
            var vPinIcon = new FontIcon
            {
                Glyph = "\uE718",
                FontFamily = new FontFamily("Segoe Fluent Icons"),
                FontSize = 9.5,
                Foreground = new SolidColorBrush(_isPhotoViewerTabActive ? Color.FromArgb(170, 0, 0, 0) : Color.FromArgb(190, 0, 229, 255)),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(vPhotoIcon, 0);
            Grid.SetColumn(vPhotoText, 1);
            Grid.SetColumn(vPinIcon, 2);
            vPhotoGrid.Children.Add(vPhotoIcon);
            vPhotoGrid.Children.Add(vPhotoText);
            vPhotoGrid.Children.Add(vPinIcon);
            var vPhotoFlyout = new MenuFlyout();
            var vPopOutItem = new MenuFlyoutItem { Text = "Open Photo Viewer in Separate Window" };
            vPopOutItem.Click += OpenPhotoViewerWindow_Click;
            vPhotoFlyout.Items.Add(vPopOutItem);
            vPhotoFlyout.Items.Add(new MenuFlyoutSeparator());
            var vUnpinItem = new MenuFlyoutItem { Text = "Unpin Photos Tab" };
            vUnpinItem.Click += (_, _) => UnpinPhotosTab();
            vPhotoFlyout.Items.Add(vUnpinItem);
            var vPhotoBtn = new Button
            {
                Content = vPhotoGrid,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Padding = new Thickness(9, 7, 9, 7),
                CornerRadius = new CornerRadius(10),
                CanDrag = false,
                AllowDrop = false,
                Background = new SolidColorBrush(_isPhotoViewerTabActive ? Color.FromArgb(255, 0, 229, 255) : Color.FromArgb(22, 255, 255, 255)),
                BorderBrush = new SolidColorBrush(_isPhotoViewerTabActive ? Color.FromArgb(255, 0, 229, 255) : Color.FromArgb(72, 0, 229, 255)),
                BorderThickness = new Thickness(1),
                ContextFlyout = vPhotoFlyout
            };
            vPhotoBtn.Click += (_, _) =>
            {
                _isRetractableVerticalDrawerOpen = false;
                ApplyLayoutState();
                OpenPhotoViewerTab();
            };
            VerticalTabsListPanel.Children.Add(vPhotoBtn);
        }

        foreach (var tab in tabs)
        {
            bool isActive = !_isPhotoViewerTabActive && tab.Id == activeId;
            bool isSavedInVault = _prismService.FindActiveClipMatchingUrl(tab.Url) != null;

            // 1. Horizontal Pill
            var pillGrid = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };

            if (tab.IsPrivate)
            {
                pillGrid.Children.Add(new FontIcon
                {
                    Glyph = "\uE727",
                    FontFamily = new FontFamily("Segoe Fluent Icons"),
                    FontSize = 11,
                    Foreground = new SolidColorBrush(Color.FromArgb(255, 168, 85, 247))
                });
            }

            pillGrid.Children.Add(new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(tab.Title) ? "Tab" : tab.Title,
                FontSize = 11.5,
                FontWeight = isActive ? Microsoft.UI.Text.FontWeights.Bold : Microsoft.UI.Text.FontWeights.SemiBold,
                MaxWidth = 140,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = new SolidColorBrush(isActive
                    ? Colors.White
                    : (tab.IsHibernated ? Color.FromArgb(135, 255, 255, 255) : Color.FromArgb(195, 255, 255, 255)))
            });

            if (isSavedInVault)
            {
                pillGrid.Children.Add(new FontIcon
                {
                    Glyph = "\uE8A4",
                    FontFamily = new FontFamily("Segoe Fluent Icons"),
                    FontSize = 9.5,
                    Foreground = new SolidColorBrush(Color.FromArgb(255, 0, 229, 255))
                });
            }

            if (tab.IsHibernated && !tab.IsStartPage)
            {
                pillGrid.Children.Add(new FontIcon
                {
                    Glyph = "\uE708",
                    FontFamily = new FontFamily("Segoe Fluent Icons"),
                    FontSize = 9.5,
                    Foreground = new SolidColorBrush(Color.FromArgb(135, 255, 255, 255))
                });
            }

            if (tabs.Count > 1)
            {
                var closeBtn = new Button
                {
                    Tag = tab.Id,
                    Padding = new Thickness(3, 1, 3, 1),
                    Background = new SolidColorBrush(Colors.Transparent),
                    BorderThickness = new Thickness(0),
                    CornerRadius = new CornerRadius(8),
                    Content = new FontIcon
                    {
                        Glyph = "\uE711",
                        FontFamily = new FontFamily("Segoe Fluent Icons"),
                        FontSize = 9,
                        Foreground = new SolidColorBrush(Color.FromArgb(180, 255, 255, 255))
                    }
                };
                closeBtn.Click += async (s, _) =>
                {
                    if (s is Button b && b.Tag is string tid)
                    {
                        _prismService.CloseTab(tid);
                        await SyncViewportToActiveTabAsync();
                    }
                };
                pillGrid.Children.Add(closeBtn);
            }

            var tabButton = new Button
            {
                Tag = tab.Id,
                Content = pillGrid,
                Height = 30,
                Padding = new Thickness(11, 0, 9, 0),
                CornerRadius = new CornerRadius(15),
                CanDrag = true,
                AllowDrop = true,
                Background = new SolidColorBrush(isActive ? Color.FromArgb(64, 0, 229, 255) : Color.FromArgb(22, 255, 255, 255)),
                BorderBrush = new SolidColorBrush(isActive ? Color.FromArgb(140, 0, 229, 255) : Color.FromArgb(36, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                ContextFlyout = BuildTabContextMenu(tab, isActive)
            };

            string pillTabId = tab.Id;
            tabButton.DragStarting += (_, dragArgs) =>
            {
                _draggingTabId = pillTabId;
                dragArgs.Data.RequestedOperation = DataPackageOperation.Move;
            };
            tabButton.DragOver += (_, dragArgs) =>
            {
                dragArgs.AcceptedOperation = DataPackageOperation.Move;
            };
            tabButton.Drop += (_, _) =>
            {
                if (!string.IsNullOrEmpty(_draggingTabId) && _draggingTabId != pillTabId)
                {
                    _prismService.MoveTab(_draggingTabId, pillTabId);
                    _draggingTabId = null;
                    RenderTabStrip();
                }
            };
            tabButton.Click += async (s, _) =>
            {
                if (s is Button b && b.Tag is string tid)
                {
                    await SelectTabWithVaultSyncAsync(tid);
                }
            };

            if (isActive)
            {
                activePillButton = tabButton;
            }
            TabPillsPanel.Children.Add(tabButton);

            // 2. Vertical Row Item
            var vGrid = new Grid { ColumnSpacing = 8 };
            vGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            vGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            vGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            vGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            vGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var vIcon = new FontIcon
            {
                Glyph = tab.IsPrivate ? "\uE727" : (tab.IsStartPage ? "\uF4A5" : "\uE774"),
                FontFamily = new FontFamily("Segoe Fluent Icons"),
                FontSize = 12,
                Foreground = new SolidColorBrush(tab.IsPrivate
                    ? Color.FromArgb(255, 168, 85, 247)
                    : (isActive ? Color.FromArgb(255, 0, 229, 255) : Color.FromArgb(170, 255, 255, 255))),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(vIcon, 0);
            vGrid.Children.Add(vIcon);

            var vTextStack = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center };
            vTextStack.Children.Add(new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(tab.Title) ? "Tab" : tab.Title,
                FontSize = 11.5,
                FontWeight = isActive ? Microsoft.UI.Text.FontWeights.Bold : Microsoft.UI.Text.FontWeights.SemiBold,
                MaxLines = 1,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Foreground = new SolidColorBrush(isActive
                    ? Colors.White
                    : (tab.IsHibernated ? Color.FromArgb(145, 255, 255, 255) : Color.FromArgb(220, 255, 255, 255)))
            });
            if (!string.IsNullOrWhiteSpace(tab.Domain))
            {
                vTextStack.Children.Add(new TextBlock
                {
                    Text = tab.Domain,
                    FontSize = 9.5,
                    MaxLines = 1,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Foreground = new SolidColorBrush(Color.FromArgb(110, 255, 255, 255))
                });
            }
            Grid.SetColumn(vTextStack, 1);
            vGrid.Children.Add(vTextStack);

            if (isSavedInVault)
            {
                var savedVaultIcon = new FontIcon
                {
                    Glyph = "\uE8A4",
                    FontFamily = new FontFamily("Segoe Fluent Icons"),
                    FontSize = 10,
                    Foreground = new SolidColorBrush(Color.FromArgb(255, 0, 229, 255)),
                    VerticalAlignment = VerticalAlignment.Center
                };
                Grid.SetColumn(savedVaultIcon, 2);
                vGrid.Children.Add(savedVaultIcon);
            }

            if (tab.IsHibernated && !tab.IsStartPage)
            {
                var moonIcon = new FontIcon
                {
                    Glyph = "\uE708",
                    FontFamily = new FontFamily("Segoe Fluent Icons"),
                    FontSize = 10,
                    Foreground = new SolidColorBrush(Color.FromArgb(125, 255, 255, 255)),
                    VerticalAlignment = VerticalAlignment.Center
                };
                Grid.SetColumn(moonIcon, 3);
                vGrid.Children.Add(moonIcon);
            }

            if (tabs.Count > 1)
            {
                var vCloseBtn = new Button
                {
                    Tag = tab.Id,
                    Width = 20,
                    Height = 20,
                    Padding = new Thickness(0),
                    CornerRadius = new CornerRadius(10),
                    Background = new SolidColorBrush(Colors.Transparent),
                    BorderThickness = new Thickness(0),
                    Content = new FontIcon
                    {
                        Glyph = "\uE711",
                        FontFamily = new FontFamily("Segoe Fluent Icons"),
                        FontSize = 8.5,
                        Foreground = new SolidColorBrush(Color.FromArgb(145, 255, 255, 255))
                    }
                };
                vCloseBtn.Click += async (s, _) =>
                {
                    if (s is Button b && b.Tag is string tid)
                    {
                        _prismService.CloseTab(tid);
                        await SyncViewportToActiveTabAsync();
                    }
                };
                Grid.SetColumn(vCloseBtn, 4);
                vGrid.Children.Add(vCloseBtn);
            }

            var vRowBtn = new Button
            {
                Tag = tab.Id,
                Content = vGrid,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                CanDrag = true,
                AllowDrop = true,
                Padding = new Thickness(9, 7, 7, 7),
                CornerRadius = new CornerRadius(10),
                Background = new SolidColorBrush(isActive ? Color.FromArgb(60, 0, 229, 255) : Color.FromArgb(14, 255, 255, 255)),
                BorderBrush = new SolidColorBrush(isActive ? Color.FromArgb(130, 0, 229, 255) : Color.FromArgb(20, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                ContextFlyout = BuildTabContextMenu(tab, isActive)
            };
            string verticalTabId = tab.Id;
            vRowBtn.DragStarting += (_, dragArgs) =>
            {
                _draggingTabId = verticalTabId;
                dragArgs.Data.RequestedOperation = DataPackageOperation.Move;
            };
            vRowBtn.DragOver += (_, dragArgs) =>
            {
                dragArgs.AcceptedOperation = DataPackageOperation.Move;
            };
            vRowBtn.Drop += (_, _) =>
            {
                if (!string.IsNullOrEmpty(_draggingTabId) && _draggingTabId != verticalTabId)
                {
                    _prismService.MoveTab(_draggingTabId, verticalTabId);
                    _draggingTabId = null;
                    RenderTabStrip();
                }
            };
            vRowBtn.Click += async (s, _) =>
            {
                if (s is Button b && b.Tag is string tid)
                {
                    _isRetractableVerticalDrawerOpen = false;
                    ApplyLayoutState();
                    await SelectTabWithVaultSyncAsync(tid);
                }
            };
            VerticalTabsListPanel.Children.Add(vRowBtn);
        }

        if (activePillButton != null)
        {
            DispatcherQueue?.TryEnqueue(() =>
            {
                try
                {
                    activePillButton.StartBringIntoView();
                }
                catch { }
            });
        }
    }

    private void OpenPhotoViewerTab()
    {
        _isPhotoViewerTabActive = true;
        _isReaderModeActive = false;
        ReaderModeOverlay.Visibility = Visibility.Collapsed;
        FloatingSelectionPill.Visibility = Visibility.Collapsed;
        StandaloneImageInspectButton.Visibility = Visibility.Collapsed;
        StartPageContainer.Visibility = Visibility.Collapsed;
        foreach (var wv in _tabWebViews.Values)
        {
            wv.Visibility = Visibility.Collapsed;
        }
        EmbeddedPhotoViewer.Visibility = Visibility.Visible;
        EmbeddedPhotoViewer.RefreshDisplayedPhotos();
        RenderTabStrip();
    }

    private void EmbeddedPhotoViewer_PopOutRequested(object? sender, EventArgs e)
    {
        if (App.Current?.MainWindow is MainWindow mw)
        {
            mw.OpenDetailWindow(typeof(PrismPhotoViewerPage));
        }
    }

    private void OpenPhotoViewerWindow_Click(object sender, RoutedEventArgs e)
    {
        if (App.Current?.MainWindow is MainWindow mw)
        {
            mw.OpenDetailWindow(typeof(PrismPhotoViewerPage));
        }
    }

    private void PhotoViewerSmart_Click(object sender, RoutedEventArgs e)
    {
        if (_prismService.IsPhotoViewerPinned)
        {
            OpenPhotoViewerTab();
        }
        else
        {
            OpenPhotoViewerWindow_Click(sender, e);
        }
    }

    private void UnpinPhotosTab()
    {
        _prismService.SetPhotoViewerPinned(false);
        if (PinPhotosTabMenuItem != null) PinPhotosTabMenuItem.IsChecked = false;
        if (_isPhotoViewerTabActive)
        {
            _isPhotoViewerTabActive = false;
            EmbeddedPhotoViewer.Visibility = Visibility.Collapsed;
            var active = _prismService.GetActiveTab();
            if (active != null)
            {
                _prismService.SelectTab(active.Id);
            }
        }
        RenderTabStrip();
        ShowToast("Photos tab unpinned");
    }

    private void TogglePinPhotosTab_Click(object sender, RoutedEventArgs e)
    {
        bool next = !_prismService.IsPhotoViewerPinned;
        if (!next)
        {
            UnpinPhotosTab();
            return;
        }
        _prismService.SetPhotoViewerPinned(true);
        if (PinPhotosTabMenuItem != null) PinPhotosTabMenuItem.IsChecked = true;
        RenderTabStrip();
        ShowToast("Photos tab pinned");
    }

    private void ToggleLocalOnlyMode_Click(object sender, RoutedEventArgs e)
    {
        bool next = !_prismService.IsLocalOnlyMode;
        _prismService.SetLocalOnlyMode(next);
        if (LocalOnlyVaultMenuItem != null) LocalOnlyVaultMenuItem.IsChecked = next;
        UpdateVaultPrivacyToggleButton();
        ShowToast(next ? "Prism set to 100% Local-Only (0 Cloud sync)" : "Prism Cloud Sync enabled");
    }

    private void UpdateVaultPrivacyToggleButton()
    {
        if (VaultPrivacyToggleBtn == null) return;
        bool localOnly = _prismService.IsLocalOnlyMode;
        VaultPrivacyToggleBtn.Content = localOnly ? "🔒 Local" : "☁ Cloud";
        VaultPrivacyToggleBtn.Background = new SolidColorBrush(localOnly
            ? Color.FromArgb(44, 16, 185, 129)
            : Color.FromArgb(20, 255, 255, 255));
        VaultPrivacyToggleBtn.Foreground = new SolidColorBrush(localOnly
            ? Color.FromArgb(255, 16, 185, 129)
            : Color.FromArgb(210, 255, 255, 255));
        VaultPrivacyToggleBtn.BorderBrush = new SolidColorBrush(localOnly
            ? Color.FromArgb(120, 16, 185, 129)
            : Colors.Transparent);
        VaultPrivacyToggleBtn.BorderThickness = new Thickness(1);
    }

    private IntPtr GetHostWindowHandle()
    {
        if (this.XamlRoot?.ContentIslandEnvironment?.AppWindowId is Microsoft.UI.WindowId winId && winId.Value != 0)
        {
            return Microsoft.UI.Win32Interop.GetWindowFromWindowId(winId);
        }
        if (App.Current?.MainWindow != null)
        {
            return WinRT.Interop.WindowNative.GetWindowHandle(App.Current.MainWindow);
        }
        return IntPtr.Zero;
    }

    private async Task SyncViewportToActiveTabAsync()
    {
        var tab = _prismService.GetActiveTab();
        if (tab == null)
        {
            return;
        }

        _isPhotoViewerTabActive = false;
        EmbeddedPhotoViewer.Visibility = Visibility.Collapsed;
        _isReaderModeActive = false;
        ReaderModeOverlay.Visibility = Visibility.Collapsed;
        FloatingSelectionPill.Visibility = Visibility.Collapsed;

        _currentUrl = tab.Url;
        _currentPageTitle = tab.Title;
        _detectedRssUrl = tab.DetectedRssUrl;
        _detectedRssTitle = tab.DetectedRssTitle;
        OmniboxTextBox.Text = tab.Url;
        DetectedRssButton.Visibility = !string.IsNullOrWhiteSpace(_detectedRssUrl) ? Visibility.Visible : Visibility.Collapsed;
        PrivateBadgePill.Visibility = tab.IsPrivate ? Visibility.Visible : Visibility.Collapsed;
        UpdateShieldIndicator();
        UpdateStandaloneImagePill();
        UpdateSaveBookmarkIndicator();

        if (tab.IsStartPage)
        {
            StartPageContainer.Visibility = Visibility.Visible;
            foreach (var wv in _tabWebViews.Values)
            {
                wv.Visibility = Visibility.Collapsed;
            }
            WebBackButton.IsEnabled = false;
            WebForwardButton.IsEnabled = false;
            UpdateZoomIndicator();
            EnforceTabSleepPolicy();
            return;
        }

        StartPageContainer.Visibility = Visibility.Collapsed;
        var targetWv = await GetOrCreateTabWebViewAsync(tab);

        foreach (var kvp in _tabWebViews)
        {
            kvp.Value.Visibility = string.Equals(kvp.Key, tab.Id, StringComparison.Ordinal)
                ? Visibility.Visible
                : Visibility.Collapsed;
        }

        if (targetWv?.CoreWebView2 != null)
        {
            WebBackButton.IsEnabled = targetWv.CoreWebView2.CanGoBack;
            WebForwardButton.IsEnabled = targetWv.CoreWebView2.CanGoForward;

            string currentSource = targetWv.CoreWebView2.Source ?? string.Empty;
            if ((string.IsNullOrWhiteSpace(currentSource) || currentSource.Equals("about:blank", StringComparison.OrdinalIgnoreCase)) &&
                !string.IsNullOrWhiteSpace(tab.Url))
            {
                targetWv.CoreWebView2.Navigate(tab.Url);
            }
            else if (!string.IsNullOrWhiteSpace(currentSource) && !currentSource.Equals("about:blank", StringComparison.OrdinalIgnoreCase))
            {
                _currentUrl = currentSource;
                OmniboxTextBox.Text = currentSource;
            }
        }

        EnforceTabSleepPolicy();
        UpdateZoomIndicator();
        RenderTabStrip();
    }

    private async void NavigateActiveTabToUrl(string rawInput)
    {
        var settings = Daily_WinUI.Services.SettingsService.Load();
        var engine = PrismSearchEngineHelper.FromId(settings.PrismSearchEngine);
        string? resolved = PrismSearchEngineHelper.ResolveOmniboxInput(rawInput, engine);
        if (string.IsNullOrWhiteSpace(resolved))
        {
            return;
        }

        _isPhotoViewerTabActive = false;
        EmbeddedPhotoViewer.Visibility = Visibility.Collapsed;
        _isReaderModeActive = false;
        ReaderModeOverlay.Visibility = Visibility.Collapsed;
        _currentUrl = resolved;
        OmniboxTextBox.Text = resolved;
        _prismService.UpdateActiveTabMetadata(url: resolved, isReaderMode: false, detectedRssUrl: null, detectedRssTitle: null);

        var tab = _prismService.GetActiveTab();
        if (tab == null)
        {
            return;
        }

        await SyncViewportToActiveTabAsync();

        var activeCore = ActiveWebViewControl?.CoreWebView2;
        if (activeCore != null && !string.Equals(activeCore.Source, resolved, StringComparison.OrdinalIgnoreCase))
        {
            activeCore.Navigate(resolved);
        }

        ApplyVaultFilter();
    }

    private async Task CheckSystemClipboardAsync()
    {
        try
        {
            var settings = Daily_WinUI.Services.SettingsService.Load();
            if (!settings.PrismClipboardDetectEnabled)
            {
                return;
            }

            var content = Clipboard.GetContent();
            if (content != null && content.Contains(StandardDataFormats.Text))
            {
                string text = await content.GetTextAsync();
                _prismService.CheckClipboardCandidate(text, enabled: true);
            }
        }
        catch { }
    }

    private void UpdateSearchEngineBadge()
    {
        var engine = PrismSearchEngineHelper.FromId(Daily_WinUI.Services.SettingsService.Load().PrismSearchEngine);
        SearchEngineBadgeText.Text = engine switch
        {
            PrismSearchEngine.DuckDuckGo => "DDG",
            PrismSearchEngine.Brave => "BRV",
            PrismSearchEngine.Perplexity => "AI",
            _ => "G"
        };
    }

    private void UpdateShieldIndicator()
    {
        var settings = Daily_WinUI.Services.SettingsService.Load();
        string domain = PrismSearchEngineHelper.ExtractCleanDomain(_currentUrl);
        bool active = settings.PrismShieldEnabled &&
                      (string.IsNullOrEmpty(domain) || !settings.PrismShieldAllowlist.Any(d => string.Equals(d, domain, StringComparison.OrdinalIgnoreCase)));
        ShieldIcon.Foreground = new SolidColorBrush(active ? Color.FromArgb(255, 16, 185, 129) : Color.FromArgb(140, 255, 255, 255));
    }

    private async void ShowToast(string message)
    {
        ToastBannerText.Text = message;
        ToastBanner.Visibility = Visibility.Visible;
        await Task.Delay(2200);
        if (ToastBannerText.Text == message)
        {
            ToastBanner.Visibility = Visibility.Collapsed;
        }
    }

    // ── Command Bar & Navigation Event Handlers ───────────────────────────────

    private void BackToDashboardButton_Click(object sender, RoutedEventArgs e)
    {
        if (App.Current?.MainWindow is MainWindow mw)
        {
            mw.NavigateToTab(1);
        }
    }

    private async void NewTabButton_Click(object sender, RoutedEventArgs e)
    {
        _prismService.OpenNewTab(isPrivate: false);
        _isRetractableVerticalDrawerOpen = false;
        ApplyLayoutState();
        await SyncViewportToActiveTabAsync();
    }

    private async void NewPrivateTabButton_Click(object sender, RoutedEventArgs e)
    {
        _prismService.OpenNewTab(isPrivate: true);
        _isRetractableVerticalDrawerOpen = false;
        ApplyLayoutState();
        await SyncViewportToActiveTabAsync();
        ShowToast("Opened Ephemeral InPrivate Tab");
    }

    private async void TabScrollLeftButton_Click(object sender, RoutedEventArgs e)
    {
        _prismService.SelectPreviousTab();
        await SyncViewportToActiveTabAsync();
    }

    private async void TabScrollRightButton_Click(object sender, RoutedEventArgs e)
    {
        _prismService.SelectNextTab();
        await SyncViewportToActiveTabAsync();
    }

    private void VerticalTabsToggleButton_Click(object sender, RoutedEventArgs e)
    {
        var settings = Daily_WinUI.Services.SettingsService.Load();
        double width = ActualWidth > 0 ? ActualWidth : 1200;
        bool canPin = width >= 920;
        bool isFloating = settings.PrismVerticalTabsEnabled && !(canPin && settings.PrismVerticalTabsPinned);

        if (!settings.PrismVerticalTabsEnabled)
        {
            settings.PrismVerticalTabsEnabled = true;
            Daily_WinUI.Services.SettingsService.Save(settings);
            _isRetractableVerticalDrawerOpen = true;
        }
        else if (isFloating)
        {
            _isRetractableVerticalDrawerOpen = !_isRetractableVerticalDrawerOpen;
        }
        else
        {
            settings.PrismVerticalTabsPinned = false;
            Daily_WinUI.Services.SettingsService.Save(settings);
            _isRetractableVerticalDrawerOpen = false;
        }

        ApplyLayoutState();
    }

    private void ToggleVerticalTabsMenuItem_Click(object sender, RoutedEventArgs e)
    {
        var settings = Daily_WinUI.Services.SettingsService.Load();
        settings.PrismVerticalTabsEnabled = !settings.PrismVerticalTabsEnabled;
        Daily_WinUI.Services.SettingsService.Save(settings);
        _isRetractableVerticalDrawerOpen = settings.PrismVerticalTabsEnabled;
        ApplyLayoutState();
    }

    private void ToggleVerticalPinMenuItem_Click(object sender, RoutedEventArgs e)
    {
        var settings = Daily_WinUI.Services.SettingsService.Load();
        settings.PrismVerticalTabsPinned = !settings.PrismVerticalTabsPinned;
        Daily_WinUI.Services.SettingsService.Save(settings);
        _isRetractableVerticalDrawerOpen = !settings.PrismVerticalTabsPinned;
        ApplyLayoutState();
    }

    private void VerticalTabsCloseDrawerButton_Click(object sender, RoutedEventArgs e)
    {
        _isRetractableVerticalDrawerOpen = false;
        ApplyLayoutState();
    }

    private void VerticalTabsBackdrop_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        _isRetractableVerticalDrawerOpen = false;
        ApplyLayoutState();
    }

    private void AutoSleepMinutesItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuFlyoutItem item && item.Tag is string raw && int.TryParse(raw, out int minutes))
        {
            var settings = Daily_WinUI.Services.SettingsService.Load();
            settings.PrismTabSleepMinutes = minutes;
            Daily_WinUI.Services.SettingsService.Save(settings);
            EnforceTabSleepPolicy();
            ApplyLayoutState();
            ShowToast($"Tab auto-sleep: {PrismTabState.FormatSleepLabel(minutes)}");
        }
    }

    private void SleepInactiveNowMenuItem_Click(object sender, RoutedEventArgs e)
    {
        SleepAllInactiveTabs();
    }

    private void ToggleStudioFloatMenuItem_Click(object sender, RoutedEventArgs e)
    {
        bool currentFloat = _studioFloatOverride ?? false;
        _studioFloatOverride = !currentFloat;
        _isStudioPaneOpen = true;
        ApplyLayoutState();
    }

    private void StudioFloatingBackdrop_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        _isStudioPaneOpen = false;
        ApplyLayoutState();
    }

    private void PopOutWindowButton_Click(object sender, RoutedEventArgs e)
    {
        if (App.Current?.MainWindow is MainWindow mw)
        {
            mw.OpenDetailWindow(typeof(PrismDetailPage), string.IsNullOrWhiteSpace(_currentUrl) ? null : _currentUrl);
        }
    }

    private void WebBackButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isReaderModeActive)
        {
            _isReaderModeActive = false;
            ReaderModeOverlay.Visibility = Visibility.Collapsed;
            return;
        }

        var core = ActiveWebViewControl?.CoreWebView2;
        if (core?.CanGoBack == true)
        {
            core.GoBack();
        }
    }

    private void WebForwardButton_Click(object sender, RoutedEventArgs e)
    {
        var core = ActiveWebViewControl?.CoreWebView2;
        if (core?.CanGoForward == true)
        {
            core.GoForward();
        }
    }

    private void WebReloadButton_Click(object sender, RoutedEventArgs e)
    {
        var core = ActiveWebViewControl?.CoreWebView2;
        if (core == null)
        {
            return;
        }

        if (_isLoadingWeb)
        {
            core.Stop();
        }
        else
        {
            core.Reload();
        }
    }

    private void PrismRootGrid_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        var props = e.GetCurrentPoint(this).Properties;
        if (props.IsXButton1Pressed)
        {
            WebBackButton_Click(this, new RoutedEventArgs());
            e.Handled = true;
        }
        else if (props.IsXButton2Pressed)
        {
            var core = ActiveWebViewControl?.CoreWebView2;
            if (core?.CanGoForward == true)
            {
                core.GoForward();
            }
            e.Handled = true;
        }
    }

    private async Task SelectTabWithVaultSyncAsync(string tabId)
    {
        var targetTab = _prismService.Tabs.FirstOrDefault(t => string.Equals(t.Id, tabId, StringComparison.Ordinal));
        _prismService.SelectTab(tabId);
        await SyncViewportToActiveTabAsync();

        if (targetTab == null || string.IsNullOrWhiteSpace(targetTab.Url))
        {
            return;
        }

        var match = _prismService.FindActiveClipMatchingUrl(targetTab.Url);
        if (match == null)
        {
            return;
        }

        _focusedVaultClipId = match.Id;
        _lastOpenedVaultClipId = match.Id;
        _vaultScope = match.FolderId ?? "all";
        _vaultFilterType = "all";
        if (VaultSearchBox != null)
        {
            VaultSearchBox.Text = string.Empty;
        }

        if (_isStudioPaneOpen)
        {
            StudioTabVaultBtn_Click(this, new RoutedEventArgs());
        }
        else
        {
            ApplyVaultFilter();
        }

        DispatcherQueue?.TryEnqueue(() =>
        {
            if (_vaultClipCards.TryGetValue(match.Id, out var card))
            {
                try { card.StartBringIntoView(); } catch { }
            }
        });
    }

    private static bool IsDirectImageUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return false;
        string lower = url.Split('#')[0].Split('?')[0].ToLowerInvariant();
        return lower.EndsWith(".jpg") || lower.EndsWith(".jpeg") || lower.EndsWith(".png") ||
               lower.EndsWith(".webp") || lower.EndsWith(".gif") || lower.EndsWith(".avif") ||
               url.Contains("pbs.twimg.com/media/", StringComparison.OrdinalIgnoreCase) ||
               url.Contains("i.redd.it/", StringComparison.OrdinalIgnoreCase);
    }

    private void UpdateStandaloneImagePill()
    {
        if (StandaloneImageInspectButton != null)
        {
            StandaloneImageInspectButton.Visibility = IsDirectImageUrl(_currentUrl) ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private void UpdateSaveBookmarkIndicator()
    {
        if (SaveLinkIcon != null)
        {
            bool saved = !string.IsNullOrWhiteSpace(_currentUrl) && _prismService.FindActiveClipMatchingUrl(_currentUrl) != null;
            SaveLinkIcon.Foreground = new SolidColorBrush(saved ? Color.FromArgb(255, 0, 229, 255) : Color.FromArgb(190, 255, 255, 255));
        }
    }

    private void UpdateZoomIndicator()
    {
        if (PageZoomResetButton == null || PageZoomResetText == null) return;
        string? activeId = _prismService.ActiveTabId;
        double zoom = (activeId != null && _tabZoomFactors.TryGetValue(activeId, out double z)) ? z : 1.0;
        if (Math.Abs(zoom - 1.0) > 0.01)
        {
            PageZoomResetText.Text = $"{Math.Round(zoom * 100)}%";
            PageZoomResetButton.Visibility = Visibility.Visible;
        }
        else
        {
            PageZoomResetButton.Visibility = Visibility.Collapsed;
        }
    }

    private void AdjustActivePageZoom(double delta)
    {
        string? activeId = _prismService.ActiveTabId;
        var core = ActiveWebViewControl?.CoreWebView2;
        if (activeId == null || core == null) return;
        double current = _tabZoomFactors.TryGetValue(activeId, out double z) ? z : 1.0;
        double next = Math.Clamp(Math.Round((current + delta) * 10.0) / 10.0, 0.5, 3.0);
        _tabZoomFactors[activeId] = next;
        _ = core.ExecuteScriptAsync($"document.documentElement.style.zoom='{next.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)}';");
        UpdateZoomIndicator();
    }

    private void ResetActivePageZoom()
    {
        string? activeId = _prismService.ActiveTabId;
        var core = ActiveWebViewControl?.CoreWebView2;
        if (activeId != null)
        {
            _tabZoomFactors[activeId] = 1.0;
        }
        if (core != null)
        {
            _ = core.ExecuteScriptAsync("document.documentElement.style.zoom='1';");
        }
        UpdateZoomIndicator();
    }

    private void ToggleOpenNewTabsInBackground_Click(object sender, RoutedEventArgs e)
    {
        var settings = Daily_WinUI.Services.SettingsService.Load();
        settings.PrismOpenNewTabsInBackground = !settings.PrismOpenNewTabsInBackground;
        Daily_WinUI.Services.SettingsService.Save(settings);
        if (OpenNewTabsInBackgroundMenuItem != null)
        {
            OpenNewTabsInBackgroundMenuItem.IsChecked = settings.PrismOpenNewTabsInBackground;
        }
        if (PinPhotosTabMenuItem != null)
        {
            PinPhotosTabMenuItem.IsChecked = _prismService.IsPhotoViewerPinned;
        }
        if (LocalOnlyVaultMenuItem != null)
        {
            LocalOnlyVaultMenuItem.IsChecked = _prismService.IsLocalOnlyMode;
        }
        UpdateVaultPrivacyToggleButton();
        ShowToast(settings.PrismOpenNewTabsInBackground
            ? "New tabs open in background"
            : "New tabs switch immediately");
    }

    private void ZoomIn_Click(object sender, RoutedEventArgs e) => AdjustActivePageZoom(0.1);
    private void ZoomOut_Click(object sender, RoutedEventArgs e) => AdjustActivePageZoom(-0.1);
    private void ZoomReset_Click(object sender, RoutedEventArgs e) => ResetActivePageZoom();

    private async void InspectStandaloneImage_Click(object sender, RoutedEventArgs e)
    {
        if (IsDirectImageUrl(_currentUrl))
        {
            await OpenEphemeralImageInspectorDialogAsync(_currentUrl, _currentPageTitle, captureCore: ActiveWebViewControl?.CoreWebView2);
        }
    }

    private void FocusOmnibox_AcceleratorInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        OmniboxTextBox?.Focus(FocusState.Keyboard);
        OmniboxTextBox?.SelectAll();
    }

    private async void NewTab_AcceleratorInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        _prismService.OpenNewTab(isPrivate: false);
        ApplyLayoutState();
        await SyncViewportToActiveTabAsync();
    }

    private async void NewPrivateTab_AcceleratorInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        _prismService.OpenNewTab(isPrivate: true);
        ApplyLayoutState();
        await SyncViewportToActiveTabAsync();
    }

    private async void CloseTab_AcceleratorInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        string? activeId = _prismService.ActiveTabId;
        if (!string.IsNullOrEmpty(activeId) && _prismService.Tabs.Count > 1)
        {
            _prismService.CloseTab(activeId);
            await SyncViewportToActiveTabAsync();
        }
    }

    private void ReloadTab_AcceleratorInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        WebReloadButton_Click(this, new RoutedEventArgs());
    }

    private void WebBack_AcceleratorInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        WebBackButton_Click(this, new RoutedEventArgs());
    }

    private void WebForward_AcceleratorInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        WebForwardButton_Click(this, new RoutedEventArgs());
    }

    private void ZoomIn_AcceleratorInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        AdjustActivePageZoom(0.1);
    }

    private void ZoomOut_AcceleratorInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        AdjustActivePageZoom(-0.1);
    }

    private void ZoomReset_AcceleratorInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        ResetActivePageZoom();
    }

    private void SaveLink_AcceleratorInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        SaveLinkButton_Click(this, new RoutedEventArgs());
    }

    private async void NextTab_AcceleratorInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        _prismService.SelectNextTab();
        await SyncViewportToActiveTabAsync();
    }

    private async void PrevTab_AcceleratorInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        _prismService.SelectPreviousTab();
        await SyncViewportToActiveTabAsync();
    }

    private bool _isOmniboxFocused;

    private void OmniboxTextBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == Windows.System.VirtualKey.Enter)
        {
            e.Handled = true;
            OmniboxSuggestionsCard.Visibility = Visibility.Collapsed;
            NavigateActiveTabToUrl(OmniboxTextBox.Text);
        }
        else if (e.Key == Windows.System.VirtualKey.Escape)
        {
            OmniboxSuggestionsCard.Visibility = Visibility.Collapsed;
        }
    }

    private void OmniboxTextBox_GotFocus(object sender, RoutedEventArgs e)
    {
        _isOmniboxFocused = true;
        RefreshOmniboxSuggestions();
    }

    private void OmniboxTextBox_LostFocus(object sender, RoutedEventArgs e)
    {
        _isOmniboxFocused = false;
        _ = Task.Run(async () =>
        {
            await Task.Delay(160).ConfigureAwait(false);
            DispatcherQueue.TryEnqueue(() =>
            {
                if (!_isOmniboxFocused)
                {
                    OmniboxSuggestionsCard.Visibility = Visibility.Collapsed;
                }
            });
        });
    }

    private void OmniboxTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_isOmniboxFocused)
        {
            RefreshOmniboxSuggestions();
        }
    }

    private void RefreshOmniboxSuggestions()
    {
        if (OmniboxSuggestionsCard == null || OmniboxSuggestionsPanel == null || OmniboxTextBox == null)
        {
            return;
        }

        string query = OmniboxTextBox.Text ?? string.Empty;
        if (string.IsNullOrWhiteSpace(query) || string.Equals(query.Trim(), _currentUrl, StringComparison.OrdinalIgnoreCase))
        {
            OmniboxSuggestionsCard.Visibility = Visibility.Collapsed;
            return;
        }

        var suggestions = _prismService.GetOmniboxSuggestions(query, limit: 8);
        OmniboxSuggestionsPanel.Children.Clear();
        if (suggestions.Count == 0)
        {
            OmniboxSuggestionsCard.Visibility = Visibility.Collapsed;
            return;
        }

        foreach (var item in suggestions)
        {
            string badge = item.Source switch
            {
                PrismSuggestionSource.Pin => "Pinned",
                PrismSuggestionSource.Vault => "Vault",
                _ => item.VisitCount > 1 ? $"History · {item.VisitCount}x" : "History"
            };
            Color badgeColor = item.Source switch
            {
                PrismSuggestionSource.Pin => Color.FromArgb(255, 255, 179, 0),
                PrismSuggestionSource.Vault => Color.FromArgb(255, 0, 229, 255),
                _ => Color.FromArgb(255, 148, 163, 184)
            };

            var rowGrid = new Grid { ColumnSpacing = 8 };
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var textStack = new StackPanel { Spacing = 1 };
            textStack.Children.Add(new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(item.Title) ? item.Domain : item.Title,
                FontSize = 12.5,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Colors.White),
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxLines = 1
            });
            textStack.Children.Add(new TextBlock
            {
                Text = item.Url,
                FontSize = 10.5,
                Foreground = new SolidColorBrush(Color.FromArgb(255, 148, 163, 184)),
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxLines = 1
            });
            Grid.SetColumn(textStack, 0);
            rowGrid.Children.Add(textStack);

            var chip = new Border
            {
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(7, 2, 7, 2),
                Background = new SolidColorBrush(Color.FromArgb(35, badgeColor.R, badgeColor.G, badgeColor.B)),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = badge,
                    FontSize = 10,
                    FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                    Foreground = new SolidColorBrush(badgeColor)
                }
            };
            Grid.SetColumn(chip, 1);
            rowGrid.Children.Add(chip);

            var forgetBtn = new Button
            {
                Width = 22,
                Height = 22,
                Padding = new Thickness(0),
                CornerRadius = new CornerRadius(11),
                Background = new SolidColorBrush(Color.FromArgb(22, 255, 255, 255)),
                BorderThickness = new Thickness(0),
                VerticalAlignment = VerticalAlignment.Center,
                Content = new FontIcon
                {
                    Glyph = "\uE711",
                    FontFamily = new FontFamily("Segoe Fluent Icons"),
                    FontSize = 9,
                    Foreground = new SolidColorBrush(Color.FromArgb(200, 255, 255, 255))
                }
            };
            ToolTipService.SetToolTip(forgetBtn, "Forget autocomplete suggestion");
            var suggestionToForget = item;
            forgetBtn.Click += (_, _) =>
            {
                _prismService.ForgetAutocompleteSuggestion(suggestionToForget);
                RefreshOmniboxSuggestions();
            };
            Grid.SetColumn(forgetBtn, 2);
            rowGrid.Children.Add(forgetBtn);

            var btn = new Button
            {
                Content = rowGrid,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Background = new SolidColorBrush(Colors.Transparent),
                BorderThickness = new Thickness(0),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(8, 6, 8, 6),
                Tag = item.Url
            };
            btn.Click += (_, _) =>
            {
                OmniboxSuggestionsCard.Visibility = Visibility.Collapsed;
                OmniboxTextBox.Text = item.Url;
                NavigateActiveTabToUrl(item.Url);
            };
            OmniboxSuggestionsPanel.Children.Add(btn);
        }

        OmniboxSuggestionsCard.Visibility = Visibility.Visible;
    }

    private void SearchEngineItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuFlyoutItem item && item.Tag is string engineId)
        {
            var settings = Daily_WinUI.Services.SettingsService.Load();
            settings.PrismSearchEngine = engineId;
            Daily_WinUI.Services.SettingsService.Save(settings);
            UpdateSearchEngineBadge();
            ShowToast($"Default search set to {item.Text}");
        }
    }

    private void ShieldToggleButton_Click(object sender, RoutedEventArgs e)
    {
        var settings = Daily_WinUI.Services.SettingsService.Load();
        string domain = PrismSearchEngineHelper.ExtractCleanDomain(_currentUrl);
        if (string.IsNullOrEmpty(domain))
        {
            settings.PrismShieldEnabled = !settings.PrismShieldEnabled;
        }
        else
        {
            int idx = settings.PrismShieldAllowlist.FindIndex(d => string.Equals(d, domain, StringComparison.OrdinalIgnoreCase));
            if (idx >= 0)
            {
                settings.PrismShieldAllowlist.RemoveAt(idx);
                settings.PrismShieldEnabled = true;
            }
            else
            {
                settings.PrismShieldAllowlist.Add(domain);
            }
        }

        Daily_WinUI.Services.SettingsService.Save(settings);
        UpdateShieldIndicator();
        ActiveWebViewControl?.CoreWebView2?.Reload();
        ShowToast("Updated Prism Shield protection");
    }

    private async void DetectedRssButton_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_detectedRssUrl))
        {
            return;
        }

        await _prismService.SubscribeRssFeedAsync(_detectedRssUrl, _detectedRssTitle ?? _currentPageTitle);
        ShowToast("Subscribed to RSS feed in News Hub!");
    }

    private async void SaveLinkButton_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_currentUrl))
        {
            return;
        }

        var toggleRes = await _prismService.ToggleSaveLinkClipAsync(_currentUrl, _currentPageTitle, _currentOgImageUrl);
        ShowToast(toggleRes switch
        {
            PrismVaultToggleResult.Removed => "Removed Link from Prism Vault",
            PrismVaultToggleResult.RestoredAsNew => "Restored Link to Vault as New",
            _ => "Saved Link to Prism Vault"
        });
        UpdateSaveBookmarkIndicator();
        RenderTabStrip();
    }

    private async void PinSiteButton_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_currentUrl))
        {
            return;
        }

        await _prismService.TogglePinSiteAsync(_currentPageTitle, _currentUrl);
        ShowToast("Updated Speed Dial");
    }

    private async void ReaderModeButton_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_currentUrl))
        {
            return;
        }

        if (_isReaderModeActive)
        {
            _isReaderModeActive = false;
            ReaderModeOverlay.Visibility = Visibility.Collapsed;
            return;
        }

        try
        {
            ShowToast("Extracting clean Reader view...");
            var article = await _rssFeedService.FetchFullArticleAsync(_currentUrl);
            string plain = Regex.Replace(article.Content ?? article.Description ?? string.Empty, "<[^>]+>", "\n");
            plain = System.Net.WebUtility.HtmlDecode(Regex.Replace(plain, @"\n{3,}", "\n\n")).Trim();

            if (string.IsNullOrWhiteSpace(plain))
            {
                var (_, bodyText, _) = await ExtractLiveDomContextAsync();
                plain = bodyText;
            }

            ReaderTitleText.Text = !string.IsNullOrWhiteSpace(article.Title) ? article.Title : _currentPageTitle;
            ReaderMetaText.Text = $"{PrismSearchEngineHelper.ExtractCleanDomain(_currentUrl)} • Distraction-Free Reader";
            ReaderBodyText.Text = string.IsNullOrWhiteSpace(plain) ? "No article body detected on this page." : plain;
            _isReaderModeActive = true;
            ReaderModeOverlay.Visibility = Visibility.Visible;
        }
        catch (Exception ex)
        {
            ShowToast($"Reader warning: {ex.Message}");
        }
    }

    private void ToggleStudioPaneButton_Click(object sender, RoutedEventArgs e)
    {
        _isStudioPaneOpen = !_isStudioPaneOpen;
        ApplyLayoutState();
    }

    // ── Interactive Viewport Region Crop ──────────────────────────────────────

    private async void RegionCropButton_Click(object sender, RoutedEventArgs e)
    {
        var core = ActiveWebViewControl?.CoreWebView2;
        if (core == null || string.IsNullOrWhiteSpace(_currentUrl))
        {
            return;
        }

        try
        {
            using var ms = new InMemoryRandomAccessStream();
            await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, ms);
            ms.Seek(0);

            byte[] pngBytes = new byte[ms.Size];
            using (var reader = new DataReader(ms.GetInputStreamAt(0)))
            {
                await reader.LoadAsync((uint)ms.Size);
                reader.ReadBytes(pngBytes);
            }

            ms.Seek(0);
            var bmp = new BitmapImage();
            await bmp.SetSourceAsync(ms);
            RegionCropPreviewImage.Source = bmp;

            _pendingCropPreviewPng = pngBytes;
            _cropDragStart = null;
            RegionCropRect.Visibility = Visibility.Collapsed;
            RegionCropOverlay.Visibility = Visibility.Visible;
        }
        catch (Exception ex)
        {
            ShowToast($"Snapshot capture failed: {ex.Message}");
        }
    }

    private void CancelRegionCrop_Click(object sender, RoutedEventArgs e)
    {
        RegionCropOverlay.Visibility = Visibility.Collapsed;
        _pendingCropPreviewPng = null;
    }

    private void RegionCropOverlay_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        var pt = e.GetCurrentPoint(RegionCropCanvas).Position;
        _cropDragStart = pt;
        _cropDragCurrent = pt;
        RegionCropOverlay.CapturePointer(e.Pointer);
        Canvas.SetLeft(RegionCropRect, pt.X);
        Canvas.SetTop(RegionCropRect, pt.Y);
        RegionCropRect.Width = 1;
        RegionCropRect.Height = 1;
        RegionCropRect.Visibility = Visibility.Visible;
    }

    private void RegionCropOverlay_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (_cropDragStart == null)
        {
            return;
        }

        var cur = e.GetCurrentPoint(RegionCropCanvas).Position;
        _cropDragCurrent = cur;
        double x = Math.Min(_cropDragStart.Value.X, cur.X);
        double y = Math.Min(_cropDragStart.Value.Y, cur.Y);
        double w = Math.Abs(cur.X - _cropDragStart.Value.X);
        double h = Math.Abs(cur.Y - _cropDragStart.Value.Y);

        Canvas.SetLeft(RegionCropRect, x);
        Canvas.SetTop(RegionCropRect, y);
        RegionCropRect.Width = Math.Max(1, w);
        RegionCropRect.Height = Math.Max(1, h);
    }

    private async void RegionCropOverlay_PointerReleased(object sender, PointerRoutedEventArgs e)
    {
        RegionCropOverlay.ReleasePointerCapture(e.Pointer);
        var s = _cropDragStart;
        var c = _cropDragCurrent;
        var png = _pendingCropPreviewPng;

        _cropDragStart = null;
        _cropDragCurrent = null;
        RegionCropOverlay.Visibility = Visibility.Collapsed;

        if (s == null || c == null || png == null || RegionCropOverlay.ActualWidth <= 10 || RegionCropOverlay.ActualHeight <= 10)
        {
            return;
        }

        double rx = Math.Min(s.Value.X, c.Value.X) / RegionCropOverlay.ActualWidth;
        double ry = Math.Min(s.Value.Y, c.Value.Y) / RegionCropOverlay.ActualHeight;
        double rw = Math.Abs(c.Value.X - s.Value.X) / RegionCropOverlay.ActualWidth;
        double rh = Math.Abs(c.Value.Y - s.Value.Y) / RegionCropOverlay.ActualHeight;

        if (rw < 0.03 || rh < 0.03)
        {
            return;
        }

        try
        {
            byte[] croppedBytes = await CropPngRegionAsync(png, rx, ry, rw, rh);
            await _prismService.SaveImageClipAsync(
                rawImageBytes: croppedBytes,
                remoteImageUrl: null,
                sourceUrl: _currentUrl,
                title: $"{_currentPageTitle} (Snapshot)",
                tags: new[] { "snapshot" });
            ShowToast("Visual Region saved to Prism Vault!");
        }
        catch (Exception ex)
        {
            ShowToast($"Crop failed: {ex.Message}");
        }
    }

    private static async Task<byte[]> CropPngRegionAsync(byte[] pngBytes, double rx, double ry, double rw, double rh)
    {
        using var inStream = new InMemoryRandomAccessStream();
        using (var writer = new DataWriter(inStream.GetOutputStreamAt(0)))
        {
            writer.WriteBytes(pngBytes);
            await writer.StoreAsync();
        }

        var decoder = await BitmapDecoder.CreateAsync(inStream);
        uint x = (uint)Math.Clamp(Math.Round(rx * decoder.PixelWidth), 0, decoder.PixelWidth - 1);
        uint y = (uint)Math.Clamp(Math.Round(ry * decoder.PixelHeight), 0, decoder.PixelHeight - 1);
        uint w = (uint)Math.Clamp(Math.Round(rw * decoder.PixelWidth), 1, decoder.PixelWidth - x);
        uint h = (uint)Math.Clamp(Math.Round(rh * decoder.PixelHeight), 1, decoder.PixelHeight - y);

        var transform = new BitmapTransform
        {
            Bounds = new BitmapBounds { X = x, Y = y, Width = w, Height = h }
        };

        var softwareBmp = await decoder.GetSoftwareBitmapAsync(
            BitmapPixelFormat.Bgra8,
            BitmapAlphaMode.Premultiplied,
            transform,
            ExifOrientationMode.IgnoreExifOrientation,
            ColorManagementMode.DoNotColorManage);

        using var outStream = new InMemoryRandomAccessStream();
        var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, outStream);
        encoder.SetSoftwareBitmap(softwareBmp);
        await encoder.FlushAsync();
        softwareBmp.Dispose();

        byte[] result = new byte[outStream.Size];
        using (var reader = new DataReader(outStream.GetInputStreamAt(0)))
        {
            await reader.LoadAsync((uint)outStream.Size);
            reader.ReadBytes(result);
        }

        return result;
    }

    // ── Start Page & Floating Selection Handlers ──────────────────────────────

    private void ClipboardOpen_Click(object sender, RoutedEventArgs e)
    {
        string? url = _prismService.ClipboardCandidateUrl;
        _prismService.DismissClipboardCandidate();
        if (!string.IsNullOrWhiteSpace(url))
        {
            NavigateActiveTabToUrl(url);
        }
    }

    private async void ClipboardSave_Click(object sender, RoutedEventArgs e)
    {
        string? url = _prismService.ClipboardCandidateUrl;
        _prismService.DismissClipboardCandidate();
        if (!string.IsNullOrWhiteSpace(url))
        {
            await _prismService.SaveLinkClipAsync(url, PrismSearchEngineHelper.ExtractCleanDomain(url));
            ShowToast("Saved Clipboard Link to Vault");
        }
    }

    private void ClipboardDismiss_Click(object sender, RoutedEventArgs e)
    {
        _prismService.DismissClipboardCandidate();
    }

    private async void AddSpeedDialSite_Click(object sender, RoutedEventArgs e)
    {
        var titleBox = new TextBox { PlaceholderText = "Title (e.g. GitHub)", Margin = new Thickness(0, 0, 0, 8) };
        var urlBox = new TextBox { PlaceholderText = "https://github.com", Text = _currentUrl };
        var panel = new StackPanel();
        panel.Children.Add(titleBox);
        panel.Children.Add(urlBox);

        var dialog = new ContentDialog
        {
            Title = "Pin Site to Speed Dial",
            Content = panel,
            PrimaryButtonText = "Pin Site",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot
        };

        if (await dialog.ShowAsync() == ContentDialogResult.Primary && !string.IsNullOrWhiteSpace(urlBox.Text))
        {
            await _prismService.TogglePinSiteAsync(titleBox.Text, urlBox.Text);
            ShowToast("Pinned to Speed Dial");
        }
    }

    private void SpeedDialGridView_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is PrismPinnedSite site)
        {
            NavigateActiveTabToUrl(site.Url);
        }
    }

    private async void RemoveSpeedDialPin_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string pinId)
        {
            await _prismService.DeletePinnedSiteAsync(pinId);
        }
    }

    private void RecentClipRow_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string url && !string.IsNullOrWhiteSpace(url))
        {
            NavigateActiveTabToUrl(url);
        }
    }

    private async void SelectionSaveQuote_Click(object sender, RoutedEventArgs e)
    {
        FloatingSelectionPill.Visibility = Visibility.Collapsed;
        if (string.IsNullOrWhiteSpace(_selectedQuoteCandidate))
        {
            return;
        }

        await _prismService.SaveQuoteClipAsync(_selectedQuoteCandidate, _currentUrl, _currentPageTitle);
        ShowToast("Saved Quote to Prism Vault");
    }

    private async void SelectionSendTagdos_Click(object sender, RoutedEventArgs e)
    {
        FloatingSelectionPill.Visibility = Visibility.Collapsed;
        if (string.IsNullOrWhiteSpace(_selectedQuoteCandidate))
        {
            return;
        }

        var clip = await _prismService.SaveQuoteClipAsync(_selectedQuoteCandidate, _currentUrl, _currentPageTitle);
        await _prismService.SendClipToTagdosAsync(clip);
        ShowToast("Sent Quote to TagDoS (#prism)");
    }

    private async void SelectionExplain_Click(object sender, RoutedEventArgs e)
    {
        FloatingSelectionPill.Visibility = Visibility.Collapsed;
        if (!_isStudioPaneOpen)
        {
            ToggleStudioPaneButton_Click(sender, e);
        }

        StudioTabCoPilotBtn_Click(sender, e);
        await ExecuteCoPilotActionAsync(PrismCoPilotAction.ExplainSelection, _selectedQuoteCandidate);
    }

    private void CloseOAuthPopup_Click(object sender, RoutedEventArgs e)
    {
        OAuthPopupOverlay.Visibility = Visibility.Collapsed;
        ActiveWebViewControl?.CoreWebView2?.Reload();
    }

    // ── Prism Studio Tabs (`Co-Pilot` & `Vault`) ──────────────────────────────

    private void StudioTabCoPilotBtn_Click(object sender, RoutedEventArgs e)
    {
        CoPilotPaneGrid.Visibility = Visibility.Visible;
        VaultPaneGrid.Visibility = Visibility.Collapsed;
        StudioTabCoPilotBtn.Background = new SolidColorBrush(Color.FromArgb(51, 0, 229, 255));
        StudioTabVaultBtn.Background = new SolidColorBrush(Colors.Transparent);
    }

    private void StudioTabVaultBtn_Click(object sender, RoutedEventArgs e)
    {
        CoPilotPaneGrid.Visibility = Visibility.Collapsed;
        VaultPaneGrid.Visibility = Visibility.Visible;
        StudioTabVaultBtn.Background = new SolidColorBrush(Color.FromArgb(51, 0, 229, 255));
        StudioTabCoPilotBtn.Background = new SolidColorBrush(Colors.Transparent);
        ApplyVaultFilter();
    }

    private async Task<(string Title, string BodyText, string SelectedText)> ExtractLiveDomContextAsync()
    {
        var core = ActiveWebViewControl?.CoreWebView2;
        if (core == null || string.IsNullOrWhiteSpace(_currentUrl))
        {
            return (_currentPageTitle, string.Empty, _selectedQuoteCandidate);
        }

        try
        {
            string jsonResult = await core.ExecuteScriptAsync("window.__prismExtractDomContext ? window.__prismExtractDomContext() : ({ title: document.title, bodyText: document.body ? document.body.innerText.slice(0, 12000) : '', selectedText: '' })");
            if (!string.IsNullOrWhiteSpace(jsonResult) && jsonResult != "null")
            {
                var obj = JObject.Parse(jsonResult);
                string title = obj["title"]?.ToString() ?? _currentPageTitle;
                string body = obj["bodyText"]?.ToString() ?? string.Empty;
                string sel = obj["selectedText"]?.ToString() ?? _selectedQuoteCandidate;
                return (title, body, sel);
            }
        }
        catch { }

        return (_currentPageTitle, string.Empty, _selectedQuoteCandidate);
    }

    private async Task ExecuteCoPilotActionAsync(PrismCoPilotAction action, string? explicitSelection = null)
    {
        CoPilotSpinner.Visibility = Visibility.Visible;
        CoPilotSpinner.IsActive = true;
        try
        {
            var (title, body, sel) = await ExtractLiveDomContextAsync();
            string effectiveSel = !string.IsNullOrWhiteSpace(explicitSelection) ? explicitSelection : sel;
            var turn = await _prismService.RunCoPilotActionAsync(action, title, _currentUrl, body, effectiveSel);
            _turns.Insert(0, turn);
            RenderCoPilotTurns();
        }
        finally
        {
            CoPilotSpinner.IsActive = false;
            CoPilotSpinner.Visibility = Visibility.Collapsed;
        }
    }

    private async void CoPilotTldr_Click(object sender, RoutedEventArgs e) => await ExecuteCoPilotActionAsync(PrismCoPilotAction.TldrSummary);
    private async void CoPilotTasks_Click(object sender, RoutedEventArgs e) => await ExecuteCoPilotActionAsync(PrismCoPilotAction.ExtractTasks);
    private async void CoPilotFacts_Click(object sender, RoutedEventArgs e) => await ExecuteCoPilotActionAsync(PrismCoPilotAction.KeyFactsAndNumbers);
    private async void CoPilotExplain_Click(object sender, RoutedEventArgs e) => await ExecuteCoPilotActionAsync(PrismCoPilotAction.ExplainSelection);

    private void CoPilotQuestionBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == Windows.System.VirtualKey.Enter)
        {
            e.Handled = true;
            CoPilotSendQuestion_Click(sender, e);
        }
    }

    private async void CoPilotSendQuestion_Click(object sender, RoutedEventArgs e)
    {
        string question = CoPilotQuestionBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(question))
        {
            return;
        }

        CoPilotQuestionBox.Text = string.Empty;
        CoPilotSpinner.Visibility = Visibility.Visible;
        CoPilotSpinner.IsActive = true;
        try
        {
            var (title, body, sel) = await ExtractLiveDomContextAsync();
            var turn = await _prismService.AskCoPilotQuestionAsync(question, title, _currentUrl, body, sel);
            _turns.Insert(0, turn);
            RenderCoPilotTurns();
        }
        finally
        {
            CoPilotSpinner.IsActive = false;
            CoPilotSpinner.Visibility = Visibility.Collapsed;
        }
    }

    private void RenderCoPilotTurns()
    {
        CoPilotTurnsStack.Children.Clear();
        CoPilotEmptyHint.Visibility = _turns.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        foreach (var turn in _turns)
        {
            var stack = new StackPanel { Spacing = 6 };
            var header = new Grid();
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var promptText = new TextBlock
            {
                Text = turn.Prompt,
                FontSize = 12,
                FontWeight = Microsoft.UI.Text.FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromArgb(255, 0, 229, 255)),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            var badgeText = new TextBlock
            {
                Text = turn.EngineBadge,
                FontSize = 10,
                Foreground = new SolidColorBrush(Color.FromArgb(180, 168, 85, 247))
            };
            Grid.SetColumn(badgeText, 1);
            header.Children.Add(promptText);
            header.Children.Add(badgeText);
            stack.Children.Add(header);

            stack.Children.Add(new TextBlock
            {
                Text = turn.ResponseMarkdown,
                FontSize = 12,
                LineHeight = 18,
                TextWrapping = TextWrapping.Wrap,
                IsTextSelectionEnabled = true
            });

            foreach (string bullet in turn.KeyBullets)
            {
                stack.Children.Add(new TextBlock
                {
                    Text = $"• {bullet}",
                    FontSize = 11.5,
                    TextWrapping = TextWrapping.Wrap,
                    Opacity = 0.88
                });
            }

            var actionsRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(0, 4, 0, 0) };
            var saveAiBtn = new Button { Content = "Save AI Note", Padding = new Thickness(8, 3, 8, 3), CornerRadius = new CornerRadius(8), FontSize = 11 };
            var capturedTurn = turn;
            saveAiBtn.Click += async (_, _) =>
            {
                await _prismService.SaveAiSummaryClipAsync(capturedTurn);
                ShowToast("Saved AI Note to Prism Vault");
            };
            actionsRow.Children.Add(saveAiBtn);

            if (turn.SuggestedTasks.Count > 0)
            {
                var sendTasksBtn = new Button { Content = "→ Tasks to TagDoS", Padding = new Thickness(8, 3, 8, 3), CornerRadius = new CornerRadius(8), FontSize = 11 };
                sendTasksBtn.Click += async (_, _) =>
                {
                    await _prismService.SendTasksToTagdosAsync(capturedTurn.SuggestedTasks, capturedTurn.PageTitle, capturedTurn.SourceUrl);
                    ShowToast("Sent Tasks to TagDoS (#prism)");
                };
                actionsRow.Children.Add(sendTasksBtn);
            }

            stack.Children.Add(actionsRow);

            CoPilotTurnsStack.Children.Add(new Border
            {
                Padding = new Thickness(12, 10, 12, 10),
                CornerRadius = new CornerRadius(12),
                Background = new SolidColorBrush(Color.FromArgb(22, 255, 255, 255)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                Child = stack
            });
        }
    }

    // ── Vault Filter & Hierarchical Folder Management ───────────────────────

    private async Task<byte[]?> CaptureImageBytesAsync(CoreWebView2? core, string imgSrc)
    {
        string trimmed = (imgSrc ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }

        byte[]? bytes = null;
        if (trimmed.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase))
        {
            bytes = DecodeDataUrlBytes(trimmed);
        }

        if (bytes == null && core != null)
        {
            string reqId = Guid.NewGuid().ToString("N");
            var tcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            _pendingImageCaptures[reqId] = tcs;

            string js = $"window.__prismCaptureImageDataUrl && window.__prismCaptureImageDataUrl({JsonConvert.SerializeObject(reqId)}, {JsonConvert.SerializeObject(trimmed)});";
            DispatcherQueue?.TryEnqueue(async () =>
            {
                try { await core.ExecuteScriptAsync(js); } catch { tcs.TrySetResult(string.Empty); }
            });

            var completed = await Task.WhenAny(tcs.Task, Task.Delay(6000)).ConfigureAwait(false);
            _pendingImageCaptures.TryRemove(reqId, out _);
            string captured = completed == tcs.Task ? await tcs.Task.ConfigureAwait(false) : string.Empty;
            if (captured.StartsWith("data:image", StringComparison.OrdinalIgnoreCase))
            {
                bytes = DecodeDataUrlBytes(captured);
            }
        }

        if (bytes == null &&
            (trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
             trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
        {
            try
            {
                bytes = await _imageInspectorHttpClient.GetByteArrayAsync(trimmed).ConfigureAwait(false);
            }
            catch { }
        }

        return bytes;
    }

    private async Task CaptureAndSaveImageToVaultAsync(CoreWebView2? core, string imgSrc, string title)
    {
        string trimmed = (imgSrc ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return;
        }

        byte[]? bytes = await CaptureImageBytesAsync(core, trimmed).ConfigureAwait(false);
        string? remoteRef = (trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            ? trimmed
            : null;
        await _prismService.SaveImageClipAsync(
            rawImageBytes: bytes,
            remoteImageUrl: remoteRef,
            sourceUrl: _currentUrl,
            title: string.IsNullOrWhiteSpace(title) ? "Web Image" : title);

        DispatcherQueue?.TryEnqueue(() => ShowToast("Saved Image to Prism Vault"));
    }

    private static byte[]? DecodeDataUrlBytes(string dataUrl)
    {
        int comma = dataUrl.IndexOf(',');
        if (comma < 0)
        {
            return null;
        }

        try
        {
            return Convert.FromBase64String(dataUrl.Substring(comma + 1));
        }
        catch
        {
            return null;
        }
    }

    private string? CurrentScopedFolderId => (_vaultScope != "all" && _vaultScope != "unfiled") ? _vaultScope : null;

    private List<PrismClip> ComputeFilteredClips()
    {
        string query = (VaultSearchBox?.Text ?? string.Empty).Trim();
        var filtered = _prismService.Clips.AsEnumerable();
        string? folderId = CurrentScopedFolderId;

        if (_vaultScope == "unfiled")
        {
            filtered = filtered.Where(c => string.IsNullOrWhiteSpace(c.FolderId));
        }
        else if (!string.IsNullOrWhiteSpace(folderId))
        {
            if (string.IsNullOrEmpty(query))
            {
                filtered = filtered.Where(c => string.Equals(c.FolderId, folderId, StringComparison.OrdinalIgnoreCase));
            }
            else
            {
                var subtree = _prismService.GetDescendantFolderIds(folderId);
                filtered = filtered.Where(c => !string.IsNullOrWhiteSpace(c.FolderId) && subtree.Contains(c.FolderId));
            }
        }

        if (_vaultFilterType != "all")
        {
            var expected = PrismClipTypeExtensions.FromRawValue(_vaultFilterType);
            filtered = filtered.Where(c => c.ClipType == expected);
        }

        if (!string.IsNullOrEmpty(query))
        {
            string cleanTag = query.TrimStart('#');
            filtered = filtered.Where(c =>
                c.Title.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                c.ContentText.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                c.Domain.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                c.Tags.Any(t => t.Contains(cleanTag, StringComparison.OrdinalIgnoreCase)));
        }

        return filtered.ToList();
    }

    private void VaultSearchBox_TextChanged(object sender, TextChangedEventArgs e) => ApplyVaultFilter();

    private void VaultFilterChip_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string filterTag)
        {
            _vaultFilterType = filterTag;
            ApplyVaultFilter();
        }
    }

    private void VaultScopeAll_Click(object sender, RoutedEventArgs e)
    {
        _vaultScope = "all";
        ApplyVaultFilter();
    }

    private void VaultScopeUnfiled_Click(object sender, RoutedEventArgs e)
    {
        _vaultScope = "unfiled";
        ApplyVaultFilter();
    }

    private async void VaultNewFolder_Click(object sender, RoutedEventArgs e)
    {
        await ShowFolderEditorDialogAsync(editingFolder: null, parentId: CurrentScopedFolderId);
    }

    private void VaultToggleSelectMode_Click(object sender, RoutedEventArgs e)
    {
        _isVaultMultiSelect = !_isVaultMultiSelect;
        if (!_isVaultMultiSelect)
        {
            _selectedVaultClipIds.Clear();
        }
        ApplyVaultFilter();
    }

    private void VaultBulkSelectAll_Click(object sender, RoutedEventArgs e)
    {
        var visibleIds = ComputeFilteredClips().Select(c => c.Id).ToList();
        bool allSelected = visibleIds.Count > 0 && visibleIds.All(id => _selectedVaultClipIds.Contains(id));
        if (allSelected)
        {
            foreach (string id in visibleIds)
            {
                _selectedVaultClipIds.Remove(id);
            }
        }
        else
        {
            foreach (string id in visibleIds)
            {
                _selectedVaultClipIds.Add(id);
            }
        }
        ApplyVaultFilter();
    }

    private void VaultBulkMove_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedVaultClipIds.Count == 0 || sender is not FrameworkElement anchor)
        {
            return;
        }
        ShowMoveClipsFlyout(anchor, _selectedVaultClipIds.ToList());
    }

    private async void VaultBulkDelete_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedVaultClipIds.Count == 0 || XamlRoot == null)
        {
            return;
        }

        var ids = _selectedVaultClipIds.ToList();
        var dialog = new ContentDialog
        {
            Title = $"Delete {ids.Count} Selected Clip(s)?",
            Content = "Selected clips will be moved to Vault Trash and can be restored within 30 days.",
            PrimaryButtonText = "Delete",
            CloseButtonText = "Cancel",
            XamlRoot = XamlRoot
        };

        var result = await dialog.ShowAsync();
        if (result == ContentDialogResult.Primary)
        {
            await _prismService.DeleteClipsAsync(ids);
            _selectedVaultClipIds.Clear();
            _isVaultMultiSelect = false;
            ApplyVaultFilter();
            ShowToast($"Moved {ids.Count} clip(s) to Vault Trash");
        }
    }

    private void ShowMoveClipsFlyout(FrameworkElement anchor, List<string> clipIds)
    {
        var flyout = new MenuFlyout();

        var unfiledItem = new MenuFlyoutItem { Text = "Unfiled (Root)" };
        unfiledItem.Click += async (_, _) =>
        {
            await _prismService.MoveClipsAsync(clipIds, null);
            _selectedVaultClipIds.Clear();
            _isVaultMultiSelect = false;
            ShowToast($"Moved {clipIds.Count} clip(s) to Unfiled");
        };
        flyout.Items.Add(unfiledItem);

        var hierarchy = _prismService.GetFlattenedFolderHierarchy();
        if (hierarchy.Count > 0)
        {
            flyout.Items.Add(new MenuFlyoutSeparator());
            foreach (var node in hierarchy)
            {
                string indent = new string(' ', node.Depth * 2);
                var item = new MenuFlyoutItem { Text = $"{indent}{node.Folder.Name}" };
                string destId = node.Folder.Id;
                string destName = node.Folder.Name;
                item.Click += async (_, _) =>
                {
                    await _prismService.MoveClipsAsync(clipIds, destId);
                    _selectedVaultClipIds.Clear();
                    _isVaultMultiSelect = false;
                    ShowToast($"Moved {clipIds.Count} clip(s) to {destName}");
                };
                flyout.Items.Add(item);
            }
        }

        flyout.Items.Add(new MenuFlyoutSeparator());
        var createAndMoveItem = new MenuFlyoutItem { Text = "+ New Folder..." };
        createAndMoveItem.Click += async (_, _) =>
        {
            await ShowFolderEditorDialogAsync(editingFolder: null, parentId: CurrentScopedFolderId);
        };
        flyout.Items.Add(createAndMoveItem);

        flyout.ShowAt(anchor);
    }

    private void ApplyVaultFilter()
    {
        if (VaultClipsHostPanel == null || VaultSubfoldersPanel == null)
        {
            return;
        }

        string query = (VaultSearchBox?.Text ?? string.Empty).Trim();
        var filtered = ComputeFilteredClips();

        if (VaultScopeAllBtn != null)
        {
            VaultScopeAllBtn.Content = $"All ({_prismService.Clips.Count})";
            VaultScopeAllBtn.Background = _vaultScope == "all"
                ? new SolidColorBrush(Color.FromArgb(255, 0, 229, 255))
                : new SolidColorBrush(Color.FromArgb(22, 255, 255, 255));
            VaultScopeAllBtn.Foreground = new SolidColorBrush(_vaultScope == "all" ? Colors.Black : Colors.White);
        }

        if (VaultScopeUnfiledBtn != null)
        {
            VaultScopeUnfiledBtn.Content = $"Unfiled ({_prismService.GetClipCount(null)})";
            VaultScopeUnfiledBtn.Background = _vaultScope == "unfiled"
                ? new SolidColorBrush(Color.FromArgb(255, 0, 229, 255))
                : new SolidColorBrush(Color.FromArgb(22, 255, 255, 255));
            VaultScopeUnfiledBtn.Foreground = new SolidColorBrush(_vaultScope == "unfiled" ? Colors.Black : Colors.White);
        }

        if (VaultSelectModeBtn != null)
        {
            VaultSelectModeBtn.Content = _isVaultMultiSelect ? "Done" : "Select";
            VaultSelectModeBtn.Background = _isVaultMultiSelect
                ? new SolidColorBrush(Color.FromArgb(255, 0, 229, 255))
                : new SolidColorBrush(Color.FromArgb(35, 0, 229, 255));
            VaultSelectModeBtn.Foreground = new SolidColorBrush(_isVaultMultiSelect ? Colors.Black : Color.FromArgb(255, 0, 229, 255));
        }

        if (VaultBreadcrumbScroll != null && VaultBreadcrumbPanel != null)
        {
            VaultBreadcrumbPanel.Children.Clear();
            string? activeFolderId = CurrentScopedFolderId;
            if (!string.IsNullOrWhiteSpace(activeFolderId))
            {
                var crumbs = _prismService.GetFolderBreadcrumb(activeFolderId);
                VaultBreadcrumbScroll.Visibility = crumbs.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

                var homeBtn = new Button { Content = "All", Padding = new Thickness(6, 2, 6, 2), CornerRadius = new CornerRadius(8), FontSize = 11 };
                homeBtn.Click += VaultScopeAll_Click;
                VaultBreadcrumbPanel.Children.Add(homeBtn);

                foreach (var crumb in crumbs)
                {
                    VaultBreadcrumbPanel.Children.Add(new TextBlock
                    {
                        Text = "›",
                        FontSize = 12,
                        VerticalAlignment = VerticalAlignment.Center,
                        Foreground = new SolidColorBrush(Color.FromArgb(160, 255, 255, 255))
                    });
                    string crumbId = crumb.Id;
                    var crumbBtn = new Button
                    {
                        Content = crumb.Name,
                        Padding = new Thickness(7, 2, 7, 2),
                        CornerRadius = new CornerRadius(8),
                        FontSize = 11,
                        FontWeight = crumbId == activeFolderId ? Microsoft.UI.Text.FontWeights.Bold : Microsoft.UI.Text.FontWeights.Normal
                    };
                    crumbBtn.Click += (_, _) =>
                    {
                        _vaultScope = crumbId;
                        ApplyVaultFilter();
                    };
                    VaultBreadcrumbPanel.Children.Add(crumbBtn);
                }
            }
            else
            {
                VaultBreadcrumbScroll.Visibility = Visibility.Collapsed;
            }
        }

        if (VaultBulkActionBar != null)
        {
            VaultBulkActionBar.Visibility = _isVaultMultiSelect ? Visibility.Visible : Visibility.Collapsed;
            if (_isVaultMultiSelect)
            {
                bool allSel = filtered.Count > 0 && filtered.All(c => _selectedVaultClipIds.Contains(c.Id));
                if (VaultBulkSelectAllBtn != null) VaultBulkSelectAllBtn.Content = allSel ? "Clear All" : "Select All";
                if (VaultBulkCountText != null) VaultBulkCountText.Text = $"{_selectedVaultClipIds.Count} selected";
                if (VaultBulkMoveBtn != null)
                {
                    VaultBulkMoveBtn.Content = $"Move ({_selectedVaultClipIds.Count})";
                    VaultBulkMoveBtn.IsEnabled = _selectedVaultClipIds.Count > 0;
                }
                if (VaultBulkDeleteBtn != null)
                {
                    VaultBulkDeleteBtn.Content = $"Delete ({_selectedVaultClipIds.Count})";
                    VaultBulkDeleteBtn.IsEnabled = _selectedVaultClipIds.Count > 0;
                }
            }
        }

        VaultSubfoldersPanel.Children.Clear();
        if (string.IsNullOrEmpty(query) && _vaultScope != "unfiled")
        {
            var childFolders = _prismService.ChildFolders(CurrentScopedFolderId);
            foreach (var folder in childFolders)
            {
                VaultSubfoldersPanel.Children.Add(BuildVaultFolderRow(folder));
            }
        }

        VaultClipsHostPanel.Children.Clear();
        _vaultClipCards.Clear();
        foreach (var clip in filtered)
        {
            var card = BuildVaultClipCard(clip);
            _vaultClipCards[clip.Id] = card;
            VaultClipsHostPanel.Children.Add(card);
        }
    }

    private Border BuildVaultFolderRow(PrismFolder folder)
    {
        Color tint = ParseWinUIColorHex(folder.ColorHex);
        int clipCount = _prismService.GetClipCount(folder.Id, includeSubfolders: true);
        int subCount = _prismService.ChildFolders(folder.Id).Count;

        var grid = new Grid { ColumnSpacing = 8 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Auto) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Auto) });

        var icon = new FontIcon
        {
            Glyph = "\uE8B7",
            FontFamily = new FontFamily("Segoe Fluent Icons"),
            FontSize = 15,
            Foreground = new SolidColorBrush(tint),
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(icon, 0);

        var textStack = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center };
        textStack.Children.Add(new TextBlock
        {
            Text = folder.Name,
            FontSize = 12.5,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        textStack.Children.Add(new TextBlock
        {
            Text = subCount > 0 ? $"{clipCount} clips · {subCount} subfolders" : $"{clipCount} clips",
            FontSize = 10.5,
            Foreground = new SolidColorBrush(Color.FromArgb(165, 255, 255, 255))
        });

        var openBtn = new Button
        {
            Content = textStack,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left,
            Background = new SolidColorBrush(Colors.Transparent),
            BorderThickness = new Thickness(0),
            Padding = new Thickness(2, 2, 2, 2)
        };
        string fid = folder.Id;
        openBtn.Click += (_, _) =>
        {
            _vaultScope = fid;
            ApplyVaultFilter();
        };
        Grid.SetColumn(openBtn, 1);

        var moreBtn = new Button
        {
            Padding = new Thickness(6, 4, 6, 4),
            CornerRadius = new CornerRadius(8),
            Background = new SolidColorBrush(Colors.Transparent),
            BorderThickness = new Thickness(0),
            Content = new FontIcon { Glyph = "\uE712", FontFamily = new FontFamily("Segoe Fluent Icons"), FontSize = 12 }
        };
        moreBtn.Click += (_, _) =>
        {
            var menu = new MenuFlyout();
            var newSub = new MenuFlyoutItem { Text = "New Subfolder" };
            newSub.Click += async (_, _) => await ShowFolderEditorDialogAsync(null, folder.Id);
            var renameItem = new MenuFlyoutItem { Text = "Rename / Color" };
            renameItem.Click += async (_, _) => await ShowFolderEditorDialogAsync(folder, folder.ParentId);
            var deleteItem = new MenuFlyoutItem { Text = "Delete Folder…" };
            deleteItem.Click += async (_, _) => await ConfirmDeleteFolderAsync(folder);

            menu.Items.Add(newSub);
            menu.Items.Add(renameItem);
            menu.Items.Add(new MenuFlyoutSeparator());
            menu.Items.Add(deleteItem);
            menu.ShowAt(moreBtn);
        };
        Grid.SetColumn(moreBtn, 2);

        grid.Children.Add(icon);
        grid.Children.Add(openBtn);
        grid.Children.Add(moreBtn);

        return new Border
        {
            Padding = new Thickness(10, 7, 8, 7),
            CornerRadius = new CornerRadius(11),
            Background = new SolidColorBrush(Color.FromArgb(14, 255, 255, 255)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(72, tint.R, tint.G, tint.B)),
            BorderThickness = new Thickness(1),
            Child = grid
        };
    }

    private void OpenVaultClipInCurrentTab(PrismClip clip)
    {
        if (string.IsNullOrWhiteSpace(clip.SourceUrl))
        {
            return;
        }

        _lastOpenedVaultClipId = clip.Id;
        NavigateActiveTabToUrl(clip.SourceUrl);
    }

    private static bool IsDescendantOfInteractiveControl(DependencyObject? source)
    {
        var current = source;
        while (current != null)
        {
            if (current is Button || current is CheckBox)
            {
                return true;
            }
            current = VisualTreeHelper.GetParent(current);
        }
        return false;
    }

    private Border BuildVaultClipCard(PrismClip clip)
    {
        bool isSelected = _selectedVaultClipIds.Contains(clip.Id);
        bool activeDomainMatch = string.Equals(_lastOpenedVaultClipId, clip.Id, StringComparison.Ordinal)
            && !string.IsNullOrWhiteSpace(clip.Domain)
            && string.Equals(PrismSearchEngineHelper.ExtractCleanDomain(_currentUrl), clip.Domain, StringComparison.OrdinalIgnoreCase);
        bool isActiveInCurrentTab = !string.IsNullOrWhiteSpace(_currentUrl)
            && (clip.MatchesActiveUrl(_currentUrl) || activeDomainMatch);
        bool isHighlighted = _isVaultMultiSelect ? isSelected : isActiveInCurrentTab;
        var assignedFolder = _prismService.GetFolderById(clip.FolderId);

        var rootStack = new StackPanel { Spacing = 6 };

        var headerGrid = new Grid { ColumnSpacing = 6 };
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Auto) });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Auto) });

        if (_isVaultMultiSelect)
        {
            var cb = new CheckBox
            {
                IsChecked = isSelected,
                MinWidth = 0,
                Padding = new Thickness(0),
                VerticalAlignment = VerticalAlignment.Center
            };
            cb.Checked += (_, _) =>
            {
                _selectedVaultClipIds.Add(clip.Id);
                ApplyVaultFilter();
            };
            cb.Unchecked += (_, _) =>
            {
                _selectedVaultClipIds.Remove(clip.Id);
                ApplyVaultFilter();
            };
            Grid.SetColumn(cb, 0);
            headerGrid.Children.Add(cb);
        }
        else
        {
            var typeIcon = new FontIcon
            {
                Glyph = clip.TypeGlyph,
                FontFamily = new FontFamily("Segoe Fluent Icons"),
                FontSize = 12,
                Foreground = new SolidColorBrush(Color.FromArgb(255, 0, 229, 255)),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(typeIcon, 0);
            headerGrid.Children.Add(typeIcon);
        }

        var titleTextBlock = new TextBlock
        {
            Text = clip.Title,
            FontSize = 12.5,
            FontWeight = Microsoft.UI.Text.FontWeights.Bold,
            MaxLines = 2,
            TextWrapping = TextWrapping.Wrap,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        var domainLabelText = new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(clip.Domain) ? clip.TypeBadge : clip.Domain,
            FontSize = 10.5,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Color.FromArgb(255, 0, 229, 255)),
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        Grid.SetColumn(domainLabelText, 1);
        headerGrid.Children.Add(domainLabelText);

        var rightHeaderBadges = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 5,
            VerticalAlignment = VerticalAlignment.Center
        };
        if (!_isVaultMultiSelect && _prismService.IsLocalOnlyClip(clip.Id))
        {
            rightHeaderBadges.Children.Add(new FontIcon
            {
                Glyph = "\uE72E",
                FontFamily = new FontFamily("Segoe Fluent Icons"),
                FontSize = 10.5,
                Foreground = new SolidColorBrush(Color.FromArgb(255, 16, 185, 129)),
                VerticalAlignment = VerticalAlignment.Center
            });
        }
        if (!_isVaultMultiSelect && isActiveInCurrentTab)
        {
            rightHeaderBadges.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(6, 2, 6, 2),
                Background = new SolidColorBrush(Color.FromArgb(44, 0, 229, 255)),
                Child = new TextBlock
                {
                    Text = "● Active",
                    FontSize = 9.5,
                    FontWeight = Microsoft.UI.Text.FontWeights.Bold,
                    Foreground = new SolidColorBrush(Color.FromArgb(255, 0, 229, 255))
                }
            });
        }
        rightHeaderBadges.Children.Add(new TextBlock
        {
            Text = (assignedFolder != null && _vaultScope == "all") ? $"{clip.TypeBadge} · {assignedFolder.Name}" : clip.TypeBadge,
            FontSize = 10,
            FontWeight = Microsoft.UI.Text.FontWeights.Bold,
            Foreground = new SolidColorBrush(Color.FromArgb(255, 0, 229, 255)),
            VerticalAlignment = VerticalAlignment.Center
        });
        Grid.SetColumn(rightHeaderBadges, 2);
        headerGrid.Children.Add(rightHeaderBadges);
        rootStack.Children.Add(headerGrid);

        string? linkThumbUrl = clip.ResolvedLinkThumbnailUrl;
        var textCol = new StackPanel { Spacing = 4 };
        textCol.Children.Add(titleTextBlock);
        if (clip.ClipType != PrismClipType.Image && !string.IsNullOrWhiteSpace(clip.ContentText))
        {
            textCol.Children.Add(new TextBlock
            {
                Text = clip.ContentText,
                FontSize = 11.5,
                Foreground = new SolidColorBrush(Color.FromArgb(195, 255, 255, 255)),
                MaxLines = 3,
                TextWrapping = TextWrapping.Wrap,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
        }

        if (!string.IsNullOrWhiteSpace(linkThumbUrl) && Uri.TryCreate(linkThumbUrl, UriKind.Absolute, out var thumbUri))
        {
            var contentGrid = new Grid { ColumnSpacing = 10 };
            contentGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            contentGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Auto) });
            Grid.SetColumn(textCol, 0);
            contentGrid.Children.Add(textCol);

            var thumbBorder = new Border
            {
                Width = 56,
                Height = 56,
                CornerRadius = new CornerRadius(10),
                BorderBrush = new SolidColorBrush(Color.FromArgb(36, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                VerticalAlignment = VerticalAlignment.Top
            };
            var thumbImage = new Image
            {
                Stretch = Stretch.UniformToFill,
                Source = new BitmapImage(thumbUri) { DecodePixelWidth = 112 }
            };
            thumbImage.ImageFailed += (_, _) => thumbBorder.Visibility = Visibility.Collapsed;
            thumbBorder.Child = thumbImage;
            thumbBorder.Tapped += async (_, tapArgs) =>
            {
                tapArgs.Handled = true;
                await OpenEphemeralImageInspectorDialogAsync(linkThumbUrl, clip.Title);
            };
            Grid.SetColumn(thumbBorder, 1);
            contentGrid.Children.Add(thumbBorder);
            rootStack.Children.Add(contentGrid);
        }
        else
        {
            rootStack.Children.Add(textCol);
        }

        if (clip.ClipType == PrismClipType.Image)
        {
            var imageBorder = new Border
            {
                MaxHeight = 160,
                CornerRadius = new CornerRadius(10),
                Visibility = Visibility.Collapsed
            };
            var clipImage = new Image { Stretch = Stretch.Uniform };
            imageBorder.Child = clipImage;
            string? resolvedClipPath = null;
            imageBorder.Tapped += async (_, tapArgs) =>
            {
                tapArgs.Handled = true;
                await OpenEphemeralImageInspectorDialogAsync(
                    string.IsNullOrWhiteSpace(clip.SourceUrl) ? null : clip.SourceUrl,
                    clip.Title,
                    localFilePath: resolvedClipPath);
            };
            rootStack.Children.Add(imageBorder);

            _ = Task.Run(async () =>
            {
                string? localPath = await _prismService.ResolveClipImageLocalPathAsync(clip).ConfigureAwait(false);
                if (!string.IsNullOrWhiteSpace(localPath) && File.Exists(localPath))
                {
                    resolvedClipPath = localPath;
                    DispatcherQueue.TryEnqueue(() =>
                    {
                        try
                        {
                            clipImage.Source = new BitmapImage(new Uri(localPath));
                            imageBorder.Visibility = Visibility.Visible;
                        }
                        catch { }
                    });
                }
            });

            if (!string.IsNullOrWhiteSpace(clip.ContentText))
            {
                rootStack.Children.Add(new TextBlock
                {
                    Text = clip.ContentText,
                    FontSize = 11.5,
                    Foreground = new SolidColorBrush(Color.FromArgb(195, 255, 255, 255)),
                    MaxLines = 3,
                    TextWrapping = TextWrapping.Wrap,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
            }
        }

        var footerGrid = new Grid { ColumnSpacing = 4 };
        footerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        footerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Auto) });
        footerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Auto) });
        footerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Auto) });
        footerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Auto) });

        var domainBlock = new TextBlock
        {
            Text = clip.SourceUrl,
            FontSize = 10,
            Foreground = new SolidColorBrush(Color.FromArgb(135, 255, 255, 255)),
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        Grid.SetColumn(domainBlock, 0);

        var moveBtn = new Button
        {
            Padding = new Thickness(6, 2, 6, 2),
            CornerRadius = new CornerRadius(8),
            Content = new FontIcon
            {
                Glyph = "\uE8B7",
                FontFamily = new FontFamily("Segoe Fluent Icons"),
                FontSize = 11,
                Foreground = new SolidColorBrush(assignedFolder != null ? ParseWinUIColorHex(assignedFolder.ColorHex) : Color.FromArgb(190, 255, 255, 255))
            }
        };
        moveBtn.Click += (_, _) => ShowMoveClipsFlyout(moveBtn, new List<string> { clip.Id });
        Grid.SetColumn(moveBtn, 1);

        var tagdosBtn = new Button { Content = "→TagDoS", Tag = clip.Id, Padding = new Thickness(7, 2, 7, 2), CornerRadius = new CornerRadius(8), FontSize = 10.5 };
        tagdosBtn.Click += VaultClipSendTagdos_Click;
        Grid.SetColumn(tagdosBtn, 2);

        var readLaterBtn = new Button { Content = "ReadLater", Tag = clip.Id, Padding = new Thickness(7, 2, 7, 2), CornerRadius = new CornerRadius(8), FontSize = 10.5 };
        readLaterBtn.Click += VaultClipReadLater_Click;
        Grid.SetColumn(readLaterBtn, 3);

        var deleteBtn = new Button
        {
            Tag = clip.Id,
            Padding = new Thickness(6, 2, 6, 2),
            CornerRadius = new CornerRadius(8),
            Background = new SolidColorBrush(Colors.Transparent),
            BorderThickness = new Thickness(0),
            Content = new FontIcon { Glyph = "\uE74D", FontFamily = new FontFamily("Segoe Fluent Icons"), FontSize = 11, Foreground = new SolidColorBrush(Color.FromArgb(255, 239, 68, 68)) }
        };
        deleteBtn.Click += VaultClipDelete_Click;
        Grid.SetColumn(deleteBtn, 4);

        footerGrid.Children.Add(domainBlock);
        footerGrid.Children.Add(moveBtn);
        footerGrid.Children.Add(tagdosBtn);
        footerGrid.Children.Add(readLaterBtn);
        footerGrid.Children.Add(deleteBtn);
        rootStack.Children.Add(footerGrid);

        var cardBorder = new Border
        {
            Padding = new Thickness(10),
            CornerRadius = new CornerRadius(12),
            Background = new SolidColorBrush(isHighlighted ? Color.FromArgb(36, 0, 229, 255) : Color.FromArgb(20, 255, 255, 255)),
            BorderBrush = new SolidColorBrush(isHighlighted ? Color.FromArgb((byte)(_isVaultMultiSelect ? 170 : 215), 0, 229, 255) : Color.FromArgb(36, 255, 255, 255)),
            BorderThickness = new Thickness((!_isVaultMultiSelect && isActiveInCurrentTab) ? 1.5 : 1),
            Child = rootStack
        };
        cardBorder.Tapped += (_, args) =>
        {
            if (IsDescendantOfInteractiveControl(args.OriginalSource as DependencyObject))
            {
                return;
            }
            if (_isVaultMultiSelect)
            {
                if (_selectedVaultClipIds.Contains(clip.Id)) _selectedVaultClipIds.Remove(clip.Id);
                else _selectedVaultClipIds.Add(clip.Id);
                ApplyVaultFilter();
            }
            else
            {
                OpenVaultClipInCurrentTab(clip);
            }
        };
        return cardBorder;
    }

    private async Task ShowFolderEditorDialogAsync(PrismFolder? editingFolder, string? parentId)
    {
        if (XamlRoot == null)
        {
            return;
        }

        string selectedColor = editingFolder?.ColorHex ?? PrismFolder.DefaultColorHex;
        var nameBox = new TextBox
        {
            Text = editingFolder?.Name ?? PrismFolder.DefaultName,
            PlaceholderText = PrismFolder.DefaultName
        };

        var palettePanel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        foreach (string hex in PrismFolder.PaletteHexes)
        {
            Color swatchColor = ParseWinUIColorHex(hex);
            var btn = new Button
            {
                Width = 24,
                Height = 24,
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(0),
                Background = new SolidColorBrush(swatchColor),
                BorderBrush = new SolidColorBrush(string.Equals(selectedColor, hex, StringComparison.OrdinalIgnoreCase) ? Colors.White : Colors.Transparent),
                BorderThickness = new Thickness(2),
                Tag = hex
            };
            btn.Click += (_, _) =>
            {
                selectedColor = hex;
                foreach (var child in palettePanel.Children.OfType<Button>())
                {
                    bool active = string.Equals(child.Tag as string, hex, StringComparison.OrdinalIgnoreCase);
                    child.BorderBrush = new SolidColorBrush(active ? Colors.White : Colors.Transparent);
                }
            };
            palettePanel.Children.Add(btn);
        }

        var content = new StackPanel { Spacing = 12 };
        content.Children.Add(nameBox);
        content.Children.Add(palettePanel);

        var dialog = new ContentDialog
        {
            Title = editingFolder == null ? "New Vault Folder" : "Edit Vault Folder",
            Content = content,
            PrimaryButtonText = editingFolder == null ? "Create" : "Save",
            CloseButtonText = "Cancel",
            XamlRoot = XamlRoot
        };

        var result = await dialog.ShowAsync();
        if (result == ContentDialogResult.Primary)
        {
            if (editingFolder != null)
            {
                await _prismService.UpdateFolderAsync(editingFolder.Id, name: nameBox.Text, colorHex: selectedColor);
            }
            else
            {
                var created = await _prismService.CreateFolderAsync(name: nameBox.Text, parentId: parentId, colorHex: selectedColor);
                _vaultScope = created.Id;
                ApplyVaultFilter();
            }
        }
    }

    private async Task ConfirmDeleteFolderAsync(PrismFolder folder)
    {
        if (XamlRoot == null)
        {
            return;
        }

        int nestedClips = _prismService.GetClipCount(folder.Id, includeSubfolders: true);
        var subtree = _prismService.GetDescendantFolderIds(folder.Id);
        bool hasContents = nestedClips > 0 || subtree.Count > 1;

        var dialog = new ContentDialog
        {
            Title = $"Delete Folder \"{folder.Name}\"?",
            Content = hasContents
                ? $"Choose whether to keep the {nestedClips} clip(s) inside (moving them up to the parent level) or move the folder and its contents to Vault Trash."
                : "This moves the empty folder to Vault Trash.",
            PrimaryButtonText = "Keep Clips",
            SecondaryButtonText = hasContents ? $"Delete Folder & {nestedClips} Clip(s)" : string.Empty,
            CloseButtonText = "Cancel",
            XamlRoot = XamlRoot
        };

        var result = await dialog.ShowAsync();
        if (result == ContentDialogResult.Primary)
        {
            if (string.Equals(_vaultScope, folder.Id, StringComparison.OrdinalIgnoreCase))
            {
                _vaultScope = folder.ParentId ?? "all";
            }
            await _prismService.DeleteFolderAsync(folder.Id, deleteContents: false);
            ApplyVaultFilter();
            ShowToast("Deleted folder (clips kept)");
        }
        else if (result == ContentDialogResult.Secondary && hasContents)
        {
            if (subtree.Contains(_vaultScope))
            {
                _vaultScope = folder.ParentId ?? "all";
            }
            await _prismService.DeleteFolderAsync(folder.Id, deleteContents: true);
            ApplyVaultFilter();
            ShowToast($"Moved folder & {nestedClips} clip(s) to Vault Trash");
        }
    }

    private static Color ParseWinUIColorHex(string hex)
    {
        try
        {
            string clean = (hex ?? string.Empty).Trim().TrimStart('#');
            if (clean.Length == 6)
            {
                byte r = Convert.ToByte(clean.Substring(0, 2), 16);
                byte g = Convert.ToByte(clean.Substring(2, 2), 16);
                byte b = Convert.ToByte(clean.Substring(4, 2), 16);
                return Color.FromArgb(255, r, g, b);
            }
        }
        catch { }
        return Color.FromArgb(255, 10, 132, 255);
    }

    private void VaultClipOpen_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string url && !string.IsNullOrWhiteSpace(url))
        {
            NavigateActiveTabToUrl(url);
        }
    }

    private async void VaultClipSendTagdos_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string clipId)
        {
            var clip = _prismService.Clips.FirstOrDefault(c => c.Id == clipId);
            if (clip != null)
            {
                await _prismService.SendClipToTagdosAsync(clip);
                ShowToast("Mirrored Clip to TagDoS (#prism)");
            }
        }
    }

    private async void VaultClipReadLater_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string clipId)
        {
            var clip = _prismService.Clips.FirstOrDefault(c => c.Id == clipId);
            if (clip != null)
            {
                await _prismService.SaveClipToReadLaterAsync(clip);
                ShowToast("Saved to News Read Later");
            }
        }
    }

    private async void VaultClipDelete_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string clipId)
        {
            await _prismService.DeleteClipAsync(clipId);
            ShowToast("Moved to Vault Trash");
        }
    }

    // ── Local History, Recently Closed Tabs & Vault Trash Dialogs ───────────

    private void ReopenClosedTab_AcceleratorInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        ReopenClosedTab_Click(this, new RoutedEventArgs());
    }

    private void OpenHistory_AcceleratorInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        OpenHistory_Click(this, new RoutedEventArgs());
    }

    private void ReopenClosedTab_Click(object sender, RoutedEventArgs e)
    {
        var reopened = _prismService.ReopenLastClosedTab();
        if (reopened != null)
        {
            ShowToast($"Reopened {reopened.Title}");
        }
        else
        {
            ShowToast("No recently closed tabs");
        }
    }

    private async void OpenHistory_Click(object sender, RoutedEventArgs e)
    {
        await OpenHistoryDialogAsync();
    }

    private async void VaultTrash_Click(object sender, RoutedEventArgs e)
    {
        await OpenTrashDialogAsync();
    }

    private async Task OpenHistoryDialogAsync()
    {
        if (XamlRoot == null) return;

        var searchBox = new TextBox { PlaceholderText = "Filter history by title or URL..." };
        var closedPanel = new StackPanel { Spacing = 6 };
        var entriesPanel = new StackPanel { Spacing = 6 };

        ContentDialog? dialog = null;

        void RebuildLists()
        {
            closedPanel.Children.Clear();
            var closed = _prismService.RecentlyClosedTabs;
            if (closed.Count > 0)
            {
                var closedHeader = new Grid();
                closedHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                closedHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var closedTitle = new TextBlock
                {
                    Text = "Recently Closed Tabs",
                    FontSize = 11.5,
                    FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                    Foreground = new SolidColorBrush(Color.FromArgb(255, 0, 229, 255)),
                    VerticalAlignment = VerticalAlignment.Center
                };
                var clearClosedBtn = new Button
                {
                    Content = "Clear",
                    FontSize = 11,
                    Padding = new Thickness(8, 2, 8, 2),
                    CornerRadius = new CornerRadius(10),
                    Foreground = new SolidColorBrush(Color.FromArgb(255, 239, 68, 68))
                };
                clearClosedBtn.Click += (_, _) =>
                {
                    _prismService.ClearRecentlyClosedTabs();
                    RebuildLists();
                    ShowToast("Cleared Recently Closed Tabs");
                };
                Grid.SetColumn(closedTitle, 0);
                Grid.SetColumn(clearClosedBtn, 1);
                closedHeader.Children.Add(closedTitle);
                closedHeader.Children.Add(clearClosedBtn);
                closedPanel.Children.Add(closedHeader);
                var closedRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
                foreach (var c in closed.Take(6))
                {
                    var chipBtn = new Button
                    {
                        Content = string.IsNullOrWhiteSpace(c.Title) ? c.Domain : c.Title,
                        CornerRadius = new CornerRadius(12),
                        Padding = new Thickness(10, 4, 10, 4),
                        FontSize = 11.5
                    };
                    chipBtn.Click += (_, _) =>
                    {
                        _prismService.ReopenClosedTab(c.Id);
                        dialog?.Hide();
                    };
                    closedRow.Children.Add(chipBtn);
                }
                closedPanel.Children.Add(new ScrollViewer
                {
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                    Content = closedRow
                });
            }

            entriesPanel.Children.Clear();
            string q = (searchBox.Text ?? string.Empty).Trim().ToLowerInvariant();
            var items = _prismService.HistoryEntries
                .Where(h => string.IsNullOrEmpty(q)
                    || h.Title.ToLowerInvariant().Contains(q)
                    || h.Url.ToLowerInvariant().Contains(q)
                    || h.Domain.ToLowerInvariant().Contains(q))
                .ToList();

            if (items.Count == 0)
            {
                entriesPanel.Children.Add(new TextBlock
                {
                    Text = "No local browsing history entries.",
                    FontSize = 12,
                    Foreground = new SolidColorBrush(Color.FromArgb(255, 148, 163, 184)),
                    Margin = new Thickness(0, 12, 0, 12)
                });
                return;
            }

            foreach (var h in items)
            {
                var row = new Border
                {
                    CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(10, 8, 10, 8),
                    Background = new SolidColorBrush(Color.FromArgb(18, 255, 255, 255))
                };
                var grid = new Grid { ColumnSpacing = 8 };
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var meta = new StackPanel { Spacing = 2 };
                meta.Children.Add(new TextBlock
                {
                    Text = string.IsNullOrWhiteSpace(h.Title) ? h.Domain : h.Title,
                    FontSize = 12.5,
                    FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    MaxLines = 1
                });
                meta.Children.Add(new TextBlock
                {
                    Text = $"{h.Domain} · {h.VisitCount}x · {h.LastVisitedAt.ToLocalTime():g}",
                    FontSize = 11,
                    Foreground = new SolidColorBrush(Color.FromArgb(255, 148, 163, 184)),
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                Grid.SetColumn(meta, 0);
                grid.Children.Add(meta);

                var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
                var openBtn = new Button { Content = "Open", FontSize = 11, Padding = new Thickness(8, 3, 8, 3) };
                openBtn.Click += (_, _) =>
                {
                    NavigateActiveTabToUrl(h.Url);
                    dialog?.Hide();
                };
                var saveBtn = new Button { Content = "Save", FontSize = 11, Padding = new Thickness(8, 3, 8, 3) };
                saveBtn.Click += async (_, _) =>
                {
                    await _prismService.SaveLinkClipAsync(h.Url, h.Title);
                    ShowToast("Saved to Prism Vault");
                };
                var delBtn = new Button { Content = "Delete", FontSize = 11, Padding = new Thickness(8, 3, 8, 3) };
                delBtn.Click += async (_, _) =>
                {
                    await _prismService.DeleteHistoryEntryAsync(h.Id);
                    RebuildLists();
                };
                actions.Children.Add(openBtn);
                actions.Children.Add(saveBtn);
                actions.Children.Add(delBtn);
                Grid.SetColumn(actions, 1);
                grid.Children.Add(actions);

                row.Child = grid;
                entriesPanel.Children.Add(row);
            }
        }

        searchBox.TextChanged += (_, _) => RebuildLists();

        var clearBar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        var clearHourBtn = new Button { Content = "Clear Last Hour", FontSize = 11 };
        clearHourBtn.Click += async (_, _) => { await _prismService.ClearHistoryAsync(PrismHistoryClearRange.LastHour); RebuildLists(); };
        var clearTodayBtn = new Button { Content = "Clear Today", FontSize = 11 };
        clearTodayBtn.Click += async (_, _) => { await _prismService.ClearHistoryAsync(PrismHistoryClearRange.Today); RebuildLists(); };
        var clearAllBtn = new Button { Content = "Clear All Time", FontSize = 11 };
        clearAllBtn.Click += async (_, _) => { await _prismService.ClearHistoryAsync(PrismHistoryClearRange.AllTime); RebuildLists(); };
        clearBar.Children.Add(clearHourBtn);
        clearBar.Children.Add(clearTodayBtn);
        clearBar.Children.Add(clearAllBtn);

        RebuildLists();

        var rootPanel = new StackPanel { Spacing = 10, Width = 540 };
        rootPanel.Children.Add(new TextBlock
        {
            Text = "Local-only per device · Private tabs & OAuth redirects excluded · 90-day retention",
            FontSize = 11,
            Foreground = new SolidColorBrush(Color.FromArgb(255, 148, 163, 184))
        });
        rootPanel.Children.Add(searchBox);
        rootPanel.Children.Add(clearBar);
        rootPanel.Children.Add(closedPanel);
        rootPanel.Children.Add(new ScrollViewer { MaxHeight = 360, Content = entriesPanel });

        bool isLcarsHist = Daily_WinUI.Services.SkinManager.IsLcars;
        var lpHist = Daily_WinUI.Services.SkinManager.CurrentPalette;
        dialog = new ContentDialog
        {
            Title = isLcarsHist ? "ARCHIVE // BROWSING LOG" : "Browsing History & Closed Tabs",
            Content = rootPanel,
            CloseButtonText = isLcarsHist ? "CLOSE" : "Close",
            XamlRoot = XamlRoot
        };
        if (isLcarsHist)
        {
            dialog.Background = new SolidColorBrush(lpHist.Canvas);
            dialog.BorderBrush = new SolidColorBrush(lpHist.Primary);
            dialog.BorderThickness = new Thickness(2);
            dialog.RequestedTheme = ElementTheme.Dark;
        }

        await dialog.ShowAsync();
    }

    private async Task OpenTrashDialogAsync()
    {
        if (XamlRoot == null) return;

        string filter = "all";
        bool multiSelect = false;
        var selectedClipIds = new HashSet<string>();
        var selectedFolderIds = new HashSet<string>();
        var selectedPinIds = new HashSet<string>();

        var statusText = new TextBlock
        {
            Text = "Loading soft-deleted Vault items...",
            FontSize = 11,
            Foreground = new SolidColorBrush(Color.FromArgb(255, 148, 163, 184))
        };
        var filterRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        var listPanel = new StackPanel { Spacing = 6 };
        var bulkRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Visibility = Visibility.Collapsed };

        ContentDialog? dialog = null;

        void RebuildTrashUi()
        {
            filterRow.Children.Clear();
            var clips = _prismService.TrashedClips;
            var folders = _prismService.TrashedFolders;
            var pins = _prismService.TrashedPinnedSites;
            int total = clips.Count + folders.Count + pins.Count;

            void AddFilterBtn(string key, string label)
            {
                bool active = filter == key;
                var b = new Button
                {
                    Content = label,
                    FontSize = 11,
                    Padding = new Thickness(10, 4, 10, 4),
                    CornerRadius = new CornerRadius(11),
                    Background = new SolidColorBrush(active ? Color.FromArgb(255, 0, 229, 255) : Color.FromArgb(25, 255, 255, 255)),
                    Foreground = new SolidColorBrush(active ? Colors.Black : Colors.White)
                };
                b.Click += (_, _) => { filter = key; RebuildTrashUi(); };
                filterRow.Children.Add(b);
            }

            AddFilterBtn("all", $"All ({total})");
            AddFilterBtn("clips", $"Clips ({clips.Count})");
            AddFilterBtn("folders", $"Folders ({folders.Count})");
            AddFilterBtn("pins", $"Pins ({pins.Count})");

            var selectBtn = new Button
            {
                Content = multiSelect ? "Done" : "Select",
                FontSize = 11,
                Padding = new Thickness(10, 4, 10, 4),
                CornerRadius = new CornerRadius(11)
            };
            selectBtn.Click += (_, _) =>
            {
                multiSelect = !multiSelect;
                if (!multiSelect)
                {
                    selectedClipIds.Clear();
                    selectedFolderIds.Clear();
                    selectedPinIds.Clear();
                }
                RebuildTrashUi();
            };
            filterRow.Children.Add(selectBtn);

            if (total > 0)
            {
                var emptyBtn = new Button
                {
                    Content = "Empty Trash",
                    FontSize = 11,
                    Padding = new Thickness(10, 4, 10, 4),
                    CornerRadius = new CornerRadius(11),
                    Foreground = new SolidColorBrush(Color.FromArgb(255, 239, 68, 68))
                };
                emptyBtn.Click += async (_, _) =>
                {
                    dialog?.Hide();
                    var confirm = new ContentDialog
                    {
                        Title = "Empty Vault Trash permanently?",
                        Content = $"This will permanently erase {total} soft-deleted item(s) and their cloud/local images. This cannot be undone.",
                        PrimaryButtonText = "Empty Permanently",
                        CloseButtonText = "Cancel",
                        XamlRoot = XamlRoot
                    };
                    if (await confirm.ShowAsync() == ContentDialogResult.Primary)
                    {
                        var res = await _prismService.EmptyTrashAsync();
                        ShowToast($"Permanently purged {res.DeletedClips + res.DeletedFolders + res.DeletedPins} item(s)");
                    }
                };
                filterRow.Children.Add(emptyBtn);
            }

            bulkRow.Children.Clear();
            int selCount = selectedClipIds.Count + selectedFolderIds.Count + selectedPinIds.Count;
            bulkRow.Visibility = multiSelect && selCount > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (bulkRow.Visibility == Visibility.Visible)
            {
                var restoreSelBtn = new Button
                {
                    Content = $"Restore ({selCount})",
                    FontSize = 11,
                    Background = new SolidColorBrush(Color.FromArgb(255, 0, 229, 255)),
                    Foreground = new SolidColorBrush(Colors.Black)
                };
                restoreSelBtn.Click += async (_, _) =>
                {
                    foreach (var id in selectedClipIds.ToList()) await _prismService.RestoreClipAsync(id);
                    foreach (var id in selectedFolderIds.ToList()) await _prismService.RestoreFolderAsync(id);
                    foreach (var id in selectedPinIds.ToList()) await _prismService.RestorePinnedSiteAsync(id);
                    selectedClipIds.Clear(); selectedFolderIds.Clear(); selectedPinIds.Clear();
                    RebuildTrashUi();
                };
                var purgeSelBtn = new Button
                {
                    Content = $"Delete Forever ({selCount})",
                    FontSize = 11,
                    Foreground = new SolidColorBrush(Color.FromArgb(255, 239, 68, 68))
                };
                purgeSelBtn.Click += async (_, _) =>
                {
                    await _prismService.PermanentlyDeleteTrashItemsAsync(selectedClipIds, selectedFolderIds, selectedPinIds);
                    selectedClipIds.Clear(); selectedFolderIds.Clear(); selectedPinIds.Clear();
                    RebuildTrashUi();
                };
                bulkRow.Children.Add(restoreSelBtn);
                bulkRow.Children.Add(purgeSelBtn);
            }

            statusText.Text = _prismService.IsLoadingTrash
                ? "Checking synced Trash items from Supabase..."
                : "Deleted items remain recoverable for 30 days, then are purged automatically.";

            listPanel.Children.Clear();
            void AddRow(string kind, string id, string title, string subtitle, DateTime updatedUtc, Action onRestore, Action onPurge)
            {
                int daysLeft = PrismTrashRetention.DaysRemaining(updatedUtc);
                var row = new Border
                {
                    CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(10, 8, 10, 8),
                    Background = new SolidColorBrush(Color.FromArgb(18, 255, 255, 255))
                };
                var grid = new Grid { ColumnSpacing = 8 };
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                if (multiSelect)
                {
                    var targetSet = kind == "clip" ? selectedClipIds : (kind == "folder" ? selectedFolderIds : selectedPinIds);
                    var cb = new CheckBox { IsChecked = targetSet.Contains(id), MinWidth = 28 };
                    cb.Checked += (_, _) => { targetSet.Add(id); RebuildTrashUi(); };
                    cb.Unchecked += (_, _) => { targetSet.Remove(id); RebuildTrashUi(); };
                    Grid.SetColumn(cb, 0);
                    grid.Children.Add(cb);
                }

                var meta = new StackPanel { Spacing = 2 };
                meta.Children.Add(new TextBlock
                {
                    Text = title,
                    FontSize = 12.5,
                    FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                meta.Children.Add(new TextBlock
                {
                    Text = $"{subtitle} · {daysLeft}d left",
                    FontSize = 11,
                    Foreground = new SolidColorBrush(daysLeft <= 5 ? Color.FromArgb(255, 245, 158, 11) : Color.FromArgb(255, 148, 163, 184)),
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                Grid.SetColumn(meta, 1);
                grid.Children.Add(meta);

                var act = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
                var restoreBtn = new Button { Content = "Restore", FontSize = 11, Padding = new Thickness(8, 3, 8, 3) };
                restoreBtn.Click += (_, _) => onRestore();
                var purgeBtn = new Button
                {
                    Content = "Delete",
                    FontSize = 11,
                    Padding = new Thickness(8, 3, 8, 3),
                    Foreground = new SolidColorBrush(Color.FromArgb(255, 239, 68, 68))
                };
                purgeBtn.Click += (_, _) => onPurge();
                act.Children.Add(restoreBtn);
                act.Children.Add(purgeBtn);
                Grid.SetColumn(act, 2);
                grid.Children.Add(act);

                row.Child = grid;
                listPanel.Children.Add(row);
            }

            if (filter is "all" or "clips")
            {
                foreach (var c in clips)
                {
                    AddRow("clip", c.Id, string.IsNullOrWhiteSpace(c.Title) ? c.Domain : c.Title, $"Clip · {c.Domain}", c.UpdatedAtUtc,
                        async () => { await _prismService.RestoreClipAsync(c.Id); RebuildTrashUi(); },
                        async () => { await _prismService.PermanentlyDeleteTrashItemsAsync(clipIds: new[] { c.Id }); RebuildTrashUi(); });
                }
            }
            if (filter is "all" or "folders")
            {
                foreach (var f in folders)
                {
                    AddRow("folder", f.Id, f.Name, "Folder", f.UpdatedAtUtc,
                        async () => { await _prismService.RestoreFolderAsync(f.Id); RebuildTrashUi(); },
                        async () => { await _prismService.PermanentlyDeleteTrashItemsAsync(folderIds: new[] { f.Id }); RebuildTrashUi(); });
                }
            }
            if (filter is "all" or "pins")
            {
                foreach (var p in pins)
                {
                    AddRow("pin", p.Id, p.Title, $"Pinned · {p.Domain}", p.UpdatedAtUtc,
                        async () => { await _prismService.RestorePinnedSiteAsync(p.Id); RebuildTrashUi(); },
                        async () => { await _prismService.PermanentlyDeleteTrashItemsAsync(pinIds: new[] { p.Id }); RebuildTrashUi(); });
                }
            }

            if (listPanel.Children.Count == 0)
            {
                listPanel.Children.Add(new TextBlock
                {
                    Text = "Trash is empty.",
                    FontSize = 12,
                    Foreground = new SolidColorBrush(Color.FromArgb(255, 148, 163, 184)),
                    Margin = new Thickness(0, 12, 0, 12)
                });
            }
        }

        RebuildTrashUi();

        _ = Task.Run(async () =>
        {
            await _prismService.LoadRemoteTrashAsync().ConfigureAwait(false);
            DispatcherQueue.TryEnqueue(RebuildTrashUi);
        });

        var rootPanel = new StackPanel { Spacing = 10, Width = 540 };
        rootPanel.Children.Add(statusText);
        rootPanel.Children.Add(filterRow);
        rootPanel.Children.Add(bulkRow);
        rootPanel.Children.Add(new ScrollViewer { MaxHeight = 360, Content = listPanel });

        bool isLcarsTrash = Daily_WinUI.Services.SkinManager.IsLcars;
        var lpTrash = Daily_WinUI.Services.SkinManager.CurrentPalette;
        dialog = new ContentDialog
        {
            Title = isLcarsTrash ? "VAULT // TRASH" : "Vault Trash",
            Content = rootPanel,
            CloseButtonText = isLcarsTrash ? "CLOSE" : "Close",
            XamlRoot = XamlRoot
        };
        if (isLcarsTrash)
        {
            dialog.Background = new SolidColorBrush(lpTrash.Canvas);
            dialog.BorderBrush = new SolidColorBrush(lpTrash.Primary);
            dialog.BorderThickness = new Thickness(2);
            dialog.RequestedTheme = ElementTheme.Dark;
        }

        await dialog.ShowAsync();
    }

    private async Task OpenEphemeralImageInspectorDialogAsync(
        string? imageUrl,
        string title,
        CoreWebView2? captureCore = null,
        string? localFilePath = null)
    {
        if (XamlRoot == null) return;

        byte[]? originalBytes = null;
        if (!string.IsNullOrWhiteSpace(localFilePath) && File.Exists(localFilePath))
        {
            originalBytes = await File.ReadAllBytesAsync(localFilePath);
        }

        if ((originalBytes == null || originalBytes.Length == 0) && !string.IsNullOrWhiteSpace(imageUrl) && captureCore != null)
        {
            string reqId = Guid.NewGuid().ToString("N");
            var tcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            _pendingImageCaptures[reqId] = tcs;
            string js = $"window.__prismCaptureImageDataUrl && window.__prismCaptureImageDataUrl({JsonConvert.SerializeObject(reqId)}, {JsonConvert.SerializeObject(imageUrl)});";
            await captureCore.ExecuteScriptAsync(js);
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            using var _ = cts.Token.Register(() => tcs.TrySetResult(string.Empty));
            string dataUrl = await tcs.Task;
            _pendingImageCaptures.TryRemove(reqId, out var _removed);
            if (dataUrl.StartsWith("data:image", StringComparison.OrdinalIgnoreCase))
            {
                originalBytes = DecodeDataUrlBytes(dataUrl);
            }
        }

        if ((originalBytes == null || originalBytes.Length == 0) && !string.IsNullOrWhiteSpace(imageUrl))
        {
            try
            {
                originalBytes = await _imageInspectorHttpClient.GetByteArrayAsync(imageUrl);
            }
            catch { }
        }

        if (originalBytes == null || originalBytes.Length == 0)
        {
            ShowToast("Unable to load image for inspector");
            return;
        }

        if (App.Current?.MainWindow is MainWindow mw)
        {
            mw.OpenDetailWindow(typeof(PrismImageEditorPage), new PrismSinglePhotoEditRequest
            {
                Title = string.IsNullOrWhiteSpace(title) ? "Image Editor" : title,
                Bytes = originalBytes,
                LocalPath = localFilePath,
                RemoteUrl = imageUrl
            });
            return;
        }

        byte[] workingBytes = originalBytes;
        double zoomFactor = 1.0;
        bool isCropMode = false;
        Point? cropStart = null;
        Point? cropEnd = null;
        uint pixelWidth = 1;
        uint pixelHeight = 1;

        var previewImage = new Image { Stretch = Stretch.Uniform };
        var zoomText = new TextBlock
        {
            Text = "100%",
            FontSize = 11.5,
            FontWeight = Microsoft.UI.Text.FontWeights.Bold,
            Foreground = new SolidColorBrush(Color.FromArgb(255, 0, 229, 255)),
            VerticalAlignment = VerticalAlignment.Center
        };
        var cropRect = new Microsoft.UI.Xaml.Shapes.Rectangle
        {
            Stroke = new SolidColorBrush(Color.FromArgb(255, 16, 185, 129)),
            StrokeThickness = 2,
            Fill = new SolidColorBrush(Color.FromArgb(52, 16, 185, 129)),
            Visibility = Visibility.Collapsed
        };
        var cropCanvas = new Canvas { Background = new SolidColorBrush(Colors.Transparent), Visibility = Visibility.Collapsed };
        cropCanvas.Children.Add(cropRect);

        var stageGrid = new Grid
        {
            Width = 520,
            Height = 360,
            Background = new SolidColorBrush(Color.FromArgb(160, 0, 0, 0)),
            CornerRadius = new CornerRadius(12)
        };
        stageGrid.Children.Add(previewImage);
        stageGrid.Children.Add(cropCanvas);

        var scroller = new ScrollViewer
        {
            MaxHeight = 380,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            ZoomMode = ZoomMode.Enabled,
            MinZoomFactor = 0.5f,
            MaxZoomFactor = 6.0f,
            Content = stageGrid
        };

        async Task LoadPreviewFromBytesAsync(byte[] bytes)
        {
            using var ms = new InMemoryRandomAccessStream();
            await ms.WriteAsync(bytes.AsBuffer());
            ms.Seek(0);
            var decoder = await BitmapDecoder.CreateAsync(ms);
            pixelWidth = Math.Max(1, decoder.PixelWidth);
            pixelHeight = Math.Max(1, decoder.PixelHeight);
            ms.Seek(0);
            var bmp = new BitmapImage();
            await bmp.SetSourceAsync(ms);
            previewImage.Source = bmp;
        }

        async Task<byte[]> TransformWorkingBytesAsync(BitmapRotation rotation, BitmapBounds? cropBounds, BitmapFlip flip = BitmapFlip.None)
        {
            using var input = new InMemoryRandomAccessStream();
            await input.WriteAsync(workingBytes.AsBuffer());
            input.Seek(0);
            var decoder = await BitmapDecoder.CreateAsync(input);

            using var output = new InMemoryRandomAccessStream();
            var encoder = await BitmapEncoder.CreateForTranscodingAsync(output, decoder);
            if (rotation != BitmapRotation.None)
            {
                encoder.BitmapTransform.Rotation = rotation;
            }
            if (flip != BitmapFlip.None)
            {
                encoder.BitmapTransform.Flip = flip;
            }
            if (cropBounds.HasValue)
            {
                encoder.BitmapTransform.Bounds = cropBounds.Value;
            }
            await encoder.FlushAsync();
            output.Seek(0);
            byte[] outBytes = new byte[output.Size];
            using var reader = new DataReader(output.GetInputStreamAt(0));
            await reader.LoadAsync((uint)output.Size);
            reader.ReadBytes(outBytes);
            return outBytes;
        }

        await LoadPreviewFromBytesAsync(workingBytes);

        cropCanvas.PointerPressed += (_, args) =>
        {
            if (!isCropMode) return;
            cropStart = args.GetCurrentPoint(cropCanvas).Position;
            cropEnd = cropStart;
            Canvas.SetLeft(cropRect, cropStart.Value.X);
            Canvas.SetTop(cropRect, cropStart.Value.Y);
            cropRect.Width = 0;
            cropRect.Height = 0;
            cropRect.Visibility = Visibility.Visible;
        };
        cropCanvas.PointerMoved += (_, args) =>
        {
            if (!isCropMode || cropStart == null) return;
            cropEnd = args.GetCurrentPoint(cropCanvas).Position;
            double x = Math.Max(0, Math.Min(cropStart.Value.X, cropEnd.Value.X));
            double y = Math.Max(0, Math.Min(cropStart.Value.Y, cropEnd.Value.Y));
            double w = Math.Min(cropCanvas.ActualWidth - x, Math.Abs(cropEnd.Value.X - cropStart.Value.X));
            double h = Math.Min(cropCanvas.ActualHeight - y, Math.Abs(cropEnd.Value.Y - cropStart.Value.Y));
            Canvas.SetLeft(cropRect, x);
            Canvas.SetTop(cropRect, y);
            cropRect.Width = Math.Max(0, w);
            cropRect.Height = Math.Max(0, h);
        };

        var applyCropBtn = new Button { Content = "Apply Crop", Visibility = Visibility.Collapsed, CornerRadius = new CornerRadius(12), Background = new SolidColorBrush(Color.FromArgb(255, 16, 185, 129)), Foreground = new SolidColorBrush(Colors.Black) };
        var toggleCropBtn = new Button { Content = "Crop", CornerRadius = new CornerRadius(12) };

        void UpdateZoomView(double target)
        {
            zoomFactor = Math.Clamp(target, 0.5, 6.0);
            scroller.ChangeView(null, null, (float)zoomFactor);
            zoomText.Text = $"{Math.Round(zoomFactor * 100)}%";
        }

        toggleCropBtn.Click += (_, _) =>
        {
            isCropMode = !isCropMode;
            cropCanvas.Visibility = isCropMode ? Visibility.Visible : Visibility.Collapsed;
            applyCropBtn.Visibility = isCropMode ? Visibility.Visible : Visibility.Collapsed;
            toggleCropBtn.Content = isCropMode ? "Cancel Crop" : "Crop";
            cropRect.Visibility = Visibility.Collapsed;
            cropStart = null;
            cropEnd = null;
            if (isCropMode) UpdateZoomView(1.0);
        };

        applyCropBtn.Click += async (_, _) =>
        {
            if (cropStart == null || cropEnd == null || cropCanvas.ActualWidth <= 1 || cropCanvas.ActualHeight <= 1) return;
            double xNorm = Math.Clamp(Math.Min(cropStart.Value.X, cropEnd.Value.X) / cropCanvas.ActualWidth, 0, 1);
            double yNorm = Math.Clamp(Math.Min(cropStart.Value.Y, cropEnd.Value.Y) / cropCanvas.ActualHeight, 0, 1);
            double wNorm = Math.Clamp(Math.Abs(cropEnd.Value.X - cropStart.Value.X) / cropCanvas.ActualWidth, 0, 1 - xNorm);
            double hNorm = Math.Clamp(Math.Abs(cropEnd.Value.Y - cropStart.Value.Y) / cropCanvas.ActualHeight, 0, 1 - yNorm);
            if (wNorm < 0.04 || hNorm < 0.04) return;

            uint bx = (uint)Math.Floor(xNorm * pixelWidth);
            uint by = (uint)Math.Floor(yNorm * pixelHeight);
            uint bw = Math.Max(1, (uint)Math.Round(wNorm * pixelWidth));
            uint bh = Math.Max(1, (uint)Math.Round(hNorm * pixelHeight));
            workingBytes = await TransformWorkingBytesAsync(BitmapRotation.None, new BitmapBounds { X = bx, Y = by, Width = bw, Height = bh });
            await LoadPreviewFromBytesAsync(workingBytes);
            isCropMode = false;
            cropCanvas.Visibility = Visibility.Collapsed;
            applyCropBtn.Visibility = Visibility.Collapsed;
            cropRect.Visibility = Visibility.Collapsed;
            toggleCropBtn.Content = "Crop";
        };

        var zoomOutBtn = new Button { Content = "-", CornerRadius = new CornerRadius(12) };
        zoomOutBtn.Click += (_, _) => UpdateZoomView(zoomFactor - 0.25);
        var zoomResetBtn = new Button { Content = "100%", CornerRadius = new CornerRadius(12) };
        zoomResetBtn.Click += (_, _) => UpdateZoomView(1.0);
        var zoomInBtn = new Button { Content = "+", CornerRadius = new CornerRadius(12) };
        zoomInBtn.Click += (_, _) => UpdateZoomView(zoomFactor + 0.25);
        var rotLeftBtn = new Button { Content = "↺ -90°", CornerRadius = new CornerRadius(12) };
        rotLeftBtn.Click += async (_, _) =>
        {
            workingBytes = await TransformWorkingBytesAsync(BitmapRotation.Clockwise270Degrees, null);
            await LoadPreviewFromBytesAsync(workingBytes);
            UpdateZoomView(1.0);
        };
        var rotRightBtn = new Button { Content = "↻ +90°", CornerRadius = new CornerRadius(12) };
        rotRightBtn.Click += async (_, _) =>
        {
            workingBytes = await TransformWorkingBytesAsync(BitmapRotation.Clockwise90Degrees, null);
            await LoadPreviewFromBytesAsync(workingBytes);
            UpdateZoomView(1.0);
        };
        var flipHBtn = new Button { Content = "⇄ Flip H", CornerRadius = new CornerRadius(12) };
        flipHBtn.Click += async (_, _) =>
        {
            workingBytes = await TransformWorkingBytesAsync(BitmapRotation.None, null, BitmapFlip.Horizontal);
            await LoadPreviewFromBytesAsync(workingBytes);
            UpdateZoomView(1.0);
        };
        var flipVBtn = new Button { Content = "⇅ Flip V", CornerRadius = new CornerRadius(12) };
        flipVBtn.Click += async (_, _) =>
        {
            workingBytes = await TransformWorkingBytesAsync(BitmapRotation.None, null, BitmapFlip.Vertical);
            await LoadPreviewFromBytesAsync(workingBytes);
            UpdateZoomView(1.0);
        };
        var resetImgBtn = new Button { Content = "Reset", CornerRadius = new CornerRadius(12) };
        resetImgBtn.Click += async (_, _) =>
        {
            workingBytes = originalBytes;
            await LoadPreviewFromBytesAsync(workingBytes);
            UpdateZoomView(1.0);
        };
        var saveLocalBtn = new Button
        {
            Content = "Save Copy",
            CornerRadius = new CornerRadius(12),
            Background = new SolidColorBrush(Color.FromArgb(255, 0, 229, 255)),
            Foreground = new SolidColorBrush(Colors.Black),
            FontWeight = Microsoft.UI.Text.FontWeights.Bold
        };
        saveLocalBtn.Click += async (_, _) =>
        {
            try
            {
                var picker = new Windows.Storage.Pickers.FileSavePicker
                {
                    SuggestedFileName = Regex.Replace(string.IsNullOrWhiteSpace(title) ? "prism_image" : title, @"[^\w\-]+", "_"),
                    SuggestedStartLocation = Windows.Storage.Pickers.PickerLocationId.PicturesLibrary
                };
                picker.FileTypeChoices.Add("PNG Image", new List<string> { ".png" });
                picker.FileTypeChoices.Add("JPEG Image", new List<string> { ".jpg" });
                var hwnd = GetHostWindowHandle();
                if (hwnd != IntPtr.Zero)
                {
                    WinRT.Interop.InitializeWithWindow.Initialize(picker, hwnd);
                }
                var file = await picker.PickSaveFileAsync();
                if (file != null)
                {
                    await Windows.Storage.FileIO.WriteBytesAsync(file, workingBytes);
                    ShowToast($"Saved Copy to {file.Name}");
                }
            }
            catch (Exception ex)
            {
                ShowToast($"Save failed: {ex.Message}");
            }
        };

        var controlsBar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        controlsBar.Children.Add(zoomOutBtn);
        controlsBar.Children.Add(zoomResetBtn);
        controlsBar.Children.Add(zoomInBtn);
        controlsBar.Children.Add(rotLeftBtn);
        controlsBar.Children.Add(rotRightBtn);
        controlsBar.Children.Add(flipHBtn);
        controlsBar.Children.Add(flipVBtn);
        controlsBar.Children.Add(toggleCropBtn);
        controlsBar.Children.Add(applyCropBtn);
        controlsBar.Children.Add(resetImgBtn);
        controlsBar.Children.Add(saveLocalBtn);

        var headerBar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        headerBar.Children.Add(new TextBlock
        {
            Text = "Ephemeral adjustments · does NOT create Vault duplicates",
            FontSize = 11.5,
            Foreground = new SolidColorBrush(Color.FromArgb(255, 148, 163, 184)),
            VerticalAlignment = VerticalAlignment.Center
        });
        headerBar.Children.Add(zoomText);

        var dialogBody = new StackPanel { Spacing = 10 };
        dialogBody.Children.Add(headerBar);
        dialogBody.Children.Add(scroller);
        dialogBody.Children.Add(new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = controlsBar
        });

        var dlg = new ContentDialog
        {
            Title = string.IsNullOrWhiteSpace(title) ? "Image Inspector" : title,
            Content = dialogBody,
            CloseButtonText = "Done",
            XamlRoot = XamlRoot
        };
        await dlg.ShowAsync();
    }
}
