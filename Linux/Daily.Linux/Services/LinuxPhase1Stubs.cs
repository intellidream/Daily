using Daily.Models;
using Daily.Models.Health;
using Daily.Services;
using Daily.Services.Health;

namespace Daily.Linux.Services;

/// <summary>
/// Minimal zero-egress Phase 1 stub for IHealthService so SyncService initializes cleanly.
/// Replaced by full consumer-only LinuxHealthHubService in Phase 2.
/// </summary>
public sealed class LinuxStubHealthService : IHealthService
{
    public string CurrentViewType { get; set; } = "Overview";
    public DateTime SelectedDate { get; set; } = DateTime.Today;

    public event Action? OnViewTypeChanged { add { } remove { } }
    public event Action? OnSelectedDateChanged { add { } remove { } }

    public Task<List<VitalMetric>> GetVitalsAsync(DateTime start, DateTime end) => Task.FromResult(new List<VitalMetric>());
    public Task SyncNativeHealthDataAsync() => Task.CompletedTask;
    public Task<VitalMetric?> GetLatestMetricAsync(VitalType type) => Task.FromResult<VitalMetric?>(null);
    public Task<List<VitalMetric>> FetchMetricsAsync(DateTime date) => Task.FromResult(new List<VitalMetric>());
    public Task<List<VitalMetric>> GetHistoryAsync(VitalType type, int days = 7) => Task.FromResult(new List<VitalMetric>());
    public Task InitializeAsync(bool forceRecreateRealtime = false) => Task.CompletedTask;
    public Task PullDeltasAsync() => Task.CompletedTask;
    public Task<List<HealthTelemetry>> GetHealthTelemetryAsync(DateTime start, DateTime end) => Task.FromResult(new List<HealthTelemetry>());
    public Task<List<VitalMetric>> FetchMetricsForDateAsync(DateTime date) => Task.FromResult(new List<VitalMetric>());
    public Task<(SleepSession? PrimarySession, List<SleepSession> AllSessions)> GetSleepSessionsAsync(DateTime date)
        => Task.FromResult<(SleepSession?, List<SleepSession>)>((null, []));
}

/// <summary>
/// Minimal zero-egress Phase 1 stub for IRssFeedService so HabitsService initializes cleanly.
/// Replaced by full Linux RssFeedService + WebKitGTK reader in Phase 3.
/// </summary>
public sealed class LinuxStubRssFeedService : IRssFeedService
{
    public List<FeedSource> Feeds { get; } = [];
    public FeedSource CurrentFeed { get; } = new();
    public List<RssItem> Items { get; } = [];
    public bool IsLoading => false;
    public string? Error => null;

    public event Action? OnFeedChanged { add { } remove { } }
    public event Action? OnItemsUpdated { add { } remove { } }

    public Task LoadFeedAsync(FeedSource feed, bool forceRefresh = false) => Task.CompletedTask;
    public Task ReloadCurrentFeedAsync() => Task.CompletedTask;
    public void SelectFeed(FeedSource feed) { }
    public Task<RssItem> FetchFullArticleAsync(string url) => Task.FromResult(new RssItem { Link = url });
    public Task InitializeCustomFeedsAsync() => Task.CompletedTask;
    public Task<List<RssItem>> FetchFeedItemsAsync(FeedSource feed) => Task.FromResult(new List<RssItem>());
    public Task<List<LocalRssSubscription>> GetSubscriptionsAsync() => Task.FromResult(new List<LocalRssSubscription>());
    public Task SaveSubscriptionAsync(LocalRssSubscription subscription) => Task.CompletedTask;
    public Task DeleteSubscriptionAsync(string id) => Task.CompletedTask;
    public Task ReorderSubscriptionsAsync(List<LocalRssSubscription> subscriptions) => Task.CompletedTask;
    public Task<List<FeedSearchResult>> DiscoverFeedsAsync(string query) => Task.FromResult(new List<FeedSearchResult>());
    public Task<List<FeedSearchResult>> FetchSubstackPublicSubscriptionsAsync(string handle) => Task.FromResult(new List<FeedSearchResult>());
    public Task AddFeedAsync(string url, string name, string category, string userId, string? iconUrl = null) => Task.CompletedTask;
    public void SetItemsAndNotify(List<RssItem> items) { }
    public bool IsFeedStale(string? feedUrl = null, TimeSpan? maxAge = null) => false;
    public Task<List<RssItem>> GetFeedItemsAsync(FeedSource feed, bool forceRefresh = false) => Task.FromResult(new List<RssItem>());
    public IReadOnlyDictionary<string, List<RssItem>> GetCachedFeedsSnapshot() => new Dictionary<string, List<RssItem>>();
    public Task RefreshCurrentFeedIfStaleAsync(TimeSpan? maxAge = null) => Task.CompletedTask;
    public void RecordFeedFetchTimestamp(string feedUrl) { }
    public void ClearFeedCache() { }
}
