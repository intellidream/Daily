using System.Collections.Concurrent;
using Daily.Models.Health;
using Daily.Services;
using Daily.Services.Auth;
using Daily.Services.Health;
using Newtonsoft.Json;

namespace Daily.Linux.Services;

/// <summary>
/// 100% consumer-only Health Studio service for Daily.Linux adhering strictly to Pillar 3 anti-egress:
/// - Zero health uploads to Supabase.
/// - Scalar-only multi-day Trends projections (~93% smaller payloads) with 30-minute cache.
/// - 8-day intraday heart-rate cutoff preserving 90-day archived summary curves with 0 extra queries.
/// - Local disk cache for instant cold starts.
/// </summary>
public sealed class LinuxHealthService : IHealthService
{
    public const string ScalarSummaryColumns =
        "id,user_id,local_date,computed_at,engine_version,raw_watermark,steps,active_kcal,sleep_asleep_s,sleep_score,stress_avg,rhr,hrv_sdnn,hrv_rmssd,weight,spo2";

    private readonly Supabase.Client _supabase;
    private readonly ISupabaseSessionGuardian _sessionGuardian;

    private readonly ConcurrentDictionary<string, (DateTime CachedUtc, HealthDailySummaryRecord? Record)> _summaryCache = new();
    private readonly ConcurrentDictionary<string, (DateTime CachedUtc, List<HealthSleepSessionRecord> Rows)> _sleepCache = new();
    private readonly ConcurrentDictionary<string, (DateTime CachedUtc, List<HealthIntradayHeartRateRecord> Rows)> _hrCache = new();
    private readonly ConcurrentDictionary<string, (DateTime CachedUtc, List<HealthDailySummaryRecord> Rows)> _trendsCache = new();

    private string _currentViewType = "Overview";
    private DateTime _selectedDate = DateTime.Today;

    public string CurrentViewType
    {
        get => _currentViewType;
        set
        {
            if (_currentViewType == value) return;
            _currentViewType = value;
            OnViewTypeChanged?.Invoke();
        }
    }

    public DateTime SelectedDate
    {
        get => _selectedDate;
        set
        {
            if (_selectedDate.Date == value.Date) return;
            _selectedDate = value.Date;
            OnSelectedDateChanged?.Invoke();
        }
    }

    public event Action? OnViewTypeChanged;
    public event Action? OnSelectedDateChanged;
    public event Action<string>? SummaryUpdated;

    public LinuxHealthService(Supabase.Client supabase, ISupabaseSessionGuardian sessionGuardian)
    {
        _supabase = supabase;
        _sessionGuardian = sessionGuardian;
    }

    private string? CurrentUserId => _supabase.Auth.CurrentSession?.User?.Id;

    private static string DateKey(DateTime d) => d.ToString("yyyy-MM-dd");

    private static string SummaryDiskPath(string dateKey) =>
        Path.Combine(LinuxStoragePaths.CacheDir, $"health_summary_{dateKey}.json");

    public async Task<HealthDailySummaryRecord?> GetDailySummaryAsync(DateTime date, bool forceRefresh = false)
    {
        var key = DateKey(date);
        var isToday = date.Date == DateTime.Today;
        var ttl = isToday ? TimeSpan.FromMinutes(10) : TimeSpan.FromMinutes(60);

        if (!forceRefresh && _summaryCache.TryGetValue(key, out var cached) && (DateTime.UtcNow - cached.CachedUtc) < ttl)
            return cached.Record;

        // Serve disk cache immediately when offline or before hitting network
        var diskRecord = TryLoadSummaryFromDisk(key);
        var userId = CurrentUserId;
        if (string.IsNullOrEmpty(userId))
            return diskRecord;

        if (!forceRefresh && diskRecord != null && !isToday && (DateTime.UtcNow - File.GetLastWriteTimeUtc(SummaryDiskPath(key))) < ttl)
        {
            _summaryCache[key] = (DateTime.UtcNow, diskRecord);
            return diskRecord;
        }

        try
        {
            var rows = await _sessionGuardian.ExecuteWithAuthRetryAsync(async () =>
            {
                var response = await _supabase.From<HealthDailySummaryRecord>()
                    .Filter("user_id", Supabase.Postgrest.Constants.Operator.Equals, userId)
                    .Filter("local_date", Supabase.Postgrest.Constants.Operator.Equals, key)
                    .Limit(1)
                    .Get()
                    .ConfigureAwait(false);
                return response.Models;
            }, $"Health.GetDailySummary({key})").ConfigureAwait(false);

            var record = rows?.FirstOrDefault();
            _summaryCache[key] = (DateTime.UtcNow, record);
            if (record != null)
            {
                SaveSummaryToDisk(key, record);
                SummaryUpdated?.Invoke(key);
            }
            return record ?? diskRecord;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[LinuxHealth] GetDailySummary({key}) warning: {ex.Message}");
            return diskRecord;
        }
    }

    public async Task<List<HealthSleepSessionRecord>> GetSleepSessionsForDateAsync(DateTime date, bool forceRefresh = false)
    {
        var key = DateKey(date);
        var userId = CurrentUserId;
        if (string.IsNullOrEmpty(userId)) return [];

        if (!forceRefresh && _sleepCache.TryGetValue(key, out var cached) && (DateTime.UtcNow - cached.CachedUtc) < TimeSpan.FromMinutes(15))
            return cached.Rows;

        try
        {
            var rows = await _sessionGuardian.ExecuteWithAuthRetryAsync(async () =>
            {
                var response = await _supabase.From<HealthSleepSessionRecord>()
                    .Filter("user_id", Supabase.Postgrest.Constants.Operator.Equals, userId)
                    .Filter("local_date", Supabase.Postgrest.Constants.Operator.Equals, key)
                    .Get()
                    .ConfigureAwait(false);
                return response.Models ?? [];
            }, $"Health.GetSleepSessions({key})").ConfigureAwait(false);

            _sleepCache[key] = (DateTime.UtcNow, rows);
            return rows;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[LinuxHealth] GetSleepSessions({key}) warning: {ex.Message}");
            return _sleepCache.TryGetValue(key, out var prev) ? prev.Rows : [];
        }
    }

    public async Task<List<IntradayHeartRatePoint>> GetIntradayHeartRateAsync(DateTime date, HealthDailySummaryRecord? summary, bool forceRefresh = false)
    {
        // Primary: archived curve already present in health_daily_summary (0 extra egress!)
        var embedded = summary?.Summary?.Cardiovascular?.IntradayHeartRate;
        if (embedded != null && embedded.Count > 0)
            return embedded;

        // 8-day rolling retention cutoff: NEVER query health_intraday_heart_rate older than 8 days
        if ((DateTime.Today - date.Date).TotalDays > 8)
            return [];

        var key = DateKey(date);
        var userId = CurrentUserId;
        if (string.IsNullOrEmpty(userId)) return [];

        if (!forceRefresh && _hrCache.TryGetValue(key, out var cached) && (DateTime.UtcNow - cached.CachedUtc) < TimeSpan.FromMinutes(15))
            return FlattenHeartRateBuckets(cached.Rows);

        try
        {
            var rows = await _sessionGuardian.ExecuteWithAuthRetryAsync(async () =>
            {
                var response = await _supabase.From<HealthIntradayHeartRateRecord>()
                    .Filter("user_id", Supabase.Postgrest.Constants.Operator.Equals, userId)
                    .Filter("local_date", Supabase.Postgrest.Constants.Operator.Equals, key)
                    .Get()
                    .ConfigureAwait(false);
                return response.Models ?? [];
            }, $"Health.GetIntradayHR({key})").ConfigureAwait(false);

            _hrCache[key] = (DateTime.UtcNow, rows);
            return FlattenHeartRateBuckets(rows);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[LinuxHealth] GetIntradayHR({key}) warning: {ex.Message}");
            return [];
        }
    }

    /// <summary>
    /// Pillar 3 scalar-only multi-day Trends projection (~93% smaller payload) with 30-minute cache.
    /// </summary>
    public async Task<List<HealthDailySummaryRecord>> GetWeeklyTrendsAsync(DateTime endDate, int days = 7, bool forceRefresh = false)
    {
        var userId = CurrentUserId;
        if (string.IsNullOrEmpty(userId)) return [];

        var startDate = endDate.Date.AddDays(-(days - 1));
        var cacheKey = $"{DateKey(startDate)}_{DateKey(endDate)}";

        if (!forceRefresh && _trendsCache.TryGetValue(cacheKey, out var cached) && (DateTime.UtcNow - cached.CachedUtc) < TimeSpan.FromMinutes(30))
            return cached.Rows;

        try
        {
            var rows = await _sessionGuardian.ExecuteWithAuthRetryAsync(async () =>
            {
                var response = await _supabase.From<HealthDailySummaryRecord>()
                    .Select(ScalarSummaryColumns)
                    .Filter("user_id", Supabase.Postgrest.Constants.Operator.Equals, userId)
                    .Filter("local_date", Supabase.Postgrest.Constants.Operator.GreaterThanOrEqual, DateKey(startDate))
                    .Filter("local_date", Supabase.Postgrest.Constants.Operator.LessThanOrEqual, DateKey(endDate))
                    .Order("local_date", Supabase.Postgrest.Constants.Ordering.Ascending)
                    .Get()
                    .ConfigureAwait(false);
                return response.Models ?? [];
            }, $"Health.GetWeeklyTrends({cacheKey})").ConfigureAwait(false);

            _trendsCache[cacheKey] = (DateTime.UtcNow, rows);
            return rows;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[LinuxHealth] GetWeeklyTrends warning: {ex.Message}");
            return _trendsCache.TryGetValue(cacheKey, out var prev) ? prev.Rows : [];
        }
    }

    private static List<IntradayHeartRatePoint> FlattenHeartRateBuckets(List<HealthIntradayHeartRateRecord> rows)
    {
        return rows
            .Where(r => r.BpmAvg > 0)
            .OrderBy(r => r.BucketMinute)
            .Select(r => new IntradayHeartRatePoint
            {
                Timestamp = $"{r.BucketMinute / 60:00}:{r.BucketMinute % 60:00}",
                Bpm = r.BpmAvg,
                SourceDevice = r.SourceDeviceKey
            })
            .ToList();
    }

    private static HealthDailySummaryRecord? TryLoadSummaryFromDisk(string dateKey)
    {
        try
        {
            var path = SummaryDiskPath(dateKey);
            if (!File.Exists(path)) return null;
            var json = File.ReadAllText(path);
            return JsonConvert.DeserializeObject<HealthDailySummaryRecord>(json);
        }
        catch { return null; }
    }

    private static void SaveSummaryToDisk(string dateKey, HealthDailySummaryRecord record)
    {
        try
        {
            LinuxStoragePaths.EnsureDirectories();
            var path = SummaryDiskPath(dateKey);
            var temp = path + ".tmp";
            File.WriteAllText(temp, JsonConvert.SerializeObject(record));
            File.Move(temp, path, overwrite: true);
        }
        catch { }
    }

    // ── IHealthService implementation (consumer-only) ──────────────────────

    public Task<List<VitalMetric>> GetVitalsAsync(DateTime start, DateTime end) => Task.FromResult(new List<VitalMetric>());
    public Task SyncNativeHealthDataAsync() => Task.CompletedTask; // Consumer-only on Linux
    public async Task<VitalMetric?> GetLatestMetricAsync(VitalType type)
    {
        var summary = await GetDailySummaryAsync(DateTime.Today).ConfigureAwait(false);
        if (summary == null) return null;
        double? val = type switch
        {
            VitalType.Steps => summary.Steps,
            VitalType.ActiveEnergy => summary.ActiveKcal,
            VitalType.RestingHeartRate => summary.Rhr,
            VitalType.OxygenSaturation => summary.Spo2,
            VitalType.Weight => summary.Weight,
            VitalType.HeartRateVariabilitySDNN => summary.HrvSdnn ?? summary.HrvRmssd,
            _ => null
        };
        if (!val.HasValue) return null;
        return new VitalMetric { Type = type, Value = val.Value, Date = DateTime.Today, SourceDevice = "canonical" };
    }
    public Task<List<VitalMetric>> FetchMetricsAsync(DateTime date) => Task.FromResult(new List<VitalMetric>());
    public Task<List<VitalMetric>> GetHistoryAsync(VitalType type, int days = 7) => Task.FromResult(new List<VitalMetric>());
    public Task InitializeAsync(bool forceRecreateRealtime = false) => Task.CompletedTask;
    public async Task PullDeltasAsync()
    {
        if (App.IsPausedForPower || string.IsNullOrEmpty(CurrentUserId)) return;
        await GetDailySummaryAsync(DateTime.Today, forceRefresh: true).ConfigureAwait(false);
    }
    public Task<List<HealthTelemetry>> GetHealthTelemetryAsync(DateTime start, DateTime end) => Task.FromResult(new List<HealthTelemetry>());
    public Task<List<VitalMetric>> FetchMetricsForDateAsync(DateTime date) => Task.FromResult(new List<VitalMetric>());
    public async Task<(SleepSession? PrimarySession, List<SleepSession> AllSessions)> GetSleepSessionsAsync(DateTime date)
    {
        var summary = await GetDailySummaryAsync(date).ConfigureAwait(false);
        var primary = summary?.Summary?.Sleep?.PrimarySession?.ToDomainSleepSession(date);
        var all = summary?.Summary?.Sleep?.AllSessions?.Select(s => s.ToDomainSleepSession(date)).ToList() ?? [];
        return (primary, all);
    }
}
