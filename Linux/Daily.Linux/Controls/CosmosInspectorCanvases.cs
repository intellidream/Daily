using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using Daily.Models;
using SkiaSharp;

namespace Daily.Linux.Controls;

/// <summary>
/// Skia GPU Lunar Disc inspector showing real-time lit/shadow terminator phase
/// from MoonPhaseInfo.IlluminatedFraction &amp; IsWaxing.
/// </summary>
public sealed class MoonPhaseInspectorCanvas : Control
{
    public double IlluminatedFraction { get; set; } = 0.5;
    public bool IsWaxing { get; set; } = true;
    public bool NightVision { get; set; }

    public void Update(double illuminatedFraction, bool isWaxing, bool nightVision)
    {
        IlluminatedFraction = Math.Clamp(illuminatedFraction, 0, 1);
        IsWaxing = isWaxing;
        NightVision = nightVision;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        context.Custom(new DrawOp(new Rect(0, 0, Bounds.Width, Bounds.Height), IlluminatedFraction, IsWaxing, NightVision));
    }

    private sealed class DrawOp(Rect bounds, double k, bool waxing, bool nightVision) : ICustomDrawOperation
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
                var r = Math.Min(w, h) * 0.40f;
                if (r < 6) return;
                var cx = w * 0.5f;
                var cy = h * 0.5f;

                var litColor = nightVision ? new SKColor(0xFF, 0x55, 0x44) : new SKColor(0xE8, 0xED, 0xF5);
                var darkColor = nightVision ? new SKColor(0x28, 0x05, 0x05) : new SKColor(0x11, 0x18, 0x27);

                // Soft lunar halo
                using (var halo = new SKPaint
                {
                    IsAntialias = true,
                    Shader = SKShader.CreateRadialGradient(new SKPoint(cx, cy), r * 1.45f,
                        [litColor.WithAlpha((byte)(55 + k * 75)), SKColors.Transparent], SKShaderTileMode.Clamp)
                })
                {
                    c.DrawCircle(cx, cy, r * 1.45f, halo);
                }

                // Dark lunar disc base
                using (var basePaint = new SKPaint { IsAntialias = true, Color = darkColor })
                    c.DrawCircle(cx, cy, r, basePaint);

                // Clip to lunar circle and draw lit terminator
                c.Save();
                using var clip = new SKPath();
                clip.AddCircle(cx, cy, r);
                c.ClipPath(clip, SKClipOperation.Intersect, true);

                using (var litPath = new SKPath())
                {
                    // Scan horizontal slices for accurate elliptical terminator
                    const int steps = 48;
                    for (int i = 0; i <= steps; i++)
                    {
                        var t = -1.0 + 2.0 * i / steps;
                        var y = cy + (float)(t * r);
                        var halfW = (float)(Math.Sqrt(Math.Max(0, 1.0 - t * t)) * r);
                        var termX = (float)((1.0 - 2.0 * k) * halfW);
                        var x0 = waxing ? cx + termX : cx - halfW;
                        var x1 = waxing ? cx + halfW : cx - termX;
                        if (x1 > x0)
                        {
                            using var litP = new SKPaint { IsAntialias = true, Color = litColor };
                            c.DrawRect(x0, y - 1f, x1 - x0, (float)(2.4 * r / steps) + 1f, litP);
                        }
                    }
                }

                // Subtle maria patches for realism
                using var maria = new SKPaint { IsAntialias = true, Color = darkColor.WithAlpha(55) };
                c.DrawCircle(cx - r * 0.25f, cy - r * 0.18f, r * 0.22f, maria);
                c.DrawCircle(cx + r * 0.18f, cy + r * 0.10f, r * 0.18f, maria);
                c.DrawCircle(cx - r * 0.08f, cy + r * 0.30f, r * 0.14f, maria);
                c.Restore();

                using var rim = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1f, Color = litColor.WithAlpha(90) };
                c.DrawCircle(cx, cy, r, rim);
            }
        }
    }
}

/// <summary>
/// Live Galilean Moons eyepiece diagram (Jupiter + Io, Europa, Ganymede, Callisto)
/// powered by AstronomyService.Shared.GetJupiterMoons.
/// </summary>
public sealed class JupiterMoonsInspectorCanvas : Control
{
    public JupiterMoonsState? MoonsState { get; set; }
    public bool NightVision { get; set; }

    public void Update(JupiterMoonsState state, bool nightVision)
    {
        MoonsState = state;
        NightVision = nightVision;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        context.Custom(new DrawOp(new Rect(0, 0, Bounds.Width, Bounds.Height), MoonsState, NightVision));
    }

    private sealed class DrawOp(Rect bounds, JupiterMoonsState? state, bool nightVision) : ICustomDrawOperation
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
                if (w < 60 || h < 30) return;

                var cx = w * 0.5f;
                var cy = h * 0.50f;
                var jupR = Math.Min(11f, h * 0.22f);
                var maxOffsetR = Math.Max(20f, state?.All.Max(m => Math.Abs(m.XRadius)) is double mx && mx > 1 ? (float)mx + 2f : 26f);
                var pxPerR = (w * 0.44f) / maxOffsetR;

                // Equatorial plane guide line
                var axisCol = nightVision ? new SKColor(255, 60, 50, 55) : new SKColor(148, 163, 184, 48);
                using (var axis = new SKPaint { IsAntialias = true, StrokeWidth = 0.8f, Color = axisCol, PathEffect = SKPathEffect.CreateDash([3f, 3f], 0) })
                    c.DrawLine(12, cy, w - 12, cy, axis);

                // Jupiter banded oblate disc
                var jupRect = new SKRect(cx - jupR * 1.07f, cy - jupR * 0.94f, cx + jupR * 1.07f, cy + jupR * 0.94f);
                using (var jupFill = new SKPaint
                {
                    IsAntialias = true,
                    Shader = SKShader.CreateLinearGradient(
                        new SKPoint(cx, jupRect.Top), new SKPoint(cx, jupRect.Bottom),
                        nightVision
                            ? [new SKColor(0xFF, 0x5A, 0x45), new SKColor(0x8B, 0x1A, 0x14), new SKColor(0xFF, 0x44, 0x33)]
                            : [new SKColor(0xF6, 0xD7, 0xB0), new SKColor(0xC8, 0x8A, 0x5B), new SKColor(0xE8, 0xC6, 0x9C)],
                        SKShaderTileMode.Clamp)
                })
                {
                    c.DrawOval(jupRect, jupFill);
                }

                if (state == null) return;
                using var lblFont = new SKFont(SKTypeface.FromFamilyName(null, SKFontStyle.Bold), 9.5f);
                using var mp = new SKPaint { IsAntialias = true };
                using var lp = new SKPaint { IsAntialias = true, Color = nightVision ? new SKColor(255, 110, 95) : new SKColor(0xCB, 0xD5, 0xE1) };

                string[] shortNames = ["Io", "Eu", "Ga", "Ca"];
                var all = state.All;
                for (int i = 0; i < all.Count; i++)
                {
                    var m = all[i];
                    if (m.IsOcculted) continue;
                    var mxPos = cx + (float)(m.XRadius * pxPerR);
                    var myPos = cy - (float)(m.YRadius * pxPerR * 0.35);
                    mp.Color = nightVision ? new SKColor(0xFF, 0x6E, 0x55) : (m.IsTransiting ? new SKColor(0x00, 0xE5, 0xFF) : new SKColor(0xFD, 0xE6, 0x8A));
                    c.DrawCircle(mxPos, myPos, 3.0f, mp);
                    var labelY = Math.Clamp(i % 2 == 0 ? myPos - 8f : myPos + 14f, 11f, h - 4f);
                    c.DrawText(shortNames[i], mxPos, labelY, SKTextAlign.Center, lblFont, lp);
                }
            }
        }
    }
}
