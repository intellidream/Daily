using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using SkiaSharp;

namespace Daily.Linux.Controls;

/// <summary>
/// Anti-aliased Skia GPU circular progress ring matching macOS HabitsDashboardCard & HealthDashboardCard.
/// </summary>
public sealed class CircularProgressRing : Control
{
    public static readonly StyledProperty<double> ProgressProperty =
        AvaloniaProperty.Register<CircularProgressRing, double>(nameof(Progress), 0.0);

    public static readonly StyledProperty<double> StrokeThicknessProperty =
        AvaloniaProperty.Register<CircularProgressRing, double>(nameof(StrokeThickness), 3.5);

    public static readonly StyledProperty<Color> StartColorProperty =
        AvaloniaProperty.Register<CircularProgressRing, Color>(nameof(StartColor), Color.Parse("#00E5FF"));

    public static readonly StyledProperty<Color> EndColorProperty =
        AvaloniaProperty.Register<CircularProgressRing, Color>(nameof(EndColor), Color.Parse("#0077B6"));

    public static readonly StyledProperty<Color> TrackColorProperty =
        AvaloniaProperty.Register<CircularProgressRing, Color>(nameof(TrackColor), Color.Parse("#1AFFFFFF"));

    public static readonly StyledProperty<bool> GlowEnabledProperty =
        AvaloniaProperty.Register<CircularProgressRing, bool>(nameof(GlowEnabled), true);

    public double Progress { get => GetValue(ProgressProperty); set => SetValue(ProgressProperty, value); }
    public double StrokeThickness { get => GetValue(StrokeThicknessProperty); set => SetValue(StrokeThicknessProperty, value); }
    public Color StartColor { get => GetValue(StartColorProperty); set => SetValue(StartColorProperty, value); }
    public Color EndColor { get => GetValue(EndColorProperty); set => SetValue(EndColorProperty, value); }
    public Color TrackColor { get => GetValue(TrackColorProperty); set => SetValue(TrackColorProperty, value); }
    public bool GlowEnabled { get => GetValue(GlowEnabledProperty); set => SetValue(GlowEnabledProperty, value); }

    static CircularProgressRing()
    {
        AffectsRender<CircularProgressRing>(ProgressProperty, StrokeThicknessProperty, StartColorProperty, EndColorProperty, TrackColorProperty, GlowEnabledProperty);
    }

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(0, 0, Bounds.Width, Bounds.Height);
        if (bounds.Width < 4 || bounds.Height < 4) return;
        context.Custom(new RingDrawOp(
            bounds,
            Math.Clamp(Progress, 0.0, 1.0),
            (float)StrokeThickness,
            ToSk(StartColor),
            ToSk(EndColor),
            ToSk(TrackColor),
            GlowEnabled));
    }

    private static SKColor ToSk(Color c) => new(c.R, c.G, c.B, c.A);

    private sealed class RingDrawOp(
        Rect bounds,
        double progress,
        float strokeWidth,
        SKColor start,
        SKColor end,
        SKColor track,
        bool glow) : ICustomDrawOperation
    {
        public Rect Bounds => bounds;
        public void Dispose() { }
        public bool Equals(ICustomDrawOperation? other) => false;
        public bool HitTest(Point p) => false;

        public void Render(ImmediateDrawingContext context)
        {
            var leaseFeature = context.TryGetFeature<ISkiaSharpApiLeaseFeature>();
            if (leaseFeature == null) return;
            using var lease = leaseFeature.Lease();
            var canvas = lease.SkCanvas;

            var size = (float)Math.Min(bounds.Width, bounds.Height);
            var pad = strokeWidth * 0.5f + (glow ? 2.5f : 0.5f);
            var left = ((float)bounds.Width - size) * 0.5f + pad;
            var top = ((float)bounds.Height - size) * 0.5f + pad;
            var rect = new SKRect(left, top, left + size - pad * 2f, top + size - pad * 2f);
            if (rect.Width <= 2 || rect.Height <= 2) return;

            using var trackPaint = new SKPaint
            {
                Color = track,
                IsAntialias = true,
                Style = SKPaintStyle.Stroke,
                StrokeWidth = strokeWidth
            };
            canvas.DrawOval(rect, trackPaint);

            if (progress <= 0.002) return;

            var sweep = (float)(progress * 360.0);
            using var shader = SKShader.CreateLinearGradient(
                new SKPoint(rect.Left, rect.Top),
                new SKPoint(rect.Right, rect.Bottom),
                [start, end],
                SKShaderTileMode.Clamp);

            if (glow)
            {
                using var glowPaint = new SKPaint
                {
                    Color = start.WithAlpha(90),
                    IsAntialias = true,
                    Style = SKPaintStyle.Stroke,
                    StrokeWidth = strokeWidth + 3.0f,
                    StrokeCap = SKStrokeCap.Round,
                    MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 2.2f)
                };
                canvas.DrawArc(rect, -90f, sweep, false, glowPaint);
            }

            using var arcPaint = new SKPaint
            {
                Shader = shader,
                IsAntialias = true,
                Style = SKPaintStyle.Stroke,
                StrokeWidth = strokeWidth,
                StrokeCap = SKStrokeCap.Round
            };
            canvas.DrawArc(rect, -90f, sweep, false, arcPaint);
        }
    }
}
