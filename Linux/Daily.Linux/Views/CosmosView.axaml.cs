using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Daily.Linux.Controls;
using Daily.Linux.Services;
using Daily.Models;
using Daily.Services;
using Daily_WinUI.Services.Cosmos;
using Microsoft.Extensions.DependencyInjection;

namespace Daily.Linux.Views;

/// <summary>
/// Full macOS-parity Cosmos Observatory matching CosmosDetailView.swift:
/// responsive split Sky Dome + Observatory Deck, live heading readout, zoom presets,
/// red Night-Vision mode, Target Inspector reticle, Moon &amp; Jupiter inspectors,
/// clickable Solar System targeting, catalog search, and continuous Time Machine.
/// </summary>
public partial class CosmosView : UserControl
{
    private static readonly double[] SpeedSteps = [1.0, 15.0, 60.0, 600.0];

    private readonly IAstronomyService _astro = AstronomyService.Shared;
    private readonly CosmosCatalogRepository _catalog = CosmosCatalogRepository.Shared;
    private readonly LinuxCosmosTelemetryService _cosmosTelemetry;
    private AppUiSkin _skin = AppUiSkin.LiquidGlass;
    private bool _loaded;
    private bool _deckVisible = true;
    private int _speedIndex = 2; // 60× default
    private SelectedSkyObject? _selectedObject;
    private (double Az, double Alt)? _selectedCoords;
    private (double Az, double Alt)? _issCoords;
    private int? _liveCloudCoverPct;
    private long _lastDeckTickMs;

    public double LastFps { get; private set; }
    public double LastFrameMs { get; private set; }

    public event Action? NavigateBackRequested;
    public event Action? NavigateToWeatherRequested;

    public CosmosView()
    {
        InitializeComponent();
        _cosmosTelemetry = App.Services.GetRequiredService<LinuxCosmosTelemetryService>();
        MountIcons();
        ApplySkin(_skin);

        SkyCanvas.FrameMetricsUpdated += m =>
        {
            LastFps = m.Fps;
            LastFrameMs = m.FrameMs;
            Dispatcher.UIThread.Post(() =>
            {
                MetricsText.Text = $"{m.Fps:0.0} FPS • {m.StarCount:N0} stars";
            });
        };

        SkyCanvas.CameraChanged += () => Dispatcher.UIThread.Post(UpdateHeadingReadout);

        SkyCanvas.ObjectSelected += sel => Dispatcher.UIThread.Post(() =>
        {
            _selectedObject = sel;
            _selectedCoords = (sel != null && sel.Azimuth.HasValue && sel.Altitude.HasValue)
                ? (sel.Azimuth.Value, sel.Altitude.Value)
                : null;
            SkyCanvas.SelectedTitle = sel?.Title;
            if (sel == null)
            {
                TargetInspectorCard.IsVisible = false;
                SkyCanvas.RefreshFrame();
                return;
            }
            InspectorCategoryText.Text = sel.Category.ToUpperInvariant();
            InspectorTitleText.Text = sel.Title;
            InspectorSubText.Text = sel.Subtitle;
            InspectorDetailsText.Text = sel.Details;
            InspectorBookmarkBtn.Content = "★ Log #sky";
            TargetInspectorCard.IsVisible = true;
            SkyCanvas.RefreshFrame();
        });

        SkyCanvas.SimulationTimeChanged += dt => Dispatcher.UIThread.Post(() =>
        {
            UpdateTimeLabel(dt);
            UpdateHeadingReadout();
            var nowMs = Environment.TickCount64;
            if (SkyCanvas.IsPlaying && nowMs - _lastDeckTickMs >= 800)
            {
                _lastDeckTickMs = nowMs;
                UpdateDeck();
            }
        });
    }

    private void MountIcons()
    {
        var white = Brushes.White;
        var cyan = new SolidColorBrush(Color.Parse("#00E5FF"));
        BackBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.ChevronLeft, 14, white, 2.2);
        WeatherBtnIconHost.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Weather, 13, cyan, 1.9);
        NightVisionBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Eye, 14, new SolidColorBrush(Color.Parse("#FF453A")), 1.9);
        LayersBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Layers, 14, white, 1.9);
        SplitToggleBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Maximize, 13, cyan, 1.9);
        SearchBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Search, 14, white, 2.0);
        InspectorCloseBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Close, 11, white, 2.0);
        SearchCloseBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Close, 13, white, 2.0);
    }

    public void PauseWhenHidden() => SkyCanvas.StopTimer();

    public async Task EnsureLoadedAsync()
    {
        var settings = LinuxSettingsService.Load();
        if (settings.LastLatitude.HasValue && settings.LastLongitude.HasValue)
        {
            SkyCanvas.ObserverLatitude = settings.LastLatitude.Value;
            SkyCanvas.ObserverLongitude = settings.LastLongitude.Value;
        }

        if (!_loaded)
        {
            _loaded = true;
            await _catalog.EnsureLoadedAsync();
            CatalogStatsText.Text =
                $"{_catalog.PackedStars.Count:N0} stars (HIP ≤ 7.0) • {_catalog.Constellations.Count} constellations • {_catalog.DeepSkyObjects.Count} DSOs";
        }

        UpdateHeadingReadout();
        UpdateDeck();
        _ = RefreshLiveTelemetryAsync();
        SkyCanvas.UpdateTimerState();
        SkyCanvas.RefreshFrame();
    }

    private async Task RefreshLiveTelemetryAsync()
    {
        var lat = SkyCanvas.ObserverLatitude;
        var lon = SkyCanvas.ObserverLongitude;
        var utc = SkyCanvas.SimulationTimeUtc;

        await Task.WhenAll(
            LoadSeeingAsync(lat, lon),
            LoadSpaceWeatherAsync(lat),
            LoadIssAsync(lat, lon, utc),
            LoadApodAsync());
    }

    private async Task LoadSeeingAsync(double lat, double lon)
    {
        try
        {
            var seeing = await _cosmosTelemetry.GetSeeingAsync(lat, lon).ConfigureAwait(false);
            Dispatcher.UIThread.Post(() =>
            {
                if (seeing != null)
                {
                    _liveCloudCoverPct = seeing.CloudCoverPct;
                    SeeingSummaryText.Text = $"Seeing: {seeing.SeeingLabel} · Clouds {seeing.CloudCoverPct}% · Vis {seeing.VisibilityKm:0.0} km · Wind {seeing.WindKmh:0} km/h";
                    UpdateDeck();
                }
                else SeeingSummaryText.Text = "Open-Meteo seeing offline.";
            });
        }
        catch
        {
            Dispatcher.UIThread.Post(() => SeeingSummaryText.Text = "Open-Meteo seeing offline.");
        }
    }

    private async Task LoadSpaceWeatherAsync(double lat)
    {
        try
        {
            var sw = await _cosmosTelemetry.GetSpaceWeatherAsync(lat).ConfigureAwait(false);
            if (sw == null) return;
            Dispatcher.UIThread.Post(() =>
            {
                KpBadgeText.Text = $"Kp {sw.KpIndex:0.0} · {sw.StormScale.Split(' ')[0]}";
                KpBadgeText.Foreground = new SolidColorBrush(Color.Parse(sw.KpIndex >= 5 ? "#FF453A" : (sw.KpIndex >= 4 ? "#FBBF24" : "#34D399")));
                AuroraOutlookText.Text = $"{sw.StormScale}: {sw.AuroraOutlook}";
            });
        }
        catch { }
    }

    private async Task LoadIssAsync(double lat, double lon, DateTime utc)
    {
        try
        {
            var iss = await _cosmosTelemetry.GetIssTelemetryAsync(lat, lon, utc).ConfigureAwait(false);
            Dispatcher.UIThread.Post(() =>
            {
                IssPassesPanel.Children.Clear();
                if (iss?.CurrentPosition is { } ip)
                {
                    _issCoords = (ip.AzimuthDegrees, ip.AltitudeDegrees);
                    var status = ip.AltitudeDegrees >= 0 ? "ABOVE HORIZON" : "Below horizon";
                    IssLiveText.Text = $"{status} · Alt {ip.AltitudeDegrees:+0.0;-0.0}° Az {ip.AzimuthDegrees:0.0}°\nSub-sat {ip.SubSatelliteLatitude:0.0}°, {ip.SubSatelliteLongitude:0.0}° · {ip.OrbitalAltitudeKm:0} km";
                    FocusIssBtn.IsVisible = ip.AltitudeDegrees >= 0;
                    foreach (var pass in iss.UpcomingPasses)
                    {
                        IssPassesPanel.Children.Add(new TextBlock
                        {
                            Text = $"{pass.StartTimeUtc.ToLocalTime():MMM d HH:mm} · max {pass.MaxAltitudeDegrees:0}° ({pass.StartCompass}→{pass.EndCompass}){(pass.IsSunlit ? " ☀" : "")}",
                            FontSize = 10,
                            FontFamily = new FontFamily("monospace"),
                            Foreground = new SolidColorBrush(Color.Parse("#CBD5E1"))
                        });
                    }
                }
                else
                {
                    _issCoords = null;
                    FocusIssBtn.IsVisible = false;
                    IssLiveText.Text = "CelesTrak OMM unavailable offline.";
                }
            });
        }
        catch
        {
            Dispatcher.UIThread.Post(() =>
            {
                _issCoords = null;
                FocusIssBtn.IsVisible = false;
                IssLiveText.Text = "CelesTrak OMM unavailable offline.";
            });
        }
    }

    private async Task LoadApodAsync()
    {
        try
        {
            var apod = await _cosmosTelemetry.GetApodAsync().ConfigureAwait(false);
            if (apod == null) return;
            Dispatcher.UIThread.Post(() =>
            {
                ApodTitleText.Text = apod.Title;
                ApodDateText.Text = apod.Date;
                ApodDescText.Text = apod.Explanation;
            });
            if (string.Equals(apod.MediaType, "image", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(apod.Url))
            {
                var bmp = await _cosmosTelemetry.TryLoadBitmapAsync(apod.Url).ConfigureAwait(false);
                if (bmp != null)
                    Dispatcher.UIThread.Post(() =>
                    {
                        ApodImageHost.Child = new Image { Source = bmp, Stretch = Stretch.UniformToFill };
                        ApodImageHost.IsVisible = true;
                    });
            }
        }
        catch { }
    }

    public void ApplySkin(AppUiSkin skin)
    {
        _skin = skin;
        SkyCanvas.Skin = skin;
        var cards = new[] { DeckScoreCard, DeckMoonCard, DeckJupiterCard, DeckPlanetsCard, DeckSpaceWxCard, DeckIssCard, DeckApodCard, DeckCircadianCard };
        foreach (var c in cards)
            LiquidGlassCardStyle.ApplyTo(c, skin, 16, keepPadding: true);

        ApplyDeckChromeTheme();
        SkyCanvas.RefreshFrame();
    }

    private void ApplyDeckChromeTheme()
    {
        if (SkyCanvas.NightVisionMode)
        {
            SideDeckBorder.Background = new SolidColorBrush(Color.Parse("#F5140202"));
            SideDeckBorder.BorderBrush = new SolidColorBrush(Color.Parse("#66FF3B30"));
            DeckHeaderText.Foreground = new SolidColorBrush(Color.Parse("#FF453A"));
        }
        else if (_skin.IsLcars())
        {
            var p = LcarsPalette.ForSkin(_skin);
            SideDeckBorder.Background = Brushes.Black;
            SideDeckBorder.BorderBrush = new SolidColorBrush(p.Primary);
            DeckHeaderText.Foreground = new SolidColorBrush(p.Primary);
        }
        else
        {
            SideDeckBorder.Background = new SolidColorBrush(Color.Parse("#F0060C18"));
            SideDeckBorder.BorderBrush = new SolidColorBrush(Color.Parse("#1FFFFFFF"));
            DeckHeaderText.Foreground = new SolidColorBrush(Color.Parse("#00E5FF"));
        }
    }

    private void UpdateHeadingReadout()
    {
        var locName = LinuxSettingsService.Load().LastLocationName ?? "Observatory";
        var az = ((int)Math.Round(SkyCanvas.CameraAzimuthDeg) % 360 + 360) % 360;
        string[] dirs = ["N", "NE", "E", "SE", "S", "SW", "W", "NW"];
        var card = dirs[(int)Math.Round(az / 45.0) % 8];
        var alt = (int)Math.Round(SkyCanvas.IsZenithMode ? 90 : SkyCanvas.CameraAltitudeDeg);
        var fov = SkyCanvas.IsZenithMode ? "ZENITH" : $"{SkyCanvas.FovDegrees:0}° FOV";
        HeadingReadoutText.Text = $"{locName} · {az:000}° {card} · Alt {alt:+#;-#;0}° · {fov}";
        UpdateTimeLabel(SkyCanvas.SimulationTimeUtc);
    }

    private void UpdateTimeLabel(DateTime utc)
    {
        var local = utc.ToLocalTime();
        if (SkyCanvas.IsLiveTime)
        {
            StatusDot.Fill = new SolidColorBrush(Color.Parse("#00E676"));
            EphemerisStatusText.Text = "LIVE EPHEMERIS";
            SimTimeText.Text = local.ToString("yyyy-MM-dd HH:mm:ss");
        }
        else
        {
            StatusDot.Fill = new SolidColorBrush(Color.Parse("#FFB300"));
            EphemerisStatusText.Text = SkyCanvas.IsPlaying
                ? $"SIMULATING ({SpeedSteps[_speedIndex]:0}×)"
                : "MANUAL EPOCH";
            SimTimeText.Text = local.ToString("yyyy-MM-dd HH:mm");
        }
    }

    private void UpdateDeck()
    {
        var utc = SkyCanvas.SimulationTimeUtc;
        var lat = SkyCanvas.ObserverLatitude;
        var lon = SkyCanvas.ObserverLongitude;

        var bortle = _catalog.GetBortleClass(lat, lon);
        var cond = _astro.EvaluateStargazingConditions(lat, lon, utc, cloudCoverTotal: _liveCloudCoverPct, bortleClass: bortle);
        SkyScoreNumberText.Text = $"{cond.Score}";
        SkyQualityText.Text = $"/ 100 · {cond.Quality}";
        BortleText.Text = $"Bortle {cond.LightPollutionBortle} · NELM {cond.LimitingMagnitude:0.0}";
        SkyDetailsText.Text = cond.Summary;

        var moon = _astro.GetMoonPhase(utc, lat, lon);
        MoonCanvas.Update(moon.IlluminatedFraction, moon.IsWaxing, SkyCanvas.NightVisionMode);
        MoonSummaryText.Text = $"{moon.Description} ({moon.IlluminationPercent}%)";
        MoonMetaText.Text = $"Age {moon.AgeDays:0.0}d · {(moon.TopocentricDistanceKm ?? moon.DistanceKm):N0} km";

        var sun = _astro.GetSunTimes(utc, lat, lon);
        SunTimesText.Text =
            $"↑ {(sun.SunriseUtc?.ToLocalTime().ToString("HH:mm") ?? "--:--")}   ↓ {(sun.SunsetUtc?.ToLocalTime().ToString("HH:mm") ?? "--:--")}   Dark {(sun.DuskAstronomicalUtc?.ToLocalTime().ToString("HH:mm") ?? "--:--")}";

        var jup = _astro.GetJupiterMoons(utc, lat, lon);
        JupiterCanvas.Update(jup, SkyCanvas.NightVisionMode);
        var satTilt = _astro.GetSaturnRingTiltDegrees(utc);
        SaturnTiltText.Text = $"Saturn rings {satTilt:+0.0;-0.0}°";

        var circadian = _astro.GetCircadianContext(utc, lat, lon);
        CircadianText.Text = circadian.Summary;

        // Clickable Solar System Rows
        PlanetsListPanel.Children.Clear();
        var bodies = _astro.GetAllVisibleBodies(utc, lat, lon);
        foreach (var b in bodies)
        {
            var body = b;
            var isUp = body.IsAboveHorizon;
            var rowGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8 };
            var left = new StackPanel { Spacing = 1 };
            left.Children.Add(new TextBlock
            {
                Text = $"{body.Body.Symbol()} {body.Body.DisplayName()}",
                FontSize = 12.5,
                FontWeight = FontWeight.SemiBold,
                Foreground = isUp ? Brushes.White : new SolidColorBrush(Color.Parse("#80FFFFFF"))
            });
            left.Children.Add(new TextBlock
            {
                Text = $"Alt {body.Altitude:+0.0;-0.0}° · Az {body.Azimuth:0.0}°" + (body.Magnitude.HasValue ? $" · mag {body.Magnitude:0.0}" : ""),
                FontSize = 10.5,
                FontFamily = new FontFamily("monospace"),
                Foreground = isUp ? new SolidColorBrush(Color.Parse("#9FB3C8")) : new SolidColorBrush(Color.Parse("#55FFFFFF"))
            });
            rowGrid.Children.Add(left);
            var scopeIcon = VectorIcons.CreateStrokeIcon(VectorIcons.Crosshair, 13, new SolidColorBrush(Color.Parse(isUp ? "#00E5FF" : "#55FFFFFF")), 1.8);
            Grid.SetColumn(scopeIcon, 1); rowGrid.Children.Add(scopeIcon);

            var btn = new Button
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Background = new SolidColorBrush(Color.Parse(isUp ? "#12FFFFFF" : "#06FFFFFF")),
                BorderBrush = new SolidColorBrush(Color.Parse("#14FFFFFF")),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(10, 7),
                Cursor = new Cursor(StandardCursorType.Hand),
                Content = rowGrid
            };
            btn.Click += (_, _) =>
            {
                var info = new SelectedSkyObject(
                    $"{body.Body.Symbol()} {body.Body.DisplayName()}",
                    body.Body is CelestialBody.Sun or CelestialBody.Moon ? "Primary Body" : "Planet",
                    $"Alt {body.Altitude:0.0}° · Az {body.Azimuth:0.0}°",
                    $"RA {body.RightAscension:0.00}h · Dec {body.Declination:+0.0;-0.0}° · Dist {body.DistanceAu:0.000} AU");
                SelectAndFocus(info, body.Azimuth, body.Altitude);
            };
            PlanetsListPanel.Children.Add(btn);
        }
    }

    private void SelectAndFocus(SelectedSkyObject info, double az, double alt, double? fov = null)
    {
        _selectedObject = info;
        _selectedCoords = (az, alt);
        SkyCanvas.SelectedTitle = info.Title;
        InspectorCategoryText.Text = info.Category.ToUpperInvariant();
        InspectorTitleText.Text = info.Title;
        InspectorSubText.Text = info.Subtitle;
        InspectorDetailsText.Text = info.Details;
        TargetInspectorCard.IsVisible = true;
        ZenithToggle.IsChecked = false;
        SkyCanvas.FocusOn(az, alt, fov);
    }

    private void StepTime(TimeSpan delta)
    {
        SkyCanvas.IsLiveTime = false;
        SkyCanvas.SimulationTimeUtc = SkyCanvas.SimulationTimeUtc.Add(delta);
        UpdateHeadingReadout();
        UpdateDeck();
        SkyCanvas.UpdateTimerState();
        SkyCanvas.RefreshFrame();
    }

    private void PopulateSearchResults(string query)
    {
        CatalogSearchResults.Children.Clear();
        var q = query.Trim().ToLowerInvariant();
        var utc = SkyCanvas.SimulationTimeUtc;
        var lat = SkyCanvas.ObserverLatitude;
        var lon = SkyCanvas.ObserverLongitude;

        void AddRow(string title, string sub, string cat, string details, double az, double alt)
        {
            var btn = new Button
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Background = new SolidColorBrush(Color.Parse("#0FFFFFFF")),
                BorderBrush = new SolidColorBrush(Color.Parse("#14FFFFFF")),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(12, 8),
                Cursor = new Cursor(StandardCursorType.Hand),
                Content = new StackPanel
                {
                    Spacing = 1,
                    Children =
                    {
                        new TextBlock { Text = title, FontSize = 13.5, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White },
                        new TextBlock { Text = $"{cat} · {sub}", FontSize = 11, Foreground = new SolidColorBrush(Color.Parse("#9FB3C8")) }
                    }
                }
            };
            btn.Click += (_, _) =>
            {
                SearchScrim.IsVisible = false;
                SelectAndFocus(new SelectedSkyObject(title, cat, sub, details), az, alt, 45);
            };
            CatalogSearchResults.Children.Add(btn);
        }

        int count = 0;
        // 1. Solar System
        foreach (var b in _astro.GetAllVisibleBodies(utc, lat, lon))
        {
            var name = b.Body.DisplayName();
            if (!string.IsNullOrEmpty(q) && !name.Contains(q, StringComparison.OrdinalIgnoreCase)) continue;
            AddRow($"{b.Body.Symbol()} {name}", $"Alt {b.Altitude:0.0}° · Az {b.Azimuth:0.0}°", "Planet",
                $"RA {b.RightAscension:0.00}h · Dec {b.Declination:+0.0;-0.0}° · Dist {b.DistanceAu:0.000} AU", b.Azimuth, b.Altitude);
            if (++count >= 35) return;
        }

        // 2. Named bright stars
        var packed = _catalog.PackedStars;
        foreach (var kv in _catalog.StarDesignationsByHip)
        {
            if (string.IsNullOrWhiteSpace(kv.Value.Name)) continue;
            if (!string.IsNullOrEmpty(q) && !kv.Value.Name.Contains(q, StringComparison.OrdinalIgnoreCase)) continue;
            if (!packed.IndexByHip.TryGetValue(kv.Key, out var idx)) continue;
            var (az, alt) = _astro.EquatorialToHorizontal(packed.RaHours[idx], packed.DecDegrees[idx], utc, lat, lon);
            AddRow(kv.Value.Name, $"{kv.Value.PrimaryLabel} · mag {packed.VMag[idx]:0.0}", "Star",
                $"HIP {kv.Key} · Alt {alt:0.0}° · Az {az:0.0}°", az, alt);
            if (++count >= 35) return;
        }

        // 3. Messier & Caldwell DSOs
        foreach (var d in _catalog.DeepSkyObjects)
        {
            var label = string.IsNullOrWhiteSpace(d.Name) ? d.Id : $"{d.Id} · {d.Name}";
            if (!string.IsNullOrEmpty(q) && !label.Contains(q, StringComparison.OrdinalIgnoreCase) && !d.Constellation.Contains(q, StringComparison.OrdinalIgnoreCase)) continue;
            var (az, alt) = _astro.EquatorialToHorizontal(d.RaHours, d.DecDegrees, utc, lat, lon);
            AddRow(label, $"{d.Type} in {d.Constellation} · mag {d.VisualMag:0.0}", "DSO",
                $"Optics: {d.RecommendedOptics}\n{d.Description}", az, alt);
            if (++count >= 35) return;
        }
    }

    // ── Event Handlers ─────────────────────────────────────────────────────

    private void OnBackClick(object? sender, RoutedEventArgs e) => NavigateBackRequested?.Invoke();
    private void OnWeatherClick(object? sender, RoutedEventArgs e) => NavigateToWeatherRequested?.Invoke();

    private void OnToggleNightVisionClick(object? sender, RoutedEventArgs e)
    {
        SkyCanvas.NightVisionMode = !SkyCanvas.NightVisionMode;
        NightVisionBtn.Background = SkyCanvas.NightVisionMode
            ? new SolidColorBrush(Color.Parse("#FF3B30"))
            : new SolidColorBrush(Color.Parse("#14FFFFFF"));
        ApplyDeckChromeTheme();
        UpdateDeck();
        SkyCanvas.RefreshFrame();
    }

    private void OnFocusIssClick(object? sender, RoutedEventArgs e)
    {
        if (_issCoords is { } c)
            SelectAndFocus(new SelectedSkyObject("ISS (ZARYA)", "Satellite", $"Alt {c.Alt:0.0}° · Az {c.Az:0.0}°", IssLiveText.Text ?? "", c.Az, c.Alt), c.Az, c.Alt, 30);
    }

    private async void OnBookmarkSkyObjectClick(object? sender, RoutedEventArgs e)
    {
        if (_selectedObject == null) return;
        try
        {
            var tagdos = App.Services.GetRequiredService<ITagdosService>();
            await tagdos.CreateQuickNoteAsync(
                $"#sky {_selectedObject.Title}",
                $"{_selectedObject.Subtitle}\n{_selectedObject.Details}\nLogged {DateTime.Now:yyyy-MM-dd HH:mm}");
            InspectorBookmarkBtn.Content = "Saved ✓";
        }
        catch { InspectorBookmarkBtn.Content = "Error"; }
    }

    private async void OnScheduleSkyObjectClick(object? sender, RoutedEventArgs e)
    {
        if (_selectedObject == null) return;
        try
        {
            var cal = App.Services.GetRequiredService<LinuxCalendarService>();
            var settings = LinuxSettingsService.Load();
            var startLocal = SkyCanvas.SimulationTimeUtc.ToLocalTime();
            if (startLocal < DateTime.Now) startLocal = DateTime.Today.AddHours(21);
            await cal.ScheduleObservationEventAsync(
                $"Observe {_selectedObject.Title}",
                $"{_selectedObject.Subtitle}\n{_selectedObject.Details}",
                startLocal,
                startLocal.AddMinutes(45),
                settings.LastLocationName ?? "Observatory");
            InspectorScheduleBtn.Content = "Scheduled ✓";
        }
        catch { InspectorScheduleBtn.Content = "Error"; }
    }

    private async void OnScheduleTonightClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            var cal = App.Services.GetRequiredService<LinuxCalendarService>();
            var settings = LinuxSettingsService.Load();
            var startLocal = DateTime.Now.Hour >= 21 ? DateTime.Now.AddMinutes(15) : DateTime.Today.AddHours(21);
            await cal.ScheduleObservationEventAsync(
                "Tonight's Stargazing Session",
                $"Sky Score: {SkyScoreNumberText.Text} {SkyQualityText.Text}\n{MoonSummaryText.Text}\n{SkyDetailsText.Text}",
                startLocal,
                startLocal.AddHours(1),
                settings.LastLocationName ?? "Dark Sky Site");
            ScheduleTonightBtn.Content = "Scheduled ✓";
        }
        catch { ScheduleTonightBtn.Content = "Error"; }
    }

    private void OnToggleLayersClick(object? sender, RoutedEventArgs e) => LayersPopover.IsVisible = !LayersPopover.IsVisible;

    private void OnToggleSplitClick(object? sender, RoutedEventArgs e)
    {
        _deckVisible = !_deckVisible;
        RootSplitGrid.ColumnDefinitions[1].Width = _deckVisible ? new GridLength(364) : new GridLength(0);
        SideDeckBorder.IsVisible = _deckVisible;
        SkyCanvas.RefreshFrame();
    }

    private void OnOpenSearchClick(object? sender, RoutedEventArgs e)
    {
        CatalogSearchBox.Text = "";
        PopulateSearchResults("");
        SearchScrim.IsVisible = true;
        CatalogSearchBox.Focus();
    }
    private void OnCloseSearchClick(object? sender, RoutedEventArgs e) => SearchScrim.IsVisible = false;
    private void OnSearchScrimPressed(object? sender, PointerPressedEventArgs e)
    {
        if (ReferenceEquals(e.Source, SearchScrim)) SearchScrim.IsVisible = false;
    }
    private void OnCatalogSearchChanged(object? sender, TextChangedEventArgs e) => PopulateSearchResults(CatalogSearchBox.Text ?? "");

    private void OnCloseInspectorClick(object? sender, RoutedEventArgs e)
    {
        _selectedObject = null;
        _selectedCoords = null;
        SkyCanvas.SelectedTitle = null;
        TargetInspectorCard.IsVisible = false;
        SkyCanvas.RefreshFrame();
    }
    private void OnZoomSelectedClick(object? sender, RoutedEventArgs e)
    {
        if (_selectedCoords is { } c)
            SkyCanvas.FocusOn(c.Az, c.Alt, 20.0);
        else
        {
            SkyCanvas.FovDegrees = 20.0;
            SkyCanvas.RefreshFrame();
        }
        UpdateHeadingReadout();
    }

    private void OnZoomNakedEyeClick(object? sender, RoutedEventArgs e) { ZenithToggle.IsChecked = false; SkyCanvas.IsZenithMode = false; SkyCanvas.FovDegrees = 85; UpdateHeadingReadout(); SkyCanvas.RefreshFrame(); }
    private void OnZoomBinocularsClick(object? sender, RoutedEventArgs e) { ZenithToggle.IsChecked = false; SkyCanvas.IsZenithMode = false; SkyCanvas.FovDegrees = 45; UpdateHeadingReadout(); SkyCanvas.RefreshFrame(); }
    private void OnZoomWideClick(object? sender, RoutedEventArgs e) { ZenithToggle.IsChecked = false; SkyCanvas.IsZenithMode = false; SkyCanvas.FovDegrees = 22; UpdateHeadingReadout(); SkyCanvas.RefreshFrame(); }
    private void OnZoomPlanetaryClick(object? sender, RoutedEventArgs e) { ZenithToggle.IsChecked = false; SkyCanvas.IsZenithMode = false; SkyCanvas.FovDegrees = 12; UpdateHeadingReadout(); SkyCanvas.RefreshFrame(); }

    private void OnZenithToggleChanged(object? sender, RoutedEventArgs e)
    {
        if (SkyCanvas == null) return;
        SkyCanvas.IsZenithMode = ZenithToggle.IsChecked == true;
        UpdateHeadingReadout();
        SkyCanvas.RefreshFrame();
    }

    private void OnLayerToggleChanged(object? sender, RoutedEventArgs e)
    {
        if (SkyCanvas == null) return;
        SkyCanvas.ShowConstellations = ConstellationsToggle.IsChecked == true;
        SkyCanvas.ShowDsos = DsosToggle.IsChecked == true;
        SkyCanvas.ShowMilkyWay = MilkyWayToggle.IsChecked == true;
        SkyCanvas.ShowLabels = LabelsToggle.IsChecked == true;
        SkyCanvas.ShowGrid = GridToggle.IsChecked == true;
        SkyCanvas.ShowAtmosphere = AtmosphereToggle.IsChecked == true;
        SkyCanvas.RefreshFrame();
    }

    private void OnCycleSpeedClick(object? sender, RoutedEventArgs e)
    {
        _speedIndex = (_speedIndex + 1) % SpeedSteps.Length;
        SkyCanvas.TimeSpeedSecondsPerSecond = SpeedSteps[_speedIndex];
        SpeedBtn.Content = $"{SpeedSteps[_speedIndex]:0}×";
        UpdateHeadingReadout();
    }

    private void OnTogglePlayClick(object? sender, RoutedEventArgs e)
    {
        SkyCanvas.IsPlaying = !SkyCanvas.IsPlaying;
        if (SkyCanvas.IsPlaying) SkyCanvas.IsLiveTime = false;
        PlayBtn.Content = SkyCanvas.IsPlaying ? "Pause" : "Play";
        UpdateHeadingReadout();
        SkyCanvas.UpdateTimerState();
    }

    private void OnLiveClick(object? sender, RoutedEventArgs e)
    {
        SkyCanvas.IsPlaying = false;
        SkyCanvas.IsLiveTime = true;
        SkyCanvas.SimulationTimeUtc = DateTime.UtcNow;
        PlayBtn.Content = "Play";
        UpdateHeadingReadout();
        UpdateDeck();
        _ = RefreshLiveTelemetryAsync();
        SkyCanvas.UpdateTimerState();
        SkyCanvas.RefreshFrame();
    }

    private void OnStepBack24hClick(object? sender, RoutedEventArgs e) => StepTime(TimeSpan.FromHours(-24));
    private void OnStepBack1hClick(object? sender, RoutedEventArgs e) => StepTime(TimeSpan.FromHours(-1));
    private void OnStepBack10mClick(object? sender, RoutedEventArgs e) => StepTime(TimeSpan.FromMinutes(-10));
    private void OnStepFwd10mClick(object? sender, RoutedEventArgs e) => StepTime(TimeSpan.FromMinutes(10));
    private void OnStepFwd1hClick(object? sender, RoutedEventArgs e) => StepTime(TimeSpan.FromHours(1));
    private void OnStepFwd24hClick(object? sender, RoutedEventArgs e) => StepTime(TimeSpan.FromHours(24));
}
