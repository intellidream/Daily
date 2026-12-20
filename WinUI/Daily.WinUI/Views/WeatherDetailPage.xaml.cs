using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml;
using Microsoft.Extensions.DependencyInjection;
using Syncfusion.UI.Xaml.Editors;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Input;
using Windows.UI;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Daily_WinUI.Models;
using Daily_WinUI.Services;
using Daily_WinUI.ViewModels;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace Daily_WinUI.Views;

/// <summary>
/// The main content page displayed inside the application window.
/// Add your UI logic, event handlers, and data binding here.
/// </summary>
public sealed partial class WeatherDetailPage : Page
{
    public WeatherDetailViewModel ViewModel => WeatherDetailViewModel.Shared;
    public ObservableCollection<LocationSuggestion> QuickCities { get; } = new()
    {
        new LocationSuggestion { Name = "Bucharest", Country = "RO", DisplayName = "Bucharest, Romania", Latitude = 44.4268, Longitude = 26.1025 },
        new LocationSuggestion { Name = "London", Country = "GB", DisplayName = "London, United Kingdom", Latitude = 51.5074, Longitude = -0.1278 },
        new LocationSuggestion { Name = "New York", Country = "US", DisplayName = "New York, United States", Latitude = 40.7128, Longitude = -74.0060 },
        new LocationSuggestion { Name = "Tokyo", Country = "JP", DisplayName = "Tokyo, Japan", Latitude = 35.6762, Longitude = 139.6503 },
        new LocationSuggestion { Name = "Paris", Country = "FR", DisplayName = "Paris, France", Latitude = 48.8566, Longitude = 2.3522 },
        new LocationSuggestion { Name = "San Francisco", Country = "US", DisplayName = "San Francisco, United States", Latitude = 37.7749, Longitude = -122.4194 }
    };
    public ObservableCollection<LocationSuggestion> FavoriteLocations { get; } = new();
    public ObservableCollection<LocationSuggestion> RecentLocations { get; } = new();
    public ObservableCollection<LocationSuggestion> HomeFavorites { get; } = new();
    public ObservableCollection<LocationSuggestion> WorkFavorites { get; } = new();
    public ObservableCollection<LocationSuggestion> TravelFavorites { get; } = new();

    private readonly WeatherClient _weatherClient = new();
    private readonly LocationService _locationService = new();
    private readonly System.ComponentModel.PropertyChangedEventHandler _vmPropertyChangedHandler;
    private AppSettings _settings = SettingsService.Load();
    private IReadOnlyList<LocationSuggestion> _lastSuggestions = Array.Empty<LocationSuggestion>();
    private LocationSuggestion? _selectedLocation;
    private CancellationTokenSource? _searchCts;
    private bool _suppressTextCallback;

    public WeatherDetailPage()
    {
        InitializeComponent();
        _vmPropertyChangedHandler = (_, args) =>
        {
            if (args.PropertyName is nameof(ViewModel.ShowSunriseAnnotation) or
                nameof(ViewModel.ShowSunsetAnnotation) or
                nameof(ViewModel.SunriseAnnotationX) or
                nameof(ViewModel.SunsetAnnotationX) or
                nameof(ViewModel.Sunrise) or
                nameof(ViewModel.Sunset))
            {
                PositionSunAnnotations();
            }
        };
        Loaded += WeatherDetailPage_Loaded;
        Unloaded += WeatherDetailPage_Unloaded;
    }

    private Microsoft.UI.Xaml.Visibility BoolToVisibility(bool value) =>
        value ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;

    private void WeatherDetailPage_Loaded(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
    {
        if (this.Frame != App.Current?.MainWindow?.RootFrame)
        {
            if (BackButton != null) BackButton.Visibility = Visibility.Collapsed;
            if (PopOutButton != null) PopOutButton.Visibility = Visibility.Collapsed;
        }

        _settings = SettingsService.Load();
        LoadSavedLocations();
        ApplyGlassIntensity(_settings.GlassIntensity);

        Daily_WinUI.Services.SkinManager.SkinChanged -= OnSkinChanged;
        Daily_WinUI.Services.SkinManager.SkinChanged += OnSkinChanged;
        ApplyLcarsChrome();

        ViewModel.PropertyChanged -= _vmPropertyChangedHandler;
        ViewModel.PropertyChanged += _vmPropertyChangedHandler;

        // 1. Immediately restore location synchronously from _settings or defaults
        if (_selectedLocation is null)
        {
            if (_settings.LastLatitude.HasValue && _settings.LastLongitude.HasValue)
            {
                _selectedLocation = new LocationSuggestion
                {
                    Name = _settings.LastLocationName ?? (_settings.LastLocationWasAuto ? "Auto Location" : "Bucharest"),
                    Country = "",
                    Latitude = _settings.LastLatitude.Value,
                    Longitude = _settings.LastLongitude.Value,
                    DisplayName = _settings.LastLocationName ?? "Auto location"
                };
                LocationService.SeedCache(_settings.LastLatitude.Value, _settings.LastLongitude.Value);
            }
            else
            {
                _selectedLocation = new LocationSuggestion
                {
                    Name = "Bucharest",
                    Country = "RO",
                    Latitude = 44.4268,
                    Longitude = 26.1025,
                    DisplayName = "Bucharest, Romania"
                };
            }
            SetLocationText(_selectedLocation.DisplayName);
        }

        // 2. If ViewModel already has loaded data, update icons and chart positions immediately (0ms delay!)
        if (ViewModel.HasLoadedData)
        {
            UpdateWeatherIcon();
            PositionSunAnnotations();
        }

        // 3. If data is missing or stale, trigger background refresh
        if (!ViewModel.HasLoadedData || ViewModel.IsStale)
        {
            _ = RefreshWeatherAsync();
        }

        // 4. Start watching for location changes after the initial load.
        _locationService.PositionChanged -= LocationService_PositionChanged;
        _locationService.PositionChanged += LocationService_PositionChanged;
        _ = _locationService.StartWatchingAsync();
    }

    private void WeatherDetailPage_Unloaded(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
    {
        Daily_WinUI.Services.SkinManager.SkinChanged -= OnSkinChanged;
        ViewModel.PropertyChanged -= _vmPropertyChangedHandler;
        _locationService.PositionChanged -= LocationService_PositionChanged;
        _locationService.StopWatching();
    }

    private void OnSkinChanged(Daily_WinUI.Services.AppUiSkin _)
    {
        DispatcherQueue?.TryEnqueue(ApplyLcarsChrome);
    }

    private void ApplyLcarsChrome()
    {
        bool isLcars = Daily_WinUI.Services.SkinManager.IsLcars;
        var p = Daily_WinUI.Services.SkinManager.CurrentPalette;
        var lcarsFont = Daily_WinUI.Services.LcarsHubChromeHelper.TryGetLcarsFont();
        Daily_WinUI.Services.LcarsHubChromeHelper.StyleRootGrid(RootGrid, isLcars, p);
        Daily_WinUI.Services.LcarsHubChromeHelper.StyleIconBadge(WeatherIconBadge, WeatherIconGlyph, Color.FromArgb(0xFF, 0x69, 0xB6, 0xFF), isLcars, p);
        Daily_WinUI.Services.LcarsHubChromeHelper.StyleBackButton(BackButton, BackButtonIcon, isLcars, p);
        Daily_WinUI.Services.LcarsHubChromeHelper.StyleActionButton(CosmosHubButton, CosmosHubIcon, p.Accent, isLcars, p);
        Daily_WinUI.Services.LcarsHubChromeHelper.StyleActionButton(AutoLocationButton, AutoLocationIcon, p.Info, isLcars, p);
        Daily_WinUI.Services.LcarsHubChromeHelper.ApplyRuleToHeaderGrid(HeaderBarGrid, "METEOROLOGY // ENV", isLcars, p);

        if (WeatherLocationTitle != null)
        {
            WeatherLocationTitle.FontFamily = isLcars && lcarsFont != null ? lcarsFont : new FontFamily("Segoe UI Variable Display");
            WeatherLocationTitle.CharacterSpacing = isLcars ? 80 : 0;
            if (isLcars) WeatherLocationTitle.Foreground = new SolidColorBrush(p.Primary);
            else WeatherLocationTitle.ClearValue(TextBlock.ForegroundProperty);
        }

        if (CosmosHubText != null)
        {
            CosmosHubText.Text = isLcars ? "ASTROMETRICS" : "Night Sky";
            if (isLcars) CosmosHubText.Foreground = new SolidColorBrush(p.TextOnBar);
            else CosmosHubText.ClearValue(TextBlock.ForegroundProperty);
            if (isLcars && lcarsFont != null) CosmosHubText.FontFamily = lcarsFont;
            else CosmosHubText.ClearValue(TextBlock.FontFamilyProperty);
        }

        if (LocationSourceBadge != null)
        {
            if (isLcars)
            {
                LocationSourceBadge.Background = new SolidColorBrush(p.Secondary);
                LocationSourceBadge.BorderThickness = new Thickness(0);
                LocationSourceBadge.CornerRadius = new CornerRadius(4);
                if (LocationSourceIcon != null) LocationSourceIcon.Foreground = new SolidColorBrush(p.TextOnBar);
                if (LocationSourceText != null) LocationSourceText.Foreground = new SolidColorBrush(p.TextOnBar);
            }
            else
            {
                LocationSourceBadge.Background = new SolidColorBrush(Color.FromArgb(0x25, 0x69, 0xB6, 0xFF));
                LocationSourceBadge.BorderBrush = new SolidColorBrush(Color.FromArgb(0x50, 0x69, 0xB6, 0xFF));
                LocationSourceBadge.BorderThickness = new Thickness(1);
                LocationSourceBadge.CornerRadius = new CornerRadius(10);
                if (LocationSourceIcon != null) LocationSourceIcon.Foreground = new SolidColorBrush(Color.FromArgb(0xFF, 0x69, 0xB6, 0xFF));
                if (LocationSourceText != null) LocationSourceText.Foreground = new SolidColorBrush(Color.FromArgb(0xFF, 0x69, 0xB6, 0xFF));
            }
        }
    }

    private void LocationService_PositionChanged(object? sender, (double Latitude, double Longitude) coords)
    {
        // PositionChanged fires on a background thread — marshal to the UI thread.
        DispatcherQueue.TryEnqueue(() =>
        {
            _ = HandleLocationPositionChangedSafeAsync(coords);
        });
    }

    private async Task HandleLocationPositionChangedSafeAsync((double Latitude, double Longitude) coords)
    {
        try
        {
            // Only update if the user hasn't pinned a manual location.
            if (_selectedLocation is null || _settings.LastLocationWasAuto)
            {
                _selectedLocation = new LocationSuggestion
                {
                    Name = "Auto Location",
                    Country = "",
                    State = null,
                    Latitude = coords.Latitude,
                    Longitude = coords.Longitude,
                    DisplayName = "Auto location"
                };
                SetLocationText(_selectedLocation.DisplayName);
                await RefreshWeatherAsync();
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[WeatherDetailPage] Auto-location refresh failed: {ex}");
        }
    }

    /// <summary>Appends a degree symbol to every Y-axis label on the hourly chart.</summary>
    private void HourlyYAxis_LabelCreated(object sender, Syncfusion.UI.Xaml.Charts.ChartAxisLabelEventArgs e)
    {
        if (e.Label is { } label && !label.EndsWith("°", StringComparison.Ordinal))
        {
            e.Label = label + "°";
        }
    }

    // Actual plot-area bounds reported by Syncfusion after layout.
    private Windows.Foundation.Rect _chartPlotBounds;

    private void HourlyForecastChart_SeriesBoundsChanged(object sender, Syncfusion.UI.Xaml.Charts.ChartSeriesBoundsEventArgs e)
    {
        _chartPlotBounds = e.NewBounds;
        UpdateHourlyIconStripAlignment();
        PositionSunAnnotations();
    }

    private void HourlyForecastChart_SizeChanged(object sender, Microsoft.UI.Xaml.SizeChangedEventArgs e)
    {
        UpdateHourlyIconStripAlignment();
        PositionSunAnnotations();
    }

    private void UpdateHourlyIconStripAlignment()
    {
        if (_chartPlotBounds.Width <= 0 || HourlyForecastChart.ActualWidth <= 0) return;
        var rightMargin = Math.Max(0, HourlyForecastChart.ActualWidth - (_chartPlotBounds.X + _chartPlotBounds.Width));
        HourlyIconStrip.Margin = new Microsoft.UI.Xaml.Thickness(_chartPlotBounds.X, 20, rightMargin, 16);
    }

    /// <summary>Positions the sunrise/sunset badge overlays on the chart canvas.</summary>
    private void PositionSunAnnotations()
    {
        var hourlyCount = ViewModel.HourlyForecast.Count;
        if (hourlyCount == 0) return;

        var plotBounds = _chartPlotBounds;
        if (plotBounds.Width <= 0 || plotBounds.Height <= 0) return;

        try
        {
            // _chartPlotBounds is in HourlyForecastChart-local coordinates.
            // SunAnnotationCanvas is a sibling element — transform the chart origin into
            // canvas space so any layout offset between them is accounted for exactly.
            var chartToCanvas = HourlyForecastChart.TransformToVisual(SunAnnotationCanvas);
            var plotOrigin    = chartToCanvas.TransformPoint(new Windows.Foundation.Point(plotBounds.X, plotBounds.Y));

            // CategoryAxis internal range is [-0.5 .. N-0.5].
            // Center of slot i = plotLeft + (i + 0.5) * slotWidth.
            // annotX is a fractional 0-based slot index from the ViewModel.
            var slotWidth = plotBounds.Width / hourlyCount;
            var plotLeft  = plotOrigin.X;
            var plotBottom = plotOrigin.Y + plotBounds.Height;

            const double bottomMargin = 4;

            void PlaceBadge(Border badge, TextBlock timeText, double annotX, bool show, string time)
            {
                if (!show || annotX < 0)
                {
                    badge.Visibility = Microsoft.UI.Xaml.Visibility.Collapsed;
                    return;
                }

                timeText.Text = time;
                badge.Visibility = Microsoft.UI.Xaml.Visibility.Visible;

                badge.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
                var badgeWidth  = badge.DesiredSize.Width  > 0 ? badge.DesiredSize.Width  : 70;
                var badgeHeight = badge.DesiredSize.Height > 0 ? badge.DesiredSize.Height : 24;

                var xCenter = plotLeft + (annotX + 0.5) * slotWidth;
                var xLeft   = xCenter - badgeWidth / 2;
                var yTop    = plotBottom - badgeHeight - bottomMargin;

                Canvas.SetLeft(badge, xLeft);
                Canvas.SetTop(badge, yTop);
            }

            PlaceBadge(SunriseBadge, SunriseTimeText, ViewModel.SunriseAnnotationX, ViewModel.ShowSunriseAnnotation, ViewModel.Sunrise);
            PlaceBadge(SunsetBadge,  SunsetTimeText,  ViewModel.SunsetAnnotationX,  ViewModel.ShowSunsetAnnotation,  ViewModel.Sunset);

            CurrentWeatherBadge.Visibility = Microsoft.UI.Xaml.Visibility.Collapsed;
        }
        catch
        {
            // Visual tree layout not ready yet
        }
    }

    private void CosmosHubButton_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
    {
        if (App.Current?.MainWindow is MainWindow mw)
        {
            mw.NavigateToTab(9);
        }
        else
        {
            Frame.Navigate(typeof(CosmosDetailPage));
        }
    }

    private async void AutoLocationButton_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
    {
        SearchButton?.Flyout?.Hide();
        _settings.AlwaysAutoLocation = true;
        var coords = await _locationService.GetCurrentCoordinatesAsync();
        if (coords.HasValue)
        {
            _selectedLocation = new LocationSuggestion
            {
                Name = "Auto Location",
                Country = "",
                State = null,
                Latitude = coords.Value.Latitude,
                Longitude = coords.Value.Longitude,
                DisplayName = "Auto location"
            };
            SetLocationText(_selectedLocation.DisplayName);
            await RefreshWeatherAsync(forceRefresh: true);
        }
    }

    public async Task RefreshFromTitleBarAsync()
    {
        await RefreshWeatherAsync(forceRefresh: true);
    }

    private async Task RefreshWeatherAsync(bool forceRefresh = false)
    {
        try
        {
            // When AlwaysAutoLocation is on, re-detect coordinates before refresh.
            if (_settings.AlwaysAutoLocation)
            {
                var coords = await _locationService.GetCurrentCoordinatesAsync(forceRefresh: forceRefresh);
                if (coords.HasValue)
                {
                    _selectedLocation = new LocationSuggestion
                    {
                        Name = "Auto Location",
                        Country = "",
                        State = null,
                        Latitude = coords.Value.Latitude,
                        Longitude = coords.Value.Longitude,
                        DisplayName = "Auto location"
                    };
                    SetLocationText(_selectedLocation.DisplayName);
                }
            }

            if (_selectedLocation is null)
            {
                ViewModel.SetStatus("Select a city from the search box.");
                return;
            }

            var isAuto = _selectedLocation.Name == "Auto Location";
            await ViewModel.LoadWeatherAsync(
                _selectedLocation.Latitude,
                _selectedLocation.Longitude,
                _settings.UnitSystem,
                _settings.WindUnit,
                _settings.PressureUnit,
                _settings.ShowSunrise,
                _settings.ShowHumidity,
                forceRefresh: forceRefresh,
                locationSource: isAuto ? "GPS" : "CUSTOM",
                isAutoLocation: isAuto);
            UpdateWeatherIcon();

            AddRecent(_selectedLocation);
            UpdateFavoriteButtonText();

            _settings.LastLatitude = _selectedLocation.Latitude;
            _settings.LastLongitude = _selectedLocation.Longitude;
            _settings.LastLocationName = _selectedLocation.DisplayName;
            _settings.LastLocationWasAuto = _selectedLocation.Name == "Auto Location";
            SaveLocationsToSettings();
            SettingsService.Save(_settings);

            try
            {
                var behaviorService = App.Current.Services.GetService<Daily_WinUI.Services.IBehaviorService>();
                if (behaviorService != null && _selectedLocation != null)
                {
                    string safeLocation = (_selectedLocation.DisplayName ?? "").Replace("\"", "\\\"");
                    string metadata = $"{{\"location\":\"{safeLocation}\",\"latitude\":{_selectedLocation.Latitude:F4},\"longitude\":{_selectedLocation.Longitude:F4}}}";
                    _ = behaviorService.TrackEventAsync("Weather", "ViewWeather", metadata);
                }
            }
            catch { }
        }
        catch { }
    }

    private void SetLocationText(string text)
    {
        _suppressTextCallback = true;
        if (LocationSearchBox != null)
        {
            LocationSearchBox.Text = text;
        }
        _suppressTextCallback = false;
    }

    private void UpdateWeatherIcon()
    {
        try
        {
            ConditionIcon.Source = new BitmapImage(new Uri(ViewModel.IconUrl));
        }
        catch
        {
            ConditionIcon.Source = null;
        }
    }

    private async void LocationSearchBox_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason == AutoSuggestionBoxTextChangeReason.UserInput)
        {
            var text = sender.Text?.Trim();
            if (string.IsNullOrWhiteSpace(text) || text.Length < 2)
            {
                sender.ItemsSource = null;
                return;
            }

            _searchCts?.Cancel();
            _searchCts = new CancellationTokenSource();

            try
            {
                var suggestions = await _weatherClient.SearchLocationsAsync(text, cancellationToken: _searchCts.Token);
                sender.ItemsSource = suggestions;
            }
            catch (OperationCanceledException)
            {
            }
            catch
            {
                sender.ItemsSource = null;
            }
        }
    }

    private async void LocationSearchBox_SuggestionChosen(AutoSuggestBox sender, AutoSuggestBoxSuggestionChosenEventArgs args)
    {
        if (args.SelectedItem is LocationSuggestion suggestion)
        {
            await SelectLocationAsync(suggestion);
            SearchButton.Flyout?.Hide();
        }
    }

    private async void LocationSearchBox_QuerySubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
    {
        if (args.ChosenSuggestion is LocationSuggestion suggestion)
        {
            await SelectLocationAsync(suggestion);
            SearchButton.Flyout?.Hide();
        }
        else if (!string.IsNullOrWhiteSpace(args.QueryText))
        {
            var suggestions = await _weatherClient.SearchLocationsAsync(args.QueryText);
            if (suggestions.Count > 0)
            {
                await SelectLocationAsync(suggestions[0]);
                SearchButton.Flyout?.Hide();
            }
        }
    }

    private async Task SelectLocationAsync(LocationSuggestion location)
    {
        _selectedLocation = location;
        SetLocationText(location.DisplayName);
        UpdateFavoriteButtonText();
        UpdatePinButtonText();
        await RefreshWeatherAsync(forceRefresh: true);
    }

    private async void QuickCity_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.Tag is LocationSuggestion loc)
        {
            await SelectLocationAsync(loc);
            SearchButton.Flyout?.Hide();
        }
    }

    private async void FavoriteChip_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: LocationSuggestion location })
        {
            _selectedLocation = location;
            SetLocationText(location.DisplayName);
            UpdateFavoriteButtonText();
            UpdatePinButtonText();
            await RefreshWeatherAsync();
        }
    }

    private async void RecentChip_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: LocationSuggestion location })
        {
            _selectedLocation = location;
            SetLocationText(location.DisplayName);
            UpdateFavoriteButtonText();
            UpdatePinButtonText();
            await RefreshWeatherAsync();
        }
    }

    private void FavoriteToggleButton_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
    {
        if (_selectedLocation is null)
        {
            return;
        }

        var existing = FavoriteLocations.FirstOrDefault(IsSameLocationPredicate(_selectedLocation));
        if (existing is not null)
        {
            FavoriteLocations.Remove(existing);
            ViewModel.SetStatus($"Removed {_selectedLocation.DisplayName} from favorites.");
        }
        else
        {
            var clone = CloneLocation(_selectedLocation);
            clone.FavoriteCategory = "Travel";
            FavoriteLocations.Insert(0, clone);
            ViewModel.SetStatus($"Added {_selectedLocation.DisplayName} to favorites.");
        }

        RebuildFavoriteGroups();
        SaveLocationsToSettings();
        SettingsService.Save(_settings);
        UpdateFavoriteButtonText();
        UpdatePinButtonText();
    }

    private void FavoritePinButton_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedLocation is null)
        {
            return;
        }

        var existing = FavoriteLocations.FirstOrDefault(IsSameLocationPredicate(_selectedLocation));
        if (existing is null)
        {
            return;
        }

        existing.IsPinned = !existing.IsPinned;
        SortFavorites();
        RebuildFavoriteGroups();
        SaveLocationsToSettings();
        SettingsService.Save(_settings);
        UpdatePinButtonText();
    }

    private async void FavoriteList_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is not LocationSuggestion location)
        {
            return;
        }

        _selectedLocation = location;
        SetLocationText(location.DisplayName);
        UpdateFavoriteButtonText();
        UpdatePinButtonText();
        await RefreshWeatherAsync();
    }

    private void FavoriteList_DragItemsCompleted(ListViewBase sender, DragItemsCompletedEventArgs args)
    {
        SyncFavoritesFromGroups();
        SaveLocationsToSettings();
        SettingsService.Save(_settings);
    }

    private void WeatherToggleTile_Click(object sender, TappedRoutedEventArgs e)
    {
        if (sender is FrameworkElement tile && tile.Name == "SunToggleTile")
        {
            _settings.ShowSunrise = !_settings.ShowSunrise;
            ViewModel.ToggleSunPhase();
        }
        else
        {
            _settings.ShowHumidity = !_settings.ShowHumidity;
            ViewModel.ToggleMoisturePressure();
        }

        SettingsService.Save(_settings);
    }


    private void GlassIntensityComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender is ComboBox cb && cb.SelectedItem is string intensity)
        {
            ApplyGlassIntensity(intensity);
            _settings.GlassIntensity = intensity;
            SettingsService.Save(_settings);
        }
    }

    private void ApplyGlassIntensity(string intensity)
    {
        var shell = (SolidColorBrush)Resources["ShellBrush"];
        var shellBorder = (SolidColorBrush)Resources["ShellBorderBrush"];
        var tile = (SolidColorBrush)Resources["TileBrush"];
        var tileBorder = (SolidColorBrush)Resources["TileBorderBrush"];
        var subTile = (SolidColorBrush)Resources["SubTileBrush"];
        var forecast = (SolidColorBrush)Resources["ForecastCardBrush"];
        var forecastBorder = (SolidColorBrush)Resources["ForecastCardBorderBrush"];

        (Color shellColor, Color shellBorderColor, Color tileColor, Color tileBorderColor, Color subTileColor, Color forecastColor, Color forecastBorderColor) colors = intensity switch
        {
            "Low" => (
                Color.FromArgb(0x36, 0xFF, 0xFF, 0xFF),
                Color.FromArgb(0x58, 0xFF, 0xFF, 0xFF),
                Color.FromArgb(0x28, 0xFF, 0xFF, 0xFF),
                Color.FromArgb(0x3C, 0xFF, 0xFF, 0xFF),
                Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF),
                Color.FromArgb(0x20, 0xFF, 0xFF, 0xFF),
                Color.FromArgb(0x42, 0xFF, 0xFF, 0xFF)
            ),
            "High" => (
                Color.FromArgb(0x10, 0xFF, 0xFF, 0xFF),
                Color.FromArgb(0x3E, 0xFF, 0xFF, 0xFF),
                Color.FromArgb(0x10, 0xFF, 0xFF, 0xFF),
                Color.FromArgb(0x2A, 0xFF, 0xFF, 0xFF),
                Color.FromArgb(0x0C, 0xFF, 0xFF, 0xFF),
                Color.FromArgb(0x0A, 0xFF, 0xFF, 0xFF),
                Color.FromArgb(0x2C, 0xFF, 0xFF, 0xFF)
            ),
            _ => (
                Color.FromArgb(0x20, 0xFF, 0xFF, 0xFF),
                Color.FromArgb(0x46, 0xFF, 0xFF, 0xFF),
                Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF),
                Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF),
                Color.FromArgb(0x15, 0xFF, 0xFF, 0xFF),
                Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF),
                Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)
            )
        };

        shell.Color = colors.shellColor;
        shellBorder.Color = colors.shellBorderColor;
        tile.Color = colors.tileColor;
        tileBorder.Color = colors.tileBorderColor;
        subTile.Color = colors.subTileColor;
        forecast.Color = colors.forecastColor;
        forecastBorder.Color = colors.forecastBorderColor;
    }

    private void LoadSavedLocations()
    {
        FavoriteLocations.Clear();
        foreach (var saved in _settings.FavoriteLocations)
        {
            FavoriteLocations.Add(ToLocationSuggestion(saved));
        }
        RebuildFavoriteGroups();

        RecentLocations.Clear();
        foreach (var saved in _settings.RecentLocations)
        {
            RecentLocations.Add(ToLocationSuggestion(saved));
        }
    }

    private void SaveLocationsToSettings()
    {
        _settings.FavoriteLocations = FavoriteLocations.Select(ToSavedLocation).ToList();
        _settings.RecentLocations = RecentLocations.Select(ToSavedLocation).ToList();
    }

    private void AddRecent(LocationSuggestion location)
    {
        var existing = RecentLocations.FirstOrDefault(IsSameLocationPredicate(location));
        if (existing is not null)
        {
            RecentLocations.Remove(existing);
        }

        RecentLocations.Insert(0, CloneLocation(location));
        while (RecentLocations.Count > 8)
        {
            RecentLocations.RemoveAt(RecentLocations.Count - 1);
        }
    }

    private void UpdateFavoriteButtonText()
    {
        // No-op: streamlined top navigation bar
    }

    private void UpdatePinButtonText()
    {
        // No-op: streamlined top navigation bar
    }

    private void SortFavorites()
    {
        var ordered = FavoriteLocations
            .OrderByDescending(location => location.IsPinned)
            .ThenBy(location => location.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        FavoriteLocations.Clear();
        foreach (var favorite in ordered)
        {
            FavoriteLocations.Add(favorite);
        }
    }

    private void RebuildFavoriteGroups()
    {
        RebuildGroup(HomeFavorites, "Home");
        RebuildGroup(WorkFavorites, "Work");
        RebuildGroup(TravelFavorites, "Travel");
    }

    private void SyncFavoritesFromGroups()
    {
        FavoriteLocations.Clear();

        foreach (var location in HomeFavorites)
        {
            location.FavoriteCategory = "Home";
            FavoriteLocations.Add(location);
        }

        foreach (var location in WorkFavorites)
        {
            location.FavoriteCategory = "Work";
            FavoriteLocations.Add(location);
        }

        foreach (var location in TravelFavorites)
        {
            location.FavoriteCategory = "Travel";
            FavoriteLocations.Add(location);
        }
    }

    private void RebuildGroup(ObservableCollection<LocationSuggestion> target, string category)
    {
        target.Clear();
        foreach (var location in FavoriteLocations.Where(location => string.Equals(location.FavoriteCategory, category, StringComparison.OrdinalIgnoreCase)))
        {
            target.Add(location);
        }
    }

    private static Func<LocationSuggestion, bool> IsSameLocationPredicate(LocationSuggestion target)
        => location => Math.Abs(location.Latitude - target.Latitude) < 0.0001 && Math.Abs(location.Longitude - target.Longitude) < 0.0001;

    private static LocationSuggestion CloneLocation(LocationSuggestion location)
        => new()
        {
            DisplayName = location.DisplayName,
            Name = location.Name,
            Country = location.Country,
            State = location.State,
            Latitude = location.Latitude,
            Longitude = location.Longitude,
            FavoriteCategory = location.FavoriteCategory,
            IsPinned = location.IsPinned
        };

    private static SavedLocation ToSavedLocation(LocationSuggestion location)
        => new()
        {
            DisplayName = location.DisplayName,
            Name = location.Name,
            Country = location.Country,
            State = location.State,
            Latitude = location.Latitude,
            Longitude = location.Longitude,
            FavoriteCategory = location.FavoriteCategory,
            IsPinned = location.IsPinned
        };

    private static LocationSuggestion ToLocationSuggestion(SavedLocation location)
        => new()
        {
            DisplayName = location.DisplayName,
            Name = location.Name,
            Country = location.Country,
            State = location.State,
            Latitude = location.Latitude,
            Longitude = location.Longitude,
            FavoriteCategory = string.IsNullOrWhiteSpace(location.FavoriteCategory) ? "Travel" : location.FavoriteCategory,
            IsPinned = location.IsPinned
        };

    private void BackButton_Click(object sender, RoutedEventArgs e)
    {
        if (this.Frame?.CanGoBack == true)
        {
            this.Frame.GoBack();
        }
        else
        {
            if (App.Current?.MainWindow is MainWindow mw)
            {
                mw.NavigateToTab(1);
            }
            else
            {
                this.Frame?.Navigate(typeof(MainPage));
            }
        }
    }

    private void PopOutButton_Click(object sender, RoutedEventArgs e)
    {
        if (App.Current?.MainWindow is MainWindow mw)
        {
            mw.OpenDetailWindow(typeof(WeatherDetailPage));
            mw.NavigateToTab(1);
        }
    }
}
