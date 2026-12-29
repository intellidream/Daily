using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Daily.Linux.Controls;
using Daily.Linux.Services;
using Daily.Models;
using Microsoft.Extensions.DependencyInjection;

namespace Daily.Linux.Views;

/// <summary>
/// Polished macOS-parity Prism Research Studio:
/// sleek tab strip, full-research focus mode toggle, unified glass omnibox,
/// aurora Speed Dial start page, and refined Vault + Co-Pilot split studio.
/// </summary>
public partial class PrismView : UserControl
{
    private const int MaxTabs = 6;
    private readonly LinuxPrismService _prism;
    private readonly List<PrismTabState> _tabs = [];
    private PrismTabState? _activeTab;
    private NativeWebView? _webView;
    private AppUiSkin _skin = AppUiSkin.LiquidGlass;
    private string _vaultFilter = "all";
    private bool _focusMode;
    private bool _showingCoPilot;
    private bool _loaded;

    public string WebViewStatus { get; private set; } = "Idle (not mounted)";

    public event Action? NavigateBackRequested;
    public event Action<string, string>? SendToTagdosRequested;
    public event Action<string, string>? SendToPoesisRequested;

    public PrismView()
    {
        InitializeComponent();
        _prism = App.Services.GetRequiredService<LinuxPrismService>();
        _prism.VaultChanged += () => Dispatcher.UIThread.Post(() => _ = RefreshVaultAsync());
        _prism.PinnedSitesChanged += () => Dispatcher.UIThread.Post(() => _ = RefreshPinsAsync());

        var first = new PrismTabState { Title = "Start Page", Url = "" };
        _tabs.Add(first);
        _activeTab = first;

        MountIcons();
        UpdatePaneTabButtons();
        ApplySkin(_skin);
    }

    private void MountIcons()
    {
        var white = Brushes.White;
        var cyan = new SolidColorBrush(Color.Parse("#00E5FF"));
        BackBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.ChevronLeft, 14, white, 2.2);
        NewTabBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Plus, 12, white, 2.2);
        FocusToggleBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Maximize, 13, cyan, 1.9);
        NavBackBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.ChevronLeft, 12, white, 2.1);
        NavFwdBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.ChevronRight, 12, white, 2.1);
        NavReloadBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Refresh, 12, white, 1.9);
        SyncVaultBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Sync, 13, cyan, 1.9);
    }

    public async Task EnsureLoadedAsync()
    {
        if (!_loaded)
        {
            _loaded = true;
            await _prism.InitializeAsync();
            if (SpikeLaunchContext.UseWayland && OperatingSystem.IsLinux())
            {
                WaylandHintText.IsVisible = true;
                WaylandHintText.Text = "Note: --wayland requires WPE WebKit. Launch via ./run.sh (X11/XWayland) for preinstalled WebKitGTK.";
            }
        }
        RenderTabs();
        await RefreshPinsAsync();
        await RefreshVaultAsync();
    }

    public async Task OpenUrlAsync(string url, string? title = null)
    {
        await EnsureLoadedAsync();
        if (_activeTab == null || (!_activeTab.IsStartPage && _tabs.Count < MaxTabs))
        {
            var tab = new PrismTabState { Title = string.IsNullOrWhiteSpace(title) ? "Loading..." : title, Url = url };
            _tabs.Add(tab);
            _activeTab = tab;
        }
        else
        {
            _activeTab.Url = url;
            if (!string.IsNullOrWhiteSpace(title)) _activeTab.Title = title;
        }
        NavigateActiveTab(url);
    }

    public void ApplySkin(AppUiSkin skin)
    {
        _skin = skin;
        var isLcars = skin.IsLcars();
        var p = LcarsPalette.ForSkin(skin);
        LcarsHeaderRule.IsVisible = isLcars;
        if (isLcars)
            LcarsHeaderLabel.Foreground = new SolidColorBrush(p.Primary);

        LiquidGlassCardStyle.ApplyTo(OmniboxCard, skin, 16, keepPadding: true);
        LiquidGlassCardStyle.ApplyTo(VaultPaneCard, skin, 18, keepPadding: true);
        LiquidGlassCardStyle.ApplyTo(CoPilotPaneCard, skin, 18, keepPadding: true);
        RenderTabs();
    }

    private void RenderTabs()
    {
        TabsBarPanel.Children.Clear();
        var cyan = Color.Parse("#00E5FF");
        foreach (var tab in _tabs)
        {
            var isAct = tab == _activeTab;
            var label = string.IsNullOrWhiteSpace(tab.Title) ? "New Tab" : tab.Title;
            if (label.Length > 22) label = label[..20] + "…";

            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(new TextBlock
            {
                Text = label,
                VerticalAlignment = VerticalAlignment.Center,
                FontSize = 11.5,
                FontWeight = isAct ? FontWeight.Bold : FontWeight.Medium,
                Foreground = isAct ? Brushes.White : new SolidColorBrush(Color.Parse("#A8B8CC"))
            });
            if (_tabs.Count > 1)
            {
                var closeBtn = new Button
                {
                    Content = VectorIcons.CreateStrokeIcon(VectorIcons.Close, 9.5, new SolidColorBrush(Color.Parse("#9FB3C8")), 2.2),
                    Padding = new Thickness(2),
                    Background = Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    Cursor = new Cursor(StandardCursorType.Hand)
                };
                closeBtn.Click += (_, e) => { e.Handled = true; CloseTab(tab); };
                row.Children.Add(closeBtn);
            }

            var btn = new Button
            {
                Background = isAct ? new SolidColorBrush(cyan) { Opacity = 0.24 } : new SolidColorBrush(Color.Parse("#10FFFFFF")),
                BorderBrush = isAct ? new SolidColorBrush(cyan) : new SolidColorBrush(Color.Parse("#1CFFFFFF")),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(11, 5),
                Cursor = new Cursor(StandardCursorType.Hand),
                Content = row
            };
            btn.Click += (_, _) => SwitchToTab(tab);
            TabsBarPanel.Children.Add(btn);
        }
    }

    private void SwitchToTab(PrismTabState tab)
    {
        _activeTab = tab;
        OmniboxBox.Text = tab.Url;
        RenderTabs();
        if (tab.IsStartPage)
        {
            WebHostBorder.Child = StartPagePanel;
            StatusText.Text = _webView == null ? "Idle (0 MB WebKitGTK RAM)" : "Start Page (WebKitGTK standby)";
        }
        else
        {
            NavigateActiveTab(tab.Url);
        }
    }

    private void CloseTab(PrismTabState tab)
    {
        if (_tabs.Count <= 1) return;
        _tabs.Remove(tab);
        if (_activeTab == tab) SwitchToTab(_tabs[^1]);
        else RenderTabs();
    }

    private void NavigateActiveTab(string rawInput)
    {
        var resolved = PrismSearchEngineHelper.ResolveOmniboxInput(rawInput, PrismSearchEngine.Google);
        if (string.IsNullOrWhiteSpace(resolved) || _activeTab == null) return;

        _activeTab.Url = resolved;
        _activeTab.Domain = PrismSearchEngineHelper.ExtractCleanDomain(resolved);
        if (_activeTab.Title == "Start Page" || string.IsNullOrWhiteSpace(_activeTab.Title))
            _activeTab.Title = _activeTab.Domain;
        OmniboxBox.Text = resolved;
        RenderTabs();

        EnsureWebViewMounted();
        if (_webView != null && Uri.TryCreate(resolved, UriKind.Absolute, out var uri))
        {
            WebHostBorder.Child = _webView;
            _webView.Source = uri;
            StatusText.Text = $"Loading {resolved}...";
        }
    }

    private void EnsureWebViewMounted()
    {
        if (_webView != null) return;
        try
        {
            _webView = new NativeWebView();
            _webView.NavigationCompleted += (_, args) =>
            {
                Dispatcher.UIThread.Post(() =>
                {
                    var curUrl = _webView?.Source?.ToString() ?? _activeTab?.Url ?? "";
                    if (_activeTab != null && !string.IsNullOrWhiteSpace(curUrl))
                    {
                        _activeTab.Url = curUrl;
                        _activeTab.Domain = PrismSearchEngineHelper.ExtractCleanDomain(curUrl);
                        if (!string.IsNullOrWhiteSpace(_activeTab.Domain))
                            _activeTab.Title = _activeTab.Domain;
                        OmniboxBox.Text = curUrl;
                        RenderTabs();
                    }
                    WebViewStatus = args.IsSuccess ? $"Loaded OK ({curUrl})" : $"Navigation error ({curUrl})";
                    StatusText.Text = WebViewStatus;
                });
            };
            WebViewStatus = "Mounted NativeWebView (WebKitGTK)";
        }
        catch (Exception ex)
        {
            _webView = null;
            WebViewStatus = $"Mount FAILED: {ex.GetType().Name}: {ex.Message}";
            StatusText.Text = WebViewStatus;
            WaylandHintText.IsVisible = true;
            WaylandHintText.Text = $"{WebViewStatus}\nTry ./run.sh (X11/XWayland) or install libwebkit2gtk-4.1-0.";
            WebHostBorder.Child = StartPagePanel;
        }
    }

    private async Task RefreshPinsAsync()
    {
        PinnedSitesPanel.Children.Clear();
        var pins = await _prism.GetPinnedSitesAsync();
        string[] palette = ["#00E5FF", "#4A9EFF", "#AF52DE", "#00E676", "#FF9500", "#FF2D55"];
        int i = 0;
        foreach (var pin in pins)
        {
            var col = Color.Parse(palette[i++ % palette.Length]);
            var initial = string.IsNullOrWhiteSpace(pin.Title) ? "W" : pin.Title[..1].ToUpperInvariant();
            var tile = new Button
            {
                Width = 148,
                Margin = new Thickness(6),
                CornerRadius = new CornerRadius(16),
                Padding = new Thickness(14, 12),
                Background = new SolidColorBrush(Color.Parse("#12FFFFFF")),
                BorderBrush = new SolidColorBrush(Color.Parse("#24FFFFFF")),
                BorderThickness = new Thickness(1),
                Cursor = new Cursor(StandardCursorType.Hand),
                Content = new StackPanel
                {
                    Spacing = 6,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Children =
                    {
                        new Border
                        {
                            Width = 36, Height = 36, CornerRadius = new CornerRadius(18),
                            Background = new SolidColorBrush(col) { Opacity = 0.22 },
                            BorderBrush = new SolidColorBrush(col) { Opacity = 0.50 },
                            BorderThickness = new Thickness(1),
                            HorizontalAlignment = HorizontalAlignment.Center,
                            Child = new TextBlock { Text = initial, FontSize = 15, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(col), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
                        },
                        new TextBlock { Text = pin.Title, FontWeight = FontWeight.Bold, FontSize = 12.5, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis, HorizontalAlignment = HorizontalAlignment.Center },
                        new TextBlock { Text = pin.Domain, FontSize = 10, Foreground = new SolidColorBrush(Color.Parse("#9FB3C8")), TextTrimming = TextTrimming.CharacterEllipsis, HorizontalAlignment = HorizontalAlignment.Center }
                    }
                }
            };
            tile.Click += (_, _) => NavigateActiveTab(pin.Url);
            PinnedSitesPanel.Children.Add(tile);
        }
    }

    private async Task RefreshVaultAsync()
    {
        VaultListPanel.Children.Clear();
        var clips = await _prism.GetClipsAsync(_vaultFilter, VaultSearchBox.Text);
        if (clips.Count == 0)
        {
            VaultListPanel.Children.Add(new TextBlock
            {
                Text = "No saved clips yet. Click '★ Save' on any page or Sync.",
                FontSize = 11.5, Foreground = new SolidColorBrush(Color.Parse("#9FB3C8")),
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4)
            });
            return;
        }

        foreach (var clip in clips.Take(60))
        {
            var c = clip;
            var row = new Border
            {
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(11, 9),
                Background = new SolidColorBrush(Color.Parse("#0EFFFFFF")),
                BorderBrush = new SolidColorBrush(Color.Parse("#1CFFFFFF")),
                BorderThickness = new Thickness(1),
                Child = new StackPanel
                {
                    Spacing = 5,
                    Children =
                    {
                        new TextBlock { Text = (c.IsFavorite ? "★ " : "") + c.Title, FontWeight = FontWeight.Bold, FontSize = 12, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, MaxLines = 2 },
                        new TextBlock { Text = $"{c.Domain} · {c.TypeBadge}", FontSize = 10, Foreground = new SolidColorBrush(Color.Parse("#9FB3C8")) },
                        new StackPanel
                        {
                            Orientation = Orientation.Horizontal, Spacing = 5,
                            Children =
                            {
                                MakeSmallBtn("Open", "#00E5FF", (_, _) => NavigateActiveTab(c.SourceUrl)),
                                MakeSmallBtn(c.IsFavorite ? "Unstar" : "Star", "#FF9500", async (_, _) => await _prism.ToggleFavoriteAsync(c.Id)),
                                MakeSmallBtn("TagDoS", "#00E676", (_, _) => SendToTagdosRequested?.Invoke(c.Title, c.SourceUrl)),
                                MakeSmallBtn("Del", "#FF2D55", async (_, _) => await _prism.DeleteClipAsync(c.Id))
                            }
                        }
                    }
                }
            };
            VaultListPanel.Children.Add(row);
        }
    }

    private static Button MakeSmallBtn(string label, string hex, EventHandler<RoutedEventArgs> onClick)
    {
        var col = Color.Parse(hex);
        var b = new Button
        {
            Content = label, FontSize = 10, FontWeight = FontWeight.Bold,
            Padding = new Thickness(8, 3), CornerRadius = new CornerRadius(9),
            Foreground = new SolidColorBrush(col),
            Background = new SolidColorBrush(col) { Opacity = 0.14 },
            BorderBrush = new SolidColorBrush(col) { Opacity = 0.30 },
            BorderThickness = new Thickness(1),
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        b.Click += onClick;
        return b;
    }

    private void UpdatePaneTabButtons()
    {
        VaultPaneCard.IsVisible = !_showingCoPilot;
        CoPilotPaneCard.IsVisible = _showingCoPilot;
        VaultTabBtn.Background = !_showingCoPilot ? new SolidColorBrush(Color.Parse("#2B00E5FF")) : Brushes.Transparent;
        VaultTabBtn.Foreground = !_showingCoPilot ? new SolidColorBrush(Color.Parse("#00E5FF")) : new SolidColorBrush(Color.Parse("#9FB3C8"));
        CoPilotTabBtn.Background = _showingCoPilot ? new SolidColorBrush(Color.Parse("#2BAF52DE")) : Brushes.Transparent;
        CoPilotTabBtn.Foreground = _showingCoPilot ? new SolidColorBrush(Color.Parse("#C084FC")) : new SolidColorBrush(Color.Parse("#9FB3C8"));
    }

    private async Task RunCoPilotActionAsync(PrismCoPilotAction action)
    {
        var url = _activeTab?.Url ?? "";
        var title = _activeTab?.Title ?? "Research Page";
        var prompt = CoPilotPromptBox.Text?.Trim() ?? "";
        StatusText.Text = "Running Co-Pilot synthesis...";

        var turn = await _prism.RunCoPilotAsync(action, title, url, prompt, prompt);
        var sendBtn = MakeSmallBtn("→ Poesis", "#AF52DE", (_, _) => SendToPoesisRequested?.Invoke(title, turn.ResponseMarkdown));

        CoPilotHistoryPanel.Children.Insert(0, new Border
        {
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(11, 9),
            Background = new SolidColorBrush(Color.Parse("#1A38BDF8")),
            BorderBrush = new SolidColorBrush(Color.Parse("#4D38BDF8")),
            BorderThickness = new Thickness(1),
            Child = new StackPanel
            {
                Spacing = 5,
                Children =
                {
                    new Grid
                    {
                        ColumnDefinitions = new ColumnDefinitions("*,Auto"),
                        Children =
                        {
                            new TextBlock { Text = $"{turn.EngineBadge} · {turn.CreatedAtUtc.ToLocalTime():HH:mm:ss}", FontSize = 10, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse("#00E5FF")), VerticalAlignment = VerticalAlignment.Center },
                            SetCol(sendBtn, 1)
                        }
                    },
                    new TextBlock { Text = turn.ResponseMarkdown, FontSize = 12, LineHeight = 18, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap }
                }
            }
        });
        StatusText.Text = $"Co-Pilot completed ({turn.EngineBadge}).";
    }

    private static Control SetCol(Control c, int col) { Grid.SetColumn(c, col); return c; }

    private void OnBackClick(object? sender, RoutedEventArgs e) => NavigateBackRequested?.Invoke();

    private void OnToggleFocusClick(object? sender, RoutedEventArgs e)
    {
        _focusMode = !_focusMode;
        SplitGrid.ColumnDefinitions[1].Width = _focusMode ? new GridLength(0) : new GridLength(35, GridUnitType.Star);
        SideStudioGrid.IsVisible = !_focusMode;
    }

    private void OnNewTabClick(object? sender, RoutedEventArgs e)
    {
        if (_tabs.Count >= MaxTabs) { StatusText.Text = $"Max {MaxTabs} tabs open."; return; }
        var tab = new PrismTabState { Title = "Start Page", Url = "" };
        _tabs.Add(tab);
        SwitchToTab(tab);
    }

    private void OnOmniboxKeyDown(object? sender, KeyEventArgs e) { if (e.Key == Key.Enter) NavigateActiveTab(OmniboxBox.Text ?? ""); }
    private void OnGoClick(object? sender, RoutedEventArgs e) => NavigateActiveTab(OmniboxBox.Text ?? "");
    private void OnBackNavClick(object? sender, RoutedEventArgs e) { if (_webView?.CanGoBack == true) _webView.GoBack(); }
    private void OnForwardClick(object? sender, RoutedEventArgs e) { if (_webView?.CanGoForward == true) _webView.GoForward(); }
    private void OnReloadClick(object? sender, RoutedEventArgs e) => _webView?.Refresh();

    private void OnUnmountClick(object? sender, RoutedEventArgs e)
    {
        if (_webView == null) return;
        WebHostBorder.Child = StartPagePanel;
        _webView = null;
        WebViewStatus = "Unmounted cleanly";
        StatusText.Text = "WebKitGTK released (0 MB RAM).";
    }

    private async void OnSaveToVaultClick(object? sender, RoutedEventArgs e)
    {
        var url = !string.IsNullOrWhiteSpace(_activeTab?.Url) ? _activeTab.Url : (OmniboxBox.Text?.Trim() ?? "");
        if (string.IsNullOrWhiteSpace(url)) return;
        await _prism.SaveClipAsync(url, _activeTab?.Title ?? url, PrismClipType.Link, tags: ["prism"]);
        StatusText.Text = "Saved to Prism Vault.";
    }

    private async void OnPinCurrentSiteClick(object? sender, RoutedEventArgs e)
    {
        var url = !string.IsNullOrWhiteSpace(_activeTab?.Url) ? _activeTab.Url : (OmniboxBox.Text?.Trim() ?? "");
        if (string.IsNullOrWhiteSpace(url)) return;
        await _prism.PinSiteAsync(url, _activeTab?.Title ?? "");
        StatusText.Text = "Pinned to Speed Dial.";
    }

    private void OnSendToTagdosClick(object? sender, RoutedEventArgs e)
    {
        var url = _activeTab?.Url ?? OmniboxBox.Text?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(url)) return;
        SendToTagdosRequested?.Invoke(_activeTab?.Title ?? url, url);
    }

    private void OnSendToPoesisClick(object? sender, RoutedEventArgs e)
    {
        var url = _activeTab?.Url ?? OmniboxBox.Text?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(url)) return;
        SendToPoesisRequested?.Invoke(_activeTab?.Title ?? "Research Note", $"Source: {url}\n\n{CoPilotPromptBox.Text}");
    }

    private void OnShowVaultPaneClick(object? sender, RoutedEventArgs e) { _showingCoPilot = false; UpdatePaneTabButtons(); }
    private void OnShowCoPilotPaneClick(object? sender, RoutedEventArgs e) { _showingCoPilot = true; UpdatePaneTabButtons(); }

    private async void OnSyncVaultClick(object? sender, RoutedEventArgs e)
    {
        StatusText.Text = "Syncing Prism Vault...";
        await _prism.SyncWithSupabaseAsync(force: true);
        await RefreshVaultAsync();
        await RefreshPinsAsync();
        StatusText.Text = "Prism Vault synced.";
    }

    private void OnVaultSearchChanged(object? sender, TextChangedEventArgs e) => _ = RefreshVaultAsync();
    private void OnVaultFilterClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button b && b.Tag is string tag) { _vaultFilter = tag; _ = RefreshVaultAsync(); }
    }
    private void OnCoPilotKeyDown(object? sender, KeyEventArgs e) { if (e.Key == Key.Enter) _ = RunCoPilotActionAsync(PrismCoPilotAction.ExplainSelection); }
    private void OnCoPilotTldrClick(object? sender, RoutedEventArgs e) => _ = RunCoPilotActionAsync(PrismCoPilotAction.TldrSummary);
    private void OnCoPilotTasksClick(object? sender, RoutedEventArgs e) => _ = RunCoPilotActionAsync(PrismCoPilotAction.ExtractTasks);
    private void OnCoPilotFactsClick(object? sender, RoutedEventArgs e) => _ = RunCoPilotActionAsync(PrismCoPilotAction.KeyFactsAndNumbers);
    private void OnCoPilotExplainClick(object? sender, RoutedEventArgs e) => _ = RunCoPilotActionAsync(PrismCoPilotAction.ExplainSelection);
}
