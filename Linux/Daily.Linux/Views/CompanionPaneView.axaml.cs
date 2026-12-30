using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Daily.Linux.Controls;
using Daily.Linux.Services;
using Daily.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Daily.Linux.Views;

public partial class CompanionPaneView : UserControl
{
    private readonly LinuxCalendarService _calendar;
    private readonly LinuxSystemControlService _sysControl;
    private readonly LinuxHealthService _health;
    private readonly IHabitsService _habits;
    private readonly ITagdosService _tagdos;
    private readonly LinuxLocalAiService _localAi;
    private readonly DispatcherTimer _clockTimer;
    private bool _coPilotBusy;

    public event Action<string>? NavigateRequested;

    public CompanionPaneView()
    {
        InitializeComponent();
        _calendar = App.Services.GetRequiredService<LinuxCalendarService>();
        _sysControl = App.Services.GetRequiredService<LinuxSystemControlService>();
        _health = App.Services.GetRequiredService<LinuxHealthService>();
        _habits = App.Services.GetRequiredService<IHabitsService>();
        _tagdos = App.Services.GetRequiredService<ITagdosService>();
        _localAi = App.Services.GetRequiredService<LinuxLocalAiService>();

        MountIcons();
        UpdateClock();

        _clockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        _clockTimer.Tick += (_, _) => { if (!App.IsPausedForPower) UpdateClock(); };
        _clockTimer.Start();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _clockTimer.Stop();
        base.OnDetachedFromVisualTree(e);
    }

    private void MountIcons()
    {
        EmblemIconHost.Child = VectorIcons.CreateFillIcon(VectorIcons.Sparkles, 20, new SolidColorBrush(Color.Parse("#00E5FF")));
        TileCosmosIcon.Child = VectorIcons.CreateFillIcon(VectorIcons.Moon, 18, new SolidColorBrush(Color.Parse("#FDE047")));
        TilePrismIcon.Child = VectorIcons.CreateStrokeIcon(VectorIcons.Prism, 18, new SolidColorBrush(Color.Parse("#38BDF8")));
        TilePoesisIcon.Child = VectorIcons.CreateStrokeIcon(VectorIcons.Poesis, 18, new SolidColorBrush(Color.Parse("#C084FC")));
        TileNewsIcon.Child = VectorIcons.CreateStrokeIcon(VectorIcons.News, 18, new SolidColorBrush(Color.Parse("#4A9EFF")));
        TileCalIcon.Child = VectorIcons.CreateStrokeIcon(VectorIcons.Calendar, 18, new SolidColorBrush(Color.Parse("#00E676")));
        TileWeatherIcon.Child = VectorIcons.CreateStrokeIcon(VectorIcons.Weather, 18, new SolidColorBrush(Color.Parse("#00E5FF")));
        TileOrbitIcon.Child = VectorIcons.CreateStrokeIcon(VectorIcons.Orbit, 18, new SolidColorBrush(Color.Parse("#38BDF8")));
        TilePositronIcon.Child = VectorIcons.CreateStrokeIcon(VectorIcons.Positron, 18, new SolidColorBrush(Color.Parse("#AF52DE")));
        TileSettingsIcon.Child = VectorIcons.CreateStrokeIcon(VectorIcons.Settings, 18, new SolidColorBrush(Color.Parse("#CBD5E1")));

        PrevBtn.Content = VectorIcons.CreateFillIcon(VectorIcons.SkipPrev, 13, Brushes.White);
        PlayBtn.Content = VectorIcons.CreateFillIcon(VectorIcons.Play, 14, new SolidColorBrush(Color.Parse("#00E5FF")));
        NextBtn.Content = VectorIcons.CreateFillIcon(VectorIcons.SkipNext, 13, Brushes.White);
    }

    private void UpdateClock()
    {
        TimeClockText.Text = DateTime.Now.ToString("HH:mm");
        StardateBadgeText.Text = $"STARDATE {LcarsStardate.NowString()}";
    }

    public void ApplySkin(AppUiSkin skin)
    {
        LiquidGlassCardStyle.ApplyTo(RecoveryCard, skin, 20, keepPadding: true);
        LiquidGlassCardStyle.ApplyTo(CoPilotCard, skin, 20, keepPadding: true);
        LiquidGlassCardStyle.ApplyTo(AgendaCard, skin, 20);
        LiquidGlassCardStyle.ApplyTo(MediaCard, skin, 20);
        bool isLcars = skin.IsLcars();
        var lp = LcarsPalette.ForSkin(skin);
        foreach (var child in StudioTilesGrid.Children.OfType<Button>())
        {
            if (isLcars)
            {
                child.Background = new SolidColorBrush(lp.SurfaceElevated);
                child.BorderBrush = new SolidColorBrush(lp.Primary) { Opacity = 0.55 };
                child.BorderThickness = new Thickness(1.2);
                child.CornerRadius = new CornerRadius(12, 4, 4, 12);
            }
            else
            {
                child.ClearValue(Button.BackgroundProperty);
                child.ClearValue(Button.BorderBrushProperty);
                child.ClearValue(Button.BorderThicknessProperty);
                child.ClearValue(Button.CornerRadiusProperty);
            }
        }
        UpdateClock();
    }

    public async Task RefreshAsync()
    {
        UpdateClock();
        try
        {
            var events = await _calendar.GetEventsForDayAsync(DateTime.Today);
            AgendaListPanel.Children.Clear();
            if (events.Count == 0)
            {
                AgendaListPanel.Children.Add(new TextBlock
                {
                    Text = "Clear schedule today — tap Calendar to plan an event.",
                    FontSize = 12,
                    Foreground = new SolidColorBrush(Color.Parse("#88FFFFFF"))
                });
            }
            else
            {
                foreach (var ev in events.Take(5))
                {
                    AgendaListPanel.Children.Add(new StackPanel
                    {
                        Orientation = Avalonia.Layout.Orientation.Horizontal,
                        Spacing = 10,
                        Children =
                        {
                            new TextBlock
                            {
                                Text = ev.IsAllDay ? "ALL DAY" : ev.Start.ToString("HH:mm"),
                                FontSize = 11,
                                FontWeight = FontWeight.Bold,
                                Foreground = new SolidColorBrush(Color.Parse("#00E5FF")),
                                Width = 54
                            },
                            new TextBlock { Text = ev.Title, FontSize = 12.5, Foreground = Brushes.White }
                        }
                    });
                }
            }
        }
        catch { }

        try
        {
            var hs = await _health.GetDailySummaryAsync(DateTime.Today, forceRefresh: false);
            var ready = hs?.Summary?.Readiness?.Score ?? hs?.SleepScore;
            if (ready.HasValue)
            {
                var rScore = (int)Math.Round((double)ready.Value);
                ReadinessRing.Progress = Math.Clamp(rScore / 100.0, 0, 1);
                ReadinessRingText.Text = $"{rScore}";
            }
            if (hs?.SleepAsleepS is > 0)
            {
                var hrs = hs.SleepAsleepS.Value / 3600.0;
                SleepRing.Progress = Math.Clamp(hrs / 8.0, 0, 1);
                SleepRingText.Text = $"{hrs:0.0}h";
            }
        }
        catch { }

        try
        {
            var goal = await _habits.GetGoalAsync("water");
            var logs = await _habits.GetLogsAsync("water", DateTime.Today);
            var waterMl = logs.Sum(l => string.Equals(l.Unit, "L", StringComparison.OrdinalIgnoreCase) ? l.Value * 1000.0 : l.Value);
            var targetMl = goal.TargetValue > 0
                ? (string.Equals(goal.Unit, "L", StringComparison.OrdinalIgnoreCase) ? goal.TargetValue * 1000.0 : goal.TargetValue)
                : LinuxSettingsService.Load().HabitsWaterTargetLiters * 1000.0;
            HydrationRing.Progress = Math.Clamp(waterMl / Math.Max(1, targetMl), 0, 1);
            HydrationRingText.Text = $"{waterMl / 1000.0:0.0}L";
        }
        catch { }

        try
        {
            var players = await _sysControl.GetActivePlayersAsync();
            var p = players.FirstOrDefault();
            NowPlayingText.Text = p != null && !string.IsNullOrWhiteSpace(p.Title)
                ? $"{p.Title} — {p.Artist}"
                : "No active MPRIS2 player";
            var audio = await _sysControl.GetAudioStateAsync();
            AudioStatusText.Text = $"{audio.Backend} · {(audio.IsMuted ? "Muted" : $"{audio.VolumePct}% volume")}";
        }
        catch { }
    }

    private void OnPromptFocusClick(object? sender, RoutedEventArgs e) => _ = AskCoPilotAsync("What should I focus on next today?");
    private void OnPromptRecoveryClick(object? sender, RoutedEventArgs e) => _ = AskCoPilotAsync("How are my recovery, sleep, and hydration looking?");
    private void OnPromptEveningClick(object? sender, RoutedEventArgs e) => _ = AskCoPilotAsync("Give me a short evening wind-down checklist for tonight.");

    private void OnCoPilotKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { OnCoPilotAskClick(sender, e); e.Handled = true; }
    }

    private void OnCoPilotAskClick(object? sender, RoutedEventArgs e)
    {
        var q = CoPilotInputBox.Text?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(q)) return;
        CoPilotInputBox.Text = "";
        _ = AskCoPilotAsync(q);
    }

    private async Task AskCoPilotAsync(string prompt)
    {
        if (_coPilotBusy) return;
        _coPilotBusy = true;
        CoPilotAskBtn.IsEnabled = false;

        if (CoPilotTurnsPanel.Children.Count == 1 && CoPilotTurnsPanel.Children[0] is TextBlock)
            CoPilotTurnsPanel.Children.Clear();

        AppendCoPilotBubble(prompt, isUser: true);
        try
        {
            var waterL = 0.0;
            var smokes = 0.0;
            try
            {
                var wLogs = await _habits.GetLogsAsync("water", DateTime.Today);
                waterL = wLogs.Sum(l => string.Equals(l.Unit, "L", StringComparison.OrdinalIgnoreCase) ? l.Value * 1000.0 : l.Value) / 1000.0;
                smokes = (await _habits.GetLogsAsync("smokes", DateTime.Today)).Sum(l => Math.Max(1.0, l.Value));
            }
            catch { }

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

            CoPilotEngineBadge.Text = badge;
            AppendCoPilotBubble(answer, isUser: false);
        }
        catch (Exception ex)
        {
            AppendCoPilotBubble($"Offline fallback: {ex.Message}", isUser: false);
        }
        finally
        {
            _coPilotBusy = false;
            CoPilotAskBtn.IsEnabled = true;
            CoPilotScroll.ScrollToEnd();
        }
    }

    private void AppendCoPilotBubble(string text, bool isUser)
    {
        CoPilotTurnsPanel.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(11),
            Padding = new Thickness(10, 7),
            HorizontalAlignment = isUser ? Avalonia.Layout.HorizontalAlignment.Right : Avalonia.Layout.HorizontalAlignment.Left,
            MaxWidth = 520,
            Background = new SolidColorBrush(Color.Parse(isUser ? "#2E00E5FF" : "#14FFFFFF")),
            BorderBrush = new SolidColorBrush(Color.Parse(isUser ? "#5500E5FF" : "#20FFFFFF")),
            BorderThickness = new Thickness(1),
            Child = new TextBlock
            {
                Text = text,
                FontSize = 11.5,
                Foreground = Brushes.White,
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 17
            }
        });
    }

    private async void OnPrevClick(object? sender, RoutedEventArgs e) { await _sysControl.SendMediaCommandAsync("prev"); await RefreshAsync(); }
    private async void OnPlayPauseClick(object? sender, RoutedEventArgs e) { await _sysControl.SendMediaCommandAsync("playpause"); await RefreshAsync(); }
    private async void OnNextClick(object? sender, RoutedEventArgs e) { await _sysControl.SendMediaCommandAsync("next"); await RefreshAsync(); }

    private void OnCosmosClick(object? sender, RoutedEventArgs e) => NavigateRequested?.Invoke("cosmos");
    private void OnPrismClick(object? sender, RoutedEventArgs e) => NavigateRequested?.Invoke("prism");
    private void OnPoesisClick(object? sender, RoutedEventArgs e) => NavigateRequested?.Invoke("poesis");
    private void OnNewsClick(object? sender, RoutedEventArgs e) => NavigateRequested?.Invoke("news");
    private void OnCalendarClick(object? sender, RoutedEventArgs e) => NavigateRequested?.Invoke("calendar");
    private void OnWeatherClick(object? sender, RoutedEventArgs e) => NavigateRequested?.Invoke("weather");
    private void OnOrbitClick(object? sender, RoutedEventArgs e) => NavigateRequested?.Invoke("orbit");
    private void OnPositronClick(object? sender, RoutedEventArgs e) => NavigateRequested?.Invoke("positron");
    private void OnSettingsClick(object? sender, RoutedEventArgs e) => NavigateRequested?.Invoke("settings");
}
