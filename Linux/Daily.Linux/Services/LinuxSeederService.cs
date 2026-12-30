using System.Security.Cryptography;
using System.Text;
using Daily.Models;
using Daily.Services;
using Daily.Services.Auth;
using Supabase.Postgrest;

namespace Daily.Linux.Services;

/// <summary>
/// Linux-native replacement for shared SeederService that:
/// 1. Guards concurrent startup invocations with SemaphoreSlim.
/// 2. Hoists Guid.Parse(userId) before PostgREST .Where() (fixes "Calling context '' is expected to be a member of or derived from BaseModel").
/// 3. Uses ReturnType.Minimal on Supabase Upsert and InsertOrReplaceAsync in SQLite (zero PK collision crashes).
/// </summary>
public sealed class LinuxSeederService : ISeederService
{
    private readonly IDatabaseService _databaseService;
    private readonly Supabase.Client _supabase;
    private readonly ISupabaseSessionGuardian? _sessionGuardian;
    private readonly SemaphoreSlim _seedLock = new(1, 1);

    private static readonly QueryOptions MinimalReturnOptions = new()
    {
        Returning = QueryOptions.ReturnType.Minimal
    };

    public LinuxSeederService(
        IDatabaseService databaseService,
        Supabase.Client supabase,
        ISupabaseSessionGuardian? sessionGuardian = null)
    {
        _databaseService = databaseService;
        _supabase = supabase;
        _sessionGuardian = sessionGuardian;
    }

    public Task SeedHistoryAsync(string userId) => Task.CompletedTask;

    public async Task SeedRssFeedsAsync(string userId)
    {
        if (string.IsNullOrWhiteSpace(userId) || !Guid.TryParse(userId, out var userGuid))
            return;

        if (!await _seedLock.WaitAsync(0).ConfigureAwait(false))
            return;

        try
        {
            if (_sessionGuardian != null)
                await _sessionGuardian.EnsureValidSessionAsync().ConfigureAwait(false);

            var remoteResponse = _sessionGuardian != null
                ? await _sessionGuardian.ExecuteWithAuthRetryAsync(
                    () => _supabase.From<RssSubscription>()
                        .Filter("user_id", Constants.Operator.Equals, userGuid.ToString())
                        .Get(),
                    "LinuxSeederService.SeedRssFeedsAsync").ConfigureAwait(false)
                : await _supabase.From<RssSubscription>()
                    .Filter("user_id", Constants.Operator.Equals, userGuid.ToString())
                    .Get().ConfigureAwait(false);

            var remoteFeeds = remoteResponse.Models;

            if (remoteFeeds.Count == 0)
            {
                var defaultFeedsLocal = GetDefaultFeeds(userId);
                var remoteToInsert = defaultFeedsLocal.Select(f => f.ToDomain()).ToList();
                await _supabase.From<RssSubscription>().Upsert(remoteToInsert, MinimalReturnOptions).ConfigureAwait(false);

                var now = DateTime.UtcNow;
                await _databaseService.Connection.RunInTransactionAsync(conn =>
                {
                    foreach (var localFeed in defaultFeedsLocal)
                    {
                        localFeed.SyncedAt = now;
                        conn.InsertOrReplace(localFeed);
                    }
                }).ConfigureAwait(false);
            }
            else
            {
                var localFeeds = await _databaseService.Connection.Table<LocalRssSubscription>()
                    .Where(x => x.UserId == userId)
                    .ToListAsync().ConfigureAwait(false);

                var localUrls = localFeeds.Select(l => NormalizeUrl(l.Url)).ToHashSet(StringComparer.OrdinalIgnoreCase);
                var toUpsert = new List<LocalRssSubscription>();
                var now = DateTime.UtcNow;

                foreach (var remoteFeed in remoteFeeds)
                {
                    var norm = NormalizeUrl(remoteFeed.Url);
                    if (string.IsNullOrEmpty(norm) || localUrls.Contains(norm))
                        continue;

                    var localModel = remoteFeed.ToLocal();
                    localModel.SyncedAt = now;
                    toUpsert.Add(localModel);
                    localUrls.Add(norm);
                }

                if (toUpsert.Count > 0)
                {
                    await _databaseService.Connection.RunInTransactionAsync(conn =>
                    {
                        foreach (var item in toUpsert)
                            conn.InsertOrReplace(item);
                    }).ConfigureAwait(false);
                }
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[LinuxSeeder] SeedRssFeedsAsync warning: {ex.Message}");
            try
            {
                var localCount = await _databaseService.Connection.Table<LocalRssSubscription>()
                    .Where(r => r.UserId == userId && !r.IsDeleted)
                    .CountAsync().ConfigureAwait(false);
                if (localCount == 0)
                {
                    var defaultFeeds = GetDefaultFeeds(userId);
                    await _databaseService.Connection.RunInTransactionAsync(conn =>
                    {
                        foreach (var f in defaultFeeds)
                            conn.InsertOrReplace(f);
                    }).ConfigureAwait(false);
                }
            }
            catch { }
        }
        finally
        {
            _seedLock.Release();
        }
    }

    private static string NormalizeUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return string.Empty;
        return url.Trim().TrimEnd('/').ToLowerInvariant();
    }

    private static Guid GenerateGuid(string input)
    {
        var hash = MD5.HashData(Encoding.UTF8.GetBytes(input));
        return new Guid(hash);
    }

    private static List<LocalRssSubscription> GetDefaultFeeds(string userId)
    {
        var defaults = new (string Name, string Url, string Category)[]
        {
            ("Republica", "https://republica.ro/rss", "Local"),
            ("Digi24", "https://www.digi24.ro/rss", "Local"),
            ("Ziarul Financiar", "https://www.zf.ro/rss/", "Local"),
            ("HotNews", "https://www.hotnews.ro/rss", "Local"),
            ("Biziday", "https://www.biziday.ro/feed/", "Local"),
            ("Economica.net", "https://www.economica.net/rss", "Local"),
            ("Recorder", "https://recorder.ro/feed/", "Local"),
            ("CNBC", "https://www.cnbc.com/id/100003114/device/rss/rss.html", "Markets"),
            ("The Economist", "https://www.economist.com/finance-and-economics/rss.xml", "Markets"),
            ("BBC News", "https://feeds.bbci.co.uk/news/rss.xml", "World"),
            ("NPR", "https://feeds.npr.org/1001/rss.xml", "World"),
            ("Politico Europe", "https://www.politico.eu/feed/", "World"),
            ("Deutsche Welle", "https://rss.dw.com/rdf/rss-en-all", "World"),
            ("Google News", "https://news.google.com/rss?hl=en-US&gl=US&ceid=US:en", "World"),
            ("TechCrunch", "https://techcrunch.com/feed/", "Tech"),
            ("The Verge", "https://www.theverge.com/rss/index.xml", "Tech"),
            ("Ars Technica", "https://feeds.arstechnica.com/arstechnica/index", "Tech"),
            ("Zona IT", "https://zonait.ro/wp-json/wp/v2/posts?per_page=20&_embed", "Tech"),
            ("Windows Central", "https://www.windowscentral.com/feeds.xml", "Tech")
        };

        var list = new List<LocalRssSubscription>(defaults.Length);
        var now = DateTime.UtcNow;
        for (int i = 0; i < defaults.Length; i++)
        {
            var (name, url, cat) = defaults[i];
            list.Add(new LocalRssSubscription
            {
                Id = GenerateGuid(url).ToString(),
                UserId = userId,
                Name = name,
                Url = url,
                Category = cat,
                IconUrl = $"https://www.google.com/s2/favicons?domain={new Uri(url).Host}&sz=64",
                CreatedAt = now,
                DisplayOrder = i
            });
        }
        return list;
    }
}
