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
/// </summary>
public partial class DesktopWidgetWindow : Window
{
    public string WidgetKind { get; }
    private bool _locked;
    private AppUiSkin _skin = AppUiSkin.LiquidGlass;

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
            default:
                Width = 330; Height = 178;
                HeaderTitleText.Text = "DAYONE GLANCE";
                Title = "DayOne · Glance Widget";
                break;
        }

        Position = new PixelPoint(x, y);
        ApplySkin(AppUiSkin.LiquidGlass);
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
                _ => "#00E5FF"
            };
            var c = Color.TryParse(accentHex, out var parsed) ? parsed : Color.Parse("#00E5FF");
            HeaderAccentDot.Background = new SolidColorBrush(c);
            HeaderTitleText.Foreground = new SolidColorBrush(c);
            HeaderTitleText.FontFamily = FontFamily.Default;
            HeaderTitleText.FontSize = 9.5;
        }
    }

    public void RenderSnapshot(LinuxWidgetSnapshot snap)
    {
        Dispatcher.UIThread.Post(() =>
        {
            HeaderMetaText.Text = snap.UpdatedLocal;
            BodyHost.Content = WidgetKind switch
            {
                "habits" => BuildHabitsBody(snap),
                "weather_cosmos" => BuildWeatherCosmosBody(snap),
                "tagdos" => BuildTagdosBody(snap),
                _ => BuildGlanceBody(snap)
            };
        });
    }

    private Control BuildGlanceBody(LinuxWidgetSnapshot s)
    {
        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,*"),
            RowDefinitions = new RowDefinitions("Auto,Auto"),
            ColumnSpacing = 8,
            RowSpacing = 8
        };

        var wxTile = MakeMiniTile("WEATHER", $"{s.TempLabel}", s.CityName, "#00E5FF");
        Grid.SetRow(wxTile, 0); Grid.SetColumn(wxTile, 0);

        var hlTile = MakeMiniTile("VITALS", s.StepsLabel, s.RhrLabel, "#FF2D55");
        Grid.SetRow(hlTile, 0); Grid.SetColumn(hlTile, 1);

        var hTile = MakeMiniTile("HYDRATION", $"{s.WaterLiters:0.00} L", s.SmokesSummary, "#00FFB2");
        Grid.SetRow(hTile, 1); Grid.SetColumn(hTile, 0);

        var mTile = MakeMiniTile("COSMOS", $"{s.MoonIllumPct}% lit", s.MoonDescription, "#FDE047");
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

        var stack = new StackPanel { Spacing = 8, VerticalAlignment = VerticalAlignment.Center };

        var top = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        top.Children.Add(new TextBlock { Text = $"{s.WaterLiters:0.00} / {target:0.0} L", FontSize = 22, FontWeight = FontWeight.Bold, Foreground = Brushes.White });
        var pctTxt = new TextBlock { Text = $"{(int)Math.Round(pct * 100)}%", FontSize = 13, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse("#00E5FF")), VerticalAlignment = VerticalAlignment.Center };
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
                Width = Math.Max(6, pct * 278),
                CornerRadius = new CornerRadius(4),
                Background = new SolidColorBrush(Color.Parse("#00E5FF"))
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
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(9, 4),
            FontSize = 10.5,
            FontWeight = FontWeight.Bold,
            Background = new SolidColorBrush(Color.Parse("#2C00E5FF")),
            BorderBrush = new SolidColorBrush(Color.Parse("#6600E5FF")),
            BorderThickness = new Thickness(1),
            Foreground = Brushes.White
        };
        wBtn.Click += (_, _) => QuickWaterRequested?.Invoke();
        Grid.SetColumn(wBtn, 1);
        bottom.Children.Add(wBtn);

        var sBtn = new Button
        {
            Content = "+1",
            CornerRadius = new CornerRadius(10),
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
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(10, 7),
            Background = new SolidColorBrush(Color.Parse("#18FFFFFF")),
            BorderBrush = new SolidColorBrush(Color.Parse("#2AFFFFFF")),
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
                            new TextBlock { Text = "MOON PHASE", FontSize = 8.5, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse("#FDE047")), LetterSpacing = 0.7 },
                            new TextBlock { Text = s.MoonDescription, FontSize = 12, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White }
                        }
                    },
                    SetCol(new TextBlock { Text = $"{s.MoonIllumPct}%", FontSize = 16, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse("#FDE047")), VerticalAlignment = VerticalAlignment.Center }, 1)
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

        foreach (var pill in s.TopTagdos.Take(4))
        {
            var isFirst = ReferenceEquals(pill, s.TopTagdos[0]);
            var b = new Border
            {
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(9, 5),
                Background = new SolidColorBrush(Color.Parse(isFirst ? "#28AF52DE" : "#14FFFFFF")),
                BorderBrush = new SolidColorBrush(Color.Parse(isFirst ? "#66AF52DE" : "#22FFFFFF")),
                BorderThickness = new Thickness(1),
                Child = new TextBlock
                {
                    Text = pill,
                    FontSize = 11.5,
                    FontWeight = isFirst ? FontWeight.Bold : FontWeight.Medium,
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

    private static Border MakeMiniTile(string label, string value, string sub, string accentHex)
    {
        var ac = Color.TryParse(accentHex, out var c) ? c : Color.Parse("#00E5FF");
        return new Border
        {
            CornerRadius = new CornerRadius(11),
            Padding = new Thickness(9, 7),
            Background = new SolidColorBrush(Color.Parse("#14FFFFFF")),
            BorderBrush = new SolidColorBrush(Color.Parse("#22FFFFFF")),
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
            _ => "dashboard"
        };
        OpenRouteRequested?.Invoke(route);
    }

    private void OnCloseClick(object? sender, RoutedEventArgs e) => HideRequested?.Invoke(WidgetKind);

    private static Control SetCol(Control c, int col) { Grid.SetColumn(c, col); return c; }
}
