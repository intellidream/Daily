using System.Linq;
using System.Runtime.CompilerServices;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Daily_WinUI.Services;

/// <summary>
/// Shared LCARS chrome styling helper for WinUI 3 hub detail pages (Waves C1/C2/C3).
/// Strictly restores default Liquid Glass visuals when LCARS is inactive.
/// </summary>
public static class LcarsHubChromeHelper
{
    public static FontFamily? TryGetLcarsFont() =>
        Application.Current.Resources.TryGetValue("LcarsFont", out var lf) ? lf as FontFamily : null;

    public static void StyleRootGrid(Panel? root, bool isLcars, LcarsPalette p)
    {
        if (root == null) return;
        root.Background = isLcars
            ? new SolidColorBrush(Colors.Black)
            : new SolidColorBrush(Colors.Transparent);
    }

    public static void StyleHeaderTitle(
        TextBlock? title,
        string lcarsText,
        string glassText,
        bool isLcars,
        LcarsPalette p)
    {
        if (title == null) return;
        var lcarsFont = TryGetLcarsFont();
        title.Text = isLcars ? lcarsText : glassText;
        title.FontFamily = isLcars && lcarsFont != null ? lcarsFont : new FontFamily("Segoe UI Variable Display");
        title.CharacterSpacing = isLcars ? 80 : 0;
        if (isLcars)
        {
            title.Foreground = new SolidColorBrush(p.Primary);
        }
        else
        {
            title.ClearValue(TextBlock.ForegroundProperty);
        }
    }

    public static void StyleHeaderSubtitle(
        TextBlock? subtitle,
        string lcarsText,
        string glassText,
        bool isLcars,
        LcarsPalette p)
    {
        if (subtitle == null) return;
        subtitle.Text = isLcars ? lcarsText : glassText;
        if (isLcars)
        {
            subtitle.Foreground = new SolidColorBrush(p.TextMuted);
        }
        else
        {
            subtitle.ClearValue(TextBlock.ForegroundProperty);
        }
    }

    public static void StyleIconBadge(
        Border? badge,
        FontIcon? glyph,
        Color glassGlyphColor,
        bool isLcars,
        LcarsPalette p)
    {
        if (badge == null) return;
        if (isLcars)
        {
            badge.Background = new SolidColorBrush(p.Primary);
            badge.BorderThickness = new Thickness(0);
            badge.CornerRadius = new CornerRadius(10, 3, 3, 10);
            if (glyph != null) glyph.Foreground = new SolidColorBrush(p.TextOnBar);
        }
        else
        {
            badge.ClearValue(Border.BackgroundProperty);
            badge.ClearValue(Border.BorderBrushProperty);
            badge.BorderThickness = new Thickness(0);
            badge.CornerRadius = new CornerRadius(20);
            if (glyph != null) glyph.Foreground = new SolidColorBrush(glassGlyphColor);
        }
    }

    public static void StyleBackButton(Button? button, FontIcon? glyph, bool isLcars, LcarsPalette p)
    {
        if (button == null) return;
        if (isLcars)
        {
            button.Background = new SolidColorBrush(p.Secondary);
            button.BorderThickness = new Thickness(0);
            button.CornerRadius = new CornerRadius(14, 3, 3, 14);
            if (glyph != null) glyph.Foreground = new SolidColorBrush(p.TextOnBar);
        }
        else
        {
            button.ClearValue(Control.BackgroundProperty);
            button.ClearValue(Control.BorderBrushProperty);
            button.BorderThickness = new Thickness(1);
            button.CornerRadius = new CornerRadius(19);
            if (glyph != null) glyph.ClearValue(IconElement.ForegroundProperty);
        }
    }

    public static void StyleActionButton(Button? button, FontIcon? glyph, Color lcarsFill, bool isLcars, LcarsPalette p)
    {
        if (button == null) return;
        if (isLcars)
        {
            button.Background = new SolidColorBrush(lcarsFill);
            button.Foreground = new SolidColorBrush(p.TextOnBar);
            button.BorderThickness = new Thickness(0);
            button.CornerRadius = new CornerRadius(4, 14, 14, 4);
            var lcarsFont = TryGetLcarsFont();
            if (lcarsFont != null) button.FontFamily = lcarsFont;
            if (glyph != null) glyph.Foreground = new SolidColorBrush(p.TextOnBar);
        }
        else
        {
            button.ClearValue(Control.BackgroundProperty);
            button.ClearValue(Control.ForegroundProperty);
            button.ClearValue(Control.BorderBrushProperty);
            button.ClearValue(Control.FontFamilyProperty);
            button.BorderThickness = new Thickness(1);
            button.CornerRadius = new CornerRadius(19);
            if (glyph != null) glyph.ClearValue(IconElement.ForegroundProperty);
        }
    }

    public static void StyleSurfaceBorder(Border? border, Color accentBar, bool isLcars, LcarsPalette p, double glassCornerRadius = 16)
    {
        if (border == null) return;
        if (isLcars)
        {
            border.Background = new SolidColorBrush(p.SurfaceElevated);
            border.BorderBrush = new SolidColorBrush(accentBar);
            border.BorderThickness = new Thickness(4, 0, 0, 0);
            border.CornerRadius = new CornerRadius(2, 10, 10, 2);
        }
        else
        {
            border.ClearValue(Border.BackgroundProperty);
            border.ClearValue(Border.BorderBrushProperty);
            border.BorderThickness = new Thickness(1);
            border.CornerRadius = new CornerRadius(glassCornerRadius);
        }
    }

    public static void StyleRuleSegments(
        UIElement? container,
        Border? seg1,
        Border? seg2,
        Border? seg3,
        Border? seg4,
        bool isLcars,
        LcarsPalette p)
    {
        if (container == null) return;
        container.Visibility = isLcars ? Visibility.Visible : Visibility.Collapsed;
        if (!isLcars) return;
        if (seg1 != null) seg1.Background = new SolidColorBrush(p.Primary);
        if (seg2 != null) seg2.Background = new SolidColorBrush(p.Secondary);
        if (seg3 != null) seg3.Background = new SolidColorBrush(p.Accent);
        if (seg4 != null) seg4.Background = new SolidColorBrush(p.Info);
    }

    private sealed class RuleRowState
    {
        public bool ClearAllRowsOnExit { get; init; }
        public RowDefinition? AddedRuleRow { get; init; }
    }

    private static readonly ConditionalWeakTable<Grid, RuleRowState> _gridsWithAddedRuleRow = new();

    /// <summary>
    /// Creates a compact 4-segment LCARS horizontal rule bar ready to insert into a dedicated row below header controls.
    /// </summary>
    public static Grid CreateSegmentedRule(string label, LcarsPalette p, string name = "LcarsHeaderRule")
    {
        var grid = new Grid
        {
            Name = name,
            Height = 14,
            ColumnSpacing = 4,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 8, 0, 2)
        };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });

        var seg1 = new Border { Height = 6, VerticalAlignment = VerticalAlignment.Center, Background = new SolidColorBrush(p.Secondary), CornerRadius = new CornerRadius(3, 0, 0, 3) };
        var seg2 = new Border { Height = 6, VerticalAlignment = VerticalAlignment.Center, Background = new SolidColorBrush(p.Accent) };
        var lcarsFont = TryGetLcarsFont();
        var text = new TextBlock
        {
            Text = label,
            Foreground = new SolidColorBrush(p.Primary),
            FontFamily = lcarsFont ?? new FontFamily("Segoe UI Variable Display"),
            FontWeight = Microsoft.UI.Text.FontWeights.Bold,
            FontSize = 10.5,
            CharacterSpacing = 60,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(4, 0, 4, 0)
        };
        var seg3 = new Border { Height = 6, VerticalAlignment = VerticalAlignment.Center, Background = new SolidColorBrush(p.Info) };
        var seg4 = new Border { Height = 6, VerticalAlignment = VerticalAlignment.Center, Background = new SolidColorBrush(p.Primary), CornerRadius = new CornerRadius(0, 3, 3, 0) };

        Grid.SetColumn(seg1, 0);
        Grid.SetColumn(seg2, 1);
        Grid.SetColumn(text, 2);
        Grid.SetColumn(seg3, 3);
        Grid.SetColumn(seg4, 4);

        grid.Children.Add(seg1);
        grid.Children.Add(seg2);
        grid.Children.Add(text);
        grid.Children.Add(seg3);
        grid.Children.Add(seg4);

        return grid;
    }

    public static void ApplyRuleToHeaderGrid(Grid? headerGrid, string label, bool isLcars, LcarsPalette p)
    {
        if (headerGrid == null) return;
        var existing = headerGrid.FindName("LcarsDynamicHeaderRule") as FrameworkElement
                       ?? headerGrid.Children.OfType<Grid>().FirstOrDefault(g => g.Name == "LcarsDynamicHeaderRule");
        if (existing != null)
        {
            headerGrid.Children.Remove(existing);
        }

        if (!isLcars)
        {
            // Restore original Liquid Glass row layout cleanly
            if (_gridsWithAddedRuleRow.TryGetValue(headerGrid, out var state))
            {
                _gridsWithAddedRuleRow.Remove(headerGrid);
                if (state.ClearAllRowsOnExit)
                {
                    headerGrid.RowDefinitions.Clear();
                }
                else if (state.AddedRuleRow != null)
                {
                    headerGrid.RowDefinitions.Remove(state.AddedRuleRow);
                }
            }
            return;
        }

        // Ensure a dedicated row strictly BELOW all Row 0 header controls so the LCARS rule never overlaps buttons or subtitles.
        int targetRow;
        if (_gridsWithAddedRuleRow.TryGetValue(headerGrid, out var existingState) &&
            existingState.AddedRuleRow != null &&
            headerGrid.RowDefinitions.Contains(existingState.AddedRuleRow))
        {
            targetRow = headerGrid.RowDefinitions.IndexOf(existingState.AddedRuleRow);
        }
        else if (headerGrid.RowDefinitions.Count == 0)
        {
            var row0Height = headerGrid.VerticalAlignment == VerticalAlignment.Stretch
                ? new GridLength(1, GridUnitType.Star)
                : GridLength.Auto;
            var ruleRow = new RowDefinition { Height = GridLength.Auto };
            headerGrid.RowDefinitions.Add(new RowDefinition { Height = row0Height });
            headerGrid.RowDefinitions.Add(ruleRow);
            _gridsWithAddedRuleRow.AddOrUpdate(headerGrid, new RuleRowState { ClearAllRowsOnExit = true, AddedRuleRow = ruleRow });
            targetRow = 1;
        }
        else
        {
            var ruleRow = new RowDefinition { Height = GridLength.Auto };
            headerGrid.RowDefinitions.Add(ruleRow);
            _gridsWithAddedRuleRow.AddOrUpdate(headerGrid, new RuleRowState { ClearAllRowsOnExit = false, AddedRuleRow = ruleRow });
            targetRow = headerGrid.RowDefinitions.Count - 1;
        }

        var rule = CreateSegmentedRule(label, p, "LcarsDynamicHeaderRule");
        if (headerGrid.ColumnDefinitions.Count > 1)
        {
            Grid.SetColumnSpan(rule, headerGrid.ColumnDefinitions.Count);
        }
        Grid.SetRow(rule, targetRow);
        headerGrid.Children.Add(rule);
    }
}
