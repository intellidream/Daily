using System.Diagnostics;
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

public sealed record CosmosFrameMetrics(double Fps, double FrameMs, int StarCount);

public sealed class MiniCosmosCanvas : Control
{
    private readonly record struct Star(float X, float Y, float Z, float Size, byte R, byte G, byte B, byte Alpha);

    private Star[] _stars = [];
    private int _starCount = 1500;
    private double _yaw = 0.35;
    private double _pitch = 0.42;
    private double _satellitePhase;
    private bool _isPlaying = true;
    private bool _isDragging;
    private Point _lastPointer;
    private AppUiSkin _skin = AppUiSkin.LiquidGlass;

    private readonly DispatcherTimer _timer;
    private readonly Stopwatch _frameClock = new();
    private long _lastTickTicks;
    private double _smoothedMs = 16.6;
    private int _framesSinceReport;
    private long _lastReportTicks;

    public event Action<CosmosFrameMetrics>? FrameMetricsUpdated;

    public int StarCount
    {
        get => _starCount;
        set
        {
            var clamped = Math.Clamp(value, 200, 6000);
            if (_starCount == clamped) return;
            _starCount = clamped;
            GenerateStars(clamped);
            InvalidateVisual();
        }
    }

    public bool IsPlaying
    {
        get => _isPlaying;
        set
        {
            _isPlaying = value;
            UpdateTimerState();
        }
    }

    public AppUiSkin Skin
    {
        get => _skin;
        set
        {
            if (_skin == value) return;
            _skin = value;
            InvalidateVisual();
        }
    }

    public MiniCosmosCanvas()
    {
        ClipToBounds = true;
        GenerateStars(_starCount);

        _timer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(16)
        };
        _timer.Tick += OnAnimationTick;

        PointerPressed += OnPointerPressed;
        PointerMoved += OnPointerMoved;
        PointerReleased += OnPointerReleased;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _frameClock.Restart();
        _lastTickTicks = _frameClock.ElapsedTicks;
        _lastReportTicks = _lastTickTicks;
        UpdateTimerState();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _timer.Stop();
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsVisibleProperty)
            UpdateTimerState();
    }

    private void UpdateTimerState()
    {
        if (IsVisible && _isPlaying && VisualRoot != null)
        {
            _lastTickTicks = _frameClock.ElapsedTicks;
            if (!_timer.IsEnabled) _timer.Start();
        }
        else
        {
            _timer.Stop();
        }
    }

    private void OnAnimationTick(object? sender, EventArgs e)
    {
        var now = _frameClock.ElapsedTicks;
        var dtSec = (now - _lastTickTicks) / (double)Stopwatch.Frequency;
        _lastTickTicks = now;
        if (dtSec <= 0 || dtSec > 0.25) dtSec = 0.016;

        if (!_isDragging)
            _yaw += dtSec * 0.07;

        _satellitePhase = (_satellitePhase + dtSec * 0.22) % (Math.PI * 2);

        var frameMs = dtSec * 1000.0;
        _smoothedMs = _smoothedMs * 0.85 + frameMs * 0.15;
        _framesSinceReport++;

        if ((now - _lastReportTicks) / (double)Stopwatch.Frequency >= 0.35)
        {
            var elapsedSec = (now - _lastReportTicks) / (double)Stopwatch.Frequency;
            var fps = _framesSinceReport / Math.Max(elapsedSec, 0.001);
            _framesSinceReport = 0;
            _lastReportTicks = now;
            FrameMetricsUpdated?.Invoke(new CosmosFrameMetrics(fps, _smoothedMs, _starCount));
        }

        InvalidateVisual();
    }

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        _isDragging = true;
        _lastPointer = e.GetPosition(this);
        e.Pointer.Capture(this);
    }

    private void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_isDragging) return;
        var pos = e.GetPosition(this);
        var dx = pos.X - _lastPointer.X;
        var dy = pos.Y - _lastPointer.Y;
        _lastPointer = pos;

        _yaw += dx * 0.0055;
        _pitch = Math.Clamp(_pitch + dy * 0.0045, -1.25, 1.35);
        InvalidateVisual();
    }

    private void OnPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        _isDragging = false;
        e.Pointer.Capture(null);
    }

    private void GenerateStars(int count)
    {
        var rng = new Random(20261227);
        var stars = new Star[count];
        for (int i = 0; i < count; i++)
        {
            var u = rng.NextDouble();
            var v = rng.NextDouble();
            var theta = u * 2.0 * Math.PI;
            var phi = Math.Acos(2.0 * v - 1.0);

            var x = (float)(Math.Sin(phi) * Math.Cos(theta));
            var y = (float)Math.Cos(phi);
            var z = (float)(Math.Sin(phi) * Math.Sin(theta));

            var mag = Math.Pow(rng.NextDouble(), 3.2);
            var size = (float)(0.8 + mag * 2.7);
            var alpha = (byte)(95 + mag * 160);

            // Spectral tint (blue-white / warm gold / crisp white)
            var spectral = rng.NextDouble();
            byte r, g, b;
            if (spectral < 0.22)
            {
                r = 165; g = 205; b = 255;
            }
            else if (spectral < 0.36)
            {
                r = 255; g = 216; b = 158;
            }
            else
            {
                r = 236; g = 242; b = 255;
            }

            stars[i] = new Star(x, y, z, size, r, g, b, alpha);
        }
        _stars = stars;
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        context.Custom(new SkyDrawOperation(
            new Rect(0, 0, Bounds.Width, Bounds.Height),
            _stars,
            _yaw,
            _pitch,
            _satellitePhase,
            _skin));
    }

    private sealed class SkyDrawOperation : ICustomDrawOperation
    {
        private readonly Rect _bounds;
        private readonly Star[] _stars;
        private readonly double _yaw;
        private readonly double _pitch;
        private readonly double _satellitePhase;
        private readonly AppUiSkin _skin;

        public SkyDrawOperation(Rect bounds, Star[] stars, double yaw, double pitch, double satellitePhase, AppUiSkin skin)
        {
            _bounds = bounds;
            _stars = stars;
            _yaw = yaw;
            _pitch = pitch;
            _satellitePhase = satellitePhase;
            _skin = skin;
        }

        public Rect Bounds => _bounds;
        public void Dispose() { }
        public bool Equals(ICustomDrawOperation? other) => false;
        public bool HitTest(Point p) => _bounds.Contains(p);

        public void Render(ImmediateDrawingContext context)
        {
            var leaseFeature = context.TryGetFeature<ISkiaSharpApiLeaseFeature>();
            if (leaseFeature == null) return;

            using var lease = leaseFeature.Lease();
            var canvas = lease.SkCanvas;
            var w = (float)_bounds.Width;
            var h = (float)_bounds.Height;
            if (w <= 2 || h <= 2) return;

            canvas.Save();

            var bgTop = _skin == AppUiSkin.LiquidGlass
                ? new SKColor(6, 12, 26)
                : new SKColor(0, 0, 0);
            var bgBottom = _skin switch
            {
                AppUiSkin.LcarsClassic => new SKColor(18, 10, 0),
                AppUiSkin.LcarsPicard => new SKColor(0, 12, 22),
                _ => new SKColor(14, 24, 48)
            };

            var accent = _skin switch
            {
                AppUiSkin.LcarsClassic => new SKColor(0xFF, 0x99, 0x00),
                AppUiSkin.LcarsPicard => new SKColor(0x55, 0xCC, 0xFF),
                _ => new SKColor(0x64, 0xB5, 0xF6)
            };

            using (var bgPaint = new SKPaint
            {
                Shader = SKShader.CreateLinearGradient(
                    new SKPoint(0, 0),
                    new SKPoint(0, h),
                    [bgTop, bgBottom],
                    SKShaderTileMode.Clamp)
            })
            {
                canvas.DrawRect(0, 0, w, h, bgPaint);
            }

            var cx = w * 0.5f;
            var cy = h * 0.52f;
            var radius = Math.Min(w, h) * 0.43f;

            // Subtle dome halo
            using (var glowPaint = new SKPaint
            {
                IsAntialias = true,
                Style = SKPaintStyle.Fill,
                Shader = SKShader.CreateRadialGradient(
                    new SKPoint(cx, cy),
                    radius * 1.1f,
                    [accent.WithAlpha(34), SKColors.Transparent],
                    SKShaderTileMode.Clamp)
            })
            {
                canvas.DrawCircle(cx, cy, radius * 1.1f, glowPaint);
            }

            // Concentric altitude rings (30 / 60 deg) and horizon ring
            using (var ringPaint = new SKPaint
            {
                IsAntialias = true,
                Style = SKPaintStyle.Stroke,
                StrokeWidth = 1.0f,
                Color = accent.WithAlpha(55)
            })
            {
                canvas.DrawCircle(cx, cy, radius * 0.36f, ringPaint);
                canvas.DrawCircle(cx, cy, radius * 0.70f, ringPaint);
                ringPaint.StrokeWidth = 1.8f;
                ringPaint.Color = accent.WithAlpha(135);
                canvas.DrawCircle(cx, cy, radius, ringPaint);
            }

            var cosY = Math.Cos(_yaw);
            var sinY = Math.Sin(_yaw);
            var cosP = Math.Cos(_pitch);
            var sinP = Math.Sin(_pitch);

            using (var clipPath = new SKPath())
            {
                clipPath.AddCircle(cx, cy, radius);
                canvas.Save();
                canvas.ClipPath(clipPath, SKClipOperation.Intersect, true);

                // Stars
                using var starPaint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill };
                for (int i = 0; i < _stars.Length; i++)
                {
                    var s = _stars[i];
                    var x1 = s.X * cosY - s.Z * sinY;
                    var z1 = s.X * sinY + s.Z * cosY;
                    var y2 = s.Y * cosP - z1 * sinP;
                    var z2 = s.Y * sinP + z1 * cosP;

                    if (z2 <= -0.08) continue;

                    var px = cx + (float)(x1 * radius * 0.98);
                    var py = cy - (float)(y2 * radius * 0.98);
                    var fade = z2 < 0.15 ? (z2 + 0.08) / 0.23 : 1.0;

                    starPaint.Color = new SKColor(s.R, s.G, s.B, (byte)(s.Alpha * fade));
                    canvas.DrawCircle(px, py, s.Size, starPaint);
                }

                // Stylized constellation lines connecting bright stars near zenith
                using var linePaint = new SKPaint
                {
                    IsAntialias = true,
                    Style = SKPaintStyle.Stroke,
                    StrokeWidth = 1.0f,
                    Color = accent.WithAlpha(110)
                };

                SKPoint? prev = null;
                for (int i = 0; i < Math.Min(12, _stars.Length); i++)
                {
                    var s = _stars[i * 19 % _stars.Length];
                    var x1 = s.X * cosY - s.Z * sinY;
                    var z1 = s.X * sinY + s.Z * cosY;
                    var y2 = s.Y * cosP - z1 * sinP;
                    var z2 = s.Y * sinP + z1 * cosP;
                    if (z2 <= 0.15) { prev = null; continue; }

                    var pt = new SKPoint(cx + (float)(x1 * radius * 0.92), cy - (float)(y2 * radius * 0.92));
                    if (prev.HasValue)
                        canvas.DrawLine(prev.Value, pt, linePaint);
                    prev = pt;
                }

                // ISS simulated pass track + marker
                using var trackPaint = new SKPaint
                {
                    IsAntialias = true,
                    Style = SKPaintStyle.Stroke,
                    StrokeWidth = 1.4f,
                    Color = new SKColor(0xFF, 0xCC, 0x66, 130),
                    PathEffect = SKPathEffect.CreateDash([6f, 6f], 0)
                };
                var orbitRect = new SKRect(cx - radius * 0.85f, cy - radius * 0.36f, cx + radius * 0.85f, cy + radius * 0.36f);
                canvas.Save();
                canvas.RotateDegrees(-24f, cx, cy);
                canvas.DrawOval(orbitRect, trackPaint);

                var satX = cx + (float)(Math.Cos(_satellitePhase) * radius * 0.85f);
                var satY = cy + (float)(Math.Sin(_satellitePhase) * radius * 0.36f);
                using (var satGlow = new SKPaint { IsAntialias = true, Color = new SKColor(0xFF, 0xCC, 0x66, 90) })
                    canvas.DrawCircle(satX, satY, 10f, satGlow);
                using (var satCore = new SKPaint { IsAntialias = true, Color = SKColors.White })
                    canvas.DrawCircle(satX, satY, 3.6f, satCore);
                canvas.Restore();

                canvas.Restore();
            }

            // Cardinal beacons
            using (var font = new SKFont(SKTypeface.Default, 13f))
            using (var textPaint = new SKPaint { IsAntialias = true, Color = accent })
            {
                canvas.DrawText("N", cx - 4f, cy - radius - 8f, font, textPaint);
                canvas.DrawText("S", cx - 4f, cy + radius + 16f, font, textPaint);
                canvas.DrawText("E", cx + radius + 8f, cy + 4f, font, textPaint);
                canvas.DrawText("W", cx - radius - 18f, cy + 4f, font, textPaint);
            }

            canvas.Restore();
        }
    }
}
