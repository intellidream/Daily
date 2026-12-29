using System.Diagnostics;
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
/// Full macOS-parity News &amp; Media Intelligence Studio matching NewsFeedView.swift,
/// NewsArticleCard.swift, NewsReaderView.swift, BiasSpectrumBar.swift,
/// SourceTransparencyPopover.swift, PerspectivesComparisonPane.swift, and NewsFeedsManagementSheet.swift.
/// </summary>
public partial class NewsView : UserControl
{
    private readonly IRssFeedService _rss;
    private readonly IRssArticleService _articles;
    private readonly LinuxArticleReaderService _reader;
    private readonly MediaIntelligenceRegistry _intel = MediaIntelligenceRegistry.Shared;

    private AppUiSkin _skin = AppUiSkin.LiquidGlass;
    private bool _loaded;
    private string _libraryMode = "feed"; // "feed", "readlater", "favorites"
    private string _framingFilter = "all"; // "all", "multi", "reporting", "opinion", "investigation"
    private double _fontScale = 1.0;
    private bool _perspectivesOpen;

    private List<RssItem> _currentItems = [];
    private List<StoryCluster> _clusters = [];
    private readonly Dictionary<string, StoryCluster> _clusterByUrl = new(StringComparer.OrdinalIgnoreCase);
    private RssItem? _selectedItem;
    private ExtractedArticle? _selectedExtracted;
    private CancellationTokenSource? _extractCts;

    public event Action? NavigateBackRequested;
    public event Action<string, string>? OpenInPrismRequested;

    public NewsView()
    {
        InitializeComponent();
        _rss = App.Services.GetRequiredService<IRssFeedService>();
        _articles = App.Services.GetRequiredService<IRssArticleService>();
        _reader = App.Services.GetRequiredService<LinuxArticleReaderService>();

        _rss.OnFeedChanged += () => Dispatcher.UIThread.Post(RenderFeeds);
        _rss.OnItemsUpdated += () => Dispatcher.UIThread.Post(() =>
        {
            _currentItems = _rss.Items.ToList();
            RebuildClusters();
            RenderArticles();
            StatusText.Text = _rss.Error ?? $"Loaded {_currentItems.Count} articles ({_clusters.Count(c => c.HasMultipleSources)} multi-source stories) from {_rss.CurrentFeed?.Name}.";
        });

        MountIcons();
        ApplySkin(_skin);
        RenderLibraryViews();
        RenderFilterChips();
        RenderWelcomeReader();
    }

    private void MountIcons()
    {
        var white = Brushes.White;
        BackBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.ChevronLeft, 14, white, 2.2);
        ReloadBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Refresh, 14, new SolidColorBrush(Color.Parse("#D0DCEB")), 1.9);
        BookmarkBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Bookmark, 13, new SolidColorBrush(Color.Parse("#9FB3C8")), 1.9);
        FavoriteBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Star, 13, new SolidColorBrush(Color.Parse("#9FB3C8")), 1.9);
        OpenExternalBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.ExternalLink, 13, white, 1.9);
        FeedsModalCloseBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Close, 13, white, 2.0);
    }

    public async Task EnsureLoadedAsync()
    {
        if (!_loaded)
        {
            _loaded = true;
            IntelBadgeText.Text = $"Media Intelligence: {_intel.CatalogCount} outlets (local zero-egress)";
            await _rss.InitializeCustomFeedsAsync();
            await _articles.InitializeAsync();
            RenderFeeds();
            if (_rss.Feeds.Count > 0)
            {
                StatusText.Text = "Loading feed...";
                await _rss.LoadFeedAsync(_rss.CurrentFeed ?? _rss.Feeds[0]);
            }
        }
    }

    public void ApplySkin(AppUiSkin skin)
    {
        _skin = skin;
        var isLcars = skin.IsLcars();
        var p = LcarsPalette.ForSkin(skin);
        LcarsHeaderRule.IsVisible = isLcars;
        if (isLcars)
        {
            TitleText.Text = "SUBSPACE // NEWS";
            TitleText.Foreground = new SolidColorBrush(p.Primary);
            LcarsHeaderLabel.Foreground = new SolidColorBrush(p.Primary);
        }
        else
        {
            TitleText.Text = "News & Media Intelligence";
            TitleText.Foreground = Brushes.White;
        }

        foreach (var c in new[] { FeedsCard, ArticlesCard, ReaderToolbarCard, ReaderCard, PerspectivesPane })
            LiquidGlassCardStyle.ApplyTo(c, skin, 18, keepPadding: true);

        RenderFeeds();
        RenderArticles();
        if (_selectedExtracted != null) RenderExtractedArticle(_selectedExtracted);
    }

    // ── Clustering ─────────────────────────────────────────────────────────

    private void RebuildClusters()
    {
        _clusterByUrl.Clear();
        try
        {
            _clusters = StoryClusterEngine.ClusterArticles(_currentItems, _intel);
            foreach (var c in _clusters)
            {
                foreach (var cov in c.Coverage)
                    if (!string.IsNullOrWhiteSpace(cov.Article.Link))
                        _clusterByUrl[cov.Article.Link] = c;
            }
        }
        catch { _clusters = []; }
    }

    private StoryCluster? ClusterFor(RssItem item) =>
        !string.IsNullOrWhiteSpace(item.Link) && _clusterByUrl.TryGetValue(item.Link, out var c) ? c : null;

    // ── Column 1: Library Views & Subscriptions ────────────────────────────

    private void RenderLibraryViews()
    {
        LibraryViewsPanel.Children.Clear();
        var views = new (string Id, string Label, string Icon)[]
        {
            ("feed", "Active Feed", VectorIcons.News),
            ("readlater", "Read Later", VectorIcons.Bookmark),
            ("favorites", "Favorites", VectorIcons.Star)
        };
        foreach (var (id, lbl, icon) in views)
        {
            var isSel = _libraryMode == id;
            var fg = isSel ? CyanBrush() : new SolidColorBrush(Color.Parse("#C0CFE0"));
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(VectorIcons.CreateStrokeIcon(icon, 13, fg, 1.9));
            row.Children.Add(new TextBlock { Text = lbl, FontSize = 12.5, FontWeight = isSel ? FontWeight.Bold : FontWeight.Medium, Foreground = fg });
            var btn = new Button
            {
                Content = row,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Background = isSel ? new SolidColorBrush(Color.Parse("#2400E5FF")) : Brushes.Transparent,
                BorderBrush = isSel ? new SolidColorBrush(Color.Parse("#4D00E5FF")) : Brushes.Transparent,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(9, 6),
                Cursor = new Cursor(StandardCursorType.Hand)
            };
            btn.Click += (_, _) =>
            {
                _libraryMode = id;
                RenderLibraryViews();
                RenderArticles();
            };
            LibraryViewsPanel.Children.Add(btn);
        }
    }

    private void RenderFeeds()
    {
        FeedsListPanel.Children.Clear();
        foreach (var feed in _rss.Feeds)
        {
            var isCur = _libraryMode == "feed" && _rss.CurrentFeed?.Url == feed.Url;
            var btn = new Button
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Background = new SolidColorBrush(Color.Parse(isCur ? "#2E00E5FF" : "#0DFFFFFF")),
                BorderBrush = new SolidColorBrush(Color.Parse(isCur ? "#6600E5FF" : "#14FFFFFF")),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(10, 7),
                Cursor = new Cursor(StandardCursorType.Hand),
                Content = new TextBlock
                {
                    Text = feed.Name,
                    FontSize = 12,
                    FontWeight = isCur ? FontWeight.Bold : FontWeight.Normal,
                    Foreground = isCur ? Brushes.White : new SolidColorBrush(Color.Parse("#D0DCEB")),
                    TextTrimming = TextTrimming.CharacterEllipsis
                }
            };
            btn.Click += async (_, _) =>
            {
                _libraryMode = "feed";
                RenderLibraryViews();
                StatusText.Text = $"Fetching {feed.Name}...";
                await _rss.LoadFeedAsync(feed, forceRefresh: false);
            };
            FeedsListPanel.Children.Add(btn);
        }
    }

    // ── Column 2: Filter Chips & Rich NewsArticleCards ─────────────────────

    private void RenderFilterChips()
    {
        FilterChipsPanel.Children.Clear();
        var chips = new (string Id, string Label)[]
        {
            ("all", "All"),
            ("multi", "Multi-Source"),
            ("reporting", "Reporting"),
            ("opinion", "Opinion"),
            ("investigation", "Investigation")
        };
        foreach (var (id, lbl) in chips)
        {
            var isSel = _framingFilter == id;
            var b = new Button
            {
                Content = lbl,
                Padding = new Thickness(10, 4),
                CornerRadius = new CornerRadius(12),
                FontSize = 11,
                FontWeight = FontWeight.SemiBold,
                Foreground = isSel ? CyanBrush() : MutedBrush(),
                Background = isSel ? new SolidColorBrush(Color.Parse("#2400E5FF")) : new SolidColorBrush(Color.Parse("#0FFFFFFF")),
                BorderBrush = isSel ? CyanBrush() : new SolidColorBrush(Color.Parse("#1AFFFFFF")),
                BorderThickness = new Thickness(1),
                Cursor = new Cursor(StandardCursorType.Hand)
            };
            b.Click += (_, _) => { _framingFilter = id; RenderFilterChips(); RenderArticles(); };
            FilterChipsPanel.Children.Add(b);
        }
    }

    private List<RssItem> GetDisplayedSourceItems()
    {
        if (_libraryMode == "readlater")
            return _articles.ReadLaterItems.Select(a => new RssItem { Title = a.Title, Link = a.ArticleUrl, Description = a.Description, ImageUrl = a.ImageUrl, PublishDate = a.ArticleDate, PublicationName = a.PublicationName, Author = a.Author }).ToList();
        if (_libraryMode == "favorites")
            return _articles.FavoriteItems.Select(a => new RssItem { Title = a.Title, Link = a.ArticleUrl, Description = a.Description, ImageUrl = a.ImageUrl, PublishDate = a.ArticleDate, PublicationName = a.PublicationName, Author = a.Author }).ToList();
        return _currentItems;
    }

    private void RenderArticles()
    {
        ArticlesListPanel.Children.Clear();
        var q = SearchBox.Text?.Trim() ?? "";
        var items = GetDisplayedSourceItems().Where(item =>
        {
            if (!string.IsNullOrEmpty(q)
                && !(item.Title ?? "").Contains(q, StringComparison.OrdinalIgnoreCase)
                && !(item.Description ?? "").Contains(q, StringComparison.OrdinalIgnoreCase))
                return false;

            if (_framingFilter == "multi") return ClusterFor(item)?.HasMultipleSources == true;
            if (_framingFilter is "reporting" or "opinion" or "investigation")
            {
                var tag = ArticleFramingAnalyzer.Classify(item.Title, item.Description, item.Link);
                return (_framingFilter == "reporting" && tag == ArticleFramingTag.StraightReporting)
                    || (_framingFilter == "opinion" && tag == ArticleFramingTag.Opinion)
                    || (_framingFilter == "investigation" && tag == ArticleFramingTag.Investigative);
            }
            return true;
        }).ToList();

        ArticleCountText.Text = items.Count.ToString();
        if (items.Count == 0)
        {
            ArticlesListPanel.Children.Add(new TextBlock
            {
                Text = _libraryMode == "feed" ? "No matching stories." : "No saved stories in this collection yet.",
                FontSize = 12, Foreground = MutedBrush(), Margin = new Thickness(8, 12), HorizontalAlignment = HorizontalAlignment.Center
            });
            return;
        }

        foreach (var item in items.Take(80))
            ArticlesListPanel.Children.Add(BuildArticleCard(item));
    }

    private Border BuildArticleCard(RssItem item)
    {
        var isSel = _selectedItem?.Link == item.Link;
        var outlet = _intel.ResolveArticle(item);
        var framing = ArticleFramingAnalyzer.Classify(item.Title, item.Description, item.Link);
        var cluster = ClusterFor(item);
        var isRl = _articles.IsSaved(item.Link ?? "", SavedArticleType.ReadLater);
        var isFav = _articles.IsSaved(item.Link ?? "", SavedArticleType.Favorite);

        var stack = new StackPanel { Spacing = 8 };

        // Header: Publisher + MicroBadge + Framing + Timestamp
        var hdr = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 6 };
        var hdrLeft = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, VerticalAlignment = VerticalAlignment.Center };
        hdrLeft.Children.Add(new TextBlock
        {
            Text = item.PublicationName ?? outlet.DisplayName,
            FontSize = 10.5, FontWeight = FontWeight.Bold, Foreground = CyanBrush(),
            MaxWidth = 115, TextTrimming = TextTrimming.CharacterEllipsis
        });
        hdrLeft.Children.Add(CreateMicroBadge(outlet, () => OpenSourceTransparencyModal(outlet)));
        if (framing != ArticleFramingTag.StraightReporting)
            hdrLeft.Children.Add(CreateFramingPill(framing));
        hdr.Children.Add(hdrLeft);
        var rel = new TextBlock { Text = RelativeTime(item.PublishDate), FontSize = 10, Foreground = MutedBrush(), VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(rel, 1); hdr.Children.Add(rel);
        stack.Children.Add(hdr);

        // Body: Headline + Excerpt + Optional Async Thumbnail
        var bodyGrid = new Grid { ColumnDefinitions = string.IsNullOrWhiteSpace(item.ImageUrl) ? new ColumnDefinitions("*") : new ColumnDefinitions("*,68"), ColumnSpacing = 10 };
        var txt = new StackPanel { Spacing = 4 };
        txt.Children.Add(new TextBlock { Text = item.Title ?? "(Untitled)", FontSize = 13.5, FontWeight = FontWeight.Bold, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, MaxLines = 3 });
        if (!string.IsNullOrWhiteSpace(item.Description))
            txt.Children.Add(new TextBlock { Text = item.Description.Trim(), FontSize = 11.5, Foreground = new SolidColorBrush(Color.Parse("#A8B8CC")), TextWrapping = TextWrapping.Wrap, MaxLines = 2 });
        bodyGrid.Children.Add(txt);

        if (!string.IsNullOrWhiteSpace(item.ImageUrl))
        {
            var thumbHost = new Border
            {
                Width = 68, Height = 68, CornerRadius = new CornerRadius(10), ClipToBounds = true,
                Background = new SolidColorBrush(Color.Parse("#14FFFFFF")), VerticalAlignment = VerticalAlignment.Top
            };
            Grid.SetColumn(thumbHost, 1);
            bodyGrid.Children.Add(thumbHost);
            _ = LoadThumbAsync(thumbHost, item.ImageUrl);
        }
        stack.Children.Add(bodyGrid);

        // Multi-Source Bias Spectrum Bar (when >=2 outlets cover story)
        if (cluster != null && cluster.HasMultipleSources)
        {
            var bar = BuildBiasSpectrumBar(cluster, compact: true, onCompare: () =>
            {
                _ = SelectArticleAsync(item);
                _perspectivesOpen = true;
                UpdatePerspectivesSplit();
            });
            stack.Children.Add(bar);
        }

        // Footer: Author + Bookmark + Star
        var ftr = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 6 };
        ftr.Children.Add(new TextBlock { Text = string.IsNullOrWhiteSpace(item.Author) ? "" : item.Author, FontSize = 10, Foreground = MutedBrush(), TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
        var acts = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var rlBtn = new Button
        {
            Content = VectorIcons.CreateStrokeIcon(VectorIcons.Bookmark, 11.5, isRl ? CyanBrush() : MutedBrush(), 2.0),
            Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(2), Cursor = new Cursor(StandardCursorType.Hand)
        };
        rlBtn.Click += async (_, e) => { e.Handled = true; await ToggleSavedAsync(item, SavedArticleType.ReadLater); };
        var favBtn = new Button
        {
            Content = isFav ? VectorIcons.CreateFillIcon(VectorIcons.Star, 11.5, new SolidColorBrush(Color.Parse("#FF9500"))) : VectorIcons.CreateStrokeIcon(VectorIcons.Star, 11.5, MutedBrush(), 2.0),
            Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(2), Cursor = new Cursor(StandardCursorType.Hand)
        };
        favBtn.Click += async (_, e) => { e.Handled = true; await ToggleSavedAsync(item, SavedArticleType.Favorite); };
        acts.Children.Add(rlBtn); acts.Children.Add(favBtn);
        Grid.SetColumn(acts, 1); ftr.Children.Add(acts);
        stack.Children.Add(ftr);

        var card = new Border
        {
            Padding = new Thickness(12, 10),
            CornerRadius = new CornerRadius(14),
            Background = new SolidColorBrush(Color.Parse(isSel ? "#2600E5FF" : "#0EFFFFFF")),
            BorderBrush = new SolidColorBrush(Color.Parse(isSel ? "#8000E5FF" : "#18FFFFFF")),
            BorderThickness = new Thickness(1),
            Cursor = new Cursor(StandardCursorType.Hand),
            Child = stack
        };
        card.PointerPressed += (_, _) => _ = SelectArticleAsync(item);
        return card;
    }

    private async Task LoadThumbAsync(Border host, string url)
    {
        var bmp = await _reader.TryFetchBitmapAsync(url);
        if (bmp == null) return;
        Dispatcher.UIThread.Post(() =>
        {
            host.Child = new Image { Source = bmp, Stretch = Stretch.UniformToFill };
        });
    }

    // ── Column 3: Distraction-Free Full Article Reader ─────────────────────

    private async Task SelectArticleAsync(RssItem item)
    {
        _extractCts?.Cancel();
        _extractCts = new CancellationTokenSource();
        var ct = _extractCts.Token;

        _selectedItem = item;
        _selectedExtracted = null;
        UpdateToolbarForItem(item);
        RenderArticles();
        UpdatePerspectivesSplit();
        ReaderScroll.Offset = Vector.Zero;

        // Show sleek extraction state immediately
        ReaderContentHost.Children.Clear();
        ReaderContentHost.Children.Add(new TextBlock { Text = item.Title ?? "(Untitled)", FontSize = 24 * _fontScale, FontWeight = FontWeight.Bold, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap });
        ReaderContentHost.Children.Add(new TextBlock { Text = "Extracting distraction-free full article (SmartReader → JSON-LD → Semantic HTML)...", FontSize = 13, Foreground = CyanBrush() });

        try
        {
            var extracted = await _reader.ExtractArticleAsync(item, ct);
            if (ct.IsCancellationRequested) return;
            _selectedExtracted = extracted;
            RenderExtractedArticle(extracted);
            StatusText.Text = $"{extracted.ExtractionMethod} • {extracted.WordCount:N0} words • {extracted.ReadingMinutes} min read";
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            StatusText.Text = $"Article extraction warning: {ex.Message}";
        }
    }

    private void UpdateToolbarForItem(RssItem item)
    {
        var outlet = _intel.ResolveArticle(item);
        OutletProfileText.Text = item.PublicationName ?? outlet.DisplayName;
        ToolbarMicroBadgeHost.Content = CreateMicroBadge(outlet, () => OpenSourceTransparencyModal(outlet));

        var cluster = ClusterFor(item);
        var hasMulti = cluster?.HasMultipleSources == true;
        PerspectivesToggleBtn.Content = hasMulti ? $"Perspectives ({cluster!.UniqueOutletCount})" : "Perspectives";
        PerspectivesToggleBtn.BorderBrush = hasMulti ? new SolidColorBrush(Color.Parse("#AF52DE")) : new SolidColorBrush(Color.Parse("#26FFFFFF"));

        var isRl = _articles.IsSaved(item.Link ?? "", SavedArticleType.ReadLater);
        var isFav = _articles.IsSaved(item.Link ?? "", SavedArticleType.Favorite);
        BookmarkBtn.Content = isRl
            ? VectorIcons.CreateFillIcon(VectorIcons.Bookmark, 13, CyanBrush())
            : VectorIcons.CreateStrokeIcon(VectorIcons.Bookmark, 13, MutedBrush(), 1.9);
        FavoriteBtn.Content = isFav
            ? VectorIcons.CreateFillIcon(VectorIcons.Star, 13, new SolidColorBrush(Color.Parse("#FF9500")))
            : VectorIcons.CreateStrokeIcon(VectorIcons.Star, 13, MutedBrush(), 1.9);
    }

    private void RenderWelcomeReader()
    {
        ReaderContentHost.Children.Clear();
        ReaderContentHost.Children.Add(new TextBlock { Text = "Daily News & Media Intelligence", FontSize = 24, FontWeight = FontWeight.Bold, Foreground = Brushes.White });
        ReaderContentHost.Children.Add(new TextBlock
        {
            Text = "Select any headline to extract a distraction-free full article with structured paragraphs, headings, quotes, inline photography, reading time, and offline Media Intelligence bias profiling across 200+ European, Romanian & global outlets.",
            FontSize = 14.5, LineHeight = 23, Foreground = new SolidColorBrush(Color.Parse("#C0CFE0")), TextWrapping = TextWrapping.Wrap
        });
    }

    private void RenderExtractedArticle(ExtractedArticle art)
    {
        ReaderContentHost.Children.Clear();
        var bodySize = 16.0 * _fontScale;
        var bodyLine = 27.0 * _fontScale;

        // 1. Hero Image (async)
        if (!string.IsNullOrWhiteSpace(art.HeroImageUrl))
        {
            var heroFrame = new Border
            {
                CornerRadius = new CornerRadius(14),
                ClipToBounds = true,
                MaxHeight = 360,
                Background = new SolidColorBrush(Color.Parse("#10FFFFFF")),
                IsVisible = false
            };
            ReaderContentHost.Children.Add(heroFrame);
            _ = Task.Run(async () =>
            {
                var bmp = await _reader.TryFetchBitmapAsync(art.HeroImageUrl);
                if (bmp == null) return;
                Dispatcher.UIThread.Post(() =>
                {
                    heroFrame.Child = new Image { Source = bmp, Stretch = Stretch.UniformToFill, MaxHeight = 360 };
                    heroFrame.IsVisible = true;
                });
            });
        }

        // 2. Title & Meta Line
        ReaderContentHost.Children.Add(new TextBlock
        {
            Text = art.Title,
            FontSize = 25 * _fontScale,
            FontWeight = FontWeight.Bold,
            LineHeight = 32 * _fontScale,
            Foreground = Brushes.White,
            TextWrapping = TextWrapping.Wrap
        });

        var metaParts = new List<string> { art.PublishDate.ToString("MMM d, yyyy HH:mm") };
        if (!string.IsNullOrWhiteSpace(art.Author)) metaParts.Add($"By {art.Author}");
        metaParts.Add($"{art.ReadingMinutes} min read");
        var metaRow = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        metaRow.Children.Add(new TextBlock { Text = string.Join("  •  ", metaParts), FontSize = 12, Foreground = MutedBrush(), Margin = new Thickness(0, 0, 10, 2) });
        metaRow.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(8),
            Background = new SolidColorBrush(Color.Parse(art.IsPaywalledOrPreview ? "#2BFF9500" : "#2200E676")),
            Padding = new Thickness(7, 2),
            Child = new TextBlock
            {
                Text = art.ExtractionMethod.ToUpperInvariant(),
                FontSize = 9.5, FontWeight = FontWeight.Bold,
                Foreground = new SolidColorBrush(Color.Parse(art.IsPaywalledOrPreview ? "#FF9500" : "#00E676"))
            }
        });
        ReaderContentHost.Children.Add(metaRow);
        ReaderContentHost.Children.Add(new Border { Height = 1, Background = new SolidColorBrush(Color.Parse("#1FFFFFFF")) });

        // 3. Structured Native Article Blocks
        foreach (var blk in art.Blocks)
        {
            switch (blk.Kind)
            {
                case ArticleBlockKind.Heading2:
                    ReaderContentHost.Children.Add(new TextBlock { Text = blk.Text, FontSize = 20 * _fontScale, FontWeight = FontWeight.Bold, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) });
                    break;
                case ArticleBlockKind.Heading3:
                    ReaderContentHost.Children.Add(new TextBlock { Text = blk.Text, FontSize = 17.5 * _fontScale, FontWeight = FontWeight.Bold, Foreground = CyanBrush(), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) });
                    break;
                case ArticleBlockKind.Paragraph:
                    ReaderContentHost.Children.Add(new TextBlock { Text = blk.Text, FontSize = bodySize, LineHeight = bodyLine, Foreground = new SolidColorBrush(Color.Parse("#E6ECF5")), TextWrapping = TextWrapping.Wrap });
                    break;
                case ArticleBlockKind.Blockquote:
                    ReaderContentHost.Children.Add(new Border
                    {
                        BorderBrush = CyanBrush(),
                        BorderThickness = new Thickness(3.5, 0, 0, 0),
                        Background = new SolidColorBrush(Color.Parse("#0DFFFFFF")),
                        CornerRadius = new CornerRadius(0, 10, 10, 0),
                        Padding = new Thickness(16, 10),
                        Margin = new Thickness(0, 4),
                        Child = new TextBlock { Text = blk.Text, FontSize = bodySize * 0.96, LineHeight = bodyLine * 0.96, FontStyle = FontStyle.Italic, Foreground = new SolidColorBrush(Color.Parse("#DCE8F5")), TextWrapping = TextWrapping.Wrap }
                    });
                    break;
                case ArticleBlockKind.ListItem:
                    var li = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 10, Margin = new Thickness(6, 0, 0, 0) };
                    li.Children.Add(new Ellipse { Width = 5.5, Height = 5.5, Fill = CyanBrush(), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 10 * _fontScale, 0, 0) });
                    var lt = new TextBlock { Text = blk.Text, FontSize = bodySize, LineHeight = bodyLine, Foreground = new SolidColorBrush(Color.Parse("#E6ECF5")), TextWrapping = TextWrapping.Wrap };
                    Grid.SetColumn(lt, 1); li.Children.Add(lt);
                    ReaderContentHost.Children.Add(li);
                    break;
                case ArticleBlockKind.CodeBlock:
                    ReaderContentHost.Children.Add(new Border
                    {
                        Background = new SolidColorBrush(Color.Parse("#99050912")),
                        BorderBrush = new SolidColorBrush(Color.Parse("#1FFFFFFF")),
                        BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(10),
                        Padding = new Thickness(14, 10),
                        Child = new TextBlock { Text = blk.Text, FontFamily = new FontFamily("monospace"), FontSize = 12.5 * _fontScale, Foreground = new SolidColorBrush(Color.Parse("#A5F3FC")), TextWrapping = TextWrapping.Wrap }
                    });
                    break;
                case ArticleBlockKind.Image when !string.IsNullOrWhiteSpace(blk.ImageUrl):
                    var imgWrap = new StackPanel { Spacing = 6, IsVisible = false, Margin = new Thickness(0, 6) };
                    var imgBorder = new Border { CornerRadius = new CornerRadius(12), ClipToBounds = true, Background = new SolidColorBrush(Color.Parse("#10FFFFFF")) };
                    imgWrap.Children.Add(imgBorder);
                    if (!string.IsNullOrWhiteSpace(blk.Caption))
                        imgWrap.Children.Add(new TextBlock { Text = blk.Caption, FontSize = 11.5, Foreground = MutedBrush(), TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap });
                    ReaderContentHost.Children.Add(imgWrap);
                    _ = Task.Run(async () =>
                    {
                        var bmp = await _reader.TryFetchBitmapAsync(blk.ImageUrl);
                        if (bmp == null) return;
                        Dispatcher.UIThread.Post(() =>
                        {
                            imgBorder.Child = new Image { Source = bmp, Stretch = Stretch.Uniform, MaxHeight = 460 };
                            imgWrap.IsVisible = true;
                        });
                    });
                    break;
                case ArticleBlockKind.Divider:
                    ReaderContentHost.Children.Add(new Border { Height = 1, Background = new SolidColorBrush(Color.Parse("#1AFFFFFF")), Margin = new Thickness(0, 6) });
                    break;
            }
        }

        // 4. Preview / Paywall Glass Action Card
        if (art.IsPaywalledOrPreview)
        {
            var pw = new StackPanel { Spacing = 10, HorizontalAlignment = HorizontalAlignment.Center };
            pw.Children.Add(new TextBlock { Text = "Read Full Story in Prism Browser", FontSize = 15, FontWeight = FontWeight.Bold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center });
            pw.Children.Add(new TextBlock { Text = "This publisher restricts inline extraction or uses client-side rendering. Open directly in Prism for the complete interactive article.", FontSize = 12.5, Foreground = MutedBrush(), TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, MaxWidth = 440 });
            var openBtn = new Button
            {
                Content = "Open Full Article in Prism →",
                Background = new SolidColorBrush(Color.Parse("#2B00E5FF")),
                BorderBrush = CyanBrush(),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(16),
                Padding = new Thickness(18, 9),
                Foreground = CyanBrush(),
                FontWeight = FontWeight.Bold,
                HorizontalAlignment = HorizontalAlignment.Center,
                Cursor = new Cursor(StandardCursorType.Hand)
            };
            openBtn.Click += OnOpenInPrismClick;
            pw.Children.Add(openBtn);
            ReaderContentHost.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(16),
                Background = new SolidColorBrush(Color.Parse("#0FFFFFFF")),
                BorderBrush = new SolidColorBrush(Color.Parse("#26FFFFFF")),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(20),
                Margin = new Thickness(0, 10, 0, 0),
                Child = pw
            });
        }

        // 5. Smart Recommendations Strip (up to 4 related headlines)
        var related = _currentItems
            .Where(i => i.Link != art.Url)
            .Take(4)
            .ToList();
        if (related.Count > 0)
        {
            ReaderContentHost.Children.Add(new Border { Height = 1, Background = new SolidColorBrush(Color.Parse("#1AFFFFFF")), Margin = new Thickness(0, 16, 0, 4) });
            ReaderContentHost.Children.Add(new TextBlock { Text = "RELATED STORIES", FontSize = 10.5, FontWeight = FontWeight.Bold, Foreground = CyanBrush() });
            var relGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), RowDefinitions = new RowDefinitions("Auto,Auto"), ColumnSpacing = 10, RowSpacing = 10 };
            for (int i = 0; i < related.Count; i++)
            {
                var relItem = related[i];
                var rCard = new Button
                {
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    HorizontalContentAlignment = HorizontalAlignment.Left,
                    Background = new SolidColorBrush(Color.Parse("#0CFFFFFF")),
                    BorderBrush = new SolidColorBrush(Color.Parse("#1AFFFFFF")),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(12),
                    Padding = new Thickness(12, 9),
                    Cursor = new Cursor(StandardCursorType.Hand),
                    Content = new StackPanel
                    {
                        Spacing = 3,
                        Children =
                        {
                            new TextBlock { Text = relItem.Title ?? "", FontSize = 12, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, MaxLines = 2 },
                            new TextBlock { Text = $"{relItem.PublicationName ?? _rss.CurrentFeed?.Name} · {RelativeTime(relItem.PublishDate)}", FontSize = 10, Foreground = MutedBrush() }
                        }
                    }
                };
                rCard.Click += (_, _) => _ = SelectArticleAsync(relItem);
                Grid.SetRow(rCard, i / 2);
                Grid.SetColumn(rCard, i % 2);
                relGrid.Children.Add(rCard);
            }
            ReaderContentHost.Children.Add(relGrid);
        }
    }

    // ── Orbit Lens Perspectives Split Pane ─────────────────────────────────

    private void UpdatePerspectivesSplit()
    {
        if (!_perspectivesOpen || _selectedItem == null)
        {
            ReaderSplitGrid.ColumnDefinitions[1].Width = new GridLength(0);
            PerspectivesPane.IsVisible = false;
            return;
        }
        ReaderSplitGrid.ColumnDefinitions[1].Width = new GridLength(320);
        PerspectivesPane.IsVisible = true;
        PerspectivesHost.Children.Clear();

        var hdr = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        hdr.Children.Add(new TextBlock { Text = "ORBIT LENS // PERSPECTIVES", FontSize = 11, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse("#AF52DE")), VerticalAlignment = VerticalAlignment.Center });
        var closeBtn = new Button { Content = VectorIcons.CreateStrokeIcon(VectorIcons.Close, 11, Brushes.White, 2.0), Classes = { "glassCircle" }, Width = 24, Height = 24, Padding = new Thickness(0) };
        closeBtn.Click += (_, _) => { _perspectivesOpen = false; UpdatePerspectivesSplit(); };
        Grid.SetColumn(closeBtn, 1); hdr.Children.Add(closeBtn);
        PerspectivesHost.Children.Add(hdr);

        var cluster = ClusterFor(_selectedItem);
        if (cluster == null || !cluster.HasMultipleSources)
        {
            PerspectivesHost.Children.Add(new TextBlock
            {
                Text = "Single-source story in the current feed. Switch to a broader feed (e.g. Google News or World) to compare Left / Center / Right coverage.",
                FontSize = 12, Foreground = MutedBrush(), TextWrapping = TextWrapping.Wrap
            });
            return;
        }

        PerspectivesHost.Children.Add(BuildBiasSpectrumBar(cluster, compact: false, onCompare: null));
        if (cluster.IsBlindspot && cluster.Blindspot.HasValue)
        {
            PerspectivesHost.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(10),
                Background = new SolidColorBrush(Color.Parse("#26FF9500")),
                Padding = new Thickness(10, 6),
                Child = new TextBlock { Text = $"BLINDSPOT: {cluster.Blindspot.Value}", FontSize = 10.5, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse("#FF9500")) }
            });
        }

        foreach (var cov in cluster.Coverage.OrderBy(c => c.Outlet.Bias.SortOrder()))
        {
            var covItem = cov;
            var isCur = covItem.Article.Link == _selectedItem.Link;
            var card = new Button
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Background = new SolidColorBrush(Color.Parse(isCur ? "#2600E5FF" : "#0DFFFFFF")),
                BorderBrush = new SolidColorBrush(Color.Parse(isCur ? "#00E5FF" : "#1AFFFFFF")),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(10, 8),
                Cursor = new Cursor(StandardCursorType.Hand),
                Content = new StackPanel
                {
                    Spacing = 4,
                    Children =
                    {
                        new StackPanel
                        {
                            Orientation = Orientation.Horizontal, Spacing = 6,
                            Children =
                            {
                                new TextBlock { Text = covItem.Outlet.DisplayName, FontSize = 11.5, FontWeight = FontWeight.Bold, Foreground = Brushes.White },
                                CreateMicroBadge(covItem.Outlet, null)
                            }
                        },
                        new TextBlock { Text = covItem.Article.Title ?? "", FontSize = 12, Foreground = new SolidColorBrush(Color.Parse("#D0DCEB")), TextWrapping = TextWrapping.Wrap, MaxLines = 2 }
                    }
                }
            };
            card.Click += (_, _) => _ = SelectArticleAsync(covItem.Article);
            PerspectivesHost.Children.Add(card);
        }
    }

    // ── Modals: Source Transparency & Manage Feeds ─────────────────────────

    private void OpenSourceTransparencyModal(MediaOutletProfile p)
    {
        SourceModalHost.Children.Clear();
        var hdr = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var titleStack = new StackPanel { Spacing = 2 };
        titleStack.Children.Add(new TextBlock { Text = p.DisplayName, FontSize = 18, FontWeight = FontWeight.Bold, Foreground = Brushes.White });
        titleStack.Children.Add(new TextBlock { Text = $"{p.Domain}  •  {p.CountryCode.ToUpperInvariant()}", FontSize = 11.5, Foreground = MutedBrush() });
        hdr.Children.Add(titleStack);
        var closeBtn = new Button { Content = VectorIcons.CreateStrokeIcon(VectorIcons.Close, 13, Brushes.White, 2.0), Classes = { "glassCircle" }, Width = 28, Height = 28, Padding = new Thickness(0) };
        closeBtn.Click += (_, _) => SourceScrim.IsVisible = false;
        Grid.SetColumn(closeBtn, 1); hdr.Children.Add(closeBtn);
        SourceModalHost.Children.Add(hdr);

        // 5-Point Bias Meter
        var meter = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*,*,*,*"), ColumnSpacing = 4 };
        var tiers = new (MediaBias B, string Label, string Hex)[]
        {
            (MediaBias.Left, "L", "#3B82F6"),
            (MediaBias.LeanLeft, "LL", "#4A9EFF"),
            (MediaBias.Center, "C", "#00E5FF"),
            (MediaBias.LeanRight, "LR", "#FF9500"),
            (MediaBias.Right, "R", "#FF5252")
        };
        for (int i = 0; i < tiers.Length; i++)
        {
            var (b, lbl, hex) = tiers[i];
            var active = p.Bias == b;
            var col = Color.Parse(hex);
            var seg = new Border
            {
                CornerRadius = new CornerRadius(8),
                Background = new SolidColorBrush(col) { Opacity = active ? 0.85 : 0.14 },
                Padding = new Thickness(0, 6),
                Child = new TextBlock { Text = lbl, FontSize = 11, FontWeight = FontWeight.Bold, Foreground = active ? Brushes.Black : new SolidColorBrush(col), HorizontalAlignment = HorizontalAlignment.Center }
            };
            Grid.SetColumn(seg, i); meter.Children.Add(seg);
        }
        SourceModalHost.Children.Add(new TextBlock { Text = $"EDITORIAL BIAS: {p.Bias.DisplayLabel().ToUpperInvariant()}", FontSize = 10.5, FontWeight = FontWeight.Bold, Foreground = CyanBrush() });
        SourceModalHost.Children.Add(meter);

        // Factuality Bar
        SourceModalHost.Children.Add(new TextBlock { Text = $"FACTUALITY: {p.Factuality.DisplayLabel().ToUpperInvariant()} ({p.FactualityScore}/100)", FontSize = 10.5, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse(FactualityColor(p.Factuality))) });
        var frac = Math.Clamp(p.FactualityScore / 100.0, 0.05, 1.0);
        SourceModalHost.Children.Add(new Border
        {
            Height = 7, CornerRadius = new CornerRadius(3.5), Background = new SolidColorBrush(Color.Parse("#14FFFFFF")),
            Child = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions($"{frac:0.###}*,{Math.Max(0.001, 1 - frac):0.###}*"),
                Children = { new Border { CornerRadius = new CornerRadius(3.5), Background = new SolidColorBrush(Color.Parse(FactualityColor(p.Factuality))) } }
            }
        });

        SourceModalHost.Children.Add(new Border { Height = 1, Background = new SolidColorBrush(Color.Parse("#1AFFFFFF")) });
        SourceModalHost.Children.Add(new TextBlock { Text = $"Owner: {p.OwnerName} ({p.OwnershipType.DisplayLabel()})", FontSize = 12.5, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap });
        if (!string.IsNullOrWhiteSpace(p.FundingSummary))
            SourceModalHost.Children.Add(new TextBlock { Text = p.FundingSummary, FontSize = 12, Foreground = MutedBrush(), TextWrapping = TextWrapping.Wrap });
        if (!string.IsNullOrWhiteSpace(p.BiasContext))
            SourceModalHost.Children.Add(new TextBlock { Text = p.BiasContext, FontSize = 12, Foreground = new SolidColorBrush(Color.Parse("#D0DCEB")), TextWrapping = TextWrapping.Wrap });

        SourceScrim.IsVisible = true;
    }

    private async Task RefreshSavedSubsModalAsync()
    {
        SavedSubsPanel.Children.Clear();
        var subs = await _rss.GetSubscriptionsAsync();
        foreach (var sub in subs)
        {
            var s = sub;
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8 };
            var info = new StackPanel { Spacing = 1 };
            info.Children.Add(new TextBlock { Text = s.Name, FontSize = 12.5, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White });
            info.Children.Add(new TextBlock { Text = s.Url, FontSize = 10, Foreground = MutedBrush(), TextTrimming = TextTrimming.CharacterEllipsis });
            row.Children.Add(info);
            var del = new Button { Content = VectorIcons.CreateStrokeIcon(VectorIcons.Trash, 12, new SolidColorBrush(Color.Parse("#FF2D55")), 1.9), Background = Brushes.Transparent, BorderThickness = new Thickness(0), Cursor = new Cursor(StandardCursorType.Hand) };
            del.Click += async (_, _) =>
            {
                await _rss.DeleteSubscriptionAsync(s.Id);
                RenderFeeds();
                await RefreshSavedSubsModalAsync();
            };
            Grid.SetColumn(del, 1); row.Children.Add(del);
            SavedSubsPanel.Children.Add(new Border { Background = new SolidColorBrush(Color.Parse("#0CFFFFFF")), CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 6), Child = row });
        }
    }

    // ── Shared Badge & Spectrum Builders ───────────────────────────────────

    private static Control CreateMicroBadge(MediaOutletProfile profile, Action? onClick)
    {
        var col = Color.Parse(BiasColor(profile.Bias));
        var sp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        sp.Children.Add(new Ellipse { Width = 5.5, Height = 5.5, Fill = new SolidColorBrush(col), VerticalAlignment = VerticalAlignment.Center });
        sp.Children.Add(new TextBlock { Text = profile.Bias.ShortBadge(), FontSize = 9.5, FontWeight = FontWeight.Bold, Foreground = Brushes.White });
        if (profile.Bias != MediaBias.Unrated)
            sp.Children.Add(new TextBlock { Text = profile.Factuality.ShortLabel(), FontSize = 9, FontWeight = FontWeight.SemiBold, Foreground = new SolidColorBrush(Color.Parse(FactualityColor(profile.Factuality))) });

        var border = new Border
        {
            CornerRadius = new CornerRadius(8),
            Background = new SolidColorBrush(Color.Parse("#10FFFFFF")),
            BorderBrush = new SolidColorBrush(col) { Opacity = 0.35 },
            BorderThickness = new Thickness(0.8),
            Padding = new Thickness(5, 1.5),
            Child = sp,
            Cursor = onClick != null ? new Cursor(StandardCursorType.Hand) : Cursor.Default
        };
        if (onClick != null)
            border.PointerPressed += (_, e) => { e.Handled = true; onClick(); };
        return border;
    }

    private static Border CreateFramingPill(ArticleFramingTag framing)
    {
        var hex = framing switch
        {
            ArticleFramingTag.Opinion => "#AF52DE",
            ArticleFramingTag.Investigative => "#00E676",
            ArticleFramingTag.Sensational => "#FF9500",
            ArticleFramingTag.Analysis => "#4A9EFF",
            _ => "#00E5FF"
        };
        var col = Color.Parse(hex);
        return new Border
        {
            CornerRadius = new CornerRadius(8),
            Background = new SolidColorBrush(col) { Opacity = 0.16 },
            Padding = new Thickness(5, 1.5),
            Child = new TextBlock { Text = framing.DisplayLabel(), FontSize = 9, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(col) }
        };
    }

    private static Control BuildBiasSpectrumBar(StoryCluster cluster, bool compact, Action? onCompare)
    {
        var d = cluster.Distribution;
        var wrap = new StackPanel { Spacing = 4 };
        var barGrid = new Grid { Height = compact ? 5 : 7, ColumnSpacing = 2 };
        if (d.RatedSpectrumTotal > 0)
        {
            if (d.LeftWingTotal > 0) { barGrid.ColumnDefinitions.Add(new ColumnDefinition(d.LeftRatio, GridUnitType.Star)); var b = new Border { CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(Color.Parse("#3B82F6")) }; Grid.SetColumn(b, barGrid.ColumnDefinitions.Count - 1); barGrid.Children.Add(b); }
            if (d.CenterCount > 0) { barGrid.ColumnDefinitions.Add(new ColumnDefinition(d.CenterRatio, GridUnitType.Star)); var b = new Border { CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(Color.Parse("#00E5FF")) }; Grid.SetColumn(b, barGrid.ColumnDefinitions.Count - 1); barGrid.Children.Add(b); }
            if (d.RightWingTotal > 0) { barGrid.ColumnDefinitions.Add(new ColumnDefinition(d.RightRatio, GridUnitType.Star)); var b = new Border { CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(Color.Parse("#FF9500")) }; Grid.SetColumn(b, barGrid.ColumnDefinitions.Count - 1); barGrid.Children.Add(b); }
        }
        else
        {
            barGrid.Children.Add(new Border { CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(Color.Parse("#AF52DE")) });
        }
        wrap.Children.Add(barGrid);

        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        row.Children.Add(new TextBlock { Text = d.SummaryLabel, FontSize = 9.5, FontWeight = FontWeight.SemiBold, Foreground = MutedBrush() });
        if (onCompare != null)
        {
            var cmp = new Button
            {
                Content = $"{cluster.UniqueOutletCount} sources · Compare",
                FontSize = 9.5, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse("#AF52DE")),
                Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(0), Cursor = new Cursor(StandardCursorType.Hand)
            };
            cmp.Click += (_, e) => { e.Handled = true; onCompare(); };
            Grid.SetColumn(cmp, 1); row.Children.Add(cmp);
        }
        wrap.Children.Add(row);
        return wrap;
    }

    private async Task ToggleSavedAsync(RssItem item, SavedArticleType type)
    {
        if (string.IsNullOrWhiteSpace(item.Link)) return;
        await _articles.ToggleArticleAsync(item, item.PublicationName ?? _rss.CurrentFeed?.Name ?? "News", item.PublicationIconUrl, type);
        if (_selectedItem?.Link == item.Link) UpdateToolbarForItem(item);
        RenderArticles();
    }

    private static string BiasColor(MediaBias b) => b switch
    {
        MediaBias.Left => "#3B82F6",
        MediaBias.LeanLeft => "#4A9EFF",
        MediaBias.Center => "#00E5FF",
        MediaBias.LeanRight => "#FF9500",
        MediaBias.Right => "#FF5252",
        MediaBias.Independent => "#AF52DE",
        _ => "#8E8E93"
    };

    private static string FactualityColor(FactualityTier f) => f switch
    {
        FactualityTier.VeryHigh => "#00E676",
        FactualityTier.High => "#34D399",
        FactualityTier.MostlyFactual => "#00E5FF",
        FactualityTier.Mixed => "#FFB300",
        _ => "#FF5252"
    };

    private static string RelativeTime(DateTime dt)
    {
        var diff = DateTime.Now - dt;
        if (diff.TotalMinutes < 1) return "now";
        if (diff.TotalMinutes < 60) return $"{(int)diff.TotalMinutes}m";
        if (diff.TotalHours < 24) return $"{(int)diff.TotalHours}h";
        return $"{(int)diff.TotalDays}d";
    }

    private static SolidColorBrush CyanBrush() => new(Color.Parse("#00E5FF"));
    private static SolidColorBrush MutedBrush() => new(Color.Parse("#9FB3C8"));

    // ── Event Handlers ─────────────────────────────────────────────────────

    private void OnBackClick(object? sender, RoutedEventArgs e) => NavigateBackRequested?.Invoke();
    private async void OnReloadFeedClick(object? sender, RoutedEventArgs e) { StatusText.Text = "Refreshing feed..."; await _rss.ReloadCurrentFeedAsync(); }
    private void OnSearchChanged(object? sender, TextChangedEventArgs e) => RenderArticles();
    private void OnFontSmallerClick(object? sender, RoutedEventArgs e) { _fontScale = Math.Max(0.85, _fontScale - 0.1); if (_selectedExtracted != null) RenderExtractedArticle(_selectedExtracted); }
    private void OnFontLargerClick(object? sender, RoutedEventArgs e) { _fontScale = Math.Min(1.5, _fontScale + 0.1); if (_selectedExtracted != null) RenderExtractedArticle(_selectedExtracted); }
    private void OnTogglePerspectivesClick(object? sender, RoutedEventArgs e) { _perspectivesOpen = !_perspectivesOpen; UpdatePerspectivesSplit(); }
    private async void OnBookmarkClick(object? sender, RoutedEventArgs e) { if (_selectedItem != null) await ToggleSavedAsync(_selectedItem, SavedArticleType.ReadLater); }
    private async void OnFavoriteClick(object? sender, RoutedEventArgs e) { if (_selectedItem != null) await ToggleSavedAsync(_selectedItem, SavedArticleType.Favorite); }
    private void OnOpenInPrismClick(object? sender, RoutedEventArgs e) { if (_selectedItem != null && !string.IsNullOrWhiteSpace(_selectedItem.Link)) OpenInPrismRequested?.Invoke(_selectedItem.Link, _selectedItem.Title ?? ""); }
    private void OnOpenExternalClick(object? sender, RoutedEventArgs e) { if (_selectedItem != null && !string.IsNullOrWhiteSpace(_selectedItem.Link)) try { Process.Start(new ProcessStartInfo("xdg-open", _selectedItem.Link) { UseShellExecute = false }); } catch { } }
    private void OnOpenSourceTransparencyClick(object? sender, RoutedEventArgs e) { if (_selectedItem != null) OpenSourceTransparencyModal(_intel.ResolveArticle(_selectedItem)); }
    private void OnSourceScrimPressed(object? sender, PointerPressedEventArgs e) { if (ReferenceEquals(e.Source, SourceScrim)) SourceScrim.IsVisible = false; }

    private async void OnOpenManageFeedsClick(object? sender, RoutedEventArgs e)
    {
        DiscoverResultsPanel.Children.Clear();
        await RefreshSavedSubsModalAsync();
        FeedsModalScrim.IsVisible = true;
    }
    private void OnCloseManageFeedsClick(object? sender, RoutedEventArgs e) => FeedsModalScrim.IsVisible = false;
    private void OnFeedsModalScrimPressed(object? sender, PointerPressedEventArgs e) { if (ReferenceEquals(e.Source, FeedsModalScrim)) FeedsModalScrim.IsVisible = false; }

    private async void OnDiscoverFeedsClick(object? sender, RoutedEventArgs e)
    {
        var q = DiscoverInputBox.Text?.Trim();
        if (string.IsNullOrEmpty(q)) return;
        DiscoverResultsPanel.Children.Clear();
        DiscoverResultsPanel.Children.Add(new TextBlock { Text = "Searching feeds...", FontSize = 11.5, Foreground = MutedBrush() });
        var found = await _rss.DiscoverFeedsAsync(q);
        DiscoverResultsPanel.Children.Clear();
        if (found.Count == 0)
        {
            DiscoverResultsPanel.Children.Add(new TextBlock { Text = "No RSS/Atom feeds discovered for that query.", FontSize = 11.5, Foreground = MutedBrush() });
            return;
        }
        foreach (var r in found.Take(6))
        {
            var res = r;
            var btn = new Button
            {
                HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left,
                Classes = { "quickChip" }, Padding = new Thickness(12, 7),
                Content = new TextBlock { Text = $"+ Subscribe: {res.Name} ({res.Url})", FontSize = 11.5, Foreground = CyanBrush(), TextTrimming = TextTrimming.CharacterEllipsis }
            };
            btn.Click += async (_, _) =>
            {
                var uid = App.Services.GetRequiredService<Supabase.Client>().Auth.CurrentSession?.User?.Id ?? "local";
                await _rss.AddFeedAsync(res.Url, res.Name, "Custom", uid, res.IconUrl);
                RenderFeeds();
                await RefreshSavedSubsModalAsync();
            };
            DiscoverResultsPanel.Children.Add(btn);
        }
    }

    private async void OnAddDirectFeedClick(object? sender, RoutedEventArgs e)
    {
        var url = DirectUrlBox.Text?.Trim();
        var name = DirectNameBox.Text?.Trim();
        if (string.IsNullOrEmpty(url)) return;
        var uid = App.Services.GetRequiredService<Supabase.Client>().Auth.CurrentSession?.User?.Id ?? "local";
        await _rss.AddFeedAsync(url, string.IsNullOrEmpty(name) ? url : name, "Custom", uid);
        DirectUrlBox.Text = ""; DirectNameBox.Text = "";
        RenderFeeds();
        await RefreshSavedSubsModalAsync();
    }
}
