using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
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

public partial class HabitsView : UserControl
{
    private sealed record WaterPresetDef(string Id, string Label, double AmountMl, string Hex, string IconPath);
    private sealed record SmokePresetDef(string Id, string Label, string Hex, string IconPath);

    private static readonly WaterPresetDef[] WaterPresets =
    [
        new("Small Water", "Small", 150, "#38BDF8", VectorIcons.Drop),
        new("Large Water", "Large", 300, "#00E5FF", VectorIcons.Drop),
        new("Glass", "Glass", 250, "#10B981", VectorIcons.Drop),
        new("Bottle", "Bottle", 500, "#06B6D4", VectorIcons.Drop),
        new("Coffee", "Coffee", 100, "#F59E0B", VectorIcons.Coffee),
        new("Tea", "Tea", 250, "#84CC16", VectorIcons.Coffee)
    ];

    private static readonly SmokePresetDef[] SmokePresets =
    [
        new("Cigarette", "Cigarette", "#EF4444", VectorIcons.Flame),
        new("Heated Tobacco", "Heated", "#3B82F6", VectorIcons.Bolt),
        new("Rolled", "Rolled", "#F97316", VectorIcons.Flame),
        new("Cigarillo", "Cigarillo", "#A855F7", VectorIcons.Flame)
    ];

    private readonly IHabitsService _habits;
    private string _activeHabit = "water";
    private DateTime _selectedDate = DateTime.Today;
    private int _multiplier = 1;
    private bool _logsExpanded;
    private bool _loaded;
    private AppUiSkin _skin = AppUiSkin.LiquidGlass;

    private readonly DispatcherTimer _cravingTimer;
    private readonly DispatcherTimer _delayCountdownTimer;
    private int _delaySecondsLeft = 300;
    private List<HabitLog> _todayLogsCache = [];
    private double _waterGoalMl = 2000;
    private int _smokesBaseline = 10;

    public event Action? NavigateBackRequested;

    public HabitsView()
    {
        InitializeComponent();
        _habits = App.Services.GetRequiredService<IHabitsService>();
        _habits.OnHabitsUpdated += () => Dispatcher.UIThread.Post(() =>
        {
            if (IsVisible) _ = RefreshAsync();
        });

        _cravingTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
        _cravingTimer.Tick += (_, _) => UpdateSmokesBadge();

        _delayCountdownTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _delayCountdownTimer.Tick += (_, _) =>
        {
            if (_delaySecondsLeft > 0)
            {
                _delaySecondsLeft--;
                DelayTimerText.Text = $"{_delaySecondsLeft / 60:00}:{_delaySecondsLeft % 60:00}";
            }
            else
            {
                _delayCountdownTimer.Stop();
                DelayToggleBtn.Content = "Start 5-Min Delay";
            }
        };

        MountStaticIcons();
        BuildGuidanceContent();
        UpdateSwitcherVisuals();
        UpdateMultiplierVisuals();
        RebuildPresetGrids();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsVisibleProperty)
        {
            if (IsVisible && _activeHabit == "smokes" && _selectedDate.Date == DateTime.Today)
                _cravingTimer.Start();
            else
                _cravingTimer.Stop();
        }
    }

    private void MountStaticIcons()
    {
        BackBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.ChevronRight, 15, Brushes.White);
        if (BackBtn.Content is Avalonia.Controls.Shapes.Path bp)
            bp.RenderTransform = new RotateTransform(180);

        CalIconHost.Child = VectorIcons.CreateStrokeIcon(VectorIcons.Calendar, 13, new SolidColorBrush(Color.Parse("#00E5FF")));
        GuidanceBtn.Content = VectorIcons.CreateFillIcon(VectorIcons.Sparkles, 15, new SolidColorBrush(Color.Parse("#00E5FF")));
        SwitchWaterIcon.Child = VectorIcons.CreateFillIcon(VectorIcons.Drop, 13, Brushes.White);
        SwitchSmokesIcon.Child = VectorIcons.CreateFillIcon(VectorIcons.Flame, 13, Brushes.White);
        EmergencyIconHost.Child = VectorIcons.CreateFillIcon(VectorIcons.Bolt, 18, new SolidColorBrush(Color.Parse("#00FFB2")));
    }

    public async Task EnsureLoadedAsync()
    {
        if (!_loaded)
        {
            _loaded = true;
            await _habits.InitializeAsync(forceRecreateRealtime: false);
        }
        await RefreshAsync();
    }

    public void ApplySkin(AppUiSkin skin)
    {
        _skin = skin;
        var cards = new[] { CustomWaterCard, LogsCard, TrendCard, FinancialCard, HeatmapCard, BreakdownCard };
        foreach (var c in cards)
            LiquidGlassCardStyle.ApplyTo(c, skin, 18);

        UpdateSwitcherVisuals();
        UpdateMultiplierVisuals();
        RebuildPresetGrids();
    }

    public async Task RefreshAsync()
    {
        try
        {
            var isToday = _selectedDate.Date == DateTime.Today;
            DateTitleText.Text = isToday ? "Today" : (_selectedDate.Date == DateTime.Today.AddDays(-1) ? "Yesterday" : _selectedDate.ToString("ddd, MMM d"));
            TodayJumpBtn.IsVisible = !isToday;
            NextDayBtn.IsEnabled = !isToday;
            NextDayBtn.Opacity = isToday ? 0.3 : 1.0;

            LogsTitleText.Text = isToday ? "TODAY'S LOGS" : (_selectedDate.Date == DateTime.Today.AddDays(-1) ? "YESTERDAY'S LOGS" : $"{_selectedDate:d MMM} LOGS".ToUpperInvariant());

            // Fetch goals
            var wg = await _habits.GetGoalAsync("water");
            _waterGoalMl = wg.TargetValue > 0
                ? (string.Equals(wg.Unit, "L", StringComparison.OrdinalIgnoreCase) ? wg.TargetValue * 1000.0 : wg.TargetValue)
                : LinuxSettingsService.Load().HabitsWaterTargetLiters * 1000.0;

            var sg = await _habits.GetGoalAsync("smokes");
            _smokesBaseline = sg.TargetValue > 0
                ? Math.Max(1, (int)Math.Round(sg.TargetValue))
                : Math.Max(1, (int)Math.Round(LinuxSettingsService.Load().HabitsSmokesBaseline));

            // Fetch logs for selected date
            var logs = await _habits.GetLogsAsync(_activeHabit, _selectedDate);
            _todayLogsCache = logs.OrderByDescending(l => l.LoggedAt).ToList();

            var isWater = _activeHabit == "water";
            WaterWaveGauge.IsVisible = isWater;
            SmokesLungsGauge.IsVisible = !isWater;
            WaterPresetsGrid.IsVisible = isWater;
            SmokesPresetsPanel.IsVisible = !isWater;
            CustomToggleBtn.IsVisible = isWater;
            if (!isWater) CustomWaterCard.IsVisible = false;
            FinancialCard.IsVisible = !isWater;
            QuickHeaderLabel.Text = isWater ? "QUICK INTAKE" : "QUICK LOG";
            TrendSubtitleText.Text = isWater ? "Hydration Volume" : "Tobacco Reduction";
            TrendGoalText.Text = isWater ? $"Goal: {_waterGoalMl:0} ml" : $"Limit: {_smokesBaseline}";
            HeatmapSubtitleText.Text = isWater ? "Hydration Consistency (16 Weeks)" : "Tobacco Discipline (16 Weeks)";

            if (isWater)
            {
                _cravingTimer.Stop();
                var totalMl = logs.Sum(l => string.Equals(l.Unit, "L", StringComparison.OrdinalIgnoreCase) ? l.Value * 1000.0 : l.Value);
                var strata = BuildWaterStrata(logs);
                WaterWaveGauge.GoalMl = _waterGoalMl;
                WaterWaveGauge.Strata = strata;
                WaterWaveGauge.CurrentMl = totalMl;
                RenderBeverageBreakdown(strata, totalMl);
            }
            else
            {
                BreakdownCard.IsVisible = false;
                var smokeStrata = BuildSmokeStrata(logs);
                SmokesLungsGauge.BaselineCount = _smokesBaseline;
                SmokesLungsGauge.SmokeBreakdown = smokeStrata;
                SmokesLungsGauge.CountToday = (int)Math.Round(logs.Sum(l => Math.Max(1.0, l.Value)));
                UpdateSmokesBadge();
                if (IsVisible && isToday) _cravingTimer.Start();
                else _cravingTimer.Stop();

                await RefreshFinancialMetricsAsync();
            }

            RenderLogsTimeline();
            await RefreshAnalyticsAsync();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[HabitsView] Refresh warning: {ex.Message}");
        }
    }

    private void UpdateSmokesBadge()
    {
        var count = (int)Math.Round(_todayLogsCache.Sum(l => Math.Max(1.0, l.Value)));
        var baseline = Math.Max(1, _smokesBaseline);
        var ratio = count / (double)baseline;

        if (_selectedDate.Date != DateTime.Today)
        {
            if (count == 0) { SmokesLungsGauge.BadgeText = "Smoke-Free Day"; SmokesLungsGauge.BadgeColor = Color.Parse("#00FFB2"); }
            else if (ratio <= 0.6) { SmokesLungsGauge.BadgeText = "Well Under Limit"; SmokesLungsGauge.BadgeColor = Color.Parse("#00E5FF"); }
            else if (ratio <= 1.0) { SmokesLungsGauge.BadgeText = "Near Daily Limit"; SmokesLungsGauge.BadgeColor = Color.Parse("#FFB800"); }
            else { SmokesLungsGauge.BadgeText = "Over Daily Limit"; SmokesLungsGauge.BadgeColor = Color.Parse("#FF3B30"); }
            return;
        }

        // Strict AGENTS.md habit parity: strictly today's logs only!
        var latest = _todayLogsCache.OrderByDescending(l => l.LoggedAt).FirstOrDefault();
        if (latest == null)
        {
            SmokesLungsGauge.BadgeText = "Smoke-Free Today! 🌟";
            SmokesLungsGauge.BadgeColor = Color.Parse("#00FFB2");
            return;
        }

        var metaType = ExtractMetaValue(latest.Metadata, "type")?.ToLowerInvariant() ?? "";
        var durSec = metaType.Contains("cigarillo") ? 720 : (metaType.Contains("heat") ? 300 : 360);
        var elapsed = (DateTime.UtcNow - latest.LoggedAt.ToUniversalTime()).TotalSeconds;

        if (elapsed < durSec)
        {
            var leftMin = Math.Max(1, (int)Math.Ceiling((durSec - elapsed) / 60.0));
            SmokesLungsGauge.BadgeText = elapsed > durSec - 45 ? "Finishing smoke..." : $"Smoking now (~{leftMin}m left)";
            SmokesLungsGauge.BadgeColor = Color.Parse("#F59E0B");
        }
        else
        {
            var clean = elapsed - durSec;
            if (clean < 60) SmokesLungsGauge.BadgeText = "Just finished";
            else if (clean < 3600) SmokesLungsGauge.BadgeText = $"{(int)(clean / 60)}m craving-free";
            else SmokesLungsGauge.BadgeText = $"{(int)(clean / 3600)}h {(int)(clean % 3600 / 60)}m clean";
            SmokesLungsGauge.BadgeColor = ratio <= 0.6 ? Color.Parse("#00E5FF") : (ratio <= 1.0 ? Color.Parse("#FFB800") : Color.Parse("#FF3B30"));
        }
    }

    private List<HabitStratumInfo> BuildWaterStrata(List<HabitLog> logs)
    {
        var map = new Dictionary<string, (double Amount, string C1, string C2, int Order)>();
        foreach (var log in logs)
        {
            var ml = string.Equals(log.Unit, "L", StringComparison.OrdinalIgnoreCase) ? log.Value * 1000.0 : log.Value;
            var rawDrink = ExtractMetaValue(log.Metadata, "drink")?.Trim();
            var drink = (string.IsNullOrWhiteSpace(rawDrink) ? "Water" : rawDrink).ToLowerInvariant();
            string cat, c1, c2;
            int order;
            if (drink.Contains("coffee") || drink.Contains("espresso") || drink.Contains("latte"))
                (cat, c1, c2, order) = ("Coffee", "#F59E0B", "#92400E", 2);
            else if (drink.Contains("tea") || drink.Contains("matcha"))
                (cat, c1, c2, order) = ("Tea", "#84CC16", "#3F6212", 1);
            else if (drink.Contains("juice") || drink.Contains("orange") || drink.Contains("smoothie"))
                (cat, c1, c2, order) = (rawDrink!, "#FB923C", "#C2410C", 3);
            else if (drink.Contains("electro") || drink.Contains("sport") || drink.Contains("iso"))
                (cat, c1, c2, order) = (rawDrink!, "#A855F7", "#6B21A8", 4);
            else if (drink.Contains("sparkl") || drink.Contains("mineral"))
                (cat, c1, c2, order) = (rawDrink!, "#38BDF8", "#0369A1", 0);
            else if (drink == "water" || drink == "small water" || drink == "large water" || drink == "widget water")
                (cat, c1, c2, order) = ("Water", "#00E5FF", "#4A9EFF", 0);
            else
                (cat, c1, c2, order) = (rawDrink!, "#2DD4BF", "#0F766E", 5);

            var cur = map.TryGetValue(cat, out var ex) ? ex.Amount : 0;
            map[cat] = (cur + ml, c1, c2, order);
        }
        return map.Select(kv => new HabitStratumInfo(kv.Key, kv.Value.Amount, kv.Value.C1, kv.Value.C2, kv.Value.Order))
            .OrderBy(s => s.SortOrder).ToList();
    }

    private List<HabitStratumInfo> BuildSmokeStrata(List<HabitLog> logs)
    {
        var map = new Dictionary<string, (double Amount, string Hex, int Order)>();
        foreach (var log in logs)
        {
            var type = (ExtractMetaValue(log.Metadata, "type") ?? "Cigarette").ToLowerInvariant();
            string cat, hex;
            int order;
            if (type.Contains("heat")) (cat, hex, order) = ("Heated", "#3B82F6", 1);
            else if (type.Contains("roll")) (cat, hex, order) = ("Rolled", "#F97316", 2);
            else if (type.Contains("cigarillo")) (cat, hex, order) = ("Cigarillo", "#A855F7", 3);
            else (cat, hex, order) = ("Cigarette", "#EF4444", 0);

            var cur = map.TryGetValue(cat, out var ex) ? ex.Amount : 0;
            map[cat] = (cur + Math.Max(1, log.Value), hex, order);
        }
        return map.Select(kv => new HabitStratumInfo(kv.Key, kv.Value.Amount, kv.Value.Hex, kv.Value.Hex, kv.Value.Order))
            .OrderBy(s => s.SortOrder).ToList();
    }

    private void RenderBeverageBreakdown(List<HabitStratumInfo> strata, double totalMl)
    {
        BreakdownListPanel.Children.Clear();
        if (totalMl <= 0 || strata.Count == 0) { BreakdownCard.IsVisible = false; return; }
        BreakdownCard.IsVisible = true;
        foreach (var s in strata)
        {
            var pct = (int)Math.Round(s.Amount / totalMl * 100.0);
            BreakdownListPanel.Children.Add(new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto"),
                ColumnSpacing = 8,
                Children =
                {
                    SetCol(new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(4), Background = new SolidColorBrush(Color.Parse(s.PrimaryHex)), VerticalAlignment = VerticalAlignment.Center }, 0),
                    SetCol(new TextBlock { Text = s.Name, FontSize = 13, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White }, 1),
                    SetCol(new TextBlock { Text = $"{s.Amount:0} ml", FontSize = 13, FontWeight = FontWeight.Bold, Foreground = Brushes.White }, 2),
                    SetCol(new TextBlock { Text = $"({pct}%)", FontSize = 11, Foreground = new SolidColorBrush(Color.Parse("#88FFFFFF")), VerticalAlignment = VerticalAlignment.Center }, 3)
                }
            });
        }
    }

    private void RenderLogsTimeline()
    {
        LogsCountText.Text = $"{_todayLogsCache.Count} {(_todayLogsCache.Count == 1 ? "entry" : "entries")}";
        LogsChevronText.Text = _logsExpanded ? "▴" : "▾";
        LogsListPanel.IsVisible = _logsExpanded;
        LogsListPanel.Children.Clear();

        if (_todayLogsCache.Count == 0)
        {
            LogsListPanel.Children.Add(new TextBlock
            {
                Text = "No entries logged for this date.",
                FontSize = 12.5,
                Foreground = new SolidColorBrush(Color.Parse("#88FFFFFF")),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 10)
            });
            return;
        }

        foreach (var log in _todayLogsCache)
        {
            var isWater = log.HabitType == "water";
            var label = isWater
                ? (ExtractMetaValue(log.Metadata, "drink") ?? "Water")
                : (ExtractMetaValue(log.Metadata, "type") ?? "Cigarette");
            var dotHex = isWater
                ? (label.Contains("Coffee", StringComparison.OrdinalIgnoreCase) ? "#F59E0B" : (label.Contains("Tea", StringComparison.OrdinalIgnoreCase) ? "#84CC16" : "#00E5FF"))
                : (label.Contains("Heat", StringComparison.OrdinalIgnoreCase) ? "#3B82F6" : "#EF4444");
            var valText = isWater
                ? $"+{(string.Equals(log.Unit, "L", StringComparison.OrdinalIgnoreCase) ? log.Value * 1000 : log.Value):0} ml"
                : $"+{log.Value:0}";

            var delBtn = new Button { Content = "×", FontSize = 14, Padding = new Thickness(8, 2), Background = Brushes.Transparent, Foreground = new SolidColorBrush(Color.Parse("#88FFFFFF")) };
            delBtn.Click += async (_, _) => await _habits.DeleteLogAsync(log.Id);

            LogsListPanel.Children.Add(new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto"),
                ColumnSpacing = 10,
                Children =
                {
                    SetCol(new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(5), Background = new SolidColorBrush(Color.Parse(dotHex)), VerticalAlignment = VerticalAlignment.Center }, 0),
                    SetCol(new StackPanel
                    {
                        Spacing = 1,
                        Children =
                        {
                            new TextBlock { Text = label, FontSize = 13, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White },
                            new TextBlock { Text = log.LoggedAt.ToLocalTime().ToString("HH:mm"), FontSize = 10.5, Foreground = new SolidColorBrush(Color.Parse("#88FFFFFF")) }
                        }
                    }, 1),
                    SetCol(new TextBlock { Text = valText, FontSize = 13.5, FontWeight = FontWeight.Bold, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center }, 2),
                    SetCol(delBtn, 3)
                }
            });
        }
    }

    private async Task RefreshFinancialMetricsAsync()
    {
        try
        {
            var s = LinuxSettingsService.Load();
            var packCost = s.SmokesPackCost > 0 ? s.SmokesPackCost : 26.50;
            var perPack = s.SmokesPerPack > 0 ? s.SmokesPerPack : 20;
            var currency = string.IsNullOrWhiteSpace(s.SmokesCurrency) ? "RON" : s.SmokesCurrency;

            var since = DateTime.Today.AddDays(-30);
            var (totalSmoked, daysTracked) = await _habits.GetSmokesFinancialsAsync(since);
            daysTracked = Math.Max(1, daysTracked);
            var baselineTotal = _smokesBaseline * daysTracked;
            var avoided = Math.Max(0, (int)Math.Round(baselineTotal - totalSmoked));
            var moneySaved = avoided * (packCost / perPack);
            var lifeHours = avoided * 11.0 / 60.0;

            FinDaysText.Text = $"{daysTracked} days tracked";
            FinMoneyText.Text = $"{moneySaved:N0} {currency}";
            FinAvoidedText.Text = $"{avoided:N0}";
            FinLifeText.Text = lifeHours >= 24 ? $"{lifeHours / 24.0:0.0}d" : $"{lifeHours:0.0}h";
        }
        catch { }
    }

    private async Task RefreshAnalyticsAsync()
    {
        var isWater = _activeHabit == "water";
        var goal = isWater ? _waterGoalMl : _smokesBaseline;

        try
        {
            var start7 = DateTime.Today.AddDays(-6);
            var hist = await _habits.GetHistoryAsync(_activeHabit, start7, DateTime.Today);
            var dict7 = hist.GroupBy(h => h.Date.Date).ToDictionary(g => g.Key, g => g.Sum(x => x.TotalValue));

            TrendBarsGrid.Children.Clear();
            var maxVal = Math.Max(goal, dict7.Values.DefaultIfEmpty(0).Max()) * 1.15;
            if (maxVal <= 0) maxVal = 1;

            for (int i = 0; i < 7; i++)
            {
                var d = start7.AddDays(i);
                var val = dict7.TryGetValue(d, out var v) ? v : 0;
                var hPx = val > 0 ? Math.Max(6, val / maxVal * 88.0) : 0;
                var met = isWater ? val >= goal : val <= goal;
                var grad = isWater
                    ? new[] { "#00E5FF", "#4A9EFF" }
                    : (met ? new[] { "#00FFB2", "#00E5FF" } : new[] { "#FF3B30", "#FF9500" });

                var col = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Bottom };
                col.Children.Add(new TextBlock
                {
                    Text = val > 0 ? $"{val:0}" : "-",
                    FontSize = 9.5,
                    FontWeight = FontWeight.Bold,
                    Foreground = new SolidColorBrush(Color.Parse(val > 0 ? (met ? "#00FFB2" : "#E2E8F0") : "#66FFFFFF")),
                    HorizontalAlignment = HorizontalAlignment.Center
                });
                col.Children.Add(new Border
                {
                    Height = 90,
                    CornerRadius = new CornerRadius(6),
                    Background = new SolidColorBrush(Color.Parse("#10FFFFFF")),
                    VerticalAlignment = VerticalAlignment.Bottom,
                    Child = new Border
                    {
                        Height = hPx,
                        VerticalAlignment = VerticalAlignment.Bottom,
                        CornerRadius = new CornerRadius(6),
                        Background = new LinearGradientBrush
                        {
                            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                            GradientStops = [new(Color.Parse(grad[0]), 0), new(Color.Parse(grad[1]), 1)]
                        }
                    }
                });
                col.Children.Add(new TextBlock
                {
                    Text = d.ToString("ddd")[..2],
                    FontSize = 10.5,
                    FontWeight = FontWeight.SemiBold,
                    Foreground = new SolidColorBrush(Color.Parse(d == DateTime.Today ? "#00E5FF" : "#99FFFFFF")),
                    HorizontalAlignment = HorizontalAlignment.Center
                });
                Grid.SetColumn(col, i);
                TrendBarsGrid.Children.Add(col);
            }

            // 16-week (112-day) Consistency Heatmap
            var start112 = DateTime.Today.AddDays(-111);
            var cons = await _habits.GetConsistencyAsync(_activeHabit, start112, DateTime.Today);
            var consDict = cons.GroupBy(x => x.Date.Date).ToDictionary(g => g.Key, g => g.Sum(x => x.TotalValue));

            HeatmapLegendPanel.Children.Clear();
            HeatmapLegendPanel.Children.Add(new TextBlock { Text = isWater ? "Less" : "Low", FontSize = 9, Foreground = new SolidColorBrush(Color.Parse("#88FFFFFF")), VerticalAlignment = VerticalAlignment.Center });
            for (int lvl = 0; lvl < 5; lvl++)
                HeatmapLegendPanel.Children.Add(new Border { Width = 9, Height = 9, CornerRadius = new CornerRadius(2), Background = new SolidColorBrush(HeatmapColor(isWater, lvl)) });
            HeatmapLegendPanel.Children.Add(new TextBlock { Text = isWater ? "More" : "High", FontSize = 9, Foreground = new SolidColorBrush(Color.Parse("#88FFFFFF")), VerticalAlignment = VerticalAlignment.Center });

            HeatmapWeeksPanel.Children.Clear();
            for (int w = 0; w < 16; w++)
            {
                var weekCol = new StackPanel { Spacing = 4 };
                for (int day = 0; day < 7; day++)
                {
                    var d = start112.AddDays(w * 7 + day);
                    var val = consDict.TryGetValue(d, out var v) ? v : 0;
                    var lvl = ComputeLevel(isWater, val, goal);
                    var cell = new Button
                    {
                        Width = 14,
                        Height = 14,
                        Padding = new Thickness(0),
                        CornerRadius = new CornerRadius(3),
                        Background = new SolidColorBrush(HeatmapColor(isWater, lvl)),
                        BorderThickness = new Thickness(0)
                    };
                    var statusStr = isWater
                        ? (val >= goal ? "Goal Met ✓" : $"{val:0} / {goal:0} ml")
                        : (val == 0 ? "Smoke Free ✨" : (val <= goal ? $"{val:0} (Under Limit ✓)" : $"{val:0} (Over Limit ✕)"));
                    ToolTip.SetTip(cell, $"{d:ddd, MMM d}: {statusStr}");
                    cell.Click += (_, _) =>
                    {
                        HeatmapTooltipBanner.IsVisible = true;
                        HeatmapTooltipText.Text = $"{d:ddd, MMM d, yyyy} — {statusStr}";
                    };
                    weekCol.Children.Add(cell);
                }
                HeatmapWeeksPanel.Children.Add(weekCol);
            }
            Dispatcher.UIThread.Post(() => HeatmapScroll.Offset = new Vector(double.MaxValue, 0), DispatcherPriority.Loaded);
        }
        catch { }
    }

    private static int ComputeLevel(bool isWater, double val, double goal)
    {
        if (val <= 0) return 0;
        var r = val / Math.Max(1, goal);
        if (isWater) return r >= 1.0 ? 4 : (r >= 0.7 ? 3 : (r >= 0.4 ? 2 : 1));
        return r > 1.0 ? 4 : (r >= 0.8 ? 3 : (r >= 0.5 ? 2 : 1));
    }

    private static Color HeatmapColor(bool isWater, int lvl)
    {
        if (isWater)
            return lvl switch
            {
                1 => Color.Parse("#4D00E5FF"),
                2 => Color.Parse("#8C00E5FF"),
                3 => Color.Parse("#D94A9EFF"),
                4 => Color.Parse("#FF00FFB2"),
                _ => Color.Parse("#12FFFFFF")
            };
        return lvl switch
        {
            1 => Color.Parse("#FF00FFB2"),
            2 => Color.Parse("#FFFFB800"),
            3 => Color.Parse("#FFFF9500"),
            4 => Color.Parse("#FFFF3B30"),
            _ => Color.Parse("#12FFFFFF")
        };
    }

    private void RebuildPresetGrids()
    {
        WaterPresetsGrid.Children.Clear();
        var isLcars = _skin.IsLcars();
        foreach (var p in WaterPresets)
        {
            var col = Color.Parse(p.Hex);
            var btn = new Button
            {
                Margin = new Thickness(4),
                Padding = new Thickness(10, 12),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                CornerRadius = new CornerRadius(isLcars ? 10 : 14),
                Background = new SolidColorBrush(Color.Parse(isLcars ? "#14141C" : "#12FFFFFF")),
                BorderBrush = new SolidColorBrush(isLcars ? col : Color.Parse("#22FFFFFF")),
                BorderThickness = isLcars ? new Thickness(4, 1, 1, 1) : new Thickness(1),
                Content = new StackPanel
                {
                    Spacing = 5,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Children =
                    {
                        VectorIcons.CreateFillIcon(p.IconPath, 18, new SolidColorBrush(col)),
                        new TextBlock { Text = isLcars ? p.Label.ToUpperInvariant() : p.Label, FontSize = 12, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center },
                        new TextBlock { Text = $"+{p.AmountMl * _multiplier:0} ml", FontSize = 11, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse("#00E5FF")), HorizontalAlignment = HorizontalAlignment.Center }
                    }
                }
            };
            btn.Click += async (_, _) =>
            {
                var meta = JsonSerializer.Serialize(new { drink = p.Id });
                var ts = _selectedDate.Date == DateTime.Today ? DateTime.UtcNow : _selectedDate.Date.AddHours(12).ToUniversalTime();
                await _habits.AddLogAsync("water", p.AmountMl * _multiplier, "ml", ts, meta);
                LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Confirm);
                await RefreshAsync();
            };
            WaterPresetsGrid.Children.Add(btn);
        }

        SmokesPresetsGrid.Children.Clear();
        foreach (var p in SmokePresets)
        {
            var col = Color.Parse(p.Hex);
            var btn = new Button
            {
                Margin = new Thickness(4),
                Padding = new Thickness(12, 12),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                CornerRadius = new CornerRadius(isLcars ? 10 : 14),
                Background = new SolidColorBrush(Color.Parse(isLcars ? "#14141C" : "#12FFFFFF")),
                BorderBrush = new SolidColorBrush(isLcars ? col : Color.Parse("#22FFFFFF")),
                BorderThickness = isLcars ? new Thickness(4, 1, 1, 1) : new Thickness(1),
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 10,
                    Children =
                    {
                        VectorIcons.CreateFillIcon(p.IconPath, 16, new SolidColorBrush(col)),
                        new StackPanel
                        {
                            Spacing = 1,
                            Children =
                            {
                                new TextBlock { Text = isLcars ? p.Label.ToUpperInvariant() : p.Label, FontSize = 12.5, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White },
                                new TextBlock { Text = $"+{_multiplier} log{(_multiplier > 1 ? "s" : "")}", FontSize = 10, Foreground = new SolidColorBrush(Color.Parse("#88FFFFFF")) }
                            }
                        }
                    }
                }
            };
            btn.Click += async (_, _) =>
            {
                var meta = JsonSerializer.Serialize(new { type = p.Id });
                var ts = _selectedDate.Date == DateTime.Today ? DateTime.UtcNow : _selectedDate.Date.AddHours(12).ToUniversalTime();
                for (int i = 0; i < _multiplier; i++)
                    await _habits.AddLogAsync("smokes", 1, "unit", ts.AddSeconds(i), meta);
                LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Alert);
                await RefreshAsync();
            };
            SmokesPresetsGrid.Children.Add(btn);
        }
    }

    private void UpdateSwitcherVisuals()
    {
        var isWater = _activeHabit == "water";
        var isLcars = _skin.IsLcars();
        var p = LcarsPalette.ForSkin(_skin);

        SwitchWaterBtn.Background = isWater
            ? (isLcars ? new SolidColorBrush(p.Primary) : (Application.Current?.Resources["ActivePillGradient"] as IBrush ?? new SolidColorBrush(Color.Parse("#8800E5FF"))))
            : Brushes.Transparent;
        SwitchWaterBtn.Foreground = isWater ? (isLcars ? Brushes.Black : Brushes.White) : new SolidColorBrush(Color.Parse("#99FFFFFF"));

        SwitchSmokesBtn.Background = !isWater
            ? (isLcars ? new SolidColorBrush(p.Alert) : new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
                GradientStops = [new(Color.Parse("#CC00FFB2"), 0), new(Color.Parse("#CC4A9EFF"), 1)]
            })
            : Brushes.Transparent;
        SwitchSmokesBtn.Foreground = !isWater ? (isLcars ? Brushes.Black : Brushes.White) : new SolidColorBrush(Color.Parse("#99FFFFFF"));
    }

    private void UpdateMultiplierVisuals()
    {
        var map = new (Button Btn, int Val)[] { (Mult1Btn, 1), (Mult2Btn, 2), (Mult3Btn, 3), (Mult5Btn, 5) };
        var accent = _activeHabit == "water" ? "#00E5FF" : "#FF4D4D";
        foreach (var (b, v) in map)
        {
            var sel = _multiplier == v;
            b.Background = new SolidColorBrush(Color.Parse(sel ? "#44" + accent[1..] : "#10FFFFFF"));
            b.BorderBrush = new SolidColorBrush(Color.Parse(sel ? accent : "#20FFFFFF"));
            b.Foreground = sel ? Brushes.White : new SolidColorBrush(Color.Parse("#99FFFFFF"));
        }
    }

    private void BuildGuidanceContent()
    {
        (string Window, string Title, string Ml, string Desc)[] slots =
        [
            ("07:00 – 09:00", "Morning Kickstart", "450 ml", "Rehydrate brain and organs after overnight fast."),
            ("10:00 – 12:00", "Cognitive Focus Peak", "300 ml", "Maintain cerebral blood flow and alertness."),
            ("30m Pre-Meal", "Digestive Preparation", "250 ml", "Prime digestive enzymes and natural satiety."),
            ("14:00 – 16:00", "Afternoon Energy Boost", "350 ml", "Counter post-lunch lethargy (often mild dehydration)."),
            ("Post 20:00", "Night Taper", "100 ml", "Small sips only to protect Deep & REM sleep.")
        ];
        foreach (var s in slots)
            CircadianSlotsPanel.Children.Add(MakeGuideRow(s.Title, $"{s.Window} · {s.Ml}", s.Desc, "#00E5FF"));

        (string Lv, string Name, string Hex, string Tip)[] urine =
        [
            ("1", "Optimal Hydration", "#F8FAF0", "Pale straw to crystal clear. Fully hydrated."),
            ("2", "Good Hydration", "#FDE047", "Light yellow. Maintain current cadence."),
            ("3", "Mild Dehydration", "#EAB308", "Drink 300 ml water within the next hour."),
            ("4", "Moderate Dehydration", "#CA8A04", "Drink 500 ml water immediately.")
        ];
        foreach (var u in urine)
        {
            ArmstrongPanel.Children.Add(new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 10,
                Children =
                {
                    new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(5), Background = new SolidColorBrush(Color.Parse(u.Hex)), BorderBrush = new SolidColorBrush(Color.Parse("#44FFFFFF")), BorderThickness = new Thickness(1) },
                    new StackPanel { Spacing = 1, Children = { new TextBlock { Text = $"Level {u.Lv}: {u.Name}", FontSize = 12, FontWeight = FontWeight.Bold, Foreground = Brushes.White }, new TextBlock { Text = u.Tip, FontSize = 10.5, Foreground = new SolidColorBrush(Color.Parse("#99FFFFFF")) } } }
                }
            });
        }

        (string Bev, string Idx, string Hex)[] dhi =
        [
            ("Electrolyte Water", "1.15x", "#10B981"),
            ("Pure Water", "1.00x", "#00E5FF"),
            ("Herbal & Green Tea", "0.95x", "#84CC16"),
            ("Black Coffee", "0.80x", "#F59E0B")
        ];
        foreach (var d in dhi)
            DhiPanel.Children.Add(new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("*,Auto"),
                Children =
                {
                    SetCol(new TextBlock { Text = d.Bev, FontSize = 12.5, Foreground = Brushes.White }, 0),
                    SetCol(new TextBlock { Text = d.Idx, FontSize = 12.5, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse(d.Hex)) }, 1)
                }
            });

        (string N, string Title, string Desc)[] steps =
        [
            ("1", "Delay", "Wait 5–10 minutes — craving waves peak at 3–5 minutes then fade."),
            ("2", "Deep Breathe", "Inhale 4s, hold 4s, exhale 4s to calm parasympathetic tone."),
            ("3", "Drink Water", "Sip cold water slowly to satisfy oral fixation & flush toxins."),
            ("4", "Distract", "Shift rooms or engage your hands in a concrete short task.")
        ];
        foreach (var st in steps)
            FourDsPanel.Children.Add(MakeGuideRow($"{st.N}. {st.Title}", "", st.Desc, "#00FFB2"));

        (string Time, string Title, string Desc)[] ms =
        [
            ("20 Min", "Heart Rate & BP Drop", "Pulse and blood pressure begin normalizing."),
            ("12 Hours", "Carbon Monoxide Cleared", "CO drops 50%+, restoring oxygen capacity."),
            ("48 Hours", "Taste & Smell Recover", "Damaged nerve endings start regenerating."),
            ("2 Weeks", "Circulation Boost", "Lung function improves up to 30%."),
            ("1 Year", "50% Lower Cardiac Risk", "Coronary heart disease risk halved.")
        ];
        foreach (var m in ms)
            MilestonesPanel.Children.Add(MakeGuideRow(m.Title, m.Time, m.Desc, "#00E5FF"));
    }

    private static Control MakeGuideRow(string title, string badge, string desc, string accent) => new StackPanel
    {
        Spacing = 2,
        Children =
        {
            new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("*,Auto"),
                Children =
                {
                    SetCol(new TextBlock { Text = title, FontSize = 12.5, FontWeight = FontWeight.Bold, Foreground = Brushes.White }, 0),
                    SetCol(new TextBlock { Text = badge, FontSize = 11, FontWeight = FontWeight.SemiBold, Foreground = new SolidColorBrush(Color.Parse(accent)) }, 1)
                }
            },
            new TextBlock { Text = desc, FontSize = 11, Foreground = new SolidColorBrush(Color.Parse("#99FFFFFF")), TextWrapping = TextWrapping.Wrap }
        }
    };

    private static Control SetCol(Control c, int col) { Grid.SetColumn(c, col); return c; }

    private static string? ExtractMetaValue(string? metadata, string key)
    {
        if (string.IsNullOrWhiteSpace(metadata)) return null;
        try
        {
            using var doc = JsonDocument.Parse(metadata);
            return doc.RootElement.TryGetProperty(key, out var val) ? val.GetString() : null;
        }
        catch { return null; }
    }

    // Event handlers
    private void OnBackClick(object? sender, RoutedEventArgs e) => NavigateBackRequested?.Invoke();
    private async void OnPrevDayClick(object? sender, RoutedEventArgs e) { _selectedDate = _selectedDate.AddDays(-1); await RefreshAsync(); }
    private async void OnNextDayClick(object? sender, RoutedEventArgs e) { if (_selectedDate.Date < DateTime.Today) { _selectedDate = _selectedDate.AddDays(1); await RefreshAsync(); } }
    private async void OnTodayClick(object? sender, RoutedEventArgs e) { _selectedDate = DateTime.Today; await RefreshAsync(); }

    public async Task SelectHabitAsync(string habit)
    {
        _activeHabit = habit.Contains("smoke", StringComparison.OrdinalIgnoreCase) ? "smokes" : "water";
        UpdateSwitcherVisuals();
        UpdateMultiplierVisuals();
        if (!_loaded)
            await EnsureLoadedAsync();
        else
            await RefreshAsync();
    }

    private async void OnSwitchWaterClick(object? sender, RoutedEventArgs e)
    {
        _activeHabit = "water";
        LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Tab);
        UpdateSwitcherVisuals();
        UpdateMultiplierVisuals();
        await RefreshAsync();
    }
    private async void OnSwitchSmokesClick(object? sender, RoutedEventArgs e)
    {
        _activeHabit = "smokes";
        LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Tab);
        UpdateSwitcherVisuals();
        UpdateMultiplierVisuals();
        await RefreshAsync();
    }

    private void OnMultiplierClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button b && int.TryParse(b.Tag?.ToString(), out var m))
        {
            _multiplier = m;
            UpdateMultiplierVisuals();
            RebuildPresetGrids();
        }
    }

    private void OnToggleCustomClick(object? sender, RoutedEventArgs e) => CustomWaterCard.IsVisible = !CustomWaterCard.IsVisible;

    private async void OnLogCustomWaterClick(object? sender, RoutedEventArgs e)
    {
        if (!double.TryParse(CustomMlBox.Text?.Trim(), out var ml) || ml <= 0) return;
        var drink = string.IsNullOrWhiteSpace(CustomDrinkBox.Text) ? "Water" : CustomDrinkBox.Text.Trim();
        var meta = JsonSerializer.Serialize(new { drink });
        var ts = _selectedDate.Date == DateTime.Today ? DateTime.UtcNow : _selectedDate.Date.AddHours(12).ToUniversalTime();
        await _habits.AddLogAsync("water", ml, "ml", ts, meta);
        CustomMlBox.Text = "";
        CustomWaterCard.IsVisible = false;
        await RefreshAsync();
    }

    private void OnToggleLogsClick(object? sender, RoutedEventArgs e)
    {
        _logsExpanded = !_logsExpanded;
        RenderLogsTimeline();
    }

    private void OnOpenGuidanceClick(object? sender, RoutedEventArgs e)
    {
        GuidanceOverlay.IsVisible = true;
        if (_activeHabit == "smokes") OnGuideSmokesTabClick(sender, e);
        else OnGuideWaterTabClick(sender, e);
    }
    private void OnOpen4DEmergencyClick(object? sender, RoutedEventArgs e)
    {
        GuidanceOverlay.IsVisible = true;
        OnGuideSmokesTabClick(sender, e);
    }
    private void OnCloseGuidanceClick(object? sender, RoutedEventArgs e)
    {
        _delayCountdownTimer.Stop();
        GuidanceOverlay.IsVisible = false;
    }
    private void OnGuideWaterTabClick(object? sender, RoutedEventArgs e)
    {
        GuideWaterContent.IsVisible = true;
        GuideSmokesContent.IsVisible = false;
        GuideWaterTabBtn.Background = new SolidColorBrush(Color.Parse("#3300E5FF"));
        GuideSmokesTabBtn.Background = new SolidColorBrush(Color.Parse("#14FFFFFF"));
    }
    private void OnGuideSmokesTabClick(object? sender, RoutedEventArgs e)
    {
        GuideWaterContent.IsVisible = false;
        GuideSmokesContent.IsVisible = true;
        GuideSmokesTabBtn.Background = new SolidColorBrush(Color.Parse("#3300FFB2"));
        GuideWaterTabBtn.Background = new SolidColorBrush(Color.Parse("#14FFFFFF"));
    }
    private void OnToggleDelayTimerClick(object? sender, RoutedEventArgs e)
    {
        if (_delayCountdownTimer.IsEnabled)
        {
            _delayCountdownTimer.Stop();
            DelayToggleBtn.Content = "Resume Delay";
        }
        else
        {
            _delayCountdownTimer.Start();
            DelayToggleBtn.Content = "Pause Timer";
        }
    }
    private void OnResetDelayTimerClick(object? sender, RoutedEventArgs e)
    {
        _delayCountdownTimer.Stop();
        _delaySecondsLeft = 300;
        DelayTimerText.Text = "05:00";
        DelayToggleBtn.Content = "Start 5-Min Delay";
    }
}
