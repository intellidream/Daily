using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Daily.Linux.Controls;
using Daily.Linux.Services;
using Daily.Models;
using Microsoft.Extensions.DependencyInjection;

namespace Daily.Linux.Views;

/// <summary>
/// True macOS-parity Prism Research Browser &amp; Capture Studio matching
/// PrismMainView.swift and PrismSideStudioPane.swift.
/// </summary>
public partial class PrismView : UserControl
{
    private readonly LinuxPrismService _prism;
    private readonly LinuxArticleReaderService _reader;

    private readonly List<PrismTabState> _tabs = [];
    private readonly Stack<PrismClosedTabRecord> _closedTabs = new();
    private PrismTabState? _activeTab;
    private readonly Dictionary<string, NativeWebView> _tabWebViews = new();
    private readonly List<string> _webViewLru = new();
    private NativeWebView? ActiveWebView => _activeTab != null && _tabWebViews.TryGetValue(_activeTab.Id, out var wv) ? wv : null;
    private bool _externalOverlayActive;
    private AppUiSkin _skin = AppUiSkin.LiquidGlass;

    public void SetExternalOverlayActive(bool active)
    {
        _externalOverlayActive = active;
        UpdateWebViewModalAirspace();
    }

    private PrismSearchEngine _searchEngine = PrismSearchEngine.Google;
    private bool _verticalTabs;
    private bool _focusMode;
    private bool _sideStudioOpen;
    private bool _sideStudioFloating;
    private string _studioTab = "copilot"; // "copilot" | "vault"
    private double _zoomLevel = 1.0;

    private string _vaultFilter = "all";
    private string _vaultFolderId = "__all__";
    private string? _vaultTagFilter;
    private bool _bulkMode;
    private readonly HashSet<string> _selectedClipIds = new(StringComparer.Ordinal);
    private List<PrismFolder> _folders = [];
    private PrismFolder? _editingFolder;
    private string _editingFolderColor = PrismFolder.DefaultColorHex;
    private PrismClip? _editingClip;
    private string? _detectedClipboardUrl;
    private string _lastPageBodyText = "";
    private string _lastPageSelection = "";
    private bool _suppressSuggestions;
    private DispatcherTimer? _toastTimer;
    private bool _loaded;

    public string WebViewStatus { get; private set; } = "Idle (not mounted)";

    public event Action? NavigateBackRequested;
    public event Action<bool>? FullResearchModeChanged;
    public event Action<string, string>? SendToTagdosRequested;
    public event Action<string, string>? SendToPoesisRequested;

    public PrismView()
    {
        InitializeComponent();
        SizeChanged += (_, e) =>
        {
            double w = e.NewSize.Width;
            ZoomControlsPanel.IsVisible = w <= 0 || w >= 700;
            if (w > 0 && w < 800)
            {
                double clamped = Math.Clamp(w - 28, 280, 360);
                DockedStudioHost.Width = clamped;
                FloatingStudioHost.Width = clamped;
            }
            else
            {
                DockedStudioHost.Width = 360;
                FloatingStudioHost.Width = 360;
            }
            UpdateCompactChrome();
        };
        _prism = App.Services.GetRequiredService<LinuxPrismService>();
        _reader = App.Services.GetRequiredService<LinuxArticleReaderService>();

        var settings = LinuxSettingsService.Load();
        _searchEngine = PrismSearchEngineHelper.FromId(settings.PrismSearchEngine);
        _verticalTabs = settings.PrismVerticalTabs;
        _sideStudioFloating = settings.PrismSideStudioFloating;

        _prism.VaultChanged += () => Dispatcher.UIThread.Post(() => { _ = RefreshVaultAsync(); _ = UpdateSavedBookmarkIconAsync(); });
        _prism.FoldersChanged += () => Dispatcher.UIThread.Post(() => _ = RefreshVaultAsync());
        _prism.PinnedSitesChanged += () => Dispatcher.UIThread.Post(() => _ = RefreshPinsAsync());
        _prism.HistoryChanged += () => Dispatcher.UIThread.Post(() => _ = RefreshRecentHistoryAsync());

        var first = new PrismTabState { Title = "Start Page", Url = "" };
        _tabs.Add(first);
        _activeTab = first;

        MountIcons();
        MountSideStudioHost();
        ApplyTabLayoutMode();
        UpdateSearchEngineChrome();
        ApplySkin(_skin);
        KeyDown += OnPrismKeyDown;
    }

    private void MountIcons()
    {
        var white = Brushes.White;
        var cyan = new SolidColorBrush(Color.Parse("#00E5FF"));
        var muted = new SolidColorBrush(Color.Parse("#B0C4D8"));
        var purple = new SolidColorBrush(Color.Parse("#D08AFF"));

        BackBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.ChevronLeft, 14, white, 2.2);
        TabLayoutBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.LayoutList, 13, muted, 1.9);
        NavBackBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.ChevronLeft, 13, white, 2.0);
        NavFwdBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.ChevronRight, 13, white, 2.0);
        NavReloadBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Refresh, 12.5, white, 1.9);
        NewTabBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Plus, 12, white, 2.2);
        NewPrivateTabBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Shield, 12, purple, 2.0);
        VertNewTabBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Plus, 11, white, 2.2);
        VertNewPrivateBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Shield, 11, purple, 2.0);
        ReopenTabBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Undo, 12, muted, 1.9);
        ReaderModeBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.BookOpen, 13, muted, 1.9);
        SaveBookmarkBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Bookmark, 13, muted, 1.9);
        HistoryBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.History, 13, muted, 1.9);
        SideStudioIconHost.Content = VectorIcons.CreateStrokeIcon(VectorIcons.PanelRight, 13, cyan, 1.9);
        FocusToggleBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Maximize, 13, cyan, 1.9);
        DockFloatToggleBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Columns, 12.5, muted, 1.9);
        VaultBulkToggleBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Check, 12.5, muted, 2.0);
        VaultTrashBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Trash, 12.5, muted, 1.9);
        SyncVaultBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Sync, 12.5, cyan, 1.9);

        ToolTip.SetTip(TabLayoutBtn, "Toggle Vertical / Horizontal Tabs");
        ToolTip.SetTip(NewPrivateTabBtn, "New Private Tab (Ctrl+Shift+N)");
        ToolTip.SetTip(ReopenTabBtn, "Reopen Closed Tab (Ctrl+Shift+T)");
        ToolTip.SetTip(ReaderModeBtn, "Toggle Reader Mode");
        ToolTip.SetTip(SaveBookmarkBtn, "Save to Vault (Ctrl+D)");
        ToolTip.SetTip(HistoryBtn, "History (Ctrl+Y)");
        ToolTip.SetTip(FocusToggleBtn, "Full-Research Focus Mode");
        ToolTip.SetTip(DockFloatToggleBtn, "Toggle Docked / Floating Studio");
        ToolTip.SetTip(VaultBulkToggleBtn, "Multi-select Clips");
        ToolTip.SetTip(VaultTrashBtn, "Vault Trash");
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
                WaylandHintText.Text = "Note: --wayland requires WPE WebKit. Launch via ./run.sh (X11/XWayland) for WebKitGTK.";
            }
        }
        RenderTabs();
        RenderStartEngineChips();
        RenderVaultTypeFilters();
        await RefreshPinsAsync();
        await RefreshRecentHistoryAsync();
        await RefreshVaultAsync();
        await CheckClipboardForUrlAsync();
        _ = _prism.SyncWithSupabaseAsync(force: false);
    }

    public async Task OpenUrlAsync(string url, string? title = null)
    {
        await EnsureLoadedAsync();
        if (_activeTab == null || (!_activeTab.IsStartPage && _tabs.Count < PrismTabState.MaxOpenTabs))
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
        bool isLcars = skin.IsLcars();
        var p = LcarsPalette.ForSkin(skin);
        var lcarsFont = Application.Current?.Resources["LcarsFont"] as FontFamily;

        LcarsHeaderRule.IsVisible = isLcars;
        if (isLcars)
        {
            LcarsBadge.Background = new SolidColorBrush(p.Primary);
            LcarsBar.Background = new SolidColorBrush(p.Accent);
            LcarsHeaderLabel.Foreground = Brushes.Black;
            LcarsHeaderLabel.FontFamily = lcarsFont ?? FontFamily.Default;

            WebHostBorder.Background = Brushes.Black;
            WebHostBorder.BorderBrush = new SolidColorBrush(p.Primary);
            WebHostBorder.CornerRadius = new CornerRadius(12);
            StartPagePanel.Background = Brushes.Black;

            OmniboxInnerBorder.Background = new SolidColorBrush(p.SurfaceElevated);
            OmniboxInnerBorder.BorderBrush = new SolidColorBrush(p.Primary) { Opacity = 0.65 };
            OmniboxInnerBorder.CornerRadius = new CornerRadius(6);

            SearchEngineBadgeBtn.Background = new SolidColorBrush(p.Primary);
            SearchEngineBadgeBtn.BorderBrush = Brushes.Transparent;
            SearchEngineBadgeBtn.Foreground = Brushes.Black;
            SearchEngineBadgeBtn.CornerRadius = new CornerRadius(4);

            StartTitleText.Text = "PRISM";
            StartTitleText.FontFamily = lcarsFont ?? FontFamily.Default;
            StartTitleText.Foreground = new SolidColorBrush(p.Primary);
            StartSubtitleText.Foreground = new SolidColorBrush(p.TextMuted);

            StartSearchBorder.Background = new SolidColorBrush(p.SurfaceElevated);
            StartSearchBorder.BorderBrush = new SolidColorBrush(p.Primary);
            StartSearchBorder.CornerRadius = new CornerRadius(10, 4, 4, 10);

            StartSearchGoBtn.Background = new SolidColorBrush(p.Primary);
            StartSearchGoBtn.BorderBrush = Brushes.Transparent;
            StartSearchGoBtn.Foreground = Brushes.Black;
            StartSearchGoBtn.CornerRadius = new CornerRadius(4, 10, 10, 4);

            SpeedDialHeaderText.FontFamily = lcarsFont ?? FontFamily.Default;
            SpeedDialHeaderText.Foreground = new SolidColorBrush(p.Highlight);
            RecentHistoryHeaderText.FontFamily = lcarsFont ?? FontFamily.Default;
            RecentHistoryHeaderText.Foreground = new SolidColorBrush(p.Highlight);

            AddPinBtn.Background = new SolidColorBrush(p.Secondary);
            AddPinBtn.BorderBrush = Brushes.Transparent;
            AddPinBtn.Foreground = Brushes.Black;
            AddPinBtn.CornerRadius = new CornerRadius(8, 3, 3, 8);

            SideStudioBtn.Background = new SolidColorBrush(p.Secondary);
            SideStudioBtn.BorderBrush = Brushes.Transparent;
            SideStudioBtn.CornerRadius = new CornerRadius(8, 3, 3, 8);
            SideStudioLabel.Foreground = Brushes.Black;
            SideStudioIconHost.Content = VectorIcons.CreateStrokeIcon(VectorIcons.PanelRight, 13, Brushes.Black, 2.0);

            DockedStudioHost.Background = Brushes.Black;
            DockedStudioHost.BorderBrush = new SolidColorBrush(p.Primary);
            DockedStudioHost.CornerRadius = new CornerRadius(12);
            FloatingStudioHost.Background = Brushes.Black;
            FloatingStudioHost.BorderBrush = new SolidColorBrush(p.Primary);
            FloatingStudioHost.CornerRadius = new CornerRadius(12);
            SideStudioTabsShell.Background = new SolidColorBrush(p.SurfaceElevated);
            SideStudioTabsShell.BorderBrush = new SolidColorBrush(p.Primary) { Opacity = 0.55 };
            SideStudioTabsShell.CornerRadius = new CornerRadius(8);
        }
        else
        {
            WebHostBorder.Background = new SolidColorBrush(Color.Parse("#0A101E"));
            WebHostBorder.BorderBrush = new SolidColorBrush(Color.Parse("#26FFFFFF"));
            WebHostBorder.CornerRadius = new CornerRadius(18);
            StartPagePanel.Background = new SolidColorBrush(Color.Parse("#0A101E"));

            OmniboxInnerBorder.Background = new SolidColorBrush(Color.Parse("#28000000"));
            OmniboxInnerBorder.BorderBrush = new SolidColorBrush(Color.Parse("#24FFFFFF"));
            OmniboxInnerBorder.CornerRadius = new CornerRadius(12);

            SearchEngineBadgeBtn.Background = new SolidColorBrush(Color.Parse("#2200E5FF"));
            SearchEngineBadgeBtn.BorderBrush = new SolidColorBrush(Color.Parse("#4400E5FF"));
            SearchEngineBadgeBtn.Foreground = new SolidColorBrush(Color.Parse("#C8F7FF"));
            SearchEngineBadgeBtn.CornerRadius = new CornerRadius(7);

            StartTitleText.Text = "Prism";
            StartTitleText.FontFamily = FontFamily.Default;
            StartTitleText.Foreground = Brushes.White;
            StartSubtitleText.Foreground = new SolidColorBrush(Color.Parse("#8FA5BC"));

            StartSearchBorder.Background = new SolidColorBrush(Color.Parse("#16FFFFFF"));
            StartSearchBorder.BorderBrush = new SolidColorBrush(Color.Parse("#2EFFFFFF"));
            StartSearchBorder.CornerRadius = new CornerRadius(16);

            StartSearchGoBtn.Background = new SolidColorBrush(Color.Parse("#3300E5FF"));
            StartSearchGoBtn.BorderBrush = new SolidColorBrush(Color.Parse("#6600E5FF"));
            StartSearchGoBtn.Foreground = Brushes.White;
            StartSearchGoBtn.CornerRadius = new CornerRadius(12);

            SpeedDialHeaderText.FontFamily = FontFamily.Default;
            SpeedDialHeaderText.Foreground = new SolidColorBrush(Color.Parse("#7FB5FF"));
            RecentHistoryHeaderText.FontFamily = FontFamily.Default;
            RecentHistoryHeaderText.Foreground = new SolidColorBrush(Color.Parse("#7FB5FF"));

            AddPinBtn.Background = new SolidColorBrush(Color.Parse("#18FFFFFF"));
            AddPinBtn.BorderBrush = new SolidColorBrush(Color.Parse("#2AFFFFFF"));
            AddPinBtn.Foreground = Brushes.White;
            AddPinBtn.CornerRadius = new CornerRadius(10);

            SideStudioBtn.Background = new SolidColorBrush(Color.Parse("#1A00E5FF"));
            SideStudioBtn.BorderBrush = new SolidColorBrush(Color.Parse("#4400E5FF"));
            SideStudioBtn.CornerRadius = new CornerRadius(14);
            SideStudioLabel.Foreground = Brushes.White;
            SideStudioIconHost.Content = VectorIcons.CreateStrokeIcon(VectorIcons.PanelRight, 13, new SolidColorBrush(Color.Parse("#00E5FF")), 1.9);

            DockedStudioHost.Background = new SolidColorBrush(Color.Parse("#E60B1120"));
            DockedStudioHost.BorderBrush = new SolidColorBrush(Color.Parse("#2CFFFFFF"));
            DockedStudioHost.CornerRadius = new CornerRadius(18);
            FloatingStudioHost.Background = new SolidColorBrush(Color.Parse("#F00B1120"));
            FloatingStudioHost.BorderBrush = new SolidColorBrush(Color.Parse("#36FFFFFF"));
            FloatingStudioHost.CornerRadius = new CornerRadius(18);
            SideStudioTabsShell.Background = new SolidColorBrush(Color.Parse("#14FFFFFF"));
            SideStudioTabsShell.BorderBrush = new SolidColorBrush(Color.Parse("#22FFFFFF"));
            SideStudioTabsShell.CornerRadius = new CornerRadius(12);
        }

        LiquidGlassCardStyle.ApplyTo(OmniboxCard, skin, 16, keepPadding: true);
        RenderTabs();
        RenderStartEngineChips();
        UpdateStudioTabButtons();
        UpdateCompactChrome();
        if (_loaded)
            _ = RefreshPinsAsync();
    }

    private void UpdateCompactChrome()
    {
        double w = Bounds.Width;
        bool narrow = w > 0 && w < 780;
        bool isStart = _activeTab?.IsStartPage ?? true;

        SideStudioLabel.IsVisible = !narrow;
        SideStudioBtn.Padding = narrow ? new Thickness(7, 6) : new Thickness(10, 6);
        SideStudioBtn.Width = narrow ? 30 : double.NaN;
        SideStudioBtn.Height = narrow ? 30 : double.NaN;

        TabLayoutBtn.IsVisible = !narrow;
        LeftNavPanel.Spacing = narrow ? 2 : 4;
        RightActionsPanel.Spacing = narrow ? 3 : 5;
        OmniboxGrid.ColumnSpacing = narrow ? 5 : 8;
        OmniboxCard.Padding = narrow ? new Thickness(6, 5) : new Thickness(8, 6);

        double navSize = narrow ? 25 : 28;
        NavBackBtn.Width = navSize; NavBackBtn.Height = navSize;
        NavFwdBtn.Width = navSize; NavFwdBtn.Height = navSize;
        NavReloadBtn.Width = navSize; NavReloadBtn.Height = navSize;

        // Hide page-only buttons while on Start Page in narrow dual-pane so Omnibox stays spacious
        bool showPageTools = !narrow || !isStart;
        ReaderModeBtn.IsVisible = showPageTools;
        SaveBookmarkBtn.IsVisible = showPageTools;
        if (narrow) ZoomControlsPanel.IsVisible = false;
    }

    // ── Tab Management (Horizontal / Vertical, Private, Sleep, Reopen) ────────

    private void ApplyTabLayoutMode()
    {
        HorizontalTabsRow.IsVisible = !_verticalTabs;
        VerticalTabsSidebar.IsVisible = _verticalTabs;
        RenderTabs();
    }

    private void RenderTabs()
    {
        TabsBarPanel.Children.Clear();
        VerticalTabsListPanel.Children.Clear();
        bool hasClosed = _closedTabs.Count > 0;
        ReopenTabBtn.IsVisible = hasClosed;
        VertReopenBtn.IsVisible = hasClosed;

        foreach (var tab in _tabs)
        {
            bool active = tab == _activeTab;
            if (_verticalTabs) VerticalTabsListPanel.Children.Add(BuildTabButton(tab, active, true));
            else TabsBarPanel.Children.Add(BuildTabButton(tab, active, false));
        }
    }

    private Control BuildTabButton(PrismTabState tab, bool active, bool vertical)
    {
        bool isLcars = _skin.IsLcars();
        var lp = LcarsPalette.ForSkin(_skin);
        var accentHex = tab.IsPrivate ? "#AF52DE" : "#00E5FF";
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 6, VerticalAlignment = VerticalAlignment.Center };

        var iconPath = tab.IsPrivate ? VectorIcons.Shield : (tab.IsHibernated ? VectorIcons.Moon : (tab.IsReaderMode ? VectorIcons.BookOpen : VectorIcons.Globe));
        IBrush iconBrush = isLcars
            ? (active ? Brushes.Black : new SolidColorBrush(tab.IsPrivate ? lp.Secondary : lp.Primary))
            : new SolidColorBrush(Color.Parse(tab.IsPrivate ? "#D08AFF" : (active ? "#00E5FF" : "#8AA0B8")));
        var icon = VectorIcons.CreateStrokeIcon(iconPath, 11.5, iconBrush, 1.9);
        Grid.SetColumn(icon, 0);
        row.Children.Add(icon);

        var title = new TextBlock
        {
            Text = tab.IsHibernated ? $"Zz {tab.Title}" : (isLcars ? tab.Title.ToUpperInvariant() : tab.Title),
            FontSize = 12,
            FontWeight = active ? FontWeight.Bold : FontWeight.Normal,
            Foreground = isLcars
                ? (active ? Brushes.Black : new SolidColorBrush(lp.TextPrimary))
                : (active ? Brushes.White : new SolidColorBrush(Color.Parse("#B0C4D8"))),
            MaxWidth = vertical ? 130 : 145,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(title, 1);
        row.Children.Add(title);

        if (_tabs.Count > 1)
        {
            var close = new Button
            {
                Content = "×",
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(3, 0),
                Foreground = isLcars && active ? Brushes.Black : new SolidColorBrush(Color.Parse("#8AA0B8")),
                FontSize = 12.5
            };
            close.Click += (_, e) => { e.Handled = true; CloseTab(tab); };
            Grid.SetColumn(close, 2);
            row.Children.Add(close);
        }

        var btn = new Button
        {
            Content = row,
            HorizontalAlignment = vertical ? HorizontalAlignment.Stretch : HorizontalAlignment.Left,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            CornerRadius = isLcars ? new CornerRadius(10, 3, 3, 10) : new CornerRadius(11),
            Padding = new Thickness(10, 6),
            Background = isLcars
                ? new SolidColorBrush(active ? (tab.IsPrivate ? lp.Secondary : lp.Primary) : lp.SurfaceElevated)
                : new SolidColorBrush(Color.Parse(active ? (tab.IsPrivate ? "#33AF52DE" : "#2D00E5FF") : "#12FFFFFF")),
            BorderBrush = isLcars
                ? new SolidColorBrush(active ? (tab.IsPrivate ? lp.Secondary : lp.Primary) : lp.Primary) { Opacity = active ? 1 : 0.4 }
                : new SolidColorBrush(Color.Parse(active ? accentHex : "#1EFFFFFF")),
            BorderThickness = new Thickness(1)
        };
        btn.Click += (_, _) => SwitchToTab(tab);

        // Context Menu: Duplicate, Sleep, Close Others, Close
        var menu = new ContextMenu();
        var dup = new MenuItem { Header = "Duplicate Tab" };
        dup.Click += (_, _) => DuplicateTab(tab);
        var sleep = new MenuItem { Header = tab.IsHibernated ? "Wake Tab" : "Put Tab to Sleep" };
        sleep.Click += (_, _) =>
        {
            if (tab.IsHibernated)
            {
                tab.IsHibernated = false;
                if (_activeTab == tab) SwitchToTab(tab);
                else RenderTabs();
                ShowToast("Tab woken");
            }
            else
            {
                HibernateTabInternal(tab);
                RenderTabs();
                ShowToast("Tab sleeping (WebView released)");
            }
        };
        var closeOthers = new MenuItem { Header = "Close Other Tabs" };
        closeOthers.Click += (_, _) => { CloseOtherTabs(tab); };
        var closeMe = new MenuItem { Header = "Close Tab" };
        closeMe.Click += (_, _) => CloseTab(tab);
        menu.Items.Add(dup);
        menu.Items.Add(sleep);
        menu.Items.Add(new Separator());
        menu.Items.Add(closeOthers);
        menu.Items.Add(closeMe);
        btn.ContextMenu = menu;

        return btn;
    }

    private void CreateNewTab(bool isPrivate, string url = "")
    {
        if (_tabs.Count >= PrismTabState.MaxOpenTabs) { ShowToast("Max tabs reached."); return; }
        var tab = new PrismTabState { Title = isPrivate ? "Private Tab" : "Start Page", Url = url, IsPrivate = isPrivate };
        _tabs.Add(tab);
        SwitchToTab(tab);
        if (!string.IsNullOrWhiteSpace(url)) NavigateActiveTab(url);
        else OmniboxBox.Focus();
    }

    private void DuplicateTab(PrismTabState source)
    {
        if (_tabs.Count >= PrismTabState.MaxOpenTabs) return;
        var clone = new PrismTabState { Title = source.Title, Url = source.Url, Domain = source.Domain, IsPrivate = source.IsPrivate };
        _tabs.Add(clone);
        SwitchToTab(clone);
    }

    private void CloseOtherTabs(PrismTabState keep)
    {
        foreach (var t in _tabs.Where(x => x != keep).ToList())
        {
            if (!t.IsPrivate && !t.IsStartPage)
                _closedTabs.Push(new PrismClosedTabRecord { Url = t.Url, Title = t.Title, Domain = t.Domain });
            ReleaseTabWebView(t);
            _tabs.Remove(t);
        }
        SwitchToTab(keep);
    }

    private void CloseTab(PrismTabState tab)
    {
        if (_tabs.Count <= 1) return;
        if (!tab.IsPrivate && !tab.IsStartPage)
            _closedTabs.Push(new PrismClosedTabRecord { Url = tab.Url, Title = tab.Title, Domain = tab.Domain });
        ReleaseTabWebView(tab);
        _tabs.Remove(tab);
        if (_activeTab == tab) SwitchToTab(_tabs[^1]);
        else RenderTabs();
    }

    private void HibernateTabInternal(PrismTabState tab)
    {
        ReleaseTabWebView(tab);
        tab.IsHibernated = true;
        if (_activeTab == tab)
        {
            WebHostBorder.Child = StartPagePanel;
            MountSideStudioHost();
            UpdateWebViewModalAirspace();
        }
    }

    private void ReleaseTabWebView(PrismTabState tab)
    {
        if (!_tabWebViews.TryGetValue(tab.Id, out var wv)) return;
        if (tab.IsPrivate)
        {
            try { _ = wv.InvokeScript("try{localStorage.clear();sessionStorage.clear();}catch(e){}"); } catch { }
        }
        if (ReferenceEquals(WebHostBorder.Child, wv))
            WebHostBorder.Child = StartPagePanel;
        _tabWebViews.Remove(tab.Id);
        _webViewLru.Remove(tab.Id);
    }

    private void ReopenClosedTab()
    {
        if (_closedTabs.Count == 0) return;
        var rec = _closedTabs.Pop();
        var tab = new PrismTabState { Title = rec.Title, Url = rec.Url, Domain = rec.Domain };
        _tabs.Add(tab);
        SwitchToTab(tab);
        ShowToast($"Reopened {rec.Title}");
    }

    private void SwitchToTab(PrismTabState tab)
    {
        _activeTab = tab;
        tab.IsHibernated = false;
        tab.LastAccessedEpochMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        _suppressSuggestions = true;
        OmniboxBox.Text = tab.IsStartPage ? "" : tab.Url;
        _suppressSuggestions = false;
        SuggestionsPopup.IsVisible = false;
        UpdateUrlModeBadge();
        RenderTabs();
        UpdateCompactChrome();

        if (tab.IsStartPage)
        {
            WebHostBorder.Child = StartPagePanel;
            CoPilotContextTitle.Text = "Start Page";
            MountSideStudioHost();
            UpdateWebViewModalAirspace();
            _ = CheckClipboardForUrlAsync();
            _ = RefreshRecentHistoryAsync();
        }
        else if (tab.IsReaderMode)
        {
            _ = RenderReaderModeForActiveTabAsync();
        }
        else if (_tabWebViews.TryGetValue(tab.Id, out var existingWv))
        {
            TouchWebViewLru(tab.Id);
            WebHostBorder.Child = existingWv;
            MountSideStudioHost();
            UpdateWebViewModalAirspace();
            CoPilotContextTitle.Text = $"{tab.Title} ({tab.Domain})";
        }
        else
        {
            var wv = EnsureWebViewForTab(tab);
            if (wv != null && Uri.TryCreate(tab.Url, UriKind.Absolute, out var uri))
            {
                WebHostBorder.Child = wv;
                if (wv.Source?.ToString() != uri.ToString())
                    wv.Source = uri;
            }
            MountSideStudioHost();
            UpdateWebViewModalAirspace();
            CoPilotContextTitle.Text = $"{tab.Title} ({tab.Domain})";
        }
        _ = UpdateSavedBookmarkIconAsync();
    }

    // ── Navigation, Reader Mode & Live Page Context ───────────────────────────

    private void NavigateActiveTab(string rawInput)
    {
        var resolved = PrismSearchEngineHelper.ResolveOmniboxInput(rawInput, _searchEngine);
        if (string.IsNullOrWhiteSpace(resolved) || _activeTab == null) return;

        SuggestionsPopup.IsVisible = false;
        _activeTab.Url = resolved;
        _activeTab.IsReaderMode = false;
        _activeTab.IsHibernated = false;
        _activeTab.Domain = PrismSearchEngineHelper.ExtractCleanDomain(resolved);
        _activeTab.Title = _activeTab.Domain;
        _suppressSuggestions = true;
        OmniboxBox.Text = resolved;
        _suppressSuggestions = false;
        UpdateUrlModeBadge();
        RenderTabs();
        UpdateCompactChrome();

        var wv = EnsureWebViewForTab(_activeTab);
        if (wv != null && Uri.TryCreate(resolved, UriKind.Absolute, out var uri))
        {
            WebHostBorder.Child = wv;
            wv.Source = uri;
            StatusText.Text = $"Loading {resolved}...";
            CoPilotContextTitle.Text = $"Loading {_activeTab.Domain}...";
        }
        MountSideStudioHost();
        UpdateWebViewModalAirspace();
    }

    private void TouchWebViewLru(string tabId)
    {
        _webViewLru.Remove(tabId);
        _webViewLru.Add(tabId);
    }

    private NativeWebView? EnsureWebViewForTab(PrismTabState tab)
    {
        if (_tabWebViews.TryGetValue(tab.Id, out var existing))
        {
            TouchWebViewLru(tab.Id);
            return existing;
        }

        // Enforce LRU live WebView cap by hibernating oldest non-active tab
        while (_tabWebViews.Count >= PrismTabState.DefaultMaxLiveWebViews && _webViewLru.Count > 0)
        {
            var candidateId = _webViewLru.FirstOrDefault(id => id != tab.Id && id != _activeTab?.Id);
            if (string.IsNullOrEmpty(candidateId)) break;
            var oldTab = _tabs.FirstOrDefault(t => t.Id == candidateId);
            if (oldTab != null) HibernateTabInternal(oldTab);
            else { _tabWebViews.Remove(candidateId); _webViewLru.Remove(candidateId); }
        }

        try
        {
            var wv = new NativeWebView();
            wv.NewWindowRequested += (_, args) =>
            {
                var target = args.Request?.ToString() ?? "";
                if (target.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                {
                    args.Handled = true;
                    Dispatcher.UIThread.Post(() => CreateNewTab(isPrivate: tab.IsPrivate, url: target));
                }
            };
            wv.NavigationCompleted += async (_, args) =>
            {
                if (tab.IsReaderMode) return;
                var curUrl = wv.Source?.ToString() ?? tab.Url;
                if (string.IsNullOrWhiteSpace(curUrl) || curUrl.StartsWith("about:", StringComparison.OrdinalIgnoreCase)) return;

                string pageTitle = tab.Domain;
                if (args.IsSuccess)
                {
                    try
                    {
                        var rawTitle = await wv.InvokeScript("document.title");
                        var cleanTitle = UnquoteJsString(rawTitle);
                        if (!string.IsNullOrWhiteSpace(cleanTitle)) pageTitle = cleanTitle;
                    }
                    catch { }
                }

                Dispatcher.UIThread.Post(() =>
                {
                    tab.Url = curUrl;
                    tab.Domain = PrismSearchEngineHelper.ExtractCleanDomain(curUrl);
                    tab.Title = string.IsNullOrWhiteSpace(pageTitle) ? tab.Domain : pageTitle;
                    if (_activeTab == tab)
                    {
                        _suppressSuggestions = true;
                        OmniboxBox.Text = curUrl;
                        _suppressSuggestions = false;
                        CoPilotContextTitle.Text = tab.Title;
                        UpdateUrlModeBadge();
                        WebViewStatus = args.IsSuccess ? $"Loaded OK ({tab.Domain})" : $"Navigation warning ({tab.Domain})";
                        StatusText.Text = WebViewStatus;
                    }
                    RenderTabs();
                });

                if (args.IsSuccess && !tab.IsPrivate)
                    await _prism.RecordHistoryVisitAsync(curUrl, pageTitle);
                if (_activeTab == tab)
                    await UpdateSavedBookmarkIconAsync();
            };

            _tabWebViews[tab.Id] = wv;
            TouchWebViewLru(tab.Id);
            WebViewStatus = $"Mounted NativeWebView ({_tabWebViews.Count} live)";
            return wv;
        }
        catch (Exception ex)
        {
            WebViewStatus = $"Mount FAILED: {ex.GetType().Name}: {ex.Message}";
            StatusText.Text = WebViewStatus;
            WaylandHintText.IsVisible = true;
            WaylandHintText.Text = $"{WebViewStatus}\nTry ./run.sh (X11/XWayland) or install libwebkit2gtk-4.1-0.";
            WebHostBorder.Child = StartPagePanel;
            return null;
        }
    }

    private async Task RenderReaderModeForActiveTabAsync()
    {
        if (_activeTab == null || _activeTab.IsStartPage) return;
        var tab = _activeTab;

        ShowToast("Entering Reader Mode...");
        var item = new RssItem { Title = tab.Title, Link = tab.Url, PublicationName = tab.Domain, PublishDate = DateTime.Now };
        var extracted = await _reader.ExtractArticleAsync(item);
        var settings = LinuxSettingsService.Load();

        bool forceNativeBlocks = SpikeLaunchContext.UseWayland && OperatingSystem.IsLinux();
        var wv = forceNativeBlocks ? null : EnsureWebViewForTab(tab);
        if (wv != null)
        {
            var html = _reader.GenerateReaderHtml(extracted, settings.NewsReaderTheme, settings.NewsReaderFontScale, _skin);
            Uri.TryCreate(tab.Url, UriKind.Absolute, out var baseUri);
            WebHostBorder.Child = wv;
            wv.NavigateToString(html, baseUri);
        }
        else
        {
            WebHostBorder.Child = BuildNativeReaderBlocksView(extracted, settings.NewsReaderTheme, settings.NewsReaderFontScale);
        }
        MountSideStudioHost();
        UpdateWebViewModalAirspace();
        UpdateUrlModeBadge();
        RenderTabs();
        UpdateCompactChrome();
    }

    private ScrollViewer BuildNativeReaderBlocksView(ExtractedArticle article, string theme, double fontScale)
    {
        bool isSepia = !_skin.IsLcars() && string.Equals(theme, "sepia", StringComparison.OrdinalIgnoreCase);
        var fg = new SolidColorBrush(Color.Parse(isSepia ? "#1A1A1A" : "#E4E2EC"));
        var muted = new SolidColorBrush(Color.Parse(isSepia ? "#5E574D" : "#A0A6B8"));
        var stack = new StackPanel { MaxWidth = 760, Margin = new Thickness(32, 28, 32, 48), Spacing = 14 };
        stack.Children.Add(new TextBlock { Text = article.Title, FontSize = 26 * fontScale, FontWeight = FontWeight.Bold, Foreground = fg, TextWrapping = TextWrapping.Wrap });
        stack.Children.Add(new TextBlock { Text = $"{article.PublicationName} · {article.ReadingMinutes} min read · Native Reader", FontSize = 12, Foreground = muted });

        if (!string.IsNullOrWhiteSpace(article.HeroImageUrl))
        {
            var hero = new Border { CornerRadius = new CornerRadius(12), ClipToBounds = true, IsVisible = false };
            stack.Children.Add(hero);
            var hUrl = article.HeroImageUrl;
            _ = Task.Run(async () =>
            {
                var bmp = await _reader.TryFetchBitmapAsync(hUrl).ConfigureAwait(false);
                if (bmp != null) Dispatcher.UIThread.Post(() => { hero.Child = new Image { Source = bmp, Stretch = Stretch.UniformToFill, MaxHeight = 320 }; hero.IsVisible = true; });
            });
        }

        foreach (var b in article.Blocks)
        {
            switch (b.Kind)
            {
                case ArticleBlockKind.Heading2:
                    stack.Children.Add(new TextBlock { Text = b.Text, FontSize = 20 * fontScale, FontWeight = FontWeight.Bold, Foreground = fg, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) });
                    break;
                case ArticleBlockKind.Heading3:
                    stack.Children.Add(new TextBlock { Text = b.Text, FontSize = 17 * fontScale, FontWeight = FontWeight.SemiBold, Foreground = fg, TextWrapping = TextWrapping.Wrap });
                    break;
                case ArticleBlockKind.Blockquote:
                    stack.Children.Add(new Border { BorderBrush = new SolidColorBrush(Color.Parse("#00E5FF")), BorderThickness = new Thickness(3, 0, 0, 0), Padding = new Thickness(14, 6), Child = new TextBlock { Text = b.Text, FontSize = 15.5 * fontScale, FontStyle = FontStyle.Italic, Foreground = fg, TextWrapping = TextWrapping.Wrap } });
                    break;
                case ArticleBlockKind.ListItem:
                    stack.Children.Add(new TextBlock { Text = $"•  {b.Text}", FontSize = 15.5 * fontScale, Foreground = fg, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(12, 0, 0, 0) });
                    break;
                case ArticleBlockKind.CodeBlock:
                    stack.Children.Add(new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(12), Background = new SolidColorBrush(Color.Parse(isSepia ? "#E2D8C7" : "#120D1A")), Child = new TextBlock { Text = b.Text, FontFamily = new FontFamily("monospace"), FontSize = 13 * fontScale, Foreground = fg, TextWrapping = TextWrapping.Wrap } });
                    break;
                case ArticleBlockKind.Divider:
                    stack.Children.Add(new Border { Height = 1, Background = new SolidColorBrush(Color.Parse("#22FFFFFF")), Margin = new Thickness(0, 10) });
                    break;
                case ArticleBlockKind.Image when !string.IsNullOrWhiteSpace(b.ImageUrl):
                    var imgHolder = new Border { CornerRadius = new CornerRadius(10), ClipToBounds = true, IsVisible = false };
                    stack.Children.Add(imgHolder);
                    var iUrl = b.ImageUrl;
                    _ = Task.Run(async () =>
                    {
                        var bmp = await _reader.TryFetchBitmapAsync(iUrl).ConfigureAwait(false);
                        if (bmp != null) Dispatcher.UIThread.Post(() => { imgHolder.Child = new Image { Source = bmp, Stretch = Stretch.Uniform, MaxHeight = 400 }; imgHolder.IsVisible = true; });
                    });
                    break;
                default:
                    if (!string.IsNullOrWhiteSpace(b.Text))
                        stack.Children.Add(new TextBlock { Text = b.Text, FontSize = 16 * fontScale, Foreground = fg, TextWrapping = TextWrapping.Wrap, LineHeight = 25 * fontScale });
                    break;
            }
        }
        return new ScrollViewer { Background = new SolidColorBrush(Color.Parse(_skin.IsLcars() ? "#000000" : (isSepia ? "#EDE5D9" : "#1A1423"))), Content = stack };
    }

    private async Task<(string Title, string Selection, string Body)> ExtractLivePageContextAsync()
    {
        string title = _activeTab?.Title ?? "";
        string sel = "";
        string body = _lastPageBodyText;

        var wv = ActiveWebView;
        if (wv != null && _activeTab != null && !_activeTab.IsStartPage)
        {
            try
            {
                const string js = "(function(){var s=window.getSelection?window.getSelection().toString():'';var t=document.body?(document.body.innerText||''):'';return JSON.stringify({title:document.title||'',selection:s.slice(0,2500),body:t.slice(0,6000)});})()";
                var raw = await wv.InvokeScript(js);
                var json = UnquoteJsString(raw);
                if (!string.IsNullOrWhiteSpace(json) && json.TrimStart().StartsWith('{'))
                {
                    using var doc = JsonDocument.Parse(json);
                    if (doc.RootElement.TryGetProperty("title", out var te)) title = te.GetString() ?? title;
                    if (doc.RootElement.TryGetProperty("selection", out var se)) sel = se.GetString() ?? "";
                    if (doc.RootElement.TryGetProperty("body", out var be)) body = be.GetString() ?? "";
                }
            }
            catch { }
        }
        _lastPageSelection = sel;
        _lastPageBodyText = body;
        if (!string.IsNullOrWhiteSpace(title))
            CoPilotContextTitle.Text = !string.IsNullOrWhiteSpace(sel) ? $"Selection ({sel.Length} ch) · {title}" : $"{title} ({Math.Max(1, body.Length / 1000)}k ch)";
        return (title, sel, body);
    }

    private async Task ApplyZoomAsync()
    {
        ZoomLabelText.Text = $"{(int)Math.Round(_zoomLevel * 100)}%";
        var wv = ActiveWebView;
        if (wv != null && _activeTab != null && !_activeTab.IsStartPage)
        {
            try { await wv.InvokeScript($"document.body.style.zoom='{_zoomLevel:0.##}';"); } catch { }
        }
    }

    private void UpdateUrlModeBadge()
    {
        if (_activeTab?.IsPrivate == true)
            UrlModeBadge.Child = VectorIcons.CreateStrokeIcon(VectorIcons.Shield, 12, new SolidColorBrush(Color.Parse("#D08AFF")), 2.0);
        else if (_activeTab?.IsReaderMode == true)
            UrlModeBadge.Child = VectorIcons.CreateStrokeIcon(VectorIcons.BookOpen, 12, new SolidColorBrush(Color.Parse("#00E5FF")), 2.0);
        else
            UrlModeBadge.Child = VectorIcons.CreateStrokeIcon(VectorIcons.Lock, 11.5, new SolidColorBrush(Color.Parse("#30D158")), 1.9);
    }

    private void UpdateSearchEngineChrome()
    {
        SearchEngineBadgeBtn.Content = _searchEngine switch
        {
            PrismSearchEngine.DuckDuckGo => "DDG",
            PrismSearchEngine.Brave => "BRV",
            PrismSearchEngine.Perplexity => "AI",
            _ => "G"
        };
        RenderStartEngineChips();
    }

    private async Task UpdateSavedBookmarkIconAsync()
    {
        bool saved = _activeTab != null && !_activeTab.IsStartPage && await _prism.IsUrlSavedInVaultAsync(_activeTab.Url);
        Dispatcher.UIThread.Post(() =>
        {
            SaveBookmarkBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Bookmark, 13, new SolidColorBrush(Color.Parse(saved ? "#00E5FF" : "#B0C4D8")), saved ? 2.4 : 1.9);
        });
    }

    // ── Side Studio Host (Docked / Floating) ──────────────────────────────────

    private void MountSideStudioHost()
    {
        if (SideStudioInner.Parent is Border oldBorder) oldBorder.Child = null;
        else if (SideStudioInner.Parent is Panel oldPanel) oldPanel.Children.Remove(SideStudioInner);

        if (!_sideStudioOpen)
        {
            DockedStudioHost.IsVisible = false;
            FloatingStudioHost.IsVisible = false;
            SideStudioInner.IsVisible = false;
            WebHostBorder.Margin = new Thickness(0);
            return;
        }
        SideStudioInner.IsVisible = true;
        if (_sideStudioFloating)
        {
            DockedStudioHost.IsVisible = false;
            FloatingStudioHost.Child = SideStudioInner;
            FloatingStudioHost.IsVisible = true;
            // X11 NativeWebView airspace guard: avoid painting native surface over floating studio
            WebHostBorder.Margin = ActiveWebView != null && WebHostBorder.Child == ActiveWebView
                ? new Thickness(0, 0, 376, 0)
                : new Thickness(0);
        }
        else
        {
            FloatingStudioHost.IsVisible = false;
            DockedStudioHost.Child = SideStudioInner;
            DockedStudioHost.IsVisible = true;
            WebHostBorder.Margin = new Thickness(0);
        }
    }

    private void UpdateWebViewModalAirspace()
    {
        var wv = ActiveWebView;
        bool anyModal = HistoryModal.IsVisible || TrashModal.IsVisible || FolderModal.IsVisible
                        || ClipEditorModal.IsVisible || AddPinModal.IsVisible
                        || SuggestionsPopup.IsVisible || _externalOverlayActive;
        if (wv != null)
            wv.IsVisible = !anyModal;
        if (_sideStudioOpen && _sideStudioFloating && wv != null && ReferenceEquals(WebHostBorder.Child, wv) && !anyModal)
            WebHostBorder.Margin = new Thickness(0, 0, 376, 0);
        else
            WebHostBorder.Margin = new Thickness(0);
    }

    private void UpdateStudioTabButtons()
    {
        bool cp = _studioTab == "copilot";
        bool isLcars = _skin.IsLcars();
        var lp = LcarsPalette.ForSkin(_skin);
        if (isLcars)
        {
            StudioCoPilotTabBtn.Background = cp ? new SolidColorBrush(lp.Primary) : Brushes.Transparent;
            StudioCoPilotTabBtn.Foreground = cp ? Brushes.Black : new SolidColorBrush(lp.TextPrimary);
            StudioCoPilotTabBtn.CornerRadius = new CornerRadius(6);
            StudioVaultTabBtn.Background = !cp ? new SolidColorBrush(lp.Primary) : Brushes.Transparent;
            StudioVaultTabBtn.Foreground = !cp ? Brushes.Black : new SolidColorBrush(lp.TextPrimary);
            StudioVaultTabBtn.CornerRadius = new CornerRadius(6);
        }
        else
        {
            StudioCoPilotTabBtn.Background = new SolidColorBrush(Color.Parse(cp ? "#3D00E5FF" : "Transparent"));
            StudioCoPilotTabBtn.Foreground = cp ? Brushes.White : new SolidColorBrush(Color.Parse("#A8BDD3"));
            StudioCoPilotTabBtn.CornerRadius = new CornerRadius(9);
            StudioVaultTabBtn.Background = new SolidColorBrush(Color.Parse(!cp ? "#3D00E5FF" : "Transparent"));
            StudioVaultTabBtn.Foreground = !cp ? Brushes.White : new SolidColorBrush(Color.Parse("#A8BDD3"));
            StudioVaultTabBtn.CornerRadius = new CornerRadius(9);
        }
        CoPilotPane.IsVisible = cp;
        VaultPane.IsVisible = !cp;
    }

    // ── Start Page: Clipboard Banner, Engines, Speed Dial, History ────────────

    private async Task CheckClipboardForUrlAsync()
    {
        try
        {
            var text = (await LinuxClipboardHelper.GetTextUtf8Async(TopLevel.GetTopLevel(this)))?.Trim();
            if (!string.IsNullOrWhiteSpace(text) && Uri.TryCreate(text, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https")
            {
                _detectedClipboardUrl = text;
                ClipboardBannerText.Text = $"Copied link detected: {PrismSearchEngineHelper.ExtractCleanDomain(text)}";
                ClipboardBanner.IsVisible = true;
                return;
            }
        }
        catch { }
        ClipboardBanner.IsVisible = false;
    }

    private void RenderStartEngineChips()
    {
        StartEnginesPanel.Children.Clear();
        bool isLcars = _skin.IsLcars();
        var lp = LcarsPalette.ForSkin(_skin);
        foreach (var eng in new[] { PrismSearchEngine.Google, PrismSearchEngine.DuckDuckGo, PrismSearchEngine.Brave, PrismSearchEngine.Perplexity })
        {
            bool active = eng == _searchEngine;
            var btn = new Button
            {
                Content = isLcars ? eng.DisplayName().ToUpperInvariant() : eng.DisplayName(),
                CornerRadius = isLcars ? new CornerRadius(6) : new CornerRadius(12),
                Padding = new Thickness(12, 5),
                FontSize = 11.5,
                FontWeight = active ? FontWeight.Bold : FontWeight.Normal,
                Foreground = isLcars
                    ? (active ? Brushes.Black : new SolidColorBrush(lp.TextPrimary))
                    : (active ? Brushes.White : new SolidColorBrush(Color.Parse("#9FB3C8"))),
                Background = isLcars
                    ? new SolidColorBrush(active ? lp.Primary : lp.SurfaceElevated)
                    : new SolidColorBrush(Color.Parse(active ? "#3300E5FF" : "#12FFFFFF")),
                BorderBrush = isLcars
                    ? new SolidColorBrush(active ? lp.Primary : lp.Secondary) { Opacity = active ? 1 : 0.45 }
                    : new SolidColorBrush(Color.Parse(active ? "#7700E5FF" : "#22FFFFFF")),
                BorderThickness = new Thickness(1)
            };
            btn.Click += (_, _) =>
            {
                _searchEngine = eng;
                LinuxSettingsService.Update(s => s.PrismSearchEngine = eng.ToId());
                UpdateSearchEngineChrome();
            };
            StartEnginesPanel.Children.Add(btn);
        }
    }

    private static (string Hex, string Monogram) ResolveBrandBadge(string title, string domain)
    {
        var d = (domain ?? "").ToLowerInvariant();
        if (d.Contains("github.com")) return ("#8B949E", "GH");
        if (d.Contains("news.ycombinator.com")) return ("#FF6600", "HN");
        if (d.Contains("substack.com")) return ("#FF6719", "SS");
        if (d.Contains("medium.com")) return ("#10B981", "Me");
        if (d.Contains("perplexity.ai")) return ("#20B2AA", "Px");
        if (d.Contains("wikipedia.org")) return ("#94A3B8", "W");

        string[] palette = ["#00E5FF", "#4A9EFF", "#AF52DE", "#00E676", "#FF9500", "#FF2D55"];
        int hash = Math.Abs(d.GetHashCode());
        var words = (title ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        string mono = words.Length >= 2
            ? $"{char.ToUpperInvariant(words[0][0])}{char.ToUpperInvariant(words[1][0])}"
            : (string.IsNullOrWhiteSpace(title) ? "W" : title[..Math.Min(2, title.Length)].ToUpperInvariant());
        return (palette[hash % palette.Length], mono);
    }

    private async Task RefreshPinsAsync()
    {
        PinnedSitesPanel.Children.Clear();
        bool isLcars = _skin.IsLcars();
        var lp = LcarsPalette.ForSkin(_skin);
        var pins = await _prism.GetPinnedSitesAsync();
        foreach (var pin in pins)
        {
            var (hex, mono) = ResolveBrandBadge(pin.Title, pin.Domain);
            var col = isLcars ? lp.Primary : Color.Parse(hex);
            var iconHost = new Border
            {
                Width = 38,
                Height = 38,
                CornerRadius = isLcars ? new CornerRadius(7) : new CornerRadius(11),
                ClipToBounds = true,
                Background = new SolidColorBrush(col) { Opacity = 0.2 },
                BorderBrush = new SolidColorBrush(col) { Opacity = 0.55 },
                BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Center,
                Child = new TextBlock
                {
                    Text = mono,
                    FontSize = mono.Length == 1 ? 16 : 13.5,
                    FontWeight = FontWeight.Bold,
                    Foreground = Brushes.White,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            _ = Task.Run(async () =>
            {
                var bmp = await _reader.TryFetchBitmapAsync(pin.ResolvedFaviconUrl);
                // Keep crisp vector monogram unless favicon is reasonably high resolution
                if (bmp != null && bmp.PixelSize.Width >= 24 && bmp.PixelSize.Height >= 24)
                {
                    Dispatcher.UIThread.Post(() =>
                    {
                        var img = new Image { Source = bmp, Width = 24, Height = 24, Stretch = Stretch.Uniform };
                        RenderOptions.SetBitmapInterpolationMode(img, BitmapInterpolationMode.HighQuality);
                        iconHost.Child = new Border
                        {
                            CornerRadius = new CornerRadius(5),
                            ClipToBounds = true,
                            HorizontalAlignment = HorizontalAlignment.Center,
                            VerticalAlignment = VerticalAlignment.Center,
                            Child = img
                        };
                    });
                }
            });

            var unpinBtn = new Button
            {
                Content = "×",
                Opacity = 0.45,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(4, 0),
                FontSize = 11.5,
                Foreground = new SolidColorBrush(Color.Parse("#AAFFFFFF")),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top
            };
            unpinBtn.Click += async (_, e) => { e.Handled = true; await _prism.RemovePinnedSiteAsync(pin.Id); ShowToast($"Unpinned {pin.Title}"); };

            var card = new Button
            {
                Width = 136,
                Margin = new Thickness(5),
                Padding = new Thickness(10, 11),
                CornerRadius = isLcars ? new CornerRadius(2, 10, 10, 2) : new CornerRadius(14),
                Background = isLcars ? new SolidColorBrush(lp.SurfaceElevated) : new SolidColorBrush(Color.Parse("#14FFFFFF")),
                BorderBrush = isLcars ? new SolidColorBrush(lp.Primary) { Opacity = 0.7 } : new SolidColorBrush(Color.Parse("#24FFFFFF")),
                BorderThickness = isLcars ? new Thickness(3, 1, 1, 1) : new Thickness(1),
                Content = new Grid
                {
                    Children =
                    {
                        unpinBtn,
                        new StackPanel
                        {
                            Spacing = 6,
                            HorizontalAlignment = HorizontalAlignment.Center,
                            Children =
                            {
                                iconHost,
                                new TextBlock { Text = isLcars ? pin.Title.ToUpperInvariant() : pin.Title, FontSize = 12, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis },
                                new TextBlock { Text = pin.Domain, FontSize = 9.5, Foreground = new SolidColorBrush(Color.Parse("#8AA0B8")), HorizontalAlignment = HorizontalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis }
                            }
                        }
                    }
                }
            };
            card.Click += (_, _) => NavigateActiveTab(pin.Url);
            PinnedSitesPanel.Children.Add(card);
        }
    }

    private async Task RefreshRecentHistoryAsync()
    {
        var items = await _prism.GetHistoryAsync(limit: 6);
        RecentHistoryPanel.Children.Clear();
        RecentHistorySection.IsVisible = items.Count > 0;
        foreach (var h in items)
        {
            var pill = new Button
            {
                Margin = new Thickness(0, 0, 8, 8),
                Padding = new Thickness(11, 7),
                CornerRadius = new CornerRadius(11),
                Background = new SolidColorBrush(Color.Parse("#12FFFFFF")),
                BorderBrush = new SolidColorBrush(Color.Parse("#20FFFFFF")),
                BorderThickness = new Thickness(1),
                Content = new StackPanel
                {
                    Spacing = 1,
                    MaxWidth = 200,
                    Children =
                    {
                        new TextBlock { Text = h.Title, FontSize = 12, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis },
                        new TextBlock { Text = h.Domain, FontSize = 10, Foreground = new SolidColorBrush(Color.Parse("#8AA0B8")) }
                    }
                }
            };
            pill.Click += (_, _) => NavigateActiveTab(h.Url);
            RecentHistoryPanel.Children.Add(pill);
        }
    }

    // ── Vault: Folders, Filters, Tags, Bulk Delete, Editor & Trash ────────────

    private async Task RefreshVaultAsync()
    {
        _folders = await _prism.GetFoldersAsync();
        var clips = await _prism.GetClipsAsync(_vaultFilter, VaultSearchBox.Text, _vaultFolderId, _vaultTagFilter);
        var allClips = await _prism.GetClipsAsync();
        StudioVaultTabBtn.Content = allClips.Count > 0 ? $"Vault ({allClips.Count})" : "Vault";

        // Folders strip
        VaultFoldersStrip.Children.Clear();
        VaultFoldersStrip.Children.Add(MakeFolderChip("__all__", "All", "#00E5FF", null));
        VaultFoldersStrip.Children.Add(MakeFolderChip("__unfiled__", "Unfiled", "#8AA0B8", null));
        foreach (var f in _folders)
            VaultFoldersStrip.Children.Add(MakeFolderChip(f.Id, f.Name, f.ColorHex, f));
        var addFolder = new Button
        {
            Content = "+ Folder",
            CornerRadius = new CornerRadius(9),
            Padding = new Thickness(9, 4),
            FontSize = 11,
            Background = new SolidColorBrush(Color.Parse("#1AFFFFFF")),
            Foreground = new SolidColorBrush(Color.Parse("#C8F7FF"))
        };
        addFolder.Click += (_, _) => OpenFolderModal(null);
        VaultFoldersStrip.Children.Add(addFolder);

        // Dynamic tag filter chips
        VaultTagsPanel.Children.Clear();
        var tags = allClips.SelectMany(c => c.Tags).Distinct(StringComparer.OrdinalIgnoreCase).Take(8).ToList();
        foreach (var tag in tags)
        {
            bool active = string.Equals(_vaultTagFilter, tag, StringComparison.OrdinalIgnoreCase);
            var tb = new Button
            {
                Content = $"#{tag}",
                Margin = new Thickness(0, 0, 4, 4),
                Padding = new Thickness(7, 2),
                CornerRadius = new CornerRadius(8),
                FontSize = 10.5,
                Background = new SolidColorBrush(Color.Parse(active ? "#4400E5FF" : "#12FFFFFF")),
                Foreground = active ? Brushes.White : new SolidColorBrush(Color.Parse("#9FB3C8"))
            };
            tb.Click += (_, _) => { _vaultTagFilter = active ? null : tag; _ = RefreshVaultAsync(); };
            VaultTagsPanel.Children.Add(tb);
        }

        // Bulk bar
        BulkActionBar.IsVisible = _bulkMode;
        BulkCountText.Text = $"{_selectedClipIds.Count} selected";

        VaultListPanel.Children.Clear();
        foreach (var clip in clips)
            VaultListPanel.Children.Add(BuildVaultClipCard(clip));
    }

    private Button MakeFolderChip(string id, string label, string hex, PrismFolder? editable)
    {
        bool active = string.Equals(_vaultFolderId, id, StringComparison.OrdinalIgnoreCase);
        var sp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, VerticalAlignment = VerticalAlignment.Center };
        var dotColor = Color.TryParse(hex, out var parsedDot) ? parsedDot : Color.Parse("#0A84FF");
        sp.Children.Add(new Ellipse { Width = 7, Height = 7, Fill = new SolidColorBrush(dotColor) });
        sp.Children.Add(new TextBlock { Text = label, FontSize = 11, FontWeight = active ? FontWeight.Bold : FontWeight.Normal, Foreground = Brushes.White });
        var btn = new Button
        {
            Content = sp,
            CornerRadius = new CornerRadius(9),
            Padding = new Thickness(9, 4),
            Background = new SolidColorBrush(Color.Parse(active ? "#3300E5FF" : "#14FFFFFF")),
            BorderBrush = new SolidColorBrush(Color.Parse(active ? "#7700E5FF" : "#20FFFFFF")),
            BorderThickness = new Thickness(1)
        };
        btn.Click += (_, _) => { _vaultFolderId = id; _ = RefreshVaultAsync(); };
        if (editable != null)
        {
            var cm = new ContextMenu();
            var edit = new MenuItem { Header = "Rename / Color..." };
            edit.Click += (_, _) => OpenFolderModal(editable);
            cm.Items.Add(edit);
            btn.ContextMenu = cm;
        }
        return btn;
    }

    private void RenderVaultTypeFilters()
    {
        VaultTypeFiltersPanel.Children.Clear();
        foreach (var (key, label) in new[] { ("all", "All"), ("link", "Links"), ("quote", "Quotes"), ("ai_summary", "AI Notes"), ("favorites", "★ Fav") })
        {
            bool active = _vaultFilter == key;
            var btn = new Button
            {
                Content = label,
                Margin = new Thickness(0, 0, 5, 4),
                Padding = new Thickness(9, 4),
                CornerRadius = new CornerRadius(9),
                FontSize = 11,
                Foreground = active ? Brushes.White : new SolidColorBrush(Color.Parse("#A8BDD3")),
                Background = new SolidColorBrush(Color.Parse(active ? "#3300E5FF" : "#12FFFFFF")),
                BorderBrush = new SolidColorBrush(Color.Parse(active ? "#6600E5FF" : "#1EFFFFFF")),
                BorderThickness = new Thickness(1)
            };
            btn.Click += (_, _) => { _vaultFilter = key; RenderVaultTypeFilters(); _ = RefreshVaultAsync(); };
            VaultTypeFiltersPanel.Children.Add(btn);
        }
    }

    private Border BuildVaultClipCard(PrismClip clip)
    {
        var stack = new StackPanel { Spacing = 5 };
        var top = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
        if (_bulkMode)
        {
            var cb = new CheckBox { IsChecked = _selectedClipIds.Contains(clip.Id), Margin = new Thickness(0, 0, 6, 0) };
            cb.IsCheckedChanged += (_, _) =>
            {
                if (cb.IsChecked == true) _selectedClipIds.Add(clip.Id);
                else _selectedClipIds.Remove(clip.Id);
                BulkCountText.Text = $"{_selectedClipIds.Count} selected";
            };
            Grid.SetColumn(cb, 0);
            top.Children.Add(cb);
        }

        var meta = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        meta.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(5),
            Padding = new Thickness(5, 1),
            Background = new SolidColorBrush(Color.Parse("#2200E5FF")),
            Child = new TextBlock { Text = clip.TypeBadge, FontSize = 9.5, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse("#9BEFFF")) }
        });
        meta.Children.Add(new TextBlock { Text = clip.Domain, FontSize = 10.5, Foreground = new SolidColorBrush(Color.Parse("#8AA0B8")) });
        Grid.SetColumn(meta, 1);
        top.Children.Add(meta);

        var favBtn = new Button
        {
            Content = VectorIcons.CreateStrokeIcon(VectorIcons.Star, 11.5, new SolidColorBrush(Color.Parse(clip.IsFavorite ? "#FFCC00" : "#6E859E")), clip.IsFavorite ? 2.3 : 1.7),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(4, 2)
        };
        favBtn.Click += async (_, _) => await _prism.ToggleFavoriteAsync(clip.Id);
        Grid.SetColumn(favBtn, 2);
        top.Children.Add(favBtn);
        stack.Children.Add(top);

        stack.Children.Add(new TextBlock { Text = clip.Title, FontSize = 12.5, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap });
        if (!string.IsNullOrWhiteSpace(clip.UserNote))
            stack.Children.Add(new TextBlock { Text = clip.UserNote, FontSize = 11, FontStyle = FontStyle.Italic, Foreground = new SolidColorBrush(Color.Parse("#A8C5E2")), TextWrapping = TextWrapping.Wrap, MaxLines = 2 });
        if (clip.Tags.Count > 0)
            stack.Children.Add(new TextBlock { Text = clip.TagsSummary, FontSize = 10.5, Foreground = new SolidColorBrush(Color.Parse("#7FB5FF")) });

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, Margin = new Thickness(0, 3, 0, 0) };
        if (!string.IsNullOrWhiteSpace(clip.SourceUrl))
        {
            var open = MakeMiniChip("Open");
            open.Click += (_, _) => NavigateActiveTab(clip.SourceUrl);
            actions.Children.Add(open);
        }
        var edit = MakeMiniChip("Edit");
        edit.Click += (_, _) => OpenClipEditor(clip);
        var td = MakeMiniChip("→ TagDoS");
        td.Click += (_, _) => SendToTagdosRequested?.Invoke(clip.Title, clip.SourceUrl);
        var po = MakeMiniChip("→ Poesis");
        po.Click += (_, _) => SendToPoesisRequested?.Invoke(clip.Title, $"{clip.ContentText}\n\n{clip.UserNote}\n{clip.SourceUrl}".Trim());
        var del = MakeMiniChip("Trash");
        del.Click += async (_, _) => { await _prism.DeleteClipAsync(clip.Id); ShowToast("Moved clip to Trash"); };
        actions.Children.Add(edit);
        actions.Children.Add(td);
        actions.Children.Add(po);
        actions.Children.Add(del);
        stack.Children.Add(actions);

        return new Border
        {
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(11, 9),
            Background = new SolidColorBrush(Color.Parse("#14FFFFFF")),
            BorderBrush = new SolidColorBrush(Color.Parse("#22FFFFFF")),
            BorderThickness = new Thickness(1),
            Child = stack
        };
    }

    // ── Co-Pilot Actions ──────────────────────────────────────────────────────

    private async Task ExecuteCoPilotAsync(PrismCoPilotAction action, string customPrompt = "")
    {
        _sideStudioOpen = true;
        _studioTab = "copilot";
        MountSideStudioHost();
        UpdateStudioTabButtons();

        var ctx = await ExtractLivePageContextAsync();
        ShowToast("Co-Pilot analyzing page...");
        var turn = await _prism.RunCoPilotAsync(action, ctx.Title, _activeTab?.Url ?? "", customPrompt, ctx.Body, ctx.Selection);

        var card = new StackPanel { Spacing = 6 };
        card.Children.Add(new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(1, GridUnitType.Star), new ColumnDefinition(GridLength.Auto) },
            Children =
            {
                SetCol(new TextBlock { Text = turn.Prompt, FontSize = 11.5, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse("#7FB5FF")), TextWrapping = TextWrapping.Wrap }, 0),
                SetCol(new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(6, 2), Background = new SolidColorBrush(Color.Parse("#2200E5FF")), Child = new TextBlock { Text = turn.EngineBadge, FontSize = 9.5, Foreground = Brushes.White } }, 1)
            }
        });
        card.Children.Add(new TextBlock { Text = turn.ResponseMarkdown, FontSize = 12, Foreground = new SolidColorBrush(Color.Parse("#E4EEF8")), TextWrapping = TextWrapping.Wrap, LineHeight = 18 });

        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5 };
        var copy = MakeMiniChip("Copy");
        copy.Click += async (_, _) =>
        {
            await LinuxClipboardHelper.SetTextUtf8Async(TopLevel.GetTopLevel(this), turn.ResponseMarkdown);
            ShowToast("Copied response");
        };
        var save = MakeMiniChip("Save Vault");
        save.Click += async (_, _) =>
        {
            await _prism.SaveClipAsync(turn.SourceUrl, $"AI: {turn.PageTitle}", PrismClipType.AiSummary, turn.ResponseMarkdown, turn.Prompt);
            ShowToast("Saved AI note to Vault");
        };
        var td = MakeMiniChip("→ TagDoS");
        td.Click += (_, _) => SendToTagdosRequested?.Invoke($"Prism: {turn.PageTitle}", turn.ResponseMarkdown);
        var po = MakeMiniChip("→ Poesis");
        po.Click += (_, _) => SendToPoesisRequested?.Invoke(turn.PageTitle, turn.ResponseMarkdown);
        row.Children.Add(copy); row.Children.Add(save); row.Children.Add(td); row.Children.Add(po);
        card.Children.Add(row);

        CoPilotTurnsPanel.Children.Insert(0, new Border
        {
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(12),
            Background = new SolidColorBrush(Color.Parse("#14FFFFFF")),
            BorderBrush = new SolidColorBrush(Color.Parse("#24FFFFFF")),
            BorderThickness = new Thickness(1),
            Child = card
        });
    }

    // ── Event Handlers ────────────────────────────────────────────────────────

    private void OnBackToDashboardClick(object? sender, RoutedEventArgs e) => NavigateBackRequested?.Invoke();
    private void OnNewTabClick(object? sender, RoutedEventArgs e) => CreateNewTab(isPrivate: false);
    private void OnNewPrivateTabClick(object? sender, RoutedEventArgs e) => CreateNewTab(isPrivate: true);
    private void OnReopenClosedTabClick(object? sender, RoutedEventArgs e) => ReopenClosedTab();

    private void OnToggleTabLayoutClick(object? sender, RoutedEventArgs e)
    {
        _verticalTabs = !_verticalTabs;
        LinuxSettingsService.Update(s => s.PrismVerticalTabs = _verticalTabs);
        ApplyTabLayoutMode();
    }

    private void OnNavBackClick(object? sender, RoutedEventArgs e) { if (ActiveWebView?.CanGoBack == true) ActiveWebView.GoBack(); }
    private void OnNavForwardClick(object? sender, RoutedEventArgs e) { if (ActiveWebView?.CanGoForward == true) ActiveWebView.GoForward(); }
    private void OnNavReloadClick(object? sender, RoutedEventArgs e) { if (_activeTab?.IsReaderMode == true) _ = RenderReaderModeForActiveTabAsync(); else ActiveWebView?.Refresh(); }

    private void OnCycleSearchEngineClick(object? sender, RoutedEventArgs e)
    {
        _searchEngine = _searchEngine switch
        {
            PrismSearchEngine.Google => PrismSearchEngine.DuckDuckGo,
            PrismSearchEngine.DuckDuckGo => PrismSearchEngine.Brave,
            PrismSearchEngine.Brave => PrismSearchEngine.Perplexity,
            _ => PrismSearchEngine.Google
        };
        LinuxSettingsService.Update(s => s.PrismSearchEngine = _searchEngine.ToId());
        UpdateSearchEngineChrome();
        ShowToast($"Search engine: {_searchEngine.DisplayName()}");
    }

    private void OnOmniboxKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { NavigateActiveTab(OmniboxBox.Text ?? ""); e.Handled = true; }
        else if (e.Key == Key.Escape) { SuggestionsPopup.IsVisible = false; UpdateWebViewModalAirspace(); }
    }

    private async void OnOmniboxTextChanged(object? sender, TextChangedEventArgs e)
    {
        if (_suppressSuggestions) return;
        var q = OmniboxBox.Text?.Trim() ?? "";
        if (q.Length < 2) { SuggestionsPopup.IsVisible = false; UpdateWebViewModalAirspace(); return; }
        var items = await _prism.GetOmniboxSuggestionsAsync(q);
        SuggestionsListPanel.Children.Clear();
        if (items.Count == 0) { SuggestionsPopup.IsVisible = false; UpdateWebViewModalAirspace(); return; }
        foreach (var s in items)
        {
            var badge = s.Source switch { PrismSuggestionSource.Pin => "PIN", PrismSuggestionSource.Vault => "VAULT", _ => "HIST" };
            var btn = new Button
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(10, 7),
                CornerRadius = new CornerRadius(9),
                Background = Brushes.Transparent,
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    Children =
                    {
                        new Border { CornerRadius = new CornerRadius(5), Padding = new Thickness(5, 1), Background = new SolidColorBrush(Color.Parse("#2200E5FF")), Child = new TextBlock { Text = badge, FontSize = 9, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse("#9BEFFF")) } },
                        new TextBlock { Text = s.Title, FontSize = 12, Foreground = Brushes.White, MaxWidth = 280, TextTrimming = TextTrimming.CharacterEllipsis },
                        new TextBlock { Text = s.Domain, FontSize = 11, Foreground = new SolidColorBrush(Color.Parse("#8AA0B8")) }
                    }
                }
            };
            btn.Click += (_, _) => NavigateActiveTab(s.Url);
            SuggestionsListPanel.Children.Add(btn);
        }
        SuggestionsPopup.IsVisible = true;
        UpdateWebViewModalAirspace();
    }

    private void OnZoomOutClick(object? sender, RoutedEventArgs e) { _zoomLevel = Math.Max(0.6, Math.Round(_zoomLevel - 0.1, 2)); _ = ApplyZoomAsync(); }
    private void OnZoomInClick(object? sender, RoutedEventArgs e) { _zoomLevel = Math.Min(2.0, Math.Round(_zoomLevel + 0.1, 2)); _ = ApplyZoomAsync(); }

    private async void OnToggleReaderModeClick(object? sender, RoutedEventArgs e)
    {
        if (_activeTab == null || _activeTab.IsStartPage) return;
        _activeTab.IsReaderMode = !_activeTab.IsReaderMode;
        if (_activeTab.IsReaderMode) await RenderReaderModeForActiveTabAsync();
        else SwitchToTab(_activeTab);
    }

    private async void OnQuickSaveToVaultClick(object? sender, RoutedEventArgs e)
    {
        if (_activeTab == null || _activeTab.IsStartPage) { ShowToast("Open a webpage first."); return; }
        await _prism.SaveClipAsync(_activeTab.Url, _activeTab.Title, PrismClipType.Link);
        ShowToast($"Saved '{_activeTab.Title}' to Vault");
    }

    private void OnToggleSideStudioClick(object? sender, RoutedEventArgs e)
    {
        _sideStudioOpen = !_sideStudioOpen;
        MountSideStudioHost();
        if (_sideStudioOpen) UpdateStudioTabButtons();
    }

    private void OnToggleDockFloatClick(object? sender, RoutedEventArgs e)
    {
        _sideStudioFloating = !_sideStudioFloating;
        LinuxSettingsService.Update(s => s.PrismSideStudioFloating = _sideStudioFloating);
        MountSideStudioHost();
    }

    private void OnToggleFocusModeClick(object? sender, RoutedEventArgs e)
    {
        _focusMode = !_focusMode;
        FullResearchModeChanged?.Invoke(_focusMode);
        ShowToast(_focusMode ? "Full-Research Focus Mode ON" : "Dual-Pane Restored");
    }

    private void OnShowCoPilotTabClick(object? sender, RoutedEventArgs e) { _studioTab = "copilot"; UpdateStudioTabButtons(); }
    private void OnShowVaultTabClick(object? sender, RoutedEventArgs e) { _studioTab = "vault"; UpdateStudioTabButtons(); _ = RefreshVaultAsync(); }
    private async void OnRefreshPageContextClick(object? sender, RoutedEventArgs e) { await ExtractLivePageContextAsync(); ShowToast("Live page context refreshed"); }
    private void OnQuickTldrClick(object? sender, RoutedEventArgs e) => _ = ExecuteCoPilotAsync(PrismCoPilotAction.TldrSummary);
    private void OnQuickTasksClick(object? sender, RoutedEventArgs e) => _ = ExecuteCoPilotAsync(PrismCoPilotAction.ExtractTasks);
    private void OnQuickFactsClick(object? sender, RoutedEventArgs e) => _ = ExecuteCoPilotAsync(PrismCoPilotAction.KeyFactsAndNumbers);
    private void OnQuickExplainClick(object? sender, RoutedEventArgs e) => _ = ExecuteCoPilotAsync(PrismCoPilotAction.ExplainSelection);
    private void OnCoPilotSendClick(object? sender, RoutedEventArgs e) { var p = CoPilotPromptBox.Text?.Trim() ?? ""; if (p.Length > 0) { CoPilotPromptBox.Text = ""; _ = ExecuteCoPilotAsync(PrismCoPilotAction.ExplainSelection, p); } }
    private void OnCoPilotPromptKeyDown(object? sender, KeyEventArgs e) { if (e.Key == Key.Enter) { OnCoPilotSendClick(sender, e); e.Handled = true; } }

    private void OnStartSearchKeyDown(object? sender, KeyEventArgs e) { if (e.Key == Key.Enter) { NavigateActiveTab(StartSearchBox.Text ?? ""); e.Handled = true; } }
    private void OnStartSearchGoClick(object? sender, RoutedEventArgs e) => NavigateActiveTab(StartSearchBox.Text ?? "");
    private void OnOpenClipboardUrlClick(object? sender, RoutedEventArgs e) { if (!string.IsNullOrWhiteSpace(_detectedClipboardUrl)) NavigateActiveTab(_detectedClipboardUrl); ClipboardBanner.IsVisible = false; }
    private void OnDismissClipboardBannerClick(object? sender, RoutedEventArgs e) => ClipboardBanner.IsVisible = false;

    private void OnVaultSearchChanged(object? sender, TextChangedEventArgs e) => _ = RefreshVaultAsync();
    private void OnToggleBulkSelectClick(object? sender, RoutedEventArgs e) { _bulkMode = !_bulkMode; _selectedClipIds.Clear(); _ = RefreshVaultAsync(); }
    private async void OnBulkDeleteConfirmClick(object? sender, RoutedEventArgs e)
    {
        foreach (var id in _selectedClipIds.ToList()) await _prism.DeleteClipAsync(id);
        _selectedClipIds.Clear();
        _bulkMode = false;
        ShowToast("Moved selected clips to Trash");
    }
    private async void OnSyncVaultClick(object? sender, RoutedEventArgs e) { await _prism.SyncWithSupabaseAsync(force: true); ShowToast("Vault synced"); }

    // Modals: History, Trash, Folder, Clip Editor, Add Pin
    private async void OnOpenHistoryClick(object? sender, RoutedEventArgs e) { await RenderHistoryModalAsync(); HistoryModal.IsVisible = true; UpdateWebViewModalAirspace(); }
    private void OnCloseHistoryClick(object? sender, RoutedEventArgs e) { HistoryModal.IsVisible = false; UpdateWebViewModalAirspace(); }
    private async void OnHistorySearchChanged(object? sender, TextChangedEventArgs e) => await RenderHistoryModalAsync();
    private async void OnClearHistoryHourClick(object? sender, RoutedEventArgs e) { await _prism.ClearHistoryAsync(PrismHistoryClearRange.LastHour); await RenderHistoryModalAsync(); }
    private async void OnClearHistoryTodayClick(object? sender, RoutedEventArgs e) { await _prism.ClearHistoryAsync(PrismHistoryClearRange.Today); await RenderHistoryModalAsync(); }
    private async void OnClearHistoryAllClick(object? sender, RoutedEventArgs e) { await _prism.ClearHistoryAsync(PrismHistoryClearRange.AllTime); await RenderHistoryModalAsync(); }

    private async Task RenderHistoryModalAsync()
    {
        HistoryListPanel.Children.Clear();
        var items = await _prism.GetHistoryAsync(HistorySearchBox.Text, 80);
        foreach (var h in items)
        {
            var btn = new Button
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(11, 8),
                CornerRadius = new CornerRadius(10),
                Background = new SolidColorBrush(Color.Parse("#12FFFFFF")),
                Content = new StackPanel
                {
                    Spacing = 2,
                    Children =
                    {
                        new TextBlock { Text = h.Title, FontSize = 12.5, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis },
                        new TextBlock { Text = $"{h.Domain} · {h.VisitCount}x · {h.LastVisitedAt.ToLocalTime():MMM d, HH:mm}", FontSize = 10.5, Foreground = new SolidColorBrush(Color.Parse("#8AA0B8")) }
                    }
                }
            };
            btn.Click += (_, _) => { HistoryModal.IsVisible = false; UpdateWebViewModalAirspace(); NavigateActiveTab(h.Url); };
            HistoryListPanel.Children.Add(btn);
        }
    }

    private async void OnOpenTrashModalClick(object? sender, RoutedEventArgs e) { await RenderTrashModalAsync(); TrashModal.IsVisible = true; UpdateWebViewModalAirspace(); }
    private void OnCloseTrashModalClick(object? sender, RoutedEventArgs e) { TrashModal.IsVisible = false; UpdateWebViewModalAirspace(); }
    private async void OnEmptyTrashClick(object? sender, RoutedEventArgs e) { await _prism.EmptyTrashAsync(); await RenderTrashModalAsync(); ShowToast("Trash emptied"); }

    private async Task RenderTrashModalAsync()
    {
        TrashListPanel.Children.Clear();
        var items = await _prism.GetDeletedClipsAsync();
        if (items.Count == 0)
        {
            TrashListPanel.Children.Add(new TextBlock { Text = "Trash is empty.", FontSize = 12.5, Foreground = new SolidColorBrush(Color.Parse("#8AA0B8")), Margin = new Thickness(4) });
            return;
        }
        foreach (var c in items)
        {
            var days = PrismTrashRetention.DaysRemaining(c.UpdatedAtUtc);
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"), ColumnSpacing = 6 };
            var info = new StackPanel { Children = { new TextBlock { Text = c.Title, FontSize = 12.5, Foreground = Brushes.White }, new TextBlock { Text = $"{c.Domain} · {days} days left", FontSize = 10.5, Foreground = new SolidColorBrush(Color.Parse("#8AA0B8")) } } };
            Grid.SetColumn(info, 0); row.Children.Add(info);
            var restore = MakeMiniChip("Restore"); restore.Click += async (_, _) => { await _prism.RestoreClipAsync(c.Id); await RenderTrashModalAsync(); };
            Grid.SetColumn(restore, 1); row.Children.Add(restore);
            var purge = MakeMiniChip("Delete"); purge.Click += async (_, _) => { await _prism.PermanentlyDeleteClipAsync(c.Id); await RenderTrashModalAsync(); };
            Grid.SetColumn(purge, 2); row.Children.Add(purge);
            TrashListPanel.Children.Add(new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(11, 8), Background = new SolidColorBrush(Color.Parse("#12FFFFFF")), Child = row });
        }
    }

    private void OpenFolderModal(PrismFolder? folder)
    {
        _editingFolder = folder;
        FolderModalTitle.Text = folder == null ? "New Folder" : "Edit Folder";
        FolderNameBox.Text = folder?.Name ?? "";
        _editingFolderColor = folder?.ColorHex ?? PrismFolder.DefaultColorHex;
        FolderDeleteBtn.IsVisible = folder != null;
        RenderFolderSwatches();
        FolderModal.IsVisible = true;
        UpdateWebViewModalAirspace();
    }

    private void RenderFolderSwatches()
    {
        FolderColorSwatches.Children.Clear();
        foreach (var hex in PrismFolder.PaletteHexes)
        {
            bool sel = string.Equals(_editingFolderColor, hex, StringComparison.OrdinalIgnoreCase);
            var swatchColor = Color.TryParse(hex, out var sc) ? sc : Color.Parse("#0A84FF");
            var btn = new Button
            {
                Width = 28,
                Height = 28,
                Margin = new Thickness(0, 0, 6, 6),
                CornerRadius = new CornerRadius(14),
                Background = new SolidColorBrush(swatchColor),
                BorderBrush = sel ? Brushes.White : Brushes.Transparent,
                BorderThickness = new Thickness(sel ? 2.5 : 0)
            };
            btn.Click += (_, _) => { _editingFolderColor = hex; RenderFolderSwatches(); };
            FolderColorSwatches.Children.Add(btn);
        }
    }

    private void OnCloseFolderModalClick(object? sender, RoutedEventArgs e) { FolderModal.IsVisible = false; UpdateWebViewModalAirspace(); }
    private async void OnSaveFolderClick(object? sender, RoutedEventArgs e)
    {
        var name = FolderNameBox.Text?.Trim() ?? PrismFolder.DefaultName;
        if (_editingFolder == null) await _prism.CreateFolderAsync(name, _editingFolderColor);
        else await _prism.RenameOrRecolorFolderAsync(_editingFolder.Id, name, _editingFolderColor);
        FolderModal.IsVisible = false;
        UpdateWebViewModalAirspace();
    }
    private async void OnDeleteFolderConfirmClick(object? sender, RoutedEventArgs e)
    {
        if (_editingFolder != null) await _prism.DeleteFolderAsync(_editingFolder.Id, moveClipsToUnfiled: true);
        FolderModal.IsVisible = false;
        _vaultFolderId = "__all__";
        UpdateWebViewModalAirspace();
    }

    private sealed record FolderChoice(string? Id, string Name) { public override string ToString() => Name; }

    private void OpenClipEditor(PrismClip clip)
    {
        _editingClip = clip;
        ClipTitleBox.Text = clip.Title;
        ClipNoteBox.Text = clip.UserNote;
        ClipTagsBox.Text = string.Join(", ", clip.Tags);
        var choices = new List<FolderChoice> { new(null, "Unfiled") };
        foreach (var f in _folders) choices.Add(new(f.Id, f.Name));
        ClipFolderCombo.ItemsSource = choices;
        ClipFolderCombo.SelectedItem = choices.FirstOrDefault(c => c.Id == clip.FolderId) ?? choices[0];
        ClipEditorModal.IsVisible = true;
        UpdateWebViewModalAirspace();
    }

    private void OnCloseClipEditorClick(object? sender, RoutedEventArgs e) { ClipEditorModal.IsVisible = false; UpdateWebViewModalAirspace(); }
    private async void OnSaveClipEditorClick(object? sender, RoutedEventArgs e)
    {
        if (_editingClip == null) return;
        var tags = (ClipTagsBox.Text ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        var folderId = (ClipFolderCombo.SelectedItem as FolderChoice)?.Id;
        await _prism.UpdateClipMetadataAsync(_editingClip.Id, ClipTitleBox.Text ?? _editingClip.Title, ClipNoteBox.Text ?? "", tags, folderId);
        ClipEditorModal.IsVisible = false;
        UpdateWebViewModalAirspace();
        ShowToast("Clip updated");
    }

    private void OnOpenAddPinModalClick(object? sender, RoutedEventArgs e) { PinTitleBox.Text = ""; PinUrlBox.Text = ""; AddPinModal.IsVisible = true; UpdateWebViewModalAirspace(); }
    private void OnCloseAddPinModalClick(object? sender, RoutedEventArgs e) { AddPinModal.IsVisible = false; UpdateWebViewModalAirspace(); }
    private async void OnSavePinClick(object? sender, RoutedEventArgs e)
    {
        var url = PinUrlBox.Text?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(url)) return;
        await _prism.PinSiteAsync(url, PinTitleBox.Text?.Trim() ?? "");
        AddPinModal.IsVisible = false;
        UpdateWebViewModalAirspace();
        ShowToast("Pinned to Speed Dial");
    }

    private void OnPrismKeyDown(object? sender, KeyEventArgs e)
    {
        var ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        var shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        if (ctrl && e.Key == Key.L) { OmniboxBox.Focus(); OmniboxBox.SelectAll(); e.Handled = true; }
        else if (ctrl && shift && e.Key == Key.N) { CreateNewTab(true); e.Handled = true; }
        else if (ctrl && shift && e.Key == Key.T) { ReopenClosedTab(); e.Handled = true; }
        else if (ctrl && e.Key == Key.T) { CreateNewTab(false); e.Handled = true; }
        else if (ctrl && e.Key == Key.W && _activeTab != null) { CloseTab(_activeTab); e.Handled = true; }
        else if (ctrl && e.Key == Key.D) { OnQuickSaveToVaultClick(null, new RoutedEventArgs()); e.Handled = true; }
        else if (ctrl && e.Key == Key.Y) { OnOpenHistoryClick(null, new RoutedEventArgs()); e.Handled = true; }
    }

    private void ShowToast(string msg)
    {
        ToastText.Text = msg;
        ToastBanner.IsVisible = true;
        _toastTimer?.Stop();
        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.4) };
        _toastTimer.Tick += (_, _) => { ToastBanner.IsVisible = false; _toastTimer?.Stop(); };
        _toastTimer.Start();
    }

    private static Button MakeMiniChip(string label) => new()
    {
        Content = label,
        Padding = new Thickness(7, 3),
        CornerRadius = new CornerRadius(7),
        FontSize = 10.5,
        Background = new SolidColorBrush(Color.Parse("#1AFFFFFF")),
        BorderBrush = new SolidColorBrush(Color.Parse("#24FFFFFF")),
        BorderThickness = new Thickness(1),
        Foreground = new SolidColorBrush(Color.Parse("#D0DFEE"))
    };

    private static Control SetCol(Control c, int col) { Grid.SetColumn(c, col); return c; }

    private static string UnquoteJsString(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        var s = raw.Trim();
        if (s.Length >= 2 && s[0] == '"' && s[^1] == '"')
        {
            try { return JsonSerializer.Deserialize<string>(s) ?? s.Trim('"'); }
            catch { return s.Trim('"'); }
        }
        return s;
    }
}
