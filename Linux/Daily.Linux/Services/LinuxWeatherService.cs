using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Daily.Configuration;
using Daily.Models;

namespace Daily.Linux.Services;

public sealed record LinuxLocationResult(string Name, string? State, string Country, double Latitude, double Longitude)
{
    public string DisplayName => string.IsNullOrWhiteSpace(State)
        ? $"{Name}, {Country}"
        : $"{Name}, {State}, {Country}";
}

public sealed record LinuxHourlyForecastItem(DateTime TimeLocal, double Temp, string Icon, string Description, double PopPercent);

public sealed record LinuxDailyForecastItem(DateTime Date, double TempMin, double TempMax, string Icon, string Description, int Humidity, double WindSpeed, double PopMax = 0);

public sealed class LinuxWeatherSnapshot
{
    public string CityName { get; set; } = string.Empty;
    public string Country { get; set; } = string.Empty;
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public string UnitSystem { get; set; } = "metric";
    public double Temperature { get; set; }
    public double TempMin { get; set; }
    public double TempMax { get; set; }
    public double FeelsLike { get; set; }
    public int Humidity { get; set; }
    public int Pressure { get; set; }
    public double WindSpeed { get; set; }
    public int WindDeg { get; set; }
    public int VisibilityMeters { get; set; } = 10000;
    public int Clouds { get; set; }
    public string LocationSource { get; set; } = "IP";
    public string Condition { get; set; } = "Clear";
    public string Description { get; set; } = "Clear sky";
    public string Icon { get; set; } = "01d";
    public DateTime SunriseLocal { get; set; }
    public DateTime SunsetLocal { get; set; }
    public DateTime FetchedAtUtc { get; set; } = DateTime.UtcNow;
    public List<LinuxHourlyForecastItem> Hourly { get; set; } = [];
    public List<LinuxDailyForecastItem> Daily { get; set; } = [];

    public bool IsNight => Icon.EndsWith('n');
    public string TempUnitSymbol => UnitSystem == "imperial" ? "°F" : "°C";
    public string WindUnitLabel => UnitSystem == "imperial" ? "mph" : "m/s";
    public string WindCardinalDirection
    {
        get
        {
            string[] dirs = ["N", "NE", "E", "SE", "S", "SW", "W", "NW"];
            var idx = (int)Math.Round(((WindDeg % 360) + 360) % 360 / 45.0) % 8;
            return dirs[idx];
        }
    }
}

/// <summary>
/// Pure .NET OpenWeatherMap client for Daily.Linux with 15-minute memory + disk caching
/// and IP-based auto-location fallback (zero Supabase egress).
/// </summary>
public sealed class LinuxWeatherService
{
    private const string BaseUrl = "https://api.openweathermap.org/data/2.5";
    private const string GeoUrl = "https://api.openweathermap.org/geo/1.0";
    private static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(15);

    private readonly HttpClient _http;
    private LinuxWeatherSnapshot? _cached;

    private sealed class IpWhoResponse
    {
        [JsonPropertyName("success")] public bool Success { get; set; }
        [JsonPropertyName("city")] public string? City { get; set; }
        [JsonPropertyName("country_code")] public string? CountryCode { get; set; }
        [JsonPropertyName("latitude")] public double Latitude { get; set; }
        [JsonPropertyName("longitude")] public double Longitude { get; set; }
    }

    private sealed class GeoItem
    {
        [JsonPropertyName("name")] public string? Name { get; set; }
        [JsonPropertyName("state")] public string? State { get; set; }
        [JsonPropertyName("country")] public string? Country { get; set; }
        [JsonPropertyName("lat")] public double Lat { get; set; }
        [JsonPropertyName("lon")] public double Lon { get; set; }
    }

    public LinuxWeatherService(HttpClient http)
    {
        _http = http;
        _http.Timeout = TimeSpan.FromSeconds(8);
    }

    private static string CachePath => Path.Combine(LinuxStoragePaths.CacheDir, "weather_cache.json");

    public async Task<IReadOnlyList<LinuxLocationResult>> SearchLocationsAsync(string query, int limit = 6, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(query)) return [];
        var url = $"{GeoUrl}/direct?q={Uri.EscapeDataString(query.Trim())}&limit={limit}&appid={Secrets.OpenWeatherMapApiKey}";
        var items = await _http.GetFromJsonAsync<List<GeoItem>>(url, ct).ConfigureAwait(false);
        if (items == null || items.Count == 0) return [];
        return items.Select(i => new LinuxLocationResult(i.Name ?? "Unknown", i.State, i.Country ?? "-", i.Lat, i.Lon)).ToList();
    }

    public async Task<LinuxLocationResult> DetectLocationAsync(CancellationToken ct = default)
    {
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(3));
            var resp = await _http.GetFromJsonAsync<IpWhoResponse>("https://ipwho.is/", cts.Token).ConfigureAwait(false);
            if (resp != null && resp.Success && !string.IsNullOrWhiteSpace(resp.City))
            {
                var loc = new LinuxLocationResult(resp.City, null, resp.CountryCode ?? "", resp.Latitude, resp.Longitude);
                LinuxSettingsService.Update(s =>
                {
                    s.LastLatitude = loc.Latitude;
                    s.LastLongitude = loc.Longitude;
                    s.LastLocationName = loc.DisplayName;
                    s.LastLocationIsAuto = true;
                });
                return loc;
            }
        }
        catch { }

        var settings = LinuxSettingsService.Load();
        if (settings.LastLatitude.HasValue && settings.LastLongitude.HasValue)
        {
            return new LinuxLocationResult(settings.LastLocationName ?? "Saved Location", null, "", settings.LastLatitude.Value, settings.LastLongitude.Value);
        }

        return new LinuxLocationResult("Bucharest", null, "RO", 44.4268, 26.1025);
    }

    public async Task<LinuxWeatherSnapshot?> GetWeatherForSavedOrDetectedAsync(bool forceRefresh = false, CancellationToken ct = default)
    {
        var settings = LinuxSettingsService.Load();
        double lat, lon;
        if ((forceRefresh && settings.WeatherAlwaysAutoLocation) || !settings.LastLatitude.HasValue || !settings.LastLongitude.HasValue)
        {
            var loc = await DetectLocationAsync(ct).ConfigureAwait(false);
            lat = loc.Latitude;
            lon = loc.Longitude;
        }
        else
        {
            lat = settings.LastLatitude.Value;
            lon = settings.LastLongitude.Value;
        }
        return await GetWeatherAsync(lat, lon, settings.UnitSystem, forceRefresh, ct).ConfigureAwait(false);
    }

    public async Task<LinuxWeatherSnapshot?> GetWeatherAsync(double lat, double lon, string unitSystem = "metric", bool forceRefresh = false, CancellationToken ct = default)
    {
        var normUnit = unitSystem.Equals("imperial", StringComparison.OrdinalIgnoreCase) ? "imperial" : "metric";

        if (!forceRefresh)
        {
            _cached ??= TryLoadDiskCache();
            if (_cached != null
                && _cached.UnitSystem == normUnit
                && Math.Abs(_cached.Latitude - lat) < 0.03
                && Math.Abs(_cached.Longitude - lon) < 0.03
                && (DateTime.UtcNow - _cached.FetchedAtUtc) < CacheTtl)
            {
                return _cached;
            }
        }

        try
        {
            var key = Secrets.OpenWeatherMapApiKey;
            var currentUrl = $"{BaseUrl}/weather?lat={lat:F4}&lon={lon:F4}&units={normUnit}&appid={key}";
            var forecastUrl = $"{BaseUrl}/forecast?lat={lat:F4}&lon={lon:F4}&units={normUnit}&appid={key}";

            var currentTask = _http.GetFromJsonAsync<JsonElement>(currentUrl, ct);
            var forecastTask = _http.GetFromJsonAsync<ForecastResponse>(forecastUrl, ct);
            await Task.WhenAll(currentTask, forecastTask).ConfigureAwait(false);

            var c = currentTask.Result;
            var f = forecastTask.Result;

            var main = c.GetProperty("main");
            var hasWind = c.TryGetProperty("wind", out var wind);
            var sys = c.GetProperty("sys");
            var weatherArr = c.GetProperty("weather");
            var w0 = weatherArr.GetArrayLength() > 0 ? weatherArr[0] : default;

            var snap = new LinuxWeatherSnapshot
            {
                CityName = c.TryGetProperty("name", out var n) ? n.GetString() ?? "Unknown" : "Unknown",
                Country = sys.TryGetProperty("country", out var co) ? co.GetString() ?? "" : "",
                Latitude = lat,
                Longitude = lon,
                UnitSystem = normUnit,
                Temperature = main.GetProperty("temp").GetDouble(),
                TempMin = main.TryGetProperty("temp_min", out var tmin) ? tmin.GetDouble() : main.GetProperty("temp").GetDouble(),
                TempMax = main.TryGetProperty("temp_max", out var tmax) ? tmax.GetDouble() : main.GetProperty("temp").GetDouble(),
                FeelsLike = main.GetProperty("feels_like").GetDouble(),
                Humidity = main.GetProperty("humidity").GetInt32(),
                Pressure = main.GetProperty("pressure").GetInt32(),
                WindSpeed = hasWind && wind.TryGetProperty("speed", out var ws) ? ws.GetDouble() : 0,
                WindDeg = hasWind && wind.TryGetProperty("deg", out var wdDeg) ? wdDeg.GetInt32() : 0,
                VisibilityMeters = c.TryGetProperty("visibility", out var vis) ? vis.GetInt32() : 10000,
                Clouds = c.TryGetProperty("clouds", out var cl) && cl.TryGetProperty("all", out var al) ? al.GetInt32() : 0,
                LocationSource = LinuxSettingsService.Load().LastLocationIsAuto ? "IP" : "Manual",
                Condition = w0.ValueKind == JsonValueKind.Object && w0.TryGetProperty("main", out var wm) ? wm.GetString() ?? "Clear" : "Clear",
                Description = w0.ValueKind == JsonValueKind.Object && w0.TryGetProperty("description", out var wd) ? wd.GetString() ?? "" : "",
                Icon = w0.ValueKind == JsonValueKind.Object && w0.TryGetProperty("icon", out var wi) ? wi.GetString() ?? "01d" : "01d",
                SunriseLocal = DateTimeOffset.FromUnixTimeSeconds(sys.GetProperty("sunrise").GetInt64()).ToLocalTime().DateTime,
                SunsetLocal = DateTimeOffset.FromUnixTimeSeconds(sys.GetProperty("sunset").GetInt64()).ToLocalTime().DateTime,
                FetchedAtUtc = DateTime.UtcNow
            };

            if (f?.List != null)
            {
                var nowLocal = DateTime.Now;
                var hourlyList = f.List.Take(8).Select(item =>
                {
                    var w = item.Weather?.FirstOrDefault();
                    return new LinuxHourlyForecastItem(
                        TimeLocal: DateTimeOffset.FromUnixTimeSeconds(item.Dt).ToLocalTime().DateTime,
                        Temp: item.Main?.Temp ?? 0,
                        Icon: w?.Icon ?? "01d",
                        Description: w?.Description ?? "",
                        PopPercent: item.Pop * 100.0);
                }).ToList();

                // Fix "Now" slot so it always reflects the live Hero temperature
                if (hourlyList.Count == 0 || (hourlyList[0].TimeLocal - nowLocal).TotalMinutes > 75)
                {
                    hourlyList.Insert(0, new LinuxHourlyForecastItem(
                        TimeLocal: nowLocal,
                        Temp: snap.Temperature,
                        Icon: snap.Icon,
                        Description: snap.Description,
                        PopPercent: 0));
                    hourlyList = hourlyList.Take(8).ToList();
                }
                snap.Hourly = hourlyList;

                // True daily H/L range (avoid OpenWeatherMap /weather's collapsed instant temp_min == temp_max)
                var todayLocal = DateTime.Today;
                var todaySlots = f.List
                    .Where(item => DateTimeOffset.FromUnixTimeSeconds(item.Dt).ToLocalTime().Date == todayLocal)
                    .ToList();
                var rangeCandidates = new List<double> { snap.Temperature, snap.TempMin, snap.TempMax };
                if (todaySlots.Count >= 2)
                {
                    foreach (var slot in todaySlots)
                    {
                        if (slot.Main != null)
                        {
                            rangeCandidates.Add(slot.Main.Temp);
                            rangeCandidates.Add(slot.Main.TempMin);
                            rangeCandidates.Add(slot.Main.TempMax);
                        }
                    }
                }
                else
                {
                    foreach (var h in snap.Hourly)
                        rangeCandidates.Add(h.Temp);
                }
                snap.TempMin = rangeCandidates.Min();
                snap.TempMax = rangeCandidates.Max();

                var dailyList = f.List
                    .GroupBy(item => DateTimeOffset.FromUnixTimeSeconds(item.Dt).ToLocalTime().Date)
                    .Take(5)
                    .Select(g =>
                    {
                        var mid = g.OrderBy(i => Math.Abs(DateTimeOffset.FromUnixTimeSeconds(i.Dt).ToLocalTime().Hour - 13)).First();
                        var w = mid.Weather?.FirstOrDefault();
                        return new LinuxDailyForecastItem(
                            Date: g.Key,
                            TempMin: g.Min(i => i.Main?.TempMin ?? 0),
                            TempMax: g.Max(i => i.Main?.TempMax ?? 0),
                            Icon: w?.Icon ?? "01d",
                            Description: w?.Description ?? "",
                            Humidity: (int)g.Average(i => i.Main?.Humidity ?? 0),
                            WindSpeed: g.Average(i => i.Wind?.Speed ?? 0),
                            PopMax: g.Max(i => i.Pop));
                    })
                    .ToList();

                if (dailyList.Count > 0 && dailyList[0].Date.Date == todayLocal)
                {
                    var d0 = dailyList[0];
                    dailyList[0] = d0 with
                    {
                        TempMin = Math.Min(d0.TempMin, snap.TempMin),
                        TempMax = Math.Max(d0.TempMax, snap.TempMax)
                    };
                }
                snap.Daily = dailyList;
            }

            _cached = snap;
            SaveDiskCache(snap);
            return snap;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[LinuxWeather] Fetch warning: {ex.Message}");
            return _cached ?? TryLoadDiskCache();
        }
    }

    private static LinuxWeatherSnapshot? TryLoadDiskCache()
    {
        try
        {
            if (!File.Exists(CachePath)) return null;
            return JsonSerializer.Deserialize<LinuxWeatherSnapshot>(File.ReadAllText(CachePath));
        }
        catch { return null; }
    }

    private static void SaveDiskCache(LinuxWeatherSnapshot snap)
    {
        try
        {
            LinuxStoragePaths.EnsureDirectories();
            var temp = CachePath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(snap));
            File.Move(temp, CachePath, overwrite: true);
        }
        catch { }
    }
}
