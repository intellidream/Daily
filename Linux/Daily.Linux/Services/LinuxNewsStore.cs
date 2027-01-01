using System.Text.Json;
using Daily.Models;
using Daily.Services;

namespace Daily.Linux.Services;

/// <summary>
/// Single-source-of-truth consolidated News store for Daily.Linux (parity with macOS NewsService.shared).
/// Provides instant disk cache hydration, coalesced parallel feed refresh, off-thread StoryClusterEngine
/// clustering, publication name sanitization (never shows "RSS"), and unified feed/widget synchronization.
/// </summary>
public sealed class LinuxNewsStore
{
    private const int MaxCachedItems = 250;
    private const int TopItemsPerFeed = 12;
    private const int MaxConcurrency = 14;
    private static readonly TimeSpan PerFeedTimeout = TimeSpan.FromSeconds(5.5);

    private static readonly HashSet<string> GenericNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "", "rss", "feed", "atom", "xml", "source", "news feed", "untitled", "custom", "external source", "unknown"
    };

    private static readonly (string HostContains, string Name)[] KnownHosts =
    [
        ("ycombinator.com", "Hacker News"),
        ("mobilissimo", "Mobilissimo"),
        ("bbci.co.uk", "BBC News"),
        ("bbc.co.uk", "BBC News"),
        ("bbc.com", "BBC News"),
        ("theverge.com", "The Verge"),
        ("arstechnica.com", "Ars Technica"),
        ("techcrunch.com", "TechCrunch"),
        ("cnbc.com", "CNBC"),
        ("republica.ro", "Republica"),
        ("digi24.ro", "Digi24"),
        ("hotnews.ro", "HotNews"),
        ("recorder.ro", "Recorder"),
        ("biziday.ro", "Biziday"),
        ("zf.ro", "Ziarul Financiar"),
        ("snoop.ro", "Snoop.ro"),
        ("spotmedia.ro", "Spotmedia.ro"),
        ("informat.ro", "Informat.ro"),
        ("zonait.ro", "Zona IT"),
        ("economica.net", "Economica.net"),
        ("hanselman.com", "Scott Hanselman"),
        ("home-assistant.io", "Home Assistant"),
        ("windowscentral.com", "Windows Central"),
        ("economist.com", "The Economist"),
        ("npr.org", "NPR"),
        ("politico.eu", "Politico Europe"),
        ("dw.com", "Deutsche Welle")
    ];

    private sealed class CachedNewsItem
    {
        public string Title { get; set; } = "";
        public string Link { get; set; } = "";
        public DateTime PublishDate { get; set; }
        public string? ImageUrl { get; set; }
        public string? Description { get; set; }
        public string? Author { get; set; }
        public string? PublicationName { get; set; }
        public string? PublicationIconUrl { get; set; }
        public string? SourcePublisherUrl { get; set; }
        public string? Category { get; set; }
    }

    private sealed class DiskCachePayload
    {
        public DateTime FetchedAtUtc { get; set; }
        public int ActiveFeedCount { get; set; }
        public List<CachedNewsItem> Items { get; set; } = [];
    }

    private readonly IRssFeedService _rss;
    private readonly MediaIntelligenceRegistry _intel = MediaIntelligenceRegistry.Shared;
    private readonly object _stateLock = new();
    private readonly object _refreshLock = new();

    private bool _diskCacheLoaded;
    private Task? _inFlightRefresh;
    private CancellationTokenSource? _feedChangedDebounceCts;

    public IReadOnlyList<RssItem> ConsolidatedItems { get; private set; } = [];
    public RssItem? TopHeadline => ConsolidatedItems.FirstOrDefault();
    public IReadOnlyList<StoryCluster> Clusters { get; private set; } = [];
    public IReadOnlyDictionary<string, StoryCluster> ClusterByUrl { get; private set; } = new Dictionary<string, StoryCluster>(StringComparer.OrdinalIgnoreCase);
    public IReadOnlyDictionary<string, string> CategoryByUrl { get; private set; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    public int ActiveFeedCount { get; private set; }
    public bool IsLoading { get; private set; }
    public DateTime? LastFetchedUtc { get; private set; }
    public string LastStatus { get; private set; } = "";

    public event Action? StateChanged;

    private static string CachePath => Path.Combine(LinuxStoragePaths.CacheDir, "news_consolidated_cache.json");

    public LinuxNewsStore(IRssFeedService rss)
    {
        _rss = rss;
        _rss.OnFeedChanged += OnFeedsChangedDebounced;
        TryHydrateDiskCacheSync();
    }

    private void OnFeedsChangedDebounced()
    {
        CancellationTokenSource cts;
        lock (_refreshLock)
        {
            _feedChangedDebounceCts?.Cancel();
            _feedChangedDebounceCts?.Dispose();
            _feedChangedDebounceCts = new CancellationTokenSource();
            cts = _feedChangedDebounceCts;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(800, cts.Token).ConfigureAwait(false);
                if (cts.IsCancellationRequested) return;
                var count = DeduplicateFeeds(_rss.Feeds).Count;
                if (count > 0 && count != ActiveFeedCount)
                    await EnsureLoadedAsync(forceRefresh: false).ConfigureAwait(false);
            }
            catch { }
        });
    }

    public static string SanitizePublicationName(string? rawName, string? feedUrl, string? articleUrl = null)
    {
        var trimmed = (rawName ?? "").Trim();
        if (!GenericNames.Contains(trimmed))
            return trimmed;

        foreach (var candidateUrl in new[] { feedUrl, articleUrl })
        {
            if (string.IsNullOrWhiteSpace(candidateUrl)) continue;
            var lower = candidateUrl.ToLowerInvariant();
            foreach (var (needle, name) in KnownHosts)
            {
                if (lower.Contains(needle, StringComparison.Ordinal))
                    return name;
            }
        }

        foreach (var candidateUrl in new[] { feedUrl, articleUrl })
        {
            if (string.IsNullOrWhiteSpace(candidateUrl)) continue;
            if (!Uri.TryCreate(candidateUrl, UriKind.Absolute, out var uri)) continue;
            var host = uri.Host.ToLowerInvariant();
            foreach (var prefix in new[] { "www.", "feeds.", "rss.", "m." })
            {
                if (host.StartsWith(prefix, StringComparison.Ordinal))
                    host = host[prefix.Length..];
            }
            if (string.IsNullOrWhiteSpace(host) || host.Contains("google.com") || host.Contains("feedburner.com"))
                continue;

            var brand = host.Split('.')[0];
            if (brand.Length >= 2)
                return char.ToUpperInvariant(brand[0]) + brand[1..];
        }

        return "World News";
    }

    public static IReadOnlyList<FeedSource> DeduplicateFeeds(IEnumerable<FeedSource> feeds)
    {
        return feeds
            .Where(f => f != null && !string.IsNullOrWhiteSpace(f.Url))
            .GroupBy(f => RssFeedService.NormalizeSubscriptionUrl(f.Url), StringComparer.OrdinalIgnoreCase)
            .Select(g => g
                .OrderByDescending(f => f.Url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                .ThenByDescending(f => !GenericNames.Contains((f.Name ?? "").Trim()))
                .ThenByDescending(f => !string.IsNullOrWhiteSpace(f.IconUrl))
                .First())
            .ToList();
    }

    private static string? ResolveFallbackFavicon(string? existingIcon, string? feedUrl, string? articleUrl)
    {
        if (!string.IsNullOrWhiteSpace(existingIcon)) return existingIcon;
        foreach (var candidate in new[] { feedUrl, articleUrl })
        {
            if (string.IsNullOrWhiteSpace(candidate)) continue;
            if (Uri.TryCreate(candidate, UriKind.Absolute, out var uri) && !string.IsNullOrWhiteSpace(uri.Host))
                return $"https://www.google.com/s2/favicons?domain={uri.Host}&sz=64";
        }
        return null;
    }

    private void TryHydrateDiskCacheSync()
    {
        if (_diskCacheLoaded) return;
        _diskCacheLoaded = true;
        try
        {
            if (!File.Exists(CachePath)) return;
            var json = File.ReadAllText(CachePath);
            var payload = JsonSerializer.Deserialize<DiskCachePayload>(json);
            if (payload == null || payload.Items.Count == 0) return;

            var items = new List<RssItem>(payload.Items.Count);
            var cats = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var nowMax = DateTime.UtcNow.AddMinutes(5);
            foreach (var c in payload.Items)
            {
                if (string.IsNullOrWhiteSpace(c.Title) || string.IsNullOrWhiteSpace(c.Link)) continue;
                var pub = SanitizePublicationName(c.PublicationName, null, c.Link);
                var pd = ClampPublishDate(c.PublishDate, nowMax);
                items.Add(new RssItem
                {
                    Title = c.Title,
                    Link = c.Link,
                    PublishDate = pd,
                    ImageUrl = c.ImageUrl,
                    Description = c.Description,
                    Author = c.Author,
                    PublicationName = pub,
                    PublicationIconUrl = ResolveFallbackFavicon(c.PublicationIconUrl, null, c.Link),
                    SourcePublisherUrl = c.SourcePublisherUrl
                });
                if (!string.IsNullOrWhiteSpace(c.Category))
                    cats[StoryClusterEngine.NormalizeArticleUrl(c.Link)] = c.Category!;
            }

            if (items.Count == 0) return;
            var sorted = items.OrderByDescending(i => i.PublishDate).ToList();
            lock (_stateLock)
            {
                ConsolidatedItems = sorted;
                CategoryByUrl = cats;
                ActiveFeedCount = payload.ActiveFeedCount;
                LastFetchedUtc = payload.FetchedAtUtc;
                LastStatus = $"{sorted.Count} stories (cached)";
            }

            // Compute clusters asynchronously so cold startup never blocks the UI thread
            _ = Task.Run(() =>
            {
                var (clusters, byUrl) = ComputeClusters(sorted);
                lock (_stateLock)
                {
                    if (ConsolidatedItems.Count > 0 && ReferenceEquals(ConsolidatedItems, sorted))
                    {
                        Clusters = clusters;
                        ClusterByUrl = byUrl;
                    }
                }
                StateChanged?.Invoke();
            });
        }
        catch { }
    }

    public Task EnsureLoadedAsync(bool forceRefresh = false)
    {
        if (!_diskCacheLoaded)
            TryHydrateDiskCacheSync();

        if (!forceRefresh
            && ConsolidatedItems.Count > 0
            && LastFetchedUtc.HasValue
            && !RssFeedService.IsCacheStale(LastFetchedUtc.Value.ToLocalTime()))
        {
            return Task.CompletedTask;
        }

        lock (_refreshLock)
        {
            if (_inFlightRefresh != null && !_inFlightRefresh.IsCompleted)
                return _inFlightRefresh;

            _inFlightRefresh = RefreshInternalAsync(forceRefresh);
            return _inFlightRefresh;
        }
    }

    private async Task RefreshInternalAsync(bool forceRefresh)
    {
        IsLoading = true;
        StateChanged?.Invoke();

        try
        {
            if (_rss.Feeds.Count == 0)
            {
                try { await _rss.InitializeCustomFeedsAsync().WaitAsync(TimeSpan.FromSeconds(4)).ConfigureAwait(false); }
                catch { }
            }

            var feeds = DeduplicateFeeds(_rss.Feeds);
            if (feeds.Count == 0)
            {
                LastStatus = "No feeds configured. Open Feeds to subscribe.";
                return;
            }

            ActiveFeedCount = feeds.Count;
            using var sem = new SemaphoreSlim(MaxConcurrency);
            var categories = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var catLock = new object();
            var nowMax = DateTime.UtcNow.AddMinutes(5);
            var hadColdEmpty = ConsolidatedItems.Count == 0;
            var earlyPainted = false;
            var earlyCollected = new List<RssItem>();
            var earlyLock = new object();

            var tasks = feeds.Select(async f =>
            {
                await sem.WaitAsync().ConfigureAwait(false);
                try
                {
                    var items = await _rss.GetFeedItemsAsync(f, forceRefresh)
                        .WaitAsync(PerFeedTimeout)
                        .ConfigureAwait(false);

                    var sanitized = new List<RssItem>(Math.Min(TopItemsPerFeed, items.Count));
                    foreach (var it in items.OrderByDescending(i => i.PublishDate).Take(TopItemsPerFeed))
                    {
                        if (string.IsNullOrWhiteSpace(it.Title) || string.IsNullOrWhiteSpace(it.Link)) continue;
                        it.PublicationName = SanitizePublicationName(it.PublicationName, f.Url, it.Link);
                        it.PublicationIconUrl = ResolveFallbackFavicon(it.PublicationIconUrl, f.Url, it.Link);
                        it.PublishDate = ClampPublishDate(it.PublishDate, nowMax);
                        var normKey = StoryClusterEngine.NormalizeArticleUrl(it.Link);
                        if (!string.IsNullOrEmpty(normKey))
                        {
                            lock (catLock)
                                categories[normKey] = f.Category.ToString();
                        }
                        sanitized.Add(it);
                    }

                    // On very first-ever cold launch without disk cache, do at most ONE early paint so the screen fills quickly
                    if (hadColdEmpty && !earlyPainted && sanitized.Count > 0)
                    {
                        List<RssItem>? earlySnap = null;
                        lock (earlyLock)
                        {
                            earlyCollected.AddRange(sanitized);
                            if (!earlyPainted && earlyCollected.Count >= 24)
                            {
                                earlyPainted = true;
                                earlySnap = DeduplicateAndSort(earlyCollected);
                            }
                        }
                        if (earlySnap != null)
                        {
                            var earlyCats = SnapshotCategories(categories, catLock);
                            lock (_stateLock)
                            {
                                ConsolidatedItems = earlySnap;
                                CategoryByUrl = earlyCats;
                                LastStatus = $"Loading... {earlySnap.Count} stories";
                            }
                            StateChanged?.Invoke();
                        }
                    }

                    return sanitized;
                }
                catch
                {
                    return [];
                }
                finally
                {
                    sem.Release();
                }
            });

            var batches = await Task.WhenAll(tasks).ConfigureAwait(false);
            var finalItems = DeduplicateAndSort(batches.SelectMany(b => b));
            if (finalItems.Count == 0 && ConsolidatedItems.Count > 0)
            {
                LastStatus = $"{ConsolidatedItems.Count} stories (offline cache)";
                return;
            }

            var (clusters, byUrl) = await Task.Run(() => ComputeClusters(finalItems)).ConfigureAwait(false);
            var multi = clusters.Count(c => c.HasMultipleSources);
            var nowUtc = DateTime.UtcNow;
            var finalCats = SnapshotCategories(categories, catLock);

            lock (_stateLock)
            {
                ConsolidatedItems = finalItems;
                Clusters = clusters;
                ClusterByUrl = byUrl;
                CategoryByUrl = finalCats;
                ActiveFeedCount = feeds.Count;
                LastFetchedUtc = nowUtc;
                LastStatus = $"{finalItems.Count} stories · {feeds.Count} feeds · {multi} multi-source · {_intel.CatalogCount} rated outlets";
            }

            SaveDiskCache(finalItems, finalCats, feeds.Count, nowUtc);
        }
        catch (Exception ex)
        {
            LastStatus = $"Feed load warning: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
            StateChanged?.Invoke();
        }
    }

    private (List<StoryCluster> Clusters, Dictionary<string, StoryCluster> ByUrl) ComputeClusters(List<RssItem> items)
    {
        try
        {
            var clusters = StoryClusterEngine.ClusterArticles(items, _intel);
            var map = new Dictionary<string, StoryCluster>(StringComparer.OrdinalIgnoreCase);
            foreach (var c in clusters)
            {
                foreach (var cov in c.Coverage)
                {
                    var norm = StoryClusterEngine.NormalizeArticleUrl(cov.Article.Link);
                    if (!string.IsNullOrEmpty(norm))
                        map[norm] = c;
                }
            }
            return (clusters, map);
        }
        catch
        {
            return ([], new Dictionary<string, StoryCluster>(StringComparer.OrdinalIgnoreCase));
        }
    }

    private static DateTime ClampPublishDate(DateTime dt, DateTime nowUtcMax)
    {
        if (dt == default || dt.Year < 2000) return DateTime.UtcNow;
        var utc = dt.Kind == DateTimeKind.Utc ? dt : dt.ToUniversalTime();
        return utc > nowUtcMax ? DateTime.UtcNow : dt;
    }

    private static List<RssItem> DeduplicateAndSort(IEnumerable<RssItem> raw)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        return raw
            .Where(it => !string.IsNullOrWhiteSpace(it.Title) && seen.Add(StoryClusterEngine.NormalizeArticleUrl(it.Link)))
            .OrderByDescending(it => it.PublishDate)
            .ToList();
    }

    private static Dictionary<string, string> SnapshotCategories(Dictionary<string, string> source, object lockObj)
    {
        lock (lockObj)
            return new Dictionary<string, string>(source, StringComparer.OrdinalIgnoreCase);
    }

    private static void SaveDiskCache(List<RssItem> items, Dictionary<string, string> cats, int feedCount, DateTime fetchedAtUtc)
    {
        try
        {
            Directory.CreateDirectory(LinuxStoragePaths.CacheDir);
            var payload = new DiskCachePayload
            {
                FetchedAtUtc = fetchedAtUtc,
                ActiveFeedCount = feedCount,
                Items = items.Take(MaxCachedItems).Select(it =>
                {
                    var norm = StoryClusterEngine.NormalizeArticleUrl(it.Link);
                    cats.TryGetValue(norm, out var cat);
                    return new CachedNewsItem
                    {
                        Title = it.Title,
                        Link = it.Link,
                        PublishDate = it.PublishDate,
                        ImageUrl = it.ImageUrl,
                        Description = it.Description,
                        Author = it.Author,
                        PublicationName = it.PublicationName,
                        PublicationIconUrl = it.PublicationIconUrl,
                        SourcePublisherUrl = it.SourcePublisherUrl,
                        Category = cat
                    };
                }).ToList()
            };
            var json = JsonSerializer.Serialize(payload);
            var tmp = CachePath + ".tmp";
            File.WriteAllText(tmp, json);
            File.Move(tmp, CachePath, overwrite: true);
        }
        catch { }
    }
}
