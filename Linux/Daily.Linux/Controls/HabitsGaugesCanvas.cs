using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using Avalonia.Threading;
using SkiaSharp;

namespace Daily.Linux.Controls;

public sealed record HabitStratumInfo(string Name, double Amount, string PrimaryHex, string SecondaryHex, int SortOrder);

/// <summary>
/// Skia GPU port of macOS WaterProgressWaveView.swift:
/// - 250x250 ambient radial glow + 210x210 frosted circular vessel
/// - Multi-liquid stratified sine waves (Water bottom, Tea middle, Coffee top)
/// - Dual out-of-phase front/back waves that surge for 2.5s on value change (0% idle CPU after settle)
/// - Segmented outer ring + specular shimmer rim + central readout & breakdown strip.
/// </summary>
public sealed class WaterProgressWaveCanvas : Control
{
    public static readonly StyledProperty<double> CurrentMlProperty =
        AvaloniaProperty.Register<WaterProgressWaveCanvas, double>(nameof(CurrentMl), 0.0);

    public static readonly StyledProperty<double> GoalMlProperty =
        AvaloniaProperty.Register<WaterProgressWaveCanvas, double>(nameof(GoalMl), 2000.0);

    public static readonly StyledProperty<IReadOnlyList<HabitStratumInfo>> StrataProperty =
        AvaloniaProperty.Register<WaterProgressWaveCanvas, IReadOnlyList<HabitStratumInfo>>(nameof(Strata), []);

    public double CurrentMl { get => GetValue(CurrentMlProperty); set => SetValue(CurrentMlProperty, value); }
    public double GoalMl { get => GetValue(GoalMlProperty); set => SetValue(GoalMlProperty, value); }
    public IReadOnlyList<HabitStratumInfo> Strata { get => GetValue(StrataProperty); set => SetValue(StrataProperty, value); }

    private double _waveOffset1;
    private double _waveOffset2 = 90.0;
    private double _surgeEnergy; // 1.0 down to 0.0 over 2.5s
    private readonly DispatcherTimer _animTimer;
    private long _lastTickMs;

    public WaterProgressWaveCanvas()
    {
        Width = 264;
        Height = 264;
        _animTimer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
        _animTimer.Tick += OnAnimTick;
    }

    static WaterProgressWaveCanvas()
    {
        AffectsRender<WaterProgressWaveCanvas>(CurrentMlProperty, GoalMlProperty, StrataProperty);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == CurrentMlProperty && IsVisible && VisualRoot != null)
        {
            TriggerSurge();
        }
        else if (change.Property == IsVisibleProperty && !IsVisible)
        {
            _animTimer.Stop();
            _surgeEnergy = 0;
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        TriggerSurge();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _animTimer.Stop();
        base.OnDetachedFromVisualTree(e);
    }

    public void TriggerSurge()
    {
        _surgeEnergy = 1.0;
        _lastTickMs = Environment.TickCount64;
        if (IsVisible && VisualRoot != null && !_animTimer.IsEnabled)
            _animTimer.Start();
    }

    private void OnAnimTick(object? sender, EventArgs e)
    {
        if (!IsVisible || VisualRoot == null)
        {
            _animTimer.Stop();
            return;
        }

        var now = Environment.TickCount64;
        var dt = Math.Clamp((now - _lastTickMs) / 1000.0, 0.004, 0.05);
        _lastTickMs = now;

        _waveOffset1 = (_waveOffset1 + dt * 155.0) % 360.0;
        _waveOffset2 = (_waveOffset2 - dt * 115.0 + 360.0) % 360.0;
        _surgeEnergy = Math.Max(0.0, _surgeEnergy - dt / 2.5);

        InvalidateVisual();
        if (_surgeEnergy <= 0.001)
            _animTimer.Stop();
    }

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(0, 0, Bounds.Width, Bounds.Height);
        if (bounds.Width < 16 || bounds.Height < 16) return;

        var goal = Math.Max(GoalMl, 1.0);
        var current = Math.Max(CurrentMl, 0.0);
        var norm = Math.Clamp(current / goal, 0.0, 1.0);
        var pct = (int)(current / goal * 100.0);

        var layers = Strata.Count > 0
            ? Strata.OrderBy(s => s.SortOrder).ToList()
            : [new HabitStratumInfo("Water", current, "#00E5FF", "#4A9EFF", 0)];

        context.Custom(new WaveDrawOp(bounds, current, goal, norm, pct, layers, _waveOffset1, _waveOffset2, _surgeEnergy));
    }

    private sealed class WaveDrawOp(
        Rect bounds,
        double currentMl,
        double goalMl,
        double norm,
        int pct,
        List<HabitStratumInfo> layers,
        double off1,
        double off2,
        double surge) : ICustomDrawOperation
    {
        public Rect Bounds => bounds;
        public void Dispose() { }
        public bool Equals(ICustomDrawOperation? other) => false;
        public bool HitTest(Point p) => false;

        public void Render(ImmediateDrawingContext context)
        {
            var lease = context.TryGetFeature<ISkiaSharpApiLeaseFeature>()?.Lease();
            if (lease == null) return;
            using var _ = lease;
            var c = lease.SkCanvas;

            var cx = (float)bounds.Width * 0.5f;
            var cy = (float)bounds.Height * 0.5f;
            var vesselR = Math.Min(cx, cy) * 0.80f;
            var glowR = Math.Min(cx, cy) * 0.98f;
            var dominant = SKColor.Parse(layers[0].PrimaryHex);

            // 1. Ambient radial glow
            using (var glowPaint = new SKPaint
            {
                Shader = SKShader.CreateRadialGradient(
                    new SKPoint(cx, cy), glowR,
                    [dominant.WithAlpha(64), SKColor.Parse("#4A9EFF").WithAlpha(24), SKColors.Transparent],
                    [0.25f, 0.65f, 1.0f], SKShaderTileMode.Clamp)
            })
            {
                c.DrawCircle(cx, cy, glowR, glowPaint);
            }

            // 2. Frosted vessel base
            using (var vesselBg = new SKPaint { Color = new SKColor(255, 255, 255, 11), IsAntialias = true })
                c.DrawCircle(cx, cy, vesselR, vesselBg);

            // 3. Multi-liquid stratified waves clipped to circle
            c.Save();
            using (var clip = new SKPath())
            {
                clip.AddCircle(cx, cy, vesselR);
                c.ClipPath(clip, SKClipOperation.Intersect, true);
            }

            var totalAmt = Math.Max(layers.Sum(l => l.Amount), 0.0001);
            var cum = 0.0;
            var computed = new List<(HabitStratumInfo Info, double Start, double End)>(layers.Count);
            foreach (var l in layers)
            {
                var start = cum;
                var frac = currentMl > 0 ? l.Amount / totalAmt : 0;
                cum = Math.Min(1.0, cum + frac * norm);
                computed.Add((l, start, cum));
            }

            var left = cx - vesselR;
            var top = cy - vesselR;
            var diam = vesselR * 2f;
            var ampBack = (float)(2.0 + surge * 5.5);
            var ampFront = (float)(1.8 + surge * 4.2);

            for (int i = computed.Count - 1; i >= 0; i--)
            {
                var (info, _, endP) = computed[i];
                if (endP <= 0.002) continue;
                var p1 = SKColor.Parse(info.PrimaryHex);
                var p2 = SKColor.Parse(info.SecondaryHex);
                var phase = i * 40.0;

                DrawWave(c, left, top, diam, endP, off2 + phase, ampBack, p2.WithAlpha(122), p1.WithAlpha(90));
                DrawWave(c, left, top, diam, endP, off1 + phase, ampFront, p1.WithAlpha(216), p2.WithAlpha(235));
            }
            c.Restore();

            // 4. Inner shimmer border
            using (var rim = new SKPaint
            {
                IsAntialias = true,
                Style = SKPaintStyle.Stroke,
                StrokeWidth = 1.8f,
                Shader = SKShader.CreateLinearGradient(
                    new SKPoint(cx - vesselR, cy - vesselR),
                    new SKPoint(cx + vesselR, cy + vesselR),
                    [new SKColor(255, 255, 255, 150), new SKColor(255, 255, 255, 28), SKColor.Parse("#00E5FF").WithAlpha(105)],
                    SKShaderTileMode.Clamp)
            })
            {
                c.DrawCircle(cx, cy, vesselR, rim);
            }

            // 5. Outer segmented progress ring
            var ringR = vesselR + 6f;
            var ringRect = new SKRect(cx - ringR, cy - ringR, cx + ringR, cy + ringR);
            using (var track = new SKPaint { Color = new SKColor(255, 255, 255, 22), Style = SKPaintStyle.Stroke, StrokeWidth = 3.5f, IsAntialias = true })
                c.DrawOval(ringRect, track);

            if (norm > 0.004)
            {
                if (computed.Count > 1)
                {
                    foreach (var (info, start, end) in computed)
                    {
                        var span = (float)((end - start) * 360.0);
                        if (span < 0.5f) continue;
                        var col = SKColor.Parse(info.PrimaryHex);
                        using var segGlow = new SKPaint { Color = col.WithAlpha(85), Style = SKPaintStyle.Stroke, StrokeWidth = 7f, StrokeCap = SKStrokeCap.Round, IsAntialias = true, MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 2.5f) };
                        using var segPaint = new SKPaint { Color = col, Style = SKPaintStyle.Stroke, StrokeWidth = 3.6f, StrokeCap = SKStrokeCap.Round, IsAntialias = true };
                        var sAng = -90f + (float)(start * 360.0);
                        c.DrawArc(ringRect, sAng, span, false, segGlow);
                        c.DrawArc(ringRect, sAng, span, false, segPaint);
                    }
                }
                else
                {
                    var sweep = (float)(norm * 360.0);
                    var col = norm >= 1.0 ? SKColor.Parse("#00FFB2") : SKColor.Parse("#00E5FF");
                    using var sg = new SKPaint { Color = col.WithAlpha(90), Style = SKPaintStyle.Stroke, StrokeWidth = 7f, StrokeCap = SKStrokeCap.Round, IsAntialias = true, MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 2.8f) };
                    using var sp = new SKPaint
                    {
                        Style = SKPaintStyle.Stroke,
                        StrokeWidth = 3.6f,
                        StrokeCap = SKStrokeCap.Round,
                        IsAntialias = true,
                        Shader = SKShader.CreateLinearGradient(new SKPoint(ringRect.Left, ringRect.Top), new SKPoint(ringRect.Right, ringRect.Bottom), [SKColor.Parse("#00E5FF"), SKColor.Parse("#4A9EFF"), SKColor.Parse("#00FFB2")], SKShaderTileMode.Clamp)
                    };
                    c.DrawArc(ringRect, -90f, sweep, false, sg);
                    c.DrawArc(ringRect, -90f, sweep, false, sp);
                }
            }

            // 6. Central readout
            using var valFont = new SKFont(SKTypeface.FromFamilyName(null, SKFontStyle.Bold), 35f);
            using var subFont = new SKFont(SKTypeface.Default, 12f);
            using var badgeFont = new SKFont(SKTypeface.FromFamilyName(null, SKFontStyle.Bold), 10.5f);
            using var textShadow = new SKPaint { Color = SKColors.White, IsAntialias = true };

            c.DrawText($"{currentMl:0}", cx, cy + 4f, SKTextAlign.Center, valFont, textShadow);
            using var subPaint = new SKPaint { Color = new SKColor(255, 255, 255, 220), IsAntialias = true };
            c.DrawText($"of {goalMl:0} ml ({pct}%)", cx, cy + 25f, SKTextAlign.Center, subFont, subPaint);

            var met = currentMl >= goalMl && goalMl > 0;
            var badgeText = met ? "Goal Achieved" : $"{Math.Max(0, goalMl - currentMl):0} ml left";
            var badgeColor = met ? SKColor.Parse("#00FFB2") : new SKColor(255, 255, 255, 190);
            var bw = Math.Max(82f, badgeFont.MeasureText(badgeText) + 18f);
            var br = new SKRect(cx - bw * 0.5f, cy + 36f, cx + bw * 0.5f, cy + 56f);
            using var bBg = new SKPaint { Color = new SKColor(0, 0, 0, 96), IsAntialias = true };
            c.DrawRoundRect(br, 10f, 10f, bBg);
            using var bFg = new SKPaint { Color = badgeColor, IsAntialias = true };
            c.DrawText(badgeText, cx, cy + 50f, SKTextAlign.Center, badgeFont, bFg);

            if (layers.Count > 1)
            {
                var summary = string.Join(" | ", layers.Select(l => $"{l.Name} {l.Amount:0}"));
                using var sumFont = new SKFont(SKTypeface.Default, 9.5f);
                using var sumPaint = new SKPaint { Color = new SKColor(255, 255, 255, 195), IsAntialias = true };
                c.DrawText(summary, cx, cy + 72f, SKTextAlign.Center, sumFont, sumPaint);
            }
        }

        private static void DrawWave(SKCanvas c, float left, float top, float diam, double percent, double offsetDeg, float amp, SKColor cTop, SKColor cBot)
        {
            var baseY = top + diam * (float)(1.0 - Math.Clamp(percent, 0.0, 1.0));
            var radOff = offsetDeg * Math.PI / 180.0;
            using var path = new SKPath();
            path.MoveTo(left, top + diam);
            path.LineTo(left, baseY);
            for (float x = 0; x <= diam; x += 4f)
            {
                var rel = x / diam;
                var y = baseY + (float)Math.Sin(rel * 2.0 * Math.PI + radOff) * amp;
                path.LineTo(left + x, y);
            }
            path.LineTo(left + diam, top + diam);
            path.Close();

            using var paint = new SKPaint
            {
                IsAntialias = true,
                Shader = SKShader.CreateLinearGradient(
                    new SKPoint(left, baseY), new SKPoint(left, top + diam),
                    [cTop, cBot], SKShaderTileMode.Clamp)
            };
            c.DrawPath(path, paint);
        }
    }
}

/// <summary>
/// Skia GPU port of macOS SmokesLungsGaugeView.swift:
/// - Exact anatomical Vector Lungs + bronchial airway tree
/// - Dynamic pink (#FF6B8B) -> dusty rose -> ashen gray -> soot charcoal tissue interpolation
/// - 252-degree segmented outer progress arc by smoke type
/// - Strict today-only craving badge readout.
/// </summary>
public sealed class SmokesLungsGaugeCanvas : Control
{
    public static readonly StyledProperty<int> CountTodayProperty =
        AvaloniaProperty.Register<SmokesLungsGaugeCanvas, int>(nameof(CountToday), 0);

    public static readonly StyledProperty<int> BaselineCountProperty =
        AvaloniaProperty.Register<SmokesLungsGaugeCanvas, int>(nameof(BaselineCount), 10);

    public static readonly StyledProperty<string> BadgeTextProperty =
        AvaloniaProperty.Register<SmokesLungsGaugeCanvas, string>(nameof(BadgeText), "Smoke-Free Today!");

    public static readonly StyledProperty<Color> BadgeColorProperty =
        AvaloniaProperty.Register<SmokesLungsGaugeCanvas, Color>(nameof(BadgeColor), Color.Parse("#00FFB2"));

    public static readonly StyledProperty<IReadOnlyList<HabitStratumInfo>> SmokeBreakdownProperty =
        AvaloniaProperty.Register<SmokesLungsGaugeCanvas, IReadOnlyList<HabitStratumInfo>>(nameof(SmokeBreakdown), []);

    public int CountToday { get => GetValue(CountTodayProperty); set => SetValue(CountTodayProperty, value); }
    public int BaselineCount { get => GetValue(BaselineCountProperty); set => SetValue(BaselineCountProperty, value); }
    public string BadgeText { get => GetValue(BadgeTextProperty); set => SetValue(BadgeTextProperty, value); }
    public Color BadgeColor { get => GetValue(BadgeColorProperty); set => SetValue(BadgeColorProperty, value); }
    public IReadOnlyList<HabitStratumInfo> SmokeBreakdown { get => GetValue(SmokeBreakdownProperty); set => SetValue(SmokeBreakdownProperty, value); }

    private double _pulseScale = 1.0;
    private double _pulsePhase;
    private readonly DispatcherTimer _pulseTimer;

    public SmokesLungsGaugeCanvas()
    {
        Width = 264;
        Height = 264;
        _pulseTimer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
        _pulseTimer.Tick += OnPulseTick;
    }

    static SmokesLungsGaugeCanvas()
    {
        AffectsRender<SmokesLungsGaugeCanvas>(CountTodayProperty, BaselineCountProperty, BadgeTextProperty, BadgeColorProperty, SmokeBreakdownProperty);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == CountTodayProperty && IsVisible && VisualRoot != null)
        {
            _pulsePhase = 0;
            if (!_pulseTimer.IsEnabled) _pulseTimer.Start();
        }
        else if (change.Property == IsVisibleProperty && !IsVisible)
        {
            _pulseTimer.Stop();
            _pulseScale = 1.0;
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _pulseTimer.Stop();
        base.OnDetachedFromVisualTree(e);
    }

    private void OnPulseTick(object? sender, EventArgs e)
    {
        _pulsePhase += 0.055;
        if (_pulsePhase >= Math.PI)
        {
            _pulseScale = 1.0;
            _pulseTimer.Stop();
        }
        else
        {
            _pulseScale = 1.0 + Math.Sin(_pulsePhase) * 0.055;
        }
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(0, 0, Bounds.Width, Bounds.Height);
        if (bounds.Width < 16 || bounds.Height < 16) return;

        context.Custom(new LungsDrawOp(
            bounds,
            CountToday,
            Math.Max(BaselineCount, 1),
            BadgeText,
            new SKColor(BadgeColor.R, BadgeColor.G, BadgeColor.B, BadgeColor.A),
            SmokeBreakdown.ToList(),
            (float)_pulseScale));
    }

    private static SKColor InterpolateLungColor(double ratio)
    {
        if (ratio <= 0) return new SKColor(255, 107, 139);
        if (ratio <= 0.35) return Lerp(new(255, 107, 139), new(215, 125, 145), ratio / 0.35);
        if (ratio <= 0.75) return Lerp(new(215, 125, 145), new(120, 113, 108), (ratio - 0.35) / 0.40);
        if (ratio <= 1.0) return Lerp(new(120, 113, 108), new(75, 85, 99), (ratio - 0.75) / 0.25);
        return Lerp(new(75, 85, 99), new(39, 39, 42), Math.Clamp((ratio - 1.0) / 0.5, 0, 1));
    }

    private static SKColor Lerp(SKColor a, SKColor b, double t) => new(
        (byte)(a.Red + (b.Red - a.Red) * t),
        (byte)(a.Green + (b.Green - a.Green) * t),
        (byte)(a.Blue + (b.Blue - a.Blue) * t));

    private sealed class LungsDrawOp(
        Rect bounds,
        int count,
        int baseline,
        string badgeText,
        SKColor badgeColor,
        List<HabitStratumInfo> breakdown,
        float pulseScale) : ICustomDrawOperation
    {
        public Rect Bounds => bounds;
        public void Dispose() { }
        public bool Equals(ICustomDrawOperation? other) => false;
        public bool HitTest(Point p) => false;

        public void Render(ImmediateDrawingContext context)
        {
            var lease = context.TryGetFeature<ISkiaSharpApiLeaseFeature>()?.Lease();
            if (lease == null) return;
            using var _ = lease;
            var c = lease.SkCanvas;

            var cx = (float)bounds.Width * 0.5f;
            var cy = (float)bounds.Height * 0.5f;
            var vesselR = Math.Min(cx, cy) * 0.80f;
            var glowR = Math.Min(cx, cy) * 0.98f;
            var ratio = Math.Clamp(count / (double)baseline, 0.0, 1.5);
            var statusColor = count == 0 ? SKColor.Parse("#00FFB2")
                : (ratio <= 0.6 ? SKColor.Parse("#00E5FF")
                : (ratio <= 1.0 ? SKColor.Parse("#FFB800") : SKColor.Parse("#FF3B30")));
            var lungColor = InterpolateLungColor(ratio);

            // 1. Ambient radial glow
            using (var glow = new SKPaint
            {
                Shader = SKShader.CreateRadialGradient(new SKPoint(cx, cy), glowR,
                    [lungColor.WithAlpha(82), statusColor.WithAlpha(30), SKColors.Transparent],
                    [0.25f, 0.65f, 1.0f], SKShaderTileMode.Clamp)
            })
                c.DrawCircle(cx, cy, glowR, glow);

            // 2. Glass vessel
            using (var bg = new SKPaint { Color = new SKColor(255, 255, 255, 11), IsAntialias = true })
                c.DrawCircle(cx, cy, vesselR, bg);

            // 3. Vector Lungs silhouette + bronchial tree
            c.Save();
            c.Translate(cx, cy);
            c.Scale(pulseScale, pulseScale);
            var lungSize = vesselR * 1.28f;
            var ox = -lungSize * 0.5f;
            var oy = -lungSize * 0.5f;

            using var lungs = BuildLungsPath(ox, oy, lungSize, lungSize);
            using var bronchi = BuildBronchiPath(ox, oy, lungSize, lungSize);

            using (var fill = new SKPaint
            {
                IsAntialias = true,
                Shader = SKShader.CreateLinearGradient(new SKPoint(0, oy), new SKPoint(0, oy + lungSize),
                    [lungColor.WithAlpha(158), lungColor.WithAlpha(76)], SKShaderTileMode.Clamp)
            })
                c.DrawPath(lungs, fill);

            using (var stroke = new SKPaint { Color = lungColor.WithAlpha(205), Style = SKPaintStyle.Stroke, StrokeWidth = 1.6f, IsAntialias = true })
                c.DrawPath(lungs, stroke);

            using (var bStroke = new SKPaint { Color = lungColor.WithAlpha(180), Style = SKPaintStyle.Stroke, StrokeWidth = 1.25f, StrokeCap = SKStrokeCap.Round, IsAntialias = true })
                c.DrawPath(bronchi, bStroke);
            c.Restore();

            // 4. Outer 252-deg track arc (144deg start -> 252deg sweep matches SwiftUI trim 0.15..0.85 rotated +90)
            var ringR = vesselR + 6f;
            var ringRect = new SKRect(cx - ringR, cy - ringR, cx + ringR, cy + ringR);
            using (var track = new SKPaint { Color = new SKColor(255, 255, 255, 26), Style = SKPaintStyle.Stroke, StrokeWidth = 6f, StrokeCap = SKStrokeCap.Round, IsAntialias = true })
                c.DrawArc(ringRect, 144f, 252f, false, track);

            var activeRatio = Math.Clamp(ratio, 0.0, 1.0);
            if (count > 0 && activeRatio > 0.005)
            {
                if (breakdown.Count > 1)
                {
                    var total = Math.Max(breakdown.Sum(b => b.Amount), 0.0001);
                    var cur = 144f;
                    var fullSpan = (float)(252.0 * activeRatio);
                    foreach (var item in breakdown)
                    {
                        var span = (float)(item.Amount / total) * fullSpan;
                        if (span < 0.8f) continue;
                        var col = SKColor.Parse(item.PrimaryHex);
                        using var p = new SKPaint { Color = col, Style = SKPaintStyle.Stroke, StrokeWidth = 6f, StrokeCap = SKStrokeCap.Round, IsAntialias = true };
                        c.DrawArc(ringRect, cur, span, false, p);
                        cur += span;
                    }
                }
                else
                {
                    var sweep = (float)(252.0 * activeRatio);
                    using var pg = new SKPaint { Color = statusColor.WithAlpha(95), Style = SKPaintStyle.Stroke, StrokeWidth = 10f, StrokeCap = SKStrokeCap.Round, IsAntialias = true, MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 3f) };
                    using var p = new SKPaint
                    {
                        Style = SKPaintStyle.Stroke,
                        StrokeWidth = 6f,
                        StrokeCap = SKStrokeCap.Round,
                        IsAntialias = true,
                        Shader = SKShader.CreateLinearGradient(new SKPoint(ringRect.Left, ringRect.Bottom), new SKPoint(ringRect.Right, ringRect.Top),
                            [SKColor.Parse("#00FFB2"), SKColor.Parse("#00E5FF"), statusColor], SKShaderTileMode.Clamp)
                    };
                    c.DrawArc(ringRect, 144f, sweep, false, pg);
                    c.DrawArc(ringRect, 144f, sweep, false, p);
                }
            }

            // 5. Center readout
            using var valFont = new SKFont(SKTypeface.FromFamilyName(null, SKFontStyle.Bold), 39f);
            using var subFont = new SKFont(SKTypeface.Default, 12f);
            using var badgeFont = new SKFont(SKTypeface.FromFamilyName(null, SKFontStyle.Bold), 10.5f);
            using var white = new SKPaint { Color = SKColors.White, IsAntialias = true };
            c.DrawText($"{count}", cx, cy + 5f, SKTextAlign.Center, valFont, white);

            using var sub = new SKPaint { Color = new SKColor(255, 255, 255, 215), IsAntialias = true };
            c.DrawText($"of {baseline} baseline max", cx, cy + 25f, SKTextAlign.Center, subFont, sub);

            var bw = Math.Max(104f, badgeFont.MeasureText(badgeText) + 22f);
            var br = new SKRect(cx - bw * 0.5f, cy + 36f, cx + bw * 0.5f, cy + 58f);
            using var bBg = new SKPaint { Color = new SKColor(0, 0, 0, 102), IsAntialias = true };
            using var bBd = new SKPaint { Color = badgeColor.WithAlpha(105), Style = SKPaintStyle.Stroke, StrokeWidth = 1f, IsAntialias = true };
            c.DrawRoundRect(br, 11f, 11f, bBg);
            c.DrawRoundRect(br, 11f, 11f, bBd);
            using var bFg = new SKPaint { Color = SKColors.White, IsAntialias = true };
            c.DrawText(badgeText, cx, cy + 51f, SKTextAlign.Center, badgeFont, bFg);
        }

        private static SKPath BuildLungsPath(float x, float y, float w, float h)
        {
            var p = new SKPath();
            p.MoveTo(x + w * 0.48f, y + h * 0.05f);
            p.LineTo(x + w * 0.52f, y + h * 0.05f);
            p.LineTo(x + w * 0.52f, y + h * 0.28f);
            p.LineTo(x + w * 0.48f, y + h * 0.28f);
            p.Close();

            // Left lobe
            p.MoveTo(x + w * 0.46f, y + h * 0.29f);
            p.CubicTo(x + w * 0.30f, y + h * 0.26f, x + w * 0.12f, y + h * 0.38f, x + w * 0.12f, y + h * 0.52f);
            p.CubicTo(x + w * 0.12f, y + h * 0.72f, x + w * 0.22f, y + h * 0.88f, x + w * 0.38f, y + h * 0.90f);
            p.CubicTo(x + w * 0.42f, y + h * 0.80f, x + w * 0.44f, y + h * 0.52f, x + w * 0.46f, y + h * 0.38f);
            p.Close();

            // Right lobe
            p.MoveTo(x + w * 0.54f, y + h * 0.29f);
            p.CubicTo(x + w * 0.70f, y + h * 0.26f, x + w * 0.88f, y + h * 0.38f, x + w * 0.88f, y + h * 0.52f);
            p.CubicTo(x + w * 0.88f, y + h * 0.72f, x + w * 0.78f, y + h * 0.88f, x + w * 0.62f, y + h * 0.90f);
            p.CubicTo(x + w * 0.58f, y + h * 0.80f, x + w * 0.56f, y + h * 0.52f, x + w * 0.54f, y + h * 0.38f);
            p.Close();
            return p;
        }

        private static SKPath BuildBronchiPath(float x, float y, float w, float h)
        {
            var p = new SKPath();
            p.MoveTo(x + w * 0.50f, y + h * 0.10f);
            p.LineTo(x + w * 0.50f, y + h * 0.28f);

            p.MoveTo(x + w * 0.50f, y + h * 0.28f);
            p.QuadTo(x + w * 0.42f, y + h * 0.34f, x + w * 0.33f, y + h * 0.46f);
            p.QuadTo(x + w * 0.30f, y + h * 0.56f, x + w * 0.27f, y + h * 0.66f);

            p.MoveTo(x + w * 0.33f, y + h * 0.46f);
            p.QuadTo(x + w * 0.37f, y + h * 0.53f, x + w * 0.38f, y + h * 0.62f);

            p.MoveTo(x + w * 0.50f, y + h * 0.28f);
            p.QuadTo(x + w * 0.58f, y + h * 0.34f, x + w * 0.67f, y + h * 0.46f);
            p.QuadTo(x + w * 0.70f, y + h * 0.56f, x + w * 0.73f, y + h * 0.66f);

            p.MoveTo(x + w * 0.67f, y + h * 0.46f);
            p.QuadTo(x + w * 0.63f, y + h * 0.53f, x + w * 0.62f, y + h * 0.62f);
            return p;
        }
    }
}
