using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Daily.Linux.Controls;
using Daily.Linux.Services;

namespace Daily.Linux.Views;

public sealed record WidgetBuildResult(Control Body, string LcarsTitle, string? LcarsBadge, Color? LcarsBadgeColor);

public sealed record WidgetCallbacks(
    Action<string> OpenRoute,
    Action<double, string> QuickDrink,
    Action<string> QuickSmoke,
    Action<string, string> CompleteTagdo,
    Action<string> CompleteTodo);

/// <summary>
/// Rich, adaptive (Small / Medium / Large), interactive view builder for all 11 DayOne Linux
/// Desktop Widgets v2 — full parity with macOS WidgetKit &amp; WinUI 3 DesktopWidgetsHost.
/// </summary>
public static class DesktopWidgetViewBuilder
{
    public static (int Width, int Height) GetPresetDimensions(string size) => size switch
    {
        "Small" => (190, 190),
        "Large" => (376, 376),
        _ => (376, 190)
    };

    public static string InferSizePreset(double width, double height)
    {
        if (width < 275 && height < 275) return "Small";
        if (height >= 285) return "Large";
        return "Medium";
    }

    public static string GetDisplayName(string kind) => kind switch
    {
        "combined" => "Executive Brief",
        "bubbles" => "Hydration & Bubbles",
        "smokes" => "Smokes & Lungs",
        "tagdos" => "TagDoS Focus",
        "weather" => "Weather",
        "cosmos" => "Night Sky Cosmos",
        "money" => "Money & Net Worth",
        "readiness" => "Readiness",
        "sleep" => "Sleep",
        "stress" => "Stress & HRV",
        "poesis" => "Personal Log (Poesis)",
        "calendar" => "Agenda & Tasks",
        _ => "DayOne"
    };

    public static string GetRouteForKind(string kind) => kind switch
    {
        "bubbles" => "habits/water",
        "smokes" => "habits/smokes",
        "tagdos" => "tagdos",
        "weather" => "weather",
        "cosmos" => "cosmos",
        "money" => "finances",
        "readiness" => "health/readiness",
        "sleep" => "health/sleep",
        "stress" => "health/stress",
        "poesis" => "poesis",
        "calendar" => "calendar",
        _ => "dashboard"
    };

    public static WidgetBuildResult Build(
        string kind,
        string sizeKey,
        AppUiSkin skin,
        LinuxWidgetSnapshot s,
        WidgetCallbacks cb)
    {
        return kind switch
        {
            "bubbles" => BuildBubbles(sizeKey, skin, s, cb),
            "smokes" => BuildSmokes(sizeKey, skin, s, cb),
            "tagdos" => BuildTagdos(sizeKey, skin, s, cb),
            "weather" => BuildWeather(sizeKey, skin, s, cb),
            "cosmos" => BuildCosmos(sizeKey, skin, s, cb),
            "money" => BuildMoney(sizeKey, skin, s, cb),
            "readiness" => BuildReadiness(sizeKey, skin, s, cb),
            "sleep" => BuildSleep(sizeKey, skin, s, cb),
            "stress" => BuildStress(sizeKey, skin, s, cb),
            "poesis" => BuildPoesis(sizeKey, skin, s, cb),
            "calendar" => BuildCalendar(sizeKey, skin, s, cb),
            _ => BuildCombined(sizeKey, skin, s, cb)
        };
    }

    // ── Shared styling helpers ──────────────────────────────────────────────

    private static bool IsLcars(AppUiSkin skin) => skin.IsLcars();
    private static LcarsPalette Pal(AppUiSkin skin) => LcarsPalette.ForSkin(skin);
    private static FontFamily LcarsFont => LinuxWidgetLcarsChrome.GetLcarsFont();

    private static Color Accent(AppUiSkin skin, string glassHex)
    {
        if (IsLcars(skin)) return Pal(skin).Primary;
        return Color.Parse(glassHex);
    }

    private static IBrush TileBg(AppUiSkin skin, string tintHex = "#14FFFFFF")
        => IsLcars(skin) ? new SolidColorBrush(Color.Parse("#0B0E16")) : new SolidColorBrush(Color.Parse(tintHex));

    private static IBrush TileBorder(AppUiSkin skin, Color? accent = null)
        => IsLcars(skin)
            ? new SolidColorBrush(accent ?? Pal(skin).Primary) { Opacity = 0.45 }
            : new SolidColorBrush(Color.Parse("#22FFFFFF"));

    private static CornerRadius TileRadius(AppUiSkin skin, double glassR = 11)
        => IsLcars(skin) ? new CornerRadius(8, 3, 3, 8) : new CornerRadius(glassR);

    private static Control MakeHeader(AppUiSkin skin, string iconData, string title, string subtitle, Color accent, string? rightBadge = null, Color? rightBadgeColor = null)
    {
        // In LCARS mode, the outer LCARS vector frame bar already owns the title/badge
        if (IsLcars(skin))
            return new Border { Height = 0, IsVisible = false };

        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 8 };
        g.Children.Add(new Border
        {
            Width = 26,
            Height = 26,
            CornerRadius = new CornerRadius(13),
            Background = new SolidColorBrush(accent) { Opacity = 0.18 },
            BorderBrush = new SolidColorBrush(accent) { Opacity = 0.40 },
            BorderThickness = new Thickness(1),
            Child = VectorIcons.CreateStrokeIcon(iconData, 13, new SolidColorBrush(accent), 2.0)
        });
        var tStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 0 };
        tStack.Children.Add(new TextBlock { Text = title, FontSize = 12.5, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis });
        if (!string.IsNullOrWhiteSpace(subtitle))
            tStack.Children.Add(new TextBlock { Text = subtitle, FontSize = 9.5, Foreground = new SolidColorBrush(Color.Parse("#94A3B8")), TextTrimming = TextTrimming.CharacterEllipsis });
        Grid.SetColumn(tStack, 1);
        g.Children.Add(tStack);

        if (!string.IsNullOrWhiteSpace(rightBadge))
        {
            var bc = rightBadgeColor ?? accent;
            var pill = new Border
            {
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(7, 2),
                Background = new SolidColorBrush(bc) { Opacity = 0.18 },
                BorderBrush = new SolidColorBrush(bc) { Opacity = 0.42 },
                BorderThickness = new Thickness(1),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = rightBadge, FontSize = 10, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(bc) }
            };
            Grid.SetColumn(pill, 2);
            g.Children.Add(pill);
        }
        return g;
    }

    private static Button MakeChipButton(AppUiSkin skin, string label, Color color, Action onClick, double fontSize = 10.5, Thickness? pad = null)
    {
        var btn = new Button
        {
            Content = label,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Padding = pad ?? new Thickness(6, 4),
            CornerRadius = new CornerRadius(IsLcars(skin) ? 6 : 8),
            FontSize = fontSize,
            FontWeight = FontWeight.Bold,
            FontFamily = IsLcars(skin) ? LcarsFont : FontFamily.Default,
            Background = IsLcars(skin) ? new SolidColorBrush(color) { Opacity = 0.28 } : new SolidColorBrush(color) { Opacity = 0.18 },
            BorderBrush = new SolidColorBrush(color) { Opacity = IsLcars(skin) ? 0.85 : 0.48 },
            BorderThickness = new Thickness(1),
            Foreground = IsLcars(skin) ? Brushes.White : new SolidColorBrush(Color.FromRgb(
                (byte)Math.Min(255, color.R + 75),
                (byte)Math.Min(255, color.G + 75),
                (byte)Math.Min(255, color.B + 75))),
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        btn.Click += (_, _) => onClick();
        return btn;
    }

    private static Button MakeClickableTile(AppUiSkin skin, string label, string value, string sub, Color accent, Action onClick, bool compact = false)
    {
        var b = new Button
        {
            Padding = new Thickness(compact ? 7 : 10, compact ? 6 : 8),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Center,
            Background = TileBg(skin, $"#14{accent.R:X2}{accent.G:X2}{accent.B:X2}"),
            BorderBrush = TileBorder(skin, accent),
            BorderThickness = new Thickness(1),
            CornerRadius = TileRadius(skin, 11),
            Cursor = new Cursor(StandardCursorType.Hand),
            Content = new StackPanel
            {
                Spacing = 1,
                Children =
                {
                    new TextBlock
                    {
                        Text = IsLcars(skin) ? label.ToUpperInvariant() : label,
                        FontSize = compact ? 8.5 : 9,
                        FontWeight = FontWeight.Bold,
                        FontFamily = IsLcars(skin) ? LcarsFont : FontFamily.Default,
                        Foreground = new SolidColorBrush(accent),
                        LetterSpacing = 0.6,
                        TextTrimming = TextTrimming.CharacterEllipsis
                    },
                    new TextBlock
                    {
                        Text = value,
                        FontSize = compact ? 13 : 14.5,
                        FontWeight = FontWeight.Bold,
                        FontFamily = IsLcars(skin) ? LcarsFont : FontFamily.Default,
                        Foreground = Brushes.White,
                        TextTrimming = TextTrimming.CharacterEllipsis
                    },
                    new TextBlock
                    {
                        Text = sub,
                        FontSize = compact ? 8.5 : 9.5,
                        Foreground = new SolidColorBrush(Color.Parse("#94A3B8")),
                        TextTrimming = TextTrimming.CharacterEllipsis
                    }
                }
            }
        };
        b.Click += (_, _) => onClick();
        return b;
    }

    // ── 1. COMBINED (Executive Brief) ───────────────────────────────────────

    private static WidgetBuildResult BuildCombined(string size, AppUiSkin skin, LinuxWidgetSnapshot s, WidgetCallbacks cb)
    {
        var lp = Pal(skin);
        bool isSmall = size == "Small";
        bool isLarge = size == "Large";

        var matrix = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,*"),
            RowDefinitions = new RowDefinitions("*,*"),
            ColumnSpacing = isSmall ? 6 : 8,
            RowSpacing = isSmall ? 6 : 8
        };
        var t1 = MakeClickableTile(skin, "Hydration", $"{s.WaterLiters:0.0}L", $"of {s.WaterTargetLiters:0.0}L", IsLcars(skin) ? lp.Secondary : Color.Parse("#38BDF8"), () => cb.OpenRoute("habits/water"), isSmall);
        var t2 = MakeClickableTile(skin, "Smokes", s.SmokesCount == 0 ? "Free!" : $"{s.SmokesCount}/{s.SmokesGoal}", s.CravingFreeLabel, IsLcars(skin) ? lp.Highlight : Color.Parse("#FB7185"), () => cb.OpenRoute("habits/smokes"), isSmall);
        var t3 = MakeClickableTile(skin, "Net Worth", s.NetWorthRonLabel, s.NetWorthEurLabel, IsLcars(skin) ? lp.Primary : Color.Parse("#10B981"), () => cb.OpenRoute("finances"), isSmall);
        var t4 = MakeClickableTile(skin, "Recovery", s.ReadinessLabel, s.SleepDurationLabel, IsLcars(skin) ? lp.Accent : Color.Parse("#818CF8"), () => cb.OpenRoute("health/readiness"), isSmall);
        Grid.SetRow(t1, 0); Grid.SetColumn(t1, 0);
        Grid.SetRow(t2, 0); Grid.SetColumn(t2, 1);
        Grid.SetRow(t3, 1); Grid.SetColumn(t3, 0);
        Grid.SetRow(t4, 1); Grid.SetColumn(t4, 1);
        matrix.Children.Add(t1); matrix.Children.Add(t2); matrix.Children.Add(t3); matrix.Children.Add(t4);

        if (isSmall)
        {
            return new WidgetBuildResult(
                new Border { Padding = new Thickness(IsLcars(skin) ? 0 : 10), Child = matrix },
                "DAYONE", s.TempLabel, lp.Primary);
        }

        var root = new Grid
        {
            Margin = new Thickness(IsLcars(skin) ? 0 : 14, IsLcars(skin) ? 0 : 12, IsLcars(skin) ? 0 : 14, IsLcars(skin) ? 0 : 12),
            RowDefinitions = isLarge ? new RowDefinitions("Auto,*,Auto,Auto") : new RowDefinitions("Auto,*"),
            RowSpacing = isLarge ? 10 : 8
        };
        root.Children.Add(MakeHeader(skin, VectorIcons.Sparkles, "DayOne Executive Brief", $"{s.DateLabel} · {s.CityName}", Color.Parse("#00E5FF"), $"{s.TempLabel} · {s.WeatherCondition}"));
        Grid.SetRow(matrix, 1);
        root.Children.Add(matrix);

        if (isLarge)
        {
            // Top 3 TagDoS focus strip
            var tagStrip = new Border
            {
                CornerRadius = TileRadius(skin),
                Padding = new Thickness(10, 8),
                Background = TileBg(skin, "#12AF52DE"),
                BorderBrush = TileBorder(skin, Color.Parse("#AF52DE")),
                BorderThickness = new Thickness(1),
                Child = new StackPanel
                {
                    Spacing = 5,
                    Children =
                    {
                        new TextBlock
                        {
                            Text = $"FOCUS TAGDOS · {s.ActiveTagCount} ACTIVE",
                            FontSize = 9, FontWeight = FontWeight.Bold,
                            Foreground = new SolidColorBrush(IsLcars(skin) ? lp.Accent : Color.Parse("#C084FC")),
                            LetterSpacing = 0.7
                        },
                        BuildTagPillWrap(skin, s.TopTagdoItems.Take(4).ToList(), cb)
                    }
                }
            };
            Grid.SetRow(tagStrip, 2);
            root.Children.Add(tagStrip);

            // Mini Cosmos + Orbit footer strip
            var moonDisc = new MoonPhaseInspectorCanvas { Width = 28, Height = 28, VerticalAlignment = VerticalAlignment.Center };
            moonDisc.Update(s.MoonIlluminatedFraction, s.MoonIsWaxing, false);
            var bottomBar = new Border
            {
                CornerRadius = TileRadius(skin),
                Padding = new Thickness(10, 7),
                Background = TileBg(skin, "#14FDE047"),
                BorderBrush = TileBorder(skin, Color.Parse("#FDE047")),
                BorderThickness = new Thickness(1),
                Child = new Grid
                {
                    ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"),
                    ColumnSpacing = 10,
                    Children =
                    {
                        moonDisc,
                        SetCol(new StackPanel
                        {
                            VerticalAlignment = VerticalAlignment.Center,
                            Children =
                            {
                                new TextBlock { Text = $"{s.MoonDescription} ({s.MoonIllumPct}%)", FontSize = 11.5, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White },
                                new TextBlock { Text = $"{s.BortleLabel} · Sky {s.SkyScoreLabel}/100 · Orbit {s.OrbitOnlineCount} online", FontSize = 9.5, Foreground = new SolidColorBrush(Color.Parse("#94A3B8")) }
                            }
                        }, 1),
                        SetCol(new TextBlock { Text = s.TempLabel, FontSize = 16, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse("#38BDF8")), VerticalAlignment = VerticalAlignment.Center }, 2)
                    }
                }
            };
            Grid.SetRow(bottomBar, 3);
            root.Children.Add(bottomBar);
        }

        return new WidgetBuildResult(root, "DAYONE", s.TempLabel, lp.Primary);
    }

    // ── 2. BUBBLES (Hydration & Stratified Liquid Wave Orb) ─────────────────

    private static WidgetBuildResult BuildBubbles(string size, AppUiSkin skin, LinuxWidgetSnapshot s, WidgetCallbacks cb)
    {
        bool isSmall = size == "Small";
        bool isLarge = size == "Large";
        var totalMl = s.WaterLiters * 1000.0;
        var targetMl = Math.Max(500, s.WaterTargetMl);
        var pct = (int)Math.Round(Math.Clamp(totalMl / targetMl, 0, 1.5) * 100);
        var cyan = Accent(skin, "#00E5FF");
        var coffee = IsLcars(skin) ? Pal(skin).Primary : Color.Parse("#F59E0B");

        var strata = new List<HabitStratumInfo>();
        if (s.WaterMl > 0) strata.Add(new HabitStratumInfo("Water", s.WaterMl, "#00E5FF", "#0284C7", 0));
        if (s.TeaMl > 0) strata.Add(new HabitStratumInfo("Tea", s.TeaMl, "#84CC16", "#4D7C0F", 1));
        if (s.OtherDrinkMl > 0) strata.Add(new HabitStratumInfo("Other", s.OtherDrinkMl, "#38BDF8", "#6366F1", 2));
        if (s.CoffeeMl > 0) strata.Add(new HabitStratumInfo("Coffee", s.CoffeeMl, "#F59E0B", "#B45309", 3));

        var orb = new WaterProgressWaveCanvas
        {
            Width = isSmall ? 84 : (isLarge ? 132 : 84),
            Height = isSmall ? 84 : (isLarge ? 132 : 84),
            CurrentMl = totalMl,
            GoalMl = targetMl,
            Strata = strata,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };

        var actions = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*,*"), ColumnSpacing = 5 };
        actions.Children.Add(MakeChipButton(skin, "☕ 100", coffee, () => cb.QuickDrink(100, "Coffee"), isSmall ? 9.5 : 10.5));
        var b2 = MakeChipButton(skin, "150 ml", cyan, () => cb.QuickDrink(150, "Water"), isSmall ? 9.5 : 10.5);
        Grid.SetColumn(b2, 1); actions.Children.Add(b2);
        var b3 = MakeChipButton(skin, "300 ml", cyan, () => cb.QuickDrink(300, "Water"), isSmall ? 9.5 : 10.5);
        Grid.SetColumn(b3, 2); actions.Children.Add(b3);

        if (isSmall)
        {
            var g = new Grid
            {
                Margin = new Thickness(IsLcars(skin) ? 0 : 10),
                RowDefinitions = new RowDefinitions("Auto,*,Auto"),
                RowSpacing = 4
            };
            g.Children.Add(new TextBlock { Text = IsLcars(skin) ? "" : "Hydration", IsVisible = !IsLcars(skin), FontSize = 11.5, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White });
            var mid = new Grid { Children = { orb, new TextBlock { Text = $"{pct}%", FontSize = 15, FontWeight = FontWeight.Bold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } } };
            Grid.SetRow(mid, 1); g.Children.Add(mid);
            Grid.SetRow(actions, 2); g.Children.Add(actions);
            return new WidgetBuildResult(g, "BUBBLES", $"{pct}%", cyan);
        }

        var root = new Grid
        {
            Margin = new Thickness(IsLcars(skin) ? 0 : 14, IsLcars(skin) ? 0 : 12, IsLcars(skin) ? 0 : 14, IsLcars(skin) ? 0 : 12),
            RowDefinitions = isLarge ? new RowDefinitions("Auto,*,Auto,Auto") : new RowDefinitions("Auto,*,Auto"),
            RowSpacing = 8
        };
        root.Children.Add(MakeHeader(skin, VectorIcons.Drop, "Hydration & Bubbles", $"Goal: {targetMl:N0} ml", Color.Parse("#38BDF8"), $"{pct}%", cyan));

        var center = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 12, VerticalAlignment = VerticalAlignment.Center };
        center.Children.Add(orb);
        var stats = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Spacing = 6,
            Children =
            {
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 5,
                    Children =
                    {
                        new TextBlock { Text = $"{totalMl:N0}", FontSize = isLarge ? 30 : 22, FontWeight = FontWeight.Bold, Foreground = Brushes.White },
                        new TextBlock { Text = $"ml / {targetMl:N0}", FontSize = 11.5, Foreground = new SolidColorBrush(Color.Parse("#94A3B8")), VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 4) }
                    }
                },
                new WrapPanel
                {
                    Children =
                    {
                        MakeMiniPill($"💧 {s.WaterMl:0}ml", "#38BDF8"),
                        MakeMiniPill($"☕ {s.CoffeeMl:0}ml", "#FBBF24"),
                        MakeMiniPill($"🍵 {s.TeaMl:0}ml", "#84CC16")
                    }
                }
            }
        };
        Grid.SetColumn(stats, 1);
        center.Children.Add(stats);
        Grid.SetRow(center, 1);
        root.Children.Add(center);

        if (isLarge)
        {
            var chart = Build7DayBarChart(skin, s.Water7DayMl, s.Water7DayLabels, targetMl, cyan);
            Grid.SetRow(chart, 2);
            root.Children.Add(chart);
            Grid.SetRow(actions, 3);
        }
        else
        {
            Grid.SetRow(actions, 2);
        }
        root.Children.Add(actions);

        return new WidgetBuildResult(root, "BUBBLES", $"{pct}%", cyan);
    }

    // ── 3. SMOKES (Cravings & Anatomical Vector Lungs) ──────────────────────

    private static WidgetBuildResult BuildSmokes(string size, AppUiSkin skin, LinuxWidgetSnapshot s, WidgetCallbacks cb)
    {
        bool isSmall = size == "Small";
        bool isLarge = size == "Large";
        var rose = IsLcars(skin) ? Pal(skin).Highlight : Color.Parse("#FB7185");
        var cigCol = Color.Parse("#EF4444");
        var heatCol = Color.Parse("#3B82F6");

        var lungs = new SmokesLungsGaugeCanvas
        {
            Width = isSmall ? 68 : (isLarge ? 120 : 84),
            Height = isSmall ? 72 : (isLarge ? 126 : 86),
            CountToday = s.SmokesCount,
            BaselineCount = Math.Max(1, s.SmokesGoal),
            BadgeText = s.SmokesCount == 0 ? "FREE" : $"{s.SmokesCount}",
            BadgeColor = s.SmokesCount == 0 ? Color.Parse("#34D399") : rose,
            VerticalAlignment = VerticalAlignment.Center
        };

        var actions = new Grid { ColumnDefinitions = isSmall ? new ColumnDefinitions("*,*") : new ColumnDefinitions("*,*,*"), ColumnSpacing = 6 };
        actions.Children.Add(MakeChipButton(skin, "Cig", cigCol, () => cb.QuickSmoke("Cigarette"), isSmall ? 10 : 11));
        var hBtn = MakeChipButton(skin, "Heat", heatCol, () => cb.QuickSmoke("Heated Tobacco"), isSmall ? 10 : 11);
        Grid.SetColumn(hBtn, 1); actions.Children.Add(hBtn);
        if (!isSmall)
        {
            var brBtn = MakeChipButton(skin, "Breathe", Color.Parse("#10B981"), () => cb.OpenRoute("health/stress"), 11);
            Grid.SetColumn(brBtn, 2); actions.Children.Add(brBtn);
        }

        if (isSmall)
        {
            var g = new Grid
            {
                Margin = new Thickness(IsLcars(skin) ? 0 : 10),
                RowDefinitions = new RowDefinitions("Auto,*,Auto"),
                RowSpacing = 4
            };
            g.Children.Add(new TextBlock { Text = "Smokes", IsVisible = !IsLcars(skin), FontSize = 11.5, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White });
            var mid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 6, VerticalAlignment = VerticalAlignment.Center };
            mid.Children.Add(lungs);
            var st = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                Children =
                {
                    new TextBlock { Text = $"{s.SmokesCount}", FontSize = 22, FontWeight = FontWeight.Bold, Foreground = Brushes.White },
                    new TextBlock { Text = $"of {s.SmokesGoal}", FontSize = 9.5, Foreground = new SolidColorBrush(Color.Parse("#94A3B8")) },
                    new TextBlock { Text = s.CravingFreeLabel, FontSize = 8.5, Foreground = new SolidColorBrush(Color.Parse("#34D399")), TextWrapping = TextWrapping.Wrap }
                }
            };
            Grid.SetColumn(st, 1); mid.Children.Add(st);
            Grid.SetRow(mid, 1); g.Children.Add(mid);
            Grid.SetRow(actions, 2); g.Children.Add(actions);
            return new WidgetBuildResult(g, "SMOKES", $"{s.SmokesCount}/{s.SmokesGoal}", rose);
        }

        var root = new Grid
        {
            Margin = new Thickness(IsLcars(skin) ? 0 : 14, IsLcars(skin) ? 0 : 12, IsLcars(skin) ? 0 : 14, IsLcars(skin) ? 0 : 12),
            RowDefinitions = new RowDefinitions("Auto,*,Auto"),
            RowSpacing = 8
        };
        root.Children.Add(MakeHeader(skin, VectorIcons.Wind, "Smoke-Free & Lungs", s.CravingFreeLabel, rose, $"{s.SmokesCount} / {s.SmokesGoal}", rose));

        var center = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 12, VerticalAlignment = VerticalAlignment.Center };
        center.Children.Add(lungs);
        var pctLeft = Math.Max(0, 100 - (int)Math.Round(s.SmokesCount * 100.0 / Math.Max(1, s.SmokesGoal)));
        var stats = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Spacing = 6,
            Children =
            {
                new TextBlock
                {
                    Text = s.SmokesCount == 0 ? "Optimal lung recovery" : $"{pctLeft}% daily budget remaining",
                    FontSize = isLarge ? 16 : 12.5,
                    FontWeight = FontWeight.SemiBold,
                    Foreground = new SolidColorBrush(s.SmokesCount <= s.SmokesGoal * 0.5 ? Color.Parse("#34D399") : Color.Parse("#FBBF24"))
                },
                new WrapPanel
                {
                    Children =
                    {
                        MakeMiniPill($"Cigarettes: {s.CigCount}", "#FB7185"),
                        MakeMiniPill($"Heated: {s.HeatCount}", "#38BDF8")
                    }
                }
            }
        };
        if (isLarge)
        {
            stats.Children.Add(new TextBlock
            {
                Text = s.CravingFreeLabel,
                FontSize = 12,
                Foreground = new SolidColorBrush(Color.Parse("#CBD5E1"))
            });
            stats.Children.Add(new TextBlock
            {
                Text = "Pause 60s before the next urge — tap Breathe for guided cadence.",
                FontSize = 11,
                Foreground = new SolidColorBrush(Color.Parse("#94A3B8")),
                TextWrapping = TextWrapping.Wrap
            });
        }
        Grid.SetColumn(stats, 1); center.Children.Add(stats);
        Grid.SetRow(center, 1); root.Children.Add(center);
        Grid.SetRow(actions, 2); root.Children.Add(actions);

        return new WidgetBuildResult(root, "SMOKES", $"{s.SmokesCount}/{s.SmokesGoal}", rose);
    }

    // ── 4. TAGDOS (Interactive Focus Stack w/ Complete Buttons) ─────────────

    private static WidgetBuildResult BuildTagdos(string size, AppUiSkin skin, LinuxWidgetSnapshot s, WidgetCallbacks cb)
    {
        bool isSmall = size == "Small";
        bool isLarge = size == "Large";
        var purple = IsLcars(skin) ? Pal(skin).Accent : Color.Parse("#AF52DE");
        var settings = LinuxSettingsService.Load();
        bool veiled = settings.IsLoreenVeilActive && settings.LoreenVeilApplyToTagdos;
        var veilFont = Application.Current?.Resources["LoreenFont"] as FontFamily;

        var list = new StackPanel { Spacing = isSmall ? 5 : 6 };
        var maxItems = isSmall ? 3 : (isLarge ? 7 : 4);
        if (s.TopTagdoItems.Count == 0)
        {
            list.Children.Add(new TextBlock
            {
                Text = "All tags clear!",
                FontSize = 13.5, FontWeight = FontWeight.SemiBold,
                Foreground = new SolidColorBrush(Color.Parse("#34D399")),
                Margin = new Thickness(0, 12, 0, 0)
            });
        }
        else
        {
            foreach (var item in s.TopTagdoItems.Take(maxItems))
            {
                var c = Color.TryParse(item.HexColor, out var parsed) ? parsed : purple;
                var row = new Border
                {
                    CornerRadius = TileRadius(skin, 9),
                    Padding = new Thickness(8, isSmall ? 4 : 5),
                    Background = TileBg(skin, $"#14{c.R:X2}{c.G:X2}{c.B:X2}"),
                    BorderBrush = TileBorder(skin, c),
                    BorderThickness = new Thickness(1)
                };
                var rg = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 7 };
                rg.Children.Add(new Border
                {
                    Width = 6, Height = 6, CornerRadius = new CornerRadius(3),
                    Background = new SolidColorBrush(c), VerticalAlignment = VerticalAlignment.Center
                });
                var label = new TextBlock
                {
                    Text = item.Title,
                    FontSize = isSmall ? 10.5 : 11.5,
                    FontWeight = FontWeight.SemiBold,
                    FontFamily = veiled && veilFont != null ? veilFont : FontFamily.Default,
                    Foreground = Brushes.White,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    VerticalAlignment = VerticalAlignment.Center
                };
                Grid.SetColumn(label, 1); rg.Children.Add(label);

                var doneBtn = new Button
                {
                    Content = "✓",
                    Width = 20, Height = 20, Padding = new Thickness(0),
                    CornerRadius = new CornerRadius(10),
                    FontSize = 10, FontWeight = FontWeight.Bold,
                    Background = new SolidColorBrush(Color.Parse("#2200E676")),
                    BorderBrush = new SolidColorBrush(Color.Parse("#5500E676")),
                    BorderThickness = new Thickness(1),
                    Foreground = new SolidColorBrush(Color.Parse("#34D399")),
                    HorizontalContentAlignment = HorizontalAlignment.Center,
                    VerticalContentAlignment = VerticalAlignment.Center,
                    Cursor = new Cursor(StandardCursorType.Hand)
                };
                ToolTip.SetTip(doneBtn, $"Complete '{item.Title}'");
                var captured = item;
                doneBtn.Click += (_, _) => cb.CompleteTagdo(captured.StreamId, captured.Id);
                Grid.SetColumn(doneBtn, 2); rg.Children.Add(doneBtn);

                row.Child = rg;
                list.Children.Add(row);
            }
        }

        var root = new Grid
        {
            Margin = new Thickness(IsLcars(skin) ? 0 : (isSmall ? 10 : 14), IsLcars(skin) ? 0 : 12, IsLcars(skin) ? 0 : (isSmall ? 10 : 14), IsLcars(skin) ? 0 : 10),
            RowDefinitions = new RowDefinitions("Auto,*"),
            RowSpacing = 8
        };
        if (isSmall)
            root.Children.Add(new TextBlock { Text = $"TagDoS · {s.ActiveTagCount}", IsVisible = !IsLcars(skin), FontSize = 11.5, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White });
        else
            root.Children.Add(MakeHeader(skin, VectorIcons.Tagdos, "TagDoS Focus", "Tap ✓ to complete", purple, $"{s.ActiveTagCount} active", purple));

        Grid.SetRow(list, 1);
        root.Children.Add(list);
        return new WidgetBuildResult(root, "TAGDOS", $"{s.ActiveTagCount}", purple);
    }

    // ── 5. WEATHER ──────────────────────────────────────────────────────────

    private static WidgetBuildResult BuildWeather(string size, AppUiSkin skin, LinuxWidgetSnapshot s, WidgetCallbacks cb)
    {
        bool isSmall = size == "Small";
        bool isLarge = size == "Large";
        var sky = IsLcars(skin) ? Pal(skin).Primary : Color.Parse("#38BDF8");

        var root = new Grid
        {
            Margin = new Thickness(IsLcars(skin) ? 0 : (isSmall ? 12 : 14), IsLcars(skin) ? 0 : 12, IsLcars(skin) ? 0 : (isSmall ? 12 : 14), IsLcars(skin) ? 0 : 12),
            RowDefinitions = isLarge ? new RowDefinitions("Auto,*,Auto,Auto") : new RowDefinitions("Auto,*,Auto"),
            RowSpacing = 8
        };

        if (isSmall)
        {
            root.Children.Add(new TextBlock { Text = s.CityName, IsVisible = !IsLcars(skin), FontSize = 11.5, FontWeight = FontWeight.SemiBold, Foreground = new SolidColorBrush(Color.Parse("#CBD5E1")), TextTrimming = TextTrimming.CharacterEllipsis });
            var mid = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                Spacing = 2,
                Children =
                {
                    new TextBlock { Text = s.TempLabel, FontSize = 42, FontWeight = FontWeight.Light, Foreground = Brushes.White },
                    new TextBlock { Text = s.WeatherCondition, FontSize = 11.5, Foreground = new SolidColorBrush(sky), TextTrimming = TextTrimming.CharacterEllipsis }
                }
            };
            Grid.SetRow(mid, 1); root.Children.Add(mid);
            var ft = new TextBlock { Text = s.HighLowLabel, FontSize = 10, Foreground = new SolidColorBrush(Color.Parse("#94A3B8")) };
            Grid.SetRow(ft, 2); root.Children.Add(ft);
            return new WidgetBuildResult(root, "WEATHER", s.TempLabel, sky);
        }

        root.Children.Add(MakeHeader(skin, VectorIcons.Cloud, s.CityName, s.HighLowLabel, sky, s.FeelsLikeLabel, sky));
        var hero = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 14, VerticalAlignment = VerticalAlignment.Center };
        hero.Children.Add(new TextBlock { Text = s.TempLabel, FontSize = isLarge ? 56 : 44, FontWeight = FontWeight.Light, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center });
        var info = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Spacing = 3,
            Children =
            {
                new TextBlock { Text = s.WeatherCondition, FontSize = 14, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White },
                new TextBlock { Text = $"Humidity {s.HumidityLabel} · Wind {s.WindLabel}", FontSize = 10.5, Foreground = new SolidColorBrush(Color.Parse("#94A3B8")) },
                new TextBlock { Text = $"Sunrise {s.SunriseLabel} · Sunset {s.SunsetLabel}", FontSize = 10, Foreground = new SolidColorBrush(Color.Parse("#FBBF24")) }
            }
        };
        Grid.SetColumn(info, 1); hero.Children.Add(info);
        Grid.SetRow(hero, 1); root.Children.Add(hero);

        if (isLarge && s.HourlyForecast.Count > 0)
        {
            var hg = new UniformGrid { Columns = Math.Min(5, s.HourlyForecast.Count) };
            foreach (var h in s.HourlyForecast.Take(5))
            {
                hg.Children.Add(new Border
                {
                    Margin = new Thickness(2),
                    Padding = new Thickness(4, 8),
                    CornerRadius = TileRadius(skin, 10),
                    Background = TileBg(skin, "#1438BDF8"),
                    BorderBrush = TileBorder(skin, sky),
                    BorderThickness = new Thickness(1),
                    Child = new StackPanel
                    {
                        HorizontalAlignment = HorizontalAlignment.Center,
                        Spacing = 3,
                        Children =
                        {
                            new TextBlock { Text = h.TimeLabel, FontSize = 9.5, Foreground = new SolidColorBrush(Color.Parse("#94A3B8")), HorizontalAlignment = HorizontalAlignment.Center },
                            new TextBlock { Text = h.TempLabel, FontSize = 14, FontWeight = FontWeight.Bold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center },
                            new TextBlock { Text = h.PopPct > 0 ? $"{h.PopPct:0}%" : "--", FontSize = 9, Foreground = new SolidColorBrush(sky), HorizontalAlignment = HorizontalAlignment.Center }
                        }
                    }
                });
            }
            Grid.SetRow(hg, 2); root.Children.Add(hg);
        }

        var ftRow = new TextBlock { Text = $"{s.HighLowLabel} · {s.FeelsLikeLabel}", FontSize = 10, Foreground = new SolidColorBrush(Color.Parse("#94A3B8")) };
        Grid.SetRow(ftRow, isLarge ? 3 : 2); root.Children.Add(ftRow);

        return new WidgetBuildResult(root, "WEATHER", s.TempLabel, sky);
    }

    // ── 6. COSMOS (Night Sky Observatory + Vector Moon Disc) ────────────────

    private static WidgetBuildResult BuildCosmos(string size, AppUiSkin skin, LinuxWidgetSnapshot s, WidgetCallbacks cb)
    {
        bool isSmall = size == "Small";
        bool isLarge = size == "Large";
        var gold = IsLcars(skin) ? Pal(skin).Accent : Color.Parse("#FDE047");

        var disc = new MoonPhaseInspectorCanvas
        {
            Width = isSmall ? 66 : (isLarge ? 108 : 74),
            Height = isSmall ? 66 : (isLarge ? 108 : 74),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        disc.Update(s.MoonIlluminatedFraction, s.MoonIsWaxing, false);

        var root = new Grid
        {
            Margin = new Thickness(IsLcars(skin) ? 0 : (isSmall ? 12 : 14), IsLcars(skin) ? 0 : 12, IsLcars(skin) ? 0 : (isSmall ? 12 : 14), IsLcars(skin) ? 0 : 12),
            RowDefinitions = isLarge ? new RowDefinitions("Auto,*,Auto") : new RowDefinitions("Auto,*"),
            RowSpacing = 8
        };

        if (isSmall)
        {
            root.Children.Add(new TextBlock { Text = "Cosmos", IsVisible = !IsLcars(skin), FontSize = 11.5, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White });
            var st = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Spacing = 5,
                Children =
                {
                    disc,
                    new TextBlock { Text = s.MoonDescription, FontSize = 11, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center },
                    new TextBlock { Text = $"{s.MoonIllumPct}% lit · Sky {s.SkyScoreLabel}", FontSize = 9.5, Foreground = new SolidColorBrush(gold), HorizontalAlignment = HorizontalAlignment.Center }
                }
            };
            Grid.SetRow(st, 1); root.Children.Add(st);
            return new WidgetBuildResult(root, "COSMOS", $"{s.MoonIllumPct}%", gold);
        }

        root.Children.Add(MakeHeader(skin, VectorIcons.Moon, "Night Sky Cosmos", $"{s.BortleLabel} · {s.MoonAgeLabel}", gold, $"Sky {s.SkyScoreLabel}", gold));
        var center = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 14, VerticalAlignment = VerticalAlignment.Center };
        center.Children.Add(disc);
        var meta = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Spacing = 4,
            Children =
            {
                new TextBlock { Text = s.MoonDescription, FontSize = isLarge ? 18 : 15, FontWeight = FontWeight.Bold, Foreground = Brushes.White },
                new TextBlock { Text = $"{s.MoonIllumPct}% illuminated · {s.MoonAgeLabel}", FontSize = 11, Foreground = new SolidColorBrush(gold) },
                new TextBlock { Text = $"Dark {s.DarknessLabel} · ↑ {s.SunriseLabel} ↓ {s.SunsetLabel}", FontSize = 10, Foreground = new SolidColorBrush(Color.Parse("#94A3B8")) }
            }
        };
        Grid.SetColumn(meta, 1); center.Children.Add(meta);
        Grid.SetRow(center, 1); root.Children.Add(center);

        if (isLarge)
        {
            var bar = new Border
            {
                CornerRadius = TileRadius(skin),
                Padding = new Thickness(12, 10),
                Background = TileBg(skin, "#14FDE047"),
                BorderBrush = TileBorder(skin, gold),
                BorderThickness = new Thickness(1),
                Child = new Grid
                {
                    ColumnDefinitions = new ColumnDefinitions("*,*,*"),
                    Children =
                    {
                        MakeStatCol("SKY SCORE", $"{s.SkyScoreLabel}/100", gold),
                        SetCol(MakeStatCol("BORTLE", s.BortleLabel.Replace("Bortle ", "Class "), Color.Parse("#38BDF8")), 1),
                        SetCol(MakeStatCol("DARKNESS", s.DarknessLabel, Color.Parse("#C084FC")), 2)
                    }
                }
            };
            Grid.SetRow(bar, 2); root.Children.Add(bar);
        }

        return new WidgetBuildResult(root, "COSMOS", $"{s.MoonIllumPct}%", gold);
    }

    // ── 7. MONEY (SmartLedger Net Worth + Cashflow) ─────────────────────────

    private static WidgetBuildResult BuildMoney(string size, AppUiSkin skin, LinuxWidgetSnapshot s, WidgetCallbacks cb)
    {
        bool isSmall = size == "Small";
        bool isLarge = size == "Large";
        var green = IsLcars(skin) ? Pal(skin).Primary : Color.Parse("#10B981");

        var root = new Grid
        {
            Margin = new Thickness(IsLcars(skin) ? 0 : (isSmall ? 12 : 14), IsLcars(skin) ? 0 : 12, IsLcars(skin) ? 0 : (isSmall ? 12 : 14), IsLcars(skin) ? 0 : 12),
            RowDefinitions = isLarge ? new RowDefinitions("Auto,Auto,Auto,*") : new RowDefinitions("Auto,*,Auto"),
            RowSpacing = 8
        };

        if (isSmall)
        {
            root.Children.Add(new TextBlock { Text = "Net Worth", IsVisible = !IsLcars(skin), FontSize = 11.5, FontWeight = FontWeight.SemiBold, Foreground = new SolidColorBrush(green) });
            var st = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                Spacing = 3,
                Children =
                {
                    new TextBlock { Text = s.NetWorthRonLabel, FontSize = 20, FontWeight = FontWeight.Bold, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis },
                    new TextBlock { Text = $"≈ {s.NetWorthEurLabel}", FontSize = 11, Foreground = new SolidColorBrush(green) }
                }
            };
            Grid.SetRow(st, 1); root.Children.Add(st);
            var cf = new TextBlock { Text = $"In {s.IncomeRonLabel}", FontSize = 9.5, Foreground = new SolidColorBrush(Color.Parse("#94A3B8")) };
            Grid.SetRow(cf, 2); root.Children.Add(cf);
            return new WidgetBuildResult(root, "MONEY", s.NetWorthEurLabel, green);
        }

        root.Children.Add(MakeHeader(skin, VectorIcons.Wallet, "Money & Net Worth", "SmartLedger Balance", green, s.NetWorthEurLabel, green));
        var hero = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Spacing = 2,
            Children =
            {
                new TextBlock { Text = s.NetWorthRonLabel, FontSize = isLarge ? 32 : 28, FontWeight = FontWeight.Bold, Foreground = Brushes.White },
                new TextBlock { Text = $"Est. ≈ {s.NetWorthEurLabel}", FontSize = 11.5, Foreground = new SolidColorBrush(green) }
            }
        };
        Grid.SetRow(hero, 1); root.Children.Add(hero);

        var totalCf = Math.Max(1m, s.IncomeRon + s.ExpenseRon);
        var inFrac = (double)(s.IncomeRon / totalCf);
        var ratioBar = new StackPanel
        {
            Spacing = 4,
            Children =
            {
                new Grid
                {
                    ColumnDefinitions = new ColumnDefinitions("*,*"),
                    Children =
                    {
                        new TextBlock { Text = $"In: {s.IncomeRonLabel}", FontSize = 10.5, Foreground = new SolidColorBrush(Color.Parse("#34D399")), FontWeight = FontWeight.SemiBold },
                        SetCol(new TextBlock { Text = $"Out: {s.ExpenseRonLabel}", FontSize = 10.5, Foreground = new SolidColorBrush(Color.Parse("#FB7185")), FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Right }, 1)
                    }
                },
                new Border
                {
                    Height = 6, CornerRadius = new CornerRadius(3),
                    Background = new SolidColorBrush(Color.Parse("#44FB7185")), ClipToBounds = true,
                    Child = new Border
                    {
                        HorizontalAlignment = HorizontalAlignment.Left,
                        Width = Math.Max(6, inFrac * 310),
                        CornerRadius = new CornerRadius(3),
                        Background = new SolidColorBrush(Color.Parse("#34D399"))
                    }
                }
            }
        };
        Grid.SetRow(ratioBar, 2); root.Children.Add(ratioBar);

        if (isLarge && s.TopLedgerCategories.Count > 0)
        {
            var cats = new StackPanel { Spacing = 5 };
            foreach (var c in s.TopLedgerCategories)
            {
                var cc = Color.TryParse(c.AccentHex, out var p) ? p : green;
                cats.Children.Add(new Border
                {
                    CornerRadius = TileRadius(skin, 9),
                    Padding = new Thickness(10, 7),
                    Background = TileBg(skin, "#12FFFFFF"),
                    BorderBrush = TileBorder(skin, cc),
                    BorderThickness = new Thickness(1),
                    Child = new Grid
                    {
                        ColumnDefinitions = new ColumnDefinitions("*,Auto"),
                        Children =
                        {
                            new TextBlock { Text = c.Label, FontSize = 11.5, Foreground = Brushes.White, FontWeight = FontWeight.SemiBold },
                            SetCol(new TextBlock { Text = c.Value, FontSize = 11.5, Foreground = new SolidColorBrush(cc), FontWeight = FontWeight.Bold }, 1)
                        }
                    }
                });
            }
            Grid.SetRow(cats, 3); root.Children.Add(cats);
        }

        return new WidgetBuildResult(root, "MONEY", s.NetWorthEurLabel, green);
    }

    // ── 8. READINESS (Circular Ring + Pillar Sub-Scores) ────────────────────

    private static WidgetBuildResult BuildReadiness(string size, AppUiSkin skin, LinuxWidgetSnapshot s, WidgetCallbacks cb)
    {
        bool isSmall = size == "Small";
        bool isLarge = size == "Large";
        var green = IsLcars(skin) ? Pal(skin).Primary : Color.Parse(s.ReadinessScore >= 80 ? "#00E676" : (s.ReadinessScore >= 60 ? "#FBBF24" : "#FB7185"));

        var ring = new CircularProgressRing
        {
            Width = isSmall ? 84 : (isLarge ? 120 : 80),
            Height = isSmall ? 84 : (isLarge ? 120 : 80),
            StrokeThickness = isLarge ? 9 : 7,
            Progress = Math.Clamp(s.ReadinessScore / 100.0, 0, 1),
            StartColor = green,
            EndColor = Color.Parse("#00E5FF"),
            TrackColor = Color.Parse("#22FFFFFF"),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        var ringHost = new Grid
        {
            Children =
            {
                ring,
                new TextBlock { Text = s.ReadinessLabel, FontSize = isLarge ? 26 : 19, FontWeight = FontWeight.Bold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            }
        };

        var root = new Grid
        {
            Margin = new Thickness(IsLcars(skin) ? 0 : (isSmall ? 12 : 14), IsLcars(skin) ? 0 : 12, IsLcars(skin) ? 0 : (isSmall ? 12 : 14), IsLcars(skin) ? 0 : 12),
            RowDefinitions = isLarge ? new RowDefinitions("Auto,*,Auto") : new RowDefinitions("Auto,*"),
            RowSpacing = 8
        };

        if (isSmall)
        {
            root.Children.Add(new TextBlock { Text = "Readiness", IsVisible = !IsLcars(skin), FontSize = 11.5, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White });
            var st = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 6, Children = { ringHost, new TextBlock { Text = s.ReadinessStatus, FontSize = 11, FontWeight = FontWeight.SemiBold, Foreground = new SolidColorBrush(green), HorizontalAlignment = HorizontalAlignment.Center } } };
            Grid.SetRow(st, 1); root.Children.Add(st);
            return new WidgetBuildResult(root, "READINESS", s.ReadinessLabel, green);
        }

        root.Children.Add(MakeHeader(skin, VectorIcons.Heart, "Daily Readiness", s.ReadinessStatus, green, s.ReadinessLabel, green));
        var center = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 14, VerticalAlignment = VerticalAlignment.Center };
        center.Children.Add(ringHost);
        var pillars = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Spacing = 6,
            Children =
            {
                MakePillarBar("Recovery", s.RecoverySubScore, "#00E676"),
                MakePillarBar("Sleep", s.SleepSubScore, "#818CF8"),
                MakePillarBar("Body Balance", s.BodySubScore, "#38BDF8")
            }
        };
        Grid.SetColumn(pillars, 1); center.Children.Add(pillars);
        Grid.SetRow(center, 1); root.Children.Add(center);

        if (isLarge)
        {
            var foot = new Border
            {
                CornerRadius = TileRadius(skin),
                Padding = new Thickness(12, 10),
                Background = TileBg(skin, "#1400E676"),
                BorderBrush = TileBorder(skin, green),
                BorderThickness = new Thickness(1),
                Child = new Grid
                {
                    ColumnDefinitions = new ColumnDefinitions("*,*,*"),
                    Children =
                    {
                        MakeStatCol("STEPS", s.StepsLabel.Replace(" steps", ""), Color.Parse("#38BDF8")),
                        SetCol(MakeStatCol("HR", s.RhrLabel, Color.Parse("#FB7185")), 1),
                        SetCol(MakeStatCol("HRV", s.HrvLabel, Color.Parse("#C084FC")), 2)
                    }
                }
            };
            Grid.SetRow(foot, 2); root.Children.Add(foot);
        }

        return new WidgetBuildResult(root, "READINESS", s.ReadinessLabel, green);
    }

    // ── 9. SLEEP (Score Ring + Segmented Stage Bar) ─────────────────────────

    private static WidgetBuildResult BuildSleep(string size, AppUiSkin skin, LinuxWidgetSnapshot s, WidgetCallbacks cb)
    {
        bool isSmall = size == "Small";
        bool isLarge = size == "Large";
        var indigo = IsLcars(skin) ? Pal(skin).Secondary : Color.Parse("#818CF8");

        var ring = new CircularProgressRing
        {
            Width = isSmall ? 78 : (isLarge ? 108 : 74),
            Height = isSmall ? 78 : (isLarge ? 108 : 74),
            StrokeThickness = 7,
            Progress = Math.Clamp(s.SleepScore / 100.0, 0, 1),
            StartColor = indigo,
            EndColor = Color.Parse("#38BDF8"),
            TrackColor = Color.Parse("#22FFFFFF"),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        var ringHost = new Grid
        {
            Children =
            {
                ring,
                new TextBlock { Text = s.SleepScoreLabel, FontSize = isLarge ? 24 : 18, FontWeight = FontWeight.Bold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            }
        };

        var totalStage = Math.Max(1, s.SleepDeepMin + s.SleepRemMin + s.SleepLightMin + s.SleepAwakeMin);
        var stageBar = new Grid
        {
            Height = 9,
            ColumnDefinitions = new ColumnDefinitions($"{Math.Max(1, s.SleepDeepMin)}*,{Math.Max(1, s.SleepRemMin)}*,{Math.Max(1, s.SleepLightMin)}*,{Math.Max(1, s.SleepAwakeMin)}*"),
            ColumnSpacing = 2,
            Children =
            {
                new Border { Background = new SolidColorBrush(Color.Parse("#4F46E5")), CornerRadius = new CornerRadius(3) },
                SetCol(new Border { Background = new SolidColorBrush(Color.Parse("#38BDF8")), CornerRadius = new CornerRadius(3) }, 1),
                SetCol(new Border { Background = new SolidColorBrush(Color.Parse("#94A3B8")), CornerRadius = new CornerRadius(3) }, 2),
                SetCol(new Border { Background = new SolidColorBrush(Color.Parse("#FB7185")), CornerRadius = new CornerRadius(3) }, 3)
            }
        };
        _ = totalStage;

        var root = new Grid
        {
            Margin = new Thickness(IsLcars(skin) ? 0 : (isSmall ? 12 : 14), IsLcars(skin) ? 0 : 12, IsLcars(skin) ? 0 : (isSmall ? 12 : 14), IsLcars(skin) ? 0 : 12),
            RowDefinitions = isLarge ? new RowDefinitions("Auto,*,Auto,Auto") : new RowDefinitions("Auto,*,Auto"),
            RowSpacing = 8
        };

        if (isSmall)
        {
            root.Children.Add(new TextBlock { Text = "Sleep", IsVisible = !IsLcars(skin), FontSize = 11.5, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White });
            Grid.SetRow(ringHost, 1); root.Children.Add(ringHost);
            var ft = new TextBlock { Text = s.SleepDurationLabel, FontSize = 12, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(indigo), HorizontalAlignment = HorizontalAlignment.Center };
            Grid.SetRow(ft, 2); root.Children.Add(ft);
            return new WidgetBuildResult(root, "SLEEP", s.SleepScoreLabel, indigo);
        }

        root.Children.Add(MakeHeader(skin, VectorIcons.Moon, "Sleep Architecture", $"Score {s.SleepScoreLabel}", indigo, s.SleepDurationLabel, indigo));
        var center = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 14, VerticalAlignment = VerticalAlignment.Center };
        center.Children.Add(ringHost);
        var txt = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Spacing = 4,
            Children =
            {
                new TextBlock { Text = s.SleepDurationLabel, FontSize = isLarge ? 30 : 24, FontWeight = FontWeight.Bold, Foreground = Brushes.White },
                new TextBlock { Text = $"Deep {s.SleepDeepMin}m · REM {s.SleepRemMin}m · Light {s.SleepLightMin}m", FontSize = 10, Foreground = new SolidColorBrush(Color.Parse("#94A3B8")) }
            }
        };
        Grid.SetColumn(txt, 1); center.Children.Add(txt);
        Grid.SetRow(center, 1); root.Children.Add(center);
        Grid.SetRow(stageBar, 2); root.Children.Add(stageBar);

        if (isLarge)
        {
            var leg = new UniformGrid { Columns = 4 };
            leg.Children.Add(MakeStatCol("DEEP", $"{s.SleepDeepMin}m", Color.Parse("#818CF8")));
            leg.Children.Add(MakeStatCol("REM", $"{s.SleepRemMin}m", Color.Parse("#38BDF8")));
            leg.Children.Add(MakeStatCol("LIGHT", $"{s.SleepLightMin}m", Color.Parse("#CBD5E1")));
            leg.Children.Add(MakeStatCol("AWAKE", $"{s.SleepAwakeMin}m", Color.Parse("#FB7185")));
            Grid.SetRow(leg, 3); root.Children.Add(leg);
        }

        return new WidgetBuildResult(root, "SLEEP", s.SleepScoreLabel, indigo);
    }

    // ── 10. STRESS (Gauge + HRV/RHR + Breathe Action) ───────────────────────

    private static WidgetBuildResult BuildStress(string size, AppUiSkin skin, LinuxWidgetSnapshot s, WidgetCallbacks cb)
    {
        bool isSmall = size == "Small";
        bool isLarge = size == "Large";
        var avg = s.StressAvg ?? 0;
        var col = IsLcars(skin) ? Pal(skin).Accent : Color.Parse(avg <= 35 ? "#34D399" : (avg <= 65 ? "#FBBF24" : "#FB7185"));

        var ring = new CircularProgressRing
        {
            Width = isSmall ? 78 : (isLarge ? 112 : 76),
            Height = isSmall ? 78 : (isLarge ? 112 : 76),
            StrokeThickness = 7,
            Progress = s.StressAvg.HasValue ? Math.Clamp(avg / 100.0, 0, 1) : 0,
            StartColor = col,
            EndColor = Color.Parse("#A78BFA"),
            TrackColor = Color.Parse("#22FFFFFF"),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        var ringHost = new Grid
        {
            Children =
            {
                ring,
                new TextBlock { Text = s.StressAvg.HasValue ? $"{avg}" : "--", FontSize = isLarge ? 24 : 18, FontWeight = FontWeight.Bold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            }
        };

        var root = new Grid
        {
            Margin = new Thickness(IsLcars(skin) ? 0 : (isSmall ? 12 : 14), IsLcars(skin) ? 0 : 12, IsLcars(skin) ? 0 : (isSmall ? 12 : 14), IsLcars(skin) ? 0 : 12),
            RowDefinitions = new RowDefinitions("Auto,*,Auto"),
            RowSpacing = 8
        };

        if (isSmall)
        {
            root.Children.Add(new TextBlock { Text = "Stress", IsVisible = !IsLcars(skin), FontSize = 11.5, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White });
            Grid.SetRow(ringHost, 1); root.Children.Add(ringHost);
            var ft = new TextBlock { Text = $"{s.StressBand} · {s.HrvLabel}", FontSize = 9.5, Foreground = new SolidColorBrush(col), HorizontalAlignment = HorizontalAlignment.Center };
            Grid.SetRow(ft, 2); root.Children.Add(ft);
            return new WidgetBuildResult(root, "STRESS", s.StressBand, col);
        }

        root.Children.Add(MakeHeader(skin, VectorIcons.Heart, "Stress & Mind Balance", $"HRV {s.HrvLabel} · RHR {s.RhrLabel}", col, s.StressBand, col));
        var center = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 14, VerticalAlignment = VerticalAlignment.Center };
        center.Children.Add(ringHost);
        var txt = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Spacing = 4,
            Children =
            {
                new TextBlock { Text = s.StressLabel, FontSize = isLarge ? 28 : 22, FontWeight = FontWeight.Bold, Foreground = Brushes.White },
                new TextBlock { Text = $"Autonomic state: {s.StressBand}", FontSize = 11, Foreground = new SolidColorBrush(col) }
            }
        };
        Grid.SetColumn(txt, 1); center.Children.Add(txt);
        Grid.SetRow(center, 1); root.Children.Add(center);

        var br = MakeChipButton(skin, "Start Guided Breathwork", col, () => cb.OpenRoute("health/stress"), 11, new Thickness(10, 6));
        Grid.SetRow(br, 2); root.Children.Add(br);
        return new WidgetBuildResult(root, "STRESS", s.StressBand, col);
    }

    // ── 11. POESIS (Personal Log Literary Quote Card) ───────────────────────

    private static WidgetBuildResult BuildPoesis(string size, AppUiSkin skin, LinuxWidgetSnapshot s, WidgetCallbacks cb)
    {
        bool isSmall = size == "Small";
        bool isLarge = size == "Large";
        var violet = IsLcars(skin) ? Pal(skin).Accent : Color.Parse("#C4B5FD");
        var settings = LinuxSettingsService.Load();
        bool veiled = settings.IsLoreenVeilActive && settings.LoreenVeilApplyToPoesis;
        var veilFont = Application.Current?.Resources["LoreenFont"] as FontFamily;

        var bodyFont = veiled && veilFont != null ? veilFont : new FontFamily("Georgia, Liberation Serif, Serif");
        var root = new Grid
        {
            Margin = new Thickness(IsLcars(skin) ? 0 : (isSmall ? 12 : 14), IsLcars(skin) ? 0 : 12, IsLcars(skin) ? 0 : (isSmall ? 12 : 14), IsLcars(skin) ? 0 : 12),
            RowDefinitions = new RowDefinitions("Auto,*,Auto"),
            RowSpacing = 8
        };

        if (!isSmall)
            root.Children.Add(MakeHeader(skin, VectorIcons.BookOpen, "Personal Log · Poesis", s.LatestPoesisDate, violet, s.LatestPoesisKind, violet));
        else
            root.Children.Add(new TextBlock { Text = s.LatestPoesisKind, IsVisible = !IsLcars(skin), FontSize = 10, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(violet) });

        var quoteStack = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Spacing = 5,
            Children =
            {
                new TextBlock
                {
                    Text = s.LatestPoesisTitle,
                    FontSize = isSmall ? 12.5 : (isLarge ? 18 : 14),
                    FontWeight = FontWeight.Bold,
                    FontFamily = veiled && veilFont != null ? veilFont : FontFamily.Default,
                    Foreground = Brushes.White,
                    TextTrimming = TextTrimming.CharacterEllipsis
                },
                new TextBlock
                {
                    Text = s.LatestPoesisExcerpt,
                    FontSize = isSmall ? 10 : (isLarge ? 13 : 11),
                    FontStyle = veiled ? FontStyle.Normal : FontStyle.Italic,
                    FontFamily = bodyFont,
                    Foreground = new SolidColorBrush(Color.Parse("#D8E2EC")),
                    TextWrapping = TextWrapping.Wrap,
                    MaxLines = isLarge ? 10 : (isSmall ? 4 : 3),
                    TextTrimming = TextTrimming.CharacterEllipsis
                }
            }
        };
        Grid.SetRow(quoteStack, 1); root.Children.Add(quoteStack);

        var foot = MakeChipButton(skin, isSmall ? "+ Write" : "Open Poesis Studio  ↗", violet, () => cb.OpenRoute("poesis"), isSmall ? 10 : 10.5);
        Grid.SetRow(foot, 2); root.Children.Add(foot);
        return new WidgetBuildResult(root, "PERSONAL LOG", s.LatestPoesisKind, violet);
    }

    // ── Small visual helpers ────────────────────────────────────────────────

    private static Control MakeMiniPill(string text, string hex)
    {
        var c = Color.Parse(hex);
        return new Border
        {
            Margin = new Thickness(0, 0, 5, 3),
            Padding = new Thickness(6, 2),
            CornerRadius = new CornerRadius(6),
            Background = new SolidColorBrush(c) { Opacity = 0.14 },
            Child = new TextBlock { Text = text, FontSize = 9.5, Foreground = new SolidColorBrush(c), FontWeight = FontWeight.SemiBold }
        };
    }

    private static Control MakePillarBar(string label, int score, string hex)
    {
        var c = Color.Parse(hex);
        var pct = Math.Clamp(score / 100.0, 0, 1);
        return new StackPanel
        {
            Spacing = 2,
            Children =
            {
                new Grid
                {
                    ColumnDefinitions = new ColumnDefinitions("*,Auto"),
                    Children =
                    {
                        new TextBlock { Text = label, FontSize = 10, Foreground = new SolidColorBrush(Color.Parse("#CBD5E1")) },
                        SetCol(new TextBlock { Text = score > 0 ? $"{score}" : "--", FontSize = 10, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(c) }, 1)
                    }
                },
                new Border
                {
                    Height = 5, CornerRadius = new CornerRadius(3),
                    Background = new SolidColorBrush(Color.Parse("#1FFFFFFF")), ClipToBounds = true,
                    Child = new Border { HorizontalAlignment = HorizontalAlignment.Left, Width = Math.Max(4, pct * 190), CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(c) }
                }
            }
        };
    }

    private static Control MakeStatCol(string label, string value, Color c) => new StackPanel
    {
        HorizontalAlignment = HorizontalAlignment.Center,
        Spacing = 1,
        Children =
        {
            new TextBlock { Text = label, FontSize = 8.5, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse("#94A3B8")), HorizontalAlignment = HorizontalAlignment.Center },
            new TextBlock { Text = value, FontSize = 12.5, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(c), HorizontalAlignment = HorizontalAlignment.Center }
        }
    };

    private static Control Build7DayBarChart(AppUiSkin skin, List<double> values, List<string> labels, double goal, Color accent)
    {
        var maxV = Math.Max(goal, values.Count > 0 ? values.Max() : goal);
        var grid = new UniformGrid { Columns = 7, Height = 74 };
        for (int i = 0; i < 7; i++)
        {
            var val = i < values.Count ? values[i] : 0;
            var lbl = i < labels.Count ? labels[i] : "";
            var h = Math.Max(4, Math.Clamp(val / Math.Max(1, maxV), 0, 1) * 48);
            var barColor = val >= goal ? Color.Parse("#34D399") : accent;
            grid.Children.Add(new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Bottom,
                HorizontalAlignment = HorizontalAlignment.Center,
                Spacing = 3,
                Children =
                {
                    new Border { Width = 20, Height = h, CornerRadius = new CornerRadius(4), Background = new SolidColorBrush(barColor) { Opacity = val > 0 ? 0.85 : 0.25 } },
                    new TextBlock { Text = lbl, FontSize = 9, Foreground = new SolidColorBrush(Color.Parse("#94A3B8")), HorizontalAlignment = HorizontalAlignment.Center }
                }
            });
        }
        return new Border
        {
            CornerRadius = TileRadius(skin, 10),
            Padding = new Thickness(8, 8, 8, 4),
            Background = TileBg(skin, "#10FFFFFF"),
            BorderBrush = TileBorder(skin, accent),
            BorderThickness = new Thickness(1),
            Child = grid
        };
    }

    private static Control BuildTagPillWrap(AppUiSkin skin, List<WidgetTagdoItem> items, WidgetCallbacks cb)
    {
        var wp = new WrapPanel();
        if (items.Count == 0)
        {
            wp.Children.Add(new TextBlock { Text = "All clear", FontSize = 11, Foreground = new SolidColorBrush(Color.Parse("#34D399")) });
            return wp;
        }
        foreach (var it in items)
        {
            var c = Color.TryParse(it.HexColor, out var parsed) ? parsed : Color.Parse("#AF52DE");
            var b = new Button
            {
                Content = it.Title,
                Margin = new Thickness(0, 0, 5, 4),
                Padding = new Thickness(8, 3),
                CornerRadius = new CornerRadius(IsLcars(skin) ? 4 : 9),
                FontSize = 10,
                FontWeight = FontWeight.SemiBold,
                Background = new SolidColorBrush(c) { Opacity = 0.22 },
                BorderBrush = new SolidColorBrush(c) { Opacity = 0.55 },
                BorderThickness = new Thickness(1),
                Foreground = Brushes.White
            };
            b.Click += (_, _) => cb.OpenRoute("tagdos");
            wp.Children.Add(b);
        }
        return wp;
    }

    private static WidgetBuildResult BuildCalendar(string sizeKey, AppUiSkin skin, LinuxWidgetSnapshot s, WidgetCallbacks cb)
    {
        var accent = Accent(skin, "#38BDF8");
        var isSmall = sizeKey == "Small";
        var isLarge = sizeKey == "Large";
        var max = isSmall ? 1 : (isLarge ? 5 : 3);
        var items = (s.UpcomingAgenda ?? []).Take(max).ToList();

        var root = new StackPanel { Spacing = isSmall ? 5 : 6 };
        root.Children.Add(MakeHeader(skin, VectorIcons.Calendar, "Agenda & Tasks", s.DateLabel, accent,
            s.TodayEventCount > 0 ? $"{s.TodayEventCount} today" : (s.OpenTodoCount > 0 ? $"{s.OpenTodoCount} open" : null), accent));

        if (items.Count == 0)
        {
            root.Children.Add(new TextBlock
            {
                Text = "No upcoming items",
                FontSize = 11.5,
                Foreground = new SolidColorBrush(Color.Parse("#94A3B8")),
                Margin = new Thickness(2, 6, 0, 0)
            });
            return new WidgetBuildResult(root, "AGENDA & TASKS", "CLEAR", accent);
        }

        foreach (var it in items)
        {
            var c = Color.TryParse(it.ColorHex, out var parsed) ? parsed : accent;
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 7 };
            if (it.IsTodo)
            {
                var btn = new Button
                {
                    Width = 17,
                    Height = 17,
                    Padding = new Thickness(0),
                    CornerRadius = new CornerRadius(8.5),
                    Background = Brushes.Transparent,
                    BorderBrush = new SolidColorBrush(c),
                    BorderThickness = new Thickness(1.5),
                    VerticalAlignment = VerticalAlignment.Center
                };
                btn.Click += (_, e) => { e.Handled = true; cb.CompleteTodo(it.Id); };
                row.Children.Add(SetCol(btn, 0));
            }
            else
            {
                row.Children.Add(SetCol(new Border
                {
                    Width = 3.5,
                    Height = isSmall ? 24 : 20,
                    CornerRadius = new CornerRadius(2),
                    Background = new SolidColorBrush(c),
                    VerticalAlignment = VerticalAlignment.Center
                }, 0));
            }

            var info = new StackPanel { Spacing = 0.5, VerticalAlignment = VerticalAlignment.Center };
            info.Children.Add(new TextBlock
            {
                Text = it.Title,
                FontSize = isSmall ? 11 : 11.5,
                FontWeight = FontWeight.SemiBold,
                Foreground = Brushes.White,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxLines = isSmall ? 2 : 1
            });
            if (!isSmall)
            {
                info.Children.Add(new TextBlock
                {
                    Text = $"{it.TimeLabel} · {it.SourceName}",
                    FontSize = 9,
                    Foreground = new SolidColorBrush(Color.Parse("#94A3B8")),
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
            }
            row.Children.Add(SetCol(info, 1));

            if (!isSmall)
            {
                row.Children.Add(SetCol(new Border
                {
                    CornerRadius = new CornerRadius(IsLcars(skin) ? 4 : 7),
                    Padding = new Thickness(6, 1.5),
                    VerticalAlignment = VerticalAlignment.Center,
                    Background = new SolidColorBrush(it.IsNow ? Color.Parse("#44FF453A") : c) { Opacity = it.IsNow ? 1 : 0.2 },
                    Child = new TextBlock
                    {
                        Text = it.CountdownLabel,
                        FontSize = 8.5,
                        FontWeight = FontWeight.Bold,
                        Foreground = new SolidColorBrush(it.IsNow ? Color.Parse("#FF9E98") : c)
                    }
                }, 2));
            }

            var tile = new Border
            {
                CornerRadius = TileRadius(skin, 9),
                Padding = new Thickness(8, 5),
                Background = TileBg(skin, "#10FFFFFF"),
                BorderBrush = TileBorder(skin, c),
                BorderThickness = new Thickness(1),
                Child = row
            };
            root.Children.Add(tile);
        }

        return new WidgetBuildResult(root, "AGENDA & TASKS", $"{s.UpcomingAgenda.Count} NEXT", accent);
    }

    private static T SetCol<T>(T c, int col) where T : Control { Grid.SetColumn(c, col); return c; }
}
