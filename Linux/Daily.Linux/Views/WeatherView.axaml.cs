using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Daily.Linux.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Daily.Linux.Views;

public partial class WeatherView : UserControl
{
    private readonly LinuxWeatherService _weather;
    private AppUiSkin _skin = AppUiSkin.LiquidGlass;
    private bool _loaded;

    public event Action<LinuxWeatherSnapshot>? WeatherUpdated;

    public WeatherView()
    {
        InitializeComponent();
        _weather = App.Services.GetRequiredService<LinuxWeatherService>();
    }

    public void ApplySkin(AppUiSkin skin)
    {
        _skin = skin;
        var cards = new[] { HourlyCard, DailyCard };
        if (skin.IsLcars())
        {
            var p = LcarsPalette.ForSkin(skin);
            foreach (var c in cards)
            {
                c.Classes.Remove("glassCard");
                if (!c.Classes.Contains("lcarsCard")) c.Classes.Add("lcarsCard");
                c.BorderBrush = new SolidColorBrush(p.Primary);
            }
            HeroCard.BorderBrush = new SolidColorBrush(p.Primary);
        }
        else
        {
            foreach (var c in cards)
            {
                c.Classes.Remove("lcarsCard");
                if (!c.Classes.Contains("glassCard")) c.Classes.Add("glassCard");
                c.BorderBrush = new SolidColorBrush(Color.Parse("#32FFFFFF"));
            }
            HeroCard.BorderBrush = new SolidColorBrush(Color.Parse("#32FFFFFF"));
        }

        BannerCanvas.Skin = skin;
        BannerCanvas.InvalidateVisual();
    }

    public async Task EnsureLoadedAsync()
    {
        if (_loaded) return;
        _loaded = true;
        await LoadAsync(forceRefresh: false);
    }

    public async Task LoadAsync(bool forceRefresh)
    {
        StatusText.Text = "Fetching OpenWeatherMap (15-min cache, 0 Supabase egress)...";
        var snap = await _weather.GetWeatherForSavedOrDetectedAsync(forceRefresh);
        if (snap == null)
        {
            CityText.Text = "Weather Unavailable";
            StatusText.Text = "Could not reach OpenWeatherMap (check network).";
            return;
        }
        RenderSnapshot(snap);
        WeatherUpdated?.Invoke(snap);
    }

    private void RenderSnapshot(LinuxWeatherSnapshot s)
    {
        BannerCanvas.Update(s.Condition, s.IsNight, _skin);
        CityText.Text = string.IsNullOrEmpty(s.Country) ? s.CityName : $"{s.CityName}, {s.Country}";
        ConditionText.Text = $"{s.Condition} — {s.Description}";
        TempText.Text = $"{s.Temperature:0}{s.TempUnitSymbol}";
        FeelsText.Text = $"Feels like {s.FeelsLike:0}{s.TempUnitSymbol}";
        DetailsText.Text =
            $"Humidity {s.Humidity}%  ·  Wind {s.WindSpeed:0.1} {s.WindUnitLabel}  ·  Pressure {s.Pressure} hPa  ·  Sunrise {s.SunriseLocal:HH:mm}  ·  Sunset {s.SunsetLocal:HH:mm}";
        UnitToggleBtn.Content = s.UnitSystem == "imperial" ? "°F (switch)" : "°C (switch)";

        HourlyText.Text = s.Hourly.Count == 0
            ? "No hourly data."
            : string.Join("\n", s.Hourly.Select(h =>
                $"{h.TimeLocal:HH:mm}   {h.Temp,5:0}{s.TempUnitSymbol}   Rain {h.PopPercent,3:0}%   {h.Description}"));

        DailyText.Text = s.Daily.Count == 0
            ? "No daily outlook."
            : string.Join("\n", s.Daily.Select(d =>
                $"{d.Date:ddd, MMM dd}   {d.TempMin,4:0}° / {d.TempMax,4:0}{s.TempUnitSymbol}   Hum {d.Humidity,2}%   Wind {d.WindSpeed:0.1} {s.WindUnitLabel}   {d.Description}"));

        StatusText.Text = $"Updated {s.FetchedAtUtc.ToLocalTime():HH:mm:ss} · {s.Latitude:F2}, {s.Longitude:F2}";
    }

    private async void OnSearchClick(object? sender, RoutedEventArgs e)
    {
        var q = SearchBox.Text?.Trim();
        if (string.IsNullOrEmpty(q)) return;

        var results = await _weather.SearchLocationsAsync(q);
        SearchResultsPanel.Children.Clear();
        if (results.Count == 0)
        {
            StatusText.Text = $"No locations found for '{q}'.";
            SearchResultsPanel.IsVisible = false;
            return;
        }

        SearchResultsPanel.IsVisible = true;
        foreach (var loc in results)
        {
            var btn = new Button
            {
                Content = loc.DisplayName,
                Margin = new Thickness(0, 0, 6, 6)
            };
            btn.Classes.Add("pill");
            btn.Click += async (_, _) =>
            {
                SearchResultsPanel.IsVisible = false;
                LinuxSettingsService.Update(s =>
                {
                    s.LastLatitude = loc.Latitude;
                    s.LastLongitude = loc.Longitude;
                    s.LastLocationName = loc.DisplayName;
                });
                await LoadAsync(forceRefresh: true);
            };
            SearchResultsPanel.Children.Add(btn);
        }
    }

    private void OnSearchKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) OnSearchClick(sender, e);
    }

    private async void OnAutoDetectClick(object? sender, RoutedEventArgs e)
    {
        SearchResultsPanel.IsVisible = false;
        var loc = await _weather.DetectLocationAsync();
        StatusText.Text = $"Detected: {loc.DisplayName}";
        await LoadAsync(forceRefresh: true);
    }

    private async void OnToggleUnitClick(object? sender, RoutedEventArgs e)
    {
        LinuxSettingsService.Update(s => s.UnitSystem = s.UnitSystem == "imperial" ? "metric" : "imperial");
        await LoadAsync(forceRefresh: true);
    }

    private async void OnRefreshClick(object? sender, RoutedEventArgs e) => await LoadAsync(forceRefresh: true);
}
