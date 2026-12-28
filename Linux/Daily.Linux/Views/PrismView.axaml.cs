using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Daily.Linux.Services;
using Daily.Models;
using Microsoft.Extensions.DependencyInjection;

namespace Daily.Linux.Views;

public partial class PrismView : UserControl
{
    private const int MaxTabs = 6;
    private readonly LinuxPrismService _prism;
    private readonly List<PrismTabState> _tabs = [];
    private PrismTabState? _activeTab;
    private NativeWebView? _webView;
    private string _vaultFilter = "all";
    private bool _loaded;

    public string WebViewStatus { get; private set; } = "Idle (not mounted)";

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
        var cards = new[] { VaultPaneCard, CoPilotPaneCard };
        foreach (var c in cards)
        {
            if (skin.IsLcars())
            {
                var p = LcarsPalette.ForSkin(skin);
                c.Classes.Remove("glassCard");
                if (!c.Classes.Contains("lcarsCard")) c.Classes.Add("lcarsCard");
                c.BorderBrush = new SolidColorBrush(p.Primary);
            }
            else
            {
                c.Classes.Remove("lcarsCard");
                if (!c.Classes.Contains("glassCard")) c.Classes.Add("glassCard");
                c.BorderBrush = new SolidColorBrush(Color.Parse("#32FFFFFF"));
            }
        }
    }

    private void RenderTabs()
    {
        TabsBarPanel.Children.Clear();
        foreach (var tab in _tabs)
        {
            var isAct = tab == _activeTab;
            var label = string.IsNullOrWhiteSpace(tab.Title) ? "New Tab" : tab.Title;
            if (label.Length > 20) label = label[..18] + "…";

            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
            row.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, FontSize = 11.5 });
            if (_tabs.Count > 1)
            {
                var closeBtn = new Button
                {
                    Content = "×",
                    Padding = new Thickness(4, 0),
                    FontSize = 11,
                    Background = Brushes.Transparent,
                    BorderThickness = new Thickness(0)
                };
                closeBtn.Click += (_, e) =>
                {
                    e.Handled = true;
                    CloseTab(tab);
                };
                row.Children.Add(closeBtn);
            }

            var btn = new Button
            {
                Background = new SolidColorBrush(Color.Parse(isAct ? "#3538BDF8" : "#14FFFFFF")),
                BorderBrush = new SolidColorBrush(Color.Parse(isAct ? "#38BDF8" : "#22FFFFFF")),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(10, 4),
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
        if (_activeTab == tab)
            SwitchToTab(_tabs[^1]);
        else
            RenderTabs();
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
        foreach (var pin in pins)
        {
            var tile = new Button
            {
                Width = 136,
                Margin = new Thickness(5),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(12, 10),
                Background = new SolidColorBrush(Color.Parse("#1AFFFFFF")),
                BorderBrush = new SolidColorBrush(Color.Parse("#2BFFFFFF")),
                BorderThickness = new Thickness(1),
                Content = new StackPanel
                {
                    Spacing = 3,
                    Children =
                    {
                        new TextBlock { Text = pin.Title, FontWeight = FontWeight.SemiBold, FontSize = 12.5, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis },
                        new TextBlock { Text = pin.Domain, FontSize = 10.5, Foreground = new SolidColorBrush(Color.Parse("#9FB3C8")), TextTrimming = TextTrimming.CharacterEllipsis }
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
                Text = "No saved clips yet. Click '★ Save to Vault' on any page or 'Sync'.",
                FontSize = 11.5,
                Foreground = new SolidColorBrush(Color.Parse("#9FB3C8")),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(4)
            });
            return;
        }

        foreach (var clip in clips.Take(60))
        {
            var row = new Border
            {
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(10, 8),
                Background = new SolidColorBrush(Color.Parse("#14FFFFFF")),
                BorderBrush = new SolidColorBrush(Color.Parse("#20FFFFFF")),
                BorderThickness = new Thickness(1),
                Child = new StackPanel
                {
                    Spacing = 4,
                    Children =
                    {
                        new TextBlock { Text = (clip.IsFavorite ? "★ " : "") + clip.Title, FontWeight = FontWeight.SemiBold, FontSize = 12, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, MaxLines = 2 },
                        new TextBlock { Text = $"{clip.Domain} · {clip.TypeBadge}", FontSize = 10.5, Foreground = new SolidColorBrush(Color.Parse("#9FB3C8")) },
                        new StackPanel
                        {
                            Orientation = Orientation.Horizontal,
                            Spacing = 4,
                            Children =
                            {
                                MakeSmallBtn("Open", (_, _) => NavigateActiveTab(clip.SourceUrl)),
                                MakeSmallBtn(clip.IsFavorite ? "Unstar" : "Star", async (_, _) => await _prism.ToggleFavoriteAsync(clip.Id)),
                                MakeSmallBtn("Del", async (_, _) => await _prism.DeleteClipAsync(clip.Id))
                            }
                        }
                    }
                }
            };
            VaultListPanel.Children.Add(row);
        }
    }

    private static Button MakeSmallBtn(string label, EventHandler<RoutedEventArgs> onClick)
    {
        var b = new Button
        {
            Content = label,
            FontSize = 10.5,
            Padding = new Thickness(7, 2),
            CornerRadius = new CornerRadius(8)
        };
        b.Click += onClick;
        return b;
    }

    private async Task RunCoPilotActionAsync(PrismCoPilotAction action)
    {
        var url = _activeTab?.Url ?? "";
        var title = _activeTab?.Title ?? "Research Page";
        var prompt = CoPilotPromptBox.Text?.Trim() ?? "";
        StatusText.Text = "Running Co-Pilot synthesis...";

        var turn = await _prism.RunCoPilotAsync(action, title, url, prompt, prompt);
        CoPilotHistoryPanel.Children.Insert(0, new Border
        {
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(10, 8),
            Background = new SolidColorBrush(Color.Parse("#1A38BDF8")),
            BorderBrush = new SolidColorBrush(Color.Parse("#38BDF8")),
            BorderThickness = new Thickness(1),
            Child = new StackPanel
            {
                Spacing = 4,
                Children =
                {
                    new TextBlock { Text = $"{turn.EngineBadge} · {turn.CreatedAtUtc.ToLocalTime():HH:mm:ss}", FontSize = 10, Foreground = new SolidColorBrush(Color.Parse("#38BDF8")) },
                    new TextBlock { Text = turn.ResponseMarkdown, FontSize = 12, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap }
                }
            }
        });
        StatusText.Text = $"Co-Pilot completed ({turn.EngineBadge}).";
    }

    private void OnNewTabClick(object? sender, RoutedEventArgs e)
    {
        if (_tabs.Count >= MaxTabs) { StatusText.Text = $"Max {MaxTabs} tabs open."; return; }
        var tab = new PrismTabState { Title = "Start Page", Url = "" };
        _tabs.Add(tab);
        SwitchToTab(tab);
    }

    private void OnOmniboxKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) NavigateActiveTab(OmniboxBox.Text ?? "");
    }

    private void OnGoClick(object? sender, RoutedEventArgs e) => NavigateActiveTab(OmniboxBox.Text ?? "");
    private void OnBackClick(object? sender, RoutedEventArgs e) { if (_webView?.CanGoBack == true) _webView.GoBack(); }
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

    private void OnShowVaultPaneClick(object? sender, RoutedEventArgs e)
    {
        VaultPaneCard.IsVisible = true;
        CoPilotPaneCard.IsVisible = false;
    }

    private void OnShowCoPilotPaneClick(object? sender, RoutedEventArgs e)
    {
        VaultPaneCard.IsVisible = false;
        CoPilotPaneCard.IsVisible = true;
    }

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
        if (sender is Button b && b.Tag is string tag)
        {
            _vaultFilter = tag;
            _ = RefreshVaultAsync();
        }
    }

    private void OnCoPilotKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) _ = RunCoPilotActionAsync(PrismCoPilotAction.ExplainSelection);
    }
    private void OnCoPilotTldrClick(object? sender, RoutedEventArgs e) => _ = RunCoPilotActionAsync(PrismCoPilotAction.TldrSummary);
    private void OnCoPilotTasksClick(object? sender, RoutedEventArgs e) => _ = RunCoPilotActionAsync(PrismCoPilotAction.ExtractTasks);
    private void OnCoPilotFactsClick(object? sender, RoutedEventArgs e) => _ = RunCoPilotActionAsync(PrismCoPilotAction.KeyFactsAndNumbers);
    private void OnCoPilotExplainClick(object? sender, RoutedEventArgs e) => _ = RunCoPilotActionAsync(PrismCoPilotAction.ExplainSelection);
}
