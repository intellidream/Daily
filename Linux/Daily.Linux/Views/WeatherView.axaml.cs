using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Daily.Linux.Controls;
using Daily.Linux.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Daily.Linux.Views;

/// <summary>
/// Full macOS-parity Weather Studio matching WeatherDetailView.swift,
/// HourlyForecastCarousel.swift, DailyForecastCard.swift, AtmosphericMetricTile.swift,
/// and CitySearchSheet.swift.
/// </summary>
public partial class WeatherView : UserControl
{
    private static readonly (string Name, string Country, double Lat, double Lon)[] PopularCities =
    [
        ("Bucharest", "Romania", 44.4268, 26.1025),
        ("London", "United Kingdom", 51.5074, -0.1278),
        ("New York", "United States", 40.7128, -74.0060),
        ("Tokyo", "Japan", 35.6762, 139.6503),
        ("Paris", "France", 48.8566, 2.3522),
        ("San Francisco", "United States", 37.7749, -122.4194)
    ];

    private readonly LinuxWeatherService _weather;
    private AppUiSkin _skin = AppUiSkin.LiquidGlass;
    private LinuxWeatherSnapshot? _snapshot;
    private DispatcherTimer? _searchDebounce;
    private CancellationTokenSource? _searchCts;
    private bool _loaded;

    public event Action<LinuxWeatherSnapshot>? WeatherUpdated;
    public event Action? NavigateBackRequested;
    public event Action? NavigateToCosmosRequested;

    public WeatherView()
    {
        InitializeComponent();
        _weather = App.Services.GetRequiredService<LinuxWeatherService>();
        DateSubtitleText.Text = DateTime.Now.ToString("ddd, MMM d, yyyy");

        MountIcons();
        ApplySkin(_skin);
        PopulatePopularCities();
    }

    private void MountIcons()
    {
        var white = Brushes.White;
        var cyan = new SolidColorBrush(Color.Parse("#00E5FF"));
        BackBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.ChevronLeft, 14, white, 2.2);
        AutoLocBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.MapPin, 14, cyan, 1.9);
        CosmosBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Cosmos, 14, cyan, 1.9);
        RefreshBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Refresh, 14, new SolidColorBrush(Color.Parse("#D0DCEB")), 1.9);
        SearchOpenBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Search, 14, white, 2.0);
        SearchCloseBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Close, 13, white, 2.0);
        ModalPinIconHost.Content = VectorIcons.CreateStrokeIcon(VectorIcons.MapPin, 14, cyan, 1.9);
    }

    public void ApplySkin(AppUiSkin skin)
    {
        _skin = skin;
        var isLcars = skin.IsLcars();
        var p = LcarsPalette.ForSkin(skin);
        var lcarsFont = Application.Current?.Resources["LcarsFont"] as FontFamily;

        LcarsHeaderRule.IsVisible = isLcars;
        if (isLcars)
        {
            LcarsHeaderLabel.Foreground = new SolidColorBrush(p.Primary);
            LocationTitleText.FontFamily = lcarsFont ?? FontFamily.Default;
            LocationTitleText.Foreground = new SolidColorBrush(p.Primary);
            SourceBadge.Background = new SolidColorBrush(p.Info);
            SourceBadgeText.Foreground = Brushes.Black;
            HeroCard.BorderBrush = new SolidColorBrush(p.Primary);
            HeroCard.CornerRadius = new CornerRadius(18, 4, 4, 18);
        }
        else
        {
            LocationTitleText.FontFamily = FontFamily.Default;
            LocationTitleText.Foreground = Brushes.White;
            SourceBadge.Background = new SolidColorBrush(Color.Parse("#2B00E5FF"));
            SourceBadgeText.Foreground = new SolidColorBrush(Color.Parse("#00E5FF"));
            HeroCard.BorderBrush = new SolidColorBrush(Color.Parse("#33FFFFFF"));
            HeroCard.CornerRadius = new CornerRadius(24);
        }

        LiquidGlassCardStyle.ApplyTo(HourlyCard, skin, 22, keepPadding: true);
        LiquidGlassCardStyle.ApplyTo(DailyCard, skin, 22, keepPadding: true);

        if (_snapshot != null)
            RenderSnapshot(_snapshot);
        else
        {
            BannerCanvas.Skin = skin;
            BannerCanvas.InvalidateVisual();
        }
    }

    public async Task EnsureLoadedAsync()
    {
        if (_loaded) return;
        await LoadAsync(forceRefresh: false);
    }

    public async Task LoadAsync(bool forceRefresh)
    {
        StatusText.Text = "Fetching live atmospheric telemetry (15-min cache, 0 Supabase egress)...";
        var snap = await _weather.GetWeatherForSavedOrDetectedAsync(forceRefresh);
        if (snap == null)
        {
            LocationTitleText.Text = "Weather Unavailable";
            ConditionText.Text = "Check network connection";
            StatusText.Text = "Could not reach OpenWeatherMap.";
            RetryWeatherBtn.IsVisible = true;
            return;
        }
        _loaded = true;
        RetryWeatherBtn.IsVisible = false;
        _snapshot = snap;
        RenderSnapshot(snap);
        WeatherUpdated?.Invoke(snap);
    }

    private void RenderSnapshot(LinuxWeatherSnapshot s)
    {
        var isLcars = _skin.IsLcars();
        BannerCanvas.Update(s.Condition, s.IsNight, _skin);
        HeroGlyph.Update(s.Icon, _skin);

        var title = string.IsNullOrEmpty(s.Country) ? s.CityName : $"{s.CityName}, {s.Country}";
        LocationTitleText.Text = isLcars ? title.ToUpperInvariant() : title;
        SourceBadgeText.Text = s.LocationSource.ToUpperInvariant();
        AutoLocBtn.IsVisible = !string.Equals(s.LocationSource, "IP", StringComparison.OrdinalIgnoreCase);
        DateSubtitleText.Text = DateTime.Now.ToString("ddd, MMM d, yyyy");

        var desc = string.IsNullOrWhiteSpace(s.Description)
            ? s.Condition
            : char.ToUpperInvariant(s.Description[0]) + s.Description[1..];
        ConditionText.Text = desc;
        TempText.Text = $"{s.Temperature:0}°";
        TempMinText.Text = $"↓ {s.TempMin:0}°";
        TempMaxText.Text = $"↑ {s.TempMax:0}°";
        FeelsText.Text = $"{s.FeelsLike:0}{s.TempUnitSymbol}";
        UnitToggleBtn.Content = s.UnitSystem == "imperial" ? "°F" : "°C";

        BuildHourlyCarousel(s);
        BuildDailyForecast(s);
        BuildAtmosphericGrid(s);

        StatusText.Text = $"Updated {s.FetchedAtUtc.ToLocalTime():HH:mm:ss}  •  {s.Latitude:F2}, {s.Longitude:F2}";
    }

    private void BuildHourlyCarousel(LinuxWeatherSnapshot s)
    {
        HourlyStrip.Children.Clear();
        var cyan = Color.Parse("#00E5FF");

        for (int i = 0; i < s.Hourly.Count; i++)
        {
            var item = s.Hourly[i];
            var isNow = i == 0;
            var glyph = new WeatherGlyphCanvas { Width = 30, Height = 30, HorizontalAlignment = HorizontalAlignment.Center };
            glyph.Update(item.Icon, _skin);

            var col = new StackPanel
            {
                Spacing = 6,
                HorizontalAlignment = HorizontalAlignment.Center,
                Width = 64
            };
            col.Children.Add(new TextBlock
            {
                Text = isNow ? "Now" : item.TimeLocal.ToString("HH:mm"),
                FontSize = 12,
                FontWeight = isNow ? FontWeight.Bold : FontWeight.SemiBold,
                Foreground = isNow ? new SolidColorBrush(cyan) : new SolidColorBrush(Color.Parse("#CCFFFFFF")),
                HorizontalAlignment = HorizontalAlignment.Center
            });
            col.Children.Add(glyph);
            col.Children.Add(new TextBlock
            {
                Text = item.PopPercent >= 10 ? $"{item.PopPercent:0}%" : " ",
                FontSize = 10,
                FontWeight = FontWeight.Bold,
                Foreground = new SolidColorBrush(Color.Parse("#4A9EFF")),
                HorizontalAlignment = HorizontalAlignment.Center
            });
            col.Children.Add(new TextBlock
            {
                Text = $"{item.Temp:0}{s.TempUnitSymbol}",
                FontSize = 15,
                FontWeight = FontWeight.Bold,
                Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center
            });

            HourlyStrip.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(16),
                Padding = new Thickness(8, 10),
                Background = isNow ? new SolidColorBrush(Color.Parse("#2600E5FF")) : new SolidColorBrush(Color.Parse("#0DFFFFFF")),
                BorderBrush = isNow ? new SolidColorBrush(Color.Parse("#6600E5FF")) : new SolidColorBrush(Color.Parse("#14FFFFFF")),
                BorderThickness = new Thickness(1),
                Child = col
            });
        }
    }

    private void BuildDailyForecast(LinuxWeatherSnapshot s)
    {
        DailyList.Children.Clear();
        if (s.Daily.Count == 0) return;

        var overallMin = s.Daily.Min(d => d.TempMin);
        var overallMax = Math.Max(overallMin + 1.0, s.Daily.Max(d => d.TempMax));

        for (int i = 0; i < s.Daily.Count; i++)
        {
            var d = s.Daily[i];
            var isToday = i == 0 || d.Date.Date == DateTime.Today;

            var row = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("78,Auto,38,44,*,44"),
                ColumnSpacing = 10,
                VerticalAlignment = VerticalAlignment.Center
            };

            var dayStack = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center };
            dayStack.Children.Add(new TextBlock
            {
                Text = isToday ? "Today" : d.Date.ToString("ddd"),
                FontSize = 14.5,
                FontWeight = isToday ? FontWeight.Bold : FontWeight.SemiBold,
                Foreground = isToday ? new SolidColorBrush(Color.Parse("#00E5FF")) : Brushes.White
            });
            dayStack.Children.Add(new TextBlock
            {
                Text = d.Date.ToString("MMM d"),
                FontSize = 11,
                Foreground = new SolidColorBrush(Color.Parse("#80FFFFFF"))
            });
            row.Children.Add(dayStack);

            var glyph = new WeatherGlyphCanvas { Width = 28, Height = 28, VerticalAlignment = VerticalAlignment.Center };
            glyph.Update(d.Icon, _skin);
            Grid.SetColumn(glyph, 1); row.Children.Add(glyph);

            var pop = new TextBlock
            {
                Text = d.PopMax >= 0.15 ? $"{d.PopMax * 100:0}%" : "",
                FontSize = 10.5,
                FontWeight = FontWeight.Bold,
                Foreground = new SolidColorBrush(Color.Parse("#4A9EFF")),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(pop, 2); row.Children.Add(pop);

            var minT = new TextBlock
            {
                Text = $"{d.TempMin:0}°",
                FontSize = 13.5,
                FontWeight = FontWeight.Medium,
                Foreground = new SolidColorBrush(Color.Parse("#99FFFFFF")),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(minT, 3); row.Children.Add(minT);

            var track = new TempRangeTrackCanvas { Height = 14, VerticalAlignment = VerticalAlignment.Center };
            track.Update(overallMin, overallMax, d.TempMin, d.TempMax);
            Grid.SetColumn(track, 4); row.Children.Add(track);

            var maxT = new TextBlock
            {
                Text = $"{d.TempMax:0}°",
                FontSize = 14,
                FontWeight = FontWeight.Bold,
                Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(maxT, 5); row.Children.Add(maxT);

            DailyList.Children.Add(row);
        }
    }

    private void BuildAtmosphericGrid(LinuxWeatherSnapshot s)
    {
        MetricsGrid.Children.Clear();
        var visKm = s.VisibilityMeters / 1000.0;

        var tiles = new (string Icon, string Title, string Value, string Unit, string Sub, string Accent)[]
        {
            (VectorIcons.Wind, "Wind", $"{s.WindSpeed:0.0}", s.WindUnitLabel, $"Direction: {s.WindCardinalDirection} ({s.WindDeg}°)", "#00E5FF"),
            (VectorIcons.Drop, "Humidity", $"{s.Humidity}", "%", s.Humidity > 65 ? "High moisture" : (s.Humidity < 35 ? "Dry air" : "Comfortable"), "#4A9EFF"),
            (VectorIcons.Thermometer, "Pressure", $"{s.Pressure}", "hPa", s.Pressure >= 1013 ? "High pressure" : "Low pressure", "#7FF0D5"),
            (VectorIcons.Eye, "Visibility", $"{visKm:0.0}", "km", visKm >= 10 ? "Clear view" : "Reduced visibility", "#A0B2C6"),
            (VectorIcons.Cloud, "Clouds", $"{s.Clouds}", "%", s.Clouds > 70 ? "Overcast skies" : (s.Clouds > 30 ? "Partly cloudy" : "Clear skies"), "#90A4AE"),
            (VectorIcons.Sunrise, "Sun Schedule", s.SunriseLocal.ToString("HH:mm"), "↑", $"Sunset: {s.SunsetLocal:HH:mm} ↓", "#FFD166")
        };

        for (int i = 0; i < tiles.Length; i++)
        {
            var t = tiles[i];
            var accentCol = Color.Parse(t.Accent);
            var stack = new StackPanel { Spacing = 8 };

            var hdr = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7 };
            hdr.Children.Add(VectorIcons.CreateStrokeIcon(t.Icon, 13, new SolidColorBrush(accentCol), 1.9));
            hdr.Children.Add(new TextBlock { Text = t.Title.ToUpperInvariant(), FontSize = 11, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse("#9FB3C8")), VerticalAlignment = VerticalAlignment.Center });
            stack.Children.Add(hdr);

            var valRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
            valRow.Children.Add(new TextBlock { Text = t.Value, FontSize = 25, FontWeight = FontWeight.Bold, Foreground = Brushes.White });
            valRow.Children.Add(new TextBlock { Text = t.Unit, FontSize = 13.5, FontWeight = FontWeight.SemiBold, Foreground = new SolidColorBrush(Color.Parse("#B3FFFFFF")), VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 4) });
            stack.Children.Add(valRow);

            stack.Children.Add(new TextBlock { Text = t.Sub, FontSize = 12, Foreground = new SolidColorBrush(Color.Parse("#99FFFFFF")) });

            var border = new Border { Padding = new Thickness(16), Child = stack };
            LiquidGlassCardStyle.ApplyTo(border, _skin, 18, keepPadding: true);
            if (_skin.IsLcars()) border.BorderBrush = new SolidColorBrush(accentCol);

            Grid.SetRow(border, i / 2);
            Grid.SetColumn(border, i % 2);
            MetricsGrid.Children.Add(border);
        }
    }

    // ── City Search Modal ──────────────────────────────────────────────────

    private void PopulatePopularCities()
    {
        SearchSectionLabel.Text = "POPULAR CITIES";
        SearchResultsList.Children.Clear();
        foreach (var c in PopularCities)
        {
            var city = c;
            SearchResultsList.Children.Add(CreateLocationRow(city.Name, city.Country, async () =>
            {
                SearchScrim.IsVisible = false;
                LinuxSettingsService.Update(s =>
                {
                    s.LastLatitude = city.Lat;
                    s.LastLongitude = city.Lon;
                    s.LastLocationName = $"{city.Name}, {city.Country}";
                    s.LastLocationIsAuto = false;
                });
                await LoadAsync(forceRefresh: true);
            }));
        }
    }

    private Button CreateLocationRow(string title, string subtitle, Func<Task> onPick)
    {
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 12 };
        row.Children.Add(VectorIcons.CreateStrokeIcon(VectorIcons.MapPin, 16, new SolidColorBrush(Color.Parse("#4A9EFF")), 1.9));
        var txt = new StackPanel { Spacing = 1 };
        txt.Children.Add(new TextBlock { Text = title, FontSize = 14.5, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White });
        txt.Children.Add(new TextBlock { Text = subtitle, FontSize = 11.5, Foreground = new SolidColorBrush(Color.Parse("#9FB3C8")) });
        Grid.SetColumn(txt, 1); row.Children.Add(txt);
        var chev = VectorIcons.CreateStrokeIcon(VectorIcons.ChevronRight, 13, new SolidColorBrush(Color.Parse("#55FFFFFF")), 2.0);
        Grid.SetColumn(chev, 2); row.Children.Add(chev);

        var btn = new Button
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Background = new SolidColorBrush(Color.Parse("#0FFFFFFF")),
            BorderBrush = new SolidColorBrush(Color.Parse("#14FFFFFF")),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(12, 10),
            Cursor = new Cursor(StandardCursorType.Hand),
            Content = row
        };
        btn.Click += async (_, _) => await onPick();
        return btn;
    }

    private void OnSearchTextChanged(object? sender, TextChangedEventArgs e)
    {
        _searchDebounce?.Stop();
        var q = SearchInputBox.Text?.Trim() ?? "";
        if (q.Length < 2)
        {
            PopulatePopularCities();
            return;
        }
        _searchDebounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        _searchDebounce.Tick += async (_, _) =>
        {
            _searchDebounce?.Stop();
            await ExecuteCitySearchAsync(q);
        };
        _searchDebounce.Start();
    }

    private async Task ExecuteCitySearchAsync(string query)
    {
        _searchCts?.Cancel();
        _searchCts?.Dispose();
        _searchCts = new CancellationTokenSource();
        var ct = _searchCts.Token;

        SearchSectionLabel.Text = "SEARCHING...";
        try
        {
            var results = await _weather.SearchLocationsAsync(query, ct: ct);
            if (ct.IsCancellationRequested) return;
            SearchResultsList.Children.Clear();
            if (results.Count == 0)
            {
                SearchSectionLabel.Text = $"NO MATCHING CITIES FOR \"{query.ToUpperInvariant()}\"";
                return;
            }
            SearchSectionLabel.Text = "SEARCH RESULTS";
            foreach (var loc in results)
            {
                var picked = loc;
                SearchResultsList.Children.Add(CreateLocationRow(picked.Name, picked.DisplayName, async () =>
                {
                    SearchScrim.IsVisible = false;
                    LinuxSettingsService.Update(s =>
                    {
                        s.LastLatitude = picked.Latitude;
                        s.LastLongitude = picked.Longitude;
                        s.LastLocationName = picked.DisplayName;
                        s.LastLocationIsAuto = false;
                    });
                    await LoadAsync(forceRefresh: true);
                }));
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            if (ct.IsCancellationRequested) return;
            SearchSectionLabel.Text = "SEARCH UNAVAILABLE";
            SearchResultsList.Children.Clear();
            SearchResultsList.Children.Add(new TextBlock
            {
                Text = $"Could not search cities: {ex.Message}",
                FontSize = 12,
                Foreground = new SolidColorBrush(Color.Parse("#FF9E98")),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(4, 8)
            });
        }
    }

    private void OnBackClick(object? sender, RoutedEventArgs e) => NavigateBackRequested?.Invoke();
    private void OnOpenCosmosClick(object? sender, RoutedEventArgs e) => NavigateToCosmosRequested?.Invoke();
    private void OnOpenSearchOverlayClick(object? sender, RoutedEventArgs e)
    {
        SearchInputBox.Text = "";
        PopulatePopularCities();
        SearchScrim.IsVisible = true;
        SearchInputBox.Focus();
    }
    private void OnCloseSearchOverlayClick(object? sender, RoutedEventArgs e) => SearchScrim.IsVisible = false;
    private void OnSearchScrimPressed(object? sender, PointerPressedEventArgs e)
    {
        if (ReferenceEquals(e.Source, SearchScrim)) SearchScrim.IsVisible = false;
    }
    private async void OnSearchSubmitClick(object? sender, RoutedEventArgs e)
    {
        var q = SearchInputBox.Text?.Trim() ?? "";
        if (q.Length >= 2) await ExecuteCitySearchAsync(q);
    }
    private async void OnSearchKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            var q = SearchInputBox.Text?.Trim() ?? "";
            if (q.Length >= 2) await ExecuteCitySearchAsync(q);
        }
        else if (e.Key == Key.Escape)
        {
            SearchScrim.IsVisible = false;
        }
    }
    private async void OnAutoDetectClick(object? sender, RoutedEventArgs e)
    {
        SearchScrim.IsVisible = false;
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
