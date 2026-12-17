using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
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
    private string _currentPageTitle = "Start Page";
    private string? _currentOgImageUrl;
    private string? _detectedRssUrl;
    private string? _detectedRssTitle;
    private string _selectedQuoteCandidate = string.Empty;
    private string _vaultFilterType = "all";
    private bool _isStudioPaneOpen = true;
    private bool? _studioFloatOverride;
    private bool _isRetractableVerticalDrawerOpen;
    private bool _isReaderModeActive;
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
        _sleepSweepTimer?.Stop();
        if (NavigationCacheMode != NavigationCacheMode.Required)
        {
            _prismService.DataChanged -= OnPrismServiceDataChanged;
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
                }
            }
            catch { }
        };

        // Native right-click link ("Open in New Tab") + image capture into Prism Vault
        core.ContextMenuRequested += (_, args) =>
        {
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
                        _prismService.OpenNewTab(linkUri, isPrivate: isPrivate);
                    });
                };

                args.MenuItems.Insert(insertIndex++, openNewTabItem);
            }

            if (args.ContextMenuTarget.Kind == CoreWebView2ContextMenuTargetKind.Image &&
                !string.IsNullOrWhiteSpace(args.ContextMenuTarget.SourceUri))
            {
                string imgSrc = args.ContextMenuTarget.SourceUri;
                var saveImgItem = core.Environment.CreateContextMenuItem(
                    "Save Image to Prism Vault",
                    null,
                    CoreWebView2ContextMenuItemKind.Command);

                saveImgItem.CustomItemSelected += async (_, _) =>
                {
                    await _prismService.SaveImageClipAsync(
                        rawImageBytes: null,
                        remoteImageUrl: imgSrc,
                        sourceUrl: _currentUrl,
                        title: _currentPageTitle);
                    ShowToast("Image saved to Prism Vault");
                };

                args.MenuItems.Insert(insertIndex, saveImgItem);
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
                _prismService.OpenNewTab(target, isPrivate: isPrivate);
                await SyncViewportToActiveTabAsync();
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
        foreach (var tab in tabs)
        {
            bool isActive = tab.Id == activeId;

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
                Background = new SolidColorBrush(isActive ? Color.FromArgb(64, 0, 229, 255) : Color.FromArgb(22, 255, 255, 255)),
                BorderBrush = new SolidColorBrush(isActive ? Color.FromArgb(140, 0, 229, 255) : Color.FromArgb(36, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                ContextFlyout = BuildTabContextMenu(tab, isActive)
            };

            tabButton.Click += async (s, _) =>
            {
                if (s is Button b && b.Tag is string tid)
                {
                    _prismService.SelectTab(tid);
                    await SyncViewportToActiveTabAsync();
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
                Grid.SetColumn(moonIcon, 2);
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
                Grid.SetColumn(vCloseBtn, 3);
                vGrid.Children.Add(vCloseBtn);
            }

            var vRowBtn = new Button
            {
                Tag = tab.Id,
                Content = vGrid,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Padding = new Thickness(9, 7, 7, 7),
                CornerRadius = new CornerRadius(10),
                Background = new SolidColorBrush(isActive ? Color.FromArgb(60, 0, 229, 255) : Color.FromArgb(14, 255, 255, 255)),
                BorderBrush = new SolidColorBrush(isActive ? Color.FromArgb(130, 0, 229, 255) : Color.FromArgb(20, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                ContextFlyout = BuildTabContextMenu(tab, isActive)
            };
            vRowBtn.Click += async (s, _) =>
            {
                if (s is Button b && b.Tag is string tid)
                {
                    _prismService.SelectTab(tid);
                    _isRetractableVerticalDrawerOpen = false;
                    ApplyLayoutState();
                    await SyncViewportToActiveTabAsync();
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

    private async Task SyncViewportToActiveTabAsync()
    {
        var tab = _prismService.GetActiveTab();
        if (tab == null)
        {
            return;
        }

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

        if (tab.IsStartPage)
        {
            StartPageContainer.Visibility = Visibility.Visible;
            foreach (var wv in _tabWebViews.Values)
            {
                wv.Visibility = Visibility.Collapsed;
            }
            WebBackButton.IsEnabled = false;
            WebForwardButton.IsEnabled = false;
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

    private void OmniboxTextBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == Windows.System.VirtualKey.Enter)
        {
            e.Handled = true;
            NavigateActiveTabToUrl(OmniboxTextBox.Text);
        }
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

        await _prismService.SaveLinkClipAsync(_currentUrl, _currentPageTitle, _currentOgImageUrl);
        ShowToast("Saved Link to Prism Vault");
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

    // ── Vault Filter & Item Actions ───────────────────────────────────────────

    private void VaultSearchBox_TextChanged(object sender, TextChangedEventArgs e) => ApplyVaultFilter();

    private void VaultFilterChip_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string filterTag)
        {
            _vaultFilterType = filterTag;
            ApplyVaultFilter();
        }
    }

    private void ApplyVaultFilter()
    {
        string query = (VaultSearchBox?.Text ?? string.Empty).Trim();
        var filtered = _prismService.Clips.AsEnumerable();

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

        if (VaultClipsListView != null)
        {
            VaultClipsListView.ItemsSource = filtered.ToList();
        }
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
            ShowToast("Removed from Prism Vault");
        }
    }
}
