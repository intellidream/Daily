using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using Avalonia.Threading;
using Daily.Linux.Services;
using SkiaSharp;

namespace Daily.Linux.Controls;

public sealed record HypnogramSegment(string Stage, double StartFrac, double EndFrac, string StartTime = "", string EndTime = "", int DurationMinutes = 0);
public sealed record TrendBarPoint(string Label, double Value, string DisplayValue, bool IsComplete = true);
public sealed record HourlyStepPoint(int Hour, int Steps);
public sealed record IntradayStressBarPoint(int Hour, int Score, string Level);
public sealed record HrZoneSlice(string Name, string Range, int Value, SKColor Color);

/// <summary>
/// Dual concentric Activity Rings matching macOS HealthMainView.activityHeroCard
/// (outer cyan Steps / 10,000, inner coral-orange Active Calories / 550, center pink heart).
/// </summary>
public sealed class DualActivityRingsCanvas : Control
{
    public int Steps { get; set; }
    public double ActiveCalories { get; set; }
    public AppUiSkin Skin { get; set; } = AppUiSkin.LiquidGlass;

    public void Update(int steps, double activeCalories, AppUiSkin skin)
    {
        Steps = steps;
        ActiveCalories = activeCalories;
        Skin = skin;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        context.Custom(new DrawOp(new Rect(0, 0, Bounds.Width, Bounds.Height), Steps, ActiveCalories, Skin));
    }

    private sealed class DrawOp(Rect bounds, int steps, double calories, AppUiSkin skin) : ICustomDrawOperation
    {
        public Rect Bounds => bounds;
        public void Dispose() { }
        public bool Equals(ICustomDrawOperation? other) => false;
        public bool HitTest(Point p) => bounds.Contains(p);

        public void Render(ImmediateDrawingContext context)
        {
            var lease = context.TryGetFeature<ISkiaSharpApiLeaseFeature>()?.Lease();
            if (lease == null) return;
            using (lease)
            {
                var c = lease.SkCanvas;
                var w = (float)bounds.Width;
                var h = (float)bounds.Height;
                if (w < 20 || h < 20) return;

                var cx = w * 0.5f;
                var cy = h * 0.5f;
                var outerR = Math.Min(w, h) * 0.42f;
                var outerStroke = Math.Max(7f, outerR * 0.22f);
                var innerR = outerR - outerStroke - 5f;
                var innerStroke = Math.Max(5f, outerStroke * 0.8f);

                var stepColor = skin == AppUiSkin.LcarsClassic ? new SKColor(0xFF, 0x99, 0x00)
                    : skin == AppUiSkin.LcarsPicard ? new SKColor(0x55, 0xCC, 0xFF)
                    : new SKColor(0x00, 0xE5, 0xFF);
                var calColor = skin == AppUiSkin.LcarsClassic ? new SKColor(0xCC, 0x66, 0x99)
                    : new SKColor(0xFF, 0x73, 0x33);

                using var trackPaint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = outerStroke, Color = new SKColor(255, 255, 255, 22) };
                c.DrawCircle(cx, cy, outerR, trackPaint);

                trackPaint.StrokeWidth = innerStroke;
                trackPaint.Color = new SKColor(255, 255, 255, 14);
                c.DrawCircle(cx, cy, innerR, trackPaint);

                var stepSweep = Math.Clamp(steps / 10000f, 0f, 1f) * 360f;
                if (stepSweep > 0.5f)
                {
                    var oRect = new SKRect(cx - outerR, cy - outerR, cx + outerR, cy + outerR);
                    using var glow = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = outerStroke * 1.45f, StrokeCap = SKStrokeCap.Round, Color = stepColor.WithAlpha(50) };
                    using var arc = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = outerStroke, StrokeCap = SKStrokeCap.Round, Color = stepColor };
                    c.DrawArc(oRect, -90, stepSweep, false, glow);
                    c.DrawArc(oRect, -90, stepSweep, false, arc);
                }

                var calSweep = Math.Clamp((float)calories / 550f, 0f, 1f) * 360f;
                if (calSweep > 0.5f)
                {
                    var iRect = new SKRect(cx - innerR, cy - innerR, cx + innerR, cy + innerR);
                    using var glow = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = innerStroke * 1.45f, StrokeCap = SKStrokeCap.Round, Color = calColor.WithAlpha(45) };
                    using var arc = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = innerStroke, StrokeCap = SKStrokeCap.Round, Color = calColor };
                    c.DrawArc(iRect, -90, calSweep, false, glow);
                    c.DrawArc(iRect, -90, calSweep, false, arc);
                }

                // Heart glyph centered
                var hs = Math.Max(6.5f, innerR * 0.34f);
                using var heart = new SKPath();
                heart.MoveTo(cx, cy + hs * 0.85f);
                heart.CubicTo(cx - hs * 1.4f, cy - hs * 0.1f, cx - hs * 0.9f, cy - hs * 1.15f, cx, cy - hs * 0.45f);
                heart.CubicTo(cx + hs * 0.9f, cy - hs * 1.15f, cx + hs * 1.4f, cy - hs * 0.1f, cx, cy + hs * 0.85f);
                heart.Close();
                using var hp = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill, Color = new SKColor(0xFF, 0x2D, 0x55) };
                c.DrawPath(heart, hp);
            }
        }
    }
}

/// <summary>
/// GPU-accelerated Skia Readiness Ring (0-100) matching macOS ReadinessStudioView.
/// </summary>
public sealed class ReadinessRingCanvas : Control
{
    public int Score { get; set; }
    public string Status { get; set; } = "No Data";
    public string? AccentHex { get; set; }
    public bool HasData { get; set; }
    public bool Compact { get; set; }
    public AppUiSkin Skin { get; set; } = AppUiSkin.LiquidGlass;

    public void Update(int score, string status, bool hasData, AppUiSkin skin, string? accentHex = null)
    {
        Score = score;
        Status = status;
        HasData = hasData;
        Skin = skin;
        AccentHex = accentHex;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        context.Custom(new DrawOp(new Rect(0, 0, Bounds.Width, Bounds.Height), Score, Status, HasData, Compact, Skin, AccentHex));
    }

    private sealed class DrawOp(Rect bounds, int score, string status, bool hasData, bool compact, AppUiSkin skin, string? accentHex) : ICustomDrawOperation
    {
        public Rect Bounds => bounds;
        public void Dispose() { }
        public bool Equals(ICustomDrawOperation? other) => false;
        public bool HitTest(Point p) => bounds.Contains(p);

        public void Render(ImmediateDrawingContext context)
        {
            var lease = context.TryGetFeature<ISkiaSharpApiLeaseFeature>()?.Lease();
            if (lease == null) return;
            using (lease)
            {
                var c = lease.SkCanvas;
                var w = (float)bounds.Width;
                var h = (float)bounds.Height;
                if (w <= 10 || h <= 10) return;

                var cx = w * 0.5f;
                var cy = h * 0.5f;
                var stroke = compact ? 5f : Math.Max(10f, Math.Min(w, h) * 0.105f);
                var radius = Math.Min(w, h) * 0.5f - stroke * 0.85f;

                var accent = !hasData ? new SKColor(0x64, 0x74, 0x8B)
                    : !string.IsNullOrWhiteSpace(accentHex) && SKColor.TryParse(accentHex, out var parsed) ? parsed
                    : skin == AppUiSkin.LcarsClassic ? new SKColor(0xFF, 0x99, 0x00)
                    : skin == AppUiSkin.LcarsPicard ? new SKColor(0x55, 0xCC, 0xFF)
                    : score >= 85 ? new SKColor(0x00, 0xD0, 0x9C)
                    : score >= 70 ? new SKColor(0x38, 0x97, 0xF0)
                    : score >= 55 ? new SKColor(0xFF, 0x95, 0x00)
                    : new SKColor(0xFF, 0x5E, 0x57);

                using (var track = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = stroke, Color = new SKColor(255, 255, 255, 22) })
                    c.DrawCircle(cx, cy, radius, track);

                if (hasData)
                {
                    var sweep = Math.Clamp(score / 100f, 0.02f, 1f) * 360f;
                    var rect = new SKRect(cx - radius, cy - radius, cx + radius, cy + radius);
                    using var glow = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = stroke * 1.45f, StrokeCap = SKStrokeCap.Round, Color = accent.WithAlpha(50) };
                    using var arc = new SKPaint
                    {
                        IsAntialias = true,
                        Style = SKPaintStyle.Stroke,
                        StrokeWidth = stroke,
                        StrokeCap = SKStrokeCap.Round,
                        Shader = SKShader.CreateLinearGradient(
                            new SKPoint(cx, cy - radius),
                            new SKPoint(cx, cy + radius),
                            [accent, accent.WithAlpha(185)],
                            SKShaderTileMode.Clamp)
                    };
                    c.DrawArc(rect, -90, sweep, false, glow);
                    c.DrawArc(rect, -90, sweep, false, arc);
                }

                var scoreText = hasData ? score.ToString() : "--";
                if (compact)
                {
                    using var f = new SKFont(SKTypeface.FromFamilyName(null, SKFontStyle.Bold), Math.Max(12f, radius * 0.72f));
                    using var p = new SKPaint { IsAntialias = true, Color = hasData ? SKColors.White : new SKColor(0x9F, 0xB3, 0xC8) };
                    c.DrawText(scoreText, cx, cy + f.Size * 0.36f, SKTextAlign.Center, f, p);
                }
                else
                {
                    using var scoreFont = new SKFont(SKTypeface.FromFamilyName(null, SKFontStyle.Bold), Math.Max(24f, radius * 0.62f));
                    using var labelFont = new SKFont(SKTypeface.FromFamilyName(null, SKFontStyle.Bold), Math.Max(9f, radius * 0.17f));
                    using var whitePaint = new SKPaint { IsAntialias = true, Color = SKColors.White };
                    using var statusPaint = new SKPaint { IsAntialias = true, Color = accent };
                    c.DrawText(scoreText, cx, cy + radius * 0.12f, SKTextAlign.Center, scoreFont, whitePaint);
                    c.DrawText(status.ToUpperInvariant(), cx, cy + radius * 0.38f, SKTextAlign.Center, labelFont, statusPaint);
                }
            }
        }
    }
}

/// <summary>
/// Radial Sleep Score Ring matching macOS SleepStudioView.heroSleepScoreCard
/// (cyan → blue → purple sweep).
/// </summary>
public sealed class SleepScoreRingCanvas : Control
{
    public int Score { get; set; }
    public string Rating { get; set; } = "--";

    public void Update(int score, string rating)
    {
        Score = score;
        Rating = rating;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        context.Custom(new DrawOp(new Rect(0, 0, Bounds.Width, Bounds.Height), Score, Rating));
    }

    private sealed class DrawOp(Rect bounds, int score, string rating) : ICustomDrawOperation
    {
        public Rect Bounds => bounds;
        public void Dispose() { }
        public bool Equals(ICustomDrawOperation? other) => false;
        public bool HitTest(Point p) => bounds.Contains(p);

        public void Render(ImmediateDrawingContext context)
        {
            var lease = context.TryGetFeature<ISkiaSharpApiLeaseFeature>()?.Lease();
            if (lease == null) return;
            using (lease)
            {
                var c = lease.SkCanvas;
                var w = (float)bounds.Width;
                var h = (float)bounds.Height;
                if (w < 20 || h < 20) return;

                var cx = w * 0.5f;
                var cy = h * 0.5f;
                var stroke = Math.Max(6f, Math.Min(w, h) * 0.105f);
                var r = Math.Min(w, h) * 0.5f - stroke * 0.75f;

                using var track = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = stroke, Color = new SKColor(255, 255, 255, 22) };
                c.DrawCircle(cx, cy, r, track);

                if (score > 0)
                {
                    var sweep = Math.Clamp(score / 100f, 0.02f, 1f) * 360f;
                    var rect = new SKRect(cx - r, cy - r, cx + r, cy + r);
                    using var arc = new SKPaint
                    {
                        IsAntialias = true,
                        Style = SKPaintStyle.Stroke,
                        StrokeWidth = stroke,
                        StrokeCap = SKStrokeCap.Round,
                        Shader = SKShader.CreateSweepGradient(
                            new SKPoint(cx, cy),
                            [new SKColor(0x00, 0xE5, 0xFF), new SKColor(0x4A, 0x9E, 0xFF), new SKColor(0xAF, 0x52, 0xDE), new SKColor(0x00, 0xE5, 0xFF)])
                    };
                    c.Save();
                    c.RotateDegrees(-90, cx, cy);
                    c.DrawArc(rect, 0, sweep, false, arc);
                    c.Restore();
                }

                using var sf = new SKFont(SKTypeface.FromFamilyName(null, SKFontStyle.Bold), Math.Max(18f, r * 0.62f));
                using var rf = new SKFont(SKTypeface.FromFamilyName(null, SKFontStyle.Bold), Math.Max(8.5f, r * 0.25f));
                using var wp = new SKPaint { IsAntialias = true, Color = SKColors.White };
                using var cp = new SKPaint { IsAntialias = true, Color = new SKColor(0x00, 0xE5, 0xFF) };

                c.DrawText(score > 0 ? score.ToString() : "--", cx, cy + r * 0.14f, SKTextAlign.Center, sf, wp);
                c.DrawText(rating, cx, cy + r * 0.44f, SKTextAlign.Center, rf, cp);
            }
        }
    }
}

/// <summary>
/// 24-hour Step Cadence histogram matching macOS HourlyStepsHistogramView.swift.
/// </summary>
public sealed class HourlyStepsHistogramCanvas : Control
{
    private IReadOnlyList<HourlyStepPoint> _buckets = [];
    public AppUiSkin Skin { get; set; } = AppUiSkin.LiquidGlass;

    public void Update(IReadOnlyList<HourlyStepPoint> buckets, AppUiSkin skin)
    {
        _buckets = buckets;
        Skin = skin;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        context.Custom(new DrawOp(new Rect(0, 0, Bounds.Width, Bounds.Height), _buckets, Skin));
    }

    private sealed class DrawOp(Rect bounds, IReadOnlyList<HourlyStepPoint> buckets, AppUiSkin skin) : ICustomDrawOperation
    {
        public Rect Bounds => bounds;
        public void Dispose() { }
        public bool Equals(ICustomDrawOperation? other) => false;
        public bool HitTest(Point p) => bounds.Contains(p);

        public void Render(ImmediateDrawingContext context)
        {
            var lease = context.TryGetFeature<ISkiaSharpApiLeaseFeature>()?.Lease();
            if (lease == null) return;
            using (lease)
            {
                var c = lease.SkCanvas;
                var w = (float)bounds.Width;
                var h = (float)bounds.Height;
                if (w < 40 || h < 30) return;

                var padL = 36f;
                var padR = 8f;
                var padT = 8f;
                var padB = 18f;
                var cw = w - padL - padR;
                var ch = h - padT - padB;

                var hourly = new int[24];
                foreach (var b in buckets)
                    if (b.Hour is >= 0 and < 24) hourly[b.Hour] = b.Steps;

                var maxSteps = Math.Max(500, hourly.Max());
                using var labelFont = new SKFont(SKTypeface.Default, 9.5f);
                using var muted = new SKPaint { IsAntialias = true, Color = new SKColor(0x9F, 0xB3, 0xC8) };
                using var grid = new SKPaint { IsAntialias = true, Color = new SKColor(255, 255, 255, 18), StrokeWidth = 1f };

                // Y ticks (0 and max)
                c.DrawLine(padL, padT, padL + cw, padT, grid);
                c.DrawLine(padL, padT + ch, padL + cw, padT + ch, grid);
                c.DrawText(maxSteps >= 1000 ? $"{maxSteps / 1000.0:0.0}k" : maxSteps.ToString(), padL - 6, padT + 8, SKTextAlign.Right, labelFont, muted);
                c.DrawText("0", padL - 6, padT + ch, SKTextAlign.Right, labelFont, muted);

                var slotW = cw / 24f;
                var barW = Math.Max(3f, slotW * 0.68f);
                var highColor = skin == AppUiSkin.LcarsClassic ? new SKColor(0xFF, 0x99, 0x00) : new SKColor(0x00, 0xE5, 0xFF);
                var midColor = skin == AppUiSkin.LcarsClassic ? new SKColor(0xCC, 0x99, 0xCC) : new SKColor(0x4A, 0x9E, 0xFF);

                using var bp = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill };
                for (int hr = 0; hr < 24; hr++)
                {
                    var steps = hourly[hr];
                    var cx = padL + hr * slotW + slotW * 0.5f;
                    var bh = steps > 0 ? Math.Max(3f, (float)steps / maxSteps * ch) : 2f;
                    var rect = new SKRect(cx - barW * 0.5f, padT + ch - bh, cx + barW * 0.5f, padT + ch);
                    bp.Color = steps >= 1000 ? highColor : steps >= 250 ? midColor : new SKColor(255, 255, 255, 42);
                    c.DrawRoundRect(rect, 3f, 3f, bp);

                    if (hr is 0 or 6 or 12 or 18 or 23)
                        c.DrawText($"{hr:00}:00", cx, h - 4f, SKTextAlign.Center, labelFont, muted);
                }
            }
        }
    }
}

/// <summary>
/// Clinical 4-level Sleep Hypnogram matching macOS SleepHypnogramView.swift
/// with hover &amp; click inspection callbacks.
/// </summary>
public sealed class SleepHypnogramCanvas : Control
{
    private IReadOnlyList<HypnogramSegment> _segments = [];
    private int _hoveredIndex = -1;
    public string StartLabel { get; set; } = "";
    public string EndLabel { get; set; } = "";
    public string SpanLabel { get; set; } = "";
    public AppUiSkin Skin { get; set; } = AppUiSkin.LiquidGlass;

    public event Action<HypnogramSegment?>? StageInspected;

    public SleepHypnogramCanvas()
    {
        PointerMoved += OnPointerMoved;
        PointerExited += (_, _) =>
        {
            if (_hoveredIndex != -1)
            {
                _hoveredIndex = -1;
                StageInspected?.Invoke(null);
                InvalidateVisual();
            }
        };
    }

    public void Update(IReadOnlyList<HypnogramSegment> segments, string startLabel, string endLabel, AppUiSkin skin, string spanLabel = "")
    {
        _segments = segments;
        StartLabel = startLabel;
        EndLabel = endLabel;
        SpanLabel = spanLabel;
        Skin = skin;
        _hoveredIndex = -1;
        InvalidateVisual();
    }

    private void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_segments.Count == 0 || Bounds.Width < 60) return;
        var pt = e.GetPosition(this);
        var padL = 52.0;
        var padR = 10.0;
        var cw = Bounds.Width - padL - padR;
        if (cw <= 1) return;
        var frac = (pt.X - padL) / cw;
        int idx = -1;
        for (int i = 0; i < _segments.Count; i++)
        {
            var s = _segments[i];
            if (frac >= s.StartFrac && frac <= s.EndFrac)
            {
                idx = i;
                break;
            }
        }
        if (idx != _hoveredIndex)
        {
            _hoveredIndex = idx;
            StageInspected?.Invoke(idx >= 0 ? _segments[idx] : null);
            InvalidateVisual();
        }
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        context.Custom(new DrawOp(new Rect(0, 0, Bounds.Width, Bounds.Height), _segments, _hoveredIndex, StartLabel, EndLabel, SpanLabel, Skin));
    }

    private sealed class DrawOp(Rect bounds, IReadOnlyList<HypnogramSegment> segments, int hoveredIdx, string startLabel, string endLabel, string spanLabel, AppUiSkin skin) : ICustomDrawOperation
    {
        public Rect Bounds => bounds;
        public void Dispose() { }
        public bool Equals(ICustomDrawOperation? other) => false;
        public bool HitTest(Point p) => bounds.Contains(p);

        public void Render(ImmediateDrawingContext context)
        {
            var lease = context.TryGetFeature<ISkiaSharpApiLeaseFeature>()?.Lease();
            if (lease == null) return;
            using (lease)
            {
                var c = lease.SkCanvas;
                var w = (float)bounds.Width;
                var h = (float)bounds.Height;
                if (w <= 20 || h <= 20) return;

                var padL = 52f;
                var padR = 10f;
                var padT = 8f;
                var padB = 22f;
                var cw = w - padL - padR;
                var ch = h - padT - padB;
                var rowH = ch / 4f;

                string[] names = ["Awake", "REM", "Light", "Deep"];
                SKColor[] colors =
                [
                    new(0xFF, 0x5E, 0x57), // Awake
                    new(0x00, 0xE5, 0xFF), // REM
                    new(0x4A, 0x9E, 0xFF), // Light
                    new(0x7C, 0x4D, 0xFF)  // Deep
                ];

                using var gridPaint = new SKPaint { IsAntialias = true, Color = new SKColor(255, 255, 255, 18), StrokeWidth = 1f };
                using var vGridPaint = new SKPaint { IsAntialias = true, Color = new SKColor(255, 255, 255, 18), StrokeWidth = 1f, PathEffect = SKPathEffect.CreateDash([3f, 3f], 0) };
                using var labelFont = new SKFont(SKTypeface.FromFamilyName(null, SKFontStyle.Bold), 10f);
                using var tickFont = new SKFont(SKTypeface.FromFamilyName(null, SKFontStyle.Bold), 10.5f);
                using var labelPaint = new SKPaint { IsAntialias = true };

                for (int r = 0; r < 4; r++)
                {
                    var y = padT + r * rowH + rowH * 0.5f;
                    c.DrawLine(padL, y, padL + cw, y, gridPaint);
                    labelPaint.Color = colors[r].WithAlpha(215);
                    c.DrawText(names[r], padL - 8f, y + 3.5f, SKTextAlign.Right, labelFont, labelPaint);
                }

                // Vertical hour guides (6 divisions)
                for (int g = 1; g < 6; g++)
                {
                    var gx = padL + cw * (g / 6f);
                    c.DrawLine(gx, padT, gx, padT + ch, vGridPaint);
                }

                if (segments.Count == 0)
                {
                    labelPaint.Color = new SKColor(0x9F, 0xB3, 0xC8);
                    c.DrawText("No sleep stage timeline for selected date", padL + cw * 0.5f, padT + ch * 0.5f + 4f, SKTextAlign.Center, tickFont, labelPaint);
                    return;
                }

                using var barPaint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill };
                using var borderPaint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke };

                for (int i = 0; i < segments.Count; i++)
                {
                    var seg = segments[i];
                    var rowIdx = seg.Stage.ToLowerInvariant() switch
                    {
                        "awake" => 0,
                        "rem" => 1,
                        "light" or "core" => 2,
                        "deep" => 3,
                        _ => 2
                    };

                    var x0 = padL + (float)Math.Clamp(seg.StartFrac, 0, 1) * cw;
                    var x1 = padL + (float)Math.Clamp(seg.EndFrac, 0, 1) * cw;
                    if (x1 - x0 < 3f) x1 = x0 + 3f;

                    var yTop = padT + rowIdx * rowH + rowH * 0.14f;
                    var yBot = padT + (rowIdx + 1) * rowH - rowH * 0.14f;
                    var rect = new SKRect(x0, yTop, x1, yBot);
                    var col = colors[rowIdx];
                    var isHov = i == hoveredIdx;

                    barPaint.Shader = SKShader.CreateLinearGradient(
                        new SKPoint(x0, yTop),
                        new SKPoint(x0, yBot),
                        [col.WithAlpha(isHov ? (byte)255 : (byte)220), col.WithAlpha(isHov ? (byte)210 : (byte)155)],
                        SKShaderTileMode.Clamp);
                    c.DrawRoundRect(rect, 4f, 4f, barPaint);

                    borderPaint.Color = isHov ? SKColors.White : new SKColor(255, 255, 255, 50);
                    borderPaint.StrokeWidth = isHov ? 1.5f : 0.6f;
                    c.DrawRoundRect(rect, 4f, 4f, borderPaint);
                }

                labelPaint.Color = skin.IsLcars() ? new SKColor(0xFF, 0xCC, 0x99) : new SKColor(0x9F, 0xB3, 0xC8);
                if (!string.IsNullOrWhiteSpace(startLabel))
                    c.DrawText(startLabel, padL, h - 5f, SKTextAlign.Left, tickFont, labelPaint);
                if (!string.IsNullOrWhiteSpace(spanLabel))
                    c.DrawText(spanLabel, padL + cw * 0.5f, h - 5f, SKTextAlign.Center, labelFont, new SKPaint { IsAntialias = true, Color = new SKColor(255, 255, 255, 165) });
                if (!string.IsNullOrWhiteSpace(endLabel))
                    c.DrawText(endLabel, padL + cw, h - 5f, SKTextAlign.Right, tickFont, labelPaint);
            }
        }
    }
}

/// <summary>
/// Proportional horizontal stage bar fallback matching macOS SleepStudioView.stageProportionBar.
/// </summary>
public sealed class StageProportionBarCanvas : Control
{
    public int RemSeconds { get; set; }
    public int DeepSeconds { get; set; }
    public int LightSeconds { get; set; }
    public int AwakeSeconds { get; set; }

    public void Update(int rem, int deep, int light, int awake)
    {
        RemSeconds = rem;
        DeepSeconds = deep;
        LightSeconds = light;
        AwakeSeconds = awake;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        context.Custom(new DrawOp(new Rect(0, 0, Bounds.Width, Bounds.Height), RemSeconds, DeepSeconds, LightSeconds, AwakeSeconds));
    }

    private sealed class DrawOp(Rect bounds, int rem, int deep, int light, int awake) : ICustomDrawOperation
    {
        public Rect Bounds => bounds;
        public void Dispose() { }
        public bool Equals(ICustomDrawOperation? other) => false;
        public bool HitTest(Point p) => bounds.Contains(p);

        public void Render(ImmediateDrawingContext context)
        {
            var lease = context.TryGetFeature<ISkiaSharpApiLeaseFeature>()?.Lease();
            if (lease == null) return;
            using (lease)
            {
                var c = lease.SkCanvas;
                var w = (float)bounds.Width;
                var h = (float)bounds.Height;
                var total = Math.Max(1, rem + deep + light + awake);
                var gap = 2f;
                var x = 0f;
                using var p = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill };

                void Draw(int sec, SKColor col)
                {
                    if (sec <= 0) return;
                    var sw = Math.Max(4f, (float)sec / total * w - gap);
                    p.Color = col;
                    c.DrawRoundRect(new SKRect(x, 0, Math.Min(w, x + sw), h), 4f, 4f, p);
                    x += sw + gap;
                }
                Draw(rem, new SKColor(0x00, 0xE5, 0xFF));
                Draw(deep, new SKColor(0x7C, 0x4D, 0xFF));
                Draw(light, new SKColor(0x4A, 0x9E, 0xFF));
                Draw(awake, new SKColor(0xFF, 0x5E, 0x57));
            }
        }
    }
}

/// <summary>
/// GPU-accelerated Skia Intraday Heart Rate curve matching macOS HeartRateCurveView.swift.
/// </summary>
public sealed class IntradayHrCanvas : Control
{
    private IReadOnlyList<(double DayFrac, double Bpm)> _points = [];
    private bool _hasTimestamps;
    public double? Rhr { get; set; }
    public AppUiSkin Skin { get; set; } = AppUiSkin.LiquidGlass;

    public void Update(IReadOnlyList<double> bpmValues, double? rhr, AppUiSkin skin)
    {
        _hasTimestamps = false;
        _points = bpmValues.Count > 1
            ? bpmValues.Select((v, i) => ((double)i / (bpmValues.Count - 1), v)).ToList()
            : bpmValues.Select(v => (0.5, v)).ToList();
        Rhr = rhr;
        Skin = skin;
        InvalidateVisual();
    }

    public void Update(IReadOnlyList<(double DayFrac, double Bpm)> points, double? rhr, AppUiSkin skin)
    {
        _hasTimestamps = true;
        _points = points.OrderBy(p => p.DayFrac).ToList();
        Rhr = rhr;
        Skin = skin;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        context.Custom(new DrawOp(new Rect(0, 0, Bounds.Width, Bounds.Height), _points, _hasTimestamps, Rhr, Skin));
    }

    private sealed class DrawOp(Rect bounds, IReadOnlyList<(double DayFrac, double Bpm)> points, bool hasTimestamps, double? rhr, AppUiSkin skin) : ICustomDrawOperation
    {
        public Rect Bounds => bounds;
        public void Dispose() { }
        public bool Equals(ICustomDrawOperation? other) => false;
        public bool HitTest(Point p) => bounds.Contains(p);

        public void Render(ImmediateDrawingContext context)
        {
            var lease = context.TryGetFeature<ISkiaSharpApiLeaseFeature>()?.Lease();
            if (lease == null) return;
            using (lease)
            {
                var c = lease.SkCanvas;
                var w = (float)bounds.Width;
                var h = (float)bounds.Height;
                if (w <= 20 || h <= 20) return;

                using var labelFont = new SKFont(SKTypeface.Default, 10f);
                using var muted = new SKPaint { IsAntialias = true, Color = new SKColor(0x9F, 0xB3, 0xC8) };

                if (points.Count < 2)
                {
                    c.DrawText("No intraday heart rate telemetry available for this day.", w * 0.5f, h * 0.5f + 4f, SKTextAlign.Center, labelFont, muted);
                    return;
                }

                var padL = 36f;
                var padR = 14f;
                var padT = 12f;
                var padB = 22f;
                var chartW = w - padL - padR;
                var chartH = h - padT - padB;

                var minV = Math.Max(35.0, Math.Floor(points.Min(p => p.Bpm) / 10.0) * 10.0 - 5.0);
                var maxV = Math.Min(220.0, Math.Ceiling(points.Max(p => p.Bpm) / 10.0) * 10.0 + 5.0);
                if (maxV - minV < 20) maxV = minV + 20;

                var lineColor = skin == AppUiSkin.LcarsClassic ? new SKColor(0xFF, 0x99, 0x00)
                    : skin == AppUiSkin.LcarsPicard ? new SKColor(0x55, 0xCC, 0xFF)
                    : new SKColor(0x00, 0xE5, 0xFF);

                using var gridPaint = new SKPaint { IsAntialias = true, Color = new SKColor(255, 255, 255, 20), StrokeWidth = 0.8f, PathEffect = SKPathEffect.CreateDash([2f, 2f], 0) };
                for (int g = 0; g <= 2; g++)
                {
                    var gy = padT + chartH * (g / 2f);
                    c.DrawLine(padL, gy, padL + chartW, gy, gridPaint);
                }

                using var linePath = new SKPath();
                using var fillPath = new SKPath();

                float firstX = 0f, lastX = 0f;
                for (int i = 0; i < points.Count; i++)
                {
                    var x = padL + (float)Math.Clamp(points[i].DayFrac, 0, 1) * chartW;
                    var frac = (points[i].Bpm - minV) / (maxV - minV);
                    var y = padT + chartH - (float)Math.Clamp(frac, 0, 1) * chartH;
                    if (i == 0)
                    {
                        firstX = x;
                        linePath.MoveTo(x, y);
                        fillPath.MoveTo(x, padT + chartH);
                        fillPath.LineTo(x, y);
                    }
                    else
                    {
                        linePath.LineTo(x, y);
                        fillPath.LineTo(x, y);
                    }
                    lastX = x;
                }
                fillPath.LineTo(lastX, padT + chartH);
                fillPath.LineTo(firstX, padT + chartH);
                fillPath.Close();

                using (var fillPaint = new SKPaint
                {
                    IsAntialias = true,
                    Style = SKPaintStyle.Fill,
                    Shader = SKShader.CreateLinearGradient(
                        new SKPoint(0, padT), new SKPoint(0, padT + chartH),
                        [lineColor.WithAlpha(90), lineColor.WithAlpha(0)],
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
                        Color = new SKColor(0x00, 0xE6, 0x76, 175),
                        PathEffect = SKPathEffect.CreateDash([5f, 4f], 0)
                    };
                    c.DrawLine(padL, ry, padL + chartW, ry, rhrPaint);
                }

                using (var stroke = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 2f, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round, Color = lineColor })
                    c.DrawPath(linePath, stroke);

                c.DrawText($"{maxV:0}", padL - 6f, padT + 8f, SKTextAlign.Right, labelFont, muted);
                c.DrawText($"{(maxV + minV) * 0.5:0}", padL - 6f, padT + chartH * 0.5f + 3f, SKTextAlign.Right, labelFont, muted);
                c.DrawText($"{minV:0}", padL - 6f, padT + chartH, SKTextAlign.Right, labelFont, muted);

                if (hasTimestamps)
                {
                    var ticks = new (float Frac, string Label, SKTextAlign Align)[]
                    {
                        (0.0f, "00:00", SKTextAlign.Left),
                        (0.25f, "06:00", SKTextAlign.Center),
                        (0.50f, "12:00", SKTextAlign.Center),
                        (0.75f, "18:00", SKTextAlign.Center),
                        (1.0f, "24:00", SKTextAlign.Right)
                    };
                    foreach (var (frac, lbl, align) in ticks)
                        c.DrawText(lbl, padL + frac * chartW, h - 4f, align, labelFont, muted);
                }
            }
        }
    }
}

/// <summary>
/// Multi-segment Heart Rate Zone Bar matching macOS HeartRateCurveView.zoneSegmentBar.
/// </summary>
public sealed class HrZonesBarCanvas : Control
{
    private IReadOnlyList<HrZoneSlice> _slices = [];

    public void Update(IReadOnlyList<HrZoneSlice> slices)
    {
        _slices = slices;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        context.Custom(new DrawOp(new Rect(0, 0, Bounds.Width, Bounds.Height), _slices));
    }

    private sealed class DrawOp(Rect bounds, IReadOnlyList<HrZoneSlice> slices) : ICustomDrawOperation
    {
        public Rect Bounds => bounds;
        public void Dispose() { }
        public bool Equals(ICustomDrawOperation? other) => false;
        public bool HitTest(Point p) => bounds.Contains(p);

        public void Render(ImmediateDrawingContext context)
        {
            var lease = context.TryGetFeature<ISkiaSharpApiLeaseFeature>()?.Lease();
            if (lease == null) return;
            using (lease)
            {
                var c = lease.SkCanvas;
                var w = (float)bounds.Width;
                var h = (float)bounds.Height;
                var total = Math.Max(1, slices.Sum(s => s.Value));
                using var p = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill };

                if (slices.All(s => s.Value <= 0))
                {
                    p.Color = new SKColor(255, 255, 255, 20);
                    c.DrawRoundRect(new SKRect(0, 0, w, h), 4f, 4f, p);
                    return;
                }

                var x = 0f;
                var gap = 2f;
                foreach (var s in slices)
                {
                    if (s.Value <= 0) continue;
                    var sw = Math.Max(5f, (float)s.Value / total * w - gap);
                    p.Color = s.Color;
                    c.DrawRoundRect(new SKRect(x, 0, Math.Min(w, x + sw), h), 3.5f, 3.5f, p);
                    x += sw + gap;
                }
            }
        }
    }
}

/// <summary>
/// Intraday Stress Timeline capsule bars matching macOS StressStudioView.intradayTimelineCard.
/// </summary>
public sealed class IntradayStressCanvas : Control
{
    private IReadOnlyList<IntradayStressBarPoint> _points = [];

    public void Update(IReadOnlyList<IntradayStressBarPoint> points)
    {
        _points = points;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        context.Custom(new DrawOp(new Rect(0, 0, Bounds.Width, Bounds.Height), _points));
    }

    private sealed class DrawOp(Rect bounds, IReadOnlyList<IntradayStressBarPoint> points) : ICustomDrawOperation
    {
        public Rect Bounds => bounds;
        public void Dispose() { }
        public bool Equals(ICustomDrawOperation? other) => false;
        public bool HitTest(Point p) => bounds.Contains(p);

        public void Render(ImmediateDrawingContext context)
        {
            var lease = context.TryGetFeature<ISkiaSharpApiLeaseFeature>()?.Lease();
            if (lease == null) return;
            using (lease)
            {
                var c = lease.SkCanvas;
                var w = (float)bounds.Width;
                var h = (float)bounds.Height;
                using var f = new SKFont(SKTypeface.FromFamilyName(null, SKFontStyle.Bold), 9.5f);
                using var muted = new SKPaint { IsAntialias = true, Color = new SKColor(0x9F, 0xB3, 0xC8) };

                if (points.Count == 0)
                {
                    c.DrawText("Intraday hourly points populate as heart rate is sampled throughout the day.", w * 0.5f, h * 0.5f + 4f, SKTextAlign.Center, f, muted);
                    return;
                }

                var barAreaH = h - 22f;
                var slotW = w / Math.Max(1, points.Count);
                var barW = Math.Clamp(slotW * 0.55f, 8f, 18f);

                using var track = new SKPaint { IsAntialias = true, Color = new SKColor(255, 255, 255, 20) };
                using var fill = new SKPaint { IsAntialias = true };

                for (int i = 0; i < points.Count; i++)
                {
                    var pt = points[i];
                    var cx = slotW * i + slotW * 0.5f;
                    var tRect = new SKRect(cx - barW * 0.5f, 4f, cx + barW * 0.5f, 4f + barAreaH);
                    c.DrawRoundRect(tRect, barW * 0.5f, barW * 0.5f, track);

                    var bh = Math.Max(8f, Math.Clamp(pt.Score, 0, 100) / 100f * barAreaH);
                    var col = pt.Score >= 75 ? new SKColor(0xFF, 0x52, 0x52)
                        : pt.Score >= 50 ? new SKColor(0xFF, 0xA7, 0x26)
                        : pt.Score >= 25 ? new SKColor(0x00, 0xFF, 0xB2)
                        : new SKColor(0x00, 0xE5, 0xFF);
                    var bRect = new SKRect(cx - barW * 0.5f, 4f + barAreaH - bh, cx + barW * 0.5f, 4f + barAreaH);
                    fill.Shader = SKShader.CreateLinearGradient(new SKPoint(0, bRect.Top), new SKPoint(0, bRect.Bottom), [col, col.WithAlpha(155)], SKShaderTileMode.Clamp);
                    c.DrawRoundRect(bRect, barW * 0.5f, barW * 0.5f, fill);

                    c.DrawText($"{pt.Hour}", cx, h - 4f, SKTextAlign.Center, f, muted);
                }
            }
        }
    }
}

/// <summary>
/// GPU-accelerated Skia 7-day Trends capsule bar chart matching macOS HealthTrendsView.swift.
/// </summary>
public sealed class WeeklyTrendsCanvas : Control
{
    private IReadOnlyList<TrendBarPoint> _bars = [];
    public string MetricKind { get; set; } = "default"; // "readiness", "stress", "fluctuating", "default"
    public AppUiSkin Skin { get; set; } = AppUiSkin.LiquidGlass;

    public void Update(IReadOnlyList<TrendBarPoint> bars, AppUiSkin skin, string metricKind = "default")
    {
        _bars = bars;
        Skin = skin;
        MetricKind = metricKind;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        context.Custom(new DrawOp(new Rect(0, 0, Bounds.Width, Bounds.Height), _bars, Skin, MetricKind));
    }

    private sealed class DrawOp(Rect bounds, IReadOnlyList<TrendBarPoint> bars, AppUiSkin skin, string metricKind) : ICustomDrawOperation
    {
        public Rect Bounds => bounds;
        public void Dispose() { }
        public bool Equals(ICustomDrawOperation? other) => false;
        public bool HitTest(Point p) => bounds.Contains(p);

        public void Render(ImmediateDrawingContext context)
        {
            var lease = context.TryGetFeature<ISkiaSharpApiLeaseFeature>()?.Lease();
            if (lease == null) return;
            using (lease)
            {
                var c = lease.SkCanvas;
                var w = (float)bounds.Width;
                var h = (float)bounds.Height;
                if (w <= 20 || h <= 20) return;

                using var font = new SKFont(SKTypeface.FromFamilyName(null, SKFontStyle.Bold), 10.5f);
                using var muted = new SKPaint { IsAntialias = true, Color = new SKColor(0x9F, 0xB3, 0xC8) };

                if (bars.Count == 0)
                {
                    c.DrawText("No 7-day trend data loaded", w * 0.5f, h * 0.5f + 4f, SKTextAlign.Center, font, muted);
                    return;
                }

                var padT = 20f;
                var padB = 22f;
                var padX = 12f;
                var usableW = w - padX * 2f;
                var usableH = h - padT - padB;
                var slotW = usableW / bars.Count;
                var barW = Math.Clamp(slotW * 0.44f, 14f, 34f);

                var nonZero = bars.Where(b => b.Value > 0).Select(b => b.Value).ToList();
                var maxVal = nonZero.Count > 0 ? Math.Max(1.0, nonZero.Max()) : 1.0;
                var minVal = nonZero.Count > 0 ? nonZero.Min() : 0.0;
                var isFluct = metricKind is "readiness" or "stress" or "fluctuating";

                SKColor topCol, botCol;
                if (skin == AppUiSkin.LcarsClassic) { topCol = new(0xFF, 0xCC, 0x66); botCol = new(0xFF, 0x99, 0x00); }
                else if (metricKind == "readiness") { topCol = new(0x00, 0xD0, 0x9C); botCol = new(0x38, 0x97, 0xF0); }
                else if (metricKind == "stress") { topCol = new(0xFF, 0xA7, 0x26); botCol = new(0x00, 0xFF, 0xB2); }
                else { topCol = new(0x00, 0xE5, 0xFF); botCol = new(0x4A, 0x9E, 0xFF); }

                using var barPaint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill };
                using var valPaint = new SKPaint { IsAntialias = true, Color = SKColors.White };

                for (int i = 0; i < bars.Count; i++)
                {
                    var b = bars[i];
                    var cx = padX + slotW * i + slotW * 0.5f;
                    float barH;
                    if (b.Value <= 0)
                        barH = 4f;
                    else if (isFluct)
                        barH = (float)Math.Max(usableH * 0.16, ((b.Value - minVal) / Math.Max(1.0, maxVal - minVal)) * (usableH * 0.78) + usableH * 0.16);
                    else
                        barH = (float)Math.Max(usableH * 0.10, (b.Value / maxVal) * usableH);

                    var rect = new SKRect(cx - barW * 0.5f, padT + usableH - barH, cx + barW * 0.5f, padT + usableH);
                    if (b.Value > 0)
                    {
                        var alpha = b.IsComplete ? (byte)255 : (byte)165;
                        barPaint.Shader = SKShader.CreateLinearGradient(
                            new SKPoint(0, rect.Top), new SKPoint(0, rect.Bottom),
                            [topCol.WithAlpha(alpha), botCol.WithAlpha(alpha)],
                            SKShaderTileMode.Clamp);
                    }
                    else
                    {
                        barPaint.Shader = null;
                        barPaint.Color = new SKColor(255, 255, 255, 38);
                    }

                    c.DrawRoundRect(rect, barW * 0.5f, barW * 0.5f, barPaint);
                    c.DrawText(b.DisplayValue, cx, Math.Max(12f, rect.Top - 5f), SKTextAlign.Center, font, valPaint);
                    c.DrawText(b.Label, cx, h - 6f, SKTextAlign.Center, font, muted);
                }
            }
        }
    }
}

/// <summary>
/// Faithful Skia GPU port of macOS MonkeyMascotView.swift:
/// expressive autonomic mascot with mood aura, caramel coat, peach muzzle,
/// mood-driven eyes/mouth, and zen leaf / busy bubble / overheated ice pack.
/// </summary>
public sealed class MonkeyMascotCanvas : Control
{
    public string Mood { get; set; } = "zen"; // "zen", "curious", "busy", "overheated"
    public bool AnimatePulse { get; set; }
    private DispatcherTimer? _timer;
    private double _phase;

    public void Update(string mood, bool animate = false)
    {
        Mood = (mood ?? "zen").ToLowerInvariant();
        AnimatePulse = animate;
        if (animate && _timer == null && IsEffectivelyVisible)
            StartPulse();
        else if (!animate)
            StopPulse();
        InvalidateVisual();
    }

    public void StopPulse()
    {
        _timer?.Stop();
        _timer = null;
        _phase = 0;
    }

    private void StartPulse()
    {
        if (_timer != null) return;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
        _timer.Tick += (_, _) =>
        {
            if (!IsEffectivelyVisible || !AnimatePulse)
            {
                StopPulse();
                return;
            }
            _phase += Mood == "overheated" ? 0.14 : 0.065;
            if (_phase > Math.PI * 8) // Settle cleanly after 4 breath cycles to keep idle CPU = 0%
            {
                StopPulse();
                InvalidateVisual();
                return;
            }
            InvalidateVisual();
        };
        _timer.Start();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        StopPulse();
        base.OnDetachedFromVisualTree(e);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        context.Custom(new DrawOp(new Rect(0, 0, Bounds.Width, Bounds.Height), Mood, _phase));
    }

    private sealed class DrawOp(Rect bounds, string mood, double phase) : ICustomDrawOperation
    {
        public Rect Bounds => bounds;
        public void Dispose() { }
        public bool Equals(ICustomDrawOperation? other) => false;
        public bool HitTest(Point p) => bounds.Contains(p);

        public void Render(ImmediateDrawingContext context)
        {
            var lease = context.TryGetFeature<ISkiaSharpApiLeaseFeature>()?.Lease();
            if (lease == null) return;
            using (lease)
            {
                var c = lease.SkCanvas;
                var dim = (float)Math.Min(bounds.Width, bounds.Height);
                if (dim < 16) return;

                var cx = (float)bounds.Width * 0.5f;
                var cy = (float)bounds.Height * 0.5f;
                var s = dim / 100f;
                var breathe = 1f + 0.08f * (float)Math.Sin(phase);
                var wiggle = (float)Math.Sin(phase) * (mood == "busy" ? 3f : 1.2f);

                var aura = mood switch
                {
                    "overheated" => new SKColor(0xFF, 0x52, 0x52),
                    "busy" => new SKColor(0xFF, 0xA7, 0x26),
                    "curious" => new SKColor(0x00, 0xFF, 0xB2),
                    _ => new SKColor(0x00, 0xE5, 0xFF)
                };

                // Aura Halo
                using (var halo = new SKPaint
                {
                    IsAntialias = true,
                    Shader = SKShader.CreateRadialGradient(
                        new SKPoint(cx, cy), dim * 0.54f * breathe,
                        [aura.WithAlpha(92), aura.WithAlpha(22), SKColors.Transparent],
                        [0f, 0.55f, 1f], SKShaderTileMode.Clamp)
                })
                {
                    c.DrawCircle(cx, cy, dim * 0.54f * breathe, halo);
                }

                // Ears
                DrawEar(c, cx - 34f * s, cy - 6f * s, s, -wiggle);
                DrawEar(c, cx + 34f * s, cy - 6f * s, s, wiggle);

                // Main Head (warm caramel)
                var headRect = new SKRect(cx - 36f * s, cy - 34f * s, cx + 36f * s, cy + 34f * s);
                using (var coat = new SKPaint
                {
                    IsAntialias = true,
                    Shader = SKShader.CreateLinearGradient(
                        new SKPoint(cx, headRect.Top), new SKPoint(cx, headRect.Bottom),
                        [new SKColor(0x8D, 0x5B, 0x4C), new SKColor(0x6D, 0x3B, 0x2C)],
                        SKShaderTileMode.Clamp)
                })
                {
                    c.DrawOval(headRect, coat);
                }
                using (var rim = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1.5f * s, Color = aura.WithAlpha(105) })
                    c.DrawOval(headRect, rim);

                // Peach Face Mask (upper double ovals + lower muzzle capsule)
                using var cream = new SKPaint { IsAntialias = true, Color = new SKColor(0xF7, 0xD6, 0xBF) };
                c.DrawCircle(cx - 14f * s, cy - 4f * s, 18f * s, cream);
                c.DrawCircle(cx + 14f * s, cy - 4f * s, 18f * s, cream);
                c.DrawRoundRect(new SKRect(cx - 25f * s, cy - 6f * s, cx + 25f * s, cy + 26f * s), 16f * s, 16f * s, cream);

                // Eyes
                DrawEyes(c, cx, cy - 2f * s, s, mood);

                // Nose
                using var nosePaint = new SKPaint { IsAntialias = true, Color = new SKColor(0x4E, 0x27, 0x1E) };
                c.DrawRoundRect(new SKRect(cx - 4f * s, cy + 6.5f * s, cx + 4f * s, cy + 11.5f * s), 2.5f * s, 2.5f * s, nosePaint);

                // Mouth
                DrawMouth(c, cx, cy + 18f * s, s, mood);

                // Mood Accessory
                if (mood == "zen")
                {
                    // Floating cyan leaf
                    using var leaf = new SKPath();
                    var lx = cx + 20f * s;
                    var ly = cy - 27f * s;
                    leaf.MoveTo(lx - 5f * s, ly + 4f * s);
                    leaf.QuadTo(lx - 4f * s, ly - 6f * s, lx + 6f * s, ly - 5f * s);
                    leaf.QuadTo(lx + 4f * s, ly + 5f * s, lx - 5f * s, ly + 4f * s);
                    using var lp = new SKPaint { IsAntialias = true, Color = new SKColor(0x00, 0xE5, 0xFF) };
                    c.DrawPath(leaf, lp);
                }
                else if (mood == "busy")
                {
                    using var tb = new SKPaint { IsAntialias = true, Color = new SKColor(255, 255, 255, 220) };
                    c.DrawCircle(cx + 26f * s, cy - 22f * s, 3f * s, tb);
                    c.DrawCircle(cx + 31f * s, cy - 27f * s, 4.5f * s, tb);
                }
                else if (mood == "overheated")
                {
                    var iceRect = new SKRect(cx - 14f * s, cy - 34f * s, cx + 14f * s, cy - 22f * s);
                    using var ip = new SKPaint
                    {
                        IsAntialias = true,
                        Shader = SKShader.CreateLinearGradient(new SKPoint(0, iceRect.Top), new SKPoint(0, iceRect.Bottom),
                            [new SKColor(0x64, 0xB5, 0xF6), new SKColor(0x1E, 0x88, 0xE5)], SKShaderTileMode.Clamp)
                    };
                    c.DrawRoundRect(iceRect, 6f * s, 6f * s, ip);
                    using var sf = new SKFont(SKTypeface.Default, 8f * s);
                    using var wp = new SKPaint { IsAntialias = true, Color = SKColors.White };
                    c.DrawText("❄", cx, cy - 25f * s, SKTextAlign.Center, sf, wp);
                }
            }
        }

        private static void DrawEar(SKCanvas c, float x, float y, float s, float deg)
        {
            c.Save();
            c.RotateDegrees(deg, x, y);
            using var outer = new SKPaint { IsAntialias = true, Color = new SKColor(0x7A, 0x43, 0x33) };
            using var inner = new SKPaint { IsAntialias = true, Color = new SKColor(0xF7, 0xB8, 0xA1) };
            c.DrawCircle(x, y, 12f * s, outer);
            c.DrawCircle(x, y, 7f * s, inner);
            c.Restore();
        }

        private static void DrawEyes(SKCanvas c, float cx, float cy, float s, string mood)
        {
            if (mood == "zen")
            {
                using var ep = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 2.4f * s, StrokeCap = SKStrokeCap.Round, Color = new SKColor(0x3D, 0x1E, 0x15) };
                c.DrawArc(new SKRect(cx - 17f * s, cy - 3f * s, cx - 7f * s, cy + 5f * s), 200, 140, false, ep);
                c.DrawArc(new SKRect(cx + 7f * s, cy - 3f * s, cx + 17f * s, cy + 5f * s), 200, 140, false, ep);
            }
            else if (mood == "overheated")
            {
                using var xp = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 2.2f * s, StrokeCap = SKStrokeCap.Round, Color = new SKColor(0xFF, 0x52, 0x52) };
                foreach (var ex in new[] { cx - 12f * s, cx + 12f * s })
                {
                    c.DrawLine(ex - 4f * s, cy - 4f * s, ex + 4f * s, cy + 4f * s, xp);
                    c.DrawLine(ex + 4f * s, cy - 4f * s, ex - 4f * s, cy + 4f * s, xp);
                }
            }
            else
            {
                using var dark = new SKPaint { IsAntialias = true, Color = new SKColor(0x24, 0x10, 0x09) };
                using var shine = new SKPaint { IsAntialias = true, Color = SKColors.White };
                c.DrawCircle(cx - 12f * s, cy, 4f * s, dark);
                c.DrawCircle(cx - 10.7f * s, cy - 1.3f * s, 1.3f * s, shine);
                if (mood == "busy")
                {
                    c.DrawRoundRect(new SKRect(cx + 8.5f * s, cy - 2.5f * s, cx + 15.5f * s, cy + 2.5f * s), 2.5f * s, 2.5f * s, dark);
                }
                else
                {
                    c.DrawCircle(cx + 12f * s, cy, 4f * s, dark);
                    c.DrawCircle(cx + 13.3f * s, cy - 1.3f * s, 1.3f * s, shine);
                }
            }
        }

        private static void DrawMouth(SKCanvas c, float cx, float cy, float s, string mood)
        {
            if (mood == "zen")
            {
                using var mp = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 2f * s, StrokeCap = SKStrokeCap.Round, Color = new SKColor(0x4E, 0x27, 0x1E) };
                c.DrawArc(new SKRect(cx - 8f * s, cy - 7f * s, cx + 8f * s, cy + 3f * s), 20, 140, false, mp);
            }
            else if (mood == "busy")
            {
                using var mp = new SKPaint { IsAntialias = true, Color = new SKColor(0x4E, 0x27, 0x1E) };
                c.DrawRoundRect(new SKRect(cx - 5f * s, cy - 1f * s, cx + 5f * s, cy + 1f * s), 1f * s, 1f * s, mp);
            }
            else if (mood == "overheated")
            {
                using var mp = new SKPaint { IsAntialias = true, Color = new SKColor(0xC6, 0x28, 0x28) };
                c.DrawRoundRect(new SKRect(cx - 5f * s, cy - 3f * s, cx + 5f * s, cy + 3f * s), 3f * s, 3f * s, mp);
            }
            else
            {
                using var mp = new SKPaint { IsAntialias = true, Color = new SKColor(0xD8, 0x5A, 0x5A) };
                c.DrawRoundRect(new SKRect(cx - 4f * s, cy - 2f * s, cx + 4f * s, cy + 2f * s), 2f * s, 2f * s, mp);
            }
        }
    }
}
