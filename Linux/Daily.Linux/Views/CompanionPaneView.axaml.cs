using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Daily.Linux.Controls;
using Daily.Linux.Services;
using Daily.Models;
using Daily.Services;
using Daily.Services.Finances;
using Daily_WinUI.Services.Cosmos;
using Microsoft.Extensions.DependencyInjection;

namespace Daily.Linux.Views;

/// <summary>
/// 1:1 Avalonia port of macOS DailyFoldableCompanionPane ("The Hybrid Co-Pilot"):
/// Diurnal Header + Live BPM Pill, Concentric Recovery Rings + Monkey Mascot,
/// Conversational Monkey Co-Pilot Studio (6 Prefab Chips + Inline Turns),
/// Unified 4-Band Daily Spotlight &amp; Hub Portals, plus compact Linux studios &amp; MPRIS2 deck.
/// </summary>
public partial class CompanionPaneView : UserControl
{
    private sealed record PrefabTopic(
        string Id,
        string Label,
        string IconPath,
        string Hex,
        string Question,
        string Route,
        string PortalTitle);

    private static readonly PrefabTopic[] PrefabTopics =
    [
        new("sleep_recovery", "Sleep & Readiness", VectorIcons.Moon, "#A855F7",
            "How did my sleep architecture & recovery look last night?", "health/sleep", "Open Sleep & Health Hub ↗"),
        new("circadian_hydration", "Circadian Hydration", VectorIcons.Drop, "#00E5FF",
            "What is my optimal circadian hydration & craving protocol right now?", "habits/water", "Open Habits & Hydration Hub ↗"),
        new("tonights_sky", "Tonight's Sky", VectorIcons.Sparkles, "#38BDF8",
            "What can I observe in tonight's sky, and what is my Stargazing Score?", "cosmos", "Open Cosmos Observatory ↗"),
        new("urgent_focus", "Urgent Focus", VectorIcons.Tagdos, "#FFB300",
            "What are my top priorities and active memos in TagDoS?", "tagdos", "Open TagDoS & Notes Hub ↗"),
        new("stress_reset", "Stress & Breathing", VectorIcons.Wind, "#00E676",
            "How is my autonomic stress balance? Guide me through a quick reset.", "health/stress", "Open Stress & Vitals Hub ↗"),
        new("wealth_pulse", "Cashflow Pulse", VectorIcons.TrendingUp, "#10B981",
            "How does my monthly inflow vs. outflow & net worth look?", "finances", "Open Smart Ledger Hub ↗")
    ];

    private readonly LinuxAuthService _auth;
    private readonly LinuxCalendarService _calendar;
    private readonly LinuxHealthService _health;
    private readonly IHabitsService _habits;
    private readonly ITagdosService _tagdos;
    private readonly IFinancesService _finances;
    private readonly LinuxWeatherService _weather;
    private readonly LinuxNewsStore _newsStore;
    private readonly LinuxLocalAiService _localAi;
    private readonly IAstronomyService _astro = AstronomyService.Shared;
    private readonly CosmosCatalogRepository _catalog = CosmosCatalogRepository.Shared;
    private readonly DispatcherTimer _clockTimer;

    private AppUiSkin _skin = AppUiSkin.LiquidGlass;
    private bool _coPilotBusy;
    private string? _selectedPrefabId;
    private string _activeTurnRoute = "dashboard";

    public event Action<string>? NavigateRequested;
    public event Action? OpenBriefingRequested;

    public CompanionPaneView()
    {
        InitializeComponent();
        _auth = App.Services.GetRequiredService<LinuxAuthService>();
        _calendar = App.Services.GetRequiredService<LinuxCalendarService>();
        _health = App.Services.GetRequiredService<LinuxHealthService>();
        _habits = App.Services.GetRequiredService<IHabitsService>();
        _tagdos = App.Services.GetRequiredService<ITagdosService>();
        _finances = App.Services.GetRequiredService<IFinancesService>();
        _weather = App.Services.GetRequiredService<LinuxWeatherService>();
        _newsStore = App.Services.GetRequiredService<LinuxNewsStore>();
        _localAi = App.Services.GetRequiredService<LinuxLocalAiService>();
        _newsStore.StateChanged += () => Dispatcher.UIThread.Post(UpdateSpotlightNewsFromStore);
        _calendar.EventsChanged += () => Dispatcher.UIThread.Post(() => _ = RefreshSpotlightAgendaAsync());

        MountIcons();
        BuildPrefabChips();
        UpdateDiurnalHeader();

        _clockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        _clockTimer.Tick += (_, _) => { if (!App.IsPausedForPower) UpdateDiurnalHeader(); };
        _clockTimer.Start();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _clockTimer.Stop();
        HeroMonkeyMascot.StopPulse();
        base.OnDetachedFromVisualTree(e);
    }

    private void MountIcons()
    {
        BpmHeartIconHost.Child = VectorIcons.CreateFillIcon(VectorIcons.Heart, 13, new SolidColorBrush(Color.Parse("#FF2D55")));
        CoPilotSparkleHost.Child = VectorIcons.CreateFillIcon(VectorIcons.Sparkles, 13, new SolidColorBrush(Color.Parse("#00E5FF")));
        PulseBrainIconHost.Child = VectorIcons.CreateFillIcon(VectorIcons.Sparkles, 14, new SolidColorBrush(Color.Parse("#00E5FF")));

        SpotAgendaIconHost.Child = VectorIcons.CreateStrokeIcon(VectorIcons.Calendar, 17, new SolidColorBrush(Color.Parse("#38BDF8")), 2.0);
        SpotAgendaChevron.Child = VectorIcons.CreateStrokeIcon(VectorIcons.ChevronRight, 13, new SolidColorBrush(Color.Parse("#66FFFFFF")), 2.0);
        SpotFocusIconHost.Child = VectorIcons.CreateStrokeIcon(VectorIcons.Tagdos, 17, new SolidColorBrush(Color.Parse("#FFB300")), 2.0);
        SpotFocusChevron.Child = VectorIcons.CreateStrokeIcon(VectorIcons.ChevronRight, 13, new SolidColorBrush(Color.Parse("#66FFFFFF")), 2.0);
        SpotCircadianIconHost.Child = VectorIcons.CreateFillIcon(VectorIcons.Drop, 16, new SolidColorBrush(Color.Parse("#00E5FF")));
        SpotCashIconHost.Child = VectorIcons.CreateStrokeIcon(VectorIcons.TrendingUp, 17, new SolidColorBrush(Color.Parse("#10B981")), 2.0);
        SpotRadarIconHost.Child = VectorIcons.CreateStrokeIcon(VectorIcons.News, 16, new SolidColorBrush(Color.Parse("#38BDF8")), 2.0);
    }

    private void UpdateDiurnalHeader()
    {
        var slot = LinuxSmartBriefingService.CurrentSlot();
        var name = string.IsNullOrWhiteSpace(_auth.CurrentUserFirstName) ? "Friend" : _auth.CurrentUserFirstName;
        var (slotLabel, wish, iconPath) = slot switch
        {
            BriefingSlot.Morning => ("MORNING PULSE", $"Good morning, {name}", VectorIcons.Sun),
            BriefingSlot.Midday => ("MIDDAY PULSE", $"Stay sharp, {name}", VectorIcons.Sun),
            BriefingSlot.Evening => ("EVENING PULSE", $"Good evening, {name}", VectorIcons.Sunrise),
            _ => ("NIGHT PULSE", "Wind down & recover", VectorIcons.Moon)
        };

        bool isLcars = _skin.IsLcars();
        var lp = LcarsPalette.ForSkin(_skin);
        var accent = isLcars ? new SolidColorBrush(lp.Primary) : new SolidColorBrush(Color.Parse("#00E5FF"));

        DiurnalSlotIconHost.Child = VectorIcons.CreateStrokeIcon(iconPath, 13, accent, 2.0);
        DiurnalSlotLabel.Text = slotLabel;
        DiurnalSlotLabel.Foreground = accent;
        DiurnalWishText.Text = isLcars ? wish.ToUpperInvariant() : wish;
        LcarsRuleStardate.Text = $"STARDATE {LcarsStardate.NowString()}";
    }

    private void BuildPrefabChips()
    {
        PrefabChipsPanel.Children.Clear();
        bool isLcars = _skin.IsLcars();
        var lp = LcarsPalette.ForSkin(_skin);
        Color[] lcarsCycle = [lp.Primary, lp.Secondary, lp.Info, lp.Highlight, lp.Accent, lp.Alert];
        int i = 0;
        foreach (var topic in PrefabTopics)
        {
            bool selected = _selectedPrefabId == topic.Id;
            var accentColor = isLcars ? lcarsCycle[i % lcarsCycle.Length] : Color.Parse(topic.Hex);
            i++;
            var sp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(VectorIcons.CreateStrokeIcon(topic.IconPath, 11,
                selected ? Brushes.Black : new SolidColorBrush(accentColor), 2.0));
            sp.Children.Add(new TextBlock
            {
                Text = isLcars ? topic.Label.ToUpperInvariant() : topic.Label,
                FontSize = 11,
                FontWeight = FontWeight.SemiBold,
                Foreground = selected ? Brushes.Black : new SolidColorBrush(Color.Parse("#E6FFFFFF")),
                VerticalAlignment = VerticalAlignment.Center
            });

            var captured = topic;
            var btn = new Button
            {
                Margin = new Thickness(0, 0, 6, 6),
                Padding = new Thickness(10, 5.5),
                CornerRadius = isLcars ? new CornerRadius(10, 3, 3, 10) : new CornerRadius(16),
                Background = selected
                    ? new SolidColorBrush(accentColor)
                    : new SolidColorBrush(Color.FromArgb(isLcars ? (byte)0x22 : (byte)0x16, accentColor.R, accentColor.G, accentColor.B)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(selected ? (byte)0xFF : (byte)0x66, accentColor.R, accentColor.G, accentColor.B)),
                BorderThickness = new Thickness(1),
                Content = sp
            };
            btn.Click += (_, _) => _ = HandlePrefabTopicAsync(captured);
            PrefabChipsPanel.Children.Add(btn);
        }
    }

    public void ApplySkin(AppUiSkin skin)
    {
        _skin = skin;
        bool isLcars = skin.IsLcars();
        var lp = LcarsPalette.ForSkin(skin);
        var lcarsFont = Application.Current?.Resources["LcarsFont"] as FontFamily;
        LcarsConsoleRule.IsVisible = isLcars;
        if (isLcars)
        {
            LcarsRuleLeftCap.Background = new SolidColorBrush(lp.Primary);
            LcarsRuleMidBar.Background = new SolidColorBrush(lp.Accent);
            LcarsRuleStardate.Foreground = new SolidColorBrush(lp.Highlight);
            CoPilotHeaderLabel.Foreground = new SolidColorBrush(lp.Primary);
            CoPilotHeaderLabel.FontFamily = lcarsFont ?? FontFamily.Default;

            BpmPillBtn.Background = new SolidColorBrush(lp.Secondary);
            BpmPillBtn.BorderBrush = Brushes.Transparent;
            BpmPillBtn.CornerRadius = new CornerRadius(10, 3, 3, 10);
            LiveBpmText.Foreground = Brushes.Black;
            BpmHeartIconHost.Child = VectorIcons.CreateFillIcon(VectorIcons.Heart, 13, Brushes.Black);

            StepsRing.StartColor = lp.Primary; StepsRing.EndColor = lp.Secondary;
            SleepRing.StartColor = lp.Accent; SleepRing.EndColor = lp.Highlight;
            HydrationRing.StartColor = lp.Info; HydrationRing.EndColor = lp.Secondary;

            CoPilotBriefingBtn.Background = new SolidColorBrush(lp.Primary);
            CoPilotBriefingBtn.BorderBrush = Brushes.Transparent;
            CoPilotBriefingBtn.Foreground = Brushes.Black;
            CoPilotBriefingBtn.CornerRadius = new CornerRadius(6);

            CoPilotAskBtn.Background = new SolidColorBrush(lp.Secondary);
            CoPilotAskBtn.BorderBrush = Brushes.Transparent;
            CoPilotAskBtn.Foreground = Brushes.Black;
            CoPilotAskBtn.CornerRadius = new CornerRadius(6);

            DefaultPulseCard.Background = new SolidColorBrush(lp.SurfaceElevated);
            DefaultPulseCard.BorderBrush = new SolidColorBrush(lp.Primary);
            DefaultPulseCard.BorderThickness = new Thickness(4, 1, 1, 1);
            DefaultPulseCard.CornerRadius = new CornerRadius(2, 12, 12, 2);

            TurnQuestionBubble.Background = new SolidColorBrush(lp.Secondary);
            TurnQuestionBubble.BorderBrush = Brushes.Transparent;
            TurnQuestionText.Foreground = Brushes.Black;
            TurnAnswerCard.Background = new SolidColorBrush(lp.SurfaceElevated);
            TurnAnswerCard.BorderBrush = new SolidColorBrush(lp.Primary);
            TurnPortalBtn.Background = new SolidColorBrush(lp.Primary);
            TurnPortalBtn.Foreground = Brushes.Black;

            SpotlightHydroBtn.Background = new SolidColorBrush(lp.Info);
            SpotlightHydroBtn.BorderBrush = Brushes.Transparent;
            SpotlightHydroBtn.Foreground = Brushes.Black;
            SpotlightVitalsBtn.Background = new SolidColorBrush(lp.Accent);
            SpotlightVitalsBtn.BorderBrush = Brushes.Transparent;
            SpotlightVitalsBtn.Foreground = Brushes.Black;
            SpotlightWeatherAdviceBtn.Background = new SolidColorBrush(lp.Highlight);
            SpotlightWeatherAdviceBtn.BorderBrush = Brushes.Transparent;
            SpotlightWeatherAdviceBtn.Foreground = Brushes.Black;
            SpotAgendaPill.Background = new SolidColorBrush(lp.Secondary);
            SpotAgendaPillText.Foreground = Brushes.Black;
            SpotAgendaNextText.Foreground = new SolidColorBrush(lp.Primary);
        }
        else
        {
            CoPilotHeaderLabel.Foreground = new SolidColorBrush(Color.Parse("#00E5FF"));
            CoPilotHeaderLabel.FontFamily = FontFamily.Default;

            BpmPillBtn.Background = new SolidColorBrush(Color.Parse("#14FFFFFF"));
            BpmPillBtn.BorderBrush = new SolidColorBrush(Color.Parse("#26FFFFFF"));
            BpmPillBtn.CornerRadius = new CornerRadius(18);
            LiveBpmText.Foreground = Brushes.White;
            BpmHeartIconHost.Child = VectorIcons.CreateFillIcon(VectorIcons.Heart, 13, new SolidColorBrush(Color.Parse("#FF2D55")));

            StepsRing.StartColor = Color.Parse("#FF9100"); StepsRing.EndColor = Color.Parse("#FF5722");
            SleepRing.StartColor = Color.Parse("#8B5CF6"); SleepRing.EndColor = Color.Parse("#A855F7");
            HydrationRing.StartColor = Color.Parse("#00E5FF"); HydrationRing.EndColor = Color.Parse("#00B0FF");

            CoPilotBriefingBtn.Background = new SolidColorBrush(Color.Parse("#2400E5FF"));
            CoPilotBriefingBtn.BorderBrush = new SolidColorBrush(Color.Parse("#5500E5FF"));
            CoPilotBriefingBtn.Foreground = Brushes.White;
            CoPilotBriefingBtn.CornerRadius = new CornerRadius(14);

            CoPilotAskBtn.Background = new SolidColorBrush(Color.Parse("#3300E5FF"));
            CoPilotAskBtn.BorderBrush = new SolidColorBrush(Color.Parse("#6600E5FF"));
            CoPilotAskBtn.Foreground = Brushes.White;
            CoPilotAskBtn.CornerRadius = new CornerRadius(14);

            DefaultPulseCard.Background = new SolidColorBrush(Color.Parse("#120E1D34"));
            DefaultPulseCard.BorderBrush = new SolidColorBrush(Color.Parse("#3800E5FF"));
            DefaultPulseCard.BorderThickness = new Thickness(1);
            DefaultPulseCard.CornerRadius = new CornerRadius(15);

            TurnQuestionBubble.Background = new SolidColorBrush(Color.Parse("#3600E5FF"));
            TurnQuestionBubble.BorderBrush = new SolidColorBrush(Color.Parse("#6600E5FF"));
            TurnQuestionText.Foreground = Brushes.White;
            TurnAnswerCard.Background = new SolidColorBrush(Color.Parse("#10FFFFFF"));
            TurnAnswerCard.BorderBrush = new SolidColorBrush(Color.Parse("#4000E5FF"));
            TurnPortalBtn.Background = new SolidColorBrush(Color.Parse("#00E5FF"));
            TurnPortalBtn.Foreground = Brushes.Black;

            SpotlightHydroBtn.Background = new SolidColorBrush(Color.Parse("#1F00E5FF"));
            SpotlightHydroBtn.BorderBrush = new SolidColorBrush(Color.Parse("#4400E5FF"));
            SpotlightHydroBtn.Foreground = new SolidColorBrush(Color.Parse("#00E5FF"));
            SpotlightVitalsBtn.Background = new SolidColorBrush(Color.Parse("#1FA855F7"));
            SpotlightVitalsBtn.BorderBrush = new SolidColorBrush(Color.Parse("#44A855F7"));
            SpotlightVitalsBtn.Foreground = new SolidColorBrush(Color.Parse("#C084FC"));
            SpotlightWeatherAdviceBtn.Background = new SolidColorBrush(Color.Parse("#1A38BDF8"));
            SpotlightWeatherAdviceBtn.BorderBrush = new SolidColorBrush(Color.Parse("#4038BDF8"));
            SpotlightWeatherAdviceBtn.Foreground = new SolidColorBrush(Color.Parse("#BAE6FD"));
            SpotAgendaPill.Background = new SolidColorBrush(Color.Parse("#2438BDF8"));
            SpotAgendaPillText.Foreground = new SolidColorBrush(Color.Parse("#7DD3FC"));
            SpotAgendaNextText.Foreground = new SolidColorBrush(Color.Parse("#7DD3FC"));
        }

        LiquidGlassCardStyle.ApplyTo(RecoveryCard, skin, 24, keepPadding: true);
        LiquidGlassCardStyle.ApplyTo(CoPilotCard, skin, 22, keepPadding: true);
        LiquidGlassCardStyle.ApplyTo(SpotlightCard, skin, 22, keepPadding: true);

        UpdateDiurnalHeader();
        BuildPrefabChips();
    }

    public async Task RefreshAsync()
    {
        UpdateDiurnalHeader();
        var settings = LinuxSettingsService.Load();
        _ = RefreshSpotlightAgendaAsync();

        // 1. Health, Live BPM, Concentric Rings & Monkey Mascot
        double waterMl = 0;
        double targetMl = Math.Max(500, settings.HabitsWaterTargetLiters * 1000.0);
        double smokes = 0;
        int steps = 0;
        int sleepScore = 0;
        double sleepHrs = 0;
        int? stressAvg = null;
        int? readiness = null;

        try
        {
            var hs = await _health.GetDailySummaryAsync(DateTime.Today, forceRefresh: false);
            var latestBpm = hs?.Summary?.Cardiovascular?.IntradayHeartRate?.LastOrDefault()?.Bpm;
            var bpm = latestBpm > 0 ? latestBpm : hs?.Rhr;
            LiveBpmText.Text = bpm is > 0 ? $"{bpm:0} BPM" : "-- BPM";

            steps = (int)Math.Round((double)(hs?.Steps ?? 0));
            sleepScore = (int)Math.Round((double)(hs?.SleepScore ?? 0));
            sleepHrs = hs?.SleepAsleepS is > 0 ? hs.SleepAsleepS.Value / 3600.0 : 0;
            stressAvg = hs?.StressAvg;
            readiness = hs?.Summary?.Readiness != null
                ? hs.Summary.Readiness.Score
                : (sleepScore > 0 ? sleepScore : null);

            StepsRing.Progress = Math.Clamp(steps / 10000.0, 0, 1);
            SleepRing.Progress = Math.Clamp((sleepScore > 0 ? sleepScore : 75) / 100.0, 0, 1);
            LegendStepsValue.Text = steps > 0 ? $"{steps:N0}" : "--";
            LegendSleepValue.Text = sleepScore > 0 ? $"{sleepScore}%" : "--%";

            var mood = (stressAvg ?? 25) switch
            {
                >= 75 => "overheated",
                >= 50 => "busy",
                >= 25 => "curious",
                _ => "zen"
            };
            var moodLabel = mood switch
            {
                "overheated" => "High",
                "busy" => "Active",
                "curious" => "Calm",
                _ => "Zen"
            };
            HeroMonkeyMascot.Update(mood, animate: true);
            HeroStressMoodText.Text = moodLabel;
        }
        catch { }

        // 2. Hydration & Smokes
        try
        {
            var goal = await _habits.GetGoalAsync("water");
            var logs = await _habits.GetLogsAsync("water", DateTime.Today);
            waterMl = logs.Sum(l => string.Equals(l.Unit, "L", StringComparison.OrdinalIgnoreCase) ? l.Value * 1000.0 : l.Value);
            targetMl = goal.TargetValue > 0
                ? (string.Equals(goal.Unit, "L", StringComparison.OrdinalIgnoreCase) ? goal.TargetValue * 1000.0 : goal.TargetValue)
                : Math.Max(500, settings.HabitsWaterTargetLiters * 1000.0);
            var hPct = Math.Clamp(waterMl / Math.Max(1, targetMl), 0, 1);
            HydrationRing.Progress = hPct;
            LegendWaterValue.Text = $"{(int)Math.Round(hPct * 100)}%";

            smokes = (await _habits.GetLogsAsync("smokes", DateTime.Today)).Sum(l => Math.Max(1.0, l.Value));
        }
        catch { }

        // 3. Spotlight Band 1: Focus & Mental Stream (TagDoS)
        List<string> topPills = [];
        try
        {
            var streams = await _tagdos.GetStreamsAsync();
            var veiled = settings.IsLoreenVeilActive && settings.LoreenVeilApplyToTagdos;
            var veilFont = Application.Current?.Resources["LoreenFont"] as FontFamily;
            topPills = streams.SelectMany(s => s.Clusters)
                .SelectMany(c => c.Pills)
                .Where(p => !p.IsCompleted && !string.IsNullOrWhiteSpace(p.Text))
                .Take(3)
                .Select(p => p.Text.Trim())
                .ToList();

            SpotlightFocusPillsPanel.Children.Clear();
            if (topPills.Count > 0)
            {
                SpotlightFocusFallback.IsVisible = false;
                foreach (var pill in topPills)
                {
                    SpotlightFocusPillsPanel.Children.Add(new Border
                    {
                        Margin = new Thickness(0, 0, 5, 4),
                        Padding = new Thickness(8, 2.5),
                        CornerRadius = new CornerRadius(10),
                        Background = new SolidColorBrush(Color.Parse("#2200E5FF")),
                        BorderBrush = new SolidColorBrush(Color.Parse("#5000E5FF")),
                        BorderThickness = new Thickness(1),
                        Child = new TextBlock
                        {
                            Text = pill.Length > 26 ? pill[..26] + "…" : pill,
                            FontSize = 10.5,
                            FontWeight = FontWeight.Bold,
                            FontFamily = (veiled && veilFont != null) ? veilFont : FontFamily.Default,
                            Foreground = new SolidColorBrush(Color.Parse("#00E5FF"))
                        }
                    });
                }
            }
            else
            {
                SpotlightFocusFallback.IsVisible = true;
                SpotlightFocusFallback.Text = "All task streams clear · Tap to capture ideas";
            }
        }
        catch { }

        // 4. Spotlight Band 2: Circadian Bio-Guidance
        var (cTitle, cRange, cRecMl, cRationale) = GetCircadianHydrationSlot(DateTime.Now.Hour);
        SpotlightCircadianTitle.Text = cTitle;
        SpotlightCircadianRange.Text = cRange;
        SpotlightCircadianBody.Text = cRationale;
        SpotlightHydroBtn.Content = $"+{cRecMl}ml · Habits ↗";
        SpotlightVitalsBtn.Content = smokes <= 0 ? "Smoke-Free · Vitals ↗" : "Vitals & Recovery ↗";

        // 5. Spotlight Band 3: Cashflow Momentum
        try
        {
            var ledger = await _finances.GetSmartLedgerAsync(false);
            if (ledger != null && !string.IsNullOrWhiteSpace(ledger.LedgerText))
            {
                var parsed = SmartLedgerParser.Parse(ledger.LedgerText);
                double inflow = Math.Max(0, (double)parsed.IncomingTotal);
                double outflow = Math.Max(0, (double)parsed.OutgoingTotal);
                double total = Math.Max(1, inflow + outflow);
                int inPct = (int)Math.Clamp(Math.Round((inflow / total) * 100), 5, 95);
                int outPct = 100 - inPct;
                double net = inflow - outflow;

                SpotlightNetFlowText.Text = net >= 0 ? $"Surplus +{net:N0} RON" : $"Deficit {net:N0} RON";
                SpotlightNetFlowText.Foreground = new SolidColorBrush(Color.Parse(net >= 0 ? "#10B981" : "#FF2D55"));
                SpotlightCashSplitGrid.ColumnDefinitions = new ColumnDefinitions($"{inPct}*,{outPct}*");
                SpotlightCashRatioText.Text = $"Inflow {inPct}% vs Outflow {outPct}%";
            }
        }
        catch { }

        // 6. Spotlight Band 4: News & Sky (synced with LinuxNewsStore)
        UpdateSpotlightNewsFromStore();

        try
        {
            var wx = await _weather.GetWeatherForSavedOrDetectedAsync(false);
            if (wx != null)
            {
                var cond = (wx.Description ?? wx.Condition ?? "").ToLowerInvariant();
                bool wet = cond.Contains("rain") || cond.Contains("drizzle") || cond.Contains("storm");
                SpotlightWeatherAdviceBtn.Content = wet
                    ? $"{wx.Temperature:0}{wx.TempUnitSymbol} {wx.Condition} · Umbrella advised ↗"
                    : $"{wx.Temperature:0}{wx.TempUnitSymbol} {wx.Condition} · {wx.CityName} ↗";
            }
        }
        catch { }

        // 7. Cross-Domain Pulse Summary
        var readyStr = readiness.HasValue ? $"{readiness.Value}" : "--";
        var sleepStr = sleepHrs > 0 ? $"{sleepHrs:0.0}h" : "--";
        PulseHeadlineText.Text = readiness switch
        {
            >= 80 => $"Strong Readiness ({readyStr}) — ideal for deep focus",
            >= 60 => $"Balanced Readiness ({readyStr}) — steady pace today",
            not null => $"Recovery Priority ({readyStr}) — protect energy",
            _ => "Live Cross-Domain Pulse"
        };
        PulseBodyText.Text = $"Steps {steps:N0} · Sleep {sleepStr} · Water {waterMl / 1000.0:0.0}/{targetMl / 1000.0:0.0}L · " +
                             (smokes <= 0 ? "Smoke-Free Today!" : $"{smokes:0} smokes logged") +
                             (topPills.Count > 0 ? $" · Next focus: {topPills[0]}." : " · Focus streams clear.");
    }

    private void UpdateSpotlightNewsFromStore()
    {
        try
        {
            var item = _newsStore.TopHeadline;
            if (item == null) return;
            SpotlightNewsSource.Text = LinuxNewsStore.SanitizePublicationName(item.PublicationName, null, item.Link);
            SpotlightNewsTitle.Text = item.Title ?? "Latest News";
        }
        catch { }
    }

    private static (string Title, string Range, int RecMl, string Rationale) GetCircadianHydrationSlot(int hour) => hour switch
    {
        >= 5 and < 10 => ("Morning Kickstart", "05:00–10:00", 300, "Rehydrate after sleep to jumpstart alertness and cortisol balance."),
        >= 10 and < 13 => ("Cognitive Focus Peak", "10:00–13:00", 250, "Maintain steady water intake for optimal deep-work concentration."),
        >= 13 and < 14 => ("Digestive Preparation", "13:00–14:00", 150, "Light pre-meal hydration supports digestion and satiety."),
        >= 14 and < 20 => ("Afternoon Energy Boost", "14:00–20:00", 300, "Counteract the afternoon dip before reaching for extra caffeine."),
        _ => ("Night Taper", "20:00–05:00", 150, "Small sips only to protect deep sleep continuity.")
    };

    private async Task HandlePrefabTopicAsync(PrefabTopic topic)
    {
        if (_selectedPrefabId == topic.Id)
        {
            ResetCoPilotToOverview();
            return;
        }

        _selectedPrefabId = topic.Id;
        BuildPrefabChips();
        _activeTurnRoute = topic.Route;
        var accent = Color.Parse(topic.Hex);

        string headline;
        string body;
        List<string> highlights = [];

        try
        {
            switch (topic.Id)
            {
                case "sleep_recovery":
                {
                    var hs = await _health.GetDailySummaryAsync(DateTime.Today, false);
                    var hrs = hs?.SleepAsleepS is > 0 ? hs.SleepAsleepS.Value / 3600.0 : 0;
                    var score = hs?.SleepScore;
                    var ready = hs?.Summary?.Readiness?.Score;
                    headline = score.HasValue ? $"Sleep Score {score:0} · Readiness {(ready.HasValue ? $"{ready:0}" : "--")}" : "Sleep & Recovery Pulse";
                    body = hrs > 0 ? $"You logged {hrs:0.0}h of asleep time last night." : "No sleep session recorded for today yet.";
                    if (hs?.HrvSdnn.HasValue == true) highlights.Add($"HRV: {hs.HrvSdnn:0} ms");
                    if (hs?.Rhr.HasValue == true) highlights.Add($"Resting HR: {hs.Rhr:0} bpm");
                    highlights.Add("Tap below for full hypnogram & stage breakdown.");
                    break;
                }
                case "circadian_hydration":
                {
                    var (cTitle, cRange, cMl, cRat) = GetCircadianHydrationSlot(DateTime.Now.Hour);
                    var logs = await _habits.GetLogsAsync("water", DateTime.Today);
                    var waterL = logs.Sum(l => string.Equals(l.Unit, "L", StringComparison.OrdinalIgnoreCase) ? l.Value * 1000.0 : l.Value) / 1000.0;
                    var goalL = Math.Max(0.5, LinuxSettingsService.Load().HabitsWaterTargetLiters);
                    var smokes = (await _habits.GetLogsAsync("smokes", DateTime.Today)).Sum(l => Math.Max(1.0, l.Value));
                    headline = $"{cTitle} ({cRange})";
                    body = $"{cRat} Current hydration: {waterL:0.0}/{goalL:0.0}L.";
                    highlights.Add($"Recommended sip now: +{cMl} ml water");
                    highlights.Add(smokes <= 0 ? "Smoke-Free Today! Keep the streak alive." : $"Smokes logged today: {smokes:0}");
                    break;
                }
                case "tonights_sky":
                {
                    var s = LinuxSettingsService.Load();
                    var lat = s.LastLatitude ?? 44.4323;
                    var lon = s.LastLongitude ?? 26.1063;
                    var wx = await _weather.GetWeatherForSavedOrDetectedAsync(false);
                    var bortle = _catalog.IsLoaded ? _catalog.GetBortleClass(lat, lon) : 5;
                    var cond = _astro.EvaluateStargazingConditions(lat, lon, DateTime.UtcNow, cloudCoverTotal: wx?.Clouds, bortleClass: bortle);
                    var moon = _astro.GetMoonPhase(DateTime.UtcNow, lat, lon);
                    headline = $"Sky Score {cond.Score}/100 ({cond.Quality})";
                    body = $"Moon: {moon.Description} ({moon.IlluminationPercent}% lit, age {moon.AgeDays:0.0}d). Bortle {bortle}.";
                    if (wx != null) highlights.Add($"Cloud cover: {wx.Clouds}% ({wx.Condition})");
                    highlights.Add(cond.BestWindowDescription ?? "Open Cosmos Observatory for planet azimuths & ISS passes.");
                    break;
                }
                case "urgent_focus":
                {
                    var streams = await _tagdos.GetStreamsAsync();
                    var pills = streams.SelectMany(s => s.Clusters).SelectMany(c => c.Pills).Where(p => !p.IsCompleted).Take(5).ToList();
                    headline = pills.Count > 0 ? $"{pills.Count}+ active focus pills ready" : "All focus streams clear!";
                    body = pills.Count > 0 ? "Top priorities across your TagDoS streams:" : "Zero pending tasks — ideal window for deep reflection or rest.";
                    highlights.AddRange(pills.Select(p => p.Text));
                    break;
                }
                case "stress_reset":
                {
                    var hs = await _health.GetDailySummaryAsync(DateTime.Today, false);
                    var st = hs?.StressAvg;
                    headline = st.HasValue ? $"Stress Level: {st} / 100" : "Autonomic Reset Guide";
                    body = "Try 4 cycles of physiological sigh or 4-7-8 breathing to lower sympathetic tone within 2 minutes.";
                    if (hs?.HrvSdnn.HasValue == true) highlights.Add($"HRV: {hs.HrvSdnn:0} ms · RHR: {(hs.Rhr.HasValue ? $"{hs.Rhr:0} bpm" : "--")}");
                    highlights.Add("Inhale 4s → Hold 4s → Exhale 6s (longer exhale activates vagal brake).");
                    break;
                }
                default:
                {
                    var ledger = await _finances.GetSmartLedgerAsync(false);
                    if (ledger != null && !string.IsNullOrWhiteSpace(ledger.LedgerText))
                    {
                        var parsed = SmartLedgerParser.Parse(ledger.LedgerText);
                        headline = $"Net Worth: {parsed.NetWorth:N0} RON ({parsed.NetWorthEUR:N0} EUR)";
                        body = $"Monthly Inflow {parsed.IncomingTotal:N0} RON vs Outflow {parsed.OutgoingTotal:N0} RON.";
                        highlights.Add($"Net cashflow: {(parsed.IncomingTotal - parsed.OutgoingTotal >= 0 ? "+" : "")}{parsed.IncomingTotal - parsed.OutgoingTotal:N0} RON");
                    }
                    else
                    {
                        headline = "Smart Ledger Snapshot";
                        body = "Open Finances Hub to review your ledger, budgets, and watchlist.";
                    }
                    break;
                }
            }
        }
        catch (Exception ex)
        {
            headline = topic.Label;
            body = $"Live summary unavailable: {ex.Message}";
        }

        ShowInlineTurn(topic.Question, headline, body, highlights, topic.PortalTitle, accent, "Live");
    }

    private void ShowInlineTurn(string question, string headline, string body, List<string> highlights, string portalTitle, Color accent, string badge)
    {
        DefaultPulseCard.IsVisible = false;
        InlineTurnHost.IsVisible = true;
        CoPilotResetBtn.IsVisible = true;

        TurnQuestionText.Text = question;
        TurnQuestionBubble.Background = new SolidColorBrush(Color.FromArgb(0x36, accent.R, accent.G, accent.B));
        TurnQuestionBubble.BorderBrush = new SolidColorBrush(Color.FromArgb(0x70, accent.R, accent.G, accent.B));

        TurnAnswerCard.BorderBrush = new SolidColorBrush(Color.FromArgb(0x55, accent.R, accent.G, accent.B));
        TurnHeadlineText.Text = headline;
        TurnBodyText.Text = body;
        CoPilotEngineBadge.Text = badge;

        TurnHighlightsPanel.Children.Clear();
        foreach (var h in highlights.Where(x => !string.IsNullOrWhiteSpace(x)))
        {
            TurnHighlightsPanel.Children.Add(new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 7,
                Children =
                {
                    new Border { Width = 5, Height = 5, CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(accent), VerticalAlignment = VerticalAlignment.Center },
                    new TextBlock { Text = h, FontSize = 11.5, Foreground = new SolidColorBrush(Color.Parse("#CCFFFFFF")), TextWrapping = TextWrapping.Wrap }
                }
            });
        }

        TurnPortalBtn.Content = portalTitle;
        TurnPortalBtn.Background = new SolidColorBrush(accent);
    }

    private void ResetCoPilotToOverview()
    {
        _selectedPrefabId = null;
        InlineTurnHost.IsVisible = false;
        DefaultPulseCard.IsVisible = true;
        CoPilotResetBtn.IsVisible = false;
        BuildPrefabChips();
    }

    private void OnResetCoPilotClick(object? sender, RoutedEventArgs e) => ResetCoPilotToOverview();
    private void OnOpenBriefingClick(object? sender, RoutedEventArgs e) => OpenBriefingRequested?.Invoke();
    private void OnTurnPortalClick(object? sender, RoutedEventArgs e) => NavigateRequested?.Invoke(_activeTurnRoute);

    private void OnCoPilotKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { OnCoPilotAskClick(sender, e); e.Handled = true; }
    }

    private void OnCoPilotAskClick(object? sender, RoutedEventArgs e)
    {
        var q = CoPilotInputBox.Text?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(q)) return;
        CoPilotInputBox.Text = "";
        _ = AskCustomCoPilotAsync(q);
    }

    private async Task AskCustomCoPilotAsync(string prompt)
    {
        if (_coPilotBusy) return;
        _coPilotBusy = true;
        CoPilotAskBtn.IsEnabled = false;
        _selectedPrefabId = null;
        BuildPrefabChips();
        _activeTurnRoute = "dashboard";

        try
        {
            var waterL = (await _habits.GetLogsAsync("water", DateTime.Today))
                .Sum(l => string.Equals(l.Unit, "L", StringComparison.OrdinalIgnoreCase) ? l.Value * 1000.0 : l.Value) / 1000.0;
            var smokes = (await _habits.GetLogsAsync("smokes", DateTime.Today)).Sum(l => Math.Max(1.0, l.Value));
            var targetL = Math.Max(0.5, LinuxSettingsService.Load().HabitsWaterTargetLiters);
            var hs = await _health.GetDailySummaryAsync(DateTime.Today, forceRefresh: false);
            var events = await _calendar.GetEventsForDayAsync(DateTime.Today);
            var streams = await _tagdos.GetStreamsAsync();
            var pills = streams.FirstOrDefault()?.Clusters.SelectMany(c => c.Pills).Where(p => !p.IsCompleted).Take(3).Select(p => p.Text).ToList() ?? [];

            var context = $"Time: {DateTime.Now:HH:mm}. Hydration: {waterL:0.0}L/{targetL:0.0}L. Smokes today: {smokes:0}. " +
                          $"Sleep score: {hs?.SleepScore?.ToString() ?? "--"}. Stress: {hs?.StressAvg?.ToString() ?? "--"}. " +
                          $"Calendar events: {events.Count} ({string.Join(", ", events.Take(2).Select(e => e.Title))}). " +
                          $"Top TagDoS: {(pills.Count > 0 ? string.Join(" | ", pills) : "all clear")}.";

            string answer;
            string badge = "On-Device";
            var enriched = await _localAi.GenerateBriefingEnrichmentAsync(
                "You are DayOne Co-Pilot. Answer concisely in 2-3 friendly sentences using ONLY the provided user metrics.",
                $"Context: {context}\nQuestion: {prompt}");
            if (enriched.HasValue && !string.IsNullOrWhiteSpace(enriched.Value.Text))
            {
                answer = enriched.Value.Text;
                badge = enriched.Value.EngineBadge;
            }
            else
            {
                answer = $"Hydration: {waterL:0.0}/{targetL:0.0}L · {(smokes <= 0 ? "Smoke-Free Today!" : $"{smokes:0} logged")} · " +
                         $"Events: {events.Count}. " +
                         (pills.Count > 0 ? $"Next priority: {pills[0]}." : "All focus tags are clear — great moment for deep work or rest.");
            }

            ShowInlineTurn(prompt, "Co-Pilot Synthesis", answer, pills.Take(2).ToList(), "Open Smart Briefing ↗", Color.Parse("#00E5FF"), badge);
            _activeTurnRoute = "dashboard";
        }
        catch (Exception ex)
        {
            ShowInlineTurn(prompt, "Co-Pilot Offline", $"Could not reach AI engine: {ex.Message}", [], "Open Dashboard ↗", Color.Parse("#FF9500"), "Offline");
        }
        finally
        {
            _coPilotBusy = false;
            CoPilotAskBtn.IsEnabled = true;
        }
    }

    private void OnHealthClick(object? sender, RoutedEventArgs e) => NavigateRequested?.Invoke("health");
    private void OnHealthSleepClick(object? sender, RoutedEventArgs e) => NavigateRequested?.Invoke("health/sleep");
    private void OnHabitsClick(object? sender, RoutedEventArgs e) => NavigateRequested?.Invoke("habits");
    private void OnHabitsWaterClick(object? sender, RoutedEventArgs e) => NavigateRequested?.Invoke("habits/water");
    private void OnTagdosClick(object? sender, RoutedEventArgs e) => NavigateRequested?.Invoke("tagdos");
    private void OnCalendarClick(object? sender, RoutedEventArgs e) => NavigateRequested?.Invoke("calendar");

    private async Task RefreshSpotlightAgendaAsync()
    {
        try
        {
            var items = await _calendar.GetUpcomingAgendaItemsAsync(maxItems: 3, daysAhead: 2);
            Dispatcher.UIThread.Post(() =>
            {
                SpotAgendaItemsPanel.Children.Clear();
                SpotAgendaEmptyText.IsVisible = items.Count == 0;
                SpotAgendaPillText.Text = items.Count > 0 ? $"{items.Count} NEXT" : "CALENDAR";
                SpotAgendaNextText.Text = items.Count > 0 ? items[0].CountdownLabel : "Clear today";
                foreach (var it in items)
                {
                    var accent = Color.TryParse(it.ColorHex, out var c) ? c : Color.Parse("#38BDF8");
                    var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 7 };
                    if (it.IsTodo)
                    {
                        var cb = new Button
                        {
                            Width = 15,
                            Height = 15,
                            Padding = new Thickness(0),
                            CornerRadius = new CornerRadius(7.5),
                            Background = Brushes.Transparent,
                            BorderBrush = new SolidColorBrush(accent),
                            BorderThickness = new Thickness(1.4),
                            VerticalAlignment = VerticalAlignment.Center
                        };
                        cb.Click += async (_, e) => { e.Handled = true; await _calendar.ToggleTodoCompletedAsync(it.Id); };
                        Grid.SetColumn(cb, 0); row.Children.Add(cb);
                    }
                    else
                    {
                        var dot = new Border { Width = 6, Height = 6, CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(accent), VerticalAlignment = VerticalAlignment.Center };
                        Grid.SetColumn(dot, 0); row.Children.Add(dot);
                    }
                    var title = new TextBlock
                    {
                        Text = it.Title,
                        FontSize = 11.5,
                        FontWeight = FontWeight.Medium,
                        Foreground = Brushes.White,
                        TextTrimming = TextTrimming.CharacterEllipsis
                    };
                    Grid.SetColumn(title, 1); row.Children.Add(title);
                    var time = new TextBlock
                    {
                        Text = it.IsAllDay ? it.CountdownLabel : it.TimeLabel.Split('–')[0],
                        FontSize = 10,
                        Foreground = new SolidColorBrush(it.IsNow ? Color.Parse("#FF9E98") : Color.Parse("#9FB3C8")),
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    Grid.SetColumn(time, 2); row.Children.Add(time);
                    SpotAgendaItemsPanel.Children.Add(row);
                }
            });
        }
        catch { }
    }
    private void OnFinancesClick(object? sender, RoutedEventArgs e) => NavigateRequested?.Invoke("finances");
    private void OnNewsClick(object? sender, RoutedEventArgs e) => NavigateRequested?.Invoke("news");
    private void OnWeatherClick(object? sender, RoutedEventArgs e) => NavigateRequested?.Invoke("weather");
    private void OnPositronClick(object? sender, RoutedEventArgs e) => NavigateRequested?.Invoke("positron");
    private void OnSettingsClick(object? sender, RoutedEventArgs e) => NavigateRequested?.Invoke("settings");
}
