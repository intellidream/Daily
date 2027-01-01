using System.Diagnostics;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Daily.Linux.Controls;
using Daily.Linux.Services;
using Daily.Models;
using Daily.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Daily.Linux.Views;

/// <summary>
/// True macOS-parity News &amp; Media Intelligence Studio matching NewsFeedView.swift,
/// NewsArticleCard.swift, NewsReaderView.swift, ArticleWebView.swift,
/// MediaDietSheet.swift, BiasSpectrumBar.swift, and PerspectivesComparisonPane.swift.
/// </summary>
public partial class NewsView : UserControl
{
    private readonly IRssFeedService _rss;
    private readonly IRssArticleService _articles;
    private readonly LinuxArticleReaderService _reader;
    private readonly MediaIntelligenceRegistry _intel = MediaIntelligenceRegistry.Shared;
    private readonly Dictionary<string, string> _articleCategoryByUrl = new(StringComparer.OrdinalIgnoreCase);

    private AppUiSkin _skin = AppUiSkin.LiquidGlass;
    private bool _loaded;
    private string _activeTab = "feed"; // "feed" | "lens" | "readlater" | "favorites"
    private string _lensSubMode = "multi"; // "multi" | "blindspots"
    private string _selectedCategory = "All";
    private string _selectedSourceUrl = "__all__";
    private string _searchQuery = "";
    private bool _multiOnly;
    private string _perspectivesBiasFilter = "all"; // "all" | "left" | "center" | "right" | "ind"
    private string _readerTheme = "dark";
    private double _fontScale = 1.0;
    private bool _perspectivesOpen;
    private bool _relatedHidden;
    private bool _expandingSpectrum;
    private bool _suppressComboEvents;

    private List<RssItem> _allItems = [];
    private List<StoryCluster> _clusters = [];
    private readonly Dictionary<string, StoryCluster> _clusterByUrl = new(StringComparer.OrdinalIgnoreCase);

    private RssItem? _selectedItem;
    private ExtractedArticle? _selectedExtracted;
    private StoryCluster? _selectedCluster;
    private CancellationTokenSource? _extractCts;
    private NativeWebView? _readerWebView;
    private string? _activeReaderArticleUrl;
    private bool _externalOverlayActive;

    public event Action? NavigateBackRequested;
    public event Action<string, string>? OpenInPrismRequested;

    public void SetExternalOverlayActive(bool active)
    {
        _externalOverlayActive = active;
        UpdateReaderWebViewAirspace();
    }

    public NewsView()
    {
        InitializeComponent();
        _rss = App.Services.GetRequiredService<IRssFeedService>();
        _articles = App.Services.GetRequiredService<IRssArticleService>();
        _reader = App.Services.GetRequiredService<LinuxArticleReaderService>();

        var settings = LinuxSettingsService.Load();
        _readerTheme = string.Equals(settings.NewsReaderTheme, "sepia", StringComparison.OrdinalIgnoreCase) ? "sepia" : "dark";
        _fontScale = Math.Clamp(settings.NewsReaderFontScale, 0.8, 1.5);

        _rss.OnFeedChanged += () => Dispatcher.UIThread.Post(PopulateFeedPickers);
        _articles.OnItemsChanged += () => Dispatcher.UIThread.Post(() =>
        {
            RenderSubTabs();
            if (_activeTab is "readlater" or "favorites")
                RenderFeedStream();
            if (ReaderOverlay.IsVisible)
                UpdateReaderChromeControls();
        });
        _rss.OnItemsUpdated += () => Dispatcher.UIThread.Post(() =>
        {
            if (_selectedSourceUrl != "__all__")
            {
                _allItems = _rss.Items.ToList();
                RebuildClustersAndRender();
                StatusText.Text = _rss.Error ?? $"Loaded {_allItems.Count} stories from {_rss.CurrentFeed?.Name}.";
            }
        });

        MountIcons();
        UpdateReaderChromeControls();
        ApplySkin(_skin);
        RenderSubTabs();
    }

    private void MountIcons()
    {
        var white = Brushes.White;
        var muted = new SolidColorBrush(Color.Parse("#B0C4D8"));
        BackBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.ChevronLeft, 15, white, 2.2);
        SearchToggleBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Search, 14, white, 1.9);
        SearchClearBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Close, 12, muted, 2.0);
        ManageFeedsIconHost.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Sliders, 13, white, 1.9);
        RefreshBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Refresh, 14, muted, 1.9);
        ReaderBackIconHost.Content = VectorIcons.CreateStrokeIcon(VectorIcons.ChevronLeft, 13, white, 2.2);
        ReaderBookmarkBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Bookmark, 13, muted, 1.9);
        ReaderFavBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Star, 13, muted, 1.9);
        ReaderExternalBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.ExternalLink, 13, white, 1.9);
    }

    public async Task EnsureLoadedAsync()
    {
        if (!_loaded)
        {
            _loaded = true;
            try { await _articles.InitializeAsync(); } catch { }
            PopulateFeedPickers();
            await LoadAllNewsConsolidatedAsync(forceRefresh: false);
        }
        else
        {
            RenderSubTabs();
            RenderHeaderDietBar();
        }
    }

    public void ApplySkin(AppUiSkin skin)
    {
        _skin = skin;
        bool isLcars = skin.IsLcars();
        var p = LcarsPalette.ForSkin(skin);
        LcarsHeaderRule.IsVisible = isLcars;
        if (isLcars)
        {
            LcarsBadge.Background = new SolidColorBrush(p.Primary);
            LcarsBar.Background = new SolidColorBrush(p.Accent);
            LcarsHeaderLabel.Foreground = Brushes.Black;
        }
        RenderSubTabs();
        RenderHeaderDietBar();
        if (_selectedExtracted != null && ReaderOverlay.IsVisible)
            RenderArticleInReader(_selectedExtracted);
    }

    private void PopulateFeedPickers()
    {
        _suppressComboEvents = true;
        try
        {
            var categories = new List<string> { "All" };
            foreach (var c in _rss.Feeds.Select(f => f.Category.ToString()).Where(c => !string.IsNullOrWhiteSpace(c)).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(c => c))
                categories.Add(c);
            CategoryCombo.ItemsSource = categories;
            CategoryCombo.SelectedItem = categories.FirstOrDefault(c => c.Equals(_selectedCategory, StringComparison.OrdinalIgnoreCase)) ?? "All";

            var sources = new List<SourceOption> { new("__all__", "All News (Consolidated)") };
            foreach (var f in _rss.Feeds)
                sources.Add(new(f.Url, $"{f.Name}  ·  {f.Category}"));
            SourceCombo.ItemsSource = sources;
            SourceCombo.SelectedItem = sources.FirstOrDefault(s => s.Url.Equals(_selectedSourceUrl, StringComparison.OrdinalIgnoreCase)) ?? sources[0];

            NewFeedCategoryCombo.ItemsSource = new[] { "General", "Tech", "World", "Romania", "Finance", "Science", "AI", "Substack", "Medium" };
            NewFeedCategoryCombo.SelectedIndex = 0;
        }
        finally
        {
            _suppressComboEvents = false;
        }
    }

    private sealed record SourceOption(string Url, string Label)
    {
        public override string ToString() => Label;
    }

    private async Task LoadAllNewsConsolidatedAsync(bool forceRefresh)
    {
        FeedLoadingBanner.IsVisible = true;
        FeedLoadingText.Text = forceRefresh ? "Refreshing all subscribed feeds..." : "Loading consolidated news feed...";
        StatusText.Text = "Syncing feeds...";

        try
        {
            var feeds = _rss.Feeds.ToList();
            if (feeds.Count == 0)
            {
                _allItems = [];
                RebuildClustersAndRender();
                StatusText.Text = "No feeds configured. Open Feeds to subscribe.";
                return;
            }

            using var sem = new SemaphoreSlim(6);
            var collected = new List<RssItem>();
            var collectLock = new object();
            var lastProgressiveRender = DateTime.MinValue;
            var tasks = feeds.Select(async f =>
            {
                await sem.WaitAsync().ConfigureAwait(false);
                try
                {
                    var items = await _rss.GetFeedItemsAsync(f, forceRefresh)
                        .WaitAsync(TimeSpan.FromSeconds(8))
                        .ConfigureAwait(false);
                    foreach (var it in items)
                    {
                        if (string.IsNullOrWhiteSpace(it.PublicationName)) it.PublicationName = f.Name;
                        var normKey = StoryClusterEngine.NormalizeArticleUrl(it.Link);
                        if (!string.IsNullOrEmpty(normKey))
                        {
                            lock (_articleCategoryByUrl)
                                _articleCategoryByUrl[normKey] = f.Category.ToString();
                        }
                    }
                    if (items.Count > 0)
                    {
                        bool shouldRender = false;
                        List<RssItem>? snapshot = null;
                        lock (collectLock)
                        {
                            collected.AddRange(items);
                            if ((DateTime.UtcNow - lastProgressiveRender).TotalMilliseconds >= 600)
                            {
                                lastProgressiveRender = DateTime.UtcNow;
                                shouldRender = true;
                                var seenSnap = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                                snapshot = collected
                                    .Where(it => !string.IsNullOrWhiteSpace(it.Title) && seenSnap.Add(StoryClusterEngine.NormalizeArticleUrl(it.Link)))
                                    .OrderByDescending(it => it.PublishDate)
                                    .ToList();
                            }
                        }
                        if (shouldRender && snapshot != null)
                        {
                            Dispatcher.UIThread.Post(() =>
                            {
                                _allItems = snapshot;
                                RebuildClustersAndRender();
                                StatusText.Text = $"Loading... {_allItems.Count} stories so far";
                            });
                        }
                    }
                    return items;
                }
                catch { return []; }
                finally { sem.Release(); }
            });

            var batches = await Task.WhenAll(tasks);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            _allItems = batches
                .SelectMany(b => b)
                .Where(it => !string.IsNullOrWhiteSpace(it.Title) && seen.Add(StoryClusterEngine.NormalizeArticleUrl(it.Link)))
                .OrderByDescending(it => it.PublishDate)
                .ToList();

            RebuildClustersAndRender();
            int multi = _clusters.Count(c => c.HasMultipleSources);
            StatusText.Text = $"{_allItems.Count} stories · {feeds.Count} feeds · {multi} multi-source clusters";
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Feed load warning: {ex.Message}";
        }
        finally
        {
            FeedLoadingBanner.IsVisible = false;
        }
    }

    private void RebuildClustersAndRender()
    {
        try
        {
            _clusters = StoryClusterEngine.ClusterArticles(_allItems, _intel);
            _clusterByUrl.Clear();
            foreach (var c in _clusters)
            {
                foreach (var cov in c.Coverage)
                {
                    var norm = StoryClusterEngine.NormalizeArticleUrl(cov.Article.Link);
                    if (!string.IsNullOrEmpty(norm))
                        _clusterByUrl[norm] = c;
                }
            }
        }
        catch { _clusters = []; }

        RenderSubTabs();
        RenderHeaderDietBar();
        RenderFeedStream();
    }

    private void RenderHeaderDietBar()
    {
        var diet = _reader.GetMediaDiet();
        if (diet.SpectrumTotal <= 0)
        {
            HeaderDietBar.ColumnDefinitions[0].Width = new GridLength(1, GridUnitType.Star);
            HeaderDietBar.ColumnDefinitions[1].Width = new GridLength(1, GridUnitType.Star);
            HeaderDietBar.ColumnDefinitions[2].Width = new GridLength(1, GridUnitType.Star);
            HeaderDietBar.ColumnDefinitions[3].Width = new GridLength(1, GridUnitType.Star);
            return;
        }
        HeaderDietBar.ColumnDefinitions[0].Width = new GridLength(Math.Max(0.1, diet.LeftCount), GridUnitType.Star);
        HeaderDietBar.ColumnDefinitions[1].Width = new GridLength(Math.Max(0.1, diet.CenterCount), GridUnitType.Star);
        HeaderDietBar.ColumnDefinitions[2].Width = new GridLength(Math.Max(0.1, diet.RightCount), GridUnitType.Star);
        HeaderDietBar.ColumnDefinitions[3].Width = new GridLength(Math.Max(0.1, diet.IndependentCount), GridUnitType.Star);
    }

    private void RenderSubTabs()
    {
        SubTabsPanel.Children.Clear();
        int multiCount = _clusters.Count(c => c.HasMultipleSources);
        int readLaterCount = _articles.ReadLaterItems.Count;
        int favCount = _articles.FavoriteItems.Count;

        var defs = new (string Id, string Label, int Badge)[]
        {
            ("feed", "Live Feed", 0),
            ("lens", "Orbit Lens", multiCount),
            ("readlater", "Read Later", readLaterCount),
            ("favorites", "Favorites", favCount)
        };

        var p = LcarsPalette.ForSkin(_skin);
        bool isLcars = _skin.IsLcars();

        foreach (var (id, label, badge) in defs)
        {
            bool active = _activeTab == id;
            var sp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(new TextBlock
            {
                Text = label,
                FontSize = 12.5,
                FontWeight = active ? FontWeight.Bold : FontWeight.Medium,
                Foreground = active ? (isLcars ? Brushes.Black : Brushes.White) : new SolidColorBrush(Color.Parse("#A8BDD3"))
            });
            if (badge > 0)
            {
                sp.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(9),
                    Padding = new Thickness(6, 1),
                    Background = active ? new SolidColorBrush(Color.Parse("#33000000")) : new SolidColorBrush(Color.Parse("#22FFFFFF")),
                    Child = new TextBlock
                    {
                        Text = badge.ToString(),
                        FontSize = 10.5,
                        FontWeight = FontWeight.Bold,
                        Foreground = active ? (isLcars ? Brushes.Black : Brushes.White) : new SolidColorBrush(Color.Parse("#00E5FF"))
                    }
                });
            }

            IBrush bg = active
                ? (isLcars ? new SolidColorBrush(p.Primary) : new SolidColorBrush(Color.Parse("#4400E5FF")))
                : Brushes.Transparent;
            IBrush border = active
                ? (isLcars ? Brushes.Transparent : new SolidColorBrush(Color.Parse("#7700E5FF")))
                : Brushes.Transparent;

            var btn = new Button
            {
                Content = sp,
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(14, 6),
                Background = bg,
                BorderBrush = border,
                BorderThickness = new Thickness(1)
            };
            btn.Click += (_, _) =>
            {
                _activeTab = id;
                LiveFeedContextRow.IsVisible = id != "lens";
                OrbitLensContextRow.IsVisible = id == "lens";
                ExpandSpectrumBtn.IsVisible = id == "lens";
                MultiOnlyToggle.IsVisible = id == "feed";
                RenderSubTabs();
                RenderFeedStream();
            };
            SubTabsPanel.Children.Add(btn);
        }

        UpdateLensButtons();
    }

    private void UpdateLensButtons()
    {
        bool multi = _lensSubMode == "multi";
        LensMultiBtn.Background = new SolidColorBrush(Color.Parse(multi ? "#3D00E5FF" : "#14FFFFFF"));
        LensMultiBtn.BorderBrush = new SolidColorBrush(Color.Parse(multi ? "#8000E5FF" : "#22FFFFFF"));
        LensMultiBtn.BorderThickness = new Thickness(1);
        LensMultiBtn.Foreground = Brushes.White;

        LensBlindspotBtn.Background = new SolidColorBrush(Color.Parse(!multi ? "#3DFF9500" : "#14FFFFFF"));
        LensBlindspotBtn.BorderBrush = new SolidColorBrush(Color.Parse(!multi ? "#80FF9500" : "#22FFFFFF"));
        LensBlindspotBtn.BorderThickness = new Thickness(1);
        LensBlindspotBtn.Foreground = Brushes.White;
    }

    private void RenderFeedStream()
    {
        ArticlesStackPanel.Children.Clear();
        List<RssItem> displayItems;

        if (_activeTab == "readlater")
        {
            displayItems = _articles.ReadLaterItems.Select(MapSavedToRss).ToList();
        }
        else if (_activeTab == "favorites")
        {
            displayItems = _articles.FavoriteItems.Select(MapSavedToRss).ToList();
        }
        else if (_activeTab == "lens")
        {
            var lensClusters = _lensSubMode == "blindspots"
                ? _clusters.Where(c => c.IsBlindspot).OrderByDescending(c => c.LatestPublishedAt).ToList()
                : _clusters.Where(c => c.HasMultipleSources).OrderByDescending(c => c.UniqueOutletCount).ThenByDescending(c => c.LatestPublishedAt).ToList();

            if (!string.IsNullOrWhiteSpace(_searchQuery))
            {
                lensClusters = lensClusters.Where(c =>
                    c.CanonicalTitle.Contains(_searchQuery, StringComparison.OrdinalIgnoreCase)
                    || c.Coverage.Any(cov => cov.Outlet.DisplayName.Contains(_searchQuery, StringComparison.OrdinalIgnoreCase))).ToList();
            }

            LensCountText.Text = $"{lensClusters.Count} {(_lensSubMode == "blindspots" ? "blindspot stories" : "multi-source clusters")}";
            StoryCountText.Text = LensCountText.Text;

            foreach (var cluster in lensClusters.Take(50))
                ArticlesStackPanel.Children.Add(BuildArticleCard(cluster.LeadArticle, cluster));

            EmptyStateCard.IsVisible = lensClusters.Count == 0;
            EmptyStateTitle.Text = _lensSubMode == "blindspots" ? "No blindspots detected right now" : "No multi-source clusters yet";
            EmptyStateSubtitle.Text = "Tap 'Expand Spectrum' to pull cross-outlet coverage from Google News RSS.";
            return;
        }
        else
        {
            IEnumerable<RssItem> q = _allItems;
            if (!string.Equals(_selectedCategory, "All", StringComparison.OrdinalIgnoreCase))
                q = q.Where(it => string.Equals(GetArticleCategory(it.Link), _selectedCategory, StringComparison.OrdinalIgnoreCase));
            if (_multiOnly)
                q = q.Where(it => _clusterByUrl.TryGetValue(StoryClusterEngine.NormalizeArticleUrl(it.Link), out var cl) && cl.HasMultipleSources);
            if (!string.IsNullOrWhiteSpace(_searchQuery))
            {
                q = q.Where(it =>
                    it.Title.Contains(_searchQuery, StringComparison.OrdinalIgnoreCase)
                    || (it.Description ?? "").Contains(_searchQuery, StringComparison.OrdinalIgnoreCase)
                    || (it.PublicationName ?? "").Contains(_searchQuery, StringComparison.OrdinalIgnoreCase));
            }
            displayItems = q.Take(100).ToList();
        }

        if (_activeTab is "readlater" or "favorites" && !string.IsNullOrWhiteSpace(_searchQuery))
        {
            displayItems = displayItems.Where(it =>
                it.Title.Contains(_searchQuery, StringComparison.OrdinalIgnoreCase)
                || (it.PublicationName ?? "").Contains(_searchQuery, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        StoryCountText.Text = $"{displayItems.Count} stories";
        EmptyStateCard.IsVisible = displayItems.Count == 0;
        if (displayItems.Count == 0)
        {
            EmptyStateTitle.Text = _activeTab == "readlater" ? "Your Read Later queue is empty"
                : _activeTab == "favorites" ? "No favorite stories yet" : "No matching stories";
            EmptyStateSubtitle.Text = "Bookmark or star articles while browsing to access them here offline.";
        }

        foreach (var item in displayItems)
        {
            _clusterByUrl.TryGetValue(StoryClusterEngine.NormalizeArticleUrl(item.Link), out var cluster);
            ArticlesStackPanel.Children.Add(BuildArticleCard(item, cluster));
        }
    }

    private Border BuildArticleCard(RssItem item, StoryCluster? cluster)
    {
        var outlet = _intel.ResolveArticle(item);
        var framing = ArticleFramingAnalyzer.Classify(item.Title, item.Description, item.Link);
        bool isReadLater = _articles.IsSaved(item.Link, SavedArticleType.ReadLater);
        bool isFav = _articles.IsSaved(item.Link, SavedArticleType.Favorite);
        bool isSelected = _selectedItem != null && string.Equals(_selectedItem.Link, item.Link, StringComparison.OrdinalIgnoreCase);

        var card = new Border
        {
            CornerRadius = new CornerRadius(18),
            Padding = new Thickness(18, 16),
            Background = new SolidColorBrush(Color.Parse(isSelected ? "#2400E5FF" : "#12FFFFFF")),
            BorderBrush = new SolidColorBrush(Color.Parse(isSelected ? "#6600E5FF" : "#22FFFFFF")),
            BorderThickness = new Thickness(1),
            Cursor = new Cursor(StandardCursorType.Hand)
        };

        var root = new StackPanel { Spacing = 10 };

        // Row 1: Publisher + OutletMicroBadge + Framing + Relative Time
        var topRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var pubStrip = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7, VerticalAlignment = VerticalAlignment.Center };

        var pubBtn = new Button
        {
            Padding = new Thickness(8, 3),
            CornerRadius = new CornerRadius(10),
            Background = new SolidColorBrush(Color.Parse("#1AFFFFFF")),
            BorderBrush = new SolidColorBrush(Color.Parse("#26FFFFFF")),
            BorderThickness = new Thickness(1),
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                Children =
                {
                    new TextBlock
                    {
                        Text = string.IsNullOrWhiteSpace(outlet.DisplayName) ? (item.PublicationName ?? "Source") : outlet.DisplayName,
                        FontSize = 11.5,
                        FontWeight = FontWeight.SemiBold,
                        Foreground = Brushes.White
                    },
                    BuildOutletMicroBadge(outlet)
                }
            }
        };
        pubBtn.Click += (_, e) => { e.Handled = true; OpenSourceModal(outlet); };
        pubStrip.Children.Add(pubBtn);

        if (framing != ArticleFramingTag.StraightReporting)
        {
            pubStrip.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(7, 2),
                Background = new SolidColorBrush(Color.Parse("#24AF52DE")),
                Child = new TextBlock
                {
                    Text = framing.DisplayLabel(),
                    FontSize = 10.5,
                    FontWeight = FontWeight.SemiBold,
                    Foreground = new SolidColorBrush(Color.Parse("#E2B3FF"))
                }
            });
        }
        Grid.SetColumn(pubStrip, 0);
        topRow.Children.Add(pubStrip);

        var timeTxt = new TextBlock
        {
            Text = FormatRelativeTime(item.PublishDate),
            FontSize = 11.5,
            Foreground = new SolidColorBrush(Color.Parse("#8AA0B8")),
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(timeTxt, 1);
        topRow.Children.Add(timeTxt);
        root.Children.Add(topRow);

        // Row 2: Title + Clean Summary (left) | 88x88 Thumbnail (right)
        var midGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 16 };
        var textCol = new StackPanel { Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        textCol.Children.Add(new TextBlock
        {
            Text = item.Title,
            FontSize = 16.5,
            FontWeight = FontWeight.Bold,
            Foreground = Brushes.White,
            TextWrapping = TextWrapping.Wrap,
            MaxLines = 2,
            TextTrimming = TextTrimming.CharacterEllipsis,
            LineHeight = 22
        });

        var cleanDesc = LinuxArticleReaderService.StripTags(item.Description ?? "");
        if (!string.IsNullOrWhiteSpace(cleanDesc))
        {
            textCol.Children.Add(new TextBlock
            {
                Text = cleanDesc,
                FontSize = 13,
                Foreground = new SolidColorBrush(Color.Parse("#B2C3D6")),
                TextWrapping = TextWrapping.Wrap,
                MaxLines = 2,
                TextTrimming = TextTrimming.CharacterEllipsis,
                LineHeight = 18.5
            });
        }
        Grid.SetColumn(textCol, 0);
        midGrid.Children.Add(textCol);

        var thumbBox = new Border
        {
            Width = 92,
            Height = 92,
            CornerRadius = new CornerRadius(12),
            ClipToBounds = true,
            Background = new SolidColorBrush(Color.Parse("#1F1E2E")),
            BorderBrush = new SolidColorBrush(Color.Parse("#26FFFFFF")),
            BorderThickness = new Thickness(1),
            Child = new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(outlet.DisplayName) ? "N" : outlet.DisplayName[..1].ToUpperInvariant(),
                FontSize = 26,
                FontWeight = FontWeight.Bold,
                Foreground = new SolidColorBrush(Color.Parse("#44FFFFFF")),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
        Grid.SetColumn(thumbBox, 1);
        midGrid.Children.Add(thumbBox);
        root.Children.Add(midGrid);

        if (!string.IsNullOrWhiteSpace(item.ImageUrl))
        {
            _ = Task.Run(async () =>
            {
                var bmp = await _reader.TryFetchBitmapAsync(item.ImageUrl);
                if (bmp != null)
                {
                    Dispatcher.UIThread.Post(() =>
                    {
                        thumbBox.Child = new Image { Source = bmp, Stretch = Stretch.UniformToFill };
                    });
                }
            });
        }

        // Row 3: BiasSpectrumBar for Multi-Source clusters
        if (cluster != null && cluster.HasMultipleSources)
        {
            root.Children.Add(BuildBiasSpectrumRow(cluster));
        }

        // Row 4: Author + Quick Actions
        var footer = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var authorTxt = new TextBlock
        {
            Text = !string.IsNullOrWhiteSpace(item.Author) ? $"By {item.Author}" : GetArticleCategory(item.Link),
            FontSize = 11.5,
            Foreground = new SolidColorBrush(Color.Parse("#8AA0B8")),
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(authorTxt, 0);
        footer.Children.Add(authorTxt);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        var rlBtn = MakeMiniIconBtn(VectorIcons.Bookmark, isReadLater ? "#00E5FF" : "#9FB3C8", "Read Later", isReadLater);
        rlBtn.Click += async (_, e) =>
        {
            e.Handled = true;
            await _articles.ToggleArticleAsync(item, outlet.DisplayName, item.PublicationIconUrl, SavedArticleType.ReadLater);
            RenderSubTabs();
            RenderFeedStream();
        };
        actions.Children.Add(rlBtn);

        var favBtn = MakeMiniIconBtn(VectorIcons.Star, isFav ? "#FFCC00" : "#9FB3C8", "Favorite", isFav);
        favBtn.Click += async (_, e) =>
        {
            e.Handled = true;
            await _articles.ToggleArticleAsync(item, outlet.DisplayName, item.PublicationIconUrl, SavedArticleType.Favorite);
            RenderSubTabs();
            RenderFeedStream();
        };
        actions.Children.Add(favBtn);

        var prismBtn = MakeMiniIconBtn(VectorIcons.ExternalLink, "#C8D8EA", "Open in Prism", false);
        prismBtn.Click += (_, e) =>
        {
            e.Handled = true;
            OpenInPrismRequested?.Invoke(item.Link, item.Title);
        };
        actions.Children.Add(prismBtn);

        Grid.SetColumn(actions, 1);
        footer.Children.Add(actions);
        root.Children.Add(footer);

        card.Child = root;
        card.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(card).Properties.IsLeftButtonPressed)
                _ = OpenArticleInReaderAsync(item, cluster);
        };
        return card;
    }

    private Border BuildBiasSpectrumRow(StoryCluster cluster)
    {
        var d = cluster.Distribution;
        var bar = new Grid { Height = 6 };
        bar.ColumnDefinitions.Add(new ColumnDefinition(Math.Max(0.05, d.LeftWingTotal), GridUnitType.Star));
        bar.ColumnDefinitions.Add(new ColumnDefinition(Math.Max(0.05, d.CenterCount), GridUnitType.Star));
        bar.ColumnDefinitions.Add(new ColumnDefinition(Math.Max(0.05, d.RightWingTotal), GridUnitType.Star));
        if (d.IndependentCount > 0)
            bar.ColumnDefinitions.Add(new ColumnDefinition(d.IndependentCount, GridUnitType.Star));

        var l = new Border { Background = new SolidColorBrush(Color.Parse("#3B82F6")) };
        var c = new Border { Background = new SolidColorBrush(Color.Parse("#A855F7")) };
        var r = new Border { Background = new SolidColorBrush(Color.Parse("#EF4444")) };
        Grid.SetColumn(l, 0); Grid.SetColumn(c, 1); Grid.SetColumn(r, 2);
        bar.Children.Add(l); bar.Children.Add(c); bar.Children.Add(r);
        if (d.IndependentCount > 0)
        {
            var ind = new Border { Background = new SolidColorBrush(Color.Parse("#10B981")) };
            Grid.SetColumn(ind, 3);
            bar.Children.Add(ind);
        }

        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(new Border
        {
            Width = 110,
            Height = 6,
            CornerRadius = new CornerRadius(3),
            ClipToBounds = true,
            Child = bar
        });
        row.Children.Add(new TextBlock
        {
            Text = $"{cluster.UniqueOutletCount} outlets · {d.SummaryLabel}",
            FontSize = 11,
            FontWeight = FontWeight.SemiBold,
            Foreground = new SolidColorBrush(Color.Parse("#A8C5E2"))
        });

        if (cluster.Blindspot.HasValue)
        {
            row.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(7, 2),
                Background = new SolidColorBrush(Color.Parse("#2CFF9500")),
                Child = new TextBlock
                {
                    Text = cluster.Blindspot.Value.BadgeTitle(),
                    FontSize = 10,
                    FontWeight = FontWeight.Bold,
                    Foreground = new SolidColorBrush(Color.Parse("#FFB74D"))
                }
            });
        }

        return new Border
        {
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(10, 6),
            Background = new SolidColorBrush(Color.Parse("#14FFFFFF")),
            Child = row
        };
    }

    private static Border BuildOutletMicroBadge(MediaOutletProfile outlet)
    {
        string hex = outlet.Bias.MacroSide() switch
        {
            "left" => "#3B82F6",
            "center" => "#A855F7",
            "right" => "#EF4444",
            _ => outlet.Bias == MediaBias.Independent ? "#10B981" : "#64748B"
        };
        string factHex = outlet.Factuality switch
        {
            FactualityTier.VeryHigh or FactualityTier.High => "#30D158",
            FactualityTier.MostlyFactual => "#FFCC00",
            _ => "#FF9500"
        };
        return new Border
        {
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(5, 1),
            Background = new SolidColorBrush(Color.Parse(hex)) { Opacity = 0.25 },
            BorderBrush = new SolidColorBrush(Color.Parse(hex)) { Opacity = 0.6 },
            BorderThickness = new Thickness(1),
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 4,
                Children =
                {
                    new Ellipse { Width = 5, Height = 5, Fill = new SolidColorBrush(Color.Parse(factHex)), VerticalAlignment = VerticalAlignment.Center },
                    new TextBlock { Text = outlet.Bias.ShortBadge(), FontSize = 9.5, FontWeight = FontWeight.Bold, Foreground = Brushes.White }
                }
            }
        };
    }

    // ── Full-Area In-Place Reader Overlay ────────────────────────────────────

    private async Task OpenArticleInReaderAsync(RssItem item, StoryCluster? cluster)
    {
        _extractCts?.Cancel();
        _extractCts = new CancellationTokenSource();
        var ct = _extractCts.Token;

        _selectedItem = item;
        _selectedCluster = cluster ?? (_clusterByUrl.TryGetValue(StoryClusterEngine.NormalizeArticleUrl(item.Link), out var cl) ? cl : null);
        _activeReaderArticleUrl = item.Link;
        _relatedHidden = false;

        var outlet = _intel.ResolveArticle(item);
        _reader.RecordArticleRead(item, outlet, _selectedCluster?.IsBlindspot == true);
        RenderHeaderDietBar();

        ReaderOverlay.IsVisible = true;
        ReaderLoadingOverlay.IsVisible = true;
        ReaderMetaBadge.Text = "Loading...";
        UpdateReaderWebViewAirspace();

        ReaderOutletContent.Children.Clear();
        ReaderOutletContent.Children.Add(new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(outlet.DisplayName) ? (item.PublicationName ?? "Source") : outlet.DisplayName,
            FontSize = 12,
            FontWeight = FontWeight.SemiBold,
            Foreground = Brushes.White,
            VerticalAlignment = VerticalAlignment.Center
        });
        ReaderOutletContent.Children.Add(BuildOutletMicroBadge(outlet));

        UpdateReaderChromeControls();
        RenderRelatedStories(item);
        RenderPerspectivesPane();

        try
        {
            var extracted = await _reader.ExtractArticleAsync(item, ct);
            if (ct.IsCancellationRequested) return;
            _selectedExtracted = extracted;
            ReaderMetaBadge.Text = $"{extracted.ReadingMinutes} min read · {extracted.ExtractionMethod}";
            RenderArticleInReader(extracted);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            ReaderMetaBadge.Text = $"Extraction note: {ex.Message}";
        }
        finally
        {
            if (!ct.IsCancellationRequested)
                ReaderLoadingOverlay.IsVisible = false;
            UpdateReaderWebViewAirspace();
        }
    }

    private void RenderArticleInReader(ExtractedArticle article)
    {
        bool useNativeBlocks = SpikeLaunchContext.UseWayland && OperatingSystem.IsLinux();
        if (!useNativeBlocks)
        {
            try
            {
                if (_readerWebView == null)
                {
                    _readerWebView = new NativeWebView();
                    _readerWebView.NavigationStarted += (_, args) =>
                    {
                        var target = args.Request?.ToString() ?? "";
                        if (!string.IsNullOrWhiteSpace(target)
                            && target.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                            && !string.Equals(StoryClusterEngine.NormalizeArticleUrl(target), StoryClusterEngine.NormalizeArticleUrl(_activeReaderArticleUrl), StringComparison.OrdinalIgnoreCase))
                        {
                            args.Cancel = true;
                            Dispatcher.UIThread.Post(() =>
                            {
                                ReaderOverlay.IsVisible = false;
                                UpdateReaderWebViewAirspace();
                                OpenInPrismRequested?.Invoke(target, article.Title);
                            });
                        }
                    };
                    ReaderWebViewHost.Child = _readerWebView;
                }

                string html = _reader.GenerateReaderHtml(article, _readerTheme, _fontScale, _skin);
                Uri.TryCreate(article.CanonicalUrl ?? article.Url, UriKind.Absolute, out var baseUri);
                _readerWebView.NavigateToString(html, baseUri);
                ReaderFallbackScroll.IsVisible = false;
                UpdateReaderWebViewAirspace();
                return;
            }
            catch
            {
                _readerWebView = null;
            }
        }

        // Fallback structured block renderer (for --wayland without WPE WebKit)
        RenderFallbackBlocks(article);
        ReaderFallbackScroll.IsVisible = true;
        UpdateReaderWebViewAirspace();
    }

    private void RenderFallbackBlocks(ExtractedArticle article)
    {
        bool isSepia = !_skin.IsLcars() && _readerTheme == "sepia";
        ReaderFallbackScroll.Background = new SolidColorBrush(Color.Parse(_skin.IsLcars() ? "#000000" : (isSepia ? "#EDE5D9" : "#1A1423")));
        var fg = new SolidColorBrush(Color.Parse(isSepia ? "#1A1A1A" : "#E4E2EC"));
        var muted = new SolidColorBrush(Color.Parse(isSepia ? "#5E574D" : "#A0A6B8"));

        ReaderFallbackPanel.Children.Clear();
        ReaderFallbackPanel.Children.Add(new TextBlock
        {
            Text = article.Title,
            FontSize = 28 * _fontScale,
            FontWeight = FontWeight.Bold,
            Foreground = fg,
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 36 * _fontScale
        });
        ReaderFallbackPanel.Children.Add(new TextBlock
        {
            Text = $"{article.PublishDate:MMM d, yyyy} · {(string.IsNullOrWhiteSpace(article.Author) ? "" : $"By {article.Author} · ")}{article.ReadingMinutes} min · {article.ExtractionMethod}",
            FontSize = 12.5,
            Foreground = muted
        });

        if (!string.IsNullOrWhiteSpace(article.HeroImageUrl))
        {
            var heroHolder = new Border
            {
                CornerRadius = new CornerRadius(14),
                ClipToBounds = true,
                Background = new SolidColorBrush(Color.Parse("#14FFFFFF")),
                IsVisible = false,
                Margin = new Thickness(0, 6, 0, 4)
            };
            ReaderFallbackPanel.Children.Add(heroHolder);
            var heroUrl = article.HeroImageUrl;
            _ = Task.Run(async () =>
            {
                var bmp = await _reader.TryFetchBitmapAsync(heroUrl).ConfigureAwait(false);
                if (bmp != null)
                {
                    Dispatcher.UIThread.Post(() =>
                    {
                        heroHolder.Child = new Image { Source = bmp, Stretch = Stretch.UniformToFill, MaxHeight = 320 };
                        heroHolder.IsVisible = true;
                    });
                }
            });
        }

        foreach (var b in article.Blocks)
        {
            switch (b.Kind)
            {
                case ArticleBlockKind.Heading2:
                    ReaderFallbackPanel.Children.Add(new TextBlock { Text = b.Text, FontSize = 21 * _fontScale, FontWeight = FontWeight.Bold, Foreground = fg, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 0) });
                    break;
                case ArticleBlockKind.Heading3:
                    ReaderFallbackPanel.Children.Add(new TextBlock { Text = b.Text, FontSize = 18 * _fontScale, FontWeight = FontWeight.SemiBold, Foreground = fg, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) });
                    break;
                case ArticleBlockKind.Blockquote:
                    ReaderFallbackPanel.Children.Add(new Border
                    {
                        BorderBrush = new SolidColorBrush(Color.Parse("#66B2FF")),
                        BorderThickness = new Thickness(3, 0, 0, 0),
                        Padding = new Thickness(16, 8),
                        Background = new SolidColorBrush(Color.Parse(isSepia ? "#11000000" : "#11FFFFFF")),
                        Child = new TextBlock { Text = b.Text, FontSize = 16 * _fontScale, FontStyle = FontStyle.Italic, Foreground = fg, TextWrapping = TextWrapping.Wrap, LineHeight = 25 * _fontScale }
                    });
                    break;
                case ArticleBlockKind.ListItem:
                    ReaderFallbackPanel.Children.Add(new TextBlock { Text = $"•  {b.Text}", FontSize = 16 * _fontScale, Foreground = fg, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(12, 0, 0, 0), LineHeight = 25 * _fontScale });
                    break;
                case ArticleBlockKind.CodeBlock:
                    ReaderFallbackPanel.Children.Add(new Border
                    {
                        CornerRadius = new CornerRadius(10),
                        Padding = new Thickness(14),
                        Background = new SolidColorBrush(Color.Parse(isSepia ? "#E2D8C7" : "#120D1A")),
                        Child = new TextBlock { Text = b.Text, FontFamily = new FontFamily("monospace"), FontSize = 13.5 * _fontScale, Foreground = fg, TextWrapping = TextWrapping.Wrap }
                    });
                    break;
                case ArticleBlockKind.Image:
                    if (!string.IsNullOrWhiteSpace(b.ImageUrl))
                    {
                        var imgBox = new StackPanel { Spacing = 6, Margin = new Thickness(0, 8), IsVisible = false };
                        var imgFrame = new Border { CornerRadius = new CornerRadius(12), ClipToBounds = true, Background = new SolidColorBrush(Color.Parse("#14FFFFFF")) };
                        imgBox.Children.Add(imgFrame);
                        if (!string.IsNullOrWhiteSpace(b.Caption))
                            imgBox.Children.Add(new TextBlock { Text = b.Caption, FontSize = 11.5, FontStyle = FontStyle.Italic, Foreground = muted, TextWrapping = TextWrapping.Wrap });
                        ReaderFallbackPanel.Children.Add(imgBox);
                        var imgUrl = b.ImageUrl;
                        _ = Task.Run(async () =>
                        {
                            var bmp = await _reader.TryFetchBitmapAsync(imgUrl).ConfigureAwait(false);
                            if (bmp != null)
                            {
                                Dispatcher.UIThread.Post(() =>
                                {
                                    imgFrame.Child = new Image { Source = bmp, Stretch = Stretch.Uniform, MaxHeight = 420 };
                                    imgBox.IsVisible = true;
                                });
                            }
                        });
                    }
                    break;
                case ArticleBlockKind.Divider:
                    ReaderFallbackPanel.Children.Add(new Border { Height = 1, Background = new SolidColorBrush(Color.Parse("#22FFFFFF")), Margin = new Thickness(0, 12) });
                    break;
                default:
                    if (!string.IsNullOrWhiteSpace(b.Text))
                        ReaderFallbackPanel.Children.Add(new TextBlock { Text = b.Text, FontSize = 16.5 * _fontScale, Foreground = fg, TextWrapping = TextWrapping.Wrap, LineHeight = 27 * _fontScale });
                    break;
            }
        }

        // Action links footer
        var sourceUrl = article.CanonicalUrl ?? article.Url;
        if (!string.IsNullOrWhiteSpace(sourceUrl))
        {
            var linksRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Margin = new Thickness(0, 18, 0, 0) };
            var prismBtn = new Button
            {
                Content = "Open in Prism",
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(14, 8),
                Background = new SolidColorBrush(Color.Parse("#2B00E5FF")),
                BorderBrush = new SolidColorBrush(Color.Parse("#6600E5FF")),
                BorderThickness = new Thickness(1),
                Foreground = Brushes.White,
                FontSize = 12.5,
                FontWeight = FontWeight.SemiBold
            };
            prismBtn.Click += (_, _) =>
            {
                ReaderOverlay.IsVisible = false;
                UpdateReaderWebViewAirspace();
                OpenInPrismRequested?.Invoke(sourceUrl, article.Title);
            };
            var extBtn = new Button
            {
                Content = "Open Original in Browser ↗",
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(14, 8),
                Background = new SolidColorBrush(Color.Parse("#1AFFFFFF")),
                BorderBrush = new SolidColorBrush(Color.Parse("#30FFFFFF")),
                BorderThickness = new Thickness(1),
                Foreground = fg,
                FontSize = 12.5
            };
            extBtn.Click += (_, _) =>
            {
                try { Process.Start(new ProcessStartInfo("xdg-open", sourceUrl) { UseShellExecute = false }); } catch { }
            };
            linksRow.Children.Add(prismBtn);
            linksRow.Children.Add(extBtn);
            ReaderFallbackPanel.Children.Add(linksRow);
        }
    }

    private void RenderRelatedStories(RssItem current)
    {
        RelatedStoriesPanel.Children.Clear();
        if (_relatedHidden) { RelatedStoriesBar.IsVisible = false; return; }

        var keywords = Regex.Matches(current.Title, @"\b[\p{L}]{5,}\b")
            .Select(m => m.Value).Distinct(StringComparer.OrdinalIgnoreCase).Take(6).ToList();

        var curCat = GetArticleCategory(current.Link);
        var related = _allItems
            .Where(it => !string.Equals(it.Link, current.Link, StringComparison.OrdinalIgnoreCase))
            .Select(it => (Item: it, Score: keywords.Count(k => it.Title.Contains(k, StringComparison.OrdinalIgnoreCase)) + (GetArticleCategory(it.Link) == curCat ? 1 : 0)))
            .Where(x => x.Score > 0)
            .OrderByDescending(x => x.Score)
            .Take(3)
            .Select(x => x.Item)
            .ToList();

        if (related.Count == 0) { RelatedStoriesBar.IsVisible = false; return; }
        RelatedStoriesBar.IsVisible = true;

        foreach (var rel in related)
        {
            var btn = new Button
            {
                MaxWidth = 250,
                Padding = new Thickness(11, 7),
                CornerRadius = new CornerRadius(10),
                Background = new SolidColorBrush(Color.Parse("#18FFFFFF")),
                BorderBrush = new SolidColorBrush(Color.Parse("#24FFFFFF")),
                BorderThickness = new Thickness(1),
                Content = new StackPanel
                {
                    Spacing = 2,
                    Children =
                    {
                        new TextBlock { Text = rel.PublicationName ?? "Source", FontSize = 10, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse("#7FB5FF")) },
                        new TextBlock { Text = rel.Title, FontSize = 11.5, Foreground = Brushes.White, MaxLines = 2, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis }
                    }
                }
            };
            btn.Click += (_, _) => _ = OpenArticleInReaderAsync(rel, null);
            RelatedStoriesPanel.Children.Add(btn);
        }
    }

    private void RenderPerspectivesPane()
    {
        PerspectivesPane.IsVisible = _perspectivesOpen;
        if (_perspectivesOpen)
        {
            if (Bounds.Width > 0 && Bounds.Width < 820)
            {
                PerspectivesPane.Width = double.NaN;
                PerspectivesPane.HorizontalAlignment = HorizontalAlignment.Stretch;
                Grid.SetColumn(PerspectivesPane, 0);
                Grid.SetColumnSpan(PerspectivesPane, 2);
            }
            else
            {
                PerspectivesPane.Width = 360;
                PerspectivesPane.HorizontalAlignment = HorizontalAlignment.Right;
                Grid.SetColumn(PerspectivesPane, 1);
                Grid.SetColumnSpan(PerspectivesPane, 1);
            }
        }
        PerspectivesContentPanel.Children.Clear();

        int count = _selectedCluster?.UniqueOutletCount ?? 0;
        PerspectivesToggleBtn.Content = count > 1 ? $"Perspectives ({count})" : "Perspectives";
        if (!_perspectivesOpen) return;

        if (_selectedCluster == null || !_selectedCluster.HasMultipleSources)
        {
            PerspectivesSubtitle.Text = "Single-source story so far";
            PerspectivesContentPanel.Children.Add(new TextBlock
            {
                Text = "Expand coverage across Left, Center, Right, and Independent outlets via Google News RSS.",
                FontSize = 12.5,
                Foreground = new SolidColorBrush(Color.Parse("#9FB3C8")),
                TextWrapping = TextWrapping.Wrap
            });
            var searchBtn = new Button
            {
                Content = "Search Cross-Spectrum Coverage",
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(12, 9),
                Background = new SolidColorBrush(Color.Parse("#2D00E5FF")),
                BorderBrush = new SolidColorBrush(Color.Parse("#6600E5FF")),
                BorderThickness = new Thickness(1),
                Foreground = Brushes.White,
                FontWeight = FontWeight.SemiBold,
                FontSize = 12.5
            };
            searchBtn.Click += async (_, _) => await ExpandCurrentArticleClusterAsync();
            PerspectivesContentPanel.Children.Add(searchBtn);
            return;
        }

        var cluster = _selectedCluster;
        PerspectivesSubtitle.Text = $"{cluster.UniqueOutletCount} unique outlets comparing this event";
        PerspectivesContentPanel.Children.Add(BuildBiasSpectrumRow(cluster));

        if (cluster.Blindspot.HasValue)
        {
            PerspectivesContentPanel.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(12),
                Background = new SolidColorBrush(Color.Parse("#20FF9500")),
                BorderBrush = new SolidColorBrush(Color.Parse("#55FF9500")),
                BorderThickness = new Thickness(1),
                Child = new StackPanel
                {
                    Spacing = 4,
                    Children =
                    {
                        new TextBlock { Text = cluster.Blindspot.Value.BadgeTitle(), FontSize = 12, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse("#FFB74D")) },
                        new TextBlock { Text = cluster.Blindspot.Value.Explanation(), FontSize = 11.5, Foreground = new SolidColorBrush(Color.Parse("#FFE0B2")), TextWrapping = TextWrapping.Wrap }
                    }
                }
            });
        }

        // Instant Spectrum Synthesis
        var synth = _reader.SynthesizeCluster(cluster);
        var synthStack = new StackPanel { Spacing = 8 };
        synthStack.Children.Add(new TextBlock { Text = "INSTANT SPECTRUM SYNTHESIS", FontSize = 10.5, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse("#7FB5FF")), LetterSpacing = 0.7 });
        foreach (var fact in synth.SharedFacts)
            synthStack.Children.Add(new TextBlock { Text = $"• {fact}", FontSize = 12, Foreground = new SolidColorBrush(Color.Parse("#D7E5F5")), TextWrapping = TextWrapping.Wrap });

        if (synth.FramingAngles.Count > 1)
        {
            synthStack.Children.Add(new TextBlock { Text = "HOW FRAMING DIFFERS", FontSize = 10, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse("#9FB3C8")), Margin = new Thickness(0, 6, 0, 0) });
            foreach (var (name, bias, angle, hex) in synth.FramingAngles.Take(4))
            {
                synthStack.Children.Add(new Border
                {
                    BorderBrush = new SolidColorBrush(Color.Parse(hex)),
                    BorderThickness = new Thickness(2.5, 0, 0, 0),
                    Padding = new Thickness(8, 3),
                    Child = new StackPanel
                    {
                        Children =
                        {
                            new TextBlock { Text = $"{name} · {bias}", FontSize = 10.5, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse(hex)) },
                            new TextBlock { Text = angle, FontSize = 11.5, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap }
                        }
                    }
                });
            }
        }
        PerspectivesContentPanel.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(12),
            Background = new SolidColorBrush(Color.Parse("#14FFFFFF")),
            BorderBrush = new SolidColorBrush(Color.Parse("#22FFFFFF")),
            BorderThickness = new Thickness(1),
            Child = synthStack
        });

        // Bias Filter Pills
        var filterRow = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var (key, label) in new[] { ("all", "All"), ("left", "Left"), ("center", "Center"), ("right", "Right"), ("ind", "Indep.") })
        {
            bool active = _perspectivesBiasFilter == key;
            var fb = new Button
            {
                Content = label,
                Margin = new Thickness(0, 0, 5, 5),
                Padding = new Thickness(9, 4),
                CornerRadius = new CornerRadius(10),
                FontSize = 11,
                FontWeight = FontWeight.SemiBold,
                Foreground = Brushes.White,
                Background = new SolidColorBrush(Color.Parse(active ? "#4400E5FF" : "#18FFFFFF")),
                BorderBrush = new SolidColorBrush(Color.Parse(active ? "#8000E5FF" : "#22FFFFFF")),
                BorderThickness = new Thickness(1)
            };
            fb.Click += (_, _) => { _perspectivesBiasFilter = key; RenderPerspectivesPane(); };
            filterRow.Children.Add(fb);
        }
        PerspectivesContentPanel.Children.Add(filterRow);

        // Filtered Outlet Coverage Rows
        var covItems = cluster.Coverage.Where(c => _perspectivesBiasFilter switch
        {
            "left" => c.Outlet.Bias.MacroSide() == "left",
            "center" => c.Outlet.Bias.MacroSide() == "center",
            "right" => c.Outlet.Bias.MacroSide() == "right",
            "ind" => c.Outlet.Bias == MediaBias.Independent,
            _ => true
        }).OrderBy(c => c.Outlet.Bias.SortOrder()).ToList();

        foreach (var cov in covItems)
        {
            var covBtn = new Button
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(11, 9),
                CornerRadius = new CornerRadius(12),
                Background = new SolidColorBrush(Color.Parse("#14FFFFFF")),
                BorderBrush = new SolidColorBrush(Color.Parse("#22FFFFFF")),
                BorderThickness = new Thickness(1),
                Content = new StackPanel
                {
                    Spacing = 4,
                    Children =
                    {
                        new StackPanel
                        {
                            Orientation = Orientation.Horizontal,
                            Spacing = 6,
                            Children =
                            {
                                new TextBlock { Text = cov.Outlet.DisplayName, FontSize = 11.5, FontWeight = FontWeight.Bold, Foreground = Brushes.White },
                                BuildOutletMicroBadge(cov.Outlet),
                                new TextBlock { Text = FormatRelativeTime(cov.Article.PublishDate), FontSize = 10.5, Foreground = new SolidColorBrush(Color.Parse("#8AA0B8")) }
                            }
                        },
                        new TextBlock { Text = cov.Article.Title, FontSize = 12, Foreground = new SolidColorBrush(Color.Parse("#D0DFEE")), TextWrapping = TextWrapping.Wrap }
                    }
                }
            };
            covBtn.Click += (_, _) => _ = OpenArticleInReaderAsync(cov.Article, cluster);
            PerspectivesContentPanel.Children.Add(covBtn);
        }
    }

    private async Task ExpandCurrentArticleClusterAsync()
    {
        if (_selectedItem == null) return;
        PerspectivesSubtitle.Text = "Searching cross-spectrum sources...";
        var baseCluster = _selectedCluster ?? StoryClusterEngine.ClusterArticles([_selectedItem], _intel).FirstOrDefault();
        if (baseCluster == null) return;

        var query = StoryClusterEngine.BuildDiscoveryQuery(baseCluster);
        if (string.IsNullOrWhiteSpace(query))
            query = string.Join(" ", _selectedItem.Title.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(6));

        var extra = await _reader.ExpandSpectrumForQueryAsync(query);
        if (extra.Count > 0)
        {
            _selectedCluster = StoryClusterEngine.MergeExpandedArticles(baseCluster, extra, _intel);
            _clusterByUrl[StoryClusterEngine.NormalizeArticleUrl(_selectedItem.Link)] = _selectedCluster;
        }
        RenderPerspectivesPane();
    }

    private void UpdateReaderChromeControls()
    {
        ReaderThemeBtn.Content = _readerTheme == "sepia" ? "Sepia" : "Dark";
        FontScaleText.Text = $"{(int)Math.Round(_fontScale * 100)}%";
        if (_selectedItem != null)
        {
            bool rl = _articles.IsSaved(_selectedItem.Link, SavedArticleType.ReadLater);
            bool fav = _articles.IsSaved(_selectedItem.Link, SavedArticleType.Favorite);
            ReaderBookmarkBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Bookmark, 13, new SolidColorBrush(Color.Parse(rl ? "#00E5FF" : "#9FB3C8")), rl ? 2.3 : 1.9);
            ReaderFavBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Star, 13, new SolidColorBrush(Color.Parse(fav ? "#FFCC00" : "#9FB3C8")), fav ? 2.3 : 1.9);
        }
    }

    // ── Modals: Media Diet, Source Transparency, Manage Feeds ────────────────

    private void OpenSourceModal(MediaOutletProfile outlet)
    {
        SourceModalTitle.Text = outlet.DisplayName;
        SourceModalContentPanel.Children.Clear();
        SourceModalContentPanel.Children.Add(new TextBlock
        {
            Text = $"{outlet.Domain}  ·  {outlet.CountryCode}  ·  {outlet.LanguageCode.ToUpperInvariant()}",
            FontSize = 12,
            Foreground = new SolidColorBrush(Color.Parse("#9FB3C8"))
        });

        SourceModalContentPanel.Children.Add(BuildInfoRow("Bias Rating", outlet.Bias.DisplayLabel()));
        SourceModalContentPanel.Children.Add(BuildInfoRow("Factuality", $"{outlet.Factuality.DisplayLabel()} ({outlet.FactualityScore}/100)"));
        SourceModalContentPanel.Children.Add(BuildInfoRow("Ownership", $"{outlet.OwnershipType.DisplayLabel()} — {outlet.OwnerName}"));
        if (!string.IsNullOrWhiteSpace(outlet.FundingSummary))
            SourceModalContentPanel.Children.Add(new TextBlock { Text = outlet.FundingSummary, FontSize = 12, Foreground = new SolidColorBrush(Color.Parse("#C0D2E6")), TextWrapping = TextWrapping.Wrap });

        var openBtn = new Button
        {
            Content = $"Open {outlet.Domain} in Prism ↗",
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(12, 9),
            Margin = new Thickness(0, 8, 0, 0),
            Background = new SolidColorBrush(Color.Parse("#2B00E5FF")),
            BorderBrush = new SolidColorBrush(Color.Parse("#6600E5FF")),
            BorderThickness = new Thickness(1),
            Foreground = Brushes.White,
            FontWeight = FontWeight.SemiBold
        };
        openBtn.Click += (_, _) =>
        {
            SourceModal.IsVisible = false;
            ReaderOverlay.IsVisible = false;
            UpdateReaderWebViewAirspace();
            OpenInPrismRequested?.Invoke($"https://{outlet.Domain}", outlet.DisplayName);
        };
        SourceModalContentPanel.Children.Add(openBtn);
        SourceModal.IsVisible = true;
        UpdateReaderWebViewAirspace();
    }

    private void UpdateReaderWebViewAirspace()
    {
        bool hideWebView = !ReaderOverlay.IsVisible
            || ReaderLoadingOverlay.IsVisible
            || SourceModal.IsVisible
            || MediaDietModal.IsVisible
            || ManageFeedsModal.IsVisible
            || _externalOverlayActive
            || ReaderFallbackScroll.IsVisible;
        ReaderWebViewHost.IsVisible = !hideWebView;
        if (_readerWebView != null)
            _readerWebView.IsVisible = !hideWebView;
    }

    private void RenderMediaDietModal()
    {
        var diet = _reader.GetMediaDiet();
        DietPeriodText.Text = $"{diet.PeriodMonth} · {diet.TotalReads} unique articles read · {diet.BalanceLabel}";
        MediaDietContentPanel.Children.Clear();

        var bar = new Grid { Height = 14 };
        bar.ColumnDefinitions.Add(new ColumnDefinition(Math.Max(0.1, diet.LeftCount), GridUnitType.Star));
        bar.ColumnDefinitions.Add(new ColumnDefinition(Math.Max(0.1, diet.CenterCount), GridUnitType.Star));
        bar.ColumnDefinitions.Add(new ColumnDefinition(Math.Max(0.1, diet.RightCount), GridUnitType.Star));
        bar.ColumnDefinitions.Add(new ColumnDefinition(Math.Max(0.1, diet.IndependentCount), GridUnitType.Star));
        string[] colors = ["#3B82F6", "#A855F7", "#EF4444", "#10B981"];
        for (int i = 0; i < 4; i++)
        {
            var seg = new Border { Background = new SolidColorBrush(Color.Parse(colors[i])) };
            Grid.SetColumn(seg, i);
            bar.Children.Add(seg);
        }
        MediaDietContentPanel.Children.Add(new Border { CornerRadius = new CornerRadius(7), ClipToBounds = true, Child = bar });

        var legend = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*,*,*") };
        var stats = new (string Label, int Pct, string Hex)[]
        {
            ("Left", diet.LeftPercent, "#3B82F6"),
            ("Center", diet.CenterPercent, "#A855F7"),
            ("Right", diet.RightPercent, "#EF4444"),
            ("Indep.", diet.IndependentPercent, "#10B981")
        };
        for (int i = 0; i < stats.Length; i++)
        {
            var st = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                Children =
                {
                    new TextBlock { Text = $"{stats[i].Pct}%", FontSize = 18, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse(stats[i].Hex)), HorizontalAlignment = HorizontalAlignment.Center },
                    new TextBlock { Text = stats[i].Label, FontSize = 11, Foreground = new SolidColorBrush(Color.Parse("#9FB3C8")), HorizontalAlignment = HorizontalAlignment.Center }
                }
            };
            Grid.SetColumn(st, i);
            legend.Children.Add(st);
        }
        MediaDietContentPanel.Children.Add(legend);

        MediaDietContentPanel.Children.Add(BuildInfoRow("High / Very High Factuality", $"{diet.HighFactualityPercent}% of tracked reads"));
        MediaDietContentPanel.Children.Add(BuildInfoRow("Independent / Public / Nonprofit", $"{diet.IndependentOwnerPercent}% of tracked reads"));
        MediaDietContentPanel.Children.Add(BuildInfoRow("Blindspot Stories Read", $"{diet.BlindspotReads}"));
    }

    private void RenderManageFeedsList()
    {
        FeedsManageListPanel.Children.Clear();
        foreach (var f in _rss.Feeds)
        {
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            var info = new StackPanel { Spacing = 1 };
            info.Children.Add(new TextBlock { Text = f.Name, FontSize = 13, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White });
            info.Children.Add(new TextBlock { Text = $"{f.Category} · {f.Url}", FontSize = 11, Foreground = new SolidColorBrush(Color.Parse("#8AA0B8")), TextTrimming = TextTrimming.CharacterEllipsis });
            Grid.SetColumn(info, 0);
            row.Children.Add(info);

            var del = new Button
            {
                Content = VectorIcons.CreateStrokeIcon(VectorIcons.Trash, 12, new SolidColorBrush(Color.Parse("#FF8A80")), 1.9),
                Background = new SolidColorBrush(Color.Parse("#1AFF453A")),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(8, 6),
                Margin = new Thickness(8, 0, 0, 0)
            };
            del.Click += async (_, _) =>
            {
                var subs = await _rss.GetSubscriptionsAsync();
                var match = subs.FirstOrDefault(s => string.Equals(s.Url, f.Url, StringComparison.OrdinalIgnoreCase));
                if (match != null) await _rss.DeleteSubscriptionAsync(match.Id);
                await _rss.InitializeCustomFeedsAsync();
                PopulateFeedPickers();
                RenderManageFeedsList();
            };
            Grid.SetColumn(del, 1);
            row.Children.Add(del);

            FeedsManageListPanel.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(12, 8),
                Background = new SolidColorBrush(Color.Parse("#12FFFFFF")),
                BorderBrush = new SolidColorBrush(Color.Parse("#1EFFFFFF")),
                BorderThickness = new Thickness(1),
                Child = row
            });
        }
    }

    // ── Event Handlers ────────────────────────────────────────────────────────

    private void OnBackClick(object? sender, RoutedEventArgs e) => NavigateBackRequested?.Invoke();

    private void OnSearchToggleClick(object? sender, RoutedEventArgs e)
    {
        bool open = !SearchBox.IsVisible;
        SearchBox.IsVisible = open;
        SearchClearBtn.IsVisible = open && !string.IsNullOrEmpty(SearchBox.Text);
        if (open) SearchBox.Focus();
        else { SearchBox.Text = ""; _searchQuery = ""; RenderFeedStream(); }
    }

    private void OnSearchChanged(object? sender, TextChangedEventArgs e)
    {
        _searchQuery = SearchBox.Text?.Trim() ?? "";
        SearchClearBtn.IsVisible = !string.IsNullOrEmpty(_searchQuery);
        RenderFeedStream();
    }

    private void OnSearchClearClick(object? sender, RoutedEventArgs e)
    {
        SearchBox.Text = "";
        _searchQuery = "";
        SearchClearBtn.IsVisible = false;
        RenderFeedStream();
    }

    private async void OnRefreshClick(object? sender, RoutedEventArgs e)
    {
        if (_selectedSourceUrl == "__all__")
            await LoadAllNewsConsolidatedAsync(forceRefresh: true);
        else
            await _rss.ReloadCurrentFeedAsync();
    }

    private void OnCategoryChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_suppressComboEvents) return;
        _selectedCategory = CategoryCombo.SelectedItem?.ToString() ?? "All";
        RenderFeedStream();
    }

    private async void OnSourceChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_suppressComboEvents || SourceCombo.SelectedItem is not SourceOption opt) return;
        _selectedSourceUrl = opt.Url;
        if (_selectedSourceUrl == "__all__")
            await LoadAllNewsConsolidatedAsync(forceRefresh: false);
        else
        {
            var feed = _rss.Feeds.FirstOrDefault(f => f.Url.Equals(_selectedSourceUrl, StringComparison.OrdinalIgnoreCase));
            if (feed != null) _rss.SelectFeed(feed);
        }
    }

    private void OnMultiOnlyChanged(object? sender, RoutedEventArgs e)
    {
        _multiOnly = MultiOnlyToggle.IsChecked == true;
        RenderFeedStream();
    }

    private void OnLensMultiClick(object? sender, RoutedEventArgs e)
    {
        _lensSubMode = "multi";
        UpdateLensButtons();
        RenderFeedStream();
    }

    private void OnLensBlindspotClick(object? sender, RoutedEventArgs e)
    {
        _lensSubMode = "blindspots";
        UpdateLensButtons();
        RenderFeedStream();
    }

    private async void OnExpandSpectrumClick(object? sender, RoutedEventArgs e)
    {
        if (_expandingSpectrum) return;
        _expandingSpectrum = true;
        ExpandSpectrumBtn.IsEnabled = false;
        ExpandSpectrumBtn.Content = "Expanding...";
        try
        {
            var topSeeds = _clusters.Where(c => c.HasMultipleSources || c.LeadArticle != null).Take(3).ToList();
            var added = new List<RssItem>();
            foreach (var c in topSeeds)
            {
                var q = StoryClusterEngine.BuildDiscoveryQuery(c);
                if (string.IsNullOrWhiteSpace(q))
                    q = string.Join(" ", c.CanonicalTitle.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(5));
                var found = await _reader.ExpandSpectrumForQueryAsync(q);
                added.AddRange(found);
            }
            if (added.Count > 0)
            {
                var existing = new HashSet<string>(_allItems.Select(i => StoryClusterEngine.NormalizeArticleUrl(i.Link)), StringComparer.OrdinalIgnoreCase);
                foreach (var it in added)
                {
                    var norm = StoryClusterEngine.NormalizeArticleUrl(it.Link);
                    if (existing.Add(norm)) _allItems.Add(it);
                }
                RebuildClustersAndRender();
                StatusText.Text = $"Spectrum expanded: +{added.Count} cross-outlet reports discovered.";
            }
        }
        finally
        {
            _expandingSpectrum = false;
            ExpandSpectrumBtn.IsEnabled = true;
            ExpandSpectrumBtn.Content = "Expand Spectrum";
        }
    }

    private void OnCloseReaderClick(object? sender, RoutedEventArgs e)
    {
        _extractCts?.Cancel();
        ReaderOverlay.IsVisible = false;
        _perspectivesOpen = false;
        PerspectivesPane.IsVisible = false;
        UpdateReaderWebViewAirspace();
    }

    private void OnReaderOutletClick(object? sender, RoutedEventArgs e)
    {
        if (_selectedItem != null)
            OpenSourceModal(_intel.ResolveArticle(_selectedItem));
    }

    private void OnReaderThemeToggleClick(object? sender, RoutedEventArgs e)
    {
        _readerTheme = _readerTheme == "sepia" ? "dark" : "sepia";
        LinuxSettingsService.Update(s => s.NewsReaderTheme = _readerTheme);
        UpdateReaderChromeControls();
        if (_selectedExtracted != null) RenderArticleInReader(_selectedExtracted);
    }

    private void OnFontSmallerClick(object? sender, RoutedEventArgs e)
    {
        _fontScale = Math.Max(0.8, Math.Round(_fontScale - 0.1, 2));
        LinuxSettingsService.Update(s => s.NewsReaderFontScale = _fontScale);
        UpdateReaderChromeControls();
        if (_selectedExtracted != null) RenderArticleInReader(_selectedExtracted);
    }

    private void OnFontLargerClick(object? sender, RoutedEventArgs e)
    {
        _fontScale = Math.Min(1.5, Math.Round(_fontScale + 0.1, 2));
        LinuxSettingsService.Update(s => s.NewsReaderFontScale = _fontScale);
        UpdateReaderChromeControls();
        if (_selectedExtracted != null) RenderArticleInReader(_selectedExtracted);
    }

    private void OnTogglePerspectivesClick(object? sender, RoutedEventArgs e)
    {
        _perspectivesOpen = !_perspectivesOpen;
        RenderPerspectivesPane();
    }

    private async void OnReaderBookmarkClick(object? sender, RoutedEventArgs e)
    {
        if (_selectedItem == null) return;
        var outlet = _intel.ResolveArticle(_selectedItem);
        await _articles.ToggleArticleAsync(_selectedItem, outlet.DisplayName, _selectedItem.PublicationIconUrl, SavedArticleType.ReadLater);
        UpdateReaderChromeControls();
        RenderSubTabs();
    }

    private async void OnReaderFavoriteClick(object? sender, RoutedEventArgs e)
    {
        if (_selectedItem == null) return;
        var outlet = _intel.ResolveArticle(_selectedItem);
        await _articles.ToggleArticleAsync(_selectedItem, outlet.DisplayName, _selectedItem.PublicationIconUrl, SavedArticleType.Favorite);
        UpdateReaderChromeControls();
        RenderSubTabs();
    }

    private void OnReaderOpenInPrismClick(object? sender, RoutedEventArgs e)
    {
        if (_selectedItem == null) return;
        ReaderOverlay.IsVisible = false;
        UpdateReaderWebViewAirspace();
        OpenInPrismRequested?.Invoke(_selectedExtracted?.CanonicalUrl ?? _selectedItem.Link, _selectedItem.Title);
    }

    private void OnReaderExternalClick(object? sender, RoutedEventArgs e)
    {
        var url = _selectedExtracted?.CanonicalUrl ?? _selectedItem?.Link;
        if (string.IsNullOrWhiteSpace(url)) return;
        try { Process.Start(new ProcessStartInfo("xdg-open", url) { UseShellExecute = false }); } catch { }
    }

    private void OnHideRelatedClick(object? sender, RoutedEventArgs e)
    {
        _relatedHidden = true;
        RelatedStoriesBar.IsVisible = false;
    }

    private void OnOpenMediaDietClick(object? sender, RoutedEventArgs e)
    {
        RenderMediaDietModal();
        MediaDietModal.IsVisible = true;
        UpdateReaderWebViewAirspace();
    }

    private void OnCloseMediaDietClick(object? sender, RoutedEventArgs e) { MediaDietModal.IsVisible = false; UpdateReaderWebViewAirspace(); }

    private void OnResetMediaDietClick(object? sender, RoutedEventArgs e)
    {
        _reader.ResetMediaDiet();
        RenderHeaderDietBar();
        RenderMediaDietModal();
    }

    private void OnCloseSourceModalClick(object? sender, RoutedEventArgs e) { SourceModal.IsVisible = false; UpdateReaderWebViewAirspace(); }

    private void OnOpenManageFeedsClick(object? sender, RoutedEventArgs e)
    {
        RenderManageFeedsList();
        AddFeedStatusText.Text = "";
        DiscoverResultsPanel.Children.Clear();
        DiscoverResultsPanel.IsVisible = false;
        ManageFeedsModal.IsVisible = true;
        UpdateReaderWebViewAirspace();
    }

    private void OnDiscoverFeedKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { OnDiscoverFeedsClick(sender, e); e.Handled = true; }
    }

    private async void OnDiscoverFeedsClick(object? sender, RoutedEventArgs e)
    {
        var q = DiscoverFeedBox.Text?.Trim() ?? "";
        if (q.Length < 2) { AddFeedStatusText.Text = "Type at least 2 characters to search feeds."; return; }
        DiscoverFeedBtn.IsEnabled = false;
        DiscoverFeedBtn.Content = "...";
        DiscoverResultsPanel.Children.Clear();
        DiscoverResultsPanel.IsVisible = true;
        try
        {
            var results = await _rss.DiscoverFeedsAsync(q);
            if (results.Count == 0)
            {
                DiscoverResultsPanel.Children.Add(new TextBlock { Text = "No matching RSS/Atom feeds found.", FontSize = 11.5, Foreground = new SolidColorBrush(Color.Parse("#8AA0B8")) });
                return;
            }
            var userId = App.Services.GetRequiredService<LinuxAuthService>().CurrentUserId ?? "local";
            foreach (var r in results.Take(8))
            {
                var res = r;
                var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8 };
                var info = new StackPanel { Spacing = 1 };
                info.Children.Add(new TextBlock { Text = string.IsNullOrWhiteSpace(res.Name) ? PrismSearchEngineHelper.ExtractCleanDomain(res.Url) : res.Name, FontSize = 12, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis });
                info.Children.Add(new TextBlock { Text = res.Url, FontSize = 10.5, Foreground = new SolidColorBrush(Color.Parse("#8AA0B8")), TextTrimming = TextTrimming.CharacterEllipsis });
                Grid.SetColumn(info, 0);
                row.Children.Add(info);

                var subBtn = new Button
                {
                    Content = "+ Subscribe",
                    Padding = new Thickness(9, 4),
                    CornerRadius = new CornerRadius(8),
                    FontSize = 11,
                    FontWeight = FontWeight.SemiBold,
                    Background = new SolidColorBrush(Color.Parse("#2B00E5FF")),
                    BorderBrush = new SolidColorBrush(Color.Parse("#5500E5FF")),
                    BorderThickness = new Thickness(1),
                    Foreground = Brushes.White
                };
                subBtn.Click += async (_, _) =>
                {
                    subBtn.IsEnabled = false;
                    try
                    {
                        var cat = NewFeedCategoryCombo.SelectedItem?.ToString() ?? "General";
                        var feedName = string.IsNullOrWhiteSpace(res.Name) ? PrismSearchEngineHelper.ExtractCleanDomain(res.Url) : res.Name;
                        await _rss.AddFeedAsync(res.Url, feedName, cat, userId, res.IconUrl);
                        subBtn.Content = "Added";
                        AddFeedStatusText.Text = $"Subscribed to '{feedName}'.";
                        PopulateFeedPickers();
                        RenderManageFeedsList();
                    }
                    catch (Exception ex)
                    {
                        subBtn.IsEnabled = true;
                        AddFeedStatusText.Text = $"Subscribe error: {ex.Message}";
                    }
                };
                Grid.SetColumn(subBtn, 1);
                row.Children.Add(subBtn);

                DiscoverResultsPanel.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(9),
                    Padding = new Thickness(10, 6),
                    Background = new SolidColorBrush(Color.Parse("#12FFFFFF")),
                    Child = row
                });
            }
        }
        catch (Exception ex)
        {
            DiscoverResultsPanel.Children.Add(new TextBlock { Text = $"Discovery error: {ex.Message}", FontSize = 11.5, Foreground = new SolidColorBrush(Color.Parse("#FF8A80")) });
        }
        finally
        {
            DiscoverFeedBtn.IsEnabled = true;
            DiscoverFeedBtn.Content = "Search";
        }
    }

    private void OnCloseManageFeedsClick(object? sender, RoutedEventArgs e) { ManageFeedsModal.IsVisible = false; UpdateReaderWebViewAirspace(); }

    private async void OnAddFeedSubmitClick(object? sender, RoutedEventArgs e)
    {
        var name = NewFeedNameBox.Text?.Trim() ?? "";
        var url = NewFeedUrlBox.Text?.Trim() ?? "";
        var cat = NewFeedCategoryCombo.SelectedItem?.ToString() ?? "General";
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out _))
        {
            AddFeedStatusText.Text = "Please enter a valid http(s) RSS/Atom URL.";
            return;
        }
        if (string.IsNullOrWhiteSpace(name))
            name = PrismSearchEngineHelper.ExtractCleanDomain(url);

        AddFeedSubmitBtn.IsEnabled = false;
        AddFeedStatusText.Text = "Adding feed...";
        try
        {
            var userId = App.Services.GetRequiredService<LinuxAuthService>().CurrentUserId ?? "local";
            await _rss.AddFeedAsync(url, name, cat, userId);
            NewFeedNameBox.Text = "";
            NewFeedUrlBox.Text = "";
            AddFeedStatusText.Text = $"Added '{name}'.";
            PopulateFeedPickers();
            RenderManageFeedsList();
        }
        catch (Exception ex)
        {
            AddFeedStatusText.Text = $"Error: {ex.Message}";
        }
        finally
        {
            AddFeedSubmitBtn.IsEnabled = true;
        }
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    private static Button MakeMiniIconBtn(string path, string colorHex, string tip, bool active)
    {
        var btn = new Button
        {
            Width = 30,
            Height = 30,
            Padding = new Thickness(0),
            CornerRadius = new CornerRadius(10),
            Background = new SolidColorBrush(Color.Parse(active ? "#2600E5FF" : "#12FFFFFF")),
            BorderBrush = new SolidColorBrush(Color.Parse(active ? "#5500E5FF" : "#1EFFFFFF")),
            BorderThickness = new Thickness(1),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Content = VectorIcons.CreateStrokeIcon(path, 12.5, new SolidColorBrush(Color.Parse(colorHex)), active ? 2.2 : 1.8)
        };
        ToolTip.SetTip(btn, tip);
        return btn;
    }

    private static Border BuildInfoRow(string label, string value) => new()
    {
        CornerRadius = new CornerRadius(10),
        Padding = new Thickness(12, 8),
        Background = new SolidColorBrush(Color.Parse("#12FFFFFF")),
        Child = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(1, GridUnitType.Star) },
            Children =
            {
                SetCol(new TextBlock { Text = label, FontSize = 12, Foreground = new SolidColorBrush(Color.Parse("#9FB3C8")) }, 0),
                SetCol(new TextBlock { Text = value, FontSize = 12.5, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Right, TextWrapping = TextWrapping.Wrap }, 1)
            }
        }
    };

    private static Control SetCol(Control c, int col) { Grid.SetColumn(c, col); return c; }

    private string GetArticleCategory(string? url)
    {
        var key = StoryClusterEngine.NormalizeArticleUrl(url);
        if (string.IsNullOrEmpty(key)) return "";
        lock (_articleCategoryByUrl)
            return _articleCategoryByUrl.TryGetValue(key, out var c) ? c : "";
    }

    private static RssItem MapSavedToRss(LocalSavedArticle s) => new()
    {
        Title = s.Title,
        Link = s.ArticleUrl,
        Description = s.Description,
        ImageUrl = s.ImageUrl,
        PublishDate = s.ArticleDate,
        Author = s.Author,
        PublicationName = s.PublicationName,
        PublicationIconUrl = s.PublicationIconUrl
    };

    private static string FormatRelativeTime(DateTime dt)
    {
        if (dt == default) return "";
        var span = DateTime.Now - dt.ToLocalTime();
        if (span.TotalMinutes < 1) return "Just now";
        if (span.TotalMinutes < 60) return $"{(int)span.TotalMinutes}m ago";
        if (span.TotalHours < 24) return $"{(int)span.TotalHours}h ago";
        if (span.TotalDays < 7) return $"{(int)span.TotalDays}d ago";
        return dt.ToString("MMM d");
    }
}
