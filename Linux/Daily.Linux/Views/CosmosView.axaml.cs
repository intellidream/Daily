using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Daily.Linux.Controls;
using Daily.Linux.Services;
using Daily.Models;
using Daily_WinUI.Services.Cosmos;

namespace Daily.Linux.Views;

public partial class CosmosView : UserControl
{
    private readonly IAstronomyService _astro = AstronomyService.Shared;
    private readonly CosmosCatalogRepository _catalog = CosmosCatalogRepository.Shared;
    private bool _loaded;

    public double LastFps { get; private set; }
    public double LastFrameMs { get; private set; }

    public CosmosView()
    {
        InitializeComponent();

        SkyCanvas.FrameMetricsUpdated += m =>
        {
            LastFps = m.Fps;
            LastFrameMs = m.FrameMs;
            Dispatcher.UIThread.Post(() =>
            {
                MetricsText.Text = $"{m.Fps:0.0} FPS · {m.FrameMs:0.0} ms · {m.StarCount:N0} stars · FOV {SkyCanvas.FovDegrees:0}°";
            });
        };

        SkyCanvas.ObjectSelected += sel => Dispatcher.UIThread.Post(() =>
        {
            if (sel == null)
            {
                SelectedTitleText.Text = "No object selected";
                SelectedSubText.Text = "";
                SelectedDetailsText.Text = "Click directly on a star, planet, Sun, Moon, or Messier/Caldwell object.";
                return;
            }
            SelectedTitleText.Text = sel.Title;
            SelectedSubText.Text = $"{sel.Category} · {sel.Subtitle}";
            SelectedDetailsText.Text = sel.Details;
        });

        SkyCanvas.SimulationTimeChanged += dt => Dispatcher.UIThread.Post(() =>
        {
            SimTimeText.Text = SkyCanvas.IsLiveTime
                ? $"LIVE · {dt.ToLocalTime():yyyy-MM-dd HH:mm:ss}"
                : $"SIM  · {dt.ToLocalTime():yyyy-MM-dd HH:mm}";
        });
    }

    public async Task EnsureLoadedAsync()
    {
        var settings = LinuxSettingsService.Load();
        if (settings.LastLatitude.HasValue && settings.LastLongitude.HasValue)
        {
            SkyCanvas.ObserverLatitude = settings.LastLatitude.Value;
            SkyCanvas.ObserverLongitude = settings.LastLongitude.Value;
            LocationBadgeText.Text = $"{settings.LastLocationName ?? "Local"} ({settings.LastLatitude:0.00}°, {settings.LastLongitude:0.00}°)";
        }

        if (!_loaded)
        {
            _loaded = true;
            await _catalog.EnsureLoadedAsync();
            CatalogStatsText.Text =
                $"Stars: {_catalog.PackedStars.Count:N0} (HIP mag ≤ 7.0)\n" +
                $"Constellations: {_catalog.Constellations.Count} (IAU 88)\n" +
                $"Deep-Sky Objects: {_catalog.DeepSkyObjects.Count} (Messier + Caldwell)\n" +
                $"Meteor Showers: {_catalog.MeteorShowers.Count}";
        }

        UpdateDeck();
        SkyCanvas.UpdateTimerState();
        SkyCanvas.RefreshFrame();
    }

    public void ApplySkin(AppUiSkin skin)
    {
        SkyCanvas.Skin = skin;
        var cards = new[] { DeckScoreCard, DeckMoonCard, DeckPlanetsCard, DeckSelectionCard, DeckCatalogCard };
        foreach (var c in cards)
        {
            if (skin.IsLcars())
            {
                var p = LcarsPalette.ForSkin(skin);
                c.Classes.Remove("glassCard");
                if (!c.Classes.Contains("lcarsCard")) c.Classes.Add("lcarsCard");
                c.BorderBrush = new SolidColorBrush(p.Primary);
            }
            else
            {
                c.Classes.Remove("lcarsCard");
                if (!c.Classes.Contains("glassCard")) c.Classes.Add("glassCard");
                c.BorderBrush = new SolidColorBrush(Color.Parse("#32FFFFFF"));
            }
        }
        SkyCanvas.RefreshFrame();
    }

    private void UpdateDeck()
    {
        var utc = SkyCanvas.SimulationTimeUtc;
        var lat = SkyCanvas.ObserverLatitude;
        var lon = SkyCanvas.ObserverLongitude;

        SimTimeText.Text = SkyCanvas.IsLiveTime
            ? $"LIVE · {utc.ToLocalTime():yyyy-MM-dd HH:mm:ss}"
            : $"SIM  · {utc.ToLocalTime():yyyy-MM-dd HH:mm}";

        var bortle = _catalog.GetBortleClass(lat, lon);
        var cond = _astro.EvaluateStargazingConditions(lat, lon, utc, bortleClass: bortle);
        SkyQualityText.Text = $"{cond.Quality} ({cond.Score}/100)";
        SkyDetailsText.Text = $"Bortle Class {cond.LightPollutionBortle} · Limiting mag {cond.LimitingMagnitude:0.0}\n{cond.Summary}";

        var moon = _astro.GetMoonPhase(utc, lat, lon);
        MoonSummaryText.Text = $"{moon.Description} ({moon.IlluminationPercent}% lit · Age {moon.AgeDays:0.0}d)";

        var sun = _astro.GetSunTimes(utc, lat, lon);
        SunTimesText.Text =
            $"Sunrise:  {(sun.SunriseUtc?.ToLocalTime().ToString("HH:mm") ?? "--:--")}\n" +
            $"Noon:     {(sun.SolarNoonUtc?.ToLocalTime().ToString("HH:mm") ?? "--:--")}\n" +
            $"Sunset:   {(sun.SunsetUtc?.ToLocalTime().ToString("HH:mm") ?? "--:--")}\n" +
            $"Darkness: {(sun.DuskAstronomicalUtc?.ToLocalTime().ToString("HH:mm") ?? "--:--")}";

        var bodies = _astro.GetAllVisibleBodies(utc, lat, lon);
        var lines = bodies.Select(b =>
            $"{b.Body.Symbol()} {b.Body.DisplayName(),-8} {(b.IsAboveHorizon ? "UP " : "dn ")} Alt {b.Altitude,5:0.0}°  Az {b.Azimuth,5:0.0}°");
        PlanetsListText.Text = string.Join("\n", lines);
    }

    private void StepTime(TimeSpan delta)
    {
        SkyCanvas.IsLiveTime = false;
        SkyCanvas.SimulationTimeUtc = SkyCanvas.SimulationTimeUtc.Add(delta);
        UpdateDeck();
        SkyCanvas.UpdateTimerState();
        SkyCanvas.RefreshFrame();
    }

    private void OnHorizonModeClick(object? sender, RoutedEventArgs e)
    {
        SkyCanvas.IsZenithMode = false;
        SkyCanvas.CameraAltitudeDeg = 36.0;
        SkyCanvas.FovDegrees = 85.0;
        SkyCanvas.RefreshFrame();
    }

    private void OnZenithModeClick(object? sender, RoutedEventArgs e)
    {
        SkyCanvas.IsZenithMode = true;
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
        SkyCanvas.RefreshFrame();
    }

    private void OnTogglePlayClick(object? sender, RoutedEventArgs e)
    {
        SkyCanvas.IsPlaying = !SkyCanvas.IsPlaying;
        if (SkyCanvas.IsPlaying) SkyCanvas.IsLiveTime = false;
        PlayBtn.Content = SkyCanvas.IsPlaying ? "Pause" : "Play";
        SkyCanvas.UpdateTimerState();
    }

    private void OnLiveClick(object? sender, RoutedEventArgs e)
    {
        SkyCanvas.IsPlaying = false;
        SkyCanvas.IsLiveTime = true;
        SkyCanvas.SimulationTimeUtc = DateTime.UtcNow;
        PlayBtn.Content = "Play";
        UpdateDeck();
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
