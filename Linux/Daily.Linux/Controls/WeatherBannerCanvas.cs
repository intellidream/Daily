using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using Daily.Linux.Services;
using SkiaSharp;

namespace Daily.Linux.Controls;

/// <summary>
/// Procedural GPU-accelerated Skia atmospheric banner reacting to day/night &amp; weather condition.
/// </summary>
public sealed class WeatherBannerCanvas : Control
{
    public string Condition { get; set; } = "Clear";
    public bool IsNight { get; set; }
    public AppUiSkin Skin { get; set; } = AppUiSkin.LiquidGlass;

    public void Update(string condition, bool isNight, AppUiSkin skin)
    {
        Condition = condition;
        IsNight = isNight;
        Skin = skin;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        context.Custom(new DrawOp(new Rect(0, 0, Bounds.Width, Bounds.Height), Condition, IsNight, Skin));
    }

    private sealed class DrawOp(Rect bounds, string condition, bool isNight, AppUiSkin skin) : ICustomDrawOperation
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
                if (w <= 4 || h <= 4) return;

                var cond = condition.ToLowerInvariant();
                var (top, bottom, glow) = skin.IsLcars()
                    ? (skin == AppUiSkin.LcarsClassic
                        ? (new SKColor(0x0A, 0x06, 0x00), new SKColor(0x28, 0x16, 0x00), new SKColor(0xFF, 0x99, 0x00))
                        : (new SKColor(0x00, 0x08, 0x14), new SKColor(0x00, 0x1E, 0x36), new SKColor(0x55, 0xCC, 0xFF)))
                    : isNight
                        ? (new SKColor(0x06, 0x0C, 0x1F), new SKColor(0x16, 0x22, 0x42), new SKColor(0x93, 0xC5, 0xFD))
                        : cond.Contains("rain") || cond.Contains("storm") || cond.Contains("drizzle")
                            ? (new SKColor(0x0F, 0x1D, 0x30), new SKColor(0x26, 0x3C, 0x54), new SKColor(0x7D, 0xD3, 0xFC))
                            : cond.Contains("cloud")
                                ? (new SKColor(0x1E, 0x2E, 0x47), new SKColor(0x3B, 0x53, 0x73), new SKColor(0xCB, 0xD5, 0xE1))
                                : (new SKColor(0x0B, 0x4A, 0x8F), new SKColor(0x2A, 0x7E, 0xC7), new SKColor(0xFD, 0xE0, 0x47));

                using (var bg = new SKPaint
                {
                    Shader = SKShader.CreateLinearGradient(new SKPoint(0, 0), new SKPoint(w, h), [top, bottom], SKShaderTileMode.Clamp)
                })
                {
                    c.DrawRect(0, 0, w, h, bg);
                }

                // Soft ambient radial glow behind right-side glyph
                var orbX = w * 0.84f;
                var orbY = h * 0.48f;
                using (var halo = new SKPaint
                {
                    IsAntialias = true,
                    Shader = SKShader.CreateRadialGradient(
                        new SKPoint(orbX, orbY), Math.Min(w, h) * 0.72f,
                        [glow.WithAlpha(108), SKColors.Transparent], SKShaderTileMode.Clamp)
                })
                {
                    c.DrawCircle(orbX, orbY, Math.Min(w, h) * 0.72f, halo);
                }

                var rng = new Random(condition.GetHashCode() ^ (isNight ? 13 : 7));
                if (isNight)
                {
                    using var star = new SKPaint { IsAntialias = true, Color = new SKColor(255, 255, 255, 160) };
                    for (int i = 0; i < 42; i++)
                        c.DrawCircle((float)(rng.NextDouble() * w), (float)(rng.NextDouble() * h * 0.85), 0.9f + (float)rng.NextDouble() * 1.4f, star);
                }

                if (cond.Contains("cloud") || cond.Contains("rain") || cond.Contains("snow"))
                {
                    using var cloud = new SKPaint { IsAntialias = true, Color = new SKColor(255, 255, 255, 26) };
                    for (int i = 0; i < 5; i++)
                    {
                        var cx = (float)(rng.NextDouble() * w);
                        var cy = h * (0.28f + (float)rng.NextDouble() * 0.42f);
                        c.DrawOval(cx, cy, 85f + i * 18f, 24f + i * 4f, cloud);
                    }
                }

                if (cond.Contains("rain") || cond.Contains("drizzle") || cond.Contains("storm"))
                {
                    using var drop = new SKPaint { IsAntialias = true, StrokeWidth = 1.3f, Color = new SKColor(0xBA, 0xE6, 0xFD, 85) };
                    for (int i = 0; i < 36; i++)
                    {
                        var x = (float)(rng.NextDouble() * w);
                        var y = (float)(rng.NextDouble() * h);
                        c.DrawLine(x, y, x - 6f, y + 18f, drop);
                    }
                }
                else if (cond.Contains("snow"))
                {
                    using var flake = new SKPaint { IsAntialias = true, Color = new SKColor(255, 255, 255, 140) };
                    for (int i = 0; i < 34; i++)
                        c.DrawCircle((float)(rng.NextDouble() * w), (float)(rng.NextDouble() * h), 2f + (float)rng.NextDouble() * 2.5f, flake);
                }
            }
        }
    }
}

/// <summary>
/// Glowing multicolored Skia GPU weather glyph matching SF Symbols renderingMode(.original)
/// keyed off OpenWeatherMap icon codes (01d..50n).
/// </summary>
public sealed class WeatherGlyphCanvas : Control
{
    public string IconCode { get; set; } = "01d";
    public AppUiSkin Skin { get; set; } = AppUiSkin.LiquidGlass;

    public void Update(string iconCode, AppUiSkin skin = AppUiSkin.LiquidGlass)
    {
        IconCode = string.IsNullOrWhiteSpace(iconCode) ? "01d" : iconCode.Trim().ToLowerInvariant();
        Skin = skin;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        context.Custom(new DrawOp(new Rect(0, 0, Bounds.Width, Bounds.Height), IconCode));
    }

    private sealed class DrawOp(Rect bounds, string iconCode) : ICustomDrawOperation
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
                var size = (float)Math.Min(bounds.Width, bounds.Height);
                if (size < 8) return;
                var cx = (float)bounds.Width * 0.5f;
                var cy = (float)bounds.Height * 0.5f;
                var s = size / 64f;
                var isNight = iconCode.EndsWith('n');
                var code = iconCode.Length >= 2 ? iconCode[..2] : "01";

                if (code == "01")
                {
                    if (isNight) DrawMoon(c, cx, cy, 17f * s);
                    else DrawSun(c, cx, cy, 14f * s, 24f * s);
                }
                else if (code == "02")
                {
                    if (isNight) DrawMoon(c, cx + 10f * s, cy - 9f * s, 11f * s);
                    else DrawSun(c, cx + 10f * s, cy - 9f * s, 9.5f * s, 16f * s);
                    DrawCloud(c, cx - 3f * s, cy + 7f * s, 21f * s, new SKColor(0xEE, 0xF5, 0xFF));
                }
                else if (code is "03" or "04")
                {
                    DrawCloud(c, cx + 7f * s, cy - 4f * s, 15f * s, new SKColor(0x94, 0xA3, 0xB8));
                    DrawCloud(c, cx - 3f * s, cy + 6f * s, 21f * s, new SKColor(0xE2, 0xE8, 0xF0));
                }
                else if (code is "09" or "10")
                {
                    if (code == "10" && !isNight) DrawSun(c, cx + 11f * s, cy - 12f * s, 8f * s, 13f * s);
                    DrawCloud(c, cx, cy - 3f * s, 20f * s, new SKColor(0xCB, 0xD5, 0xE1));
                    using var rain = new SKPaint { IsAntialias = true, StrokeWidth = Math.Max(1.6f, 2.8f * s), StrokeCap = SKStrokeCap.Round, Color = new SKColor(0x38, 0xBD, 0xF8) };
                    c.DrawLine(cx - 10f * s, cy + 12f * s, cx - 13f * s, cy + 21f * s, rain);
                    c.DrawLine(cx, cy + 12f * s, cx - 3f * s, cy + 22f * s, rain);
                    c.DrawLine(cx + 10f * s, cy + 12f * s, cx + 7f * s, cy + 21f * s, rain);
                }
                else if (code == "11")
                {
                    DrawCloud(c, cx, cy - 5f * s, 20f * s, new SKColor(0x94, 0xA3, 0xB8));
                    using var bolt = new SKPath();
                    bolt.MoveTo(cx + 3f * s, cy + 4f * s);
                    bolt.LineTo(cx - 5f * s, cy + 15f * s);
                    bolt.LineTo(cx + 1f * s, cy + 15f * s);
                    bolt.LineTo(cx - 3f * s, cy + 26f * s);
                    bolt.LineTo(cx + 8f * s, cy + 12f * s);
                    bolt.LineTo(cx + 2f * s, cy + 12f * s);
                    bolt.Close();
                    using var bp = new SKPaint { IsAntialias = true, Color = new SKColor(0xFD, 0xE0, 0x47) };
                    c.DrawPath(bolt, bp);
                }
                else if (code == "13")
                {
                    DrawCloud(c, cx, cy - 4f * s, 19f * s, new SKColor(0xE2, 0xE8, 0xF0));
                    using var snow = new SKPaint { IsAntialias = true, Color = new SKColor(0xE0, 0xF2, 0xFE) };
                    c.DrawCircle(cx - 10f * s, cy + 14f * s, 2.8f * s, snow);
                    c.DrawCircle(cx, cy + 19f * s, 3f * s, snow);
                    c.DrawCircle(cx + 10f * s, cy + 14f * s, 2.8f * s, snow);
                }
                else
                {
                    using var mist = new SKPaint { IsAntialias = true, StrokeWidth = Math.Max(1.8f, 3.2f * s), StrokeCap = SKStrokeCap.Round, Color = new SKColor(0xCB, 0xD5, 0xE1, 220) };
                    c.DrawLine(cx - 18f * s, cy - 9f * s, cx + 14f * s, cy - 9f * s, mist);
                    c.DrawLine(cx - 12f * s, cy, cx + 20f * s, cy, mist);
                    c.DrawLine(cx - 18f * s, cy + 9f * s, cx + 12f * s, cy + 9f * s, mist);
                }
            }
        }

        private static void DrawSun(SKCanvas c, float cx, float cy, float r, float rayR)
        {
            using (var glow = new SKPaint
            {
                IsAntialias = true,
                Shader = SKShader.CreateRadialGradient(new SKPoint(cx, cy), rayR * 1.15f,
                    [new SKColor(0xFF, 0xD1, 0x66, 130), SKColors.Transparent], SKShaderTileMode.Clamp)
            })
            {
                c.DrawCircle(cx, cy, rayR * 1.15f, glow);
            }

            using var ray = new SKPaint { IsAntialias = true, StrokeWidth = Math.Max(1.4f, r * 0.2f), StrokeCap = SKStrokeCap.Round, Color = new SKColor(0xFF, 0xD1, 0x66) };
            for (int i = 0; i < 8; i++)
            {
                var ang = i * MathF.PI / 4f;
                c.DrawLine(cx + MathF.Cos(ang) * (r * 1.32f), cy + MathF.Sin(ang) * (r * 1.32f),
                           cx + MathF.Cos(ang) * rayR, cy + MathF.Sin(ang) * rayR, ray);
            }

            using var core = new SKPaint
            {
                IsAntialias = true,
                Shader = SKShader.CreateLinearGradient(new SKPoint(cx, cy - r), new SKPoint(cx, cy + r),
                    [new SKColor(0xFF, 0xF3, 0x80), new SKColor(0xFF, 0xA7, 0x26)], SKShaderTileMode.Clamp)
            };
            c.DrawCircle(cx, cy, r, core);
        }

        private static void DrawMoon(SKCanvas c, float cx, float cy, float r)
        {
            using var glow = new SKPaint
            {
                IsAntialias = true,
                Shader = SKShader.CreateRadialGradient(new SKPoint(cx, cy), r * 1.6f,
                    [new SKColor(0x93, 0xC5, 0xFD, 110), SKColors.Transparent], SKShaderTileMode.Clamp)
            };
            c.DrawCircle(cx, cy, r * 1.6f, glow);

            using var outer = new SKPath();
            outer.AddCircle(cx, cy, r);
            using var cutout = new SKPath();
            cutout.AddCircle(cx + r * 0.44f, cy - r * 0.26f, r * 0.84f);
            using var crescent = outer.Op(cutout, SKPathOp.Difference);
            using var mp = new SKPaint
            {
                IsAntialias = true,
                Shader = SKShader.CreateLinearGradient(new SKPoint(cx - r, cy - r), new SKPoint(cx + r, cy + r),
                    [new SKColor(0xF8, 0xFA, 0xFC), new SKColor(0x93, 0xC5, 0xFD)], SKShaderTileMode.Clamp)
            };
            if (crescent != null) c.DrawPath(crescent, mp);
        }

        private static void DrawCloud(SKCanvas c, float cx, float cy, float r, SKColor col)
        {
            using var p = new SKPaint
            {
                IsAntialias = true,
                Shader = SKShader.CreateLinearGradient(new SKPoint(cx, cy - r * 0.7f), new SKPoint(cx, cy + r * 0.5f),
                    [col, col.WithAlpha(215)], SKShaderTileMode.Clamp)
            };
            c.DrawCircle(cx - r * 0.48f, cy + r * 0.08f, r * 0.42f, p);
            c.DrawCircle(cx - r * 0.05f, cy - r * 0.14f, r * 0.56f, p);
            c.DrawCircle(cx + r * 0.48f, cy + r * 0.1f, r * 0.38f, p);
            c.DrawRoundRect(new SKRect(cx - r * 0.88f, cy + r * 0.04f, cx + r * 0.86f, cy + r * 0.50f), r * 0.24f, r * 0.24f, p);
        }
    }
}

/// <summary>
/// macOS DailyForecastCard temperature range track with #4A9EFF → #00E5FF → #FFD166 gradient pill.
/// </summary>
public sealed class TempRangeTrackCanvas : Control
{
    public double OverallMin { get; set; }
    public double OverallMax { get; set; } = 30;
    public double DayMin { get; set; }
    public double DayMax { get; set; } = 20;

    public void Update(double overallMin, double overallMax, double dayMin, double dayMax)
    {
        OverallMin = overallMin;
        OverallMax = Math.Max(overallMin + 0.5, overallMax);
        DayMin = dayMin;
        DayMax = dayMax;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        context.Custom(new DrawOp(new Rect(0, 0, Bounds.Width, Bounds.Height), OverallMin, OverallMax, DayMin, DayMax));
    }

    private sealed class DrawOp(Rect bounds, double oMin, double oMax, double dMin, double dMax) : ICustomDrawOperation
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
                if (w < 12) return;

                var barH = Math.Min(6f, h);
                var yTop = (h - barH) * 0.5f;
                var r = barH * 0.5f;

                using var track = new SKPaint { IsAntialias = true, Color = new SKColor(255, 255, 255, 22) };
                c.DrawRoundRect(new SKRect(0, yTop, w, yTop + barH), r, r, track);

                var range = Math.Max(0.5, oMax - oMin);
                var x0 = (float)Math.Clamp((dMin - oMin) / range, 0, 1) * w;
                var x1 = (float)Math.Clamp((dMax - oMin) / range, 0, 1) * w;
                if (x1 - x0 < 8f) x1 = Math.Min(w, x0 + 8f);

                using var fill = new SKPaint
                {
                    IsAntialias = true,
                    Shader = SKShader.CreateLinearGradient(new SKPoint(0, 0), new SKPoint(w, 0),
                        [new SKColor(0x4A, 0x9E, 0xFF), new SKColor(0x00, 0xE5, 0xFF), new SKColor(0xFF, 0xD1, 0x66)],
                        SKShaderTileMode.Clamp)
                };
                c.DrawRoundRect(new SKRect(x0, yTop, x1, yTop + barH), r, r, fill);
            }
        }
    }
}
