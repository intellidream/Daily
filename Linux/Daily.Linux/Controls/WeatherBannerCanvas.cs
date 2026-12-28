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
/// Procedural GPU-accelerated Skia atmospheric banner reacting to day/night & weather condition.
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
            var leaseFeature = context.TryGetFeature<ISkiaSharpApiLeaseFeature>();
            if (leaseFeature == null) return;
            using var lease = leaseFeature.Lease();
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

            // Sun / Moon ambient glow
            var orbX = w * 0.84f;
            var orbY = h * 0.34f;
            using (var halo = new SKPaint
            {
                IsAntialias = true,
                Shader = SKShader.CreateRadialGradient(new SKPoint(orbX, orbY), Math.Min(w, h) * 0.65f, [glow.WithAlpha(115), SKColors.Transparent], SKShaderTileMode.Clamp)
            })
            {
                c.DrawCircle(orbX, orbY, Math.Min(w, h) * 0.65f, halo);
            }

            var rng = new Random(condition.GetHashCode() ^ (isNight ? 13 : 7));

            if (isNight)
            {
                using var star = new SKPaint { IsAntialias = true, Color = new SKColor(255, 255, 255, 165) };
                for (int i = 0; i < 42; i++)
                    c.DrawCircle((float)(rng.NextDouble() * w), (float)(rng.NextDouble() * h * 0.8), 0.9f + (float)rng.NextDouble() * 1.4f, star);
            }

            if (cond.Contains("cloud") || cond.Contains("rain") || cond.Contains("snow"))
            {
                using var cloud = new SKPaint { IsAntialias = true, Color = new SKColor(255, 255, 255, 32) };
                for (int i = 0; i < 5; i++)
                {
                    var cx = (float)(rng.NextDouble() * w);
                    var cy = h * (0.28f + (float)rng.NextDouble() * 0.42f);
                    c.DrawOval(cx, cy, 85f + i * 18f, 24f + i * 4f, cloud);
                }
            }

            if (cond.Contains("rain") || cond.Contains("drizzle") || cond.Contains("storm"))
            {
                using var drop = new SKPaint { IsAntialias = true, StrokeWidth = 1.3f, Color = new SKColor(0xBA, 0xE6, 0xFD, 95) };
                for (int i = 0; i < 36; i++)
                {
                    var x = (float)(rng.NextDouble() * w);
                    var y = (float)(rng.NextDouble() * h);
                    c.DrawLine(x, y, x - 6f, y + 18f, drop);
                }
            }
            else if (cond.Contains("snow"))
            {
                using var flake = new SKPaint { IsAntialias = true, Color = new SKColor(255, 255, 255, 145) };
                for (int i = 0; i < 34; i++)
                    c.DrawCircle((float)(rng.NextDouble() * w), (float)(rng.NextDouble() * h), 2f + (float)rng.NextDouble() * 2.5f, flake);
            }
        }
    }
}
