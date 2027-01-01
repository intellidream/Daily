using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Transformation;
using Avalonia.Threading;
using Daily.Linux.Controls;
using Daily.Linux.Services;
using Daily.Models.Health;
using Microsoft.Extensions.DependencyInjection;
using SkiaSharp;

namespace Daily.Linux.Views;

/// <summary>
/// Full macOS-parity Health Studio matching MacOS/Daily/Views/Health/:
/// Overview, Readiness, Sleep, Stress (+ Interactive Breathwork), Vitals, Trends.
/// 100% consumer-only (zero Supabase uploads; scalar-only 7d Trends; 8-day HR cutoff).
/// </summary>
public partial class HealthView : UserControl
{
    public enum HealthSubTab { Overview, Readiness, Sleep, Stress, Vitals, Trends }

    private sealed record BreathingSpec(string Id, string Title, string Description, int RecommendedCycles, (string Label, int Seconds, double Scale)[] Steps);

    private static readonly BreathingSpec[] BreathingProtocols =
    [
        new("sigh", "Physiological Sigh", "Double nose inhale followed by a long mouth sigh — fastest clinical autonomic reset.", 6,
            [("Deep Inhale (Nose)", 2, 1.25), ("Quick Top-Off Inhale", 1, 1.40), ("Long Sigh Exhale", 5, 0.85)]),
        new("box", "Box Breathing", "Equal 4-second inhale, hold, exhale, and empty hold to stabilize sympathetic tone.", 5,
            [("Inhale (4s)", 4, 1.35), ("Hold Breath (4s)", 4, 1.35), ("Exhale (4s)", 4, 0.85), ("Hold Empty (4s)", 4, 0.85)]),
        new("resonance", "Resonance Flow", "Coherent 5s/5s breathing (~6 breaths/min) maximizing vagal HRV amplitude.", 6,
            [("Smooth Inhale", 5, 1.30), ("Smooth Exhale", 5, 0.85)]),
        new("478", "4-7-8 Relax", "Extended exhale cadence calming cardiovascular arousal before sleep.", 4,
            [("Inhale (4s)", 4, 1.35), ("Hold (7s)", 7, 1.35), ("Exhale Mouth (8s)", 8, 0.80)])
    ];

    private readonly LinuxHealthService _health;
    private readonly LinuxSkinManager _skinManager;
    private AppUiSkin _skin = AppUiSkin.LiquidGlass;
    private DateTime _selectedDate = DateTime.Today;
    private HealthSubTab _activeTab = HealthSubTab.Overview;
    private string? _selectedDeviceFilter;
    private int? _selectedSleepSegmentIndex;

    private HealthDailySummaryRecord? _summary;
    private List<HealthDailySummaryRecord> _weeklyRows = [];
    private List<IntradayHeartRatePoint> _hrPoints = [];
    private List<string> _availableSources = [];

    // Interactive Breathwork state
    private int _protocolIdx;
    private bool _breathingActive;
    private int _breathStepIdx;
    private int _breathSecondsLeft = 4;
    private int _breathCyclesDone;
    private string _breathPhaseText = "Ready to begin";
    private DispatcherTimer? _breathTimer;
    private Border? _breathBubble;
    private TextBlock? _breathPhaseLabel;
    private TextBlock? _breathCountdownLabel;
    private Button? _breathToggleBtn;
    private MonkeyMascotCanvas? _activeMascot;
    private DispatcherTimer? _scrollAnimTimer;

    public event Action? NavigateBackRequested;

    public HealthView()
    {
        InitializeComponent();
        _health = App.Services.GetRequiredService<LinuxHealthService>();
        _skinManager = App.Services.GetRequiredService<LinuxSkinManager>();
        _skin = _skinManager.CurrentSkin;

        BackBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.ChevronLeft, 14, Brushes.White, 2.2);
        PrevDayBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.ChevronLeft, 11, Brushes.White, 2.2);
        NextDayBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.ChevronRight, 11, Brushes.White, 2.2);
        CalIconHost.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Calendar, 13, CyanBrush(), 1.9);
        RefreshBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Refresh, 14, new SolidColorBrush(Color.Parse("#D0DCEB")), 1.9);
        DeviceFilterBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Watch, 15, CyanBrush(), 1.9);

        ApplySkin(_skin);
        RenderActiveTab();
    }

    public void StopTransientAnimations()
    {
        StopBreathing();
        _activeMascot?.StopPulse();
        _scrollAnimTimer?.Stop();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        StopTransientAnimations();
        base.OnDetachedFromVisualTree(e);
    }

    public void ApplySkin(AppUiSkin skin)
    {
        _skin = skin;
        var isLcars = skin.IsLcars();
        var p = LcarsPalette.ForSkin(skin);
        var lcarsFont = Application.Current?.Resources["LcarsFont"] as FontFamily;

        LcarsHeaderRule.IsVisible = isLcars;
        if (isLcars)
        {
            DayNavBorder.Background = new SolidColorBrush(Color.Parse("#121218"));
            DayNavBorder.BorderBrush = new SolidColorBrush(p.Secondary) { Opacity = 0.55 };
            DayNavBorder.CornerRadius = new CornerRadius(6);
            CalIconHost.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Calendar, 13, new SolidColorBrush(p.Primary), 1.9);
            DateTitleText.FontFamily = lcarsFont ?? FontFamily.Default;
            SubTabHost.Background = Brushes.Transparent;
            SubTabHost.BorderThickness = new Thickness(0);
            SubTabHost.Padding = new Thickness(0);
            LcarsHeaderLabel.Foreground = new SolidColorBrush(p.Primary);
        }
        else
        {
            DayNavBorder.Background = new SolidColorBrush(Color.Parse("#12FFFFFF"));
            DayNavBorder.BorderBrush = new SolidColorBrush(Color.Parse("#1FFFFFFF"));
            DayNavBorder.CornerRadius = new CornerRadius(18);
            CalIconHost.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Calendar, 13, CyanBrush(), 1.9);
            DateTitleText.FontFamily = FontFamily.Default;
            SubTabHost.Background = new SolidColorBrush(Color.Parse("#0DFFFFFF"));
            SubTabHost.BorderBrush = new SolidColorBrush(Color.Parse("#18FFFFFF"));
            SubTabHost.BorderThickness = new Thickness(1);
            SubTabHost.CornerRadius = new CornerRadius(20);
            SubTabHost.Padding = new Thickness(4);
        }

        RebuildSubTabs();
        RenderActiveTab();
    }

    public async Task LoadDateAsync(bool forceRefresh = false)
    {
        var isToday = _selectedDate.Date == DateTime.Today;
        DateTitleText.Text = isToday
            ? (_skin.IsLcars() ? "TODAY" : "Today")
            : (_skin.IsLcars() ? _selectedDate.ToString("ddd, MMM d").ToUpperInvariant() : _selectedDate.ToString("ddd, MMM d"));
        TodayJumpBtn.IsVisible = !isToday;
        NextDayBtn.Opacity = isToday ? 0.25 : 1.0;
        NextDayBtn.IsEnabled = !isToday;

        StatusBannerText.IsVisible = true;
        StatusBannerText.Text = $"Loading telemetry for {_selectedDate:yyyy-MM-dd}...";

        try
        {
            var summaryTask = _health.GetDailySummaryAsync(_selectedDate, forceRefresh);
            var trendsTask = _health.GetWeeklyTrendsAsync(_selectedDate, 7, forceRefresh);
            await Task.WhenAll(summaryTask, trendsTask);

            _summary = summaryTask.Result;
            _weeklyRows = trendsTask.Result;
            _hrPoints = await _health.GetIntradayHeartRateAsync(_selectedDate, _summary, forceRefresh);
            _selectedSleepSegmentIndex = null;

            _availableSources = (_summary?.Summary?.Sources ?? [])
                .Where(s => !string.IsNullOrWhiteSpace(s) && !DeviceSource.From(s).IsVirtualEngine)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            StatusBannerText.IsVisible = _summary == null;
            if (_summary == null)
                StatusBannerText.Text = "No canonical summary for this date (sign in or select an earlier day).";

            UpdateDeviceButtonTint();
            RenderActiveTab();
        }
        catch (Exception ex)
        {
            StatusBannerText.IsVisible = true;
            StatusBannerText.Text = $"Health load warning: {ex.Message}";
        }
    }

    public void SelectSubTab(string subTab)
    {
        var target = (subTab ?? "").Trim().ToLowerInvariant() switch
        {
            "readiness" => HealthSubTab.Readiness,
            "sleep" => HealthSubTab.Sleep,
            "stress" => HealthSubTab.Stress,
            "vitals" => HealthSubTab.Vitals,
            "trends" => HealthSubTab.Trends,
            _ => HealthSubTab.Overview
        };
        if (_activeTab == HealthSubTab.Stress && target != HealthSubTab.Stress)
            StopTransientAnimations();
        _activeTab = target;
        RebuildSubTabs();
        RenderActiveTab();
    }

    // ── Sub-Tab Switcher ───────────────────────────────────────────────────

    private void RebuildSubTabs()
    {
        SubTabGrid.Children.Clear();
        var isLcars = _skin.IsLcars();
        var p = LcarsPalette.ForSkin(_skin);
        var lcarsFont = Application.Current?.Resources["LcarsFont"] as FontFamily;

        var tabs = new (HealthSubTab Tab, string Label)[]
        {
            (HealthSubTab.Overview, "Overview"),
            (HealthSubTab.Readiness, "Readiness"),
            (HealthSubTab.Sleep, "Sleep"),
            (HealthSubTab.Stress, "Stress"),
            (HealthSubTab.Vitals, "Vitals"),
            (HealthSubTab.Trends, "Trends")
        };

        for (int i = 0; i < tabs.Length; i++)
        {
            var (tab, label) = tabs[i];
            var isSel = tab == _activeTab;
            var btn = new Button
            {
                Content = isLcars ? label.ToUpperInvariant() : label,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                Padding = new Thickness(8, 8),
                FontSize = isLcars ? 11.5 : 12,
                FontWeight = isSel ? FontWeight.Bold : FontWeight.SemiBold,
                FontFamily = isLcars && lcarsFont != null ? lcarsFont : FontFamily.Default,
                BorderThickness = new Thickness(0),
                CornerRadius = isLcars ? new CornerRadius(12, 3, 3, 12) : new CornerRadius(16),
                Cursor = new Cursor(StandardCursorType.Hand)
            };

            if (isLcars)
            {
                var lcarsCycle = new[] { p.Primary, p.Secondary, p.Accent, p.Info, p.Highlight, p.Alert };
                var tabCol = lcarsCycle[i % lcarsCycle.Length];
                btn.Background = isSel ? new SolidColorBrush(tabCol) : new SolidColorBrush(Color.Parse("#14141A"));
                btn.Foreground = isSel ? Brushes.Black : new SolidColorBrush(p.TextPrimary);
            }
            else
            {
                btn.Background = isSel ? new SolidColorBrush(Color.Parse("#22FFFFFF")) : Brushes.Transparent;
                btn.Foreground = isSel ? Brushes.White : new SolidColorBrush(Color.Parse("#99FFFFFF"));
            }

            btn.Click += (_, _) =>
            {
                if (_activeTab == tab) return;
                if (_activeTab == HealthSubTab.Stress) StopTransientAnimations();
                _activeTab = tab;
                RebuildSubTabs();
                RenderActiveTab();
            };

            Grid.SetColumn(btn, i);
            SubTabGrid.Children.Add(btn);
        }
    }

    private void RenderActiveTab()
    {
        StopTransientAnimations();
        ContentHost.Children.Clear();

        if (!string.IsNullOrWhiteSpace(_selectedDeviceFilter))
        {
            var filterRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8 };
            filterRow.Children.Add(new TextBlock
            {
                Text = $"Device filter active: {_selectedDeviceFilter}",
                FontSize = 11.5, FontWeight = FontWeight.SemiBold, Foreground = CyanBrush(), VerticalAlignment = VerticalAlignment.Center
            });
            var clr = new Button
            {
                Content = "Show All", Classes = { "quickChip" }, Padding = new Thickness(10, 3), FontSize = 10.5, Foreground = Brushes.White
            };
            clr.Click += (_, _) => { _selectedDeviceFilter = null; RenderActiveTab(); };
            Grid.SetColumn(clr, 1); filterRow.Children.Add(clr);
            ContentHost.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(12, 7),
                Background = new SolidColorBrush(Color.Parse("#1F00E5FF")),
                BorderBrush = new SolidColorBrush(Color.Parse("#5500E5FF")),
                BorderThickness = new Thickness(1),
                Child = filterRow
            });
        }

        switch (_activeTab)
        {
            case HealthSubTab.Overview: BuildOverviewTab(); break;
            case HealthSubTab.Readiness: BuildReadinessTab(); break;
            case HealthSubTab.Sleep: BuildSleepTab(); break;
            case HealthSubTab.Stress: BuildStressTab(); break;
            case HealthSubTab.Vitals: BuildVitalsTab(); break;
            case HealthSubTab.Trends: BuildTrendsTab(); break;
        }
    }

    // ── Tab 1: Overview ────────────────────────────────────────────────────

    private void BuildOverviewTab()
    {
        var act = _summary?.Summary?.Activity;
        var cardio = _summary?.Summary?.Cardiovascular;
        var steps = act?.TotalSteps ?? _summary?.Steps ?? 0;
        var kcal = act?.ActiveCaloriesKcal ?? _summary?.ActiveKcal ?? 0;
        var bpm = cardio?.LatestBpm ?? cardio?.AverageHeartRateBpm ?? 0;

        // 1. Activity Hero Card
        var heroGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 20 };
        var rings = new DualActivityRingsCanvas { Width = 96, Height = 96, VerticalAlignment = VerticalAlignment.Center };
        rings.Update(steps, kcal, _skin);
        heroGrid.Children.Add(rings);

        var info = new StackPanel { Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        var stepsRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        stepsRow.Children.Add(new TextBlock { Text = $"{steps:N0}", FontSize = 28, FontWeight = FontWeight.Bold, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Bottom });
        stepsRow.Children.Add(new TextBlock { Text = "/ 10,000 steps", FontSize = 12.5, FontWeight = FontWeight.SemiBold, Foreground = MutedBrush(), VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 4) });
        info.Children.Add(stepsRow);

        var actSource = act?.SourceDevice ?? _summary?.Summary?.Sources?.FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(actSource))
            info.Children.Add(CreateDeviceBadge(actSource, compact: true));

        var subRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 22, Margin = new Thickness(0, 2, 0, 0) };
        subRow.Children.Add(CreateMiniMetric("Active Calories", $"{kcal:0} kcal", "#FF8033"));
        subRow.Children.Add(CreateMiniMetric("Current BPM", bpm > 0 ? $"{bpm:0} bpm" : "--", "#FF2D55"));
        info.Children.Add(subRow);
        Grid.SetColumn(info, 1);
        heroGrid.Children.Add(info);
        ContentHost.Children.Add(Card(heroGrid, 20, "#00E5FF"));

        // 2. Hourly Step Cadence Histogram
        var hourly = act?.HourlySteps?.Select(b => new HourlyStepPoint(b.Hour, b.Steps)).ToList() ?? [];
        var activeHrs = hourly.Count(h => h.Steps >= 250);
        var histPanel = new StackPanel { Spacing = 10 };
        var histHdr = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var histLeft = new StackPanel { Spacing = 2 };
        var histTagRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        histTagRow.Children.Add(new TextBlock { Text = "STEP CADENCE", FontSize = 11, FontWeight = FontWeight.Bold, Foreground = CyanBrush() });
        if (!string.IsNullOrWhiteSpace(act?.SourceDevice)) histTagRow.Children.Add(CreateDeviceBadge(act.SourceDevice, compact: true));
        histLeft.Children.Add(histTagRow);
        histLeft.Children.Add(new TextBlock { Text = $"{steps:N0} steps", FontSize = 24, FontWeight = FontWeight.Bold, Foreground = Brushes.White });
        histHdr.Children.Add(histLeft);
        var activeHrPanel = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        activeHrPanel.Children.Add(new TextBlock { Text = "Active Hours", FontSize = 10.5, Foreground = MutedBrush(), HorizontalAlignment = HorizontalAlignment.Right });
        activeHrPanel.Children.Add(new TextBlock { Text = $"{activeHrs} of 12 hrs", FontSize = 15, FontWeight = FontWeight.Bold, Foreground = CyanBrush(), HorizontalAlignment = HorizontalAlignment.Right });
        Grid.SetColumn(activeHrPanel, 1);
        histHdr.Children.Add(activeHrPanel);
        histPanel.Children.Add(histHdr);

        var histCanvas = new HourlyStepsHistogramCanvas { Height = 118 };
        histCanvas.Update(hourly, _skin);
        histPanel.Children.Add(histCanvas);

        var peak = hourly.OrderByDescending(h => h.Steps).FirstOrDefault();
        if (peak != null && peak.Steps > 0)
        {
            histPanel.Children.Add(new Border
            {
                Background = new SolidColorBrush(Color.Parse("#10FFFFFF")),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(10, 5),
                HorizontalAlignment = HorizontalAlignment.Left,
                Child = new TextBlock { Text = $"Peak activity at {peak.Hour:00}:00 — {peak.Steps:N0} steps", FontSize = 11.5, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White }
            });
        }
        ContentHost.Children.Add(Card(histPanel, 18, "#00E5FF"));

        // 3. Clinical Readiness Preview Card
        ContentHost.Children.Add(BuildReadinessPreviewCard());

        // 4. Last Night's Sleep Preview Card
        var sleep = _summary?.Summary?.Sleep?.PrimarySession;
        if (sleep != null)
            ContentHost.Children.Add(BuildSleepPreviewCard(sleep));

        // 5. Stress & Autonomic Balance Preview Card
        ContentHost.Children.Add(BuildStressPreviewCard());

        // 6. Primary Vitals Tiles Grid
        ContentHost.Children.Add(BuildVitalsGrid());
    }

    private Border BuildReadinessPreviewCard()
    {
        var r = _summary?.Summary?.Readiness;
        var hasData = r?.HasData == true;
        var colHex = hasData ? ReadinessStatusHelper.GetColorHex(r!.Status) : "#8E8E93";

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 14 };
        var ring = new ReadinessRingCanvas { Width = 48, Height = 48, Compact = true, VerticalAlignment = VerticalAlignment.Center };
        ring.Update(r?.Score ?? 0, r?.Status ?? "--", hasData, _skin, colHex);
        grid.Children.Add(ring);

        var text = new StackPanel { Spacing = 3, VerticalAlignment = VerticalAlignment.Center };
        var topRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        topRow.Children.Add(new TextBlock { Text = "CLINICAL READINESS", FontSize = 10, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse(colHex)) });
        if (hasData && !string.IsNullOrWhiteSpace(r!.PrimarySourceDevice))
            topRow.Children.Add(CreateDeviceBadge(r.PrimarySourceDevice, compact: true));
        text.Children.Add(topRow);
        if (hasData)
        {
            text.Children.Add(new TextBlock { Text = $"{r!.Status} • {r.Headline}", FontSize = 15, FontWeight = FontWeight.Bold, Foreground = Brushes.White });
            text.Children.Add(new TextBlock
            {
                Text = $"Rec {(r.Pillars.Recovery.HasData ? r.Pillars.Recovery.Score.ToString() : "--")}  •  Slp {(r.Pillars.Sleep.HasData ? r.Pillars.Sleep.Score.ToString() : "--")}  •  Body {(r.Pillars.BodyBalance.HasData ? r.Pillars.BodyBalance.Score.ToString() : "--")}",
                FontSize = 11.5, FontWeight = FontWeight.SemiBold, Foreground = MutedBrush()
            });
        }
        else
        {
            text.Children.Add(new TextBlock { Text = "Calibrating", FontSize = 15, FontWeight = FontWeight.Bold, Foreground = Brushes.White });
            text.Children.Add(new TextBlock { Text = "Click to inspect Recovery, Sleep & Body Balance", FontSize = 11.5, Foreground = MutedBrush() });
        }
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);

        var chev = VectorIcons.CreateStrokeIcon(VectorIcons.ChevronRight, 13, MutedBrush(), 2.0);
        Grid.SetColumn(chev, 2);
        grid.Children.Add(chev);

        var card = Card(grid, 16, colHex);
        card.Cursor = new Cursor(StandardCursorType.Hand);
        ScrollSafeTapHelper.Attach(card, () => SwitchSubTab(HealthSubTab.Readiness));
        return card;
    }

    private Border BuildSleepPreviewCard(CanonicalSleepSession s)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 14 };
        var iconCircle = new Border
        {
            Width = 44, Height = 44, CornerRadius = new CornerRadius(22),
            Background = new SolidColorBrush(Color.Parse("#2EAF52DE")),
            Child = VectorIcons.CreateStrokeIcon(VectorIcons.Moon, 18, new SolidColorBrush(Color.Parse("#AF52DE")), 1.9)
        };
        grid.Children.Add(iconCircle);

        var text = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        var topRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        topRow.Children.Add(new TextBlock { Text = "LAST NIGHT'S SLEEP", FontSize = 10, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse("#AF52DE")) });
        if (!string.IsNullOrWhiteSpace(s.EffectiveSourceDevice))
            topRow.Children.Add(CreateDeviceBadge(s.EffectiveSourceDevice, compact: true));
        text.Children.Add(topRow);
        text.Children.Add(new TextBlock { Text = FormatHm(s.AsleepSeconds), FontSize = 20, FontWeight = FontWeight.Bold, Foreground = Brushes.White });
        text.Children.Add(new TextBlock { Text = $"{s.SleepScore} Score • {s.QualityRating ?? RateSleep(s.SleepScore)} • {s.EfficiencyPercent}% efficiency", FontSize = 11.5, Foreground = MutedBrush() });
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);

        var chev = VectorIcons.CreateStrokeIcon(VectorIcons.ChevronRight, 13, MutedBrush(), 2.0);
        Grid.SetColumn(chev, 2);
        grid.Children.Add(chev);

        var card = Card(grid, 16, "#AF52DE");
        card.Cursor = new Cursor(StandardCursorType.Hand);
        ScrollSafeTapHelper.Attach(card, () => SwitchSubTab(HealthSubTab.Sleep));
        return card;
    }

    private Border BuildStressPreviewCard()
    {
        var st = _summary?.Summary?.Stress;
        var score = st?.CurrentScore > 0 ? st.CurrentScore : st?.DailyAverageScore ?? _summary?.StressAvg ?? 0;
        var hasData = score > 0;
        var mood = ResolveMonkeyMood(st?.MonkeyMood, score);
        var colHex = StressColorHex(score);

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 14 };
        var monkey = new MonkeyMascotCanvas { Width = 44, Height = 44, VerticalAlignment = VerticalAlignment.Center };
        monkey.Update(mood, animate: false);
        grid.Children.Add(monkey);

        var text = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        var topRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        topRow.Children.Add(new TextBlock { Text = "STRESS & AUTONOMIC BALANCE", FontSize = 10, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse(hasData ? colHex : "#8E8E93")) });
        if (!string.IsNullOrWhiteSpace(st?.SourceDevice))
            topRow.Children.Add(CreateDeviceBadge(st.SourceDevice, compact: true));
        text.Children.Add(topRow);
        if (hasData)
        {
            text.Children.Add(new TextBlock { Text = $"{score} • {st?.CurrentLevel ?? StressLevelName(score)} ({Cap(mood)})", FontSize = 17, FontWeight = FontWeight.Bold, Foreground = Brushes.White });
            text.Children.Add(new TextBlock { Text = st?.AdviceQuote ?? DefaultMoodAdvice(mood), FontSize = 11.5, Foreground = MutedBrush(), TextTrimming = TextTrimming.CharacterEllipsis });
        }
        else
        {
            text.Children.Add(new TextBlock { Text = "--  No Telemetry", FontSize = 17, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse("#88FFFFFF")) });
            text.Children.Add(new TextBlock { Text = "Click to launch guided autonomic breathwork anytime", FontSize = 11.5, Foreground = MutedBrush() });
        }
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);

        var chev = VectorIcons.CreateStrokeIcon(VectorIcons.ChevronRight, 13, MutedBrush(), 2.0);
        Grid.SetColumn(chev, 2);
        grid.Children.Add(chev);

        var card = Card(grid, 16, colHex);
        card.Cursor = new Cursor(StandardCursorType.Hand);
        ScrollSafeTapHelper.Attach(card, () => SwitchSubTab(HealthSubTab.Stress));
        return card;
    }

    // ── Tab 2: Readiness Studio ────────────────────────────────────────────

    private void BuildReadinessTab()
    {
        var r = _summary?.Summary?.Readiness;
        if (r == null || !r.HasData)
        {
            var empty = new StackPanel { Spacing = 10, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 12) };
            empty.Children.Add(VectorIcons.CreateStrokeIcon(VectorIcons.Heart, 34, CyanBrush(), 1.7));
            empty.Children.Add(new TextBlock { Text = "Readiness Calibrating", FontSize = 18, FontWeight = FontWeight.Bold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center });
            empty.Children.Add(new TextBlock { Text = "Wear your ring or smartwatch overnight to unlock HRV balance, resting heart rate, sleep architecture, and body temperature readiness.", FontSize = 12.5, Foreground = MutedBrush(), TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, MaxWidth = 480 });
            ContentHost.Children.Add(Card(empty, 28, "#00E5FF"));
            return;
        }

        var accent = ReadinessStatusHelper.GetColorHex(r.Status);
        var heroStack = new StackPanel { Spacing = 16 };
        var topGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 20 };
        var ring = new ReadinessRingCanvas { Width = 112, Height = 112, VerticalAlignment = VerticalAlignment.Center };
        ring.Update(r.Score, "READINESS", true, _skin, accent);
        topGrid.Children.Add(ring);

        var rInfo = new StackPanel { Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        var badgeRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        badgeRow.Children.Add(CreatePillBadge(r.Status.ToUpperInvariant(), accent));
        if (!string.IsNullOrWhiteSpace(r.PrimarySourceDevice))
            badgeRow.Children.Add(CreateDeviceBadge(r.PrimarySourceDevice, compact: true));
        rInfo.Children.Add(badgeRow);
        rInfo.Children.Add(new TextBlock { Text = r.Headline, FontSize = 18, FontWeight = FontWeight.Bold, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap });
        rInfo.Children.Add(new TextBlock { Text = r.Narrative, FontSize = 12.5, Foreground = new SolidColorBrush(Color.Parse("#CCFFFFFF")), TextWrapping = TextWrapping.Wrap, LineHeight = 18 });
        rInfo.Children.Add(new TextBlock { Text = $"{r.ActiveSignalsCount}/{r.TotalSignalsCount} signals • {r.Confidence} confidence", FontSize = 11, FontWeight = FontWeight.SemiBold, Foreground = MutedBrush() });
        Grid.SetColumn(rInfo, 1);
        topGrid.Children.Add(rInfo);
        heroStack.Children.Add(topGrid);

        // 3 Pillar Quick Overview Strip
        heroStack.Children.Add(new Border { Height = 1, Background = new SolidColorBrush(Color.Parse("#14FFFFFF")) });
        var pillarStrip = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*,*"), ColumnSpacing = 14 };
        var allPillars = r.Pillars.AllPillars;
        for (int i = 0; i < allPillars.Count; i++)
        {
            var pl = allPillars[i];
            var pCol = ReadinessStatusHelper.GetColorHex(pl.Status);
            var ps = new StackPanel { Spacing = 5 };
            var hdr = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            hdr.Children.Add(new TextBlock { Text = pl.Title.ToUpperInvariant(), FontSize = 9.5, FontWeight = FontWeight.Bold, Foreground = MutedBrush() });
            var sc = new TextBlock { Text = pl.HasData ? pl.Score.ToString() : "--", FontSize = 13, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse(pl.HasData ? pCol : "#8E8E93")) };
            Grid.SetColumn(sc, 1);
            hdr.Children.Add(sc);
            ps.Children.Add(hdr);
            ps.Children.Add(CreateProgressBar(pl.HasData ? pl.Score / 100.0 : 0, pCol, 5));
            Grid.SetColumn(ps, i);
            pillarStrip.Children.Add(ps);
        }
        heroStack.Children.Add(pillarStrip);
        ContentHost.Children.Add(Card(heroStack, 20, accent));

        // Individual Pillar Cards
        foreach (var pillar in allPillars)
            ContentHost.Children.Add(BuildReadinessPillarCard(pillar));
    }

    private Border BuildReadinessPillarCard(ReadinessPillarScore pillar)
    {
        var pCol = ReadinessStatusHelper.GetColorHex(pillar.Status);
        var effPct = (int)Math.Round(pillar.EffectiveWeight * 100);
        var basePct = (int)Math.Round(pillar.BaseWeight * 100);

        var stack = new StackPanel { Spacing = 12 };
        var hdr = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var left = new StackPanel { Spacing = 2 };
        left.Children.Add(new TextBlock { Text = pillar.Title, FontSize = 16, FontWeight = FontWeight.Bold, Foreground = Brushes.White });
        left.Children.Add(new TextBlock
        {
            Text = pillar.HasData && effPct != basePct ? $"Weight {effPct}% (re-weighted from {basePct}%)" : $"Pillar weight {basePct}%",
            FontSize = 10.5, Foreground = MutedBrush()
        });
        hdr.Children.Add(left);
        var right = CreatePillBadge(pillar.HasData ? $"{pillar.Score} • {pillar.Status}" : "No Sensor Data", pillar.HasData ? pCol : "#8E8E93");
        Grid.SetColumn(right, 1);
        hdr.Children.Add(right);
        stack.Children.Add(hdr);
        stack.Children.Add(new Border { Height = 1, Background = new SolidColorBrush(Color.Parse("#14FFFFFF")) });

        foreach (var c in pillar.Contributors)
        {
            var cCol = ReadinessStatusHelper.GetColorHex(c.Status);
            var row = new StackPanel { Spacing = 5 };
            var rg = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            var cl = new StackPanel { Spacing = 2 };
            var titleRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            titleRow.Children.Add(new TextBlock { Text = c.Title, FontSize = 13.5, FontWeight = FontWeight.SemiBold, Foreground = c.IsAvailable ? Brushes.White : new SolidColorBrush(Color.Parse("#80FFFFFF")) });
            if (c.IsAvailable && !string.IsNullOrWhiteSpace(c.SourceDevice))
                titleRow.Children.Add(CreateDeviceBadge(c.SourceDevice, compact: true));
            cl.Children.Add(titleRow);

            var metaParts = new List<string>();
            if (!string.IsNullOrWhiteSpace(c.DeltaText)) metaParts.Add(c.DeltaText);
            if (!string.IsNullOrWhiteSpace(c.BaselineText)) metaParts.Add(c.BaselineText);
            if (!c.IsAvailable) metaParts.Add("Not recorded by active sensor");
            if (metaParts.Count > 0)
                cl.Children.Add(new TextBlock { Text = string.Join(" • ", metaParts), FontSize = 10.5, Foreground = c.IsAvailable ? new SolidColorBrush(Color.Parse(cCol)) : MutedBrush() });
            rg.Children.Add(cl);

            var cr = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right, Spacing = 1 };
            cr.Children.Add(new TextBlock { Text = c.FormattedValue, FontSize = 15, FontWeight = FontWeight.Bold, Foreground = c.IsAvailable ? Brushes.White : MutedBrush(), HorizontalAlignment = HorizontalAlignment.Right });
            if (c.IsAvailable && c.Score.HasValue)
                cr.Children.Add(new TextBlock { Text = $"{c.Status} • {c.Score.Value}", FontSize = 10, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse(cCol)), HorizontalAlignment = HorizontalAlignment.Right });
            Grid.SetColumn(cr, 1);
            rg.Children.Add(cr);
            row.Children.Add(rg);
            row.Children.Add(CreateProgressBar(c.IsAvailable && c.Score.HasValue ? c.Score.Value / 100.0 : 0, cCol, 5));
            stack.Children.Add(row);
        }

        return Card(stack, 18, pCol);
    }

    // ── Tab 3: Sleep Studio ────────────────────────────────────────────────

    private void BuildSleepTab()
    {
        var sleepSummary = _summary?.Summary?.Sleep;
        var primary = sleepSummary?.PrimarySession;
        if (primary == null)
        {
            var empty = new StackPanel { Spacing = 10, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 14) };
            empty.Children.Add(VectorIcons.CreateStrokeIcon(VectorIcons.Moon, 36, CyanBrush(), 1.7));
            empty.Children.Add(new TextBlock { Text = "No Sleep Data Recorded", FontSize = 17, FontWeight = FontWeight.Bold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center });
            empty.Children.Add(new TextBlock { Text = "Wear your watch or ring overnight to unlock sleep architecture, hypnogram, and recovery verdict.", FontSize = 12, Foreground = MutedBrush(), TextAlignment = TextAlignment.Center });
            ContentHost.Children.Add(Card(empty, 28, "#AF52DE"));
            return;
        }

        var segments = sleepSummary?.AllSessions?.Where(s => !s.IsNap).ToList() ?? [];
        var displayed = (_selectedSleepSegmentIndex.HasValue && _selectedSleepSegmentIndex.Value < segments.Count)
            ? segments[_selectedSleepSegmentIndex.Value]
            : primary;

        // 0. Split-Night Segment Selector
        if (segments.Count >= 2)
        {
            var segBar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            segBar.Children.Add(CreateSegmentChip("Full Night", FormatHm(primary.AsleepSeconds), _selectedSleepSegmentIndex == null, () => { _selectedSleepSegmentIndex = null; RenderActiveTab(); }));
            for (int i = 0; i < segments.Count; i++)
            {
                var idx = i;
                var seg = segments[i];
                segBar.Children.Add(CreateSegmentChip($"Stage {i + 1}", $"{ShortTime(seg.StartTime)}–{ShortTime(seg.EndTime)}", _selectedSleepSegmentIndex == idx, () => { _selectedSleepSegmentIndex = idx; RenderActiveTab(); }));
            }
            ContentHost.Children.Add(segBar);
        }

        // 1. Hero Sleep Score Card (tap score ring to smoothly scroll down to Hypnogram & Stage Details)
        Border? hypCardRef = null;
        var heroStack = new StackPanel { Spacing = 14 };
        var hGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 16 };
        var hLeft = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        var tagRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        tagRow.Children.Add(new TextBlock { Text = _selectedSleepSegmentIndex.HasValue ? $"SLEEP STAGE {_selectedSleepSegmentIndex.Value + 1} OF {segments.Count}" : "LAST NIGHT'S SLEEP", FontSize = 11, FontWeight = FontWeight.Bold, Foreground = CyanBrush() });
        if (!string.IsNullOrWhiteSpace(displayed.EffectiveSourceDevice))
            tagRow.Children.Add(CreateDeviceBadge(displayed.EffectiveSourceDevice, compact: true));
        hLeft.Children.Add(tagRow);
        hLeft.Children.Add(new TextBlock { Text = FormatHm(displayed.AsleepSeconds), FontSize = 32, FontWeight = FontWeight.Bold, Foreground = Brushes.White });
        hLeft.Children.Add(new TextBlock { Text = $"{FormatHm(displayed.DurationSeconds)} in bed • {displayed.EfficiencyPercent}% efficiency", FontSize = 12.5, Foreground = MutedBrush() });
        hGrid.Children.Add(hLeft);

        var scoreRing = new SleepScoreRingCanvas { Width = 80, Height = 80, VerticalAlignment = VerticalAlignment.Center };
        scoreRing.Update(displayed.SleepScore, displayed.QualityRating ?? RateSleep(displayed.SleepScore));
        var scoreRingBtn = new Button
        {
            Classes = { "dashCard" },
            Content = scoreRing,
            Cursor = new Cursor(StandardCursorType.Hand),
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        ToolTip.SetTip(scoreRingBtn, "Jump to Sleep Hypnogram & Stage Details");
        scoreRingBtn.Click += (_, _) => ScrollToControlSmoothly(hypCardRef);
        Grid.SetColumn(scoreRingBtn, 1);
        hGrid.Children.Add(scoreRingBtn);
        heroStack.Children.Add(hGrid);
        heroStack.Children.Add(new Border { Height = 1, Background = new SolidColorBrush(Color.Parse("#14FFFFFF")) });

        var sched = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*,*") };
        var bed = CreateMiniMetric("Bedtime", ShortTime(displayed.StartTime), "#AF52DE");
        var wake = CreateMiniMetric("Wake Time", ShortTime(displayed.EndTime), "#FFBF33");
        wake.HorizontalAlignment = HorizontalAlignment.Center;
        var rest = CreateMiniMetric("Restorative", $"{displayed.RestorativePercent}%", "#00E5FF");
        rest.HorizontalAlignment = HorizontalAlignment.Right;
        sched.Children.Add(bed);
        Grid.SetColumn(wake, 1); sched.Children.Add(wake);
        Grid.SetColumn(rest, 2); sched.Children.Add(rest);
        heroStack.Children.Add(sched);
        ContentHost.Children.Add(Card(heroStack, 20, "#AF52DE"));

        // 2. Sleep Verdict Card
        var verdict = sleepSummary?.Guidance?.Verdict;
        if (verdict != null && !string.IsNullOrWhiteSpace(verdict.Headline))
        {
            var vCol = verdict.Status.ToLowerInvariant() switch { "optimal" => "#00E676", "great" => "#00E5FF", "deficit" => "#FF5E57", _ => "#FFB300" };
            var vStack = new StackPanel { Spacing = 12 };
            var vHdr = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            vHdr.Children.Add(CreatePillBadge(verdict.Status.ToUpperInvariant(), vCol));
            var readScore = _summary?.Summary?.Readiness?.HasData == true ? _summary.Summary.Readiness.Score : verdict.ReadinessScore;
            var rPill = CreatePillBadge($"⚡ {readScore}% Readiness", "#00E5FF");
            Grid.SetColumn(rPill, 1);
            vHdr.Children.Add(rPill);
            vStack.Children.Add(vHdr);
            vStack.Children.Add(new TextBlock { Text = verdict.Headline, FontSize = 16, FontWeight = FontWeight.Bold, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap });
            vStack.Children.Add(new TextBlock { Text = verdict.Narrative, FontSize = 12.5, Foreground = new SolidColorBrush(Color.Parse("#D9FFFFFF")), TextWrapping = TextWrapping.Wrap, LineHeight = 18 });
            vStack.Children.Add(new Border { Height = 1, Background = new SolidColorBrush(Color.Parse("#14FFFFFF")) });
            var rp = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*,*") };
            rp.Children.Add(CreateMiniMetric("Physical Repair", verdict.PhysicalRepairRating, RatingColor(verdict.PhysicalRepairRating)));
            var cr = CreateMiniMetric("Cognitive Rest", verdict.CognitiveRestoreRating, RatingColor(verdict.CognitiveRestoreRating));
            Grid.SetColumn(cr, 1); rp.Children.Add(cr);
            var sc = CreateMiniMetric("Continuity", verdict.SleepContinuityRating, RatingColor(verdict.SleepContinuityRating));
            Grid.SetColumn(sc, 2); rp.Children.Add(sc);
            vStack.Children.Add(rp);
            ContentHost.Children.Add(Card(vStack, 18, vCol));
        }

        // 3. Actionable Sleep Hygiene Tips
        var tips = sleepSummary?.Guidance?.Tips;
        if (tips != null && tips.Count > 0)
        {
            var tStack = new StackPanel { Spacing = 10 };
            var tHdr = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            tHdr.Children.Add(new TextBlock { Text = "ACTIONABLE SLEEP HYGIENE", FontSize = 11, FontWeight = FontWeight.Bold, Foreground = CyanBrush() });
            var aasm = new TextBlock { Text = "AASM Clinical Science", FontSize = 10, Foreground = MutedBrush() };
            Grid.SetColumn(aasm, 1); tHdr.Children.Add(aasm);
            tStack.Children.Add(tHdr);

            foreach (var tip in tips)
            {
                var row = new StackPanel { Spacing = 3, Margin = new Thickness(0, 4) };
                row.Children.Add(new TextBlock { Text = $"{tip.Category.Replace('_', ' ').ToUpperInvariant()} • {tip.Title}", FontSize = 12.5, FontWeight = FontWeight.Bold, Foreground = Brushes.White });
                row.Children.Add(new TextBlock { Text = tip.Advice, FontSize = 12, Foreground = new SolidColorBrush(Color.Parse("#E6FFFFFF")), TextWrapping = TextWrapping.Wrap });
                if (!string.IsNullOrWhiteSpace(tip.ScientificRationale))
                    row.Children.Add(new TextBlock { Text = tip.ScientificRationale, FontSize = 11, Foreground = MutedBrush(), TextWrapping = TextWrapping.Wrap });
                tStack.Children.Add(row);
            }
            ContentHost.Children.Add(Card(tStack, 18, "#FFD600"));
        }

        // 4. Clinical Hypnogram or Proportion Bar
        var hypStack = new StackPanel { Spacing = 12 };
        var hypHdr = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        hypHdr.Children.Add(new TextBlock { Text = displayed.Stages.Count > 0 ? "SLEEP HYPNOGRAM" : "STAGE PROPORTIONS", FontSize = 11, FontWeight = FontWeight.Bold, Foreground = CyanBrush() });
        var inspectLbl = new TextBlock { Text = displayed.Stages.Count > 0 ? "Hover stage to inspect" : "", FontSize = 11, Foreground = MutedBrush() };
        Grid.SetColumn(inspectLbl, 1);
        hypHdr.Children.Add(inspectLbl);
        hypStack.Children.Add(hypHdr);

        if (displayed.Stages.Count > 0)
        {
            var segs = BuildHypnogramSegments(displayed);
            var hyp = new SleepHypnogramCanvas { Height = 164 };
            hyp.Update(segs, ShortTime(displayed.StartTime), ShortTime(displayed.EndTime), _skin, $"← {FormatHm(displayed.AsleepSeconds)} asleep →");
            hyp.StageInspected += st =>
            {
                inspectLbl.Text = st == null
                    ? "Hover stage to inspect"
                    : $"{Cap(st.Stage)} • {st.StartTime}–{st.EndTime} ({st.DurationMinutes}m)";
                inspectLbl.Foreground = st == null ? MutedBrush() : CyanBrush();
            };
            hypStack.Children.Add(hyp);
        }
        else
        {
            var pBar = new StageProportionBarCanvas { Height = 18 };
            pBar.Update(displayed.RemSeconds, displayed.DeepSeconds, displayed.LightSeconds, displayed.AwakeSeconds);
            hypStack.Children.Add(pBar);
        }

        // Stage Legend Strip (REM first, Deep second)
        var legend = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*,*,*") };
        legend.Children.Add(CreateLegendDot("REM", "#00E5FF", FormatHm(displayed.RemSeconds), displayed.RemPercent));
        var dLeg = CreateLegendDot("Deep", "#7C4DFF", FormatHm(displayed.DeepSeconds), displayed.DeepPercent);
        Grid.SetColumn(dLeg, 1); legend.Children.Add(dLeg);
        var lLeg = CreateLegendDot("Light", "#4A9EFF", FormatHm(displayed.LightSeconds), displayed.LightPercent);
        Grid.SetColumn(lLeg, 2); legend.Children.Add(lLeg);
        var aLeg = CreateLegendDot("Awake", "#FF5E57", FormatHm(displayed.AwakeSeconds), displayed.AwakePercent);
        Grid.SetColumn(aLeg, 3); legend.Children.Add(aLeg);
        hypStack.Children.Add(legend);
        hypCardRef = Card(hypStack, 18, "#00E5FF");
        ContentHost.Children.Add(hypCardRef);

        // 5. Architecture 2×2 Grid
        var arch = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), RowDefinitions = new RowDefinitions("Auto,Auto"), ColumnSpacing = 12, RowSpacing = 12 };
        var c0 = CreateArchTile("REM Sleep", FormatHm(displayed.RemSeconds), $"{displayed.RemPercent}% of sleep", "#00E5FF");
        var c1 = CreateArchTile("Deep Sleep", FormatHm(displayed.DeepSeconds), $"{displayed.DeepPercent}% of sleep", "#7C4DFF");
        var c2 = CreateArchTile("Light / Core", FormatHm(displayed.LightSeconds), $"{displayed.LightPercent}% of sleep", "#4A9EFF");
        var c3 = CreateArchTile("Awakenings", $"{displayed.AwakeCount} times", $"{FormatHm(displayed.AwakeSeconds)} awake", "#FF5E57");
        Grid.SetColumn(c1, 1); Grid.SetRow(c2, 1); Grid.SetRow(c3, 1); Grid.SetColumn(c3, 1);
        arch.Children.Add(c0); arch.Children.Add(c1); arch.Children.Add(c2); arch.Children.Add(c3);
        ContentHost.Children.Add(arch);

        // 6. Daytime Naps
        var naps = sleepSummary?.Naps ?? [];
        if (naps.Count > 0)
        {
            ContentHost.Children.Add(new TextBlock { Text = $"DAYTIME NAPS ({naps.Count})", FontSize = 11, FontWeight = FontWeight.Bold, Foreground = CyanBrush(), Margin = new Thickness(4, 4, 0, -4) });
            foreach (var nap in naps)
            {
                var ng = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
                var nl = new StackPanel { Spacing = 2 };
                nl.Children.Add(new TextBlock { Text = "Nap Session", FontSize = 14, FontWeight = FontWeight.Bold, Foreground = Brushes.White });
                nl.Children.Add(new TextBlock { Text = $"{ShortTime(nap.StartTime)} – {ShortTime(nap.EndTime)}", FontSize = 12, Foreground = MutedBrush() });
                ng.Children.Add(nl);
                var nr = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right, Spacing = 2 };
                nr.Children.Add(new TextBlock { Text = FormatHm(nap.DurationSeconds), FontSize = 16, FontWeight = FontWeight.Bold, Foreground = CyanBrush(), HorizontalAlignment = HorizontalAlignment.Right });
                if (!string.IsNullOrWhiteSpace(nap.SourceDevice))
                    nr.Children.Add(CreateDeviceBadge(nap.SourceDevice, compact: true));
                Grid.SetColumn(nr, 1); ng.Children.Add(nr);
                ContentHost.Children.Add(Card(ng, 14, "#00E5FF"));
            }
        }
    }

    private void ScrollToControlSmoothly(Control? target)
    {
        if (target == null || MainScroll.Content is not Visual contentVisual) return;
        var pt = target.TranslatePoint(new Point(0, 0), contentVisual);
        if (!pt.HasValue) return;

        double maxY = Math.Max(0, MainScroll.ScrollBarMaximum.Y);
        double targetY = Math.Clamp(pt.Value.Y - 12, 0, maxY);
        double startY = MainScroll.Offset.Y;
        if (Math.Abs(targetY - startY) < 2) return;

        _scrollAnimTimer?.Stop();
        int step = 0;
        const int totalSteps = 20; // ~320ms @ 16ms
        _scrollAnimTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        _scrollAnimTimer.Tick += (_, _) =>
        {
            step++;
            double t = Math.Clamp((double)step / totalSteps, 0.0, 1.0);
            double ease = 1.0 - Math.Pow(1.0 - t, 3.0);
            MainScroll.Offset = new Vector(MainScroll.Offset.X, startY + (targetY - startY) * ease);
            if (step >= totalSteps)
                _scrollAnimTimer?.Stop();
        };
        _scrollAnimTimer.Start();
    }

    // ── Tab 4: Stress Studio (+ Interactive Breathwork) ────────────────────

    private void BuildStressTab()
    {
        var st = _summary?.Summary?.Stress;
        var score = st?.CurrentScore > 0 ? st.CurrentScore : st?.DailyAverageScore ?? _summary?.StressAvg ?? 0;
        var hasData = score > 0;
        var mood = ResolveMonkeyMood(st?.MonkeyMood, score);
        var colHex = hasData ? StressColorHex(score) : "#8E8E93";

        // 1. Hero Monkey Mascot & Stress Dial Card
        var heroStack = new StackPanel { Spacing = 14 };
        var hGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 20 };
        var mascot = new MonkeyMascotCanvas { Width = 88, Height = 88, VerticalAlignment = VerticalAlignment.Center };
        mascot.Update(mood, animate: true);
        _activeMascot = mascot;
        hGrid.Children.Add(mascot);

        var hRight = new StackPanel { Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        var scRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        scRow.Children.Add(new TextBlock { Text = hasData ? score.ToString() : "--", FontSize = 42, FontWeight = FontWeight.Bold, Foreground = hasData ? Brushes.White : new SolidColorBrush(Color.Parse("#88FFFFFF")) });
        var unitStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        unitStack.Children.Add(new TextBlock { Text = "/ 100", FontSize = 12.5, FontWeight = FontWeight.SemiBold, Foreground = MutedBrush() });
        unitStack.Children.Add(new TextBlock { Text = "STRESS", FontSize = 10, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse(colHex)) });
        scRow.Children.Add(unitStack);
        hRight.Children.Add(scRow);

        var pillRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        pillRow.Children.Add(CreatePillBadge(hasData ? $"{StressLevelName(score).ToUpperInvariant()} • {Cap(mood)}" : "NO TELEMETRY RECORDED", colHex));
        if (!string.IsNullOrWhiteSpace(st?.SourceDevice))
            pillRow.Children.Add(CreateDeviceBadge(st.SourceDevice, compact: true));
        hRight.Children.Add(pillRow);
        Grid.SetColumn(hRight, 1);
        hGrid.Children.Add(hRight);
        heroStack.Children.Add(hGrid);
        heroStack.Children.Add(new Border { Height = 1, Background = new SolidColorBrush(Color.Parse("#14FFFFFF")) });
        heroStack.Children.Add(new TextBlock
        {
            Text = st?.AdviceQuote ?? (hasData ? DefaultMoodAdvice(mood) : "Daily computes physiological stress from HRV and sedentary HR elevation. Use the guided breathwork studio below anytime."),
            FontSize = 13, Foreground = new SolidColorBrush(Color.Parse("#E6FFFFFF")), TextWrapping = TextWrapping.Wrap, LineHeight = 19
        });
        ContentHost.Children.Add(Card(heroStack, 20, colHex));

        if (hasData && st != null)
        {
            // 2. Autonomic Tone Balance Card
            var para = st.AutonomicBalance.ParasympatheticPercent;
            var symp = st.AutonomicBalance.SympatheticPercent;
            var autoStack = new StackPanel { Spacing = 12 };
            var aHdr = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            aHdr.Children.Add(new TextBlock { Text = "AUTONOMIC TONE BALANCE", FontSize = 12, FontWeight = FontWeight.Bold, Foreground = CyanBrush() });
            var dom = new TextBlock { Text = para >= 55 ? "Recovery Dominant" : "Arousal Dominant", FontSize = 11.5, FontWeight = FontWeight.SemiBold, Foreground = new SolidColorBrush(Color.Parse(para >= 55 ? "#00FFB2" : "#FFA726")) };
            Grid.SetColumn(dom, 1); aHdr.Children.Add(dom);
            autoStack.Children.Add(aHdr);

            var dualGrid = new Grid { ColumnDefinitions = new ColumnDefinitions($"{Math.Max(10, para)}*,{Math.Max(10, symp)}*"), ColumnSpacing = 4, Height = 10 };
            dualGrid.Children.Add(new Border { CornerRadius = new CornerRadius(5), Background = new LinearGradientBrush { StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative), GradientStops = [new GradientStop(Color.Parse("#00E5FF"), 0), new GradientStop(Color.Parse("#00FFB2"), 1)] } });
            var sBar = new Border { CornerRadius = new CornerRadius(5), Background = new LinearGradientBrush { StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative), GradientStops = [new GradientStop(Color.Parse("#FFA726"), 0), new GradientStop(Color.Parse("#FF5252"), 1)] } };
            Grid.SetColumn(sBar, 1); dualGrid.Children.Add(sBar);
            autoStack.Children.Add(dualGrid);

            var labels = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*") };
            labels.Children.Add(CreateMiniMetric($"{para}% Parasympathetic", "Rest, repair & heart adaptability", "#00FFB2"));
            var sr = CreateMiniMetric($"{symp}% Sympathetic", "Arousal, energy & cognitive load", "#FFA726");
            sr.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetColumn(sr, 1); labels.Children.Add(sr);
            autoStack.Children.Add(labels);
            ContentHost.Children.Add(Card(autoStack, 18, "#00FFB2"));

            // 3. Physiological Drivers Grid
            var drv = st.BiometricDrivers;
            var hrvDelta = drv.CurrentHrvMs.HasValue && drv.BaselineHrvMs > 0 ? ((drv.CurrentHrvMs.Value - drv.BaselineHrvMs) / drv.BaselineHrvMs) * 100.0 : (double?)null;
            var hrElev = drv.CurrentSedentaryBpm.HasValue && drv.RestingHeartRateBpm.HasValue ? drv.CurrentSedentaryBpm.Value - drv.RestingHeartRateBpm.Value : (double?)null;
            var sleepScore = _summary?.Summary?.Sleep?.PrimarySession?.SleepScore ?? _summary?.SleepScore;

            var dGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), RowDefinitions = new RowDefinitions("Auto,Auto"), ColumnSpacing = 12, RowSpacing = 12 };
            var d0 = CreateArchTile("HRV (SDNN/RMSSD)", drv.CurrentHrvMs.HasValue ? $"{drv.CurrentHrvMs:0} ms" : "-- ms", hrvDelta.HasValue ? $"{hrvDelta:+0;-0}% vs {drv.BaselineHrvMs:0}ms base" : $"Baseline: {drv.BaselineHrvMs:0} ms", "#00E5FF");
            var d1 = CreateArchTile("Resting Heart Rate", drv.RestingHeartRateBpm.HasValue ? $"{drv.RestingHeartRateBpm:0} bpm" : "-- bpm", "Cardiovascular floor", "#FF5252");
            var d2 = CreateArchTile("Sedentary Elevation", hrElev.HasValue ? $"{hrElev:+0;-0} bpm" : "-- bpm", hrElev.HasValue && hrElev <= 6 ? "Calm arousal" : "Resting baseline delta", "#FFA726");
            var d3 = CreateArchTile("Sleep Readiness", sleepScore.HasValue ? $"{sleepScore}%" : "--%", sleepScore >= 75 ? "Optimal recovery" : "Check sleep debt", "#AF52DE");
            Grid.SetColumn(d1, 1); Grid.SetRow(d2, 1); Grid.SetRow(d3, 1); Grid.SetColumn(d3, 1);
            dGrid.Children.Add(d0); dGrid.Children.Add(d1); dGrid.Children.Add(d2); dGrid.Children.Add(d3);
            ContentHost.Children.Add(dGrid);

            // 4. Intraday Stress Rhythm
            var iPts = st.IntradayStress
                .Select(p =>
                {
                    var hr = DateTime.TryParse(p.Timestamp, out var dt) ? dt.Hour : 0;
                    return new IntradayStressBarPoint(hr, p.EffectiveScore, p.Level);
                }).ToList();
            var itStack = new StackPanel { Spacing = 10 };
            var itHdr = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            itHdr.Children.Add(new TextBlock { Text = "INTRADAY STRESS RHYTHM", FontSize = 12, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse("#4A9EFF")) });
            var avgTxt = new TextBlock { Text = $"Daily Avg: {st.DailyAverageScore}", FontSize = 11.5, FontWeight = FontWeight.SemiBold, Foreground = MutedBrush() };
            Grid.SetColumn(avgTxt, 1); itHdr.Children.Add(avgTxt);
            itStack.Children.Add(itHdr);
            var stressCanvas = new IntradayStressCanvas { Height = 108 };
            stressCanvas.Update(iPts);
            itStack.Children.Add(stressCanvas);
            ContentHost.Children.Add(Card(itStack, 18, "#4A9EFF"));
        }

        // 5. Interactive Guided Autonomic Breathwork Studio (Always available!)
        ContentHost.Children.Add(BuildBreathworkCard());

        // 6. Monkey's Golden Rules Wisdom Card
        var wStack = new StackPanel { Spacing = 10 };
        wStack.Children.Add(new TextBlock { Text = "Monkey's Golden Rules for Autonomic Health", FontSize = 13.5, FontWeight = FontWeight.Bold, Foreground = Brushes.White });
        wStack.Children.Add(CreateWisdomRow("Hydration Floor", "Mild dehydration raises heart rate by 5–8 bpm without movement. Keep your Bubbles intake steady.", "#4A9EFF"));
        wStack.Children.Add(CreateWisdomRow("Morning Retinal Photons", "10 minutes of sunlight within 1 hour of waking calibrates cortisol and prepares high nocturnal HRV.", "#FFA726"));
        wStack.Children.Add(CreateWisdomRow("5-Minute Nature Break", "Looking at long-horizon perspectives activates panoramic vision, suppressing sympathetic tone.", "#00FFB2"));
        ContentHost.Children.Add(Card(wStack, 18, "#00FFB2"));
    }

    private Border BuildBreathworkCard()
    {
        var proto = BreathingProtocols[_protocolIdx];
        var stack = new StackPanel { Spacing = 14 };

        var hdr = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8 };
        hdr.Children.Add(new TextBlock { Text = "GUIDED AUTONOMIC BREATHWORK", FontSize = 12, FontWeight = FontWeight.Bold, Foreground = CyanBrush(), VerticalAlignment = VerticalAlignment.Center });
        var protoBar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        for (int i = 0; i < BreathingProtocols.Length; i++)
        {
            var idx = i;
            var isSel = i == _protocolIdx;
            var pb = new Button
            {
                Content = BreathingProtocols[i].Title.Split(' ')[0],
                Padding = new Thickness(9, 4),
                FontSize = 11,
                FontWeight = FontWeight.Bold,
                CornerRadius = new CornerRadius(12),
                Background = isSel ? new SolidColorBrush(Color.Parse("#2B00E5FF")) : new SolidColorBrush(Color.Parse("#0FFFFFFF")),
                BorderBrush = isSel ? CyanBrush() : new SolidColorBrush(Color.Parse("#1FFFFFFF")),
                BorderThickness = new Thickness(1),
                Foreground = isSel ? CyanBrush() : Brushes.White,
                Cursor = new Cursor(StandardCursorType.Hand)
            };
            pb.Click += (_, _) => { _protocolIdx = idx; StopBreathing(); RenderActiveTab(); };
            protoBar.Children.Add(pb);
        }
        Grid.SetColumn(protoBar, 1); hdr.Children.Add(protoBar);
        stack.Children.Add(hdr);

        stack.Children.Add(new TextBlock { Text = proto.Description, FontSize = 12, Foreground = MutedBrush(), TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap });

        // Breath Animation Bubble
        var bubbleHost = new Grid { Height = 154, HorizontalAlignment = HorizontalAlignment.Center, Width = 180 };
        bubbleHost.Children.Add(new Ellipse { Width = 142, Height = 142, Stroke = new SolidColorBrush(Color.Parse("#3300E5FF")), StrokeThickness = 2, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
        _breathBubble = new Border
        {
            Width = 118, Height = 118, CornerRadius = new CornerRadius(59),
            Background = new RadialGradientBrush
            {
                GradientStops = [new GradientStop(Color.Parse("#7000E5FF"), 0), new GradientStop(Color.Parse("#264A9EFF"), 0.65), new GradientStop(Colors.Transparent, 1)]
            },
            RenderTransform = TransformOperations.Parse("scale(1)"),
            Transitions = [new TransformOperationsTransition { Property = Control.RenderTransformProperty, Duration = TimeSpan.FromSeconds(1.2), Easing = new SineEaseInOut() }],
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        bubbleHost.Children.Add(_breathBubble);

        var centerText = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Spacing = 2 };
        _breathPhaseLabel = new TextBlock { Text = _breathPhaseText, FontSize = 13, FontWeight = FontWeight.Bold, Foreground = Brushes.White, TextAlignment = TextAlignment.Center };
        _breathCountdownLabel = new TextBlock { Text = _breathingActive ? $"{_breathSecondsLeft}s" : "Tap to start", FontSize = _breathingActive ? 24 : 11, FontWeight = FontWeight.Bold, Foreground = CyanBrush(), TextAlignment = TextAlignment.Center };
        centerText.Children.Add(_breathPhaseLabel);
        centerText.Children.Add(_breathCountdownLabel);
        bubbleHost.Children.Add(centerText);
        bubbleHost.Cursor = new Cursor(StandardCursorType.Hand);
        bubbleHost.PointerPressed += (_, _) => { if (_breathingActive) StopBreathing(); else StartBreathing(); };
        stack.Children.Add(bubbleHost);

        _breathToggleBtn = new Button
        {
            Content = _breathingActive ? $"Pause Protocol ({_breathCyclesDone}/{proto.RecommendedCycles} cycles)" : $"Begin {proto.Title} ({proto.RecommendedCycles} cycles)",
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            Padding = new Thickness(16, 11),
            FontSize = 13, FontWeight = FontWeight.Bold, Foreground = Brushes.White,
            CornerRadius = new CornerRadius(20),
            Background = new LinearGradientBrush { StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative), GradientStops = [new GradientStop(Color.Parse("#B300E5FF"), 0), new GradientStop(Color.Parse("#B34A9EFF"), 1)] },
            BorderBrush = new SolidColorBrush(Color.Parse("#4DFFFFFF")),
            BorderThickness = new Thickness(1),
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        _breathToggleBtn.Click += (_, _) => { if (_breathingActive) StopBreathing(); else StartBreathing(); };
        stack.Children.Add(_breathToggleBtn);

        return Card(stack, 20, "#00E5FF");
    }

    private void StartBreathing()
    {
        _breathingActive = true;
        _breathStepIdx = 0;
        _breathCyclesDone = 0;
        ApplyBreathStep();

        _breathTimer?.Stop();
        _breathTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _breathTimer.Tick += (_, _) =>
        {
            if (!_breathingActive) { StopBreathing(); return; }
            var proto = BreathingProtocols[_protocolIdx];
            if (_breathSecondsLeft > 1)
            {
                _breathSecondsLeft--;
                if (_breathCountdownLabel != null) _breathCountdownLabel.Text = $"{_breathSecondsLeft}s";
                return;
            }
            _breathStepIdx++;
            if (_breathStepIdx % proto.Steps.Length == 0)
            {
                _breathCyclesDone++;
                if (_breathCyclesDone >= proto.RecommendedCycles)
                {
                    StopBreathing();
                    _breathPhaseText = "Zen Restored";
                    if (_breathPhaseLabel != null) _breathPhaseLabel.Text = _breathPhaseText;
                    return;
                }
            }
            ApplyBreathStep();
        };
        _breathTimer.Start();
    }

    private void ApplyBreathStep()
    {
        var proto = BreathingProtocols[_protocolIdx];
        var step = proto.Steps[_breathStepIdx % proto.Steps.Length];
        _breathPhaseText = step.Label;
        _breathSecondsLeft = step.Seconds;
        if (_breathPhaseLabel != null) _breathPhaseLabel.Text = step.Label;
        if (_breathCountdownLabel != null) { _breathCountdownLabel.Text = $"{step.Seconds}s"; _breathCountdownLabel.FontSize = 24; }
        if (_breathBubble != null)
        {
            _breathBubble.Transitions = [new TransformOperationsTransition
            {
                Property = Control.RenderTransformProperty,
                Duration = TimeSpan.FromSeconds(Math.Max(0.4, step.Seconds)),
                Easing = new SineEaseInOut()
            }];
            _breathBubble.RenderTransform = TransformOperations.Parse($"scale({step.Scale.ToString(System.Globalization.CultureInfo.InvariantCulture)})");
        }
        if (_breathToggleBtn != null) _breathToggleBtn.Content = $"Pause Protocol ({_breathCyclesDone}/{proto.RecommendedCycles} cycles)";
    }

    private void StopBreathing()
    {
        _breathingActive = false;
        _breathTimer?.Stop();
        _breathTimer = null;
        if (_breathBubble != null)
        {
            _breathBubble.Transitions = [new TransformOperationsTransition
            {
                Property = Control.RenderTransformProperty,
                Duration = TimeSpan.FromMilliseconds(450),
                Easing = new SineEaseInOut()
            }];
            _breathBubble.RenderTransform = TransformOperations.Parse("scale(1)");
        }
        if (_breathCountdownLabel != null) { _breathCountdownLabel.Text = "Tap to start"; _breathCountdownLabel.FontSize = 11; }
        var proto = BreathingProtocols[_protocolIdx];
        if (_breathToggleBtn != null) _breathToggleBtn.Content = $"Begin {proto.Title} ({proto.RecommendedCycles} cycles)";
    }

    // ── Tab 5: Vitals & Heart Rate Curve ───────────────────────────────────

    private void BuildVitalsTab()
    {
        var cardio = _summary?.Summary?.Cardiovascular;
        var heroBpm = cardio?.LatestBpm ?? cardio?.AverageHeartRateBpm ?? 0;
        var showingLatest = cardio?.LatestBpm != null;
        var rhr = cardio?.RestingHeartRateBpm ?? _summary?.Rhr;
        var avg = cardio?.AverageHeartRateBpm ?? (_hrPoints.Count > 0 ? _hrPoints.Average(p => p.Bpm) : 0);
        var minBpm = cardio?.MinHeartRateBpm ?? (_hrPoints.Count > 0 ? _hrPoints.Min(p => p.Bpm) : 0);
        var maxBpm = cardio?.MaxHeartRateBpm ?? (_hrPoints.Count > 0 ? _hrPoints.Max(p => p.Bpm) : 0);

        // 1. Hero HR Card
        var hrStack = new StackPanel { Spacing = 14 };
        var top = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var left = new StackPanel { Spacing = 4 };
        left.Children.Add(new TextBlock
        {
            Text = showingLatest && !string.IsNullOrWhiteSpace(cardio?.LatestBpmAt)
                ? $"LATEST HEART RATE • {ShortTime(cardio.LatestBpmAt)}"
                : (showingLatest ? "LATEST HEART RATE" : "HEART RATE TODAY"),
            FontSize = 11, FontWeight = FontWeight.Bold, Foreground = CyanBrush()
        });
        var bpmRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        bpmRow.Children.Add(new TextBlock { Text = heroBpm > 0 ? $"{heroBpm:0}" : "--", FontSize = 34, FontWeight = FontWeight.Bold, Foreground = Brushes.White });
        bpmRow.Children.Add(new TextBlock { Text = showingLatest ? "BPM" : "BPM AVG", FontSize = 13, FontWeight = FontWeight.SemiBold, Foreground = MutedBrush(), VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 6) });
        left.Children.Add(bpmRow);
        if (!string.IsNullOrWhiteSpace(cardio?.LatestSourceDevice))
            left.Children.Add(CreateDeviceBadge(cardio.LatestSourceDevice, compact: true));
        top.Children.Add(left);

        var right = new StackPanel { Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        if (avg > 0) right.Children.Add(CreateMiniMetric("Daily Avg", $"{avg:0} bpm", "#E6FFFFFF", rightAlign: true));
        right.Children.Add(CreateMiniMetric("Resting HR", rhr.HasValue ? $"{rhr:0} bpm" : "--", "#FF2D55", rightAlign: true));
        Grid.SetColumn(right, 1); top.Children.Add(right);
        hrStack.Children.Add(top);

        var hrCanvas = new IntradayHrCanvas { Height = 170 };
        var hrTimestamped = new List<(double DayFrac, double Bpm)>();
        foreach (var pt in _hrPoints)
        {
            if (pt.Bpm <= 0) continue;
            if (DateTimeOffset.TryParse(pt.Timestamp, out var dto))
            {
                var local = dto.ToLocalTime();
                var frac = (local.Hour * 3600 + local.Minute * 60 + local.Second) / 86400.0;
                hrTimestamped.Add((frac, pt.Bpm));
            }
        }
        if (hrTimestamped.Count >= 2)
            hrCanvas.Update(hrTimestamped, rhr, _skin);
        else
            hrCanvas.Update(_hrPoints.Select(p => p.Bpm).Where(b => b > 0).ToList(), rhr, _skin);
        hrStack.Children.Add(hrCanvas);

        var rangeRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*") };
        rangeRow.Children.Add(new TextBlock { Text = minBpm > 0 ? $"Min: {minBpm:0} bpm" : "Min: --", FontSize = 11, FontWeight = FontWeight.SemiBold, Foreground = CyanBrush() });
        var mx = new TextBlock { Text = maxBpm > 0 ? $"Max: {maxBpm:0} bpm" : "Max: --", FontSize = 11, FontWeight = FontWeight.SemiBold, Foreground = new SolidColorBrush(Color.Parse("#FF5252")), HorizontalAlignment = HorizontalAlignment.Right };
        Grid.SetColumn(mx, 1); rangeRow.Children.Add(mx);
        hrStack.Children.Add(rangeRow);
        ContentHost.Children.Add(Card(hrStack, 18, "#00E5FF"));

        // 2. Heart Rate Zones Card
        var z = cardio?.HeartRateZones;
        var slices = new List<HrZoneSlice>
        {
            new("Resting", "< 100 bpm", z != null ? Math.Max(z.Resting, z.RestingMinutes) : 0, new SKColor(0x00, 0xE5, 0xFF)),
            new("Fat Burn", "100–129 bpm", z != null ? Math.Max(z.FatBurn, z.FatBurnMinutes) : 0, new SKColor(0x00, 0xE6, 0x76)),
            new("Cardio", "130–159 bpm", z != null ? Math.Max(z.Cardio, z.CardioMinutes) : 0, new SKColor(0xFF, 0xA7, 0x26)),
            new("Peak", "160+ bpm", z != null ? Math.Max(z.Peak, z.PeakMinutes) : 0, new SKColor(0xFF, 0x52, 0x52))
        };
        var zTotal = Math.Max(1, slices.Sum(s => s.Value));
        var zStack = new StackPanel { Spacing = 10 };
        zStack.Children.Add(new TextBlock { Text = "HEART RATE ZONES", FontSize = 11, FontWeight = FontWeight.Bold, Foreground = CyanBrush() });
        var zBar = new HrZonesBarCanvas { Height = 12 };
        zBar.Update(slices);
        zStack.Children.Add(zBar);
        foreach (var sl in slices.AsEnumerable().Reverse())
        {
            var pct = slices.Sum(x => x.Value) > 0 ? (int)Math.Round(sl.Value * 100.0 / zTotal) : 0;
            var hex = $"#{sl.Color.Red:X2}{sl.Color.Green:X2}{sl.Color.Blue:X2}";
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 10 };
            row.Children.Add(new Ellipse { Width = 8, Height = 8, Fill = new SolidColorBrush(Color.Parse(hex)), VerticalAlignment = VerticalAlignment.Center });
            var zInfo = new StackPanel();
            zInfo.Children.Add(new TextBlock { Text = sl.Name, FontSize = 12.5, FontWeight = FontWeight.Bold, Foreground = Brushes.White });
            zInfo.Children.Add(new TextBlock { Text = sl.Range, FontSize = 10, Foreground = MutedBrush() });
            Grid.SetColumn(zInfo, 1); row.Children.Add(zInfo);
            var zp = new TextBlock { Text = $"{pct}%", FontSize = 13, FontWeight = FontWeight.Bold, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(zp, 2); row.Children.Add(zp);
            zStack.Children.Add(row);
        }
        ContentHost.Children.Add(Card(zStack, 16, "#4A9EFF"));

        // 3. Full Vitals Grid
        ContentHost.Children.Add(new TextBlock { Text = "ALL SENSOR VITALS", FontSize = 11, FontWeight = FontWeight.Bold, Foreground = CyanBrush(), Margin = new Thickness(4, 4, 0, -4) });
        ContentHost.Children.Add(BuildVitalsGrid());
    }

    // ── Tab 6: 7-Day Trends ────────────────────────────────────────────────

    private void BuildTrendsTab()
    {
        var specs = new (string Title, string Kind, Func<HealthDailySummaryRecord, double> Selector, Func<double, string> Fmt, bool Cumulative)[]
        {
            ("Readiness", "readiness", r => r.Summary?.Readiness?.Score ?? r.SleepScore ?? 0, v => v > 0 ? $"{v:0}" : "--", false),
            ("Steps", "default", r => r.Steps ?? 0, v => v > 0 ? $"{v:N0}" : "--", true),
            ("Sleep Duration", "default", r => (r.SleepAsleepS ?? 0) / 60.0, v => v > 0 ? FormatHm((int)(v * 60)) : "--", true),
            ("Resting Heart Rate", "fluctuating", r => r.Rhr ?? 0, v => v > 0 ? $"{v:0} bpm" : "--", false),
            ("Stress Score", "stress", r => r.StressAvg ?? 0, v => v > 0 ? $"{v:0}" : "--", false),
            ("Active Energy", "default", r => r.ActiveKcal ?? 0, v => v > 0 ? $"{v:0} kcal" : "--", true),
            ("HRV (RMSSD/SDNN)", "fluctuating", r => r.HrvRmssd ?? r.HrvSdnn ?? 0, v => v > 0 ? $"{v:0} ms" : "--", false),
            ("Weight", "fluctuating", r => r.Weight ?? 0, v => v > 0 ? $"{v:0.0} kg" : "--", false)
        };

        foreach (var sp in specs)
        {
            var bars = _weeklyRows.Select(r =>
            {
                var v = sp.Selector(r);
                var dayLbl = DateTime.TryParse(r.LocalDate, out var dt) ? dt.ToString("ddd") : r.LocalDate;
                var isComplete = r.LocalDate != DateTime.Today.ToString("yyyy-MM-dd");
                return new TrendBarPoint(dayLbl, v, v > 0 ? sp.Fmt(v) : "-", isComplete);
            }).ToList();

            var nonZero = bars.Where(b => b.Value > 0).Select(b => b.Value).ToList();
            var avg = nonZero.Count > 0 ? nonZero.Average() : 0;
            var high = nonZero.Count > 0 ? nonZero.Max() : 0;
            var low = nonZero.Count > 0 ? nonZero.Min() : 0;
            var last = bars.LastOrDefault()?.Value ?? 0;
            var lastOrSum = sp.Cumulative ? nonZero.Sum() : last;

            var cardStack = new StackPanel { Spacing = 12 };
            cardStack.Children.Add(new TextBlock { Text = "7-DAY EVOLUTION", FontSize = 10, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse(sp.Kind == "stress" ? "#00FFB2" : "#00E5FF")) });
            cardStack.Children.Add(new TextBlock { Text = sp.Title, FontSize = 18, FontWeight = FontWeight.Bold, Foreground = Brushes.White, Margin = new Thickness(0, -10, 0, 0) });

            var chart = new WeeklyTrendsCanvas { Height = 152 };
            chart.Update(bars, _skin, sp.Kind);
            cardStack.Children.Add(chart);

            cardStack.Children.Add(new Border { Height = 1, Background = new SolidColorBrush(Color.Parse("#14FFFFFF")) });
            var stats = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*,*,*") };
            stats.Children.Add(CreateStatCell("AVERAGE", sp.Fmt(avg)));
            var s1 = CreateStatCell("HIGH", sp.Fmt(high)); Grid.SetColumn(s1, 1); stats.Children.Add(s1);
            var s2 = CreateStatCell("LOW", sp.Fmt(low)); Grid.SetColumn(s2, 2); stats.Children.Add(s2);
            var s3 = CreateStatCell(sp.Cumulative ? "TOTAL" : "LATEST", sp.Fmt(lastOrSum)); Grid.SetColumn(s3, 3); stats.Children.Add(s3);
            cardStack.Children.Add(stats);

            ContentHost.Children.Add(Card(cardStack, 18, sp.Kind == "stress" ? "#00FFB2" : "#00E5FF"));
        }
    }

    // ── Shared Vitals Grid & UI Builders ───────────────────────────────────

    private Grid BuildVitalsGrid()
    {
        var vitals = _summary?.Summary?.Vitals;
        var cardio = _summary?.Summary?.Cardiovascular;
        CanonicalVitalSummaryItem? Find(params string[] keys)
        {
            if (vitals == null) return null;
            foreach (var k in keys)
                if (vitals.TryGetValue(k, out var item)) return item;
            return null;
        }

        var bpSys = Find("blood_pressure_systolic", "bp_systolic");
        var bpDia = Find("blood_pressure_diastolic", "bp_diastolic");
        var bpText = bpSys != null
            ? (bpDia != null ? $"{bpSys.Value:0}/{bpDia.Value:0}" : $"{bpSys.Value:0}")
            : "--";

        var tiles = new (string Name, string Val, string Unit, string Tint, string? Source)[]
        {
            ("Heart Rate", (cardio?.LatestBpm ?? cardio?.AverageHeartRateBpm) is double hr && hr > 0 ? $"{hr:0}" : "--", "bpm", "#FF2D55", cardio?.LatestSourceDevice),
            ("Resting HR", _summary?.Rhr is double rhr ? $"{rhr:0}" : "--", "bpm", "#FF2D55", Find("resting_heart_rate", "rhr")?.SourceDevice),
            ("HRV", (_summary?.HrvRmssd ?? _summary?.HrvSdnn) is double hrv ? $"{hrv:0}" : "--", "ms", "#00E5FF", Find("hrv_rmssd", "hrv_sdnn", "hrv")?.SourceDevice),
            ("Blood Oxygen", _summary?.Spo2 is double sp ? $"{sp:0}" : "--", "%", "#4A9EFF", Find("oxygen_saturation", "spo2")?.SourceDevice),
            ("Respiratory Rate", Find("respiratory_rate") is { } rr ? $"{rr.Value:0.0}" : "--", "br/min", "#00E5FF", Find("respiratory_rate")?.SourceDevice),
            ("Blood Pressure", bpText, "mmHg", "#FF6666", bpSys?.SourceDevice),
            ("Stress", _summary?.StressAvg is int sv && sv > 0 ? $"{sv}" : "--", "/100", "#FFB333", _summary?.Summary?.Stress?.SourceDevice),
            ("Weight", _summary?.Weight is double wt ? $"{wt:0.0}" : "--", "kg", "#AF52DE", Find("weight")?.SourceDevice)
        };

        if (!string.IsNullOrWhiteSpace(_selectedDeviceFilter))
            tiles = tiles.Where(t => !string.IsNullOrWhiteSpace(t.Source) && t.Source.Contains(_selectedDeviceFilter, StringComparison.OrdinalIgnoreCase)).ToArray();

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), ColumnSpacing = 12, RowSpacing = 12 };
        int rows = (int)Math.Ceiling(tiles.Length / 2.0);
        for (int r = 0; r < rows; r++) grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

        for (int i = 0; i < tiles.Length; i++)
        {
            var t = tiles[i];
            var stack = new StackPanel { Spacing = 8 };
            var hdr = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 10 };
            hdr.Children.Add(new Border
            {
                Width = 30, Height = 30, CornerRadius = new CornerRadius(15),
                Background = new SolidColorBrush(Color.Parse(t.Tint)) { Opacity = 0.16 },
                Child = VectorIcons.CreateStrokeIcon(VectorIcons.Heart, 14, new SolidColorBrush(Color.Parse(t.Tint)), 1.9)
            });
            var meta = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 2 };
            meta.Children.Add(new TextBlock { Text = _skin.IsLcars() ? t.Name.ToUpperInvariant() : t.Name, FontSize = 12, FontWeight = FontWeight.Bold, Foreground = Brushes.White });
            if (!string.IsNullOrWhiteSpace(t.Source)) meta.Children.Add(CreateDeviceBadge(t.Source, compact: true));
            Grid.SetColumn(meta, 1); hdr.Children.Add(meta);
            stack.Children.Add(hdr);

            var valRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5 };
            valRow.Children.Add(new TextBlock { Text = t.Val, FontSize = 23, FontWeight = FontWeight.Bold, Foreground = Brushes.White });
            valRow.Children.Add(new TextBlock { Text = t.Unit, FontSize = 12, FontWeight = FontWeight.SemiBold, Foreground = MutedBrush(), VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 3) });
            stack.Children.Add(valRow);

            var card = Card(stack, 14, t.Tint);
            Grid.SetRow(card, i / 2);
            Grid.SetColumn(card, i % 2);
            grid.Children.Add(card);
        }
        return grid;
    }

    private Border Card(Control content, double padding, string lcarsAccentHex)
    {
        var border = new Border { Padding = new Thickness(padding), Child = content };
        LiquidGlassCardStyle.ApplyTo(border, _skin, 20, keepPadding: true);
        if (_skin.IsLcars())
            border.BorderBrush = new SolidColorBrush(Color.Parse(lcarsAccentHex));
        return border;
    }

    private static Control CreateDeviceBadge(string deviceName, bool compact)
    {
        var src = DeviceSource.From(deviceName);
        if (src.IsVirtualEngine) return new Border { IsVisible = false };
        var hex = DeviceColorPalette.GetColor(deviceName);
        var col = Color.Parse(hex);
        var sp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        sp.Children.Add(new Ellipse { Width = compact ? 6 : 7, Height = compact ? 6 : 7, Fill = new SolidColorBrush(col), VerticalAlignment = VerticalAlignment.Center });
        sp.Children.Add(new TextBlock { Text = src.DisplayName, FontSize = compact ? 9.5 : 10.5, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(col) });
        return new Border
        {
            CornerRadius = new CornerRadius(10),
            Background = new SolidColorBrush(col) { Opacity = 0.14 },
            BorderBrush = new SolidColorBrush(col) { Opacity = 0.38 },
            BorderThickness = new Thickness(0.8),
            Padding = new Thickness(compact ? 6 : 8, compact ? 2 : 3),
            HorizontalAlignment = HorizontalAlignment.Left,
            Child = sp
        };
    }

    private static Border CreatePillBadge(string text, string colorHex)
    {
        var col = Color.Parse(colorHex);
        return new Border
        {
            CornerRadius = new CornerRadius(12),
            Background = new SolidColorBrush(col) { Opacity = 0.16 },
            BorderBrush = new SolidColorBrush(col) { Opacity = 0.4 },
            BorderThickness = new Thickness(1),
            Padding = new Thickness(9, 3),
            HorizontalAlignment = HorizontalAlignment.Left,
            Child = new TextBlock { Text = text, FontSize = 10, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(col) }
        };
    }

    private static Border CreateProgressBar(double frac, string colorHex, double height)
    {
        var clamped = Math.Clamp(frac, 0, 1);
        return new Border
        {
            Height = height,
            CornerRadius = new CornerRadius(height / 2),
            Background = new SolidColorBrush(Color.Parse("#14FFFFFF")),
            Child = clamped > 0.01
                ? new Grid
                {
                    ColumnDefinitions = new ColumnDefinitions($"{clamped:0.###}*,{Math.Max(0.001, 1 - clamped):0.###}*"),
                    Children = { new Border { CornerRadius = new CornerRadius(height / 2), Background = new SolidColorBrush(Color.Parse(colorHex)) } }
                }
                : null
        };
    }

    private static StackPanel CreateMiniMetric(string label, string value, string valueHex, bool rightAlign = false) => new()
    {
        Spacing = 1,
        HorizontalAlignment = rightAlign ? HorizontalAlignment.Right : HorizontalAlignment.Left,
        Children =
        {
            new TextBlock { Text = label, FontSize = 10.5, Foreground = MutedBrush(), HorizontalAlignment = rightAlign ? HorizontalAlignment.Right : HorizontalAlignment.Left },
            new TextBlock { Text = value, FontSize = 14.5, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse(valueHex)), HorizontalAlignment = rightAlign ? HorizontalAlignment.Right : HorizontalAlignment.Left }
        }
    };

    private static StackPanel CreateLegendDot(string label, string colorHex, string value, int pct) => new()
    {
        Orientation = Orientation.Horizontal, Spacing = 6,
        Children =
        {
            new Ellipse { Width = 8, Height = 8, Fill = new SolidColorBrush(Color.Parse(colorHex)), VerticalAlignment = VerticalAlignment.Center },
            new StackPanel { Children = { new TextBlock { Text = $"{label} {pct}%", FontSize = 10.5, FontWeight = FontWeight.Bold, Foreground = Brushes.White }, new TextBlock { Text = value, FontSize = 9.5, Foreground = MutedBrush() } } }
        }
    };

    private Border CreateArchTile(string title, string value, string subtitle, string tintHex) => Card(new StackPanel
    {
        Spacing = 5,
        Children =
        {
            new TextBlock { Text = title, FontSize = 11.5, FontWeight = FontWeight.SemiBold, Foreground = MutedBrush() },
            new TextBlock { Text = value, FontSize = 20, FontWeight = FontWeight.Bold, Foreground = Brushes.White },
            new TextBlock { Text = subtitle, FontSize = 11, FontWeight = FontWeight.SemiBold, Foreground = new SolidColorBrush(Color.Parse(tintHex)) }
        }
    }, 14, tintHex);

    private static StackPanel CreateStatCell(string label, string value) => new()
    {
        Spacing = 2, HorizontalAlignment = HorizontalAlignment.Center,
        Children =
        {
            new TextBlock { Text = label, FontSize = 10, FontWeight = FontWeight.Bold, Foreground = MutedBrush(), HorizontalAlignment = HorizontalAlignment.Center },
            new TextBlock { Text = value, FontSize = 14, FontWeight = FontWeight.Bold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center }
        }
    };

    private static Grid CreateWisdomRow(string title, string desc, string colorHex)
    {
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 10 };
        g.Children.Add(new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(4), Background = new SolidColorBrush(Color.Parse(colorHex)), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 6, 0, 0) });
        var sp = new StackPanel { Spacing = 2 };
        sp.Children.Add(new TextBlock { Text = title, FontSize = 12.5, FontWeight = FontWeight.Bold, Foreground = Brushes.White });
        sp.Children.Add(new TextBlock { Text = desc, FontSize = 11.5, Foreground = MutedBrush(), TextWrapping = TextWrapping.Wrap });
        Grid.SetColumn(sp, 1); g.Children.Add(sp);
        return g;
    }

    private static Button CreateSegmentChip(string title, string subtitle, bool selected, Action onClick)
    {
        var b = new Button
        {
            Content = $"{title} • {subtitle}",
            Padding = new Thickness(12, 6),
            CornerRadius = new CornerRadius(14),
            FontSize = 11.5, FontWeight = FontWeight.Bold,
            Background = selected ? new SolidColorBrush(Color.Parse("#2B00E5FF")) : new SolidColorBrush(Color.Parse("#10FFFFFF")),
            BorderBrush = selected ? new SolidColorBrush(Color.Parse("#00E5FF")) : new SolidColorBrush(Color.Parse("#1FFFFFFF")),
            BorderThickness = new Thickness(1),
            Foreground = selected ? new SolidColorBrush(Color.Parse("#00E5FF")) : Brushes.White,
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        b.Click += (_, _) => onClick();
        return b;
    }

    // ── Device Filter Menu ─────────────────────────────────────────────────

    private void UpdateDeviceButtonTint()
    {
        IBrush tint = !string.IsNullOrWhiteSpace(_selectedDeviceFilter)
            ? new SolidColorBrush(Color.Parse(DeviceColorPalette.GetColor(_selectedDeviceFilter)))
            : CyanBrush();
        DeviceFilterBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Watch, 15, tint, 1.9);
    }

    private void OnToggleDeviceMenuClick(object? sender, RoutedEventArgs e)
    {
        if (DeviceMenuScrim.IsVisible) { DeviceMenuScrim.IsVisible = false; return; }
        DeviceMenuList.Children.Clear();

        void AddRow(string label, string? filterVal, string colorHex)
        {
            var isSel = string.Equals(_selectedDeviceFilter, filterVal, StringComparison.OrdinalIgnoreCase);
            var btn = new Button
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Background = isSel ? new SolidColorBrush(Color.Parse("#1FFFFFFF")) : Brushes.Transparent,
                BorderThickness = new Thickness(0),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(10, 8),
                Cursor = new Cursor(StandardCursorType.Hand),
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = 10,
                    Children =
                    {
                        new Ellipse { Width = 8, Height = 8, Fill = new SolidColorBrush(Color.Parse(colorHex)), VerticalAlignment = VerticalAlignment.Center },
                        new TextBlock { Text = label, FontSize = 12.5, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse(colorHex)) }
                    }
                }
            };
            btn.Click += (_, _) =>
            {
                _selectedDeviceFilter = filterVal;
                DeviceMenuScrim.IsVisible = false;
                UpdateDeviceButtonTint();
                RenderActiveTab();
            };
            DeviceMenuList.Children.Add(btn);
        }

        AddRow("All Devices", null, "#00E5FF");
        foreach (var src in _availableSources)
            AddRow(DeviceSource.From(src).DisplayName, src, DeviceColorPalette.GetColor(src));
        DeviceMenuScrim.IsVisible = true;
    }

    private void OnDeviceMenuScrimPressed(object? sender, PointerPressedEventArgs e)
    {
        if (ReferenceEquals(e.Source, DeviceMenuScrim))
            DeviceMenuScrim.IsVisible = false;
    }

    // ── Helpers & Navigation ───────────────────────────────────────────────

    private void SwitchSubTab(HealthSubTab tab)
    {
        _activeTab = tab;
        RebuildSubTabs();
        RenderActiveTab();
        MainScroll.Offset = Vector.Zero;
    }

    private static List<HypnogramSegment> BuildHypnogramSegments(CanonicalSleepSession session)
    {
        var tStart = ParseDt(session.StartTime) ?? ParseDt(session.Stages.First().StartTime);
        var tEnd = ParseDt(session.EndTime) ?? ParseDt(session.Stages.Last().EndTime);
        if (!tStart.HasValue || !tEnd.HasValue || tEnd.Value <= tStart.Value) return [];
        var totalSec = (tEnd.Value - tStart.Value).TotalSeconds;
        return session.Stages.Select(st =>
        {
            var s = ParseDt(st.StartTime) ?? tStart.Value;
            var e = ParseDt(st.EndTime) ?? s.AddSeconds(Math.Max(60, st.DurationSeconds));
            var mins = Math.Max(1, (int)Math.Round((e - s).TotalMinutes));
            return new HypnogramSegment(st.Stage, (s - tStart.Value).TotalSeconds / totalSec, (e - tStart.Value).TotalSeconds / totalSec, s.ToString("HH:mm"), e.ToString("HH:mm"), mins);
        }).ToList();
    }

    private static DateTime? ParseDt(string? raw) =>
        !string.IsNullOrWhiteSpace(raw) && DateTime.TryParse(raw, out var dt)
            ? (dt.Kind == DateTimeKind.Utc ? dt.ToLocalTime() : dt)
            : null;

    private static string ShortTime(string? raw) => ParseDt(raw)?.ToString("HH:mm") ?? "--:--";
    private static string FormatHm(int seconds) { var m = Math.Max(0, seconds / 60); return m >= 60 ? $"{m / 60}h {m % 60}m" : $"{m}m"; }
    private static string RateSleep(int score) => score >= 85 ? "Optimal" : score >= 75 ? "Good" : score >= 60 ? "Fair" : "Poor";
    private static string RatingColor(string r) => r.ToLowerInvariant() is "high" or "continuous" ? "#00E5FF" : r.ToLowerInvariant() == "adequate" ? "#00E676" : "#FFB300";
    private static string StressColorHex(int s) => s >= 75 ? "#FF5252" : s >= 50 ? "#FFA726" : s >= 25 ? "#00FFB2" : "#00E5FF";
    private static string StressLevelName(int s) => s >= 75 ? "High" : s >= 50 ? "Elevated" : s >= 25 ? "Balanced" : "Calm";
    private static string ResolveMonkeyMood(string? raw, int score) => !string.IsNullOrWhiteSpace(raw) ? raw.ToLowerInvariant() : score >= 75 ? "overheated" : score >= 50 ? "busy" : score >= 25 ? "curious" : "zen";
    private static string DefaultMoodAdvice(string mood) => mood switch
    {
        "overheated" => "Autonomic load is elevated. Two physiological sighs and a glass of water will drop sympathetic tone fast.",
        "busy" => "Focused arousal detected. Protect recovery with micro-breaks and steady hydration.",
        "curious" => "Balanced autonomic state — prime window for deep creative or analytical work.",
        _ => "Restorative parasympathetic dominance. Your nervous system is calm and primed."
    };
    private static string Cap(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s[1..];
    private static SolidColorBrush CyanBrush() => new(Color.Parse("#00E5FF"));
    private static SolidColorBrush MutedBrush() => new(Color.Parse("#9FB3C8"));

    private void OnBackClick(object? sender, RoutedEventArgs e) => NavigateBackRequested?.Invoke();
    private async void OnPrevDayClick(object? sender, RoutedEventArgs e) { _selectedDate = _selectedDate.AddDays(-1); await LoadDateAsync(); }
    private async void OnNextDayClick(object? sender, RoutedEventArgs e) { if (_selectedDate.Date < DateTime.Today) { _selectedDate = _selectedDate.AddDays(1); await LoadDateAsync(); } }
    private async void OnTodayClick(object? sender, RoutedEventArgs e) { _selectedDate = DateTime.Today; await LoadDateAsync(); }
    private async void OnRefreshClick(object? sender, RoutedEventArgs e) => await LoadDateAsync(forceRefresh: true);
}
