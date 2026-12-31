using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Avalonia.Media.Imaging;
using Daily.Models;
using Daily_WinUI.Services.Cosmos;

namespace Daily.Linux.Services;

public sealed record SpaceWeatherSnapshot(
    double KpIndex,
    string StormScale,
    string AuroraOutlook,
    string ObservedAt);

public sealed record SeeingSnapshot(
    int CloudCoverPct,
    double VisibilityKm,
    double WindKmh,
    int HumidityPct,
    string SeeingLabel);

public sealed class NasaApodSnapshot
{
    [JsonPropertyName("title")] public string Title { get; set; } = string.Empty;
    [JsonPropertyName("date")] public string Date { get; set; } = string.Empty;
    [JsonPropertyName("explanation")] public string Explanation { get; set; } = string.Empty;
    [JsonPropertyName("url")] public string Url { get; set; } = string.Empty;
    [JsonPropertyName("media_type")] public string MediaType { get; set; } = "image";
}

public sealed record IssTelemetrySnapshot(
    LiveSatellitePosition? CurrentPosition,
    List<SatellitePass> UpcomingPasses,
    bool PassesAreSunlit);

/// <summary>
/// Public astronomy telemetry service for Cosmos Observatory (zero Supabase egress):
/// - CelesTrak ISS OMM propagated locally with linked SGP4Propagator (6h disk cache)
/// - NOAA SWPC planetary Kp index &amp; Aurora outlook (30m memory cache)
/// - Open-Meteo cloud cover, visibility &amp; astronomical seeing (15m memory cache)
/// - NASA APOD Astronomy Picture of the Day (12h disk cache)
/// </summary>
public sealed class LinuxCosmosTelemetryService
{
    private readonly HttpClient _http;
    private CelesTrakOmmRecord? _issOmm;
    private DateTime _issOmmFetchedUtc = DateTime.MinValue;
    private SpaceWeatherSnapshot? _spaceWx;
    private DateTime _spaceWxFetchedUtc = DateTime.MinValue;
    private SeeingSnapshot? _seeing;
    private DateTime _seeingFetchedUtc = DateTime.MinValue;
    private string _seeingLocKey = "";
    private NasaApodSnapshot? _apod;
    private DateTime _apodFetchedUtc = DateTime.MinValue;

    public LinuxCosmosTelemetryService(HttpClient http)
    {
        _http = http;
        _http.Timeout = TimeSpan.FromSeconds(10);
    }

    private static string IssCachePath => Path.Combine(LinuxStoragePaths.CacheDir, "iss_omm.json");
    private static string ApodCachePath => Path.Combine(LinuxStoragePaths.CacheDir, "nasa_apod.json");

    public async Task<IssTelemetrySnapshot?> GetIssTelemetryAsync(double lat, double lon, DateTime utcNow, CancellationToken ct = default)
    {
        try
        {
            var omm = await GetIssOmmAsync(ct).ConfigureAwait(false);
            if (omm == null) return null;

            var pos = SGP4Propagator.LivePosition(omm, utcNow, lat, lon);
            var sunlitPasses = SGP4Propagator.PredictVisiblePasses(omm, lat, lon, startUtc: utcNow, hoursAhead: 48, minPeakAltitudeDeg: 10.0, requireSunlitAndDarkSky: true);
            if (sunlitPasses.Count > 0)
                return new IssTelemetrySnapshot(pos, sunlitPasses.Take(3).ToList(), true);

            var allPasses = SGP4Propagator.PredictVisiblePasses(omm, lat, lon, startUtc: utcNow, hoursAhead: 48, minPeakAltitudeDeg: 15.0, requireSunlitAndDarkSky: false);
            return new IssTelemetrySnapshot(pos, allPasses.Take(3).ToList(), false);
        }
        catch { return null; }
    }

    private async Task<CelesTrakOmmRecord?> GetIssOmmAsync(CancellationToken ct)
    {
        if (_issOmm != null && (DateTime.UtcNow - _issOmmFetchedUtc) < TimeSpan.FromHours(6))
            return _issOmm;

        if (File.Exists(IssCachePath) && (DateTime.UtcNow - File.GetLastWriteTimeUtc(IssCachePath)) < TimeSpan.FromHours(6))
        {
            try
            {
                var cached = JsonSerializer.Deserialize<CelesTrakOmmRecord>(await File.ReadAllTextAsync(IssCachePath, ct).ConfigureAwait(false));
                if (cached != null && cached.MeanMotion > 0)
                {
                    _issOmm = cached;
                    _issOmmFetchedUtc = File.GetLastWriteTimeUtc(IssCachePath);
                    return cached;
                }
            }
            catch { }
        }

        try
        {
            var list = await _http.GetFromJsonAsync<List<CelesTrakOmmRecord>>(
                "https://celestrak.org/NORAD/elements/gp.php?CATNR=25544&FORMAT=json", ct).ConfigureAwait(false);
            var omm = list?.FirstOrDefault();
            if (omm != null && omm.MeanMotion > 0)
            {
                _issOmm = omm;
                _issOmmFetchedUtc = DateTime.UtcNow;
                LinuxStoragePaths.EnsureDirectories();
                await File.WriteAllTextAsync(IssCachePath, JsonSerializer.Serialize(omm), ct).ConfigureAwait(false);
                return omm;
            }
        }
        catch { }

        return _issOmm;
    }

    public async Task<SpaceWeatherSnapshot?> GetSpaceWeatherAsync(double lat, CancellationToken ct = default)
    {
        if (_spaceWx != null && (DateTime.UtcNow - _spaceWxFetchedUtc) < TimeSpan.FromMinutes(30))
            return _spaceWx;

        try
        {
            using var resp = await _http.GetAsync("https://services.swpc.noaa.gov/products/noaa-planetary-k-index.json", ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) return _spaceWx;
            using var doc = await JsonDocument.ParseAsync(await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false), cancellationToken: ct).ConfigureAwait(false);
            if (doc.RootElement.ValueKind != JsonValueKind.Array || doc.RootElement.GetArrayLength() < 2)
                return _spaceWx;

            var last = doc.RootElement[doc.RootElement.GetArrayLength() - 1];
            if (last.ValueKind != JsonValueKind.Array || last.GetArrayLength() < 2)
                return _spaceWx;

            var timeTag = last[0].GetString() ?? "";
            var kpStr = last[1].ValueKind == JsonValueKind.String ? last[1].GetString() : last[1].GetRawText();
            if (!double.TryParse(kpStr, NumberStyles.Any, CultureInfo.InvariantCulture, out var kp))
                return _spaceWx;

            var storm = kp switch
            {
                >= 9 => "G5 Extreme",
                >= 8 => "G4 Severe",
                >= 7 => "G3 Strong",
                >= 6 => "G2 Moderate",
                >= 5 => "G1 Minor",
                _ => "G0 Quiet"
            };
            var absLat = Math.Abs(lat);
            var outlook = kp >= 7 ? "Aurora possible even at mid-latitudes!"
                : kp >= 5 ? (absLat >= 50 ? "Good aurora odds near northern horizon." : "High-latitude aurora storm active.")
                : "Low geomagnetic activity — steady sky.";

            _spaceWx = new SpaceWeatherSnapshot(kp, storm, outlook, timeTag);
            _spaceWxFetchedUtc = DateTime.UtcNow;
            return _spaceWx;
        }
        catch { return _spaceWx; }
    }

    public async Task<SeeingSnapshot?> GetSeeingAsync(double lat, double lon, CancellationToken ct = default)
    {
        var key = $"{lat:F2},{lon:F2}";
        if (_seeing != null && _seeingLocKey == key && (DateTime.UtcNow - _seeingFetchedUtc) < TimeSpan.FromMinutes(15))
            return _seeing;

        try
        {
            var url = $"https://api.open-meteo.com/v1/forecast?latitude={lat.ToString("F4", CultureInfo.InvariantCulture)}&longitude={lon.ToString("F4", CultureInfo.InvariantCulture)}&current=cloud_cover,visibility,wind_speed_10m,relative_humidity_2m";
            using var resp = await _http.GetAsync(url, ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) return _seeing;
            using var doc = await JsonDocument.ParseAsync(await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false), cancellationToken: ct).ConfigureAwait(false);
            if (!doc.RootElement.TryGetProperty("current", out var cur)) return _seeing;

            int clouds = cur.TryGetProperty("cloud_cover", out var cc) ? (int)Math.Round(cc.GetDouble()) : 0;
            double visKm = cur.TryGetProperty("visibility", out var v) ? v.GetDouble() / 1000.0 : 0;
            double wind = cur.TryGetProperty("wind_speed_10m", out var w) ? w.GetDouble() : 0;
            int hum = cur.TryGetProperty("relative_humidity_2m", out var h) ? (int)Math.Round(h.GetDouble()) : 0;

            var seeing = (clouds <= 15 && wind <= 15 && hum <= 75) ? "Excellent"
                : (clouds <= 35 && wind <= 25) ? "Good"
                : clouds <= 65 ? "Fair"
                : "Poor";

            _seeing = new SeeingSnapshot(clouds, visKm, wind, hum, seeing);
            _seeingLocKey = key;
            _seeingFetchedUtc = DateTime.UtcNow;
            return _seeing;
        }
        catch { return _seeing; }
    }

    public async Task<NasaApodSnapshot?> GetApodAsync(CancellationToken ct = default)
    {
        if (_apod != null && (DateTime.UtcNow - _apodFetchedUtc) < TimeSpan.FromHours(12))
            return _apod;

        if (File.Exists(ApodCachePath) && (DateTime.UtcNow - File.GetLastWriteTimeUtc(ApodCachePath)) < TimeSpan.FromHours(12))
        {
            try
            {
                var cached = JsonSerializer.Deserialize<NasaApodSnapshot>(await File.ReadAllTextAsync(ApodCachePath, ct).ConfigureAwait(false));
                if (cached != null && !string.IsNullOrWhiteSpace(cached.Title))
                {
                    _apod = cached;
                    _apodFetchedUtc = File.GetLastWriteTimeUtc(ApodCachePath);
                    return cached;
                }
            }
            catch { }
        }

        try
        {
            var customKey = LinuxSettingsService.Load().NasaApiKey;
            var apiKey = string.IsNullOrWhiteSpace(customKey) ? "DEMO_KEY" : Uri.EscapeDataString(customKey.Trim());
            var apod = await _http.GetFromJsonAsync<NasaApodSnapshot>($"https://api.nasa.gov/planetary/apod?api_key={apiKey}", ct).ConfigureAwait(false);
            if (apod != null && !string.IsNullOrWhiteSpace(apod.Title))
            {
                _apod = apod;
                _apodFetchedUtc = DateTime.UtcNow;
                LinuxStoragePaths.EnsureDirectories();
                await File.WriteAllTextAsync(ApodCachePath, JsonSerializer.Serialize(apod), ct).ConfigureAwait(false);
                return apod;
            }
        }
        catch { }

        return _apod;
    }

    public async Task<Bitmap?> TryLoadBitmapAsync(string url, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(url) || !url.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            return null;
        try
        {
            var bytes = await _http.GetByteArrayAsync(url, ct).ConfigureAwait(false);
            using var ms = new MemoryStream(bytes);
            return new Bitmap(ms);
        }
        catch { return null; }
    }
}
