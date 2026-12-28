using System.Diagnostics;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Daily.Linux.Services;
using Daily.Models;
using Daily.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Daily.Linux.Views;

public partial class NewsView : UserControl
{
    private readonly IRssFeedService _rss;
    private readonly IRssArticleService _articles;
    private readonly MediaIntelligenceRegistry _intel = MediaIntelligenceRegistry.Shared;
    private List<RssItem> _currentItems = [];
    private RssItem? _selectedItem;
    private bool _loaded;

    public event Action<string, string>? OpenInPrismRequested;

    public NewsView()
    {
        InitializeComponent();
        _rss = App.Services.GetRequiredService<IRssFeedService>();
        _articles = App.Services.GetRequiredService<IRssArticleService>();

        _rss.OnFeedChanged += () => Dispatcher.UIThread.Post(RenderFeeds);
        _rss.OnItemsUpdated += () => Dispatcher.UIThread.Post(() =>
        {
            _currentItems = _rss.Items.ToList();
            RenderArticles();
            StatusText.Text = _rss.Error ?? $"Loaded {_currentItems.Count} articles from {_rss.CurrentFeed?.Name}.";
        });
    }

    public async Task EnsureLoadedAsync()
    {
        if (!_loaded)
        {
            _loaded = true;
            IntelBadgeText.Text = $"Media Intelligence: {_intel.CatalogCount} outlets (local)";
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
        var cards = new[] { FeedsCard, ArticlesCard, ReaderToolbarCard, ReaderCard };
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

    private void RenderFeeds()
    {
        FeedsListPanel.Children.Clear();
        foreach (var feed in _rss.Feeds)
        {
            var isCur = _rss.CurrentFeed?.Url == feed.Url;
            var btn = new Button
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Background = new SolidColorBrush(Color.Parse(isCur ? "#3538BDF8" : "#12FFFFFF")),
                BorderBrush = new SolidColorBrush(Color.Parse(isCur ? "#38BDF8" : "#1AFFFFFF")),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(10, 7),
                Content = new TextBlock
                {
                    Text = feed.Name,
                    FontSize = 12.5,
                    FontWeight = isCur ? FontWeight.SemiBold : FontWeight.Normal,
                    Foreground = Brushes.White,
                    TextTrimming = TextTrimming.CharacterEllipsis
                }
            };
            btn.Click += async (_, _) =>
            {
                StatusText.Text = $"Fetching {feed.Name}...";
                await _rss.LoadFeedAsync(feed, forceRefresh: false);
            };
            FeedsListPanel.Children.Add(btn);
        }
    }

    private void RenderArticles()
    {
        ArticlesListPanel.Children.Clear();
        var q = SearchBox.Text?.Trim() ?? "";
        var filtered = string.IsNullOrEmpty(q)
            ? _currentItems
            : _currentItems.Where(i =>
                (i.Title ?? "").Contains(q, StringComparison.OrdinalIgnoreCase)
                || (i.Description ?? "").Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();

        ArticleCountText.Text = $"{filtered.Count}";
        foreach (var item in filtered.Take(80))
        {
            var isSel = _selectedItem?.Link == item.Link;
            var framing = ArticleFramingAnalyzer.Classify(item.Title, item.Description, item.Link);
            var outlet = _intel.ResolveArticle(item);
            var leaningTag = outlet.IsVerified ? outlet.Bias.ToString() : "";
            var saved = _articles.IsSaved(item.Link ?? "", SavedArticleType.ReadLater) ? " ★" : "";

            var btn = new Button
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Background = new SolidColorBrush(Color.Parse(isSel ? "#3538BDF8" : "#12FFFFFF")),
                BorderBrush = new SolidColorBrush(Color.Parse(isSel ? "#38BDF8" : "#1CFFFFFF")),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(10, 8),
                Content = new StackPanel
                {
                    Spacing = 3,
                    Children =
                    {
                        new TextBlock
                        {
                            Text = (item.Title ?? "(Untitled)") + saved,
                            FontWeight = FontWeight.SemiBold,
                            FontSize = 12.5,
                            Foreground = Brushes.White,
                            TextWrapping = TextWrapping.Wrap,
                            MaxLines = 2
                        },
                        new TextBlock
                        {
                            Text = $"{item.PublicationName ?? _rss.CurrentFeed?.Name} · {framing}" + (string.IsNullOrEmpty(leaningTag) ? "" : $" · {leaningTag}"),
                            FontSize = 10.5,
                            Foreground = new SolidColorBrush(Color.Parse("#9FB3C8"))
                        }
                    }
                }
            };
            btn.Click += (_, _) => SelectArticle(item);
            ArticlesListPanel.Children.Add(btn);
        }
    }

    private void SelectArticle(RssItem item)
    {
        _selectedItem = item;
        ReaderTitleText.Text = item.Title ?? "(Untitled)";
        var pub = item.PublicationName ?? _rss.CurrentFeed?.Name ?? "";
        ReaderMetaText.Text = $"{pub} · {item.PublishDate:yyyy-MM-dd HH:mm} · {item.Link}";

        var outlet = _intel.ResolveArticle(item);
        OutletProfileText.Text = outlet.IsVerified
            ? $"{outlet.DisplayName} · Bias: {outlet.Bias} · Factuality: {outlet.Factuality}"
            : $"{pub} (unprofiled outlet)";

        var rawText = !string.IsNullOrWhiteSpace(item.Content) ? item.Content : item.Description;
        var clean = Regex.Replace(rawText ?? "", "<[^>]+>", " ");
        clean = System.Net.WebUtility.HtmlDecode(clean);
        clean = Regex.Replace(clean, @"\s+", " ").Trim();
        ReaderBodyText.Text = string.IsNullOrWhiteSpace(clean)
            ? "No inline excerpt available. Click 'Open in Prism →' to read the full article."
            : clean;

        BookmarkBtn.Content = _articles.IsSaved(item.Link ?? "", SavedArticleType.ReadLater) ? "★ Saved" : "☆ Save";
        RenderArticles();
    }

    private async void OnReloadFeedClick(object? sender, RoutedEventArgs e)
    {
        StatusText.Text = "Refreshing feed...";
        await _rss.ReloadCurrentFeedAsync();
    }

    private void OnSearchChanged(object? sender, TextChangedEventArgs e) => RenderArticles();

    private async void OnBookmarkClick(object? sender, RoutedEventArgs e)
    {
        if (_selectedItem == null || string.IsNullOrWhiteSpace(_selectedItem.Link)) return;
        await _articles.ToggleArticleAsync(_selectedItem, _selectedItem.PublicationName ?? _rss.CurrentFeed?.Name ?? "News", null, SavedArticleType.ReadLater);
        BookmarkBtn.Content = _articles.IsSaved(_selectedItem.Link, SavedArticleType.ReadLater) ? "★ Saved" : "☆ Save";
        RenderArticles();
    }

    private void OnOpenInPrismClick(object? sender, RoutedEventArgs e)
    {
        if (_selectedItem == null || string.IsNullOrWhiteSpace(_selectedItem.Link)) return;
        OpenInPrismRequested?.Invoke(_selectedItem.Link, _selectedItem.Title ?? "");
    }

    private void OnOpenExternalClick(object? sender, RoutedEventArgs e)
    {
        if (_selectedItem == null || string.IsNullOrWhiteSpace(_selectedItem.Link)) return;
        try { Process.Start(new ProcessStartInfo("xdg-open", _selectedItem.Link) { UseShellExecute = false }); } catch { }
    }
}
