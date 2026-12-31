using Supabase.Postgrest.Attributes;
using Supabase.Postgrest.Models;

namespace Daily.Linux.Services;

[Table("paired_watches")]
public sealed class PairedWatchRecord : BaseModel
{
    [PrimaryKey("id", false)]
    [Column("id")]
    public string Id { get; set; } = "";

    [Column("user_id")]
    public string UserId { get; set; } = "";

    [Column("platform")]
    public string Platform { get; set; } = "watchOS";

    [Column("device_name")]
    public string DeviceName { get; set; } = "Smartwatch";

    [Column("paired_at")]
    public DateTime? PairedAt { get; set; }

    [Column("last_token_push")]
    public DateTime? LastTokenPush { get; set; }

    [Column("is_active")]
    public bool IsActive { get; set; } = true;
}

[Table("watch_pairing_codes")]
public sealed class WatchPairingCodeRow : BaseModel
{
    [PrimaryKey("pin_code", false)]
    [Column("pin_code")]
    public string PinCode { get; set; } = "";

    [Column("user_id")]
    public string? UserId { get; set; }

    [Column("access_token")]
    public string? AccessToken { get; set; }

    [Column("refresh_token")]
    public string? RefreshToken { get; set; }

    [Column("claimed")]
    public bool Claimed { get; set; }

    [Column("expires_at")]
    public string? ExpiresAt { get; set; }
}

public sealed record PairedWatchInfo(string Id, string Platform, string DeviceName, DateTime? PairedAt, bool IsActive);

/// <summary>
/// Manages DayOne Orbit smartwatch pairing via Supabase `paired_watches` and `watch_pairing_codes`
/// (matching macOS OrbitWatchService.swift). Never writes Linux into `public.orbit_devices`.
/// </summary>
public sealed class LinuxOrbitWatchService
{
    private readonly Supabase.Client _supabase;

    public List<PairedWatchInfo> PairedWatches { get; private set; } = [];
    public event Action? Changed;

    public LinuxOrbitWatchService(Supabase.Client supabase)
    {
        _supabase = supabase;
    }

    public async Task<List<PairedWatchInfo>> LoadPairedWatchesAsync()
    {
        try
        {
            var user = _supabase.Auth.CurrentUser;
            if (user?.Id == null)
            {
                PairedWatches = [];
                Changed?.Invoke();
                return PairedWatches;
            }

            var resp = await _supabase.From<PairedWatchRecord>()
                .Where(w => w.UserId == user.Id.ToLowerInvariant() && w.IsActive == true)
                .Order("paired_at", Supabase.Postgrest.Constants.Ordering.Descending)
                .Get();

            PairedWatches = resp.Models
                .Select(m => new PairedWatchInfo(m.Id, m.Platform, string.IsNullOrWhiteSpace(m.DeviceName) ? m.Platform : m.DeviceName, m.PairedAt, m.IsActive))
                .ToList();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[LinuxOrbitWatch] Load warning: {ex.Message}");
        }

        Changed?.Invoke();
        return PairedWatches;
    }

    public async Task<(bool Ok, string Message)> PairWatchAsync(string pin, string platform)
    {
        var cleaned = (pin ?? "").Trim();
        if (cleaned.Length != 6 || !cleaned.All(char.IsDigit))
            return (false, "Please enter a valid 6-digit numeric PIN.");

        var user = _supabase.Auth.CurrentUser;
        var session = _supabase.Auth.CurrentSession;
        if (user?.Id == null || session == null)
            return (false, "Sign in to your DayOne account first.");

        try
        {
            var uid = user.Id.ToLowerInvariant();
            var codesResp = await _supabase.From<WatchPairingCodeRow>()
                .Where(c => c.PinCode == cleaned && c.Claimed == false)
                .Get();

            var code = codesResp.Models.FirstOrDefault();
            if (code == null)
                return (false, "Invalid PIN or already claimed.");

            if (!string.IsNullOrWhiteSpace(code.ExpiresAt) &&
                DateTimeOffset.TryParse(code.ExpiresAt, out var exp) &&
                exp < DateTimeOffset.UtcNow)
            {
                return (false, "This PIN has expired. Request a new one on your watch.");
            }

            string watchToken = session.AccessToken ?? "";
            try
            {
                var rpc = await _supabase.Rpc("generate_watch_token", new Dictionary<string, object>());
                var raw = rpc.Content?.Trim('"', ' ', '\n', '\r', '\t');
                if (!string.IsNullOrWhiteSpace(raw))
                    watchToken = raw;
            }
            catch { }

            code.UserId = uid;
            code.AccessToken = watchToken;
            code.RefreshToken = "";
            code.Claimed = true;
            await _supabase.From<WatchPairingCodeRow>()
                .Where(c => c.PinCode == cleaned)
                .Update(code);

            var normPlatform = string.Equals(platform, "wearOS", StringComparison.OrdinalIgnoreCase) ? "wearOS" : "watchOS";
            var devName = normPlatform == "wearOS" ? "Wear OS Watch" : "Apple Watch";
            var record = new PairedWatchRecord
            {
                Id = Guid.NewGuid().ToString("D").ToLowerInvariant(),
                UserId = uid,
                Platform = normPlatform,
                DeviceName = devName,
                PairedAt = DateTime.UtcNow,
                LastTokenPush = DateTime.UtcNow,
                IsActive = true
            };
            await _supabase.From<PairedWatchRecord>().Insert(record);

            await LoadPairedWatchesAsync();
            return (true, $"{devName} linked successfully!");
        }
        catch (Exception ex)
        {
            return (false, $"Pairing error: {ex.Message}");
        }
    }

    public async Task<(bool Ok, string Message)> UnpairWatchAsync(string id)
    {
        try
        {
            await _supabase.From<PairedWatchRecord>()
                .Where(w => w.Id == id)
                .Delete();
            await LoadPairedWatchesAsync();
            return (true, "Smartwatch unpaired.");
        }
        catch (Exception ex)
        {
            return (false, $"Unpair warning: {ex.Message}");
        }
    }
}
