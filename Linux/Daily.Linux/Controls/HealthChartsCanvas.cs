using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using Daily.Linux.Services;
using SkiaSharp;

namespace Daily.Linux.Controls;

public sealed record HypnogramSegment(string Stage, double StartFrac, double EndFrac);
public sealed record TrendBarPoint(string Label, double Value, string DisplayValue);

/// <summary>
/// GPU-accelerated Skia Readiness Ring (0-100).
/// </summary>
public sealed class ReadinessRingCanvas : Control
{
    public int Score { get; set; }
    public string Status { get; set; } = "No Data";
    public bool HasData { get; set; }
    public AppUiSkin Skin { get; set; } = AppUiSkin.LiquidGlass;

    public void Update(int score, string status, bool hasData, AppUiSkin skin)
    {
        Score = score;
        Status = status;
        HasData = hasData;
        Skin = skin;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        context.Custom(new DrawOp(new Rect(0, 0, Bounds.Width, Bounds.Height), Score, Status, HasData, Skin));
    }

    private sealed class DrawOp(Rect bounds, int score, string status, bool hasData, AppUiSkin skin) : ICustomDrawOperation
    {
        public Rect Bounds => bounds;
        public void Dispose() { }
        public bool Equals(ICustomDrawOperation? other) => false;
        public bool HitTest(Point p) => bounds.Contains(p);

        public void Render(ImmediateDrawingContext context)
        {
            var leaseFeature = context.TryGetFeature<ISkiaSharpApiLeaseFeature>();
            if (leaseFeature == null) return;
            using var lease = leaseFeature.Lease();
            var c = lease.SkCanvas;
            var w = (float)bounds.Width;
            var h = (float)bounds.Height;
            if (w <= 10 || h <= 10) return;

            var cx = w * 0.5f;
            var cy = h * 0.5f;
            var radius = Math.Min(w, h) * 0.40f;
            var stroke = Math.Max(10f, radius * 0.18f);

            var accent = !hasData ? new SKColor(0x64, 0x74, 0x8B)
                : skin == AppUiSkin.LcarsClassic ? new SKColor(0xFF, 0x99, 0x00)
                : skin == AppUiSkin.LcarsPicard ? new SKColor(0x55, 0xCC, 0xFF)
                : score >= 80 ? new SKColor(0x34, 0xD3, 0x99)
                : score >= 60 ? new SKColor(0x38, 0xBD, 0xF8)
                : new SKColor(0xFB, 0xBF, 0x24);

            using (var track = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = stroke, Color = new SKColor(255, 255, 255, 34) })
                c.DrawCircle(cx, cy, radius, track);

            if (hasData)
            {
                var sweep = Math.Clamp(score / 100f, 0.02f, 1f) * 360f;
                var rect = new SKRect(cx - radius, cy - radius, cx + radius, cy + radius);
                using var glow = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = stroke * 1.5f, StrokeCap = SKStrokeCap.Round, Color = accent.WithAlpha(55) };
                using var arc = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = stroke, StrokeCap = SKStrokeCap.Round, Color = accent };
                c.DrawArc(rect, -90, sweep, false, glow);
                c.DrawArc(rect, -90, sweep, false, arc);
            }

            using var scoreFont = new SKFont(SKTypeface.FromFamilyName(null, SKFontStyle.Bold), radius * 0.56f);
            using var labelFont = new SKFont(SKTypeface.Default, Math.Max(11f, radius * 0.19f));
            using var whitePaint = new SKPaint { IsAntialias = true, Color = SKColors.White };
            using var statusPaint = new SKPaint { IsAntialias = true, Color = accent };

            var scoreText = hasData ? score.ToString() : "--";
            c.DrawText(scoreText, cx, cy + radius * 0.12f, SKTextAlign.Center, scoreFont, whitePaint);
            c.DrawText(status.ToUpperInvariant(), cx, cy + radius * 0.36f, SKTextAlign.Center, labelFont, statusPaint);
        }
    }
}

/// <summary>
/// GPU-accelerated Skia Sleep Hypnogram timeline (Deep, Core/Light, REM, Awake).
/// </summary>
public sealed class SleepHypnogramCanvas : Control
{
    private IReadOnlyList<HypnogramSegment> _segments = [];
    public string StartLabel { get; set; } = "";
    public string EndLabel { get; set; } = "";
    public AppUiSkin Skin { get; set; } = AppUiSkin.LiquidGlass;

    public void Update(IReadOnlyList<HypnogramSegment> segments, string startLabel, string endLabel, AppUiSkin skin)
    {
        _segments = segments;
        StartLabel = startLabel;
        EndLabel = endLabel;
        Skin = skin;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        context.Custom(new DrawOp(new Rect(0, 0, Bounds.Width, Bounds.Height), _segments, StartLabel, EndLabel, Skin));
    }

    private sealed class DrawOp(Rect bounds, IReadOnlyList<HypnogramSegment> segments, string startLabel, string endLabel, AppUiSkin skin) : ICustomDrawOperation
    {
        public Rect Bounds => bounds;
        public void Dispose() { }
        public bool Equals(ICustomDrawOperation? other) => false;
        public bool HitTest(Point p) => bounds.Contains(p);

        public void Render(ImmediateDrawingContext context)
        {
            var leaseFeature = context.TryGetFeature<ISkiaSharpApiLeaseFeature>();
            if (leaseFeature == null) return;
            using var lease = leaseFeature.Lease();
            var c = lease.SkCanvas;
            var w = (float)bounds.Width;
            var h = (float)bounds.Height;
            if (w <= 20 || h <= 20) return;

            var padL = 56f;
            var padR = 14f;
            var padT = 12f;
            var padB = 24f;
            var chartW = w - padL - padR;
            var chartH = h - padT - padB;
            var rowH = chartH / 4f;

            string[] names = ["Awake", "REM", "Core", "Deep"];
            SKColor[] colors =
            [
                new(0xFB, 0x71, 0x85),
                new(0x38, 0xBD, 0xF8),
                new(0x60, 0xA5, 0xFA),
                new(0x81, 0x8C, 0xF8)
            ];

            using var gridPaint = new SKPaint { IsAntialias = true, Color = new SKColor(255, 255, 255, 24), StrokeWidth = 1f };
            using var labelFont = new SKFont(SKTypeface.Default, 11f);
            using var labelPaint = new SKPaint { IsAntialias = true, Color = skin.IsLcars() ? new SKColor(0xFF, 0xCC, 0x99) : new SKColor(0x9F, 0xB3, 0xC8) };

            for (int r = 0; r < 4; r++)
            {
                var y = padT + r * rowH + rowH * 0.5f;
                c.DrawLine(padL, y, padL + chartW, y, gridPaint);
                c.DrawText(names[r], padL - 8f, y + 4f, SKTextAlign.Right, labelFont, labelPaint);
            }

            if (segments.Count == 0)
            {
                c.DrawText("No sleep stage timeline for selected date", padL + chartW * 0.5f, padT + chartH * 0.5f + 4f, SKTextAlign.Center, labelFont, labelPaint);
                return;
            }

            using var barPaint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill };
            foreach (var seg in segments)
            {
                var rowIdx = seg.Stage.ToLowerInvariant() switch
                {
                    "awake" => 0,
                    "rem" => 1,
                    "light" or "core" => 2,
                    "deep" => 3,
                    _ => 2
                };

                var x0 = padL + (float)Math.Clamp(seg.StartFrac, 0, 1) * chartW;
                var x1 = padL + (float)Math.Clamp(seg.EndFrac, 0, 1) * chartW;
                if (x1 - x0 < 2f) x1 = x0 + 2f;

                var yTop = padT + rowIdx * rowH + rowH * 0.16f;
                var yBot = padT + (rowIdx + 1) * rowH - rowH * 0.16f;

                barPaint.Color = colors[rowIdx];
                c.DrawRoundRect(new SKRect(x0, yTop, x1, yBot), 3f, 3f, barPaint);
            }

            if (!string.IsNullOrWhiteSpace(startLabel))
                c.DrawText(startLabel, padL, h - 6f, SKTextAlign.Left, labelFont, labelPaint);
            if (!string.IsNullOrWhiteSpace(endLabel))
                c.DrawText(endLabel, padL + chartW, h - 6f, SKTextAlign.Right, labelFont, labelPaint);
        }
    }
}

/// <summary>
/// GPU-accelerated Skia Intraday Heart Rate curve with RHR dashed reference line.
/// </summary>
public sealed class IntradayHrCanvas : Control
{
    private IReadOnlyList<double> _bpmValues = [];
    public double? Rhr { get; set; }
    public AppUiSkin Skin { get; set; } = AppUiSkin.LiquidGlass;

    public void Update(IReadOnlyList<double> bpmValues, double? rhr, AppUiSkin skin)
    {
        _bpmValues = bpmValues;
        Rhr = rhr;
        Skin = skin;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        context.Custom(new DrawOp(new Rect(0, 0, Bounds.Width, Bounds.Height), _bpmValues, Rhr, Skin));
    }

    private sealed class DrawOp(Rect bounds, IReadOnlyList<double> bpm, double? rhr, AppUiSkin skin) : ICustomDrawOperation
    {
        public Rect Bounds => bounds;
        public void Dispose() { }
        public bool Equals(ICustomDrawOperation? other) => false;
        public bool HitTest(Point p) => bounds.Contains(p);

        public void Render(ImmediateDrawingContext context)
        {
            var leaseFeature = context.TryGetFeature<ISkiaSharpApiLeaseFeature>();
            if (leaseFeature == null) return;
            using var lease = leaseFeature.Lease();
            var c = lease.SkCanvas;
            var w = (float)bounds.Width;
            var h = (float)bounds.Height;
            if (w <= 20 || h <= 20) return;

            using var labelFont = new SKFont(SKTypeface.Default, 11f);
            using var muted = new SKPaint { IsAntialias = true, Color = new SKColor(0x9F, 0xB3, 0xC8) };

            if (bpm.Count < 2)
            {
                c.DrawText("No intraday HR curve available for this date", w * 0.5f, h * 0.5f + 4f, SKTextAlign.Center, labelFont, muted);
                return;
            }

            var padL = 40f;
            var padR = 14f;
            var padT = 14f;
            var padB = 18f;
            var chartW = w - padL - padR;
            var chartH = h - padT - padB;

            var minV = Math.Floor(bpm.Min() / 10.0) * 10.0;
            var maxV = Math.Ceiling(bpm.Max() / 10.0) * 10.0;
            if (maxV - minV < 20) maxV = minV + 20;

            var lineColor = skin == AppUiSkin.LcarsClassic ? new SKColor(0xFF, 0x99, 0x00)
                : skin == AppUiSkin.LcarsPicard ? new SKColor(0x55, 0xCC, 0xFF)
                : new SKColor(0xFB, 0x71, 0x85);

            using var linePath = new SKPath();
            using var fillPath = new SKPath();

            for (int i = 0; i < bpm.Count; i++)
            {
                var x = padL + (float)i / (bpm.Count - 1) * chartW;
                var frac = (bpm[i] - minV) / (maxV - minV);
                var y = padT + chartH - (float)Math.Clamp(frac, 0, 1) * chartH;
                if (i == 0)
                {
                    linePath.MoveTo(x, y);
                    fillPath.MoveTo(x, padT + chartH);
                    fillPath.LineTo(x, y);
                }
                else
                {
                    linePath.LineTo(x, y);
                    fillPath.LineTo(x, y);
                }
            }
            fillPath.LineTo(padL + chartW, padT + chartH);
            fillPath.Close();

            using (var fillPaint = new SKPaint
            {
                IsAntialias = true,
                Style = SKPaintStyle.Fill,
                Shader = SKShader.CreateLinearGradient(
                    new SKPoint(0, padT), new SKPoint(0, padT + chartH),
                    [lineColor.WithAlpha(85), lineColor.WithAlpha(8)],
                    SKShaderTileMode.Clamp)
            })
            {
                c.DrawPath(fillPath, fillPaint);
            }

            if (rhr.HasValue && rhr.Value >= minV && rhr.Value <= maxV)
            {
                var ry = padT + chartH - (float)((rhr.Value - minV) / (maxV - minV)) * chartH;
                using var rhrPaint = new SKPaint
                {
                    IsAntialias = true,
                    Style = SKPaintStyle.Stroke,
                    StrokeWidth = 1.2f,
                    Color = new SKColor(0x34, 0xD3, 0x99, 170),
                    PathEffect = SKPathEffect.CreateDash([5f, 4f], 0)
                };
                c.DrawLine(padL, ry, padL + chartW, ry, rhrPaint);
            }

            using (var stroke = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 2f, Color = lineColor })
                c.DrawPath(linePath, stroke);

            c.DrawText($"{maxV:0}", padL - 6f, padT + 9f, SKTextAlign.Right, labelFont, muted);
            c.DrawText($"{minV:0}", padL - 6f, padT + chartH, SKTextAlign.Right, labelFont, muted);
            c.DrawText($"Min {bpm.Min():0} · Avg {bpm.Average():0} · Max {bpm.Max():0} bpm", padL, h - 3f, SKTextAlign.Left, labelFont, muted);
        }
    }
}

/// <summary>
/// GPU-accelerated Skia 7-day Trends bar chart.
/// </summary>
public sealed class WeeklyTrendsCanvas : Control
{
    private IReadOnlyList<TrendBarPoint> _bars = [];
    public AppUiSkin Skin { get; set; } = AppUiSkin.LiquidGlass;

    public void Update(IReadOnlyList<TrendBarPoint> bars, AppUiSkin skin)
    {
        _bars = bars;
        Skin = skin;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        context.Custom(new DrawOp(new Rect(0, 0, Bounds.Width, Bounds.Height), _bars, Skin));
    }

    private sealed class DrawOp(Rect bounds, IReadOnlyList<TrendBarPoint> bars, AppUiSkin skin) : ICustomDrawOperation
    {
        public Rect Bounds => bounds;
        public void Dispose() { }
        public bool Equals(ICustomDrawOperation? other) => false;
        public bool HitTest(Point p) => bounds.Contains(p);

        public void Render(ImmediateDrawingContext context)
        {
            var leaseFeature = context.TryGetFeature<ISkiaSharpApiLeaseFeature>();
            if (leaseFeature == null) return;
            using var lease = leaseFeature.Lease();
            var c = lease.SkCanvas;
            var w = (float)bounds.Width;
            var h = (float)bounds.Height;
            if (w <= 20 || h <= 20) return;

            using var font = new SKFont(SKTypeface.Default, 11f);
            using var muted = new SKPaint { IsAntialias = true, Color = new SKColor(0x9F, 0xB3, 0xC8) };

            if (bars.Count == 0)
            {
                c.DrawText("No 7-day trend data loaded", w * 0.5f, h * 0.5f + 4f, SKTextAlign.Center, font, muted);
                return;
            }

            var padT = 22f;
            var padB = 22f;
            var padX = 14f;
            var usableW = w - padX * 2f;
            var usableH = h - padT - padB;
            var slotW = usableW / bars.Count;
            var barW = Math.Min(42f, slotW * 0.58f);
            var maxVal = Math.Max(1.0, bars.Max(b => b.Value));

            var accent = skin == AppUiSkin.LcarsClassic ? new SKColor(0xFF, 0x99, 0x00)
                : skin == AppUiSkin.LcarsPicard ? new SKColor(0x55, 0xCC, 0xFF)
                : new SKColor(0x38, 0xBD, 0xF8);

            using var barPaint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill };
            using var valPaint = new SKPaint { IsAntialias = true, Color = SKColors.White };

            for (int i = 0; i < bars.Count; i++)
            {
                var b = bars[i];
                var cx = padX + slotW * i + slotW * 0.5f;
                var frac = Math.Clamp(b.Value / maxVal, 0.0, 1.0);
                var barH = (float)(frac * usableH);
                var rect = new SKRect(cx - barW * 0.5f, padT + usableH - barH, cx + barW * 0.5f, padT + usableH);

                barPaint.Color = b.Value > 0 ? accent.WithAlpha(i == bars.Count - 1 ? (byte)245 : (byte)165) : new SKColor(255, 255, 255, 26);
                c.DrawRoundRect(rect, 6f, 6f, barPaint);

                c.DrawText(b.DisplayValue, cx, Math.Max(14f, rect.Top - 5f), SKTextAlign.Center, font, valPaint);
                c.DrawText(b.Label, cx, h - 6f, SKTextAlign.Center, font, muted);
            }
        }
    }
}
