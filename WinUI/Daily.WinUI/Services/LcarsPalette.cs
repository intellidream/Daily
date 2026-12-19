using Microsoft.UI;
using Windows.UI;

namespace Daily_WinUI.Services;

public enum AppUiSkin
{
    LiquidGlass = 0,
    LcarsClassic = 1,
    LcarsPicard = 2
}

public static class AppUiSkinExtensions
{
    public const string LiquidGlassKey = "LiquidGlass";
    public const string LcarsClassicKey = "LcarsClassic";
    public const string LcarsPicardKey = "LcarsPicard";

    public static bool IsLcars(this AppUiSkin skin) =>
        skin is AppUiSkin.LcarsClassic or AppUiSkin.LcarsPicard;

    public static string ToStorageKey(this AppUiSkin skin) => skin switch
    {
        AppUiSkin.LcarsClassic => LcarsClassicKey,
        AppUiSkin.LcarsPicard => LcarsPicardKey,
        _ => LiquidGlassKey
    };

    public static string DisplayName(this AppUiSkin skin) => skin switch
    {
        AppUiSkin.LcarsClassic => "LCARS Classic (TNG)",
        AppUiSkin.LcarsPicard => "LCARS Modern (Picard)",
        _ => "Liquid Glass"
    };

    public static string ShortLabel(this AppUiSkin skin) => skin switch
    {
        AppUiSkin.LcarsClassic => "LCARS TNG",
        AppUiSkin.LcarsPicard => "LCARS PICARD",
        _ => "LIQUID GLASS"
    };

    public static AppUiSkin Parse(string? key) => key switch
    {
        LcarsClassicKey or "lcars_classic" or "lcarsClassic" => AppUiSkin.LcarsClassic,
        LcarsPicardKey or "lcars_picard" or "lcarsPicard" => AppUiSkin.LcarsPicard,
        _ => AppUiSkin.LiquidGlass
    };
}

public sealed class LcarsPalette
{
    public AppUiSkin Skin { get; init; }
    public string Name { get; init; } = string.Empty;
    public Color Canvas { get; init; }
    public Color Surface { get; init; }
    public Color SurfaceElevated { get; init; }
    public Color Primary { get; init; }
    public Color Secondary { get; init; }
    public Color Accent { get; init; }
    public Color Info { get; init; }
    public Color Highlight { get; init; }
    public Color Alert { get; init; }
    public Color TextPrimary { get; init; }
    public Color TextMuted { get; init; }
    public Color TextOnBar { get; init; }

    public string CanvasHex { get; init; } = "#000000";
    public string SurfaceHex { get; init; } = "#0D0D12";
    public string PrimaryHex { get; init; } = "#FF9900";
    public string SecondaryHex { get; init; } = "#FFCC99";
    public string AccentHex { get; init; } = "#CC99CC";
    public string InfoHex { get; init; } = "#9999FF";
    public string HighlightHex { get; init; } = "#99CCFF";
    public string AlertHex { get; init; } = "#CC4444";

    public static readonly LcarsPalette Classic = new()
    {
        Skin = AppUiSkin.LcarsClassic,
        Name = "LCARS CLASSIC (TNG)",
        Canvas = Color.FromArgb(0xFF, 0x00, 0x00, 0x00),
        Surface = Color.FromArgb(0xFF, 0x0D, 0x0D, 0x12),
        SurfaceElevated = Color.FromArgb(0xFF, 0x16, 0x16, 0x1F),
        Primary = Color.FromArgb(0xFF, 0xFF, 0x99, 0x00),
        Secondary = Color.FromArgb(0xFF, 0xFF, 0xCC, 0x99),
        Accent = Color.FromArgb(0xFF, 0xCC, 0x99, 0xCC),
        Info = Color.FromArgb(0xFF, 0x99, 0x99, 0xFF),
        Highlight = Color.FromArgb(0xFF, 0x99, 0xCC, 0xFF),
        Alert = Color.FromArgb(0xFF, 0xCC, 0x44, 0x44),
        TextPrimary = Color.FromArgb(0xFF, 0xFF, 0xEE, 0xCC),
        TextMuted = Color.FromArgb(0xFF, 0xCC, 0x99, 0x66),
        TextOnBar = Colors.Black,
        CanvasHex = "#000000",
        SurfaceHex = "#0D0D12",
        PrimaryHex = "#FF9900",
        SecondaryHex = "#FFCC99",
        AccentHex = "#CC99CC",
        InfoHex = "#9999FF",
        HighlightHex = "#99CCFF",
        AlertHex = "#CC4444"
    };

    public static readonly LcarsPalette Picard = new()
    {
        Skin = AppUiSkin.LcarsPicard,
        Name = "LCARS MODERN (PICARD)",
        Canvas = Color.FromArgb(0xFF, 0x00, 0x00, 0x00),
        Surface = Color.FromArgb(0xFF, 0x08, 0x0C, 0x14),
        SurfaceElevated = Color.FromArgb(0xFF, 0x10, 0x17, 0x24),
        Primary = Color.FromArgb(0xFF, 0x55, 0xCC, 0xFF),
        Secondary = Color.FromArgb(0xFF, 0xF5, 0xA6, 0x23),
        Accent = Color.FromArgb(0xFF, 0x4F, 0x8B, 0xFF),
        Info = Color.FromArgb(0xFF, 0x7C, 0xA6, 0xD8),
        Highlight = Color.FromArgb(0xFF, 0x88, 0xE0, 0xFF),
        Alert = Color.FromArgb(0xFF, 0xFF, 0x3B, 0x30),
        TextPrimary = Color.FromArgb(0xFF, 0xE8, 0xF4, 0xFF),
        TextMuted = Color.FromArgb(0xFF, 0x88, 0xB8, 0xD8),
        TextOnBar = Colors.Black,
        CanvasHex = "#000000",
        SurfaceHex = "#080C14",
        PrimaryHex = "#55CCFF",
        SecondaryHex = "#F5A623",
        AccentHex = "#4F8BFF",
        InfoHex = "#7CA6D8",
        HighlightHex = "#88E0FF",
        AlertHex = "#FF3B30"
    };

    public static LcarsPalette ForSkin(AppUiSkin skin) => skin switch
    {
        AppUiSkin.LcarsPicard => Picard,
        _ => Classic
    };
}

public static class LcarsStardate
{
    public static string NowString() => Format(DateTime.Now);

    public static string Format(DateTime date)
    {
        int yearOffset = date.Year - 1966;
        int dayOfYear = date.DayOfYear - 1;
        double totalDays = DateTime.IsLeapYear(date.Year) ? 366.0 : 365.0;
        double frac = (dayOfYear + date.Hour / 24.0 + date.Minute / 1440.0) / totalDays;
        double value = yearOffset * 1000.0 + frac * 1000.0;
        return $"{value:00000.0}";
    }
}
