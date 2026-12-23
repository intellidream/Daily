using System;
using Daily_WinUI.Services;
using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Windows.UI;

namespace Daily_WinUI.DesktopWidgets
{
    /// <summary>
    /// Shared Star Trek LCARS frame &amp; interior styler for all 10 Windows 11 standalone
    /// desktop widgets hosted in Daily.WidgetsHost.exe (and in-app fallback).
    /// Strictly zero-op when Liquid Glass is active and strictly preserves Loreen Veil fonts.
    /// </summary>
    public static class DesktopWidgetLcarsStyler
    {
        private static readonly Color DataBayFillColor = Color.FromArgb(0xFF, 0x0B, 0x0E, 0x16);
        private static readonly Color GaugeTrackColor = Color.FromArgb(0xFF, 0x18, 0x1C, 0x26);
        private static readonly Color PureBlack = Color.FromArgb(0xFF, 0x00, 0x00, 0x00);

        public static AppUiSkin ActiveSkin => AppUiSkinExtensions.Parse(SettingsService.Load().UiSkin);
        public static bool IsLcars => ActiveSkin.IsLcars();
        public static LcarsPalette ActivePalette => LcarsPalette.ForSkin(ActiveSkin);

        public static FontFamily LcarsFont
        {
            get
            {
                try
                {
                    if (Application.Current?.Resources?.TryGetValue("LcarsFont", out var f) == true && f is FontFamily ff)
                    {
                        return ff;
                    }
                }
                catch { }
                return new FontFamily("ms-appx:///Assets/Fonts/Antonio-Regular.ttf#Antonio");
            }
        }

        public static string GetDefaultTitle(DesktopWidgetType type) => type switch
        {
            DesktopWidgetType.Combined => "DAYONE",
            DesktopWidgetType.Bubbles => "BUBBLES",
            DesktopWidgetType.Smokes => "SMOKES",
            DesktopWidgetType.Money => "MONEY",
            DesktopWidgetType.Sleep => "SLEEP",
            DesktopWidgetType.Stress => "STRESS",
            DesktopWidgetType.Readiness => "READINESS",
            DesktopWidgetType.Cosmos => "COSMOS",
            DesktopWidgetType.TagDos => "TAGDOS",
            DesktopWidgetType.Poesis => "PERSONAL LOG",
            DesktopWidgetType.Weather => "WEATHER",
            _ => "DAYONE"
        };

        /// <summary>
        /// Builds a pure vector Starfleet LCARS L-elbow path matching SwiftUI LCARSElbowShape.
        /// Zero blur, zero rasterization, crisp on any DPI.
        /// </summary>
        public static Microsoft.UI.Xaml.Shapes.Path CreateElbowPath(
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

            var figure = new PathFigure { IsClosed = true, IsFilled = true };
            if (isTopLeft)
            {
                figure.StartPoint = new Point(0, h);
                figure.Segments.Add(new LineSegment { Point = new Point(0, rOut) });
                figure.Segments.Add(new QuadraticBezierSegment { Point1 = new Point(0, 0), Point2 = new Point(rOut, 0) });
                figure.Segments.Add(new LineSegment { Point = new Point(w, 0) });
                figure.Segments.Add(new LineSegment { Point = new Point(w, b) });
                figure.Segments.Add(new LineSegment { Point = new Point(a + rIn, b) });
                figure.Segments.Add(new QuadraticBezierSegment { Point1 = new Point(a, b), Point2 = new Point(a, b + rIn) });
                figure.Segments.Add(new LineSegment { Point = new Point(a, h) });
            }
            else
            {
                figure.StartPoint = new Point(0, 0);
                figure.Segments.Add(new LineSegment { Point = new Point(0, h - rOut) });
                figure.Segments.Add(new QuadraticBezierSegment { Point1 = new Point(0, h), Point2 = new Point(rOut, h) });
                figure.Segments.Add(new LineSegment { Point = new Point(w, h) });
                figure.Segments.Add(new LineSegment { Point = new Point(w, h - b) });
                figure.Segments.Add(new LineSegment { Point = new Point(a + rIn, h - b) });
                figure.Segments.Add(new QuadraticBezierSegment { Point1 = new Point(a, h - b), Point2 = new Point(a, h - b - rIn) });
                figure.Segments.Add(new LineSegment { Point = new Point(a, 0) });
            }

            var geometry = new PathGeometry();
            geometry.Figures.Add(figure);

            return new Microsoft.UI.Xaml.Shapes.Path
            {
                Width = w,
                Height = h,
                Data = geometry,
                Fill = new SolidColorBrush(fill),
                Stretch = Stretch.None,
                IsHitTestVisible = false
            };
        }

        /// <summary>
        /// Styles an active desktop widget UserControl interior for Star Trek LCARS.
        /// Strictly no-op when Liquid Glass is active.
        /// </summary>
        public static void ApplyLcarsInterior(FrameworkElement root, DesktopWidgetSize size, Color primaryAccent)
        {
            if (!IsLcars) return;

            var palette = ActivePalette;
            var lcarsFont = LcarsFont;

            Grid? outerGrid = (root as UserControl)?.Content as Grid ?? root as Grid;
            if (outerGrid != null)
            {
                outerGrid.Padding = size == DesktopWidgetSize.Small
                    ? new Thickness(10, 4, 10, 8)
                    : new Thickness(6, 4, 10, 4);

                foreach (var child in outerGrid.Children)
                {
                    if (child is Grid layoutGrid && layoutGrid.Visibility == Visibility.Visible)
                    {
                        StyleActiveLayoutGrid(layoutGrid, primaryAccent, palette, lcarsFont);
                    }
                }
            }
        }

        private static void StyleActiveLayoutGrid(Grid layoutGrid, Color primaryAccent, LcarsPalette palette, FontFamily lcarsFont)
        {
            // Suppress duplicate Row-0 title header inside the active layout so the top LCARS frame bar owns the title cleanly.
            if (layoutGrid.RowDefinitions.Count >= 2)
            {
                foreach (var child in layoutGrid.Children)
                {
                    if (child is FrameworkElement fe && Grid.GetRow(fe) == 0 && IsDuplicateHeaderElement(fe))
                    {
                        fe.Visibility = Visibility.Collapsed;
                    }
                }
            }

            WalkAndStyleElement(layoutGrid, primaryAccent, palette, lcarsFont, insideButton: false);
        }

        private static bool IsDuplicateHeaderElement(FrameworkElement fe)
        {
            if (fe is StackPanel sp)
            {
                return sp.Orientation == Orientation.Horizontal;
            }
            if (fe is Grid g)
            {
                return g.RowDefinitions.Count == 0 && g.ColumnDefinitions.Count == 0;
            }
            return false;
        }

        private static void WalkAndStyleElement(DependencyObject element, Color primaryAccent, LcarsPalette palette, FontFamily lcarsFont, bool insideButton)
        {
            if (element is FrameworkElement fe && fe.Visibility == Visibility.Collapsed)
            {
                return;
            }

            if (element is Button btn)
            {
                StyleCommandButton(btn, primaryAccent, palette, lcarsFont);
                return;
            }

            if (element is ProgressRing ring)
            {
                ring.Background = new SolidColorBrush(GaugeTrackColor);
                return;
            }

            if (element is ProgressBar bar)
            {
                bar.Background = new SolidColorBrush(GaugeTrackColor);
                bar.CornerRadius = new CornerRadius(2);
                bar.Height = Math.Max(bar.Height, 6);
                return;
            }

            if (element is TextBlock tb)
            {
                StyleTextBlock(tb, lcarsFont, insideButton);
                return;
            }

            if (element is Border border)
            {
                StyleDataBayBorder(border, primaryAccent);
                if (border.Child != null)
                {
                    WalkAndStyleElement(border.Child, primaryAccent, palette, lcarsFont, insideButton);
                }
                return;
            }

            if (element is Panel panel)
            {
                foreach (var child in panel.Children)
                {
                    WalkAndStyleElement(child, primaryAccent, palette, lcarsFont, insideButton);
                }
                return;
            }

            if (element is ContentControl cc && cc.Content is DependencyObject contentObj)
            {
                WalkAndStyleElement(contentObj, primaryAccent, palette, lcarsFont, insideButton);
            }
        }

        private static void StyleDataBayBorder(Border border, Color primaryAccent)
        {
            // Leave tiny square/circular icon badges & jewel action slots untouched
            if (!double.IsNaN(border.Width) && border.Width > 0 && border.Width <= 40 &&
                !double.IsNaN(border.Height) && border.Height > 0 && border.Height <= 40)
            {
                // For TagDoS jewel slots (20x20), square them subtly into crisp LCARS caps
                if (border.Width <= 24 && border.Height <= 24 && border.CornerRadius.TopLeft >= 8)
                {
                    border.CornerRadius = new CornerRadius(4);
                }
                return;
            }

            if (border.Background is not SolidColorBrush sb) return;
            var c = sb.Color;

            // Detect translucent glass card / chip / pill surfaces (alpha 0x0A .. 0x35)
            if (c.A >= 0x0A && c.A <= 0x35)
            {
                bool isNeutralWhite = c.R >= 0xF0 && c.G >= 0xF0 && c.B >= 0xF0;
                Color accentBar = isNeutralWhite
                    ? primaryAccent
                    : Color.FromArgb(0xFF, c.R, c.G, c.B);

                // Keep compact single-line chips flat with a 2px accent bar; larger bays get a 3px bar
                bool isCompact = border.Padding.Top <= 4 && border.Padding.Bottom <= 4;
                border.Background = new SolidColorBrush(DataBayFillColor);
                border.CornerRadius = new CornerRadius(3);
                border.BorderThickness = new Thickness(isCompact ? 2 : 3, 0, 0, 0);
                border.BorderBrush = new SolidColorBrush(accentBar);
            }
        }

        private static void StyleCommandButton(Button btn, Color primaryAccent, LcarsPalette palette, FontFamily lcarsFont)
        {
            // Determine position inside parent Grid for asymmetrical LCARS command strip caps
            CornerRadius cr = new CornerRadius(12);
            if (btn.Parent is Grid parentGrid)
            {
                int colCount = parentGrid.ColumnDefinitions.Count;
                int col = Grid.GetColumn(btn);
                if (colCount <= 1)
                {
                    cr = new CornerRadius(12);
                }
                else if (col == 0)
                {
                    cr = new CornerRadius(12, 2, 2, 12);
                }
                else if (col >= colCount - 1)
                {
                    cr = new CornerRadius(2, 12, 12, 2);
                }
                else
                {
                    cr = new CornerRadius(2);
                }
            }

            // Preserve semantic color from BorderBrush or Background RGB (e.g., Coffee amber, Water cyan, Cig red, Heat blue)
            Color semanticFill = primaryAccent;
            if (btn.BorderBrush is SolidColorBrush bb && !(bb.Color.R == 0xFF && bb.Color.G == 0xFF && bb.Color.B == 0xFF))
            {
                semanticFill = Color.FromArgb(0xFF, bb.Color.R, bb.Color.G, bb.Color.B);
            }
            else if (btn.Background is SolidColorBrush bg)
            {
                if (bg.Color.R == 0xFF && bg.Color.G == 0xFF && bg.Color.B == 0xFF)
                {
                    semanticFill = palette.Secondary;
                }
                else
                {
                    semanticFill = Color.FromArgb(0xFF, bg.Color.R, bg.Color.G, bg.Color.B);
                }
            }

            btn.Background = new SolidColorBrush(semanticFill);
            btn.Foreground = new SolidColorBrush(PureBlack);
            btn.BorderThickness = new Thickness(0);
            btn.CornerRadius = cr;

            if (btn.Content is DependencyObject content)
            {
                ApplyBlackInkRecursive(content, lcarsFont);
            }
        }

        private static void ApplyBlackInkRecursive(DependencyObject obj, FontFamily lcarsFont)
        {
            if (obj is TextBlock tb)
            {
                tb.Foreground = new SolidColorBrush(PureBlack);
                tb.FontWeight = FontWeights.Bold;
                if (!IsLoreenFont(tb) && !string.IsNullOrEmpty(tb.Text))
                {
                    tb.FontFamily = lcarsFont;
                    tb.Text = tb.Text.ToUpperInvariant();
                }
                return;
            }
            if (obj is FontIcon fi)
            {
                fi.Foreground = new SolidColorBrush(PureBlack);
                return;
            }
            if (obj is Panel panel)
            {
                foreach (var child in panel.Children)
                {
                    ApplyBlackInkRecursive(child, lcarsFont);
                }
                return;
            }
            if (obj is Border b && b.Child != null)
            {
                ApplyBlackInkRecursive(b.Child, lcarsFont);
            }
        }

        private static void StyleTextBlock(TextBlock tb, FontFamily lcarsFont, bool insideButton)
        {
            // CRITICAL: Never override Loreen Veil script font on TagDoS widgets!
            if (IsLoreenFont(tb)) return;

            tb.FontFamily = lcarsFont;
            if (insideButton)
            {
                tb.Foreground = new SolidColorBrush(PureBlack);
                tb.FontWeight = FontWeights.Bold;
            }
        }

        public static bool IsLoreenFont(TextBlock tb)
        {
            var src = tb.FontFamily?.Source;
            return !string.IsNullOrEmpty(src) && src.Contains("Loreen", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Renders a TagDoS LCARS stream bay card style without touching Loreen Veil text glyphs.
        /// </summary>
        public static void StyleTagdosStreamCard(Border card, Color accentColor)
        {
            if (!IsLcars) return;
            card.Background = new SolidColorBrush(DataBayFillColor);
            card.CornerRadius = new CornerRadius(4);
            card.BorderThickness = new Thickness(3, 0, 0, 0);
            card.BorderBrush = new SolidColorBrush(Color.FromArgb(0xFF, accentColor.R, accentColor.G, accentColor.B));
        }

        /// <summary>
        /// Formats a compact EUR/RON balance badge string for the Money widget LCARS header bar.
        /// </summary>
        public static string FormatCompactMoneyBadge(double value, string suffix)
        {
            if (Math.Abs(value) >= 1_000_000) return $"{value / 1_000_000.0:0.0}M {suffix}";
            if (Math.Abs(value) >= 1_000) return $"{value / 1_000.0:0.0}K {suffix}";
            return $"{value:0} {suffix}";
        }
    }
}
