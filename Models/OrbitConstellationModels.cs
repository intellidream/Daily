using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Supabase.Postgrest.Attributes;
using Supabase.Postgrest.Models;

namespace Daily.Models;

public enum OrbitDevicePlatform
{
    Ios,
    Android,
    Macos,
    Windows,
    Watchos,
    Wearos,
    Linux
}

public static class OrbitDevicePlatformExtensions
{
    public static string ToWireValue(this OrbitDevicePlatform platform) => platform switch
    {
        OrbitDevicePlatform.Ios => "ios",
        OrbitDevicePlatform.Android => "android",
        OrbitDevicePlatform.Macos => "macos",
        OrbitDevicePlatform.Windows => "windows",
        OrbitDevicePlatform.Watchos => "watchos",
        OrbitDevicePlatform.Wearos => "wearos",
        OrbitDevicePlatform.Linux => "linux",
        _ => "windows"
    };

    public static OrbitDevicePlatform FromWireValue(string? raw) => (raw ?? string.Empty).Trim().ToLowerInvariant() switch
    {
        "ios" => OrbitDevicePlatform.Ios,
        "android" => OrbitDevicePlatform.Android,
        "macos" => OrbitDevicePlatform.Macos,
        "windows" => OrbitDevicePlatform.Windows,
        "watchos" => OrbitDevicePlatform.Watchos,
        "wearos" => OrbitDevicePlatform.Wearos,
        "linux" => OrbitDevicePlatform.Linux,
        _ => OrbitDevicePlatform.Windows
    };

    public static string FluentGlyph(this OrbitDevicePlatform platform) => platform switch
    {
        OrbitDevicePlatform.Ios or OrbitDevicePlatform.Android => "\uE8EA",
        OrbitDevicePlatform.Macos => "\uE7F8",
        OrbitDevicePlatform.Windows => "\uE7F4",
        OrbitDevicePlatform.Watchos or OrbitDevicePlatform.Wearos => "\uE916",
        OrbitDevicePlatform.Linux => "\uE756",
        _ => "\uE7F4"
    };
}

public enum OrbitDeviceFormFactor
{
    Phone,
    Foldable,
    Desktop,
    Watch
}

public static class OrbitDeviceFormFactorExtensions
{
    public static string ToWireValue(this OrbitDeviceFormFactor ff) => ff switch
    {
        OrbitDeviceFormFactor.Phone => "phone",
        OrbitDeviceFormFactor.Foldable => "foldable",
        OrbitDeviceFormFactor.Desktop => "desktop",
        OrbitDeviceFormFactor.Watch => "watch",
        _ => "desktop"
    };

    public static OrbitDeviceFormFactor FromWireValue(string? raw) => (raw ?? string.Empty).Trim().ToLowerInvariant() switch
    {
        "phone" => OrbitDeviceFormFactor.Phone,
        "foldable" => OrbitDeviceFormFactor.Foldable,
        "watch" => OrbitDeviceFormFactor.Watch,
        _ => OrbitDeviceFormFactor.Desktop
    };
}

public enum OrbitActivityState
{
    Active,
    Idle,
    Locked,
    Background,
    Offline
}

public static class OrbitActivityStateExtensions
{
    public static string ToWireValue(this OrbitActivityState state) => state switch
    {
        OrbitActivityState.Active => "active",
        OrbitActivityState.Idle => "idle",
        OrbitActivityState.Locked => "locked",
        OrbitActivityState.Background => "background",
        _ => "offline"
    };

    public static OrbitActivityState FromWireValue(string? raw) => (raw ?? string.Empty).Trim().ToLowerInvariant() switch
    {
        "active" => OrbitActivityState.Active,
        "idle" => OrbitActivityState.Idle,
        "locked" => OrbitActivityState.Locked,
        "background" => OrbitActivityState.Background,
        _ => OrbitActivityState.Offline
    };

    public static string DisplayLabel(this OrbitActivityState state) => state switch
    {
        OrbitActivityState.Active => "Active",
        OrbitActivityState.Idle => "Idle",
        OrbitActivityState.Locked => "Locked",
        OrbitActivityState.Background => "Standby",
        _ => "Offline"
    };
}

public enum OrbitBatteryState
{
    Charging,
    Full,
    Unplugged,
    Unknown
}

public static class OrbitBatteryStateExtensions
{
    public static string ToWireValue(this OrbitBatteryState state) => state switch
    {
        OrbitBatteryState.Charging => "charging",
        OrbitBatteryState.Full => "full",
        OrbitBatteryState.Unplugged => "unplugged",
        _ => "unknown"
    };

    public static OrbitBatteryState FromWireValue(string? raw) => (raw ?? string.Empty).Trim().ToLowerInvariant() switch
    {
        "charging" => OrbitBatteryState.Charging,
        "full" => OrbitBatteryState.Full,
        "unplugged" => OrbitBatteryState.Unplugged,
        _ => OrbitBatteryState.Unknown
    };
}

public sealed class OrbitDeviceCapabilities
{
    [JsonProperty("can_beam")]
    public bool CanBeam { get; set; } = true;

    [JsonProperty("can_clipboard")]
    public bool CanClipboard { get; set; } = true;

    [JsonProperty("can_screen_director")]
    public bool CanScreenDirector { get; set; } = true;

    [JsonProperty("can_loreen_veil")]
    public bool CanLoreenVeil { get; set; } = true;

    [JsonProperty("can_volume")]
    public bool CanVolume { get; set; }

    [JsonProperty("can_lock")]
    public bool CanLock { get; set; }

    [JsonProperty("can_find_ring")]
    public bool CanFindRing { get; set; } = true;

    [JsonProperty("can_media")]
    public bool CanMedia { get; set; }

    [JsonProperty("can_slides")]
    public bool CanSlides { get; set; }

    [JsonProperty("can_ai_offload")]
    public bool CanAiOffload { get; set; }

    [JsonProperty("can_camera_shutter")]
    public bool CanCameraShutter { get; set; }

    [JsonProperty("loreen_veil_active")]
    public bool LoreenVeilActive { get; set; }

    [JsonProperty("volume_pct")]
    public int? VolumePct { get; set; }

    [JsonProperty("is_muted")]
    public bool? IsMuted { get; set; }

    [JsonProperty("can_torch")]
    public bool CanTorch { get; set; }

    [JsonProperty("torch_on")]
    public bool? TorchOn { get; set; }

    [JsonProperty("can_nudge")]
    public bool CanNudge { get; set; } = true;

    [JsonProperty("can_shortcuts")]
    public bool CanShortcuts { get; set; }

    [JsonProperty("can_watch_director")]
    public bool CanWatchDirector { get; set; }
}

public sealed class OrbitHandoffContext
{
    [JsonProperty("type")]
    public string Type { get; set; } = "prism_tab";

    [JsonProperty("title")]
    public string Title { get; set; } = string.Empty;

    [JsonProperty("url")]
    public string? Url { get; set; }
}

public sealed class OrbitNowPlaying
{
    [JsonProperty("title")]
    public string Title { get; set; } = string.Empty;

    [JsonProperty("artist")]
    public string? Artist { get; set; }

    [JsonProperty("app")]
    public string? App { get; set; }

    [JsonProperty("status")]
    public string Status { get; set; } = "playing"; // "playing" | "paused"

    [JsonProperty("updated_at_ms")]
    public long UpdatedAtMs { get; set; } = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    [JsonIgnore]
    public bool IsPlaying => string.Equals(Status, "playing", StringComparison.OrdinalIgnoreCase);

    [JsonIgnore]
    public bool HasContent => !string.IsNullOrWhiteSpace(Title);

    [JsonIgnore]
    public string DisplayLine => !string.IsNullOrWhiteSpace(Artist)
        ? $"{Title.Trim()} — {Artist!.Trim()}"
        : Title.Trim();
}

public sealed class OrbitPresencePayload
{
    [JsonProperty("device_key")]
    public string DeviceKey { get; set; } = string.Empty;

    [JsonProperty("display_name")]
    public string DisplayName { get; set; } = "Orbit Device";

    [JsonProperty("platform")]
    public string Platform { get; set; } = "windows";

    [JsonProperty("form_factor")]
    public string FormFactor { get; set; } = "desktop";

    [JsonProperty("state")]
    public string State { get; set; } = "active";

    [JsonProperty("battery_pct")]
    public int? BatteryPct { get; set; }

    [JsonProperty("battery_state")]
    public string BatteryState { get; set; } = "unknown";

    [JsonProperty("active_module")]
    public string? ActiveModule { get; set; }

    [JsonProperty("handoff")]
    public OrbitHandoffContext? Handoff { get; set; }

    [JsonProperty("now_playing", NullValueHandling = NullValueHandling.Ignore)]
    public OrbitNowPlaying? NowPlaying { get; set; }

    [JsonProperty("loreen_veil")]
    public bool LoreenVeil { get; set; }

    [JsonProperty("last_interaction_ms")]
    public long LastInteractionMs { get; set; }

    [JsonProperty("capabilities")]
    public OrbitDeviceCapabilities Capabilities { get; set; } = new();
}

[Table("orbit_devices")]
public class OrbitDeviceRecord : BaseModel
{
    [PrimaryKey("id", false)]
    [Column("id")]
    public string? Id { get; set; }

    [Column("user_id")]
    public string UserId { get; set; } = string.Empty;

    [Column("device_key")]
    public string DeviceKey { get; set; } = string.Empty;

    [Column("display_name")]
    public string DisplayName { get; set; } = string.Empty;

    [Column("platform")]
    public string Platform { get; set; } = "windows";

    [Column("form_factor")]
    public string FormFactor { get; set; } = "desktop";

    [Column("capabilities")]
    public OrbitDeviceCapabilities Capabilities { get; set; } = new();

    [Column("last_battery_pct")]
    public int? LastBatteryPct { get; set; }

    [Column("last_battery_state")]
    public string? LastBatteryState { get; set; }

    [Column("last_state")]
    public string LastState { get; set; } = "offline";

    [Column("last_active_module")]
    public string? LastActiveModule { get; set; }

    [Column("last_seen_at")]
    public DateTime LastSeenAt { get; set; } = DateTime.UtcNow;

    [Column("is_active")]
    public bool IsActive { get; set; } = true;
}

[Table("orbit_drops")]
public class OrbitDropRecord : BaseModel
{
    [PrimaryKey("id", false)]
    [Column("id")]
    public string? Id { get; set; }

    [Column("user_id")]
    public string UserId { get; set; } = string.Empty;

    [Column("source_device_key")]
    public string SourceDeviceKey { get; set; } = string.Empty;

    [Column("source_device_name")]
    public string SourceDeviceName { get; set; } = string.Empty;

    [Column("target_device_key")]
    public string? TargetDeviceKey { get; set; }

    [Column("drop_type")]
    public string DropType { get; set; } = "clipboard_text";

    [Column("title")]
    public string? Title { get; set; }

    [Column("url")]
    public string? Url { get; set; }

    [Column("content_text")]
    public string? ContentText { get; set; }

    [Column("file_name")]
    public string? FileName { get; set; }

    [Column("file_size")]
    public long? FileSize { get; set; }

    [Column("mime_type")]
    public string? MimeType { get; set; }

    [Column("storage_path")]
    public string? StoragePath { get; set; }

    [Column("lan_token")]
    public string? LanToken { get; set; }

    [Column("transport")]
    public string Transport { get; set; } = "cloud";

    [Column("is_consumed")]
    public bool IsConsumed { get; set; }

    [Column("created_at")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    [Column("expires_at")]
    public DateTime ExpiresAt { get; set; } = DateTime.UtcNow.AddHours(24);
}

public sealed class OrbitDropItem
{
    public string Id { get; set; } = Guid.NewGuid().ToString("D").ToLowerInvariant();
    public string SourceDeviceKey { get; set; } = string.Empty;
    public string SourceDeviceName { get; set; } = string.Empty;
    public string? TargetDeviceKey { get; set; }
    public string DropType { get; set; } = "clipboard_text";
    public string? Title { get; set; }
    public string? Url { get; set; }
    public string? ContentText { get; set; }
    public string? FileName { get; set; }
    public long? FileSize { get; set; }
    public string? MimeType { get; set; }
    public string? StoragePath { get; set; }
    public string? LanToken { get; set; }
    public string? Transport { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public string DisplayTypeLabel => DropType switch
    {
        "prism_beam" => "Prism Beam",
        "link" => "Link Drop",
        "quick_note" => "Quick Note",
        "file" => "File Drop",
        _ => "Clipboard Drop"
    };

    public string FormattedFileSize
    {
        get
        {
            if (FileSize is not long bytes || bytes <= 0) return "0 B";
            if (bytes >= 1024L * 1024L * 1024L) return $"{bytes / (1024.0 * 1024.0 * 1024.0):F1} GB";
            if (bytes >= 1024L * 1024L) return $"{bytes / (1024.0 * 1024.0):F1} MB";
            if (bytes >= 1024L) return $"{bytes / 1024L} KB";
            return $"{bytes} B";
        }
    }

    public string DisplayPreview
    {
        get
        {
            var generic = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "Quick Drop", "Shared Link", "Watch Link", "Watch Drop",
                "Clipboard Drop", "Clipboard", "Clipboard Link", "Clipboard Text"
            };
            if (string.Equals(DropType, "file", StringComparison.OrdinalIgnoreCase))
            {
                string name = !string.IsNullOrWhiteSpace(FileName) ? FileName.Trim() : (!string.IsNullOrWhiteSpace(Title) ? Title.Trim() : "File");
                string sizePart = (FileSize ?? 0) > 0 ? $" · {FormattedFileSize}" : string.Empty;
                string viaPart = Transport switch
                {
                    "lan" => " · LAN",
                    "cloud" => " · Cloud",
                    _ => string.Empty
                };
                return $"{name}{sizePart}{viaPart}";
            }
            if (string.Equals(DropType, "link", StringComparison.OrdinalIgnoreCase)
                || string.Equals(DropType, "prism_beam", StringComparison.OrdinalIgnoreCase))
            {
                string? t = Title?.Trim();
                string? u = Url?.Trim();
                if (!string.IsNullOrWhiteSpace(t) && !generic.Contains(t) && !string.IsNullOrWhiteSpace(u) && !string.Equals(t, u, StringComparison.Ordinal))
                    return $"{t} · {u}";
                if (!string.IsNullOrWhiteSpace(u)) return u;
                if (!string.IsNullOrWhiteSpace(ContentText)) return ContentText.Trim();
                return t ?? string.Empty;
            }
            if (!string.IsNullOrWhiteSpace(ContentText)) return ContentText.Trim();
            if (!string.IsNullOrWhiteSpace(Url)) return Url.Trim();
            return Title?.Trim() ?? string.Empty;
        }
    }

    public string NotificationTitle => $"{(string.Equals(DropType, "file", StringComparison.OrdinalIgnoreCase) ? "File" : DisplayTypeLabel)} · {SourceDeviceName}";

    public string NotificationBody
    {
        get
        {
            string body = DisplayPreview.Trim();
            if (string.IsNullOrEmpty(body)) return $"New item from {SourceDeviceName}";
            return body.Length > 240 ? body[..239] + "…" : body;
        }
    }
}

public sealed class OrbitConstellationDevice
{
    public string DeviceKey { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public OrbitDevicePlatform Platform { get; set; }
    public OrbitDeviceFormFactor FormFactor { get; set; }
    public OrbitActivityState State { get; set; }
    public int? BatteryPct { get; set; }
    public OrbitBatteryState BatteryState { get; set; }
    public string? ActiveModule { get; set; }
    public OrbitHandoffContext? Handoff { get; set; }
    public OrbitNowPlaying? NowPlaying { get; set; }
    public bool LoreenVeil { get; set; }
    public long LastInteractionMs { get; set; }
    public OrbitDeviceCapabilities Capabilities { get; set; } = new();
    public bool IsLocalDevice { get; set; }
    public bool IsLiveConnected { get; set; }

    public bool IsOnline => IsLiveConnected && State != OrbitActivityState.Offline;
}

public sealed class OrbitRemoteCommand
{
    [JsonProperty("cmd_id")]
    public string CmdId { get; set; } = Guid.NewGuid().ToString("D").ToLowerInvariant();

    [JsonProperty("source_device_key")]
    public string SourceDeviceKey { get; set; } = string.Empty;

    [JsonProperty("source_device_name")]
    public string SourceDeviceName { get; set; } = string.Empty;

    [JsonProperty("target_device_key")]
    public string TargetDeviceKey { get; set; } = "all";

    [JsonProperty("action")]
    public string Action { get; set; } = string.Empty;

    [JsonProperty("payload")]
    public Dictionary<string, string> Payload { get; set; } = new();

    [JsonProperty("issued_at_ms")]
    public long IssuedAtMs { get; set; } = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    [JsonProperty("ttl_ms")]
    public long TtlMs { get; set; } = 15_000;
}

public sealed class OrbitCommandAck
{
    [JsonProperty("cmd_id")]
    public string CmdId { get; set; } = string.Empty;

    [JsonProperty("device_key")]
    public string DeviceKey { get; set; } = string.Empty;

    [JsonProperty("device_name")]
    public string DeviceName { get; set; } = string.Empty;

    [JsonProperty("ok")]
    public bool Ok { get; set; }

    [JsonProperty("message")]
    public string Message { get; set; } = string.Empty;
}

public sealed class OrbitCameraShareInvite
{
    public string SessionId { get; set; } = string.Empty;
    public string CameraToken { get; set; } = string.Empty;
    public string SourceDeviceKey { get; set; } = string.Empty;
    public string SourceDeviceName { get; set; } = string.Empty;
    public OrbitDevicePlatform SourcePlatform { get; set; } = OrbitDevicePlatform.Ios;
    public string Facing { get; set; } = "back";
    public List<double> AvailableZooms { get; set; } = new() { 1.0, 2.0 };
    public DateTime ReceivedAtUtc { get; set; } = DateTime.UtcNow;
}

public sealed class OrbitCameraStreamSession
{
    public string SessionId { get; set; } = string.Empty;
    public string CameraToken { get; set; } = string.Empty;
    public string DeviceKey { get; set; } = string.Empty;
    public string DeviceName { get; set; } = string.Empty;
    public OrbitDevicePlatform Platform { get; set; } = OrbitDevicePlatform.Ios;
    public string Facing { get; set; } = "back";
    public double Zoom { get; set; } = 1.0;
    public List<double> AvailableZooms { get; set; } = new() { 1.0, 2.0 };
    public bool TorchOn { get; set; }
    public bool IsRecording { get; set; }
    public long? RecStartedAtMs { get; set; }
    public int Fps { get; set; }
    public bool IsConnected { get; set; }
    public string StatusText { get; set; } = "Connecting LAN...";
}

public sealed class OrbitCameraShareControlRequest
{
    public string Id { get; set; } = Guid.NewGuid().ToString("D").ToLowerInvariant();
    public string SessionId { get; set; } = string.Empty;
    public string SourceDeviceKey { get; set; } = string.Empty;
    public string SourceDeviceName { get; set; } = string.Empty;
    public string Cmd { get; set; } = string.Empty;
    public string? Value { get; set; }
    public long? SyncTsMs { get; set; }
}

public static class OrbitConstellationEngine
{
    public static bool ShouldProcessCommand(
        OrbitRemoteCommand command,
        string localDeviceKey,
        long nowMs,
        ISet<string> processedCmdIds)
    {
        if (command.SourceDeviceKey == localDeviceKey) return false;
        if (command.TargetDeviceKey != "all" && command.TargetDeviceKey != localDeviceKey) return false;
        if (processedCmdIds.Contains(command.CmdId)) return false;
        long ageMs = nowMs - command.IssuedAtMs;
        if (ageMs > command.TtlMs || ageMs < -60_000) return false;
        return true;
    }

    public static List<OrbitConstellationDevice> MergeFleet(
        IEnumerable<OrbitDeviceRecord> dbRecords,
        IDictionary<string, OrbitPresencePayload> livePresences,
        string localDeviceKey)
    {
        var merged = new Dictionary<string, OrbitConstellationDevice>(StringComparer.OrdinalIgnoreCase);

        foreach (var record in dbRecords)
        {
            if (!record.IsActive) continue;
            merged[record.DeviceKey] = new OrbitConstellationDevice
            {
                DeviceKey = record.DeviceKey,
                DisplayName = record.DisplayName,
                Platform = OrbitDevicePlatformExtensions.FromWireValue(record.Platform),
                FormFactor = OrbitDeviceFormFactorExtensions.FromWireValue(record.FormFactor),
                State = record.DeviceKey == localDeviceKey ? OrbitActivityState.Active : OrbitActivityState.Offline,
                BatteryPct = record.LastBatteryPct,
                BatteryState = OrbitBatteryStateExtensions.FromWireValue(record.LastBatteryState),
                ActiveModule = record.LastActiveModule,
                Handoff = null,
                NowPlaying = null,
                LoreenVeil = record.Capabilities?.LoreenVeilActive ?? false,
                LastInteractionMs = new DateTimeOffset(DateTime.SpecifyKind(record.LastSeenAt, DateTimeKind.Utc)).ToUnixTimeMilliseconds(),
                Capabilities = record.Capabilities ?? new OrbitDeviceCapabilities(),
                IsLocalDevice = record.DeviceKey == localDeviceKey,
                IsLiveConnected = false
            };
        }

        foreach (var kvp in livePresences)
        {
            var p = kvp.Value;
            string key = string.IsNullOrWhiteSpace(p.DeviceKey) ? kvp.Key : p.DeviceKey;
            merged[key] = new OrbitConstellationDevice
            {
                DeviceKey = key,
                DisplayName = p.DisplayName,
                Platform = OrbitDevicePlatformExtensions.FromWireValue(p.Platform),
                FormFactor = OrbitDeviceFormFactorExtensions.FromWireValue(p.FormFactor),
                State = OrbitActivityStateExtensions.FromWireValue(p.State),
                BatteryPct = p.BatteryPct,
                BatteryState = OrbitBatteryStateExtensions.FromWireValue(p.BatteryState),
                ActiveModule = p.ActiveModule,
                Handoff = p.Handoff,
                NowPlaying = p.NowPlaying,
                LoreenVeil = p.LoreenVeil,
                LastInteractionMs = p.LastInteractionMs,
                Capabilities = p.Capabilities ?? new OrbitDeviceCapabilities(),
                IsLocalDevice = key == localDeviceKey,
                IsLiveConnected = true
            };
        }

        return merged.Values
            .OrderByDescending(d => d.IsLocalDevice)
            .ThenByDescending(d => d.IsOnline)
            .ThenByDescending(d => d.State == OrbitActivityState.Active)
            .ThenByDescending(d => d.LastInteractionMs)
            .ToList();
    }

    public static OrbitConstellationDevice? SelectHandoffCandidate(
        IEnumerable<OrbitConstellationDevice> devices,
        string localDeviceKey)
    {
        return devices
            .Where(d => !string.Equals(d.DeviceKey, localDeviceKey, StringComparison.OrdinalIgnoreCase)
                        && d.IsOnline
                        && d.Handoff != null
                        && !string.IsNullOrWhiteSpace(d.Handoff.Title))
            .OrderByDescending(d => d.LastInteractionMs)
            .FirstOrDefault();
    }

    public static OrbitConstellationDevice? SelectActiveMediaDevice(
        IEnumerable<OrbitConstellationDevice> devices,
        string? preferredDeviceKey = null)
    {
        var active = devices
            .Where(d => d.IsOnline && d.NowPlaying?.HasContent == true)
            .ToList();
        if (active.Count == 0) return null;

        if (!string.IsNullOrWhiteSpace(preferredDeviceKey))
        {
            var preferred = active.FirstOrDefault(d => string.Equals(d.DeviceKey, preferredDeviceKey, StringComparison.OrdinalIgnoreCase));
            if (preferred != null) return preferred;
        }

        return active
            .OrderByDescending(d => d.NowPlaying!.IsPlaying)
            .ThenByDescending(d => d.NowPlaying!.UpdatedAtMs)
            .ThenByDescending(d => d.IsLocalDevice)
            .FirstOrDefault();
    }

    public static string ComputeLanAuthToken(string userId)
    {
        string input = $"{(userId ?? string.Empty).Trim().ToLowerInvariant()}:orbit-lan-v1";
        byte[] hash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(input));
        return Convert.ToHexString(hash).ToLowerInvariant()[..32];
    }

    public static string CameraFeedSlug(string displayName)
    {
        if (string.IsNullOrWhiteSpace(displayName)) return "cam";
        string decomposed = displayName.Normalize(System.Text.NormalizationForm.FormD);
        var sb = new System.Text.StringBuilder(24);
        bool prevDash = false;
        foreach (char ch in decomposed)
        {
            var cat = System.Globalization.CharUnicodeInfo.GetUnicodeCategory(ch);
            if (cat == System.Globalization.UnicodeCategory.NonSpacingMark) continue;
            char lower = char.ToLowerInvariant(ch);
            if ((lower >= 'a' && lower <= 'z') || (lower >= '0' && lower <= '9'))
            {
                sb.Append(lower);
                prevDash = false;
            }
            else if (sb.Length > 0 && !prevDash)
            {
                sb.Append('-');
                prevDash = true;
            }
            if (sb.Length >= 24) break;
        }
        string slug = sb.ToString().TrimEnd('-');
        return string.IsNullOrEmpty(slug) ? "cam" : slug;
    }

    public static List<double> ParseZoomOptions(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return new List<double> { 1.0, 2.0 };
        var list = raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : -1.0)
            .Where(d => d >= 0.4 && d <= 10.0)
            .ToList();
        return list.Count > 0 ? list : new List<double> { 1.0 };
    }

    public static string FormatZoomLabel(double factor)
    {
        double rounded = Math.Round(factor * 10.0) / 10.0;
        if (Math.Abs(rounded - Math.Round(rounded)) < 0.05)
        {
            return $"{(int)Math.Round(rounded)}x";
        }
        return $"{rounded.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)}x";
    }
}
