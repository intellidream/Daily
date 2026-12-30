using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Daily.Linux.Controls;
using Daily.Linux.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Daily.Linux.Views;

/// <summary>
/// Full-area macOS-parity Smart Briefing modal overlay with sequential card reveal,
/// word-by-word typewriter animation, luminous active border, and instant reveal on tap.
/// </summary>
public partial class SmartBriefingOverlayView : UserControl
{
    private readonly LinuxSmartBriefingService _service;
    private SmartBriefingRecord? _record;
    private DispatcherTimer? _typeTimer;
    private readonly List<(Border Card, TextBlock Body, string[] Words, string FullText, string AccentHex)> _renderedCards = [];
    private int _cardIdx;
    private int _wordIdx;
    private bool _finished;
    private AppUiSkin _skin = AppUiSkin.LiquidGlass;

    public event Action? Closed;
    public event Action<string, string>? SaveToPoesisRequested;
    public event Action<string, string>? SendToTagdosRequested;

    public SmartBriefingOverlayView()
    {
        InitializeComponent();
        _service = App.Services.GetRequiredService<LinuxSmartBriefingService>();
        SparkleIconHost.Content = VectorIcons.CreateFillIcon(VectorIcons.Sparkles, 15, new SolidColorBrush(Color.Parse("#00E5FF")));
        RefreshBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Refresh, 14, Brushes.White, 1.9);
    }

    public void ApplySkin(AppUiSkin skin)
    {
        _skin = skin;
        bool isLcars = skin.IsLcars();
        var lp = LcarsPalette.ForSkin(skin);
        LcarsRule.IsVisible = isLcars;
        AuroraTopLeft.IsVisible = !isLcars;
        AuroraBottomRight.IsVisible = !isLcars;
        RootBackdrop.Background = new SolidColorBrush(isLcars ? Colors.Black : Color.Parse("#F0060B18"));
        if (isLcars)
        {
            LcarsBadge.Background = new SolidColorBrush(lp.Primary);
            LcarsBar.Background = new SolidColorBrush(lp.Accent);
            LcarsRuleText.Text = $"CAPTAIN'S LOG // {LcarsStardate.NowString()}";
        }
    }

    public async Task PresentAsync(bool forceRefresh = false)
    {
        _typeTimer?.Stop();
        IsVisible = true;
        LoadingCard.IsVisible = true;
        HintText.Text = "Tap anywhere to reveal instantly";
        HintText.IsVisible = true;
        CardsPanel.Children.Clear();
        CardsPanel.Children.Add(LoadingCard);
        _renderedCards.Clear();
        _finished = false;
        _cardIdx = 0;
        _wordIdx = 0;

        var rec = await _service.GetOrGenerateBriefingAsync(forceRefresh);
        _record = rec;
        GreetingText.Text = rec.Greeting;
        EngineBadgeText.Text = rec.EngineBadge;
        PrimaryCtaBtn.Content = LinuxSmartBriefingService.CtaLabel(rec.Slot);
        if (rec.Slot == BriefingSlot.Morning)
            _service.MarkMorningBriefingPresented();

        CardsPanel.Children.Clear();
        for (int i = 0; i < rec.Cards.Count; i++)
        {
            var c = rec.Cards[i];
            var accent = Color.TryParse(c.AccentHex, out var ac) ? ac : Color.Parse("#00E5FF");
            var words = c.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries);

            var bodyTxt = new TextBlock
            {
                Text = "",
                FontSize = 14,
                Foreground = new SolidColorBrush(Color.Parse("#EAF2FA")),
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 22
            };

            var card = new Border
            {
                CornerRadius = new CornerRadius(18),
                Padding = new Thickness(18, 15),
                Background = new SolidColorBrush(Color.Parse("#C90C1426")),
                BorderBrush = new SolidColorBrush(i == 0 ? accent : Color.Parse("#24FFFFFF")),
                BorderThickness = new Thickness(i == 0 ? 1.5 : 1),
                IsVisible = i == 0,
                Child = new StackPanel
                {
                    Spacing = 7,
                    Children =
                    {
                        new Grid
                        {
                            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
                            Children =
                            {
                                new StackPanel
                                {
                                    Spacing = 1,
                                    Children =
                                    {
                                        new TextBlock { Text = c.Category, FontSize = 10, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(accent), LetterSpacing = 0.8 },
                                        new TextBlock { Text = c.Title, FontSize = 16, FontWeight = FontWeight.Bold, Foreground = Brushes.White }
                                    }
                                },
                                SetCol(new Border
                                {
                                    CornerRadius = new CornerRadius(9),
                                    Padding = new Thickness(9, 3),
                                    Background = new SolidColorBrush(accent) { Opacity = 0.18 },
                                    BorderBrush = new SolidColorBrush(accent) { Opacity = 0.45 },
                                    BorderThickness = new Thickness(1),
                                    VerticalAlignment = VerticalAlignment.Center,
                                    Child = new TextBlock { Text = c.MetricPill, FontSize = 11, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(accent) }
                                }, 1)
                            }
                        },
                        bodyTxt
                    }
                }
            };

            _renderedCards.Add((card, bodyTxt, words, c.Text, c.AccentHex));
            CardsPanel.Children.Add(card);
        }

        _typeTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(36) };
        _typeTimer.Tick += OnTypeTick;
        _typeTimer.Start();
    }

    private void OnTypeTick(object? sender, EventArgs e)
    {
        if (_finished || _cardIdx >= _renderedCards.Count)
        {
            CompleteInstantly();
            return;
        }

        var (card, body, words, fullText, _) = _renderedCards[_cardIdx];
        card.IsVisible = true;
        _wordIdx += 2;
        if (_wordIdx >= words.Length)
        {
            body.Text = fullText;
            card.BorderBrush = new SolidColorBrush(Color.Parse("#24FFFFFF"));
            card.BorderThickness = new Thickness(1);
            _cardIdx++;
            _wordIdx = 0;
            if (_cardIdx < _renderedCards.Count)
            {
                var next = _renderedCards[_cardIdx];
                next.Card.IsVisible = true;
                next.Card.BorderBrush = new SolidColorBrush(Color.Parse(next.AccentHex));
                next.Card.BorderThickness = new Thickness(1.5);
                BriefingScroll.ScrollToEnd();
            }
            else
            {
                CompleteInstantly();
            }
        }
        else
        {
            body.Text = string.Join(' ', words.Take(_wordIdx));
        }
    }

    private void CompleteInstantly()
    {
        _finished = true;
        _typeTimer?.Stop();
        HintText.IsVisible = false;
        foreach (var (card, body, _, fullText, _) in _renderedCards)
        {
            card.IsVisible = true;
            body.Text = fullText;
            card.BorderBrush = new SolidColorBrush(Color.Parse("#26FFFFFF"));
            card.BorderThickness = new Thickness(1);
        }
    }

    private void OnBackdropPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!_finished) CompleteInstantly();
    }

    private async void OnRefreshClick(object? sender, RoutedEventArgs e)
    {
        try { await PresentAsync(forceRefresh: true); }
        catch (Exception ex) { HintText.IsVisible = true; HintText.Text = $"Refresh failed: {ex.Message}"; }
    }

    public void Dismiss()
    {
        _typeTimer?.Stop();
        IsVisible = false;
        Closed?.Invoke();
    }

    private void OnCloseClick(object? sender, RoutedEventArgs e) => Dismiss();

    private async void OnCopyClick(object? sender, RoutedEventArgs e)
    {
        if (_record == null) return;
        try
        {
            var ok = await LinuxClipboardHelper.SetTextUtf8Async(TopLevel.GetTopLevel(this), _record.ToPlainMarkdown());
            HintText.IsVisible = true;
            HintText.Text = ok ? "Copied briefing to clipboard!" : "Clipboard unavailable.";
        }
        catch (Exception ex)
        {
            HintText.IsVisible = true;
            HintText.Text = $"Copy failed: {ex.Message}";
        }
    }

    private void OnSavePoesisClick(object? sender, RoutedEventArgs e)
    {
        if (_record == null) return;
        IsVisible = false;
        SaveToPoesisRequested?.Invoke($"{_record.Slot} Briefing · {_record.DateKey}", _record.ToPlainMarkdown());
    }

    private void OnSendTagdosClick(object? sender, RoutedEventArgs e)
    {
        if (_record == null) return;
        IsVisible = false;
        SendToTagdosRequested?.Invoke($"{_record.Slot} Briefing · {_record.DateKey}", _record.ToPlainMarkdown());
    }

    private static Control SetCol(Control c, int col) { Grid.SetColumn(c, col); return c; }
}
