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

public sealed class LinuxOrbitRealtimePresence : BasePresence
{
    [JsonProperty("device_key")]
    public string DeviceKey { get; set; } = string.Empty;

    [JsonProperty("display_name")]
    public string DisplayName { get; set; } = "Linux Desktop";

    [JsonProperty("platform")]
    public string Platform { get; set; } = "linux";

    [JsonProperty("form_factor")]
    public string FormFactor { get; set; } = "desktop";

    [JsonProperty("state")]
    public string State { get; set; } = "active";

    [JsonProperty("battery_pct")]
    public int? BatteryPct { get; set; }

    [JsonProperty("battery_state")]
    public string BatteryState { get; set; } = "unknown";

    [JsonProperty("active_module")]
    public string? ActiveModule { get; set; } = "dashboard";

    [JsonProperty("loreen_veil")]
    public bool LoreenVeil { get; set; }

    [JsonProperty("last_interaction_ms")]
    public long LastInteractionMs { get; set; }

    [JsonProperty("capabilities")]
    public OrbitDeviceCapabilities Capabilities { get; set; } = new();
}

/// <summary>
/// Live Orbit Constellation service for Daily.Linux.
/// Upserts `platform = 'linux'` into `public.orbit_devices` (throttled, ReturnType.Minimal),
/// tracks Realtime Presence and Broadcast commands on `orbit_remote:{userId}`,
/// and reads/writes `public.orbit_drops` (ReturnType.Minimal).
/// </summary>
public sealed class LinuxOrbitConstellationService : IAsyncDisposable
{
    private readonly Supabase.Client _supabase;
    private readonly ISupabaseSessionGuardian _sessionGuardian;
    private readonly LinuxSystemControlService _sysControl;
    private readonly LinuxDBusService _dbus;

    private RealtimeChannel? _channel;
    private RealtimeBroadcast<LinuxOrbitRealtimeBroadcast>? _broadcast;
    private RealtimePresence<LinuxOrbitRealtimePresence>? _presence;
    private Timer? _heartbeatTimer;
    private string? _activeUserId;
    private string _activeModule = "dashboard";
    private bool _loreenVeilActive;
    private DateTime _lastDbUpsertUtc = DateTime.MinValue;
    private string _lastDbSig = string.Empty;
    private bool _isConnected;
    private readonly SemaphoreSlim _startLock = new(1, 1);
    private readonly object _fleetLock = new();
    private List<OrbitDeviceRecord> _dbRecords = [];
    private readonly Dictionary<string, OrbitPresencePayload> _livePresences = new(StringComparer.OrdinalIgnoreCase);
    private DateTime _lastPresenceTriggeredRefreshUtc = DateTime.MinValue;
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
    public event Action<bool?>? LoreenVeilSetRequested;
    public event Action<string, string, int, string>? CameraOfferReceived;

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

        await _startLock.WaitAsync().ConfigureAwait(false);
        try
        {
            userId = _supabase.Auth.CurrentUser?.Id?.ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(userId) || App.IsPausedForPower) return;
            if (_isConnected && _activeUserId == userId) return;

            await StopInternalAsync().ConfigureAwait(false);
            _activeUserId = userId;

            try
            {
                if (await _sessionGuardian.EnsureRealtimeConnectedAsync().ConfigureAwait(false))
                {
                    var channelName = $"orbit_remote:{userId}";
                    var existing = _supabase.Realtime.Subscriptions.Values
                        .FirstOrDefault(c => string.Equals(c.Topic, $"realtime:{channelName}", StringComparison.OrdinalIgnoreCase));
                    if (existing != null)
                    {
                        try { existing.Unsubscribe(); } catch { }
                        try { _supabase.Realtime.Remove(existing); } catch { }
                    }

                    var channel = _supabase.Realtime.Channel(channelName);
                    var broadcast = channel.Register<LinuxOrbitRealtimeBroadcast>(broadcastSelf: false, broadcastAck: true);
                    broadcast.AddBroadcastEventHandler((sender, msg) =>
                    {
                        if (msg != null) _ = HandleIncomingBroadcastAsync(msg);
                    });

                    // Live Realtime Presence tracker + observer (WinUI-parity merge)
                    try
                    {
                        var presence = channel.Register<LinuxOrbitRealtimePresence>(LocalDeviceKey);
                        _presence = presence;
                        void SyncPresence()
                        {
                            bool shouldRefreshDb = false;
                            try
                            {
                                var state = presence.CurrentState;
                                if (state == null) return;

                                lock (_fleetLock)
                                {
                                    var seenKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                                    foreach (var kvp in state)
                                    {
                                        var first = kvp.Value?.FirstOrDefault();
                                        if (first == null) continue;
                                        var key = string.IsNullOrWhiteSpace(first.DeviceKey) ? kvp.Key : first.DeviceKey;
                                        if (string.IsNullOrWhiteSpace(key)) continue;
                                        seenKeys.Add(key);
                                        _livePresences[key] = MapToWirePayload(first);

                                        if (!string.Equals(key, LocalDeviceKey, StringComparison.OrdinalIgnoreCase)
                                            && !_dbRecords.Any(r => string.Equals(r.DeviceKey, key, StringComparison.OrdinalIgnoreCase))
                                            && (DateTime.UtcNow - _lastPresenceTriggeredRefreshUtc).TotalSeconds >= 5)
                                        {
                                            shouldRefreshDb = true;
                                            _lastPresenceTriggeredRefreshUtc = DateTime.UtcNow;
                                        }
                                    }

                                    var toRemove = _livePresences.Keys
                                        .Where(k => !seenKeys.Contains(k) && !string.Equals(k, LocalDeviceKey, StringComparison.OrdinalIgnoreCase))
                                        .ToList();
                                    foreach (var k in toRemove) _livePresences.Remove(k);
                                }

                                RebuildMergedFleet();
                                if (shouldRefreshDb)
                                    _ = RefreshFleetAndDropsAsync();
                            }
                            catch { }
                        }
                        presence.AddPresenceEventHandler(Supabase.Realtime.Interfaces.IRealtimePresence.EventType.Sync, (_, _) => SyncPresence());
                        presence.AddPresenceEventHandler(Supabase.Realtime.Interfaces.IRealtimePresence.EventType.Join, (_, _) => SyncPresence());
                        presence.AddPresenceEventHandler(Supabase.Realtime.Interfaces.IRealtimePresence.EventType.Leave, (_, _) => SyncPresence());
                    }
                    catch { }

                    await channel.Subscribe().ConfigureAwait(false);
                    _channel = channel;
                    _broadcast = broadcast;
                    _isConnected = true;

                    await PublishPresenceNowAsync().ConfigureAwait(false);
                }
                else
                {
                    Console.Error.WriteLine("[LinuxOrbit] EnsureRealtimeConnectedAsync returned false; staying on REST until next retry.");
                    _isConnected = false;
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[LinuxOrbit] Realtime connect warning: {ex.Message}");
                _isConnected = false;
            }

            await UpsertLocalDeviceAsync(force: true).ConfigureAwait(false);
            StartHeartbeatTimer();
            await RefreshFleetAndDropsAsync().ConfigureAwait(false);
            StateChanged?.Invoke();
        }
        finally
        {
            _startLock.Release();
        }
    }

    public void SetActiveModule(string module)
    {
        var normalized = string.IsNullOrWhiteSpace(module) ? "dashboard" : module.Trim().ToLowerInvariant();
        if (string.Equals(_activeModule, normalized, StringComparison.Ordinal)) return;
        _activeModule = normalized;
        if (_isConnected && !App.IsPausedForPower)
        {
            _ = PublishPresenceNowAsync();
            _ = UpsertLocalDeviceAsync(force: false);
        }
    }

    public void SetLoreenVeilState(bool active)
    {
        if (_loreenVeilActive == active) return;
        _loreenVeilActive = active;
        if (_isConnected && !App.IsPausedForPower)
        {
            _ = PublishPresenceNowAsync();
            _ = UpsertLocalDeviceAsync(force: false);
        }
    }

    private void StartHeartbeatTimer()
    {
        _heartbeatTimer?.Dispose();
        _heartbeatTimer = new Timer(_ =>
        {
            if (App.IsPausedForPower) return;
            _ = Task.Run(async () =>
            {
                if (!_isConnected)
                {
                    await StartAsync().ConfigureAwait(false);
                    return;
                }
                await PublishPresenceNowAsync().ConfigureAwait(false);
                await UpsertLocalDeviceAsync(force: false).ConfigureAwait(false);
                await RefreshFleetAndDropsAsync().ConfigureAwait(false);
            });
        }, null, TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(5));
    }

    private static OrbitPresencePayload MapToWirePayload(LinuxOrbitRealtimePresence p) => new()
    {
        DeviceKey = p.DeviceKey,
        DisplayName = string.IsNullOrWhiteSpace(p.DisplayName) ? "Orbit Device" : p.DisplayName,
        Platform = string.IsNullOrWhiteSpace(p.Platform) ? "linux" : p.Platform,
        FormFactor = string.IsNullOrWhiteSpace(p.FormFactor) ? "desktop" : p.FormFactor,
        State = string.IsNullOrWhiteSpace(p.State) ? "active" : p.State,
        BatteryPct = p.BatteryPct,
        BatteryState = string.IsNullOrWhiteSpace(p.BatteryState) ? "unknown" : p.BatteryState,
        ActiveModule = p.ActiveModule,
        LoreenVeil = p.LoreenVeil,
        LastInteractionMs = p.LastInteractionMs,
        Capabilities = p.Capabilities ?? new OrbitDeviceCapabilities()
    };

    private void RebuildMergedFleet()
    {
        List<OrbitConstellationDevice> merged;
        lock (_fleetLock)
        {
            merged = OrbitConstellationEngine.MergeFleet(_dbRecords, _livePresences, LocalDeviceKey);
        }
        FleetDevices = merged;
        StateChanged?.Invoke();
    }

    private async Task<LinuxOrbitRealtimePresence> BuildPresencePayloadAsync()
    {
        LinuxBatteryStatus? battery = null;
        LinuxAudioState? audio = null;
        try { battery = await _sysControl.GetBatteryStatusAsync().ConfigureAwait(false); } catch { }
        try { audio = await _sysControl.GetAudioStateAsync().ConfigureAwait(false); } catch { }

        return new LinuxOrbitRealtimePresence
        {
            DeviceKey = LocalDeviceKey,
            DisplayName = LocalDisplayName,
            Platform = "linux",
            FormFactor = "desktop",
            State = App.IsPausedForPower ? "idle" : "active",
            BatteryPct = battery?.Percent,
            BatteryState = battery?.State.ToWireValue() ?? "unknown",
            ActiveModule = _activeModule,
            LoreenVeil = _loreenVeilActive,
            LastInteractionMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            Capabilities = new OrbitDeviceCapabilities
            {
                CanBeam = true,
                CanClipboard = true,
                CanScreenDirector = true,
                CanLoreenVeil = true,
                CanVolume = true,
                CanLock = true,
                CanFindRing = true,
                CanMedia = true,
                CanNudge = true,
                CanSlides = false,
                CanAiOffload = false,
                CanCameraShutter = false,
                CanTorch = false,
                CanShortcuts = false,
                CanWatchDirector = false,
                LoreenVeilActive = _loreenVeilActive,
                VolumePct = audio?.VolumePct,
                IsMuted = audio?.IsMuted
            }
        };
    }

    private async Task PublishPresenceNowAsync()
    {
        var presence = _presence;
        if (presence == null || App.IsPausedForPower) return;
        try
        {
            var payload = await BuildPresencePayloadAsync().ConfigureAwait(false);
            lock (_fleetLock)
            {
                _livePresences[LocalDeviceKey] = MapToWirePayload(payload);
            }
            RebuildMergedFleet();
            await presence.Track(payload).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[LinuxOrbit] Presence track warning: {ex.Message}");
        }
    }

    public async Task UpsertLocalDeviceAsync(bool force = false)
    {
        var userId = _supabase.Auth.CurrentUser?.Id ?? _activeUserId;
        if (string.IsNullOrWhiteSpace(userId) || App.IsPausedForPower) return;

        var payload = await BuildPresencePayloadAsync().ConfigureAwait(false);
        var sig = $"{payload.State}-{payload.BatteryPct}-{payload.BatteryState}-{payload.ActiveModule}-{payload.LoreenVeil}-{payload.Capabilities.VolumePct}-{payload.Capabilities.IsMuted}";
        if (!force && (DateTime.UtcNow - _lastDbUpsertUtc).TotalSeconds < 240 && sig == _lastDbSig) return;
        _lastDbUpsertUtc = DateTime.UtcNow;
        _lastDbSig = sig;

        try
        {
            var row = new OrbitDeviceRecord
            {
                Id = ComputeDeterministicDeviceId(userId, LocalDeviceKey),
                UserId = userId,
                DeviceKey = LocalDeviceKey,
                DisplayName = LocalDisplayName,
                Platform = "linux",
                FormFactor = "desktop",
                Capabilities = payload.Capabilities,
                LastBatteryPct = payload.BatteryPct,
                LastBatteryState = payload.BatteryState,
                LastState = payload.State,
                LastActiveModule = _activeModule,
                LastSeenAt = DateTime.UtcNow,
                IsActive = true
            };
            await _supabase.From<OrbitDeviceRecord>()
                .Upsert(row, new QueryOptions
                {
                    Upsert = true,
                    OnConflict = "user_id,device_key",
                    Returning = QueryOptions.ReturnType.Minimal
                })
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[LinuxOrbit] Upsert orbit_devices warning: {ex.Message}");
        }
    }

    private static string ComputeDeterministicDeviceId(string userId, string deviceKey)
    {
        var bytes = System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes($"daily-orbit:{userId.ToLowerInvariant()}:{deviceKey.ToLowerInvariant()}"));
        var guidBytes = new byte[16];
        Array.Copy(bytes, guidBytes, 16);
        guidBytes[6] = (byte)((guidBytes[6] & 0x0F) | 0x40);
        guidBytes[8] = (byte)((guidBytes[8] & 0x3F) | 0x80);
        return new Guid(guidBytes).ToString("D").ToLowerInvariant();
    }

    public async Task StopAsync()
    {
        await _startLock.WaitAsync().ConfigureAwait(false);
        try { await StopInternalAsync().ConfigureAwait(false); }
        finally { _startLock.Release(); }
        StateChanged?.Invoke();
    }

    private Task StopInternalAsync()
    {
        _isConnected = false;
        _heartbeatTimer?.Dispose();
        _heartbeatTimer = null;
        lock (_fleetLock) _livePresences.Clear();
        try
        {
            if (_presence != null)
            {
                try { _presence.Untrack(); } catch { }
            }
            if (_channel != null)
            {
                try { _channel.Unsubscribe(); } catch { }
                try { _supabase.Realtime.Remove(_channel); } catch { }
            }
        }
        catch { }
        _presence = null;
        _channel = null;
        _broadcast = null;
        RebuildMergedFleet();
        return Task.CompletedTask;
    }

    public async Task RefreshFleetAndDropsAsync()
    {
        var userId = _supabase.Auth.CurrentUser?.Id;
        if (string.IsNullOrWhiteSpace(userId) || App.IsPausedForPower) return;

        try
        {
            // 1. Read active fleet devices and merge with live Realtime Presence
            var devResp = await _supabase.From<OrbitDeviceRecord>()
                .Where(d => d.UserId == userId && d.IsActive == true)
                .Order(d => d.LastSeenAt, Supabase.Postgrest.Constants.Ordering.Descending)
                .Limit(32)
                .Get()
                .ConfigureAwait(false);

            var now = DateTime.UtcNow;
            var validRecords = (devResp?.Models ?? [])
                .Where(r => r != null && !string.IsNullOrWhiteSpace(r.DeviceKey))
                .ToList();

            lock (_fleetLock)
            {
                _dbRecords = validRecords;
            }

            if (!_isConnected)
            {
                var localPayload = await BuildPresencePayloadAsync().ConfigureAwait(false);
                lock (_fleetLock)
                {
                    if (!_livePresences.ContainsKey(LocalDeviceKey))
                        _livePresences[LocalDeviceKey] = MapToWirePayload(localPayload);
                }
            }

            RebuildMergedFleet();

            // 2. Read unconsumed, non-expired drops
            var dropResp = await _supabase.From<OrbitDropRecord>()
                .Where(d => d.UserId == userId && d.IsConsumed == false)
                .Order(d => d.CreatedAt, Supabase.Postgrest.Constants.Ordering.Descending)
                .Limit(40)
                .Get()
                .ConfigureAwait(false);

            var dropModels = dropResp?.Models ?? [];
            IncomingDrops = dropModels
                .Where(d => d != null && d.ExpiresAt != default && d.ExpiresAt.ToUniversalTime() > now)
                .Where(d => string.IsNullOrWhiteSpace(d.TargetDeviceKey)
                            || string.Equals(d.TargetDeviceKey, LocalDeviceKey, StringComparison.OrdinalIgnoreCase))
                .Select(d => new OrbitDropItem
                {
                    Id = string.IsNullOrWhiteSpace(d.Id) ? Guid.NewGuid().ToString("D") : d.Id,
                    SourceDeviceKey = d.SourceDeviceKey ?? "",
                    SourceDeviceName = string.IsNullOrWhiteSpace(d.SourceDeviceName) ? "Peer" : d.SourceDeviceName,
                    TargetDeviceKey = d.TargetDeviceKey,
                    DropType = string.IsNullOrWhiteSpace(d.DropType) ? "clipboard_text" : d.DropType,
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
            Console.Error.WriteLine($"[LinuxOrbit] Refresh warning: {ex}");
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

    private async Task SendAckAsync(OrbitRemoteCommand cmd, bool ok, string message)
    {
        if (_broadcast == null || !_isConnected) return;
        try
        {
            var ackPayload = new Dictionary<string, object>
            {
                ["cmd_id"] = cmd.CmdId ?? "",
                ["source_device_key"] = LocalDeviceKey,
                ["source_device_name"] = LocalDisplayName,
                ["target_device_key"] = cmd.SourceDeviceKey ?? "all",
                ["ok"] = ok,
                ["message"] = message ?? ""
            };
            var envelope = new LinuxOrbitRealtimeBroadcast
            {
                Type = "broadcast",
                Event = "ack",
                Payload = ackPayload
            };
            await _broadcast.Send("ack", envelope).ConfigureAwait(false);
        }
        catch { }
    }

    private async Task HandleIncomingBroadcastAsync(BaseBroadcast msg)
    {
        if (msg.Payload == null) return;

        JObject jObj;
        try { jObj = JObject.FromObject(msg.Payload); }
        catch { return; }
        var inner = (jObj["cmd_id"] != null || jObj["action"] != null || jObj["ok"] != null)
            ? jObj
            : (jObj["payload"] as JObject ?? jObj);

        if (string.Equals(msg.Event, "ack", StringComparison.OrdinalIgnoreCase))
        {
            var target = inner["target_device_key"]?.ToString();
            if (!string.IsNullOrWhiteSpace(target) && !string.Equals(target, LocalDeviceKey, StringComparison.OrdinalIgnoreCase) && target != "all")
                return;
            var srcName = inner["source_device_name"]?.ToString() ?? "Peer";
            var ackMsg = inner["message"]?.ToString() ?? (inner["ok"]?.Value<bool>() == true ? "OK" : "Failed");
            LastToast = $"{srcName}: {ackMsg}";
            StateChanged?.Invoke();
            return;
        }

        if (!string.Equals(msg.Event, "cmd", StringComparison.OrdinalIgnoreCase))
            return;

        OrbitRemoteCommand? cmd;
        try { cmd = inner.ToObject<OrbitRemoteCommand>(); }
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

        var payload = cmd.Payload ?? new Dictionary<string, string>();
        var action = (cmd.Action ?? "").Trim().ToLowerInvariant();
        switch (action)
        {
            case "media_toggle":
            case "media":
            case "media_control":
            {
                payload.TryGetValue("op", out var mediaOp);
                var (ok, mMsg) = await _sysControl.SendMediaCommandAsync(mediaOp ?? "play_pause").ConfigureAwait(false);
                await SendAckAsync(cmd, ok, mMsg).ConfigureAwait(false);
                break;
            }

            case "volume":
            case "volume_set":
            {
                (bool Ok, string Message) res;
                if (payload.TryGetValue("muted", out var m) && m.Equals("toggle", StringComparison.OrdinalIgnoreCase))
                    res = await _sysControl.ToggleMuteAsync().ConfigureAwait(false);
                else if (payload.TryGetValue("level", out var lvl) && int.TryParse(lvl, out var pct))
                    res = await _sysControl.SetVolumePercentAsync(pct).ConfigureAwait(false);
                else if (payload.TryGetValue("delta", out var dlt) && int.TryParse(dlt, out var delta))
                    res = await _sysControl.AdjustVolumeAsync(delta).ConfigureAwait(false);
                else
                    res = (false, "Invalid volume payload");
                await SendAckAsync(cmd, res.Ok, res.Message).ConfigureAwait(false);
                break;
            }

            case "lock_device":
            case "lock":
            case "lock_screen":
            {
                var (ok, lMsg) = await _sysControl.LockSessionAsync().ConfigureAwait(false);
                await SendAckAsync(cmd, ok, lMsg).ConfigureAwait(false);
                break;
            }

            case "find_ring":
            case "find_ping":
                await _sysControl.TriggerFindRingAsync(cmd.SourceDeviceName).ConfigureAwait(false);
                await SendAckAsync(cmd, true, "Ringing now").ConfigureAwait(false);
                break;

            case "loreen_veil_set":
            case "loreen_veil":
                if (payload.TryGetValue("enabled", out var enVal) && bool.TryParse(enVal, out var enabled))
                {
                    if (LoreenVeilSetRequested != null) LoreenVeilSetRequested.Invoke(enabled);
                    else LoreenVeilRequested?.Invoke();
                    await SendAckAsync(cmd, true, enabled ? "Loreen Veil enabled" : "Loreen Veil lifted").ConfigureAwait(false);
                }
                else
                {
                    LoreenVeilRequested?.Invoke();
                    await SendAckAsync(cmd, true, "Loreen Veil toggled").ConfigureAwait(false);
                }
                break;

            case "navigate":
            case "screen_director":
                if (payload.TryGetValue("module", out var mod) && !string.IsNullOrWhiteSpace(mod))
                {
                    NavigateRequested?.Invoke(mod);
                    await SendAckAsync(cmd, true, $"Switched to {mod}").ConfigureAwait(false);
                }
                break;

            case "prism_beam":
                payload.TryGetValue("url", out var beamUrl);
                payload.TryGetValue("title", out var beamTitle);
                if (!string.IsNullOrWhiteSpace(beamUrl))
                {
                    PrismBeamRequested?.Invoke(beamUrl, beamTitle ?? beamUrl);
                    await SendAckAsync(cmd, true, "Opened in Prism").ConfigureAwait(false);
                }
                break;

            case "clipboard":
                payload.TryGetValue("text", out var clipText);
                if (!string.IsNullOrWhiteSpace(clipText))
                {
                    await LinuxClipboardHelper.SetTextUtf8Async(null, clipText).ConfigureAwait(false);
                    await _dbus.SendNotificationAsync("Orbit Clipboard", $"Copied snippet from {cmd.SourceDeviceName}").ConfigureAwait(false);
                    await SendAckAsync(cmd, true, "Copied to clipboard").ConfigureAwait(false);
                }
                break;

            case "haptic_nudge":
            case "nudge":
                LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Alert, forcePreview: true);
                await _dbus.SendNotificationAsync($"Nudge from {cmd.SourceDeviceName}", "Check DayOne Daily.").ConfigureAwait(false);
                await SendAckAsync(cmd, true, "Nudged").ConfigureAwait(false);
                break;

            case "orbit_drop":
                await RefreshFleetAndDropsAsync().ConfigureAwait(false);
                await _dbus.SendNotificationAsync($"Orbit Drop · {cmd.SourceDeviceName}", payload.GetValueOrDefault("title", "New item received")).ConfigureAwait(false);
                await SendAckAsync(cmd, true, "Drop received").ConfigureAwait(false);
                break;

            case "camera_share":
            {
                var op = payload.GetValueOrDefault("op", "");
                if (op is "offer" or "start")
                {
                    var host = payload.GetValueOrDefault("lan_host", "");
                    var tok = payload.GetValueOrDefault("camera_token", "");
                    var sid = payload.GetValueOrDefault("session_id", cmd.SourceDeviceName);
                    if (!string.IsNullOrWhiteSpace(host) && !string.IsNullOrWhiteSpace(tok)
                        && int.TryParse(payload.GetValueOrDefault("lan_port", ""), out var port) && port > 0)
                    {
                        CameraOfferReceived?.Invoke(sid, host, port, tok);
                        await SendAckAsync(cmd, true, "Camera offer accepted").ConfigureAwait(false);
                    }
                }
                break;
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync().ConfigureAwait(false);
    }
}
