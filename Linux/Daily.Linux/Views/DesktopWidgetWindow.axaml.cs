using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Daily.Linux.Services;

namespace Daily.Linux.Views;

/// <summary>
/// Frameless translucent draggable desktop widget for Linux (Phase 6):
/// supports 4 kinds: "glance" (330x178), "habits" (316x158), "weather_cosmos" (326x170), "tagdos" (326x196).
/// Serves solely from cached WidgetSnapshot (zero extra network egress).
/// Persists position via Window.PositionChanged (debounced) so BeginMoveDrag updates are reliably saved.
/// Supports LCARS body skinning and Loreen Veil shielding on TagDoS pills.
/// </summary>
public partial class DesktopWidgetWindow : Window
{
    public string WidgetKind { get; }
    private bool _locked;
    private AppUiSkin _skin = AppUiSkin.LiquidGlass;
    private LinuxWidgetSnapshot _lastSnapshot = new();
    private DispatcherTimer? _posSaveTimer;

    public event Action<string>? OpenRouteRequested;
    public event Action<string>? HideRequested;
    public event Action<string, int, int>? WidgetPositionChanged;
    public event Action? QuickWaterRequested;
    public event Action? QuickSmokeRequested;

    public DesktopWidgetWindow() : this("glance", 48, 72, false, false) { }

    public DesktopWidgetWindow(string kind, int x, int y, bool alwaysOnTop, bool locked)
    {
        InitializeComponent();
        WidgetKind = kind;
        _locked = locked;
        Topmost = alwaysOnTop;

        switch (kind)
        {
            case "habits":
                Width = 316; Height = 158;
                HeaderTitleText.Text = "HABITS & CRAVINGS";
                Title = "DayOne · Habits Widget";
                break;
            case "weather_cosmos":
                Width = 326; Height = 170;
                HeaderTitleText.Text = "WEATHER & COSMOS";
                Title = "DayOne · Weather & Cosmos";
                break;
            case "tagdos":
                Width = 326; Height = 196;
                HeaderTitleText.Text = "TAGDOS FOCUS";
                Title = "DayOne · TagDoS Widget";
                break;
            case "money":
                Width = 316; Height = 146;
                HeaderTitleText.Text = "MONEY & NET WORTH";
                Title = "DayOne · Money Widget";
                break;
            case "sleep":
                Width = 316; Height = 150;
                HeaderTitleText.Text = "SLEEP & READINESS";
                Title = "DayOne · Sleep Widget";
                break;
            case "stress":
                Width = 316; Height = 146;
                HeaderTitleText.Text = "STRESS & HRV";
                Title = "DayOne · Stress Widget";
                break;
            default:
                Width = 330; Height = 178;
                HeaderTitleText.Text = "DAYONE GLANCE";
                Title = "DayOne · Glance Widget";
                break;
        }

        Position = new PixelPoint(x, y);
        base.PositionChanged += OnNativePositionChanged;
        ApplySkin(AppUiSkin.LiquidGlass);
    }

    private void OnNativePositionChanged(object? sender, PixelPointEventArgs e)
    {
        if (_locked) return;
        _posSaveTimer ??= new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        _posSaveTimer.Stop();
        _posSaveTimer.Tick -= OnPosSaveTick;
        _posSaveTimer.Tick += OnPosSaveTick;
        _posSaveTimer.Start();
    }

    private void OnPosSaveTick(object? sender, EventArgs e)
    {
        _posSaveTimer?.Stop();
        if (!_locked)
            WidgetPositionChanged?.Invoke(WidgetKind, Position.X, Position.Y);
    }

    public void UpdateOptions(bool alwaysOnTop, bool locked)
    {
        Topmost = alwaysOnTop;
        _locked = locked;
    }

    public void ApplySkin(AppUiSkin skin)
    {
        _skin = skin;
        bool isLcars = skin.IsLcars();
        var lp = LcarsPalette.ForSkin(skin);
        if (isLcars)
        {
            WidgetShell.Background = new SolidColorBrush(Color.Parse("#EE000000"));
            WidgetShell.BorderBrush = new SolidColorBrush(lp.Primary);
            WidgetShell.BorderThickness = new Thickness(1.6);
            WidgetShell.CornerRadius = new CornerRadius(14);
            HeaderAccentDot.Background = new SolidColorBrush(lp.Primary);
            HeaderTitleText.Foreground = new SolidColorBrush(lp.Primary);
            HeaderTitleText.FontFamily = Application.Current?.Resources["LcarsFont"] as FontFamily ?? FontFamily.Default;
            HeaderTitleText.FontSize = 11.5;
        }
        else
        {
            WidgetShell.Background = new SolidColorBrush(Color.Parse("#DC0A1222"));
            WidgetShell.BorderBrush = new SolidColorBrush(Color.Parse("#3800E5FF"));
            WidgetShell.BorderThickness = new Thickness(1.1);
            WidgetShell.CornerRadius = new CornerRadius(20);
            var accentHex = WidgetKind switch
            {
                "habits" => "#00FFB2",
                "weather_cosmos" => "#FDE047",
                "tagdos" => "#AF52DE",
                "money" => "#00E676",
                "sleep" => "#4A9EFF",
                "stress" => "#A78BFA",
                _ => "#00E5FF"
            };
            var c = Color.TryParse(accentHex, out var parsed) ? parsed : Color.Parse("#00E5FF");
            HeaderAccentDot.Background = new SolidColorBrush(c);
            HeaderTitleText.Foreground = new SolidColorBrush(c);
            HeaderTitleText.FontFamily = FontFamily.Default;
            HeaderTitleText.FontSize = 9.5;
        }

        RenderSnapshot(_lastSnapshot);
    }

    public void RenderSnapshot(LinuxWidgetSnapshot snap)
    {
        _lastSnapshot = snap;
        Dispatcher.UIThread.Post(() =>
        {
            HeaderMetaText.Text = snap.UpdatedLocal;
            BodyHost.Content = WidgetKind switch
            {
                "habits" => BuildHabitsBody(snap),
                "weather_cosmos" => BuildWeatherCosmosBody(snap),
                "tagdos" => BuildTagdosBody(snap),
                "money" => BuildMoneyBody(snap),
                "sleep" => BuildSleepBody(snap),
                "stress" => BuildStressBody(snap),
                _ => BuildGlanceBody(snap)
            };
        });
    }

    private IBrush TileBg() => _skin.IsLcars()
        ? new SolidColorBrush(LcarsPalette.ForSkin(_skin).SurfaceElevated)
        : new SolidColorBrush(Color.Parse("#14FFFFFF"));

    private IBrush TileBorder() => _skin.IsLcars()
        ? new SolidColorBrush(LcarsPalette.ForSkin(_skin).Primary) { Opacity = 0.45 }
        : new SolidColorBrush(Color.Parse("#22FFFFFF"));

    private CornerRadius TileRadius() => _skin.IsLcars() ? new CornerRadius(9, 3, 3, 9) : new CornerRadius(11);

    private Control BuildGlanceBody(LinuxWidgetSnapshot s)
    {
        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,*"),
            RowDefinitions = new RowDefinitions("Auto,Auto"),
            ColumnSpacing = 8,
            RowSpacing = 8
        };

        var lp = LcarsPalette.ForSkin(_skin);
        var wxTile = MakeMiniTile("WEATHER", s.TempLabel, s.CityName, _skin.IsLcars() ? lp.Primary : Color.Parse("#00E5FF"));
        Grid.SetRow(wxTile, 0); Grid.SetColumn(wxTile, 0);

        var hlTile = MakeMiniTile("VITALS", s.StepsLabel, s.RhrLabel, _skin.IsLcars() ? lp.Highlight : Color.Parse("#FF2D55"));
        Grid.SetRow(hlTile, 0); Grid.SetColumn(hlTile, 1);

        var hTile = MakeMiniTile("HYDRATION", $"{s.WaterLiters:0.00} L", s.SmokesSummary, _skin.IsLcars() ? lp.Secondary : Color.Parse("#00FFB2"));
        Grid.SetRow(hTile, 1); Grid.SetColumn(hTile, 0);

        var mTile = MakeMiniTile("COSMOS", $"{s.MoonIllumPct}% lit", s.MoonDescription, _skin.IsLcars() ? lp.Accent : Color.Parse("#FDE047"));
        Grid.SetRow(mTile, 1); Grid.SetColumn(mTile, 1);

        grid.Children.Add(wxTile);
        grid.Children.Add(hlTile);
        grid.Children.Add(hTile);
        grid.Children.Add(mTile);
        return grid;
    }

    private Control BuildHabitsBody(LinuxWidgetSnapshot s)
    {
        var target = Math.Max(0.5, s.WaterTargetLiters);
        var pct = Math.Clamp(s.WaterLiters / target, 0, 1);
        var accent = _skin.IsLcars() ? LcarsPalette.ForSkin(_skin).Primary : Color.Parse("#00E5FF");

        var stack = new StackPanel { Spacing = 8, VerticalAlignment = VerticalAlignment.Center };

        var top = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        top.Children.Add(new TextBlock { Text = $"{s.WaterLiters:0.00} / {target:0.0} L", FontSize = 22, FontWeight = FontWeight.Bold, Foreground = Brushes.White });
        var pctTxt = new TextBlock { Text = $"{(int)Math.Round(pct * 100)}%", FontSize = 13, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(accent), VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(pctTxt, 1);
        top.Children.Add(pctTxt);
        stack.Children.Add(top);

        var barTrack = new Border
        {
            Height = 7,
            CornerRadius = new CornerRadius(4),
            Background = new SolidColorBrush(Color.Parse("#22FFFFFF")),
            ClipToBounds = true,
            Child = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Left,
                Width = Math.Max(6, pct * Math.Max(120, Width - 38)),
                CornerRadius = new CornerRadius(4),
                Background = new SolidColorBrush(accent)
            }
        };
        stack.Children.Add(barTrack);

        var bottom = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"), ColumnSpacing = 6 };
        bottom.Children.Add(new TextBlock
        {
            Text = s.SmokesSummary,
            FontSize = 11.5,
            FontWeight = FontWeight.SemiBold,
            Foreground = new SolidColorBrush(Color.Parse(s.SmokesCount == 0 ? "#00FFB2" : "#FFCC80")),
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        });

        var wBtn = new Button
        {
            Content = "+250ml",
            CornerRadius = new CornerRadius(_skin.IsLcars() ? 6 : 10),
            Padding = new Thickness(9, 4),
            FontSize = 10.5,
            FontWeight = FontWeight.Bold,
            Background = new SolidColorBrush(accent) { Opacity = 0.25 },
            BorderBrush = new SolidColorBrush(accent) { Opacity = 0.65 },
            BorderThickness = new Thickness(1),
            Foreground = Brushes.White
        };
        wBtn.Click += (_, _) => QuickWaterRequested?.Invoke();
        Grid.SetColumn(wBtn, 1);
        bottom.Children.Add(wBtn);

        var sBtn = new Button
        {
            Content = "+1",
            CornerRadius = new CornerRadius(_skin.IsLcars() ? 6 : 10),
            Padding = new Thickness(9, 4),
            FontSize = 10.5,
            FontWeight = FontWeight.Bold,
            Background = new SolidColorBrush(Color.Parse("#2CFF453A")),
            BorderBrush = new SolidColorBrush(Color.Parse("#66FF453A")),
            BorderThickness = new Thickness(1),
            Foreground = new SolidColorBrush(Color.Parse("#FFD1CE"))
        };
        sBtn.Click += (_, _) => QuickSmokeRequested?.Invoke();
        Grid.SetColumn(sBtn, 2);
        bottom.Children.Add(sBtn);

        stack.Children.Add(bottom);
        return stack;
    }

    private Control BuildWeatherCosmosBody(LinuxWidgetSnapshot s)
    {
        var lp = LcarsPalette.ForSkin(_skin);
        var moonColor = _skin.IsLcars() ? lp.Primary : Color.Parse("#FDE047");
        var stack = new StackPanel { Spacing = 8, VerticalAlignment = VerticalAlignment.Center };

        var row1 = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 12 };
        row1.Children.Add(new TextBlock { Text = s.TempLabel, FontSize = 38, FontWeight = FontWeight.Light, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center });
        var wxMeta = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        wxMeta.Children.Add(new TextBlock { Text = s.CityName, FontSize = 13.5, FontWeight = FontWeight.Bold, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis });
        wxMeta.Children.Add(new TextBlock { Text = s.WeatherCondition, FontSize = 11.5, Foreground = new SolidColorBrush(Color.Parse("#A8BDD3")) });
        Grid.SetColumn(wxMeta, 1);
        row1.Children.Add(wxMeta);
        stack.Children.Add(row1);

        var cosmosPill = new Border
        {
            CornerRadius = TileRadius(),
            Padding = new Thickness(10, 7),
            Background = TileBg(),
            BorderBrush = TileBorder(),
            BorderThickness = new Thickness(1),
            Child = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("*,Auto"),
                Children =
                {
                    new StackPanel
                    {
                        Spacing = 1,
                        Children =
                        {
                            new TextBlock { Text = "MOON PHASE", FontSize = 8.5, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(moonColor), LetterSpacing = 0.7 },
                            new TextBlock { Text = s.MoonDescription, FontSize = 12, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White }
                        }
                    },
                    SetCol(new TextBlock { Text = $"{s.MoonIllumPct}%", FontSize = 16, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(moonColor), VerticalAlignment = VerticalAlignment.Center }, 1)
                }
            }
        };
        stack.Children.Add(cosmosPill);
        return stack;
    }

    private Control BuildTagdosBody(LinuxWidgetSnapshot s)
    {
        var stack = new StackPanel { Spacing = 6 };
        if (s.TopTagdos.Count == 0)
        {
            stack.Children.Add(new TextBlock
            {
                Text = "All tags clear ✨",
                FontSize = 14,
                FontWeight = FontWeight.SemiBold,
                Foreground = new SolidColorBrush(Color.Parse("#00FFB2")),
                Margin = new Thickness(0, 18, 0, 0)
            });
            stack.Children.Add(new TextBlock
            {
                Text = "Add tasks via DayOne or Glance quick entry.",
                FontSize = 11,
                Foreground = new SolidColorBrush(Color.Parse("#88A0B8"))
            });
            return stack;
        }

        var settings = LinuxSettingsService.Load();
        bool veiled = settings.IsLoreenVeilActive && settings.LoreenVeilApplyToTagdos;
        var veilFont = Application.Current?.Resources["LoreenFont"] as FontFamily;
        var accent = _skin.IsLcars() ? LcarsPalette.ForSkin(_skin).Primary : Color.Parse("#AF52DE");

        foreach (var pill in s.TopTagdos.Take(4))
        {
            var isFirst = ReferenceEquals(pill, s.TopTagdos[0]);
            var b = new Border
            {
                CornerRadius = new CornerRadius(_skin.IsLcars() ? 6 : 9),
                Padding = new Thickness(9, 5),
                Background = isFirst ? new SolidColorBrush(accent) { Opacity = 0.28 } : TileBg(),
                BorderBrush = isFirst ? new SolidColorBrush(accent) { Opacity = 0.7 } : TileBorder(),
                BorderThickness = new Thickness(1),
                Child = new TextBlock
                {
                    Text = pill,
                    FontSize = 11.5,
                    FontWeight = isFirst ? FontWeight.Bold : FontWeight.Medium,
                    FontFamily = (veiled && veilFont != null) ? veilFont : FontFamily.Default,
                    Foreground = Brushes.White,
                    TextTrimming = TextTrimming.CharacterEllipsis
                }
            };
            stack.Children.Add(b);
        }

        stack.Children.Add(new TextBlock
        {
            Text = $"{s.ActiveTagCount} active tag{(s.ActiveTagCount == 1 ? "" : "s")} in Stream 1",
            FontSize = 10,
            Foreground = new SolidColorBrush(Color.Parse("#88A0B8")),
            Margin = new Thickness(2, 2, 0, 0)
        });
        return stack;
    }

    private Control BuildMoneyBody(LinuxWidgetSnapshot s)
    {
        var accent = _skin.IsLcars() ? LcarsPalette.ForSkin(_skin).Primary : Color.Parse("#00E676");
        return new StackPanel
        {
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new TextBlock { Text = s.NetWorthRonLabel, FontSize = 26, FontWeight = FontWeight.Bold, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis },
                new Border
                {
                    CornerRadius = TileRadius(),
                    Padding = new Thickness(9, 5),
                    Background = TileBg(),
                    BorderBrush = TileBorder(),
                    BorderThickness = new Thickness(1),
                    HorizontalAlignment = HorizontalAlignment.Left,
                    Child = new TextBlock { Text = s.NetWorthEurLabel, FontSize = 12, FontWeight = FontWeight.SemiBold, Foreground = new SolidColorBrush(accent) }
                }
            }
        };
    }

    private Control BuildSleepBody(LinuxWidgetSnapshot s)
    {
        var lp = LcarsPalette.ForSkin(_skin);
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), ColumnSpacing = 8, VerticalAlignment = VerticalAlignment.Center };
        var dTile = MakeMiniTile("ASLEEP", s.SleepDurationLabel, $"Score {s.SleepScoreLabel}", _skin.IsLcars() ? lp.Primary : Color.Parse("#4A9EFF"));
        var rTile = MakeMiniTile("READINESS", s.ReadinessLabel, s.StepsLabel, _skin.IsLcars() ? lp.Secondary : Color.Parse("#00E676"));
        Grid.SetColumn(dTile, 0); Grid.SetColumn(rTile, 1);
        grid.Children.Add(dTile); grid.Children.Add(rTile);
        return grid;
    }

    private Control BuildStressBody(LinuxWidgetSnapshot s)
    {
        var lp = LcarsPalette.ForSkin(_skin);
        var col = _skin.IsLcars() ? lp.Primary : (s.StressBand == "Elevated" ? Color.Parse("#FF453A") : (s.StressBand == "Balanced" ? Color.Parse("#FBBF24") : Color.Parse("#A78BFA")));
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), ColumnSpacing = 8, VerticalAlignment = VerticalAlignment.Center };
        var sTile = MakeMiniTile("STRESS", s.StressLabel, s.StressBand, col);
        var hTile = MakeMiniTile("HRV SDNN", s.HrvLabel, s.RhrLabel, _skin.IsLcars() ? lp.Accent : Color.Parse("#00E5FF"));
        Grid.SetColumn(sTile, 0); Grid.SetColumn(hTile, 1);
        grid.Children.Add(sTile); grid.Children.Add(hTile);
        return grid;
    }

    private Border MakeMiniTile(string label, string value, string sub, Color ac)
    {
        return new Border
        {
            CornerRadius = TileRadius(),
            Padding = new Thickness(9, 7),
            Background = TileBg(),
            BorderBrush = TileBorder(),
            BorderThickness = new Thickness(1),
            Child = new StackPanel
            {
                Spacing = 1,
                Children =
                {
                    new TextBlock { Text = label, FontSize = 8.2, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(ac), LetterSpacing = 0.6 },
                    new TextBlock { Text = value, FontSize = 15, FontWeight = FontWeight.Bold, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis },
                    new TextBlock { Text = sub, FontSize = 9.8, Foreground = new SolidColorBrush(Color.Parse("#9FB3C8")), TextTrimming = TextTrimming.CharacterEllipsis }
                }
            }
        };
    }

    private void OnDragPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_locked) return;
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            BeginMoveDrag(e);
    }

    private void OnDragReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_locked) return;
        WidgetPositionChanged?.Invoke(WidgetKind, Position.X, Position.Y);
    }

    private void OnOpenClick(object? sender, RoutedEventArgs e)
    {
        var route = WidgetKind switch
        {
            "habits" => "habits",
            "weather_cosmos" => "weather",
            "tagdos" => "tagdos",
            "money" => "finances",
            "sleep" => "health",
            "stress" => "health",
            _ => "dashboard"
        };
        OpenRouteRequested?.Invoke(route);
    }

    private void OnCloseClick(object? sender, RoutedEventArgs e) => HideRequested?.Invoke(WidgetKind);

    private static Control SetCol(Control c, int col) { Grid.SetColumn(c, col); return c; }
}
