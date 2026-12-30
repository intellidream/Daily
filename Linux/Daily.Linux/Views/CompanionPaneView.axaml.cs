using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Daily.Linux.Controls;
using Daily.Linux.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Daily.Linux.Views;

public partial class CompanionPaneView : UserControl
{
    private readonly LinuxCalendarService _calendar;
    private readonly LinuxSystemControlService _sysControl;
    private readonly DispatcherTimer _clockTimer;

    public event Action<string>? NavigateRequested;

    public CompanionPaneView()
    {
        InitializeComponent();
        _calendar = App.Services.GetRequiredService<LinuxCalendarService>();
        _sysControl = App.Services.GetRequiredService<LinuxSystemControlService>();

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
