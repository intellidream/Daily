using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Daily.Linux.Services;

namespace Daily.Linux.Controls;

/// <summary>
/// Authentic Starfleet LCARS vector elbow frame builder for Linux Desktop Widgets v2.
/// Direct Avalonia port of WinUI DesktopWidgetLcarsStyler &amp; DesktopWidgetWindow chrome.
/// Strictly zero-op when Liquid Glass is active.
/// </summary>
public static class LinuxWidgetLcarsChrome
{
    public static FontFamily GetLcarsFont()
        => Application.Current?.Resources["LcarsFont"] as FontFamily ?? FontFamily.Default;

    public static Avalonia.Controls.Shapes.Path CreateElbowPath(
        bool isTopLeft,
        double width,
        double height,
        double armW,
        double barH,
        double outerR,
        double innerR,
        Color fill)
    {
        double w = Math.Max(width, armW + 2.0);
        double h = Math.Max(height, barH + 2.0);
        double a = Math.Min(armW, w * 0.6);
        double b = Math.Min(barH, h * 0.8);
        double rOut = Math.Min(outerR, Math.Min(w * 0.5, h * 0.9));
        double rIn = Math.Min(innerR, Math.Max(0.0, Math.Min(w - a, h - b)));

        var fig = new PathFigure { IsClosed = true, IsFilled = true };
        if (isTopLeft)
        {
            fig.StartPoint = new Point(0, h);
            fig.Segments!.Add(new LineSegment { Point = new Point(0, rOut) });
            fig.Segments.Add(new QuadraticBezierSegment { Point1 = new Point(0, 0), Point2 = new Point(rOut, 0) });
            fig.Segments.Add(new LineSegment { Point = new Point(w, 0) });
            fig.Segments.Add(new LineSegment { Point = new Point(w, b) });
            fig.Segments.Add(new LineSegment { Point = new Point(a + rIn, b) });
            fig.Segments.Add(new QuadraticBezierSegment { Point1 = new Point(a, b), Point2 = new Point(a, b + rIn) });
            fig.Segments.Add(new LineSegment { Point = new Point(a, h) });
        }
        else
        {
            fig.StartPoint = new Point(0, 0);
            fig.Segments!.Add(new LineSegment { Point = new Point(0, h - rOut) });
            fig.Segments.Add(new QuadraticBezierSegment { Point1 = new Point(0, h), Point2 = new Point(rOut, h) });
            fig.Segments.Add(new LineSegment { Point = new Point(w, h) });
            fig.Segments.Add(new LineSegment { Point = new Point(w, h - b) });
            fig.Segments.Add(new LineSegment { Point = new Point(a + rIn, h - b) });
            fig.Segments.Add(new QuadraticBezierSegment { Point1 = new Point(a, h - b), Point2 = new Point(a, h - b - rIn) });
            fig.Segments.Add(new LineSegment { Point = new Point(a, 0) });
        }

        var geom = new PathGeometry();
        geom.Figures!.Add(fig);

        return new Avalonia.Controls.Shapes.Path
        {
            Width = w,
            Height = h,
            Data = geom,
            Fill = new SolidColorBrush(fill),
            Stretch = Stretch.None,
            IsHitTestVisible = false
        };
    }

    public static void BuildChrome(
        Grid chromeHost,
        Control contentHost,
        AppUiSkin skin,
        string sizeKey,
        string title,
        string? badge,
        Color? badgeColor)
    {
        chromeHost.Children.Clear();
        if (!skin.IsLcars())
        {
            chromeHost.IsVisible = false;
            contentHost.Margin = new Thickness(0);
            return;
        }

        chromeHost.IsVisible = true;
        var p = LcarsPalette.ForSkin(skin);
        var lcarsFont = GetLcarsFont();
        var upperTitle = (title ?? "DAYONE").ToUpperInvariant();
        var cleanBadge = string.IsNullOrWhiteSpace(badge) ? null : badge.ToUpperInvariant();
        var badgeFill = badgeColor ?? p.Secondary;
        bool isSmall = string.Equals(sizeKey, "Small", StringComparison.OrdinalIgnoreCase);
        bool isMedium = string.Equals(sizeKey, "Medium", StringComparison.OrdinalIgnoreCase);

        if (isSmall)
        {
            const double barH = 15;
            var header = new Grid
            {
                Height = barH,
                VerticalAlignment = VerticalAlignment.Top,
                ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*,Auto")
            };

            header.Children.Add(new Border
            {
                Width = 11,
                Height = barH,
                Background = new SolidColorBrush(p.Primary),
                CornerRadius = new CornerRadius(barH / 2.0, 2, 2, barH / 2.0),
                Margin = new Thickness(0, 0, 5, 0)
            });

            var titleTb = new TextBlock
            {
                Text = upperTitle,
                FontFamily = lcarsFont,
                FontSize = 11,
                FontWeight = FontWeight.Bold,
                LetterSpacing = 0.8,
                Foreground = new SolidColorBrush(p.Primary),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 5, 0)
            };
            Grid.SetColumn(titleTb, 1);
            header.Children.Add(titleTb);

            var rule = new Border
            {
                Height = 5,
                Background = new SolidColorBrush(p.Info),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 4, 0)
            };
            Grid.SetColumn(rule, 2);
            header.Children.Add(rule);

            var cap = CreateTrailingCap(cleanBadge, badgeFill, barH, lcarsFont, true);
            Grid.SetColumn(cap, 3);
            header.Children.Add(cap);

            chromeHost.Children.Add(header);
            contentHost.Margin = new Thickness(6, 26, 6, 8);
            return;
        }

        double armW = isMedium ? 6.0 : 7.5;
        const double topBarH = 16.0;
        const double bottomBarH = 4.0;
        const double elbowStubW = 28.0;
        const double topElbowH = topBarH + 14.0;
        const double bottomElbowH = bottomBarH + 13.0;

        // 1. Vertical segmented left rail strictly between top and bottom elbows
        var rail = new Grid
        {
            Width = armW,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Stretch,
            Margin = new Thickness(0, topElbowH + 2.5, 0, bottomElbowH + 2.5)
        };
        if (isMedium)
        {
            rail.Children.Add(new Border
            {
                Background = new SolidColorBrush(p.Secondary),
                CornerRadius = new CornerRadius(1.5)
            });
        }
        else
        {
            rail.RowDefinitions = new RowDefinitions("*,34");
            rail.Children.Add(new Border
            {
                Background = new SolidColorBrush(p.Secondary),
                CornerRadius = new CornerRadius(1.5),
                Margin = new Thickness(0, 0, 0, 2.5)
            });
            var seg2 = new Border
            {
                Background = new SolidColorBrush(p.Accent),
                CornerRadius = new CornerRadius(1.5)
            };
            Grid.SetRow(seg2, 1);
            rail.Children.Add(seg2);
        }
        chromeHost.Children.Add(rail);

        // 2. Top-left curved elbow
        var topElbow = CreateElbowPath(true, elbowStubW, topElbowH, armW, topBarH, 13.0, 5.5, p.Primary);
        topElbow.HorizontalAlignment = HorizontalAlignment.Left;
        topElbow.VerticalAlignment = VerticalAlignment.Top;
        chromeHost.Children.Add(topElbow);

        // 3. Bottom-left curved elbow
        var bottomElbow = CreateElbowPath(false, elbowStubW, bottomElbowH, armW, bottomBarH, 13.0, 4.5, p.Info);
        bottomElbow.HorizontalAlignment = HorizontalAlignment.Left;
        bottomElbow.VerticalAlignment = VerticalAlignment.Bottom;
        chromeHost.Children.Add(bottomElbow);

        // 4. Top header bar: title + horizontal rule + trailing badge pill
        var topHeader = new Grid
        {
            Height = topBarH,
            Margin = new Thickness(elbowStubW + 6, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Top,
            ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto")
        };
        topHeader.Children.Add(new TextBlock
        {
            Text = upperTitle,
            FontFamily = lcarsFont,
            FontSize = 12,
            FontWeight = FontWeight.Bold,
            LetterSpacing = 1.0,
            Foreground = new SolidColorBrush(p.Primary),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 7, 0)
        });
        var topRule = new Border
        {
            Height = 6,
            Background = new SolidColorBrush(p.Info),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 5, 0)
        };
        Grid.SetColumn(topRule, 1);
        topHeader.Children.Add(topRule);

        var trailing = CreateTrailingCap(cleanBadge, badgeFill, topBarH, lcarsFont, false);
        Grid.SetColumn(trailing, 2);
        topHeader.Children.Add(trailing);
        chromeHost.Children.Add(topHeader);

        // 5. Bottom segmented footer rule
        var footer = new Grid
        {
            Height = bottomBarH,
            Margin = new Thickness(elbowStubW + 3, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Bottom,
            ColumnDefinitions = new ColumnDefinitions("*,3,44,3,18"),
            ColumnSpacing = 0
        };
        footer.Children.Add(new Border { Background = new SolidColorBrush(p.Primary), CornerRadius = new CornerRadius(1) });
        var f2 = new Border { Background = new SolidColorBrush(p.Secondary), CornerRadius = new CornerRadius(1) };
        Grid.SetColumn(f2, 2);
        footer.Children.Add(f2);
        var f3 = new Border { Background = new SolidColorBrush(p.Accent), CornerRadius = new CornerRadius(1, bottomBarH / 2.0, bottomBarH / 2.0, 1) };
        Grid.SetColumn(f3, 4);
        footer.Children.Add(f3);
        chromeHost.Children.Add(footer);

        contentHost.Margin = new Thickness(18, 28, 10, 16);
    }

    private static Control CreateTrailingCap(string? badge, Color fill, double barH, FontFamily lcarsFont, bool isSmall)
    {
        if (string.IsNullOrEmpty(badge))
        {
            return new Border
            {
                Width = isSmall ? 12 : 16,
                Height = barH,
                Background = new SolidColorBrush(fill),
                CornerRadius = new CornerRadius(2, barH / 2.0, barH / 2.0, 2)
            };
        }

        return new Border
        {
            Height = barH,
            Padding = new Thickness(isSmall ? 6 : 8, 0),
            Background = new SolidColorBrush(fill),
            CornerRadius = new CornerRadius(2, barH / 2.0, barH / 2.0, 2),
            Child = new TextBlock
            {
                Text = badge,
                FontFamily = lcarsFont,
                FontSize = isSmall ? 9.0 : 9.5,
                FontWeight = FontWeight.Bold,
                Foreground = Brushes.Black,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
    }
}
