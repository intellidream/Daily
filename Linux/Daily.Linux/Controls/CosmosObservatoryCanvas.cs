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
using Daily.Models;
using Daily_WinUI.Services.Cosmos;
using SkiaSharp;

namespace Daily.Linux.Controls;

public sealed record SelectedSkyObject(string Title, string Category, string Subtitle, string Details, double? Azimuth = null, double? Altitude = null);

/// <summary>
/// Full real-sky Skia GPU planetarium powered by AstronomyService.Shared and CosmosCatalogRepository.Shared
/// (15,544+ stars from stars_mag70.bin, 88 IAU constellations, 219 Messier/Caldwell DSOs, Milky Way contours,
/// Sun/Moon/planets). Zero idle CPU when hidden.
/// </summary>
public sealed class CosmosObservatoryCanvas : Control
{
    private readonly IAstronomyService _astro = AstronomyService.Shared;
    private readonly CosmosCatalogRepository _catalog = CosmosCatalogRepository.Shared;
    private readonly DispatcherTimer _timer;
    private readonly Stopwatch _clock = new();
    private long _lastTickTicks;
    private long _lastReportTicks;
    private int _framesSinceReport;
    private double _smoothedMs = 16.6;

    private bool _isDragging;
    private Point _dragStart;
    private Point _lastPointer;
    private double _dragDistance;

    public double ObserverLatitude { get; set; } = 44.4323;
    public double ObserverLongitude { get; set; } = 26.1063;
    public double CameraAzimuthDeg { get; set; } = 180.0; // Facing South
    public double CameraAltitudeDeg { get; set; } = 36.0;
    public double FovDegrees { get; set; } = 85.0;
    public bool IsZenithMode { get; set; }
    public bool ShowConstellations { get; set; } = true;
    public bool ShowDsos { get; set; } = true;
    public bool ShowLabels { get; set; } = true;
    public bool ShowGrid { get; set; } = true;
    public bool ShowMilkyWay { get; set; } = true;
    public bool ShowAtmosphere { get; set; } = true;
    public bool NightVisionMode { get; set; }
    public string? SelectedTitle { get; set; }
    public DateTime SimulationTimeUtc { get; set; } = DateTime.UtcNow;
    public bool IsLiveTime { get; set; } = true;
    public bool IsPlaying { get; set; }
    public double TimeSpeedSecondsPerSecond { get; set; } = 60.0;
    public AppUiSkin Skin { get; set; } = AppUiSkin.LiquidGlass;

    public event Action<CosmosFrameMetrics>? FrameMetricsUpdated;
    public event Action<SelectedSkyObject?>? ObjectSelected;
    public event Action<DateTime>? SimulationTimeChanged;
    public event Action? CameraChanged;

    public void FocusOn(double azDeg, double altDeg, double? fovDeg = null)
    {
        IsZenithMode = false;
        CameraAzimuthDeg = ((azDeg % 360.0) + 360.0) % 360.0;
        CameraAltitudeDeg = Math.Clamp(altDeg, -20.0, 89.0);
        if (fovDeg.HasValue) FovDegrees = Math.Clamp(fovDeg.Value, 0.5, 125.0);
        CameraChanged?.Invoke();
        InvalidateVisual();
    }

    public void StopTimer() => _timer.Stop();

    private List<(Point ScreenPos, SelectedSkyObject Info)> _hitTargets = [];

    public CosmosObservatoryCanvas()
    {
        ClipToBounds = true;
        _timer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(33) // Smooth 30-60fps when visible & live/playing
        };
        _timer.Tick += OnTick;

        PointerPressed += OnPointerPressed;
        PointerMoved += OnPointerMoved;
        PointerReleased += OnPointerReleased;
        PointerWheelChanged += OnPointerWheelChanged;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _clock.Restart();
        _lastTickTicks = _clock.ElapsedTicks;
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

    public void RefreshFrame()
    {
        InvalidateVisual();
    }

    public void UpdateTimerState()
    {
        if (IsVisible && VisualRoot != null && (IsPlaying || IsLiveTime))
        {
            _lastTickTicks = _clock.ElapsedTicks;
            _timer.Interval = IsPlaying ? TimeSpan.FromMilliseconds(16) : TimeSpan.FromMilliseconds(1000);
            if (!_timer.IsEnabled) _timer.Start();
        }
        else
        {
            _timer.Stop();
        }
    }

    private void OnTick(object? sender, EventArgs e)
    {
        var now = _clock.ElapsedTicks;
        var dt = (now - _lastTickTicks) / (double)Stopwatch.Frequency;
        _lastTickTicks = now;

        if (IsPlaying)
        {
            IsLiveTime = false;
            SimulationTimeUtc = SimulationTimeUtc.AddSeconds(dt * TimeSpeedSecondsPerSecond);
            SimulationTimeChanged?.Invoke(SimulationTimeUtc);
        }
        else if (IsLiveTime)
        {
            SimulationTimeUtc = DateTime.UtcNow;
            SimulationTimeChanged?.Invoke(SimulationTimeUtc);
        }

        _smoothedMs = _smoothedMs * 0.85 + Math.Max(1.0, dt * 1000.0) * 0.15;
        _framesSinceReport++;
        if ((now - _lastReportTicks) / (double)Stopwatch.Frequency >= 0.75)
        {
            var starCount = _catalog.PackedStars.Count;
            var fps = IsPlaying ? Math.Clamp(1000.0 / _smoothedMs, 0.1, 144.0) : 1.0;
            FrameMetricsUpdated?.Invoke(new CosmosFrameMetrics(fps, _smoothedMs, starCount));
            _framesSinceReport = 0;
            _lastReportTicks = now;
        }

        InvalidateVisual();
    }

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        _isDragging = true;
        _dragStart = e.GetPosition(this);
        _lastPointer = _dragStart;
        _dragDistance = 0;
        e.Pointer.Capture(this);
    }

    private void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_isDragging) return;
        var p = e.GetPosition(this);
        var dx = p.X - _lastPointer.X;
        var dy = p.Y - _lastPointer.Y;
        _dragDistance += Math.Abs(dx) + Math.Abs(dy);
        _lastPointer = p;

        if (IsZenithMode)
        {
            CameraAzimuthDeg = (CameraAzimuthDeg - dx * 0.25 + 360.0) % 360.0;
        }
        else
        {
            var scale = Math.Max(0.05, FovDegrees / 260.0);
            CameraAzimuthDeg = (CameraAzimuthDeg - dx * scale + 360.0) % 360.0;
            CameraAltitudeDeg = Math.Clamp(CameraAltitudeDeg + dy * scale, -20.0, 89.0);
        }
        CameraChanged?.Invoke();
        InvalidateVisual();
    }

    private void OnPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        _isDragging = false;
        e.Pointer.Capture(null);

        if (_dragDistance < 6.0)
        {
            var pt = e.GetPosition(this);
            SelectedSkyObject? best = null;
            double bestDist = 24.0;
            foreach (var (sp, info) in _hitTargets)
            {
                var d = Math.Sqrt(Math.Pow(pt.X - sp.X, 2) + Math.Pow(pt.Y - sp.Y, 2));
                if (d < bestDist)
                {
                    bestDist = d;
                    best = info;
                }
            }
            ObjectSelected?.Invoke(best);
        }
    }

    private void OnPointerWheelChanged(object? sender, PointerWheelEventArgs e)
    {
        if (IsZenithMode) return;
        var step = Math.Max(0.25, FovDegrees * 0.12);
        FovDegrees = Math.Clamp(FovDegrees - e.Delta.Y * step, 0.5, 125.0);
        CameraChanged?.Invoke();
        InvalidateVisual();
        e.Handled = true;
    }

    public override void Render(DrawingContext context)
    {
        var w = Bounds.Width;
        var h = Bounds.Height;
        if (w < 8 || h < 8) return;

        var camAlt = IsZenithMode ? 89.9 : CameraAltitudeDeg;
        var fov = IsZenithMode ? 148.0 : FovDegrees;

        var proj = _astro.MakeProjectionMatrix(
            ObserverLatitude, ObserverLongitude, 0,
            SimulationTimeUtc,
            CameraAzimuthDeg, camAlt, 0.0,
            fov, w, h);

        var planets = _astro.GetAllVisibleBodies(SimulationTimeUtc, ObserverLatitude, ObserverLongitude);
        var hits = new List<(Point, SelectedSkyObject)>(planets.Count + 48);

        var sun = planets.FirstOrDefault(p => p.Body == CelestialBody.Sun);
        var sunAlt = sun?.Altitude ?? -20.0;

        var drawOp = new ObservatoryDrawOp(
            new Rect(0, 0, w, h),
            proj,
            _catalog,
            _astro,
            SimulationTimeUtc,
            ObserverLatitude,
            ObserverLongitude,
            planets,
            sunAlt,
            ShowConstellations,
            ShowDsos,
            ShowLabels,
            ShowGrid,
            ShowMilkyWay,
            ShowAtmosphere,
            NightVisionMode,
            SelectedTitle,
            IsZenithMode,
            Skin,
            hits);

        _hitTargets = hits;
        context.Custom(drawOp);
    }

    private sealed class ObservatoryDrawOp(
        Rect bounds,
        SkyProjectionMatrix proj,
        CosmosCatalogRepository catalog,
        IAstronomyService astro,
        DateTime simUtc,
        double obsLat,
        double obsLon,
        List<CelestialCoordinates> planets,
        double sunAlt,
        bool showConstellations,
        bool showDsos,
        bool showLabels,
        bool showGrid,
        bool showMilkyWay,
        bool showAtmosphere,
        bool nightVision,
        string? selectedTitle,
        bool isZenithMode,
        AppUiSkin skin,
        List<(Point, SelectedSkyObject)> hitTargets) : ICustomDrawOperation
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
            var canvas = lease.SkCanvas;

            var w = (float)bounds.Width;
            var h = (float)bounds.Height;
            canvas.Save();
            canvas.ClipRect(new SKRect(0, 0, w, h));

            // 1. Circadian Sky Gradient (Night / Astronomical / Nautical / Civil / Day)
            SKColor zenithColor, horizonColor;
            if (nightVision)
            {
                zenithColor = SKColor.Parse("#080000");
                horizonColor = SKColor.Parse("#240404");
            }
            else if (!showAtmosphere || sunAlt < -18)
            {
                zenithColor = skin.IsLcars() ? SKColor.Parse("#000000") : SKColor.Parse("#030712");
                horizonColor = skin.IsLcars() ? SKColor.Parse("#110A00") : SKColor.Parse("#0C1930");
            }
            else if (sunAlt < -6)
            {
                zenithColor = SKColor.Parse("#081228");
                horizonColor = SKColor.Parse("#1E325C");
            }
            else if (sunAlt < 2)
            {
                zenithColor = SKColor.Parse("#172554");
                horizonColor = SKColor.Parse("#7C3A21");
            }
            else
            {
                zenithColor = SKColor.Parse("#0C4A6E");
                horizonColor = SKColor.Parse("#38BDF8");
            }

            using (var bgPaint = new SKPaint
            {
                Shader = SKShader.CreateLinearGradient(
                    new SKPoint(0, 0), new SKPoint(0, h),
                    [zenithColor, horizonColor], SKShaderTileMode.Clamp)
            })
            {
                canvas.DrawRect(0, 0, w, h, bgPaint);
            }

            // 2. Milky Way isophote glow
            var effectiveDark = !showAtmosphere || sunAlt < 0;
            if (showMilkyWay && catalog.MilkyWayLayers.Count > 0 && effectiveDark)
            {
                using var mwPaint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 2.2f };
                foreach (var layer in catalog.MilkyWayLayers)
                {
                    var alpha = (byte)Math.Clamp(16 + layer.Level * 10, 12, 42);
                    mwPaint.Color = nightVision
                        ? new SKColor(180, 35, 30, alpha)
                        : new SKColor(156, 185, 255, alpha);
                    for (int r = 0; r < layer.RingsUx.Length; r++)
                    {
                        var ux = layer.RingsUx[r];
                        var uy = layer.RingsUy[r];
                        var uz = layer.RingsUz[r];
                        if (ux.Length < 3) continue;
                        using var path = new SKPath();
                        bool started = false;
                        for (int i = 0; i < ux.Length; i += 2)
                        {
                            var pt = proj.ProjectEQJUnitVector(ux[i], uy[i], uz[i], 140);
                            if (pt is null) { started = false; continue; }
                            if (!started) { path.MoveTo((float)pt.Value.X, (float)pt.Value.Y); started = true; }
                            else path.LineTo((float)pt.Value.X, (float)pt.Value.Y);
                        }
                        canvas.DrawPath(path, mwPaint);
                    }
                }
            }

            // 3. Alt-Az Grid & Horizon Circle
            if (showGrid)
            {
                using var gridPaint = new SKPaint
                {
                    Color = skin.IsLcars() ? new SKColor(255, 153, 0, 42) : new SKColor(148, 163, 184, 34),
                    IsAntialias = true,
                    StrokeWidth = 1f,
                    Style = SKPaintStyle.Stroke
                };

                for (int alt = 0; alt <= 75; alt += 15)
                {
                    if (alt == 0)
                    {
                        gridPaint.Color = nightVision ? new SKColor(255, 69, 58, 125)
                            : (skin.IsLcars() ? new SKColor(255, 153, 0, 130) : new SKColor(56, 189, 248, 105));
                        gridPaint.StrokeWidth = 1.6f;
                    }
                    else
                    {
                        gridPaint.Color = nightVision ? new SKColor(200, 45, 40, 36)
                            : (skin.IsLcars() ? new SKColor(255, 153, 0, 32) : new SKColor(148, 163, 184, 28));
                        gridPaint.StrokeWidth = 0.8f;
                    }
                    DrawAltCircle(canvas, proj, alt, gridPaint);
                }
                for (int az = 0; az < 360; az += 30)
                {
                    gridPaint.Color = nightVision ? new SKColor(200, 45, 40, 28) : new SKColor(148, 163, 184, 22);
                    gridPaint.StrokeWidth = 0.7f;
                    DrawAzLine(canvas, proj, az, gridPaint);
                }

                // Cardinal labels (N / E / S / W)
                using var cardFont = new SKFont(SKTypeface.Default, 13f) { Embolden = true };
                using var cardPaint = new SKPaint
                {
                    Color = nightVision ? SKColor.Parse("#FF453A")
                        : (skin.IsLcars() ? SKColor.Parse("#FF9900") : SKColor.Parse("#38BDF8")),
                    IsAntialias = true
                };
                (double Az, string Label)[] cardinals =
                [
                    (0, "N"), (45, "NE"), (90, "E"), (135, "SE"),
                    (180, "S"), (225, "SW"), (270, "W"), (315, "NW")
                ];
                foreach (var (az, label) in cardinals)
                {
                    var pt = proj.ProjectHorizontal(az, isZenithMode ? 2 : 0, 30);
                    if (pt is { IsVisible: true })
                        canvas.DrawText(label, (float)pt.Value.X, (float)pt.Value.Y - 4, SKTextAlign.Center, cardFont, cardPaint);
                }
            }

            // 4. 88 IAU Constellations
            var packed = catalog.PackedStars;
            if (showConstellations && packed.Count > 0 && catalog.Constellations.Count > 0)
            {
                using var linePaint = new SKPaint
                {
                    Color = nightVision ? new SKColor(210, 50, 45, 95)
                        : (skin.IsLcars() ? new SKColor(204, 153, 204, 105) : new SKColor(125, 211, 252, 85)),
                    IsAntialias = true,
                    StrokeWidth = 1.05f
                };
                using var cFont = new SKFont(SKTypeface.Default, 10.5f);
                using var cTextPaint = new SKPaint
                {
                    Color = nightVision ? new SKColor(255, 90, 80, 165)
                        : (skin.IsLcars() ? new SKColor(255, 204, 102, 165) : new SKColor(148, 197, 253, 140)),
                    IsAntialias = true
                };

                foreach (var c in catalog.Constellations)
                {
                    foreach (var seg in c.Segments)
                    {
                        if (seg.Count < 2) continue;
                        if (!packed.IndexByHip.TryGetValue(seg[0], out var i0) || !packed.IndexByHip.TryGetValue(seg[1], out var i1))
                            continue;
                        var p0 = proj.ProjectEQJUnitVector(packed.Ux[i0], packed.Uy[i0], packed.Uz[i0], 140);
                        var p1 = proj.ProjectEQJUnitVector(packed.Ux[i1], packed.Uy[i1], packed.Uz[i1], 140);
                        if (p0 is null || p1 is null || (!p0.Value.IsVisible && !p1.Value.IsVisible)) continue;
                        canvas.DrawLine((float)p0.Value.X, (float)p0.Value.Y, (float)p1.Value.X, (float)p1.Value.Y, linePaint);
                    }

                    if (showLabels && c.Rank <= 2)
                    {
                        var raRad = c.CenterRaHours * 15.0 * Math.PI / 180.0;
                        var decRad = c.CenterDecDeg * Math.PI / 180.0;
                        var cp = proj.ProjectEQJUnitVector(
                            Math.Cos(decRad) * Math.Cos(raRad),
                            Math.Cos(decRad) * Math.Sin(raRad),
                            Math.Sin(decRad), 20);
                        if (cp is { IsVisible: true })
                            canvas.DrawText(c.NameEn.ToUpperInvariant(), (float)cp.Value.X, (float)cp.Value.Y, SKTextAlign.Center, cFont, cTextPaint);
                    }
                }
            }

            // 5. Real Stars (stars_mag70.bin — 15,544 stars with Ballesteros B-V colors)
            using var starPaint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill };
            using var starFont = new SKFont(SKTypeface.Default, 10.5f);
            using var starLabelPaint = new SKPaint
            {
                Color = nightVision ? new SKColor(255, 110, 95, 215) : new SKColor(226, 232, 240, 215),
                IsAntialias = true
            };

            var dayDim = (!showAtmosphere || nightVision) ? 1.0f : (sunAlt > 2 ? 0.16f : (sunAlt > -6 ? 0.55f : 1.0f));
            var magLimit = proj.FovDegrees < 35 ? 7.2f : (proj.FovDegrees < 75 ? 6.2f : 5.4f);

            for (int i = 0; i < packed.Count; i++)
            {
                var mag = packed.VMag[i];
                if (mag > magLimit) continue;
                var pt = proj.ProjectEQJUnitVector(packed.Ux[i], packed.Uy[i], packed.Uz[i], 8);
                if (pt is not { IsVisible: true }) continue;

                var argb = packed.PackedArgbColors[i];
                var r = nightVision ? (byte)255 : (byte)((argb >> 16) & 0xFF);
                var g = nightVision ? (byte)75 : (byte)((argb >> 8) & 0xFF);
                var b = nightVision ? (byte)60 : (byte)(argb & 0xFF);

                var radius = Math.Clamp((float)(3.6 - mag * 0.45), 0.7f, 4.4f);
                var alpha = (byte)Math.Clamp((1.15 - mag / (magLimit + 1.5)) * 255.0 * dayDim, 30, 255);

                starPaint.Color = new SKColor(r, g, b, alpha);
                canvas.DrawCircle((float)pt.Value.X, (float)pt.Value.Y, radius, starPaint);

                if (mag <= 1.8 && dayDim > 0.35f)
                {
                    starPaint.Color = new SKColor(r, g, b, (byte)(alpha * 0.25f));
                    canvas.DrawCircle((float)pt.Value.X, (float)pt.Value.Y, radius * 2.4f, starPaint);
                }

                if (mag <= 2.5 && catalog.StarDesignationsByHip.TryGetValue(packed.HipIds[i], out var desig) && !string.IsNullOrWhiteSpace(desig.Name))
                {
                    if (showLabels && mag <= 1.9)
                        canvas.DrawText(desig.Name, (float)pt.Value.X + radius + 3, (float)pt.Value.Y + 3, SKTextAlign.Left, starFont, starLabelPaint);

                    var (sAz, sAlt) = astro.EquatorialToHorizontal(packed.RaHours[i], packed.DecDegrees[i], simUtc, obsLat, obsLon);
                    hitTargets.Add((new Point(pt.Value.X, pt.Value.Y), new SelectedSkyObject(
                        desig.Name,
                        "Star",
                        $"{desig.PrimaryLabel} · mag {mag:0.00}",
                        $"HIP {packed.HipIds[i]} · B-V {packed.Bv[i]:+0.00;-0.00;0.00} · RA {packed.RaHours[i]:0.00}h Dec {packed.DecDegrees[i]:+0.0;-0.0}°",
                        sAz,
                        sAlt)));
                }
            }

            // 6. Messier & Caldwell Deep-Sky Objects
            if (showDsos && catalog.DeepSkyObjects.Count > 0 && effectiveDark)
            {
                using var dsoPaint = new SKPaint
                {
                    Color = nightVision ? new SKColor(255, 80, 60, 185) : new SKColor(192, 132, 252, 185),
                    IsAntialias = true,
                    Style = SKPaintStyle.Stroke,
                    StrokeWidth = 1.2f
                };
                using var dsoFont = new SKFont(SKTypeface.Default, 10f);
                using var dsoLabelPaint = new SKPaint { Color = nightVision ? new SKColor(255, 110, 90, 200) : new SKColor(216, 180, 254, 195), IsAntialias = true };
                foreach (var d in catalog.DeepSkyObjects)
                {
                    if (d.VisualMag > 9.0 && proj.FovDegrees > 65) continue;
                    var (ux, uy, uz) = d.UnitVectorJ2000;
                    var pt = proj.ProjectEQJUnitVector(ux, uy, uz, 16);
                    if (pt is not { IsVisible: true }) continue;

                    var rad = Math.Clamp((float)(d.MajorAxisArcmin * 0.16), 3.0f, 10.0f);
                    canvas.DrawOval((float)pt.Value.X, (float)pt.Value.Y, rad, rad * 0.7f, dsoPaint);
                    if (showLabels && d.VisualMag <= 6.5)
                        canvas.DrawText(d.Id, (float)pt.Value.X + rad + 3, (float)pt.Value.Y + 3, SKTextAlign.Left, dsoFont, dsoLabelPaint);

                    var (dAz, dAlt) = astro.EquatorialToHorizontal(d.RaHours, d.DecDegrees, simUtc, obsLat, obsLon);
                    hitTargets.Add((new Point(pt.Value.X, pt.Value.Y), new SelectedSkyObject(
                        string.IsNullOrWhiteSpace(d.Name) ? d.Id : $"{d.Id} · {d.Name}",
                        "Deep-Sky Object",
                        $"{d.Type} in {d.Constellation} · mag {d.VisualMag:0.0}",
                        $"Optics: {d.RecommendedOptics}\n{d.Description}",
                        dAz,
                        dAlt)));
                }
            }

            // 7. Sun, Moon & Solar System Planets
            using var bodyFont = new SKFont(SKTypeface.Default, 11.5f) { Embolden = true };
            using var bodyLabelPaint = new SKPaint { Color = nightVision ? SKColor.Parse("#FF6B5B") : SKColors.White, IsAntialias = true };
            foreach (var p in planets)
            {
                var pt = proj.ProjectHorizontal(p.Azimuth, p.Altitude, 20);
                if (pt is not { IsVisible: true }) continue;

                var (col, rad) = p.Body switch
                {
                    CelestialBody.Sun => (nightVision ? SKColor.Parse("#FF453A") : SKColor.Parse("#FDE047"), 11.5f),
                    CelestialBody.Moon => (nightVision ? SKColor.Parse("#CC2B2B") : SKColor.Parse("#E2E8F0"), 9.5f),
                    CelestialBody.Venus => (nightVision ? SKColor.Parse("#FF6B5B") : SKColor.Parse("#FEF08A"), 5.2f),
                    CelestialBody.Mars => (SKColor.Parse("#F87171"), 4.6f),
                    CelestialBody.Jupiter => (nightVision ? SKColor.Parse("#FF5245") : SKColor.Parse("#FDBA74"), 5.8f),
                    CelestialBody.Saturn => (nightVision ? SKColor.Parse("#E03E36") : SKColor.Parse("#FDE68A"), 5.0f),
                    _ => (nightVision ? SKColor.Parse("#CC3A33") : SKColor.Parse("#93C5FD"), 3.6f)
                };

                starPaint.Color = col.WithAlpha(65);
                canvas.DrawCircle((float)pt.Value.X, (float)pt.Value.Y, rad * 2.1f, starPaint);
                starPaint.Color = col;
                canvas.DrawCircle((float)pt.Value.X, (float)pt.Value.Y, rad, starPaint);

                if (p.Body == CelestialBody.Saturn)
                {
                    using var ring = new SKPaint { Color = col.WithAlpha(180), Style = SKPaintStyle.Stroke, StrokeWidth = 1.4f, IsAntialias = true };
                    canvas.DrawOval((float)pt.Value.X, (float)pt.Value.Y, rad * 1.9f, rad * 0.65f, ring);
                }

                var label = $"{p.Body.Symbol()} {p.Body.DisplayName()}";
                if (showLabels)
                    canvas.DrawText(label, (float)pt.Value.X + rad + 5, (float)pt.Value.Y + 4, SKTextAlign.Left, bodyFont, bodyLabelPaint);

                var magStr = p.Magnitude.HasValue ? $"mag {p.Magnitude.Value:0.0}" : "";
                hitTargets.Add((new Point(pt.Value.X, pt.Value.Y), new SelectedSkyObject(
                    $"{p.Body.Symbol()} {p.Body.DisplayName()}",
                    p.Body is CelestialBody.Sun or CelestialBody.Moon ? "Primary Body" : "Planet",
                    $"Alt {p.Altitude:0.0}° · Az {p.Azimuth:0.0}° {magStr}",
                    $"RA {p.RightAscension:0.00}h · Dec {p.Declination:+0.0;-0.0}° · Dist {p.DistanceAu:0.000} AU" +
                    (p.IlluminatedFraction.HasValue ? $"\nIllumination: {p.IlluminatedFraction.Value * 100:0}%" : ""),
                    p.Azimuth,
                    p.Altitude)));
            }

            // 8. Selected target reticle
            if (!string.IsNullOrWhiteSpace(selectedTitle))
            {
                var match = hitTargets.FirstOrDefault(t => string.Equals(t.Item2.Title, selectedTitle, StringComparison.OrdinalIgnoreCase));
                if (match.Item2 != null)
                {
                    var rx = (float)match.Item1.X;
                    var ry = (float)match.Item1.Y;
                    var retCol = nightVision ? SKColor.Parse("#FF3B30") : SKColor.Parse("#00E5FF");
                    using var retPaint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1.6f, Color = retCol };
                    canvas.DrawCircle(rx, ry, 18f, retPaint);
                    canvas.DrawLine(rx - 26f, ry, rx - 14f, ry, retPaint);
                    canvas.DrawLine(rx + 14f, ry, rx + 26f, ry, retPaint);
                    canvas.DrawLine(rx, ry - 26f, rx, ry - 14f, retPaint);
                    canvas.DrawLine(rx, ry + 14f, rx, ry + 26f, retPaint);
                }
            }

            // 9. Fallback notice if catalog assets failed to load
            if (packed.Count == 0)
            {
                using var warnFont = new SKFont(SKTypeface.Default, 13f);
                using var warnPaint = new SKPaint { Color = SKColor.Parse("#FBBF24"), IsAntialias = true };
                canvas.DrawText("Loading Cosmos catalog (stars_mag70.bin)...", w / 2f, h / 2f, SKTextAlign.Center, warnFont, warnPaint);
            }

            canvas.Restore();
        }

        private static void DrawAltCircle(SKCanvas canvas, SkyProjectionMatrix proj, double altDeg, SKPaint paint)
        {
            using var path = new SKPath();
            bool started = false;
            for (int az = 0; az <= 360; az += 6)
            {
                var pt = proj.ProjectHorizontal(az, altDeg, 200);
                if (pt is null) { started = false; continue; }
                if (!started) { path.MoveTo((float)pt.Value.X, (float)pt.Value.Y); started = true; }
                else path.LineTo((float)pt.Value.X, (float)pt.Value.Y);
            }
            canvas.DrawPath(path, paint);
        }

        private static void DrawAzLine(SKCanvas canvas, SkyProjectionMatrix proj, double azDeg, SKPaint paint)
        {
            using var path = new SKPath();
            bool started = false;
            for (int alt = 0; alt <= 90; alt += 6)
            {
                var pt = proj.ProjectHorizontal(azDeg, alt, 200);
                if (pt is null) { started = false; continue; }
                if (!started) { path.MoveTo((float)pt.Value.X, (float)pt.Value.Y); started = true; }
                else path.LineTo((float)pt.Value.X, (float)pt.Value.Y);
            }
            canvas.DrawPath(path, paint);
        }
    }
}
