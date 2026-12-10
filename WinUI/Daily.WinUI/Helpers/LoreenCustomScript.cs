using System;
using System.Collections.Generic;
using System.Linq;

namespace Daily_WinUI.Helpers;

public enum LoreenStrokeWeight
{
    Thin = 24,
    Regular = 33,
    Bold = 44
}

public static class LoreenStrokeWeightExtensions
{
    public static string DisplayName(this LoreenStrokeWeight weight) => weight switch
    {
        LoreenStrokeWeight.Thin => "Thin",
        LoreenStrokeWeight.Regular => "Regular",
        LoreenStrokeWeight.Bold => "Bold",
        _ => "Regular"
    };

    public static LoreenStrokeWeight Nearest(int width)
    {
        LoreenStrokeWeight best = LoreenStrokeWeight.Regular;
        int bestDiff = int.MaxValue;
        foreach (LoreenStrokeWeight w in Enum.GetValues<LoreenStrokeWeight>())
        {
            int diff = Math.Abs((int)w - width);
            if (diff < bestDiff)
            {
                bestDiff = diff;
                best = w;
            }
        }
        return best;
    }
}

public sealed class LoreenCustomScriptConfig
{
    public bool IsActive { get; set; }
    public string ScriptName { get; set; } = "My Script";
    public int Version { get; set; } = 1;
    public int StrokeWidth { get; set; } = (int)LoreenStrokeWeight.Regular;
    public Dictionary<string, List<List<LoreenPoint>>> Overrides { get; set; } = new();
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

    public bool HasCustomGlyphs => Overrides.Count > 0;
    public LoreenStrokeWeight EffectiveWeight => LoreenStrokeWeightExtensions.Nearest(StrokeWidth);

    public LoreenCustomScriptConfig Clone()
    {
        var copy = new LoreenCustomScriptConfig
        {
            IsActive = IsActive,
            ScriptName = ScriptName,
            Version = Version,
            StrokeWidth = StrokeWidth,
            UpdatedAtUtc = UpdatedAtUtc,
            Overrides = new Dictionary<string, List<List<LoreenPoint>>>(Overrides.Count)
        };
        foreach (var kv in Overrides)
        {
            copy.Overrides[kv.Key] = kv.Value
                .Select(stroke => stroke.Select(p => new LoreenPoint(p.X, p.Y)).ToList())
                .ToList();
        }
        return copy;
    }

    public Dictionary<char, List<List<LoreenPoint>>> StrokesForCharacterOverrides()
    {
        var mapped = new Dictionary<char, List<List<LoreenPoint>>>(Overrides.Count);
        foreach (var kv in Overrides)
        {
            if (kv.Key.Length != 1 || kv.Value.Count == 0) continue;
            char ch = char.ToUpperInvariant(kv.Key[0]);
            if (ch is >= 'A' and <= 'Z')
            {
                mapped[ch] = kv.Value;
            }
        }
        return mapped;
    }

    public Dictionary<string, List<List<List<int>>>> CompactOverridesPayload()
    {
        var payload = new Dictionary<string, List<List<List<int>>>>(Overrides.Count);
        foreach (var kv in Overrides)
        {
            string upper = kv.Key.ToUpperInvariant();
            if (upper.Length != 1 || upper[0] is < 'A' or > 'Z') continue;
            var encodedStrokes = new List<List<List<int>>>();
            foreach (var stroke in kv.Value)
            {
                if (stroke.Count == 0) continue;
                var encodedPts = new List<List<int>>(stroke.Count);
                foreach (var pt in stroke)
                {
                    int qx = (int)Math.Round(Math.Clamp(pt.X, 0.0, 1.0) * 1000.0);
                    int qy = (int)Math.Round(Math.Clamp(pt.Y, 0.0, 1.0) * 1000.0);
                    encodedPts.Add(new List<int> { qx, qy });
                }
                encodedStrokes.Add(encodedPts);
            }
            if (encodedStrokes.Count > 0)
            {
                payload[upper] = encodedStrokes;
            }
        }
        return payload;
    }

    public static Dictionary<string, List<List<LoreenPoint>>> ExpandCompactOverrides(
        IReadOnlyDictionary<string, List<List<List<int>>>>? compact)
    {
        var result = new Dictionary<string, List<List<LoreenPoint>>>();
        if (compact == null) return result;
        foreach (var kv in compact)
        {
            string upper = kv.Key.ToUpperInvariant();
            if (upper.Length != 1 || upper[0] is < 'A' or > 'Z') continue;
            var expanded = new List<List<LoreenPoint>>();
            foreach (var rawStroke in kv.Value)
            {
                var pts = new List<LoreenPoint>();
                foreach (var pair in rawStroke)
                {
                    if (pair.Count < 2) continue;
                    double nx = Math.Clamp(pair[0] / 1000.0, 0.0, 1.0);
                    double ny = Math.Clamp(pair[1] / 1000.0, 0.0, 1.0);
                    pts.Add(new LoreenPoint(nx, ny));
                }
                if (pts.Count > 0) expanded.Add(pts);
            }
            if (expanded.Count > 0) result[upper] = expanded;
        }
        return result;
    }
}

/// <summary>
/// Cleans, Chaikin-smooths, and Douglas-Peucker simplifies hand-drawn strokes identically to DailyCore/Android.
/// </summary>
public static class LoreenStrokeSmoother
{
    public static List<List<LoreenPoint>> Clean(IReadOnlyList<IReadOnlyList<LoreenPoint>> strokes)
    {
        var cleaned = new List<List<LoreenPoint>>();
        foreach (var s in strokes)
        {
            var single = CleanSingleStroke(s);
            if (single != null) cleaned.Add(single);
        }
        return cleaned;
    }

    private static List<LoreenPoint>? CleanSingleStroke(IReadOnlyList<LoreenPoint> raw)
    {
        if (raw.Count == 0) return null;
        var clamped = new List<LoreenPoint>(raw.Count);
        foreach (var p in raw)
        {
            clamped.Add(new LoreenPoint(Math.Clamp(p.X, 0.02, 0.98), Math.Clamp(p.Y, 0.02, 0.98)));
        }

        var deduped = new List<LoreenPoint>(clamped.Count) { clamped[0] };
        for (int i = 1; i < clamped.Count; i++)
        {
            var pt = clamped[i];
            var prev = deduped[^1];
            if (Math.Sqrt((pt.X - prev.X) * (pt.X - prev.X) + (pt.Y - prev.Y) * (pt.Y - prev.Y)) >= 0.004)
            {
                deduped.Add(pt);
            }
        }

        if (deduped.Count == 1) return deduped;

        var smoothed = deduped;
        if (smoothed.Count >= 3)
        {
            var next = new List<LoreenPoint>(smoothed.Count * 2) { smoothed[0] };
            for (int i = 0; i < smoothed.Count - 1; i++)
            {
                var p0 = smoothed[i];
                var p1 = smoothed[i + 1];
                next.Add(new LoreenPoint(0.75 * p0.X + 0.25 * p1.X, 0.75 * p0.Y + 0.25 * p1.Y));
                next.Add(new LoreenPoint(0.25 * p0.X + 0.75 * p1.X, 0.25 * p0.Y + 0.75 * p1.Y));
            }
            next.Add(smoothed[^1]);
            smoothed = next;
        }

        var simplified = DouglasPeucker(smoothed, 0.006);
        if (simplified.Count > 40)
        {
            simplified = DouglasPeucker(smoothed, 0.012);
        }
        if (simplified.Count > 40)
        {
            int step = Math.Max(1, simplified.Count / 39);
            var capped = new List<LoreenPoint>(41);
            for (int i = 0; i < simplified.Count - 1; i += step)
            {
                capped.Add(simplified[i]);
            }
            capped.Add(simplified[^1]);
            simplified = capped;
        }
        return simplified.Count > 0 ? simplified : null;
    }

    private static List<LoreenPoint> DouglasPeucker(List<LoreenPoint> pts, double epsilon)
    {
        if (pts.Count < 3) return pts;
        var start = pts[0];
        var end = pts[^1];
        double maxDist = 0.0;
        int maxIdx = 0;

        for (int i = 1; i < pts.Count - 1; i++)
        {
            double d = PerpendicularDistance(pts[i], start, end);
            if (d > maxDist)
            {
                maxDist = d;
                maxIdx = i;
            }
        }

        if (maxDist > epsilon)
        {
            var left = DouglasPeucker(pts.GetRange(0, maxIdx + 1), epsilon);
            var right = DouglasPeucker(pts.GetRange(maxIdx, pts.Count - maxIdx), epsilon);
            var merged = new List<LoreenPoint>(left.Count + right.Count);
            merged.AddRange(left.Take(left.Count - 1));
            merged.AddRange(right);
            return merged;
        }
        return new List<LoreenPoint> { start, end };
    }

    private static double PerpendicularDistance(LoreenPoint p, LoreenPoint a, LoreenPoint b)
    {
        double dx = b.X - a.X;
        double dy = b.Y - a.Y;
        double magSq = dx * dx + dy * dy;
        if (magSq < 1e-12) return Math.Sqrt((p.X - a.X) * (p.X - a.X) + (p.Y - a.Y) * (p.Y - a.Y));
        return Math.Abs(dy * p.X - dx * p.Y + b.X * a.Y - b.Y * a.X) / Math.Sqrt(magSq);
    }
}
