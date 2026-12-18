using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Daily.Configuration;
using Daily.Models;
using Daily.Services.Auth;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Supabase.Realtime;
using Supabase.Realtime.Interfaces;
using Supabase.Realtime.Models;

namespace Daily_WinUI.Services;

public sealed class OrbitRealtimeBroadcast : BaseBroadcast
{
    [JsonProperty("type")]
    public string Type { get; set; } = "broadcast";
}

public sealed class OrbitRealtimePresence : BasePresence
{
    [JsonProperty("device_key")]
    public string DeviceKey { get; set; } = string.Empty;

    [JsonProperty("display_name")]
    public string DisplayName { get; set; } = "Windows 11";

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

    [JsonProperty("loreen_veil")]
    public bool LoreenVeil { get; set; }

    [JsonProperty("last_interaction_ms")]
    public long LastInteractionMs { get; set; }

    [JsonProperty("capabilities")]
    public OrbitDeviceCapabilities Capabilities { get; set; } = new();
}

public sealed class OrbitConstellationService : IOrbitConstellationService
{
    private readonly Supabase.Client _supabaseClient;
    private readonly ISupabaseSessionGuardian _sessionGuardian;
    private readonly IPrismService _prismService;
    private readonly AIManager _aiManager;
    private readonly OrbitLanFastLaneService _lanFastLane = new();
    private readonly SemaphoreSlim _aiOffloadLock = new(1, 1);

    private RealtimeChannel? _channel;
    private RealtimeBroadcast<OrbitRealtimeBroadcast>? _broadcast;
    private RealtimePresence<OrbitRealtimePresence>? _presence;
    private string? _activeUserId;
    private Supabase.Gotrue.Interfaces.IGotrueClient<Supabase.Gotrue.User, Supabase.Gotrue.Session>.AuthEventHandler? _authListener;
    private Timer? _heartbeatTimer;
    private Timer? _debounceTimer;

    private readonly Dictionary<string, OrbitPresencePayload> _livePresences = new(StringComparer.OrdinalIgnoreCase);
    private List<OrbitDeviceRecord> _dbRecords = new();
    private readonly Queue<string> _processedCmdOrder = new();
    private readonly HashSet<string> _processedCmdSet = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<OrbitDropItem> _incomingDrops = new();

    private readonly OrbitDeviceCapabilities _localCapabilities = new()
    {
        CanBeam = true,
        CanClipboard = true,
        CanScreenDirector = true,
        CanLoreenVeil = true,
        CanVolume = true,
        CanLock = true,
        CanFindRing = true,
        CanMedia = true,
        CanSlides = true,
        CanAiOffload = true,
        CanCameraShutter = false,
        CanTorch = false,
        CanNudge = true,
        CanShortcuts = false
    };

    private string _localActiveModule = "dashboard";
    private OrbitHandoffContext? _localHandoff;
    private long _localLastInteractionMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    private DateTime _lastDbUpsertUtc = DateTime.MinValue;
    private string _lastDbSig = string.Empty;
    private CancellationTokenSource? _findRingCts;
    private CancellationTokenSource? _breathingCts;
    private bool _lowBatteryAlertSent;
    private bool _fullBatteryAlertSent;
    private DateTime _lastGuardianSentUtc = DateTime.MinValue;
    private static readonly HttpClient _httpClient = new();

    public string LocalDeviceKey { get; }
    public string LocalDisplayName { get; }
    public bool IsConnected { get; private set; }
    public IReadOnlyList<OrbitConstellationDevice> Devices { get; private set; } = Array.Empty<OrbitConstellationDevice>();
    public IReadOnlyList<OrbitDropItem> IncomingDrops => _incomingDrops;
    public OrbitConstellationDevice? ActiveHandoffCandidate { get; private set; }
    public string? LastAckToast { get; private set; }
    public string? ActiveFindRingSource { get; private set; }
    public string? ActiveBreathingPhase { get; private set; }
    public bool LanFastLaneEnabled { get; private set; }
    public int LanPeerCount => _lanFastLane.PeerCount;

    public event Action? StateChanged;
    public event Action<string>? ScreenDirectorRequested;
    public event Action<string, string?>? PrismBeamRequested;

    public OrbitConstellationService(
        Supabase.Client supabaseClient,
        ISupabaseSessionGuardian sessionGuardian,
        IPrismService prismService,
        AIManager aiManager)
    {
        _supabaseClient = supabaseClient;
        _sessionGuardian = sessionGuardian;
        _prismService = prismService;
        _aiManager = aiManager;
        LocalDeviceKey = LoadOrCreateDeviceKey();
        LocalDisplayName = string.IsNullOrWhiteSpace(Environment.MachineName) ? "Windows 11" : Environment.MachineName;
        LanFastLaneEnabled = LoadLanFastLanePreference();

        _lanFastLane.PeersChanged += NotifyStateChanged;
        _lanFastLane.IncomingMessageReceived += (ev, payload) =>
        {
            _ = ProcessUnwrappedBroadcastAsync(ev, payload);
        };

        _authListener = OnAuthStateChanged;
        _supabaseClient.Auth.AddStateChangedListener(_authListener);
    }

    private void OnAuthStateChanged(
        Supabase.Gotrue.Interfaces.IGotrueClient<Supabase.Gotrue.User, Supabase.Gotrue.Session> sender,
        Supabase.Gotrue.Constants.AuthState state)
    {
        if (state == Supabase.Gotrue.Constants.AuthState.SignedIn)
        {
            _ = Task.Run(StartAsync);
        }
        else if (state == Supabase.Gotrue.Constants.AuthState.SignedOut)
        {
            _ = Task.Run(StopAsync);
        }
    }

    private static string LoadOrCreateDeviceKey()
    {
        try
        {
            string dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Daily.WinUI");
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "orbit_device_key.txt");
            if (File.Exists(path))
            {
                string existing = File.ReadAllText(path).Trim();
                if (!string.IsNullOrWhiteSpace(existing)) return existing;
            }
            string fresh = $"orbit-{Guid.NewGuid():D}".ToLowerInvariant();
            File.WriteAllText(path, fresh);
            return fresh;
        }
        catch
        {
            return $"orbit-{Guid.NewGuid():D}".ToLowerInvariant();
        }
    }

    private static string LanPrefPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Daily.WinUI",
        "orbit_lan_enabled.txt");

    private static bool LoadLanFastLanePreference()
    {
        try
        {
            return File.Exists(LanPrefPath) && string.Equals(File.ReadAllText(LanPrefPath).Trim(), "true", StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    public async Task StartAsync()
    {
        string? userId = _supabaseClient.Auth.CurrentUser?.Id?.ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(userId)) return;
        if (_channel != null && _activeUserId == userId && IsConnected)
        {
            await PublishPresenceNowAsync().ConfigureAwait(false);
            return;
        }

        await StopAsync().ConfigureAwait(false);
        _activeUserId = userId;

        try
        {
            if (!await _sessionGuardian.EnsureRealtimeConnectedAsync().ConfigureAwait(false))
            {
                return;
            }

            var channel = _supabaseClient.Realtime.Channel($"orbit_remote:{userId}");
            var broadcast = channel.Register<OrbitRealtimeBroadcast>(broadcastSelf: false, broadcastAck: true);
            var presence = channel.Register<OrbitRealtimePresence>(LocalDeviceKey);

            broadcast.AddBroadcastEventHandler((sender, baseBroadcast) =>
            {
                if (baseBroadcast != null)
                {
                    _ = HandleBroadcastAsync(sender, baseBroadcast);
                }
            });

            presence.AddPresenceEventHandler(IRealtimePresence.EventType.Sync, (sender, _) =>
            {
                SyncPresenceMap(presence);
            });
            presence.AddPresenceEventHandler(IRealtimePresence.EventType.Join, (sender, _) =>
            {
                SyncPresenceMap(presence);
            });
            presence.AddPresenceEventHandler(IRealtimePresence.EventType.Leave, (sender, _) =>
            {
                SyncPresenceMap(presence);
            });

            await channel.Subscribe().ConfigureAwait(false);

            _channel = channel;
            _broadcast = broadcast;
            _presence = presence;
            IsConnected = true;

            _heartbeatTimer?.Dispose();
            _heartbeatTimer = new Timer(_ =>
            {
                _ = Task.Run(async () =>
                {
                    await PublishPresenceNowAsync().ConfigureAwait(false);
                    await UpsertLocalDeviceRecordAsync(force: false).ConfigureAwait(false);
                    await EvaluateAndDispatchBatteryGuardianAsync().ConfigureAwait(false);
                });
            }, null, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(30));

            await PublishPresenceNowAsync().ConfigureAwait(false);
            await UpsertLocalDeviceRecordAsync(force: true).ConfigureAwait(false);
            await RefreshFleetAndDropsAsync().ConfigureAwait(false);
            if (LanFastLaneEnabled)
            {
                await _lanFastLane.StartAsync(userId, LocalDeviceKey, "windows").ConfigureAwait(false);
            }
            NotifyStateChanged();
        }
        catch (Exception ex)
        {
            IsConnected = false;
            System.Diagnostics.Debug.WriteLine($"[OrbitConstellation] StartAsync warning: {ex.Message}");
            NotifyStateChanged();
        }
    }

    public async Task StopAsync()
    {
        _heartbeatTimer?.Dispose();
        _heartbeatTimer = null;
        _debounceTimer?.Dispose();
        _debounceTimer = null;

        if (_presence != null)
        {
            try { _presence.Untrack(); } catch { }
        }
        if (_channel != null)
        {
            try { _channel.Unsubscribe(); } catch { }
        }

        _channel = null;
        _broadcast = null;
        _presence = null;
        _lanFastLane.Stop();
        StopBreathingVisual();
        IsConnected = false;
        NotifyStateChanged();
        await Task.CompletedTask;
    }

    public void UpdateLocalContext(
        string? activeModule = null,
        OrbitHandoffContext? handoff = null,
        bool clearHandoff = false,
        bool interactionOccurred = true)
    {
        if (!string.IsNullOrWhiteSpace(activeModule)) _localActiveModule = activeModule;
        if (clearHandoff) _localHandoff = null;
        else if (handoff != null) _localHandoff = handoff;
        if (interactionOccurred) _localLastInteractionMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        var payload = BuildPresencePayload();
        _livePresences[LocalDeviceKey] = MapToWirePayload(payload);
        RebuildMergedDevices();

        if (!IsConnected) return;
        _debounceTimer?.Dispose();
        _debounceTimer = new Timer(_ =>
        {
            _ = Task.Run(() => PublishPresenceNowAsync());
        }, null, 1500, Timeout.Infinite);
    }

    public async Task RefreshFleetAndDropsAsync()
    {
        string? uid = _activeUserId ?? _supabaseClient.Auth.CurrentUser?.Id?.ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(uid)) return;

        try
        {
            var resp = await _supabaseClient.From<OrbitDeviceRecord>()
                .Where(x => x.UserId == uid && x.IsActive == true)
                .Order(x => x.LastSeenAt, Supabase.Postgrest.Constants.Ordering.Descending)
                .Get()
                .ConfigureAwait(false);
            _dbRecords = resp.Models ?? new List<OrbitDeviceRecord>();
            RebuildMergedDevices();
        }
        catch { }

        try
        {
            var resp = await _supabaseClient.From<OrbitDropRecord>()
                .Where(x => x.UserId == uid && x.IsConsumed == false)
                .Order(x => x.CreatedAt, Supabase.Postgrest.Constants.Ordering.Descending)
                .Limit(20)
                .Get()
                .ConfigureAwait(false);

            var now = DateTime.UtcNow;
            var rows = (resp.Models ?? new List<OrbitDropRecord>())
                .Where(d => d.ExpiresAt > now
                            && !string.Equals(d.SourceDeviceKey, LocalDeviceKey, StringComparison.OrdinalIgnoreCase)
                            && (string.IsNullOrEmpty(d.TargetDeviceKey)
                                || d.TargetDeviceKey == "all"
                                || string.Equals(d.TargetDeviceKey, LocalDeviceKey, StringComparison.OrdinalIgnoreCase)))
                .Reverse();

            foreach (var r in rows)
            {
                PrependUniqueDrop(new OrbitDropItem
                {
                    Id = r.Id ?? Guid.NewGuid().ToString("D"),
                    SourceDeviceKey = r.SourceDeviceKey,
                    SourceDeviceName = r.SourceDeviceName,
                    TargetDeviceKey = r.TargetDeviceKey,
                    DropType = r.DropType,
                    Title = r.Title,
                    Url = r.Url,
                    ContentText = r.ContentText,
                    CreatedAt = r.CreatedAt
                });
            }
            NotifyStateChanged();
        }
        catch { }
    }

    public async Task BroadcastLoreenVeilAllAsync(bool enabled)
    {
        var s = SettingsService.Load();
        if (s.LoreenVeilUnlocked)
        {
            s.LoreenVeilEnabled = enabled;
            SettingsService.Save(s);
        }

        var cmd = new OrbitRemoteCommand
        {
            SourceDeviceKey = LocalDeviceKey,
            SourceDeviceName = LocalDisplayName,
            TargetDeviceKey = "all",
            Action = "loreen_veil_set",
            Payload = new Dictionary<string, string> { ["enabled"] = enabled ? "true" : "false" },
            TtlMs = 30_000
        };
        await SendBroadcastAsync("cmd", cmd).ConfigureAwait(false);
        LastAckToast = enabled ? "Loreen Veil sent to fleet" : "Loreen Veil lifted across fleet";
        UpdateLocalContext(interactionOccurred: true);
    }

    public async Task ToggleLoreenVeilOnDeviceAsync(string targetDeviceKey, bool enabled)
    {
        var cmd = new OrbitRemoteCommand
        {
            SourceDeviceKey = LocalDeviceKey,
            SourceDeviceName = LocalDisplayName,
            TargetDeviceKey = targetDeviceKey,
            Action = "loreen_veil_set",
            Payload = new Dictionary<string, string> { ["enabled"] = enabled ? "true" : "false" },
            TtlMs = 30_000
        };
        await SendBroadcastAsync("cmd", cmd).ConfigureAwait(false);
    }

    public async Task BeamPrismAsync(string url, string? title, string? targetDeviceKey = null)
    {
        string target = string.IsNullOrWhiteSpace(targetDeviceKey) ? "all" : targetDeviceKey;
        var cmd = new OrbitRemoteCommand
        {
            SourceDeviceKey = LocalDeviceKey,
            SourceDeviceName = LocalDisplayName,
            TargetDeviceKey = target,
            Action = "prism_beam",
            Payload = new Dictionary<string, string>
            {
                ["url"] = url,
                ["title"] = string.IsNullOrWhiteSpace(title) ? url : title
            },
            TtlMs = 30_000
        };
        await SendBroadcastAsync("cmd", cmd).ConfigureAwait(false);
        await InsertDurableDropAsync(targetDeviceKey, "prism_beam", title, url, null).ConfigureAwait(false);
        LastAckToast = $"Beamed to {(target == "all" ? "Constellation" : TargetName(target))}";
        NotifyStateChanged();
    }

    public async Task SendDropAsync(
        string? text,
        string? url = null,
        string? title = null,
        string dropType = "clipboard_text",
        string? targetDeviceKey = null)
    {
        string target = string.IsNullOrWhiteSpace(targetDeviceKey) ? "all" : targetDeviceKey;
        var payload = new Dictionary<string, string> { ["drop_type"] = dropType };
        if (!string.IsNullOrWhiteSpace(text)) payload["text"] = text;
        if (!string.IsNullOrWhiteSpace(url)) payload["url"] = url;
        if (!string.IsNullOrWhiteSpace(title)) payload["title"] = title;

        var cmd = new OrbitRemoteCommand
        {
            SourceDeviceKey = LocalDeviceKey,
            SourceDeviceName = LocalDisplayName,
            TargetDeviceKey = target,
            Action = "orbit_drop",
            Payload = payload,
            TtlMs = 30_000
        };
        await SendBroadcastAsync("cmd", cmd).ConfigureAwait(false);
        await InsertDurableDropAsync(targetDeviceKey, dropType, title, url, text).ConfigureAwait(false);
        LastAckToast = $"Drop sent to {(target == "all" ? "Constellation" : TargetName(target))}";
        NotifyStateChanged();
    }

    public async Task SendScreenDirectorAsync(string module, string targetDeviceKey)
    {
        string cmdId = Guid.NewGuid().ToString("D").ToLowerInvariant();
        var cmd = new OrbitRemoteCommand
        {
            CmdId = cmdId,
            SourceDeviceKey = LocalDeviceKey,
            SourceDeviceName = LocalDisplayName,
            TargetDeviceKey = targetDeviceKey,
            Action = "screen_director",
            Payload = new Dictionary<string, string> { ["module"] = module },
            TtlMs = 15_000
        };
        var targetDev = Devices.FirstOrDefault(d => string.Equals(d.DeviceKey, targetDeviceKey, StringComparison.OrdinalIgnoreCase));
        bool isWatchTarget = targetDev?.Platform is OrbitDevicePlatform.Watchos or OrbitDevicePlatform.Wearos;
        if (isWatchTarget)
        {
            var broadcastTask = SendBroadcastAsync("cmd", cmd);
            var pushTask = InvokeRemoteDispatchAsync(
                "screen_director",
                targetDeviceKey,
                $"Open {module}",
                $"{LocalDisplayName} → {module}",
                cmdId,
                new Dictionary<string, string> { ["module"] = module });
            await Task.WhenAll(broadcastTask, pushTask).ConfigureAwait(false);
        }
        else
        {
            await SendBroadcastAsync("cmd", cmd).ConfigureAwait(false);
        }
        LastAckToast = $"Directed {TargetName(targetDeviceKey)} → {module}";
        NotifyStateChanged();
    }

    public async Task SendFindPingAsync(string targetDeviceKey)
    {
        string cmdId = Guid.NewGuid().ToString("D").ToLowerInvariant();
        string targetLabel = targetDeviceKey == "all" ? "All Devices" : TargetName(targetDeviceKey);
        LastAckToast = $"Ringing {targetLabel}...";
        NotifyStateChanged();

        var cmd = new OrbitRemoteCommand
        {
            CmdId = cmdId,
            SourceDeviceKey = LocalDeviceKey,
            SourceDeviceName = LocalDisplayName,
            TargetDeviceKey = targetDeviceKey,
            Action = "find_ping",
            Payload = new Dictionary<string, string> { ["title"] = "Find My Device" },
            TtlMs = 30_000
        };
        var broadcastTask = SendBroadcastAsync("cmd", cmd);
        var pushTask = InvokeRemoteDispatchAsync(
            "find_ping",
            targetDeviceKey,
            "Find My Device",
            $"{LocalDisplayName} is ringing this device",
            cmdId);
        await Task.WhenAll(broadcastTask, pushTask).ConfigureAwait(false);
    }

    public void StopFindRing()
    {
        _findRingCts?.Cancel();
        _findRingCts?.Dispose();
        _findRingCts = null;
        if (ActiveFindRingSource != null)
        {
            ActiveFindRingSource = null;
            NotifyStateChanged();
        }
    }

    public async Task SendVolumeAsync(int? level, int? delta, string? muted, string targetDeviceKey)
    {
        var payload = new Dictionary<string, string>();
        if (level.HasValue) payload["level"] = Math.Clamp(level.Value, 0, 100).ToString();
        if (delta.HasValue) payload["delta"] = delta.Value.ToString();
        if (!string.IsNullOrWhiteSpace(muted)) payload["muted"] = muted;
        var cmd = new OrbitRemoteCommand
        {
            SourceDeviceKey = LocalDeviceKey,
            SourceDeviceName = LocalDisplayName,
            TargetDeviceKey = targetDeviceKey,
            Action = "volume_set",
            Payload = payload,
            TtlMs = 10_000
        };
        await SendBroadcastAsync("cmd", cmd).ConfigureAwait(false);
        LastAckToast = $"Volume → {TargetName(targetDeviceKey)}";
        NotifyStateChanged();
    }

    public async Task SendMediaAsync(string op, string targetDeviceKey)
    {
        var cmd = new OrbitRemoteCommand
        {
            SourceDeviceKey = LocalDeviceKey,
            SourceDeviceName = LocalDisplayName,
            TargetDeviceKey = targetDeviceKey,
            Action = "media_toggle",
            Payload = new Dictionary<string, string> { ["op"] = op },
            TtlMs = 10_000
        };
        await SendBroadcastAsync("cmd", cmd).ConfigureAwait(false);
        LastAckToast = $"Media {op} → {TargetName(targetDeviceKey)}";
        NotifyStateChanged();
    }

    public async Task SendSlideAsync(string direction, string targetDeviceKey)
    {
        var cmd = new OrbitRemoteCommand
        {
            SourceDeviceKey = LocalDeviceKey,
            SourceDeviceName = LocalDisplayName,
            TargetDeviceKey = targetDeviceKey,
            Action = "slide_step",
            Payload = new Dictionary<string, string> { ["direction"] = direction },
            TtlMs = 10_000
        };
        await SendBroadcastAsync("cmd", cmd).ConfigureAwait(false);
        LastAckToast = $"Slide {direction} → {TargetName(targetDeviceKey)}";
        NotifyStateChanged();
    }

    public async Task SendLockDeviceAsync(string targetDeviceKey)
    {
        var cmd = new OrbitRemoteCommand
        {
            SourceDeviceKey = LocalDeviceKey,
            SourceDeviceName = LocalDisplayName,
            TargetDeviceKey = targetDeviceKey,
            Action = "lock_device",
            Payload = new Dictionary<string, string>(),
            TtlMs = 10_000
        };
        await SendBroadcastAsync("cmd", cmd).ConfigureAwait(false);
        LastAckToast = $"Locking {TargetName(targetDeviceKey)}...";
        NotifyStateChanged();
    }

    public async Task SetLanFastLaneEnabledAsync(bool enabled)
    {
        LanFastLaneEnabled = enabled;
        try { File.WriteAllText(LanPrefPath, enabled ? "true" : "false"); } catch { }
        if (enabled)
        {
            string? uid = _activeUserId ?? _supabaseClient.Auth.CurrentUser?.Id?.ToLowerInvariant();
            if (!string.IsNullOrWhiteSpace(uid))
            {
                await _lanFastLane.StartAsync(uid, LocalDeviceKey, "windows").ConfigureAwait(false);
                LastAckToast = "LAN Fast Lane enabled";
            }
        }
        else
        {
            _lanFastLane.Stop();
            LastAckToast = "LAN Fast Lane off";
        }
        NotifyStateChanged();
    }

    public async Task SendSyncedBreathingAsync(bool active, int durationSec = 64, string label = "Orbit Focus Breath")
    {
        if (active) StartBreathingVisual(durationSec, LocalDisplayName);
        else StopBreathingVisual();

        var cmd = new OrbitRemoteCommand
        {
            SourceDeviceKey = LocalDeviceKey,
            SourceDeviceName = LocalDisplayName,
            TargetDeviceKey = "all",
            Action = "synced_breathing",
            Payload = new Dictionary<string, string>
            {
                ["active"] = active ? "true" : "false",
                ["duration_sec"] = durationSec.ToString(),
                ["label"] = label
            },
            TtlMs = 15_000
        };
        await SendBroadcastAsync("cmd", cmd).ConfigureAwait(false);
        LastAckToast = active ? $"Started Focus Breath ({durationSec}s)" : "Stopped Focus Breath";
        NotifyStateChanged();
    }

    public async Task SendCameraShutterAsync(string op, int delaySec, string targetDeviceKey)
    {
        var cmd = new OrbitRemoteCommand
        {
            SourceDeviceKey = LocalDeviceKey,
            SourceDeviceName = LocalDisplayName,
            TargetDeviceKey = targetDeviceKey,
            Action = "camera_shutter",
            Payload = new Dictionary<string, string>
            {
                ["op"] = op,
                ["delay_sec"] = Math.Clamp(delaySec, 0, 10).ToString()
            },
            TtlMs = 15_000
        };
        await SendBroadcastAsync("cmd", cmd).ConfigureAwait(false);
        LastAckToast = $"Shutter ({op}) → {TargetName(targetDeviceKey)}";
        NotifyStateChanged();
    }

    public async Task SendTorchToggleAsync(string mode, string targetDeviceKey)
    {
        var cmd = new OrbitRemoteCommand
        {
            SourceDeviceKey = LocalDeviceKey,
            SourceDeviceName = LocalDisplayName,
            TargetDeviceKey = targetDeviceKey,
            Action = "torch_toggle",
            Payload = new Dictionary<string, string> { ["mode"] = string.IsNullOrWhiteSpace(mode) ? "toggle" : mode },
            TtlMs = 10_000
        };
        await SendBroadcastAsync("cmd", cmd).ConfigureAwait(false);
        LastAckToast = $"Torch → {TargetName(targetDeviceKey)}";
        NotifyStateChanged();
    }

    public async Task SendHapticNudgeAsync(string label, string targetDeviceKey)
    {
        string cmdId = Guid.NewGuid().ToString("D").ToLowerInvariant();
        string resolvedLabel = string.IsNullOrWhiteSpace(label) ? "Ping" : label;
        var cmd = new OrbitRemoteCommand
        {
            CmdId = cmdId,
            SourceDeviceKey = LocalDeviceKey,
            SourceDeviceName = LocalDisplayName,
            TargetDeviceKey = targetDeviceKey,
            Action = "haptic_nudge",
            Payload = new Dictionary<string, string> { ["label"] = resolvedLabel },
            TtlMs = 15_000
        };
        var broadcastTask = SendBroadcastAsync("cmd", cmd);
        var pushTask = InvokeRemoteDispatchAsync(
            "haptic_nudge",
            targetDeviceKey,
            $"Nudge · {LocalDisplayName}",
            resolvedLabel,
            cmdId);
        await Task.WhenAll(broadcastTask, pushTask).ConfigureAwait(false);
        LastAckToast = $"Nudge → {TargetName(targetDeviceKey)}";
        NotifyStateChanged();
    }

    public async Task SendShortcutRunAsync(string name, string targetDeviceKey)
    {
        var trimmed = (name ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(trimmed)) return;
        var cmd = new OrbitRemoteCommand
        {
            SourceDeviceKey = LocalDeviceKey,
            SourceDeviceName = LocalDisplayName,
            TargetDeviceKey = targetDeviceKey,
            Action = "shortcut_run",
            Payload = new Dictionary<string, string> { ["name"] = trimmed },
            TtlMs = 15_000
        };
        await SendBroadcastAsync("cmd", cmd).ConfigureAwait(false);
        LastAckToast = $"Shortcut \"{trimmed}\" → {TargetName(targetDeviceKey)}";
        NotifyStateChanged();
    }

    private void StartBreathingVisual(int durationSec, string sourceDeviceName)
    {
        StopBreathingVisual();
        var cts = new CancellationTokenSource();
        _breathingCts = cts;
        int cycles = Math.Max(1, Math.Max(16, durationSec) / 16);
        _ = Task.Run(async () =>
        {
            try
            {
                for (int i = 0; i < cycles && !cts.Token.IsCancellationRequested; i++)
                {
                    foreach (var phase in new[] { "Inhale (4s)", "Hold (4s)", "Exhale (4s)", "Hold (4s)" })
                    {
                        if (cts.Token.IsCancellationRequested) break;
                        ActiveBreathingPhase = $"{phase} · {sourceDeviceName}";
                        NotifyStateChanged();
                        await Task.Delay(4000, cts.Token).ConfigureAwait(false);
                    }
                }
            }
            catch (OperationCanceledException) { }
            finally
            {
                if (ReferenceEquals(_breathingCts, cts))
                {
                    ActiveBreathingPhase = null;
                    NotifyStateChanged();
                }
            }
        });
    }

    private void StopBreathingVisual()
    {
        _breathingCts?.Cancel();
        _breathingCts?.Dispose();
        _breathingCts = null;
        if (ActiveBreathingPhase != null)
        {
            ActiveBreathingPhase = null;
            NotifyStateChanged();
        }
    }

    private void StartFindRingLoop(string sourceDeviceName)
    {
        StopFindRing();
        ActiveFindRingSource = sourceDeviceName;
        LastAckToast = $"{sourceDeviceName} is ringing this PC";
        NotifyStateChanged();

        var cts = new CancellationTokenSource();
        _findRingCts = cts;
        _ = Task.Run(async () =>
        {
            try
            {
                for (int i = 0; i < 16 && !cts.Token.IsCancellationRequested; i++)
                {
                    try { System.Media.SystemSounds.Exclamation.Play(); } catch { }
                    await Task.Delay(1200, cts.Token).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) { }
            finally
            {
                if (ReferenceEquals(_findRingCts, cts))
                {
                    ActiveFindRingSource = null;
                    NotifyStateChanged();
                }
            }
        });
    }

    private async Task EvaluateAndDispatchBatteryGuardianAsync()
    {
        var (pct, batState) = ReadWindowsBattery();
        if (!pct.HasValue) return;

        if (pct.Value >= 25 || batState == OrbitBatteryState.Charging || batState == OrbitBatteryState.Full)
        {
            _lowBatteryAlertSent = false;
        }
        if (batState == OrbitBatteryState.Unplugged && pct.Value <= 92)
        {
            _fullBatteryAlertSent = false;
        }

        bool cooldownOk = (DateTime.UtcNow - _lastGuardianSentUtc).TotalMinutes >= 45;
        if (!cooldownOk) return;

        if (batState == OrbitBatteryState.Unplugged && pct.Value <= 15 && !_lowBatteryAlertSent)
        {
            _lowBatteryAlertSent = true;
            _lastGuardianSentUtc = DateTime.UtcNow;
            await InvokeRemoteDispatchAsync(
                "battery_guardian",
                "active",
                $"{LocalDisplayName} Battery Low ({pct.Value}%)",
                $"Plug in {LocalDisplayName} soon.",
                Guid.NewGuid().ToString("D").ToLowerInvariant()).ConfigureAwait(false);
        }
        else if ((batState == OrbitBatteryState.Charging || batState == OrbitBatteryState.Full) && pct.Value >= 99 && !_fullBatteryAlertSent)
        {
            _fullBatteryAlertSent = true;
            _lastGuardianSentUtc = DateTime.UtcNow;
            await InvokeRemoteDispatchAsync(
                "battery_guardian",
                "active",
                $"{LocalDisplayName} Charged ({pct.Value}%)",
                "Battery is full and ready to unplug.",
                Guid.NewGuid().ToString("D").ToLowerInvariant()).ConfigureAwait(false);
        }
    }

    private async Task<int> InvokeRemoteDispatchAsync(
        string action,
        string targetDeviceKey,
        string title,
        string body,
        string cmdId,
        Dictionary<string, string>? extra = null)
    {
        string? token = _supabaseClient.Auth.CurrentSession?.AccessToken;
        if (string.IsNullOrWhiteSpace(token)) return 0;

        try
        {
            var payload = new
            {
                action,
                source_device_key = LocalDeviceKey,
                source_device_name = LocalDisplayName,
                target_device_key = targetDeviceKey,
                title,
                body,
                cmd_id = cmdId,
                extra = extra ?? new Dictionary<string, string>()
            };
            using var req = new HttpRequestMessage(HttpMethod.Post, $"{Secrets.SupabaseUrl}/functions/v1/orbit-remote-dispatch");
            req.Headers.Add("Authorization", $"Bearer {token}");
            req.Headers.Add("apikey", Secrets.SupabaseKey);
            req.Content = new StringContent(JsonConvert.SerializeObject(payload), Encoding.UTF8, "application/json");
            using var resp = await _httpClient.SendAsync(req).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) return 0;
            var jsonStr = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
            var jObj = JObject.Parse(jsonStr);
            return jObj["sent"]?.Value<int>() ?? 0;
        }
        catch
        {
            return 0;
        }
    }

    public async Task ConsumeDropAsync(OrbitDropItem drop)
    {
        _incomingDrops.RemoveAll(d => d.Id == drop.Id);
        NotifyStateChanged();

        string? uid = _activeUserId;
        if (string.IsNullOrWhiteSpace(uid)) return;
        try
        {
            await _supabaseClient.From<OrbitDropRecord>()
                .Where(x => x.Id == drop.Id && x.UserId == uid)
                .Set(x => x.IsConsumed, true)
                .Update()
                .ConfigureAwait(false);
        }
        catch { }
    }

    public void ClearAckToast()
    {
        LastAckToast = null;
        NotifyStateChanged();
    }

    // ── Internals ────────────────────────────────────────────────────────────

    private OrbitRealtimePresence BuildPresencePayload()
    {
        var state = ReadWindowsActivityState();
        var (pct, batState) = ReadWindowsBattery();
        var activeTab = _prismService.GetActiveTab();
        OrbitHandoffContext? handoff = _localHandoff;
        if (handoff == null && activeTab != null && !activeTab.IsPrivate && !string.IsNullOrWhiteSpace(activeTab.Url) && activeTab.Url != "about:blank")
        {
            handoff = new OrbitHandoffContext
            {
                Type = "prism_tab",
                Title = string.IsNullOrWhiteSpace(activeTab.Title) ? activeTab.Domain : activeTab.Title,
                Url = activeTab.Url
            };
        }

        var settings = SettingsService.Load();
        bool veilActive = settings.LoreenVeilUnlocked && settings.LoreenVeilEnabled;
        var (volPct, volMuted) = WindowsSystemRemoteController.ReadCurrentVolumeAndMute();
        return new OrbitRealtimePresence
        {
            DeviceKey = LocalDeviceKey,
            DisplayName = LocalDisplayName,
            Platform = "windows",
            FormFactor = "desktop",
            State = state.ToWireValue(),
            BatteryPct = pct,
            BatteryState = batState.ToWireValue(),
            ActiveModule = _localActiveModule,
            Handoff = handoff,
            LoreenVeil = veilActive,
            LastInteractionMs = _localLastInteractionMs,
            Capabilities = BuildCapabilitiesWithVeil(veilActive, volPct, volMuted)
        };
    }

    private OrbitDeviceCapabilities BuildCapabilitiesWithVeil(bool veilActive, int? volumePct = null, bool? isMuted = null) => new()
    {
        CanBeam = _localCapabilities.CanBeam,
        CanClipboard = _localCapabilities.CanClipboard,
        CanScreenDirector = _localCapabilities.CanScreenDirector,
        CanLoreenVeil = _localCapabilities.CanLoreenVeil,
        CanVolume = _localCapabilities.CanVolume,
        CanLock = _localCapabilities.CanLock,
        CanFindRing = _localCapabilities.CanFindRing,
        CanMedia = _localCapabilities.CanMedia,
        CanSlides = _localCapabilities.CanSlides,
        CanAiOffload = _localCapabilities.CanAiOffload,
        CanCameraShutter = _localCapabilities.CanCameraShutter,
        LoreenVeilActive = veilActive,
        VolumePct = volumePct,
        IsMuted = isMuted,
        CanTorch = _localCapabilities.CanTorch,
        CanNudge = _localCapabilities.CanNudge,
        CanShortcuts = _localCapabilities.CanShortcuts
    };

    private static OrbitPresencePayload MapToWirePayload(OrbitRealtimePresence p) => new()
    {
        DeviceKey = p.DeviceKey,
        DisplayName = p.DisplayName,
        Platform = p.Platform,
        FormFactor = p.FormFactor,
        State = p.State,
        BatteryPct = p.BatteryPct,
        BatteryState = p.BatteryState,
        ActiveModule = p.ActiveModule,
        Handoff = p.Handoff,
        LoreenVeil = p.LoreenVeil,
        LastInteractionMs = p.LastInteractionMs,
        Capabilities = p.Capabilities
    };

    private async Task PublishPresenceNowAsync()
    {
        if (_presence == null) return;
        try
        {
            var payload = BuildPresencePayload();
            _livePresences[LocalDeviceKey] = MapToWirePayload(payload);
            RebuildMergedDevices();
            await _presence.Track(payload).ConfigureAwait(false);
        }
        catch { }
    }

    private void SyncPresenceMap(RealtimePresence<OrbitRealtimePresence> presence)
    {
        try
        {
            var current = presence.CurrentState;
            if (current == null) return;

            var seenKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var kvp in current)
            {
                var first = kvp.Value?.FirstOrDefault();
                if (first == null) continue;
                string key = string.IsNullOrWhiteSpace(first.DeviceKey) ? kvp.Key : first.DeviceKey;
                seenKeys.Add(key);
                _livePresences[key] = MapToWirePayload(first);
            }

            var toRemove = _livePresences.Keys
                .Where(k => !seenKeys.Contains(k) && !string.Equals(k, LocalDeviceKey, StringComparison.OrdinalIgnoreCase))
                .ToList();
            foreach (var k in toRemove) _livePresences.Remove(k);

            _livePresences[LocalDeviceKey] = MapToWirePayload(BuildPresencePayload());
            RebuildMergedDevices();
        }
        catch { }
    }

    private async Task HandleBroadcastAsync(IRealtimeBroadcast sender, BaseBroadcast baseBroadcast)
    {
        try
        {
            var current = (sender as RealtimeBroadcast<OrbitRealtimeBroadcast>)?.Current();
            string eventName = baseBroadcast.Event ?? current?.Event ?? string.Empty;
            var rawPayload = baseBroadcast.Payload ?? current?.Payload;
            string rawJson = JsonConvert.SerializeObject(rawPayload);
            if (string.IsNullOrWhiteSpace(rawJson) || rawJson == "null") return;

            var jObj = JObject.Parse(rawJson);
            await ProcessUnwrappedBroadcastAsync(eventName, jObj).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[OrbitConstellation] HandleBroadcastAsync error: {ex.Message}");
        }
    }

    private async Task ProcessUnwrappedBroadcastAsync(string eventName, JObject jObj)
    {
        try
        {
            if (eventName == "ack")
            {
                var ackObj = (jObj["cmd_id"] != null && jObj["device_key"] != null) ? jObj : (jObj["payload"] as JObject ?? jObj);
                var ack = ackObj.ToObject<OrbitCommandAck>();
                if (ack != null && !string.Equals(ack.DeviceKey, LocalDeviceKey, StringComparison.OrdinalIgnoreCase))
                {
                    LastAckToast = $"{ack.DeviceName}: {ack.Message}";
                    NotifyStateChanged();
                }
                return;
            }

            if (eventName != "cmd") return;
            var inner = (jObj["cmd_id"] != null || jObj["action"] != null) ? jObj : (jObj["payload"] as JObject ?? jObj);
            var cmd = inner.ToObject<OrbitRemoteCommand>();
            if (cmd == null) return;

            long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            if (!OrbitConstellationEngine.ShouldProcessCommand(cmd, LocalDeviceKey, nowMs, _processedCmdSet))
            {
                return;
            }
            RecordProcessedCmdId(cmd.CmdId);

            switch (cmd.Action)
            {
                case "loreen_veil_set":
                {
                    bool enabled = cmd.Payload.TryGetValue("enabled", out var v) && v.Equals("true", StringComparison.OrdinalIgnoreCase);
                    var s = SettingsService.Load();
                    if (s.LoreenVeilUnlocked)
                    {
                        s.LoreenVeilEnabled = enabled;
                        SettingsService.Save(s);
                        await PublishPresenceNowAsync().ConfigureAwait(false);
                        await UpsertLocalDeviceRecordAsync(force: true).ConfigureAwait(false);
                        await SendAckAsync(cmd, true, enabled ? "Loreen Veil enabled" : "Loreen Veil lifted").ConfigureAwait(false);
                        UpdateLocalContext(interactionOccurred: false);
                    }
                    else
                    {
                        await SendAckAsync(cmd, false, $"Loreen Veil not unlocked on {LocalDisplayName}").ConfigureAwait(false);
                    }
                    break;
                }

                case "prism_beam":
                {
                    if (cmd.Payload.TryGetValue("url", out var url) && !string.IsNullOrWhiteSpace(url))
                    {
                        cmd.Payload.TryGetValue("title", out var title);
                        _prismService.RequestOpenUrlInPrism(url, openInNewTab: true);
                        PrismBeamRequested?.Invoke(url, title);
                        LastAckToast = $"Prism Beam from {cmd.SourceDeviceName}";
                        NotifyStateChanged();
                        await SendAckAsync(cmd, true, "Opened in Prism").ConfigureAwait(false);
                    }
                    break;
                }

                case "orbit_drop":
                {
                    cmd.Payload.TryGetValue("drop_type", out var dType);
                    cmd.Payload.TryGetValue("title", out var title);
                    cmd.Payload.TryGetValue("url", out var url);
                    cmd.Payload.TryGetValue("text", out var text);
                    PrependUniqueDrop(new OrbitDropItem
                    {
                        SourceDeviceKey = cmd.SourceDeviceKey,
                        SourceDeviceName = cmd.SourceDeviceName,
                        TargetDeviceKey = cmd.TargetDeviceKey == "all" ? null : cmd.TargetDeviceKey,
                        DropType = string.IsNullOrWhiteSpace(dType) ? "clipboard_text" : dType,
                        Title = title,
                        Url = url,
                        ContentText = text
                    });
                    LastAckToast = $"Drop from {cmd.SourceDeviceName}";
                    NotifyStateChanged();
                    await SendAckAsync(cmd, true, "Drop received").ConfigureAwait(false);
                    break;
                }

                case "screen_director":
                {
                    if (cmd.Payload.TryGetValue("module", out var mod) && !string.IsNullOrWhiteSpace(mod))
                    {
                        ScreenDirectorRequested?.Invoke(mod);
                        LastAckToast = $"{cmd.SourceDeviceName} → {mod}";
                        NotifyStateChanged();
                        await SendAckAsync(cmd, true, $"Switched to {mod}").ConfigureAwait(false);
                    }
                    break;
                }

                case "find_ping":
                {
                    StartFindRingLoop(cmd.SourceDeviceName);
                    await SendAckAsync(cmd, true, "Ringing now").ConfigureAwait(false);
                    break;
                }

                case "volume_set":
                {
                    int? lvl = cmd.Payload.TryGetValue("level", out var lvStr) && int.TryParse(lvStr, out var lv) ? lv : null;
                    int? dlt = cmd.Payload.TryGetValue("delta", out var dlStr) && int.TryParse(dlStr, out var dl) ? dl : null;
                    cmd.Payload.TryGetValue("muted", out var mutedStr);
                    var (ok, msg) = WindowsSystemRemoteController.HandleVolume(lvl, dlt, mutedStr);
                    await SendAckAsync(cmd, ok, msg).ConfigureAwait(false);
                    await PublishPresenceNowAsync().ConfigureAwait(false);
                    await UpsertLocalDeviceRecordAsync(force: false).ConfigureAwait(false);
                    break;
                }

                case "media_toggle":
                {
                    string op = cmd.Payload.TryGetValue("op", out var opVal) ? opVal : "play_pause";
                    var (ok, msg) = await WindowsSystemRemoteController.HandleMediaAsync(op).ConfigureAwait(false);
                    await SendAckAsync(cmd, ok, msg).ConfigureAwait(false);
                    break;
                }

                case "slide_step":
                {
                    string dir = cmd.Payload.TryGetValue("direction", out var dirVal) ? dirVal : "next";
                    var (ok, msg) = WindowsSystemRemoteController.HandleSlide(dir);
                    await SendAckAsync(cmd, ok, msg).ConfigureAwait(false);
                    break;
                }

                case "lock_device":
                {
                    var (ok, msg) = WindowsSystemRemoteController.HandleLock();
                    await SendAckAsync(cmd, ok, msg).ConfigureAwait(false);
                    break;
                }

                case "synced_breathing":
                {
                    bool active = cmd.Payload.TryGetValue("active", out var actVal) && actVal.Equals("true", StringComparison.OrdinalIgnoreCase);
                    if (active)
                    {
                        int dur = cmd.Payload.TryGetValue("duration_sec", out var ds) && int.TryParse(ds, out var parsed) ? parsed : 64;
                        StartBreathingVisual(dur, cmd.SourceDeviceName);
                        LastAckToast = $"Focus Breath started by {cmd.SourceDeviceName}";
                        NotifyStateChanged();
                        await SendAckAsync(cmd, true, "Breathing synced").ConfigureAwait(false);
                    }
                    else
                    {
                        StopBreathingVisual();
                        await SendAckAsync(cmd, true, "Breathing stopped").ConfigureAwait(false);
                    }
                    break;
                }

                case "ai_offload_request":
                {
                    string prompt = cmd.Payload.TryGetValue("prompt", out var pVal) ? pVal : string.Empty;
                    if (string.IsNullOrWhiteSpace(prompt))
                    {
                        await SendAckAsync(cmd, false, "Empty AI prompt").ConfigureAwait(false);
                        break;
                    }
                    _ = Task.Run(() => HandleAiOffloadRequestAsync(cmd, prompt));
                    break;
                }

                case "haptic_nudge":
                {
                    LastAckToast = $"Nudge from {cmd.SourceDeviceName}";
                    NotifyStateChanged();
                    await SendAckAsync(cmd, true, "Nudged").ConfigureAwait(false);
                    break;
                }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[OrbitConstellation] HandleBroadcastAsync error: {ex.Message}");
        }
    }

    private async Task HandleAiOffloadRequestAsync(OrbitRemoteCommand cmd, string prompt)
    {
        await _aiOffloadLock.WaitAsync().ConfigureAwait(false);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            await SendAckAsync(cmd, true, $"Running on {_aiManager.ActiveEngineName}...").ConfigureAwait(false);
            await _aiManager.InitializeAsync().ConfigureAwait(false);

            string fullPrompt = $"You are Daily's concise Windows 11 local AI assistant. Reply concisely and clearly in plain text.\n\nRequest from {cmd.SourceDeviceName}:\n{prompt}";
            string response = await _aiManager.GenerateBriefingAsync(fullPrompt).ConfigureAwait(false);
            sw.Stop();

            string trimmed = (response ?? string.Empty).Trim();
            if (trimmed.Length > 1500) trimmed = trimmed[..1500] + "…";
            string engine = string.IsNullOrWhiteSpace(_aiManager.ActiveEngineName) ? "Windows AI" : _aiManager.ActiveEngineName;

            var reply = new OrbitRemoteCommand
            {
                SourceDeviceKey = LocalDeviceKey,
                SourceDeviceName = LocalDisplayName,
                TargetDeviceKey = cmd.SourceDeviceKey,
                Action = "ai_offload_result",
                Payload = new Dictionary<string, string>
                {
                    ["request_cmd_id"] = cmd.CmdId,
                    ["engine"] = engine,
                    ["text"] = trimmed,
                    ["latency_ms"] = sw.ElapsedMilliseconds.ToString()
                },
                TtlMs = 60_000
            };
            await SendBroadcastAsync("cmd", reply).ConfigureAwait(false);
            LastAckToast = $"AI offload served for {cmd.SourceDeviceName} ({engine})";
            NotifyStateChanged();
            await SendAckAsync(cmd, true, $"AI ready ({engine})").ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            await SendAckAsync(cmd, false, $"AI offload error: {ex.Message}").ConfigureAwait(false);
        }
        finally
        {
            _aiOffloadLock.Release();
        }
    }

    private async Task SendBroadcastAsync(string eventName, object payload)
    {
        var jPayload = JObject.FromObject(payload);
        if (LanFastLaneEnabled)
        {
            string? lanTarget = eventName == "cmd"
                ? (jPayload["target_device_key"]?.ToString())
                : (payload is OrbitCommandAck ackObj ? ackObj.DeviceKey : null);
            if (eventName == "cmd" && !string.IsNullOrWhiteSpace(lanTarget) && !string.Equals(lanTarget, "all", StringComparison.OrdinalIgnoreCase))
            {
                if (await _lanFastLane.SendAsync("cmd", jPayload, lanTarget).ConfigureAwait(false))
                {
                    return;
                }
            }
        }
        if (_broadcast == null) return;
        try
        {
            var dict = jPayload.ToObject<Dictionary<string, object>>() ?? new Dictionary<string, object>();
            var envelope = new OrbitRealtimeBroadcast
            {
                Type = "broadcast",
                Event = eventName,
                Payload = dict
            };
            await _broadcast.Send(eventName, envelope).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[OrbitConstellation] Broadcast send error ({eventName}): {ex.Message}");
        }
    }

    private async Task SendAckAsync(OrbitRemoteCommand cmd, bool ok, string message)
    {
        var ack = new OrbitCommandAck
        {
            CmdId = cmd.CmdId,
            DeviceKey = LocalDeviceKey,
            DeviceName = LocalDisplayName,
            Ok = ok,
            Message = message
        };
        if (LanFastLaneEnabled && !string.IsNullOrWhiteSpace(cmd.SourceDeviceKey))
        {
            if (await _lanFastLane.SendAsync("ack", JObject.FromObject(ack), cmd.SourceDeviceKey).ConfigureAwait(false))
            {
                return;
            }
        }
        await SendBroadcastAsync("ack", ack).ConfigureAwait(false);
    }

    private async Task UpsertLocalDeviceRecordAsync(bool force)
    {
        string? uid = _activeUserId;
        if (string.IsNullOrWhiteSpace(uid)) return;

        var payload = BuildPresencePayload();
        string sig = $"{payload.State}-{payload.BatteryPct}-{payload.BatteryState}-{payload.ActiveModule}-{payload.LoreenVeil}-{payload.Capabilities.VolumePct}-{payload.Capabilities.IsMuted}";
        if (!force && (DateTime.UtcNow - _lastDbUpsertUtc).TotalSeconds < 240 && sig == _lastDbSig) return;
        _lastDbUpsertUtc = DateTime.UtcNow;
        _lastDbSig = sig;

        try
        {
            var row = new OrbitDeviceRecord
            {
                UserId = uid,
                DeviceKey = LocalDeviceKey,
                DisplayName = LocalDisplayName,
                Platform = "windows",
                FormFactor = "desktop",
                Capabilities = payload.Capabilities,
                LastBatteryPct = payload.BatteryPct,
                LastBatteryState = payload.BatteryState,
                LastState = payload.State,
                LastActiveModule = _localActiveModule,
                LastSeenAt = DateTime.UtcNow,
                IsActive = true
            };
            await _supabaseClient.From<OrbitDeviceRecord>()
                .Upsert(row, new Supabase.Postgrest.QueryOptions
                {
                    Upsert = true,
                    OnConflict = "user_id,device_key",
                    Returning = Supabase.Postgrest.QueryOptions.ReturnType.Minimal
                })
                .ConfigureAwait(false);
        }
        catch { }
    }

    private async Task InsertDurableDropAsync(string? targetDeviceKey, string dropType, string? title, string? url, string? contentText)
    {
        string? uid = _activeUserId;
        if (string.IsNullOrWhiteSpace(uid)) return;
        try
        {
            var row = new OrbitDropRecord
            {
                UserId = uid,
                SourceDeviceKey = LocalDeviceKey,
                SourceDeviceName = LocalDisplayName,
                TargetDeviceKey = targetDeviceKey == "all" ? null : targetDeviceKey,
                DropType = dropType,
                Title = title,
                Url = url,
                ContentText = contentText,
                IsConsumed = false,
                CreatedAt = DateTime.UtcNow,
                ExpiresAt = DateTime.UtcNow.AddHours(24)
            };
            await _supabaseClient.From<OrbitDropRecord>()
                .Insert(row, new Supabase.Postgrest.QueryOptions { Returning = Supabase.Postgrest.QueryOptions.ReturnType.Minimal })
                .ConfigureAwait(false);
        }
        catch { }
    }

    private void RebuildMergedDevices()
    {
        var merged = OrbitConstellationEngine.MergeFleet(_dbRecords, _livePresences, LocalDeviceKey);
        Devices = merged;
        ActiveHandoffCandidate = OrbitConstellationEngine.SelectHandoffCandidate(merged, LocalDeviceKey);
        NotifyStateChanged();
    }

    private void RecordProcessedCmdId(string cmdId)
    {
        _processedCmdSet.Add(cmdId);
        _processedCmdOrder.Enqueue(cmdId);
        while (_processedCmdOrder.Count > 100)
        {
            _processedCmdSet.Remove(_processedCmdOrder.Dequeue());
        }
    }

    private void PrependUniqueDrop(OrbitDropItem item)
    {
        if (!_incomingDrops.Any(d => d.Id == item.Id))
        {
            _incomingDrops.Insert(0, item);
            if (_incomingDrops.Count > 25) _incomingDrops.RemoveRange(25, _incomingDrops.Count - 25);
        }
    }

    private string TargetName(string key)
    {
        return Devices.FirstOrDefault(d => d.DeviceKey == key)?.DisplayName ?? "Device";
    }

    private void NotifyStateChanged()
    {
        try { StateChanged?.Invoke(); } catch { }
    }

    // ── Win32 Presence Telemetry (Zero Extra NuGets) ─────────────────────────

    [StructLayout(LayoutKind.Sequential)]
    private struct LASTINPUTINFO
    {
        public uint cbSize;
        public uint dwTime;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SYSTEM_POWER_STATUS
    {
        public byte ACLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public int BatteryLifeTime;
        public int BatteryFullLifeTime;
    }

    [DllImport("user32.dll")]
    private static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr OpenInputDesktop(uint dwFlags, bool fInherit, uint dwDesiredAccess);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool CloseDesktop(IntPtr hDesktop);

    [DllImport("kernel32.dll")]
    private static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS lpSystemPowerStatus);

    private static OrbitActivityState ReadWindowsActivityState()
    {
        try
        {
            IntPtr hDesk = OpenInputDesktop(0, false, 0x0001);
            if (hDesk == IntPtr.Zero)
            {
                return OrbitActivityState.Locked;
            }
            CloseDesktop(hDesk);

            var lii = new LASTINPUTINFO { cbSize = (uint)Marshal.SizeOf<LASTINPUTINFO>() };
            if (GetLastInputInfo(ref lii))
            {
                uint idleMs = unchecked((uint)Environment.TickCount - lii.dwTime);
                if (idleMs >= 180_000) return OrbitActivityState.Idle;
            }
        }
        catch { }
        return OrbitActivityState.Active;
    }

    private static (int? pct, OrbitBatteryState state) ReadWindowsBattery()
    {
        try
        {
            if (GetSystemPowerStatus(out var sps))
            {
                if (sps.BatteryFlag == 128) // No system battery
                {
                    return (null, OrbitBatteryState.Full);
                }
                int? pct = sps.BatteryLifePercent <= 100 ? sps.BatteryLifePercent : null;
                OrbitBatteryState state = (sps.BatteryFlag & 8) != 0
                    ? OrbitBatteryState.Charging
                    : (sps.ACLineStatus == 1 ? OrbitBatteryState.Full : OrbitBatteryState.Unplugged);
                return (pct, state);
            }
        }
        catch { }
        return (null, OrbitBatteryState.Unknown);
    }
}
