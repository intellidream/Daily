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
    private readonly List<(Border Card, TextBlock Body, TextBlock Sizer, TextBlock Pill, string[] Words, string FullText, Color Accent)> _renderedCards = [];
    private CancellationTokenSource? _aiCts;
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
        _aiCts?.Cancel();
        _aiCts?.Dispose();
        _aiCts = new CancellationTokenSource();
        var ct = _aiCts.Token;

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

        // 1. Instant deterministic render (<100ms, never blocks on LLM timeout)
        var rec = await _service.BuildDeterministicBriefingAsync(forceRefresh, ct);
        if (ct.IsCancellationRequested) return;
        _record = rec;
        GreetingText.Text = rec.Greeting;
        EngineBadgeText.Text = rec.EngineBadge;
        PrimaryCtaBtn.Content = LinuxSmartBriefingService.CtaLabel(rec.Slot);
        if (rec.Slot == BriefingSlot.Morning)
            _service.MarkMorningBriefingPresented();

        bool isLcars = _skin.IsLcars();
        var lp = LcarsPalette.ForSkin(_skin);
        var lcarsFont = Application.Current?.Resources["LcarsFont"] as FontFamily ?? FontFamily.Default;
        Color[] lcarsCycle = [lp.Primary, lp.Accent, lp.Info];

        CardsPanel.Children.Clear();
        for (int i = 0; i < rec.Cards.Count; i++)
        {
            var c = rec.Cards[i];
            var accent = isLcars
                ? lcarsCycle[i % lcarsCycle.Length]
                : (Color.TryParse(c.AccentHex, out var ac) ? ac : Color.Parse("#00E5FF"));
            var words = c.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries);

            // Invisible layout-sizer TextBlock reserves exact final card height to prevent typing jitter
            var sizerTxt = new TextBlock
            {
                Text = c.Text,
                FontSize = 14,
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 22,
                Opacity = 0,
                IsHitTestVisible = false
            };

            var bodyTxt = new TextBlock
            {
                Text = "",
                FontSize = 14,
                Foreground = new SolidColorBrush(Color.Parse("#EAF2FA")),
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 22
            };

            var pillTxt = new TextBlock
            {
                Text = c.MetricPill,
                FontSize = 11,
                FontWeight = FontWeight.Bold,
                Foreground = isLcars ? Brushes.Black : new SolidColorBrush(accent)
            };

            var card = new Border
            {
                CornerRadius = isLcars ? new CornerRadius(16, 4, 4, 16) : new CornerRadius(18),
                Padding = new Thickness(18, 15),
                Background = new SolidColorBrush(isLcars ? Colors.Black : Color.Parse("#C90C1426")),
                BorderBrush = new SolidColorBrush(i == 0 ? accent : (isLcars ? accent : Color.Parse("#24FFFFFF"))),
                BorderThickness = isLcars
                    ? new Thickness(4, 1, 1, 1)
                    : new Thickness(i == 0 ? 1.5 : 1),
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
                                        new TextBlock
                                        {
                                            Text = isLcars ? c.Category.ToUpperInvariant() : c.Category,
                                            FontSize = isLcars ? 11 : 10,
                                            FontWeight = FontWeight.Bold,
                                            FontFamily = isLcars ? lcarsFont : FontFamily.Default,
                                            Foreground = new SolidColorBrush(accent),
                                            LetterSpacing = 0.8
                                        },
                                        new TextBlock
                                        {
                                            Text = isLcars ? c.Title.ToUpperInvariant() : c.Title,
                                            FontSize = 16,
                                            FontWeight = FontWeight.Bold,
                                            FontFamily = isLcars ? lcarsFont : FontFamily.Default,
                                            Foreground = Brushes.White
                                        }
                                    }
                                },
                                SetCol(new Border
                                {
                                    CornerRadius = new CornerRadius(isLcars ? 4 : 9),
                                    Padding = new Thickness(9, 3),
                                    Background = isLcars ? new SolidColorBrush(accent) : new SolidColorBrush(accent) { Opacity = 0.18 },
                                    BorderBrush = isLcars ? Brushes.Transparent : new SolidColorBrush(accent) { Opacity = 0.45 },
                                    BorderThickness = new Thickness(1),
                                    VerticalAlignment = VerticalAlignment.Center,
                                    Child = pillTxt
                                }, 1)
                            }
                        },
                        new Grid { Children = { sizerTxt, bodyTxt } }
                    }
                }
            };

            _renderedCards.Add((card, bodyTxt, sizerTxt, pillTxt, words, c.Text, accent));
            CardsPanel.Children.Add(card);
        }

        _typeTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(32) };
        _typeTimer.Tick += OnTypeTick;
        _typeTimer.Start();

        // 2. Async AI enrichment upgrades Executive Pulse card in place when Ollama/Gemini responds
        if (string.Equals(rec.EngineBadge, "On-Device Engine", StringComparison.Ordinal))
            _ = UpgradeWithAiAsync(rec, ct);
    }

    private async Task UpgradeWithAiAsync(SmartBriefingRecord rec, CancellationToken ct)
    {
        var enriched = await _service.TryEnrichBriefingAsync(rec, ct);
        if (enriched == null || ct.IsCancellationRequested || !IsVisible) return;
        Dispatcher.UIThread.Post(() =>
        {
            if (ct.IsCancellationRequested || !IsVisible || _renderedCards.Count == 0) return;
            var (text, badge) = enriched.Value;
            EngineBadgeText.Text = badge;
            var entry = _renderedCards[0];
            var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            _renderedCards[0] = (entry.Card, entry.Body, entry.Sizer, entry.Pill, words, text, entry.Accent);
            entry.Sizer.Text = text;
            entry.Pill.Text = badge;
            if (_finished || _cardIdx > 0)
                entry.Body.Text = text;
        });
    }

    private void OnTypeTick(object? sender, EventArgs e)
    {
        if (_finished || _cardIdx >= _renderedCards.Count)
        {
            CompleteInstantly();
            return;
        }

        var (card, body, _, _, words, fullText, _) = _renderedCards[_cardIdx];
        card.IsVisible = true;
        _wordIdx += 2;
        if (_wordIdx >= words.Length)
        {
            body.Text = fullText;
            if (!_skin.IsLcars())
            {
                card.BorderBrush = new SolidColorBrush(Color.Parse("#24FFFFFF"));
                card.BorderThickness = new Thickness(1);
            }
            _cardIdx++;
            _wordIdx = 0;
            if (_cardIdx < _renderedCards.Count)
            {
                var next = _renderedCards[_cardIdx];
                next.Card.IsVisible = true;
                next.Card.BorderBrush = new SolidColorBrush(next.Accent);
                if (!_skin.IsLcars())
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
        foreach (var (card, body, _, _, _, fullText, accent) in _renderedCards)
        {
            card.IsVisible = true;
            body.Text = fullText;
            if (!_skin.IsLcars())
            {
                card.BorderBrush = new SolidColorBrush(Color.Parse("#26FFFFFF"));
                card.BorderThickness = new Thickness(1);
            }
            else
            {
                card.BorderBrush = new SolidColorBrush(accent);
            }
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
        _aiCts?.Cancel();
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
