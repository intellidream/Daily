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
/// Renders the exact macOS LiquidGlassBackground.swift:
/// - Liquid Glass: 4-stop deep navy vertical gradient (#030609 -> #050F1A -> #0D1A35 -> #132B4A)
///   + top-center ambient radial glow (center: 0.5, 0.25, screen blend).
/// - LCARS Classic / Picard: Pure #000000 OLED black (zero gradients, zero blend overhead).
/// </summary>
public sealed class LiquidGlassBackdrop : Control
{
    public static readonly StyledProperty<AppUiSkin> SkinProperty =
        AvaloniaProperty.Register<LiquidGlassBackdrop, AppUiSkin>(nameof(Skin), AppUiSkin.LiquidGlass);

    public static readonly StyledProperty<string> GlassIntensityProperty =
        AvaloniaProperty.Register<LiquidGlassBackdrop, string>(nameof(GlassIntensity), "Standard");

    public AppUiSkin Skin
    {
        get => GetValue(SkinProperty);
        set => SetValue(SkinProperty, value);
    }

    public string GlassIntensity
    {
        get => GetValue(GlassIntensityProperty);
        set => SetValue(GlassIntensityProperty, value);
    }

    static LiquidGlassBackdrop()
    {
        AffectsRender<LiquidGlassBackdrop>(SkinProperty, GlassIntensityProperty);
    }

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(0, 0, Bounds.Width, Bounds.Height);
        if (bounds.Width < 2 || bounds.Height < 2) return;
        float glowMult = (GlassIntensity ?? "Standard").Trim().ToLowerInvariant() switch
        {
            "subtle" => 0.50f,
            "vibrant" => 1.65f,
            _ => 1.0f
        };
        context.Custom(new BackdropDrawOp(bounds, Skin.IsLcars(), glowMult));
    }

    private sealed class BackdropDrawOp(Rect bounds, bool isLcars, float glowMult) : ICustomDrawOperation
    {
        private readonly bool _isLcars = isLcars;
        private readonly float _glowMult = glowMult;
        public Rect Bounds => bounds;
        public void Dispose() { }
        public bool Equals(ICustomDrawOperation? other) =>
            other is BackdropDrawOp o && o.Bounds == Bounds && o._isLcars == _isLcars && Math.Abs(o._glowMult - _glowMult) < 0.01f;
        public bool HitTest(Point p) => false;

        public void Render(ImmediateDrawingContext context)
        {
            var leaseFeature = context.TryGetFeature<ISkiaSharpApiLeaseFeature>();
            if (leaseFeature == null) return;
            using var lease = leaseFeature.Lease();
            var canvas = lease.SkCanvas;
            var w = (float)bounds.Width;
            var h = (float)bounds.Height;

            if (_isLcars)
            {
                using var blackPaint = new SKPaint { Color = SKColors.Black };
                canvas.DrawRect(0, 0, w, h, blackPaint);
                return;
            }

            // 1. 4-stop vertical deep navy gradient matching macOS ThemeColors.bgStop0..3
            using (var bgPaint = new SKPaint
            {
                Shader = SKShader.CreateLinearGradient(
                    new SKPoint(0, 0),
                    new SKPoint(0, h),
                    [
                        SKColor.Parse("#030609"),
                        SKColor.Parse("#050F1A"),
                        SKColor.Parse("#0D1A35"),
                        SKColor.Parse("#132B4A")
                    ],
                    [0.0f, 0.35f, 0.65f, 1.0f],
                    SKShaderTileMode.Clamp)
            })
            {
                canvas.DrawRect(0, 0, w, h, bgPaint);
            }

            // 2. Ambient radial glow centered at (0.5, 0.25) with screen blend
            var radius = Math.Max(420f, Math.Max(w, h) * 0.48f);
            byte a1 = (byte)Math.Clamp((int)Math.Round(0x24 * _glowMult), 8, 96);
            byte a2 = (byte)Math.Clamp((int)Math.Round(0x0A * _glowMult), 3, 36);
            using (var glowPaint = new SKPaint
            {
                BlendMode = SKBlendMode.Screen,
                Shader = SKShader.CreateRadialGradient(
                    new SKPoint(w * 0.5f, h * 0.25f),
                    radius,
                    [
                        new SKColor(0x4A, 0x9E, 0xFF, a1),
                        new SKColor(0x00, 0xE5, 0xFF, a2),
                        SKColors.Transparent
                    ],
                    [0.0f, 0.52f, 1.0f],
                    SKShaderTileMode.Clamp)
            })
            {
                canvas.DrawRect(0, 0, w, h, glowPaint);
            }
        }
    }
}
