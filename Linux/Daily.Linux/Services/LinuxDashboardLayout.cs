using System.Text.Json.Serialization;
using Daily.Linux.Controls;

namespace Daily.Linux.Services;

/// <summary>
/// Modular card sizes matching macOS DailyCore DashboardWidgetSize (1x1, 2x1, 1x2, 2x2).
/// </summary>
public enum DashboardCardSize
{
    Small, // 1x1 — half width, 155px height
    Wide,  // 2x1 — full width, auto height (min 116px)
    Tall,  // 1x2 — half width, 324px height
    Large  // 2x2 — full width, 324px height
}

public static class DashboardCardSizeExtensions
{
    public static string ToCode(this DashboardCardSize size) => size switch
    {
        DashboardCardSize.Small => "1x1",
        DashboardCardSize.Tall => "1x2",
        DashboardCardSize.Large => "2x2",
        _ => "2x1"
    };

    public static DashboardCardSize Parse(string? code) => (code ?? "").Trim().ToLowerInvariant() switch
    {
        "1x1" or "small" or "s" => DashboardCardSize.Small,
        "1x2" or "tall" or "t" => DashboardCardSize.Tall,
        "2x2" or "large" or "l" => DashboardCardSize.Large,
        _ => DashboardCardSize.Wide
    };

    public static string DisplayName(this DashboardCardSize size) => size switch
    {
        DashboardCardSize.Small => "Small",
        DashboardCardSize.Wide => "Wide",
        DashboardCardSize.Tall => "Tall",
        DashboardCardSize.Large => "Large",
        _ => "Wide"
    };

    public static string ShortCode(this DashboardCardSize size) => size switch
    {
        DashboardCardSize.Small => "1×1",
        DashboardCardSize.Wide => "2×1",
        DashboardCardSize.Tall => "1×2",
        DashboardCardSize.Large => "2×2",
        _ => "2×1"
    };

    public static DashboardCardSize CycleNext(this DashboardCardSize size) => size switch
    {
        DashboardCardSize.Wide => DashboardCardSize.Small,
        DashboardCardSize.Small => DashboardCardSize.Tall,
        DashboardCardSize.Tall => DashboardCardSize.Large,
        DashboardCardSize.Large => DashboardCardSize.Wide,
        _ => DashboardCardSize.Wide
    };

    public static double? FixedHeight(this DashboardCardSize size) => size switch
    {
        DashboardCardSize.Small => 155,
        DashboardCardSize.Tall => 324,
        DashboardCardSize.Large => 324,
        _ => null
    };
}

/// <summary>
/// Persisted configuration for a single modular card on the Linux Dashboard.
/// </summary>
public sealed class DashboardWidgetItemConfig
{
    public string Id { get; set; } = "";
    public string Size { get; set; } = "2x1";
    public bool IsVisible { get; set; } = true;

    [JsonIgnore]
    public DashboardCardSize ParsedSize => DashboardCardSizeExtensions.Parse(Size);

    public void SetSize(DashboardCardSize size) => Size = size.ToCode();

    public DashboardWidgetItemConfig Clone() => new()
    {
        Id = Id,
        Size = Size,
        IsVisible = IsVisible
    };
}

public sealed record DashboardWidgetMeta(string Id, string Title, string IconPath, string AccentHex, string NavRoute);

/// <summary>
/// Canonical catalog matching macOS DashboardWidgetConfig.defaultLayout order & default sizes (all Wide 2x1),
/// plus Linux's system_orbit telemetry card at the end.
/// </summary>
public static class DashboardWidgetCatalog
{
    public const string Weather = "weather";
    public const string Cosmos = "cosmos";
    public const string News = "news";
    public const string Calendar = "calendar";
    public const string Health = "health";
    public const string Stress = "stress";
    public const string Habits = "habits";
    public const string Finances = "finances";
    public const string TagdosNotes = "tagdos_notes";
    public const string Poesis = "poesis";
    public const string Prism = "prism";
    public const string Positron = "positron";
    public const string SystemOrbit = "system_orbit";

    public static readonly IReadOnlyList<DashboardWidgetMeta> All =
    [
        new(Weather,     "Weather & Atmosphere",      VectorIcons.Weather,  "#00E5FF", "weather"),
        new(Cosmos,      "Cosmos & Night Sky",        VectorIcons.Moon,     "#FDE047", "cosmos"),
        new(News,        "News & Briefings",          VectorIcons.News,     "#4A9EFF", "news"),
        new(Calendar,    "Calendar & Agenda",         VectorIcons.Calendar, "#38BDF8", "calendar"),
        new(Health,      "Health & Vitals",           VectorIcons.Heart,    "#FF2D55", "health"),
        new(Habits,      "Habits & Cravings",         VectorIcons.Drop,     "#00E5FF", "habits"),
        new(Finances,    "Finances & Markets",        VectorIcons.Finances, "#00E676", "finances"),
        new(TagdosNotes, "TagDoS & Notes",            VectorIcons.Tagdos,   "#AF52DE", "tagdos"),
        new(Poesis,      "Poesis & Journal",          VectorIcons.Poesis,   "#C084FC", "poesis"),
        new(Prism,       "Prism & Web Studio",        VectorIcons.Prism,    "#38BDF8", "prism"),
        new(Positron,    "Positron & Agentic Studio", VectorIcons.Positron, "#38BDF8", "positron")
    ];

    private static readonly Dictionary<string, DashboardWidgetMeta> ById =
        All.ToDictionary(m => m.Id, StringComparer.OrdinalIgnoreCase);

    public static DashboardWidgetMeta? Find(string id) =>
        ById.TryGetValue(id, out var m) ? m : null;

    public static List<DashboardWidgetItemConfig> CreateDefaultLayout() =>
        All.Select(m => new DashboardWidgetItemConfig
        {
            Id = m.Id,
            Size = DashboardCardSize.Wide.ToCode(),
            IsVisible = true
        }).ToList();

    /// <summary>
    /// Ensures settings.DashboardWidgets is initialized, migrating legacy ShowDashboard* flags
    /// on first run and appending any missing catalog cards without disturbing user order or sizes.
    /// Returns true if settings were modified and should be persisted.
    /// </summary>
    public static bool EnsureInitialized(LinuxAppSettings settings)
    {
        bool changed = false;
        if (settings.DashboardWidgets == null || settings.DashboardWidgets.Count == 0)
        {
            var layout = CreateDefaultLayout();
            foreach (var item in layout)
                item.IsVisible = ReadLegacyFlag(settings, item.Id);
            settings.DashboardWidgets = layout;
            return true;
        }

        // Remove duplicates or unknown ids while preserving order
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var cleaned = new List<DashboardWidgetItemConfig>(settings.DashboardWidgets.Count);
        foreach (var item in settings.DashboardWidgets)
        {
            if (string.IsNullOrWhiteSpace(item.Id) || !ById.ContainsKey(item.Id))
            {
                changed = true;
                continue;
            }
            if (!seen.Add(item.Id))
            {
                changed = true;
                continue;
            }
            var normalizedSize = DashboardCardSizeExtensions.Parse(item.Size).ToCode();
            if (!string.Equals(item.Size, normalizedSize, StringComparison.Ordinal))
            {
                item.Size = normalizedSize;
                changed = true;
            }
            cleaned.Add(item);
        }

        foreach (var meta in All)
        {
            if (seen.Add(meta.Id))
            {
                cleaned.Add(new DashboardWidgetItemConfig
                {
                    Id = meta.Id,
                    Size = DashboardCardSize.Wide.ToCode(),
                    IsVisible = ReadLegacyFlag(settings, meta.Id)
                });
                changed = true;
            }
        }

        if (changed)
            settings.DashboardWidgets = cleaned;

        return changed;
    }

    public static bool ReadLegacyFlag(LinuxAppSettings s, string id) => id switch
    {
        Weather => s.ShowDashboardWeather,
        Habits => s.ShowDashboardHabits,
        Health => s.ShowDashboardHealth,
        Finances => s.ShowDashboardFinances,
        TagdosNotes => s.ShowDashboardTagdos,
        Cosmos => s.ShowDashboardCosmos,
        News => s.ShowDashboardNews,
        Calendar => s.ShowDashboardCalendar,
        Poesis => s.ShowDashboardPoesis,
        Stress => s.ShowDashboardStress,
        Positron => s.ShowDashboardPositron,
        _ => true
    };

    public static void SyncLegacyVisibilityFlags(LinuxAppSettings s)
    {
        if (s.DashboardWidgets == null) return;
        foreach (var item in s.DashboardWidgets)
        {
            switch (item.Id)
            {
                case Weather: s.ShowDashboardWeather = item.IsVisible; break;
                case Habits: s.ShowDashboardHabits = item.IsVisible; break;
                case Health: s.ShowDashboardHealth = item.IsVisible; break;
                case Finances: s.ShowDashboardFinances = item.IsVisible; break;
                case TagdosNotes: s.ShowDashboardTagdos = item.IsVisible; break;
                case Cosmos: s.ShowDashboardCosmos = item.IsVisible; break;
                case News: s.ShowDashboardNews = item.IsVisible; break;
                case Calendar: s.ShowDashboardCalendar = item.IsVisible; break;
                case Poesis: s.ShowDashboardPoesis = item.IsVisible; break;
                case Stress: s.ShowDashboardStress = item.IsVisible; break;
                case Positron: s.ShowDashboardPositron = item.IsVisible; break;
            }
        }
    }

    public static void ApplyLegacyFlagChange(LinuxAppSettings s, string id, bool visible)
    {
        EnsureInitialized(s);
        var entry = s.DashboardWidgets!.FirstOrDefault(w => string.Equals(w.Id, id, StringComparison.OrdinalIgnoreCase));
        if (entry != null)
            entry.IsVisible = visible;
        SyncLegacyVisibilityFlags(s);
    }

    public static bool IsVisible(LinuxAppSettings s, string id)
    {
        if (s.DashboardWidgets != null && s.DashboardWidgets.Count > 0)
        {
            var entry = s.DashboardWidgets.FirstOrDefault(w => string.Equals(w.Id, id, StringComparison.OrdinalIgnoreCase));
            if (entry != null) return entry.IsVisible;
        }
        return ReadLegacyFlag(s, id);
    }
}

public abstract record DashboardRow;
public sealed record FullRow(DashboardWidgetItemConfig Item) : DashboardRow;
public sealed record PairRow(DashboardWidgetItemConfig Left, DashboardWidgetItemConfig Right) : DashboardRow;
public sealed record TallWithSmallsRow(DashboardWidgetItemConfig Tall, IReadOnlyList<DashboardWidgetItemConfig> Smalls, bool TallOnLeft) : DashboardRow;
public sealed record SingleSmallRow(DashboardWidgetItemConfig Item) : DashboardRow;

/// <summary>
/// Direct C# port of macOS DashboardRowBuilder.swift: packs an ordered list of modular widgets
/// into cohesive, hole-free dashboard rows.
/// </summary>
public static class LinuxDashboardRowBuilder
{
    public static List<DashboardRow> BuildRows(IReadOnlyList<DashboardWidgetItemConfig> configs)
    {
        var rows = new List<DashboardRow>();
        var remaining = new List<DashboardWidgetItemConfig>(configs);

        while (remaining.Count > 0)
        {
            var current = remaining[0];
            remaining.RemoveAt(0);

            switch (current.ParsedSize)
            {
                case DashboardCardSize.Wide:
                case DashboardCardSize.Large:
                    rows.Add(new FullRow(current));
                    break;

                case DashboardCardSize.Small:
                {
                    int nextSmallIdx = remaining.FindIndex(c => c.ParsedSize == DashboardCardSize.Small);
                    if (nextSmallIdx >= 0)
                    {
                        var partner = remaining[nextSmallIdx];
                        remaining.RemoveAt(nextSmallIdx);
                        rows.Add(new PairRow(current, partner));
                    }
                    else
                    {
                        int nextTallIdx = remaining.FindIndex(c => c.ParsedSize == DashboardCardSize.Tall);
                        if (nextTallIdx >= 0)
                        {
                            var tall = remaining[nextTallIdx];
                            remaining.RemoveAt(nextTallIdx);
                            var smalls = new List<DashboardWidgetItemConfig> { current };
                            rows.Add(new TallWithSmallsRow(tall, smalls, TallOnLeft: false));
                        }
                        else
                        {
                            rows.Add(new SingleSmallRow(current));
                        }
                    }
                    break;
                }

                case DashboardCardSize.Tall:
                {
                    var smalls = new List<DashboardWidgetItemConfig>();
                    while (smalls.Count < 2)
                    {
                        int smallIdx = remaining.FindIndex(c => c.ParsedSize == DashboardCardSize.Small);
                        if (smallIdx < 0) break;
                        smalls.Add(remaining[smallIdx]);
                        remaining.RemoveAt(smallIdx);
                    }

                    if (smalls.Count > 0)
                    {
                        rows.Add(new TallWithSmallsRow(current, smalls, TallOnLeft: true));
                    }
                    else
                    {
                        int nextTallIdx = remaining.FindIndex(c => c.ParsedSize == DashboardCardSize.Tall);
                        if (nextTallIdx >= 0)
                        {
                            var partner = remaining[nextTallIdx];
                            remaining.RemoveAt(nextTallIdx);
                            rows.Add(new PairRow(current, partner));
                        }
                        else
                        {
                            rows.Add(new SingleSmallRow(current));
                        }
                    }
                    break;
                }
            }
        }

        return rows;
    }
}
