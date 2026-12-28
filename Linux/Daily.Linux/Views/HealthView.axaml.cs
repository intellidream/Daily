using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Daily.Linux.Controls;
using Daily.Linux.Services;
using Daily.Models.Health;
using Microsoft.Extensions.DependencyInjection;

namespace Daily.Linux.Views;

public partial class HealthView : UserControl
{
    private readonly LinuxHealthService _health;
    private readonly LinuxSkinManager _skinManager;
    private DateTime _selectedDate = DateTime.Today;
    private List<HealthDailySummaryRecord> _weeklyRows = [];
    private string _trendMetric = "steps";
    private AppUiSkin _skin = AppUiSkin.LiquidGlass;

    public HealthView()
    {
        InitializeComponent();
        _health = App.Services.GetRequiredService<LinuxHealthService>();
        _skinManager = App.Services.GetRequiredService<LinuxSkinManager>();
        _skin = _skinManager.CurrentSkin;
        ApplySkin(_skin);
    }

    public void ApplySkin(AppUiSkin skin)
    {
        _skin = skin;
        var cards = new[] { ReadinessCard, SleepKpiCard, StressKpiCard, CardioKpiCard, ActivityKpiCard, HypnogramCard, HrCard, TrendsCard, ContributorsCard };
        if (skin.IsLcars())
        {
            var p = LcarsPalette.ForSkin(skin);
            foreach (var c in cards)
            {
                c.Classes.Remove("glassCard");
                if (!c.Classes.Contains("lcarsCard")) c.Classes.Add("lcarsCard");
                c.BorderBrush = new SolidColorBrush(p.Primary);
            }
            if (Avalonia.Application.Current?.Resources["LcarsFont"] is FontFamily f)
                TitleText.FontFamily = f;
            TitleText.Text = "BIOMETRIC TELEMETRY // HEALTH STUDIO";
        }
        else
        {
            foreach (var c in cards)
            {
                c.Classes.Remove("lcarsCard");
                if (!c.Classes.Contains("glassCard")) c.Classes.Add("glassCard");
                c.BorderBrush = new SolidColorBrush(Color.Parse("#32FFFFFF"));
            }
            TitleText.FontFamily = FontFamily.Default;
            TitleText.Text = "Health Studio (Consumer-Only)";
        }

        ReadinessRing.Skin = skin; ReadinessRing.InvalidateVisual();
        HypnogramCanvas.Skin = skin; HypnogramCanvas.InvalidateVisual();
        HrCanvas.Skin = skin; HrCanvas.InvalidateVisual();
        TrendsCanvas.Skin = skin; TrendsCanvas.InvalidateVisual();
    }

    public async Task LoadDateAsync(bool forceRefresh = false)
    {
        DateBtn.Content = _selectedDate.Date == DateTime.Today ? "Today" : _selectedDate.ToString("ddd, MMM d");
        SourceText.Text = $"Loading {_selectedDate:yyyy-MM-dd}...";

        var summaryTask = _health.GetDailySummaryAsync(_selectedDate, forceRefresh);
        var sleepTask = _health.GetSleepSessionsForDateAsync(_selectedDate, forceRefresh);
        var trendsTask = _health.GetWeeklyTrendsAsync(_selectedDate, 7, forceRefresh);

        await Task.WhenAll(summaryTask, sleepTask, trendsTask);

        var summary = summaryTask.Result;
        var sleepRecords = sleepTask.Result;
        _weeklyRows = trendsTask.Result;

        var hrPoints = await _health.GetIntradayHeartRateAsync(_selectedDate, summary, forceRefresh);

        if (summary == null)
        {
            SourceText.Text = "No canonical summary for this date (sign in or try previous day).";
            ReadinessRing.Update(0, "No Data", false, _skin);
            ReadinessHeadlineText.Text = "No Telemetry";
            ReadinessSignalsText.Text = "";
            SleepValueText.Text = "--";
            SleepDetailText.Text = "Score -- · Deep -- · REM --";
            StressValueText.Text = "--";
            StressDetailText.Text = "Level --";
            CardioValueText.Text = "-- bpm";
            CardioDetailText.Text = "HRV -- ms · SpO2 --%";
            ActivityValueText.Text = "-- steps";
            ActivityDetailText.Text = "Active -- kcal · Weight -- kg";
            HypnogramCanvas.Update([], "", "", _skin);
            HrCanvas.Update([], null, _skin);
            ContributorsText.Text = "No readiness data available.";
            RenderTrends();
            return;
        }

        var sources = summary.Summary?.Sources;
        SourceText.Text = sources != null && sources.Count > 0
            ? $"Sources: {string.Join(", ", sources)} · Engine v{summary.EngineVersion} · Consumer-only"
            : $"Engine v{summary.EngineVersion} · {_selectedDate:yyyy-MM-dd} · Consumer-only";

        // Readiness
        var readiness = summary.Summary?.Readiness;
        if (readiness != null && readiness.HasData)
        {
            ReadinessRing.Update(readiness.Score, readiness.Status, true, _skin);
            ReadinessHeadlineText.Text = readiness.Headline;
            ReadinessSignalsText.Text = $"{readiness.ActiveSignalsCount}/{readiness.TotalSignalsCount} signals · {readiness.Confidence}";
            ContributorsText.Text = FormatContributors(readiness);
        }
        else
        {
            ReadinessRing.Update(0, "Pending", false, _skin);
            ReadinessHeadlineText.Text = readiness?.Headline ?? "Collecting signals";
            ReadinessSignalsText.Text = "";
            ContributorsText.Text = readiness?.Narrative ?? "Waiting for recovery/sleep baseline.";
        }

        // Sleep KPI & Hypnogram
        var primarySleep = summary.Summary?.Sleep?.PrimarySession;
        var asleepSec = primarySleep?.AsleepSeconds ?? summary.SleepAsleepS ?? 0;
        var sleepScore = primarySleep?.SleepScore ?? summary.SleepScore;
        SleepValueText.Text = asleepSec > 0 ? FormatHm(asleepSec) : "--";
        SleepDetailText.Text = primarySleep != null
            ? $"Score {sleepScore?.ToString() ?? "--"} · Deep {FormatHm(primarySleep.DeepSeconds)} · REM {FormatHm(primarySleep.RemSeconds)} · Eff {primarySleep.EfficiencyPercent}%"
            : $"Score {sleepScore?.ToString() ?? "--"}";

        BuildHypnogram(primarySleep, sleepRecords);

        // Stress KPI
        var stressScore = summary.Summary?.Stress?.CurrentScore ?? summary.Summary?.Stress?.DailyAverageScore ?? summary.StressAvg ?? 0;
        var stressLevel = summary.Summary?.Stress?.CurrentLevel ?? (stressScore > 0 ? "Tracked" : "--");
        StressValueText.Text = stressScore > 0 ? $"{stressScore}" : "--";
        StressDetailText.Text = $"Level: {stressLevel} · Daily Avg: {summary.StressAvg?.ToString() ?? "--"}";

        // Cardio KPI & HR Curve
        var rhr = summary.Rhr;
        var hrv = summary.HrvRmssd ?? summary.HrvSdnn;
        var spo2 = summary.Spo2;
        CardioValueText.Text = rhr.HasValue ? $"{rhr.Value:0} bpm" : "-- bpm";
        CardioDetailText.Text = $"HRV {(hrv.HasValue ? $"{hrv.Value:0.0} ms" : "--")} · SpO2 {(spo2.HasValue ? $"{spo2.Value:0}%" : "--")}";
        HrCanvas.Update(hrPoints.Select(p => p.Bpm).Where(b => b > 0).ToList(), rhr, _skin);

        // Activity KPI
        ActivityValueText.Text = summary.Steps.HasValue ? $"{summary.Steps.Value:N0} steps" : "-- steps";
        ActivityDetailText.Text =
            $"Active {(summary.ActiveKcal.HasValue ? $"{summary.ActiveKcal.Value:0} kcal" : "--")} · Weight {(summary.Weight.HasValue ? $"{summary.Weight.Value:0.1} kg" : "--")}";

        RenderTrends();
    }

    private void BuildHypnogram(CanonicalSleepSession? primary, List<HealthSleepSessionRecord> leanRows)
    {
        var stages = primary?.Stages;
        if (stages != null && stages.Count > 0)
        {
            var tStart = ParseDateTime(primary?.StartTime) ?? ParseDateTime(stages.First().StartTime);
            var tEnd = ParseDateTime(primary?.EndTime) ?? ParseDateTime(stages.Last().EndTime);
            if (tStart.HasValue && tEnd.HasValue && tEnd.Value > tStart.Value)
            {
                var totalSec = (tEnd.Value - tStart.Value).TotalSeconds;
                var segs = stages.Select(st =>
                {
                    var s = ParseDateTime(st.StartTime) ?? tStart.Value;
                    var e = ParseDateTime(st.EndTime) ?? s.AddSeconds(Math.Max(60, st.DurationSeconds));
                    return new HypnogramSegment(st.Stage, (s - tStart.Value).TotalSeconds / totalSec, (e - tStart.Value).TotalSeconds / totalSec);
                }).ToList();
                HypnogramCanvas.Update(segs, tStart.Value.ToString("HH:mm"), tEnd.Value.ToString("HH:mm"), _skin);
                return;
            }
        }

        // Fallback proportional bar when only aggregate durations are present
        var deep = primary?.DeepSeconds ?? 0;
        var rem = primary?.RemSeconds ?? 0;
        var light = primary?.LightSeconds ?? 0;
        var awake = primary?.AwakeSeconds ?? 0;
        var total = deep + rem + light + awake;
        if (total > 0)
        {
            double cursor = 0;
            var segs = new List<HypnogramSegment>();
            void Push(string name, int sec)
            {
                if (sec <= 0) return;
                var frac = (double)sec / total;
                segs.Add(new HypnogramSegment(name, cursor, cursor + frac));
                cursor += frac;
            }
            Push("deep", deep);
            Push("light", light);
            Push("rem", rem);
            Push("awake", awake);
            HypnogramCanvas.Update(segs, "Start", "Wake", _skin);
            return;
        }

        HypnogramCanvas.Update([], "", "", _skin);
    }

    private void RenderTrends()
    {
        var points = _weeklyRows.Select(r =>
        {
            var label = DateTime.TryParse(r.LocalDate, out var dt) ? dt.ToString("ddd") : r.LocalDate;
            return _trendMetric switch
            {
                "sleep" => new TrendBarPoint(label, (r.SleepAsleepS ?? 0) / 3600.0, r.SleepAsleepS > 0 ? $"{r.SleepAsleepS / 3600.0:0.0}h" : "-"),
                "stress" => new TrendBarPoint(label, r.StressAvg ?? 0, r.StressAvg > 0 ? $"{r.StressAvg}" : "-"),
                "rhr" => new TrendBarPoint(label, r.Rhr ?? 0, r.Rhr > 0 ? $"{r.Rhr:0}" : "-"),
                "hrv" => new TrendBarPoint(label, r.HrvRmssd ?? r.HrvSdnn ?? 0, (r.HrvRmssd ?? r.HrvSdnn) > 0 ? $"{(r.HrvRmssd ?? r.HrvSdnn):0}" : "-"),
                _ => new TrendBarPoint(label, r.Steps ?? 0, r.Steps > 0 ? $"{r.Steps / 1000.0:0.0}k" : "-")
            };
        }).ToList();

        TrendsCanvas.Update(points, _skin);
    }

    private static string FormatContributors(ReadinessSummary readiness)
    {
        var lines = new List<string>();
        foreach (var pillar in new[] { readiness.Pillars.Recovery, readiness.Pillars.Sleep, readiness.Pillars.BodyBalance })
        {
            lines.Add($"[{pillar.Title.ToUpperInvariant()}] {pillar.Score}/100 ({pillar.Status})");
            foreach (var c in pillar.Contributors)
            {
                var scoreStr = c.Score.HasValue ? $"{c.Score.Value,3}" : " --";
                lines.Add($"  · {c.Title,-26} {scoreStr}  {c.FormattedValue,-10}  ({c.Status})");
            }
        }
        return string.Join("\n", lines);
    }

    private static string FormatHm(int seconds)
    {
        var mins = Math.Max(0, seconds / 60);
        var h = mins / 60;
        var m = mins % 60;
        return h > 0 ? $"{h}h {m}m" : $"{m}m";
    }

    private static DateTime? ParseDateTime(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        return DateTime.TryParse(raw, out var dt)
            ? (dt.Kind == DateTimeKind.Utc ? dt.ToLocalTime() : dt)
            : null;
    }

    private async void OnPrevDayClick(object? sender, RoutedEventArgs e) { _selectedDate = _selectedDate.AddDays(-1); await LoadDateAsync(); }
    private async void OnNextDayClick(object? sender, RoutedEventArgs e) { if (_selectedDate.Date < DateTime.Today) { _selectedDate = _selectedDate.AddDays(1); await LoadDateAsync(); } }
    private async void OnTodayClick(object? sender, RoutedEventArgs e) { _selectedDate = DateTime.Today; await LoadDateAsync(); }
    private async void OnRefreshClick(object? sender, RoutedEventArgs e) => await LoadDateAsync(forceRefresh: true);
    private void OnTrendStepsClick(object? sender, RoutedEventArgs e) { _trendMetric = "steps"; RenderTrends(); }
    private void OnTrendSleepClick(object? sender, RoutedEventArgs e) { _trendMetric = "sleep"; RenderTrends(); }
    private void OnTrendStressClick(object? sender, RoutedEventArgs e) { _trendMetric = "stress"; RenderTrends(); }
    private void OnTrendRhrClick(object? sender, RoutedEventArgs e) { _trendMetric = "rhr"; RenderTrends(); }
    private void OnTrendHrvClick(object? sender, RoutedEventArgs e) { _trendMetric = "hrv"; RenderTrends(); }
}
