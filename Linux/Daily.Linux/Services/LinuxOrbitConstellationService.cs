using Daily.Models;
using Daily.Services.Auth;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Supabase.Postgrest;
using Supabase.Realtime;
using Supabase.Realtime.Models;

namespace Daily.Linux.Services;

public sealed class LinuxOrbitRealtimeBroadcast : BaseBroadcast
{
    [JsonProperty("type")]
    public string Type { get; set; } = "broadcast";
}

/// <summary>
/// Safe Orbit Constellation service for Daily.Linux.
/// IMPORTANT (Section 5.1 Safety Contract):
/// Reads `public.orbit_devices`, reads/writes `public.orbit_drops` (ReturnType.Minimal),
/// and uses Realtime Broadcast on `orbit_remote:{userId}` for commands.
/// NEVER upserts `platform = 'linux'` into `public.orbit_devices` until strict Swift/Kotlin enums ship.
/// </summary>
public sealed class LinuxOrbitConstellationService : IAsyncDisposable
{
    private readonly Supabase.Client _supabase;
    private readonly ISupabaseSessionGuardian _sessionGuardian;
    private readonly LinuxSystemControlService _sysControl;
    private readonly LinuxDBusService _dbus;

    private RealtimeChannel? _channel;
    private RealtimeBroadcast<LinuxOrbitRealtimeBroadcast>? _broadcast;
    private string? _activeUserId;
    private bool _isConnected;
    private readonly HashSet<string> _processedCmdIds = new(StringComparer.OrdinalIgnoreCase);
    private readonly Queue<string> _processedCmdOrder = new();

    public string LocalDeviceKey { get; }
    public string LocalDisplayName { get; }
    public bool IsConnected => _isConnected;
    public IReadOnlyList<OrbitConstellationDevice> FleetDevices { get; private set; } = [];
    public IReadOnlyList<OrbitDropItem> IncomingDrops { get; private set; } = [];
    public string? LastToast { get; private set; }

    public event Action? StateChanged;
    public event Action<string>? NavigateRequested;
    public event Action<string, string>? PrismBeamRequested;
    public event Action? LoreenVeilRequested;

    public LinuxOrbitConstellationService(
        Supabase.Client supabase,
        ISupabaseSessionGuardian sessionGuardian,
        LinuxSystemControlService sysControl,
        LinuxDBusService dbus)
    {
        _supabase = supabase;
        _sessionGuardian = sessionGuardian;
        _sysControl = sysControl;
        _dbus = dbus;

        LocalDisplayName = string.IsNullOrWhiteSpace(Environment.MachineName) ? "Linux Desktop" : Environment.MachineName;

        var settings = LinuxSettingsService.Load();
        if (!string.IsNullOrWhiteSpace(settings.OrbitDeviceKey))
        {
            LocalDeviceKey = settings.OrbitDeviceKey!;
        }
        else
        {
            var hostSlug = new string(LocalDisplayName.ToLowerInvariant().Where(c => char.IsLetterOrDigit(c) || c == '-').ToArray());
            if (string.IsNullOrWhiteSpace(hostSlug)) hostSlug = "desktop";
            var shortId = Guid.NewGuid().ToString("N")[..6];
            LocalDeviceKey = $"linux-{hostSlug}-{shortId}";
            LinuxSettingsService.Update(s => s.OrbitDeviceKey = LocalDeviceKey);
        }
    }

    public async Task StartAsync()
    {
        var userId = _supabase.Auth.CurrentUser?.Id?.ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(userId) || App.IsPausedForPower) return;
        if (_isConnected && _activeUserId == userId) return;

        await StopAsync().ConfigureAwait(false);
        _activeUserId = userId;

        try
        {
            if (await _sessionGuardian.EnsureRealtimeConnectedAsync().ConfigureAwait(false))
            {
                var channel = _supabase.Realtime.Channel($"orbit_remote:{userId}");
                var broadcast = channel.Register<LinuxOrbitRealtimeBroadcast>(broadcastSelf: false, broadcastAck: true);
                broadcast.AddBroadcastEventHandler((sender, msg) =>
                {
                    if (msg != null) _ = HandleIncomingBroadcastAsync(msg);
                });

                await channel.Subscribe().ConfigureAwait(false);
                _channel = channel;
                _broadcast = broadcast;
                _isConnected = true;
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[LinuxOrbit] Realtime connect warning: {ex.Message}");
            _isConnected = false;
        }

        await RefreshFleetAndDropsAsync().ConfigureAwait(false);
        StateChanged?.Invoke();
    }

    public async Task StopAsync()
    {
        _isConnected = false;
        try
        {
            if (_channel != null)
                _channel.Unsubscribe();
        }
        catch { }
        _channel = null;
        _broadcast = null;
        StateChanged?.Invoke();
    }

    public async Task RefreshFleetAndDropsAsync()
    {
        var userId = _supabase.Auth.CurrentUser?.Id;
        if (string.IsNullOrWhiteSpace(userId) || App.IsPausedForPower) return;

        try
        {
            // 1. Read fleet devices (read-only! Linux does NOT upsert into orbit_devices yet)
            var devResp = await _supabase.From<OrbitDeviceRecord>()
                .Where(d => d.UserId == userId && d.IsActive)
                .Order("last_seen_at", Supabase.Postgrest.Constants.Ordering.Descending)
                .Limit(32)
                .Get()
                .ConfigureAwait(false);

            var now = DateTime.UtcNow;
            FleetDevices = devResp.Models
                .Where(r => !string.Equals(r.DeviceKey, LocalDeviceKey, StringComparison.OrdinalIgnoreCase))
                .Select(r => new OrbitConstellationDevice
                {
                    DeviceKey = r.DeviceKey,
                    DisplayName = r.DisplayName,
                    Platform = OrbitDevicePlatformExtensions.FromWireValue(r.Platform),
                    FormFactor = OrbitDeviceFormFactorExtensions.FromWireValue(r.FormFactor),
                    State = OrbitActivityStateExtensions.FromWireValue(r.LastState),
                    BatteryPct = r.LastBatteryPct,
                    BatteryState = OrbitBatteryStateExtensions.FromWireValue(r.LastBatteryState),
                    ActiveModule = r.LastActiveModule,
                    Capabilities = r.Capabilities ?? new OrbitDeviceCapabilities(),
                    LastInteractionMs = new DateTimeOffset(r.LastSeenAt.ToUniversalTime()).ToUnixTimeMilliseconds(),
                    IsLiveConnected = (now - r.LastSeenAt.ToUniversalTime()).TotalMinutes < 10
                })
                .ToList();

            // 2. Read unconsumed, non-expired drops
            var dropResp = await _supabase.From<OrbitDropRecord>()
                .Where(d => d.UserId == userId && !d.IsConsumed)
                .Order("created_at", Supabase.Postgrest.Constants.Ordering.Descending)
                .Limit(40)
                .Get()
                .ConfigureAwait(false);

            IncomingDrops = dropResp.Models
                .Where(d => d.ExpiresAt.ToUniversalTime() > now)
                .Where(d => string.IsNullOrWhiteSpace(d.TargetDeviceKey)
                            || string.Equals(d.TargetDeviceKey, LocalDeviceKey, StringComparison.OrdinalIgnoreCase))
                .Select(d => new OrbitDropItem
                {
                    Id = d.Id ?? Guid.NewGuid().ToString("D"),
                    SourceDeviceKey = d.SourceDeviceKey,
                    SourceDeviceName = d.SourceDeviceName,
                    TargetDeviceKey = d.TargetDeviceKey,
                    DropType = d.DropType,
                    Title = d.Title,
                    Url = d.Url,
                    ContentText = d.ContentText,
                    FileName = d.FileName,
                    FileSize = d.FileSize,
                    MimeType = d.MimeType,
                    StoragePath = d.StoragePath,
                    LanToken = d.LanToken,
                    Transport = d.Transport,
                    CreatedAt = d.CreatedAt
                })
                .ToList();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[LinuxOrbit] Refresh warning: {ex.Message}");
            LastToast = $"Refresh error: {ex.Message}";
        }

        StateChanged?.Invoke();
    }

    public async Task<(bool Ok, string Message)> SendCommandAsync(
        string targetDeviceKey,
        string action,
        Dictionary<string, string>? payload = null)
    {
        if (_broadcast == null || !_isConnected)
            return (false, "Orbit Realtime not connected.");

        var cmd = new OrbitRemoteCommand
        {
            SourceDeviceKey = LocalDeviceKey,
            SourceDeviceName = LocalDisplayName,
            TargetDeviceKey = string.IsNullOrWhiteSpace(targetDeviceKey) ? "all" : targetDeviceKey,
            Action = action,
            Payload = payload ?? new Dictionary<string, string>(),
            IssuedAtMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            TtlMs = 15_000
        };

        try
        {
            var dict = JObject.FromObject(cmd).ToObject<Dictionary<string, object>>() ?? new Dictionary<string, object>();
            var envelope = new LinuxOrbitRealtimeBroadcast
            {
                Type = "broadcast",
                Event = "cmd",
                Payload = dict
            };
            await _broadcast.Send("cmd", envelope).ConfigureAwait(false);
            LastToast = $"Sent '{action}' → {targetDeviceKey}";
            StateChanged?.Invoke();
            return (true, LastToast);
        }
        catch (Exception ex)
        {
            return (false, $"Broadcast error: {ex.Message}");
        }
    }

    public async Task<(bool Ok, string Message)> SendDropAsync(
        string? targetDeviceKey,
        string dropType,
        string? title,
        string? url,
        string? contentText)
    {
        var userId = _supabase.Auth.CurrentUser?.Id;
        if (string.IsNullOrWhiteSpace(userId))
            return (false, "Sign in to send Orbit drops.");

        var id = Guid.NewGuid().ToString("D").ToLowerInvariant();
        var record = new OrbitDropRecord
        {
            Id = id,
            UserId = userId,
            SourceDeviceKey = LocalDeviceKey,
            SourceDeviceName = LocalDisplayName,
            TargetDeviceKey = string.IsNullOrWhiteSpace(targetDeviceKey) || targetDeviceKey == "all" ? null : targetDeviceKey,
            DropType = string.IsNullOrWhiteSpace(dropType) ? "clipboard_text" : dropType,
            Title = string.IsNullOrWhiteSpace(title) ? null : title.Trim(),
            Url = string.IsNullOrWhiteSpace(url) ? null : url.Trim(),
            ContentText = string.IsNullOrWhiteSpace(contentText) ? null : contentText.Trim(),
            Transport = "cloud",
            IsConsumed = false,
            CreatedAt = DateTime.UtcNow,
            ExpiresAt = DateTime.UtcNow.AddHours(24)
        };

        try
        {
            await _supabase.From<OrbitDropRecord>()
                .Insert(record, new QueryOptions { Returning = QueryOptions.ReturnType.Minimal })
                .ConfigureAwait(false);

            // Best-effort instant Realtime notification for awake peers
            if (_isConnected)
            {
                await SendCommandAsync(
                    string.IsNullOrWhiteSpace(targetDeviceKey) ? "all" : targetDeviceKey,
                    "orbit_drop",
                    new Dictionary<string, string>
                    {
                        ["drop_id"] = id,
                        ["drop_type"] = record.DropType,
                        ["title"] = record.Title ?? "",
                        ["url"] = record.Url ?? "",
                        ["text"] = record.ContentText ?? "",
                        ["transport"] = "cloud"
                    }).ConfigureAwait(false);
            }

            LastToast = $"Sent {record.DropType} drop.";
            StateChanged?.Invoke();
            return (true, LastToast);
        }
        catch (Exception ex)
        {
            return (false, $"Drop failed: {ex.Message}");
        }
    }

    public async Task ConsumeDropAsync(string dropId)
    {
        try
        {
            await _supabase.From<OrbitDropRecord>()
                .Where(d => d.Id == dropId)
                .Set(d => d.IsConsumed, true)
                .Update(new QueryOptions { Returning = QueryOptions.ReturnType.Minimal })
                .ConfigureAwait(false);

            IncomingDrops = IncomingDrops.Where(d => d.Id != dropId).ToList();
            StateChanged?.Invoke();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[LinuxOrbit] Consume drop warning: {ex.Message}");
        }
    }

    private async Task HandleIncomingBroadcastAsync(BaseBroadcast msg)
    {
        if (!string.Equals(msg.Event, "cmd", StringComparison.OrdinalIgnoreCase) || msg.Payload == null)
            return;

        OrbitRemoteCommand? cmd;
        try
        {
            cmd = JObject.FromObject(msg.Payload).ToObject<OrbitRemoteCommand>();
        }
        catch { return; }

        if (cmd == null || string.IsNullOrWhiteSpace(cmd.CmdId)) return;
        if (string.Equals(cmd.SourceDeviceKey, LocalDeviceKey, StringComparison.OrdinalIgnoreCase)) return;

        var isForMe = string.IsNullOrWhiteSpace(cmd.TargetDeviceKey)
                      || string.Equals(cmd.TargetDeviceKey, "all", StringComparison.OrdinalIgnoreCase)
                      || string.Equals(cmd.TargetDeviceKey, LocalDeviceKey, StringComparison.OrdinalIgnoreCase);
        if (!isForMe) return;

        // Deduplicate & check TTL
        var ageMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - cmd.IssuedAtMs;
        if (cmd.TtlMs > 0 && ageMs > cmd.TtlMs) return;

        lock (_processedCmdIds)
        {
            if (!_processedCmdIds.Add(cmd.CmdId)) return;
            _processedCmdOrder.Enqueue(cmd.CmdId);
            while (_processedCmdOrder.Count > 200)
                _processedCmdIds.Remove(_processedCmdOrder.Dequeue());
        }

        var action = (cmd.Action ?? "").Trim().ToLowerInvariant();
        switch (action)
        {
            case "media":
            case "media_control":
                cmd.Payload.TryGetValue("op", out var mediaOp);
                await _sysControl.SendMediaCommandAsync(mediaOp ?? "playpause").ConfigureAwait(false);
                break;

            case "volume":
            case "volume_set":
                if (cmd.Payload.TryGetValue("muted", out var m) && m.Equals("toggle", StringComparison.OrdinalIgnoreCase))
                    await _sysControl.ToggleMuteAsync().ConfigureAwait(false);
                else if (cmd.Payload.TryGetValue("level", out var lvl) && int.TryParse(lvl, out var pct))
                    await _sysControl.SetVolumePercentAsync(pct).ConfigureAwait(false);
                else if (cmd.Payload.TryGetValue("delta", out var dlt) && int.TryParse(dlt, out var delta))
                    await _sysControl.AdjustVolumeAsync(delta).ConfigureAwait(false);
                break;

            case "lock":
            case "lock_screen":
                await _sysControl.LockSessionAsync().ConfigureAwait(false);
                break;

            case "find_ring":
            case "find_ping":
                await _sysControl.TriggerFindRingAsync(cmd.SourceDeviceName).ConfigureAwait(false);
                break;

            case "loreen_veil":
                LoreenVeilRequested?.Invoke();
                break;

            case "navigate":
            case "screen_director":
                if (cmd.Payload.TryGetValue("module", out var mod) && !string.IsNullOrWhiteSpace(mod))
                    NavigateRequested?.Invoke(mod);
                break;

            case "prism_beam":
                cmd.Payload.TryGetValue("url", out var beamUrl);
                cmd.Payload.TryGetValue("title", out var beamTitle);
                if (!string.IsNullOrWhiteSpace(beamUrl))
                    PrismBeamRequested?.Invoke(beamUrl, beamTitle ?? beamUrl);
                break;

            case "clipboard":
                cmd.Payload.TryGetValue("text", out var clipText);
                if (!string.IsNullOrWhiteSpace(clipText))
                {
                    await LinuxClipboardHelper.SetTextUtf8Async(null, clipText).ConfigureAwait(false);
                    await _dbus.SendNotificationAsync("Orbit Clipboard", $"Copied snippet from {cmd.SourceDeviceName}").ConfigureAwait(false);
                }
                break;

            case "nudge":
                LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Alert, forcePreview: true);
                await _dbus.SendNotificationAsync($"Nudge from {cmd.SourceDeviceName}", "Check DayOne Daily.").ConfigureAwait(false);
                break;

            case "orbit_drop":
                await RefreshFleetAndDropsAsync().ConfigureAwait(false);
                await _dbus.SendNotificationAsync($"Orbit Drop · {cmd.SourceDeviceName}", cmd.Payload.GetValueOrDefault("title", "New item received")).ConfigureAwait(false);
                break;
        }
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync().ConfigureAwait(false);
    }
}
