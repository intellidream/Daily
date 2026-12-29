using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Daily.Linux.Services;

namespace Daily.Linux.Controls;

/// <summary>
/// Reusable macOS GlassCard.swift parity helper for styling Avalonia Border cards with:
/// - Liquid Glass: CornerRadius=20, acrylic #BF080F1E + diagonal specular border + subtle shadow.
/// - LCARS Classic / Picard: Asymmetric CornerRadius(18,4,4,18), p.Surface fill, 5px left bar.
/// </summary>
public static class LiquidGlassCardStyle
{
    public static readonly IBrush GlassFill = new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
        GradientStops =
        [
            new GradientStop(Color.Parse("#C90C1426"), 0.0),
            new GradientStop(Color.Parse("#BF080F1E"), 0.55),
            new GradientStop(Color.Parse("#B5060C18"), 1.0)
        ]
    };

    public static readonly IBrush GlassBorder = new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
        GradientStops =
        [
            new GradientStop(Color.Parse("#59FFFFFF"), 0.0),
            new GradientStop(Color.Parse("#1AFFFFFF"), 0.35),
            new GradientStop(Color.Parse("#05FFFFFF"), 0.65),
            new GradientStop(Color.Parse("#2EFFFFFF"), 1.0)
        ]
    };

    public static void ApplyTo(Border border, AppUiSkin skin, double cornerRadius = 20, bool keepPadding = true)
    {
        if (skin.IsLcars())
        {
            var p = LcarsPalette.ForSkin(skin);
            border.Classes.Remove("glassCard");
            if (!border.Classes.Contains("lcarsCard")) border.Classes.Add("lcarsCard");
            border.CornerRadius = new CornerRadius(Math.Min(cornerRadius, 18), 4, 4, Math.Min(cornerRadius, 18));
            border.Background = new SolidColorBrush(p.Surface);
            border.BorderBrush = new SolidColorBrush(p.Primary);
            border.BorderThickness = new Thickness(5, 1, 1, 1);
            border.BoxShadow = default;
        }
        else
        {
            border.Classes.Remove("lcarsCard");
            if (!border.Classes.Contains("glassCard")) border.Classes.Add("glassCard");
            border.CornerRadius = new CornerRadius(cornerRadius);
            border.Background = GlassFill;
            border.BorderBrush = GlassBorder;
            border.BorderThickness = new Thickness(1);
            border.BoxShadow = BoxShadows.Parse("0 6 14 0 #47000000");
        }
        if (!keepPadding) border.Padding = new Thickness(16);
    }
}
