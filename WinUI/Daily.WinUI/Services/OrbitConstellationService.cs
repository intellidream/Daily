using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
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

    [JsonProperty("now_playing", NullValueHandling = NullValueHandling.Ignore)]
    public OrbitNowPlaying? NowPlaying { get; set; }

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
    private Timer? _mediaDebounceTimer;
    private OrbitNowPlaying? _cachedNowPlaying;
    private Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager? _gsmtcManager;
    private Windows.Media.Control.GlobalSystemMediaTransportControlsSession? _gsmtcSession;

    private readonly Dictionary<string, OrbitPresencePayload> _livePresences = new(StringComparer.OrdinalIgnoreCase);
    private List<OrbitDeviceRecord> _dbRecords = new();
    private readonly Queue<string> _processedCmdOrder = new();
    private readonly HashSet<string> _processedCmdSet = new(StringComparer.OrdinalIgnoreCase);
    private readonly Queue<string> _notifiedDropOrder = new();
    private readonly HashSet<string> _notifiedDropSet = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _hostedFileTokensByDropId = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _downloadingDropIds = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<OrbitDropItem> _incomingDrops = new();
    private readonly List<OrbitCameraStreamSession> _activeIncomingCameras = new();
    private readonly object _cameraLock = new();
    private readonly ConcurrentDictionary<string, CancellationTokenSource> _incomingCameraCts = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, int> _incomingFrameCounts = new(StringComparer.OrdinalIgnoreCase);
    private Timer? _incomingFpsTimer;
    private volatile bool _lanAutoEnabledForCameraShare;
    private CancellationTokenSource? _autoLanReleaseCts;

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
    public bool IsUploadingFile { get; private set; }
    public OrbitCameraShareInvite? PendingCameraInvite { get; private set; }
    public IReadOnlyList<OrbitCameraStreamSession> ActiveIncomingCameras
    {
        get
        {
            lock (_cameraLock)
            {
                return _activeIncomingCameras.ToList();
            }
        }
    }
    public bool IsMultiCamDirectorPresented { get; private set; }

    public event Action? StateChanged;
    public event Action<string>? ScreenDirectorRequested;
    public event Action<string, string?>? PrismBeamRequested;
    public event Action<OrbitDropItem>? DropReceived;
    public event Action<OrbitCameraShareInvite>? CameraInviteReceived;
    public event Action<string, byte[]>? IncomingCameraFrameReceived;
    public event Action<string>? IncomingCameraClosed;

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

        await StopAsync(clearCameraAndLan: false).ConfigureAwait(false);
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
                    await RefreshNowPlayingAsync(publishIfChanged: false).ConfigureAwait(false);
                    await PublishPresenceNowAsync().ConfigureAwait(false);
                    await UpsertLocalDeviceRecordAsync(force: false).ConfigureAwait(false);
                    await EvaluateAndDispatchBatteryGuardianAsync().ConfigureAwait(false);
                });
            }, null, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(30));
            _ = InitGsmtcWatcherAsync();

            await PublishPresenceNowAsync().ConfigureAwait(false);
            await UpsertLocalDeviceRecordAsync(force: true).ConfigureAwait(false);
            await RefreshFleetAndDropsAsync().ConfigureAwait(false);
            if (LanFastLaneEnabled && !_lanFastLane.IsEnabled)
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

    public Task StopAsync() => StopAsync(clearCameraAndLan: true);

    private async Task StopAsync(bool clearCameraAndLan)
    {
        _heartbeatTimer?.Dispose();
        _heartbeatTimer = null;
        _debounceTimer?.Dispose();
        _debounceTimer = null;
        _mediaDebounceTimer?.Dispose();
        _mediaDebounceTimer = null;
        DetachGsmtcWatcher();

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
        if (clearCameraAndLan)
        {
            CleanupAllCameraShareStateOnStop();
            _lanFastLane.Stop();
        }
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
                    FileName = r.FileName,
                    FileSize = r.FileSize,
                    MimeType = r.MimeType,
                    StoragePath = r.StoragePath,
                    LanToken = r.LanToken,
                    Transport = r.Transport,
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
        await InsertDurableDropAsync(Guid.NewGuid().ToString("D").ToLowerInvariant(), targetDeviceKey, "prism_beam", title, url, null).ConfigureAwait(false);
        LastAckToast = $"Beamed to {(target == "all" ? "Constellation" : TargetName(target))}";
        NotifyStateChanged();
    }

    public void ReportLocalNotice(string message)
    {
        LastAckToast = message;
        NotifyStateChanged();
    }

    public bool IsDropDownloading(string dropId)
    {
        lock (_downloadingDropIds) { return _downloadingDropIds.Contains(dropId); }
    }

    public async Task SendDropAsync(
        string? text,
        string? url = null,
        string? title = null,
        string dropType = "clipboard_text",
        string? targetDeviceKey = null)
    {
        string target = string.IsNullOrWhiteSpace(targetDeviceKey) ? "all" : targetDeviceKey;
        string dropId = Guid.NewGuid().ToString("D").ToLowerInvariant();
        var generic = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Quick Drop", "Shared Link", "Watch Link", "Watch Drop",
            "Clipboard Drop", "Clipboard", "Clipboard Link", "Clipboard Text"
        };
        string? normalizedTitle = !string.IsNullOrWhiteSpace(title) && !generic.Contains(title.Trim())
            ? title.Trim()
            : null;

        var payload = new Dictionary<string, string>
        {
            ["drop_type"] = dropType,
            ["drop_id"] = dropId
        };
        if (!string.IsNullOrWhiteSpace(text)) payload["text"] = text;
        if (!string.IsNullOrWhiteSpace(url)) payload["url"] = url;
        if (normalizedTitle != null) payload["title"] = normalizedTitle;

        var cmd = new OrbitRemoteCommand
        {
            SourceDeviceKey = LocalDeviceKey,
            SourceDeviceName = LocalDisplayName,
            TargetDeviceKey = target,
            Action = "orbit_drop",
            Payload = payload,
            TtlMs = 30_000
        };
        var previewItem = new OrbitDropItem
        {
            Id = dropId,
            SourceDeviceKey = LocalDeviceKey,
            SourceDeviceName = LocalDisplayName,
            DropType = dropType,
            Title = normalizedTitle,
            Url = url,
            ContentText = text
        };
        var pushExtra = new Dictionary<string, string>
        {
            ["drop_id"] = dropId,
            ["drop_type"] = dropType
        };
        if (!string.IsNullOrWhiteSpace(text)) pushExtra["text"] = text.Length > 400 ? text[..400] : text;
        if (!string.IsNullOrWhiteSpace(url)) pushExtra["url"] = url;
        if (normalizedTitle != null) pushExtra["title"] = normalizedTitle;

        var b = SendBroadcastAsync("cmd", cmd);
        var d = InsertDurableDropAsync(dropId, targetDeviceKey, dropType, normalizedTitle, url, text);
        var p = InvokeRemoteDispatchAsync("wake_drop", target, previewItem.NotificationTitle, previewItem.NotificationBody, dropId, pushExtra);
        await Task.WhenAll(b, d, p).ConfigureAwait(false);
        LastAckToast = $"Drop sent → {(target == "all" ? "Fleet" : TargetName(target))}";
        NotifyStateChanged();
    }

    public async Task SendFileDropAsync(string filePath, string? targetDeviceKey = null)
    {
        const long MaxLanBytes = 250L * 1024L * 1024L;
        const long MaxCloudBytes = 25L * 1024L * 1024L;

        if (!string.IsNullOrWhiteSpace(targetDeviceKey))
        {
            var dev = Devices.FirstOrDefault(d => string.Equals(d.DeviceKey, targetDeviceKey, StringComparison.OrdinalIgnoreCase));
            if (dev?.Platform is OrbitDevicePlatform.Watchos or OrbitDevicePlatform.Wearos)
            {
                ReportLocalNotice("Watches only support Quick Note & URL drops");
                return;
            }
        }

        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            ReportLocalNotice("Selected file does not exist");
            return;
        }
        var fi = new FileInfo(filePath);
        long fileSize = fi.Length;
        if (fileSize <= 0)
        {
            ReportLocalNotice("Cannot send empty file");
            return;
        }

        string fileName = fi.Name;
        string mimeType = MimeTypeForExtension(fi.Extension);
        string target = string.IsNullOrWhiteSpace(targetDeviceKey) ? "all" : targetDeviceKey;
        bool useLan = !string.IsNullOrWhiteSpace(targetDeviceKey)
            && await _lanFastLane.ProbePeerAsync(target).ConfigureAwait(false);

        if (useLan && fileSize > MaxLanBytes)
        {
            ReportLocalNotice("File exceeds 250 MB LAN limit");
            return;
        }
        if (!useLan && fileSize > MaxCloudBytes)
        {
            ReportLocalNotice("File exceeds 25 MB Cloud limit (enable LAN for up to 250 MB)");
            return;
        }

        string dropId = Guid.NewGuid().ToString("D").ToLowerInvariant();
        string transport = "cloud";
        string? storagePath = null;
        string? lanToken = null;

        if (useLan)
        {
            transport = "lan";
            lanToken = Guid.NewGuid().ToString("N").ToLowerInvariant();
            _hostedFileTokensByDropId[dropId] = lanToken;
            _lanFastLane.RegisterHostedFile(lanToken, filePath, fileName, fileSize);
        }
        else
        {
            string? uid = _activeUserId ?? _supabaseClient.Auth.CurrentUser?.Id?.ToLowerInvariant();
            string? token = _supabaseClient.Auth.CurrentSession?.AccessToken;
            if (string.IsNullOrWhiteSpace(uid) || string.IsNullOrWhiteSpace(token))
            {
                ReportLocalNotice("Sign in required for Cloud File Drop");
                return;
            }
            string rawExt = new string(fi.Extension.TrimStart('.').ToLowerInvariant().Where(c => (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9')).Take(10).ToArray());
            string asciiBlob = string.IsNullOrEmpty(rawExt) ? "blob.bin" : $"blob.{rawExt}";
            string remotePath = $"{uid}/{dropId}/{asciiBlob}";
            string uploadUrl = $"{Secrets.SupabaseUrl.TrimEnd('/')}/storage/v1/object/orbit-drops/{remotePath}";
            IsUploadingFile = true;
            NotifyStateChanged();
            try
            {
                await using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, 65_536, useAsync: true);
                using var content = new StreamContent(fs, 65_536);
                content.Headers.ContentType = new MediaTypeHeaderValue(mimeType);
                using var req = new HttpRequestMessage(HttpMethod.Post, uploadUrl);
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                req.Headers.Add("apikey", Secrets.SupabaseKey);
                req.Headers.Add("x-upsert", "true");
                req.Content = content;
                using var resp = await _httpClient.SendAsync(req).ConfigureAwait(false);
                if (!resp.IsSuccessStatusCode)
                {
                    ReportLocalNotice($"File upload failed (HTTP {(int)resp.StatusCode})");
                    return;
                }
                storagePath = remotePath;
            }
            catch (Exception ex)
            {
                ReportLocalNotice($"Upload failed: {ex.Message}");
                return;
            }
            finally
            {
                IsUploadingFile = false;
                NotifyStateChanged();
            }
        }

        var payload = new Dictionary<string, string>
        {
            ["drop_type"] = "file",
            ["drop_id"] = dropId,
            ["file_name"] = fileName,
            ["file_size"] = fileSize.ToString(),
            ["mime_type"] = mimeType,
            ["transport"] = transport
        };
        if (storagePath != null) payload["storage_path"] = storagePath;
        if (lanToken != null) payload["lan_token"] = lanToken;

        var cmd = new OrbitRemoteCommand
        {
            SourceDeviceKey = LocalDeviceKey,
            SourceDeviceName = LocalDisplayName,
            TargetDeviceKey = target,
            Action = "orbit_drop",
            Payload = payload,
            TtlMs = 45_000
        };
        var previewItem = new OrbitDropItem
        {
            Id = dropId,
            SourceDeviceKey = LocalDeviceKey,
            SourceDeviceName = LocalDisplayName,
            DropType = "file",
            FileName = fileName,
            FileSize = fileSize,
            MimeType = mimeType,
            StoragePath = storagePath,
            LanToken = lanToken,
            Transport = transport
        };
        var pushExtra = new Dictionary<string, string>
        {
            ["drop_id"] = dropId,
            ["drop_type"] = "file",
            ["file_name"] = fileName,
            ["file_size"] = fileSize.ToString(),
            ["transport"] = transport,
            ["exclude_watches"] = "true"
        };

        await Task.WhenAll(
            SendBroadcastAsync("cmd", cmd),
            InsertDurableDropAsync(dropId, targetDeviceKey, "file", fileName, null, null, fileName, fileSize, mimeType, storagePath, lanToken, transport),
            InvokeRemoteDispatchAsync("wake_drop", target, previewItem.NotificationTitle, previewItem.NotificationBody, dropId, pushExtra)
        ).ConfigureAwait(false);
        ReportLocalNotice($"Sent {fileName} → {(target == "all" ? "Fleet" : TargetName(target))} ({transport.ToUpperInvariant()})");
    }

    public async Task<string?> DownloadFileDropAsync(OrbitDropItem drop)
    {
        lock (_downloadingDropIds) { _downloadingDropIds.Add(drop.Id); }
        NotifyStateChanged();
        try
        {
            string safeName = string.Join("_", (drop.FileName ?? drop.Title ?? "OrbitDrop.bin").Split(Path.GetInvalidFileNameChars()));
            string downloadsDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                "Downloads",
                "Orbit");
            Directory.CreateDirectory(downloadsDir);
            string destPath = Path.Combine(downloadsDir, safeName);
            if (File.Exists(destPath))
            {
                string stem = Path.GetFileNameWithoutExtension(safeName);
                string ext = Path.GetExtension(safeName);
                destPath = Path.Combine(downloadsDir, $"{stem}_{drop.Id[..Math.Min(6, drop.Id.Length)]}{ext}");
            }

            if (!string.IsNullOrWhiteSpace(drop.LanToken) && _lanFastLane.HasPeer(drop.SourceDeviceKey))
            {
                bool lanOk = await _lanFastLane.DownloadFileAsync(drop.LanToken, drop.SourceDeviceKey, destPath).ConfigureAwait(false);
                if (lanOk && File.Exists(destPath)) return destPath;
            }

            if (string.IsNullOrWhiteSpace(drop.StoragePath)) return null;
            string? token = _supabaseClient.Auth.CurrentSession?.AccessToken;
            if (string.IsNullOrWhiteSpace(token)) return null;

            string url = $"{Secrets.SupabaseUrl.TrimEnd('/')}/storage/v1/object/authenticated/orbit-drops/{drop.StoragePath.TrimStart('/')}";
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            req.Headers.Add("apikey", Secrets.SupabaseKey);

            using var resp = await _httpClient.SendAsync(req, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) return null;

            await using var src = await resp.Content.ReadAsStreamAsync().ConfigureAwait(false);
            await using var fs = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None, 65_536, useAsync: true);
            await src.CopyToAsync(fs, 65_536).ConfigureAwait(false);
            await fs.FlushAsync().ConfigureAwait(false);
            return destPath;
        }
        catch
        {
            return null;
        }
        finally
        {
            lock (_downloadingDropIds) { _downloadingDropIds.Remove(drop.Id); }
            NotifyStateChanged();
        }
    }

    private static string MimeTypeForExtension(string ext) => ext.Trim().ToLowerInvariant() switch
    {
        ".pdf" => "application/pdf",
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".webp" => "image/webp",
        ".txt" or ".md" or ".log" or ".csv" => "text/plain",
        ".json" => "application/json",
        ".zip" => "application/zip",
        ".mp4" or ".m4v" => "video/mp4",
        ".mp3" => "audio/mpeg",
        _ => "application/octet-stream"
    };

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
        try { _autoLanReleaseCts?.Cancel(); _autoLanReleaseCts?.Dispose(); } catch { }
        _autoLanReleaseCts = null;
        _lanAutoEnabledForCameraShare = false;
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

    private async Task EnsureLanFastLaneForCameraShareAsync()
    {
        try { _autoLanReleaseCts?.Cancel(); _autoLanReleaseCts?.Dispose(); } catch { }
        _autoLanReleaseCts = null;
        if (_lanFastLane.IsEnabled)
        {
            LanFastLaneEnabled = true;
            return;
        }
        string? uid = _activeUserId ?? _supabaseClient.Auth.CurrentUser?.Id?.ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(uid)) return;
        _lanAutoEnabledForCameraShare = true;
        LanFastLaneEnabled = true;
        await _lanFastLane.StartAsync(uid, LocalDeviceKey, "windows").ConfigureAwait(false);
        NotifyStateChanged();
    }

    private void ReleaseLanFastLaneIfAutoEnabled()
    {
        try { _autoLanReleaseCts?.Cancel(); _autoLanReleaseCts?.Dispose(); } catch { }
        _autoLanReleaseCts = null;
        if (!_lanAutoEnabledForCameraShare) return;
        lock (_cameraLock)
        {
            if (_activeIncomingCameras.Count > 0) return;
        }
        var cts = new CancellationTokenSource();
        _autoLanReleaseCts = cts;
        var ct = cts.Token;
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(45), ct).ConfigureAwait(false);
                if (ct.IsCancellationRequested || !_lanAutoEnabledForCameraShare) return;
                lock (_cameraLock)
                {
                    if (_activeIncomingCameras.Count > 0) return;
                }
                _lanAutoEnabledForCameraShare = false;
                _lanFastLane.Stop();
                LanFastLaneEnabled = LoadLanFastLanePreference();
                NotifyStateChanged();
            }
            catch { }
        }, ct);
    }

    private void CleanupAllCameraShareStateOnStop()
    {
        try { _autoLanReleaseCts?.Cancel(); _autoLanReleaseCts?.Dispose(); } catch { }
        _autoLanReleaseCts = null;
        _incomingFpsTimer?.Dispose();
        _incomingFpsTimer = null;
        foreach (var kv in _incomingCameraCts)
        {
            try { kv.Value.Cancel(); kv.Value.Dispose(); } catch { }
        }
        _incomingCameraCts.Clear();
        _incomingFrameCounts.Clear();
        lock (_cameraLock)
        {
            _activeIncomingCameras.Clear();
        }
        PendingCameraInvite = null;
        IsMultiCamDirectorPresented = false;
        if (_lanAutoEnabledForCameraShare)
        {
            _lanAutoEnabledForCameraShare = false;
            LanFastLaneEnabled = LoadLanFastLanePreference();
        }
    }

    public async Task AcceptCameraShareAsync(OrbitCameraShareInvite invite)
    {
        if (PendingCameraInvite?.SessionId == invite.SessionId)
        {
            PendingCameraInvite = null;
        }
        await EnsureLanFastLaneForCameraShareAsync().ConfigureAwait(false);

        string? evictedSessionId = null;
        lock (_cameraLock)
        {
            var sameDevice = _activeIncomingCameras.FirstOrDefault(c => string.Equals(c.DeviceKey, invite.SourceDeviceKey, StringComparison.OrdinalIgnoreCase));
            if (sameDevice != null)
            {
                evictedSessionId = sameDevice.SessionId;
            }
        }
        if (evictedSessionId != null)
        {
            RemoveIncomingCameraLocalState(evictedSessionId);
        }

        while (true)
        {
            string? oldestId = null;
            lock (_cameraLock)
            {
                if (_activeIncomingCameras.Count >= 3)
                {
                    oldestId = _activeIncomingCameras[0].SessionId;
                }
            }
            if (oldestId == null) break;
            await DisconnectIncomingCameraAsync(oldestId).ConfigureAwait(false);
        }

        var session = new OrbitCameraStreamSession
        {
            SessionId = invite.SessionId,
            CameraToken = invite.CameraToken,
            DeviceKey = invite.SourceDeviceKey,
            DeviceName = invite.SourceDeviceName,
            Platform = invite.SourcePlatform,
            Facing = invite.Facing,
            AvailableZooms = invite.AvailableZooms.ToList(),
            StatusText = "Discovering LAN peer..."
        };
        lock (_cameraLock)
        {
            _activeIncomingCameras.Add(session);
        }
        IsMultiCamDirectorPresented = true;
        EnsureIncomingFpsTimer();
        NotifyStateChanged();

        var acceptCmd = new OrbitRemoteCommand
        {
            SourceDeviceKey = LocalDeviceKey,
            SourceDeviceName = LocalDisplayName,
            TargetDeviceKey = invite.SourceDeviceKey,
            Action = "camera_share",
            Payload = new Dictionary<string, string>
            {
                ["op"] = "accept",
                ["session_id"] = invite.SessionId,
                ["camera_token"] = invite.CameraToken
            },
            TtlMs = 20_000
        };
        await SendSignalingAsync(acceptCmd).ConfigureAwait(false);
        StartIncomingCameraConnectionLoop(session);
    }

    public async Task DeclineCameraShareAsync(OrbitCameraShareInvite invite)
    {
        if (PendingCameraInvite?.SessionId == invite.SessionId)
        {
            PendingCameraInvite = null;
            NotifyStateChanged();
        }
        var cmd = new OrbitRemoteCommand
        {
            SourceDeviceKey = LocalDeviceKey,
            SourceDeviceName = LocalDisplayName,
            TargetDeviceKey = invite.SourceDeviceKey,
            Action = "camera_share",
            Payload = new Dictionary<string, string>
            {
                ["op"] = "decline",
                ["session_id"] = invite.SessionId
            },
            TtlMs = 15_000
        };
        await SendSignalingAsync(cmd).ConfigureAwait(false);
    }

    public async Task DisconnectIncomingCameraAsync(string sessionId)
    {
        string? targetKey = null;
        lock (_cameraLock)
        {
            targetKey = _activeIncomingCameras.FirstOrDefault(c => c.SessionId == sessionId)?.DeviceKey;
        }
        RemoveIncomingCameraLocalState(sessionId);
        lock (_cameraLock)
        {
            if (_activeIncomingCameras.Count == 0) IsMultiCamDirectorPresented = false;
        }
        NotifyStateChanged();

        if (!string.IsNullOrWhiteSpace(targetKey))
        {
            var cmd = new OrbitRemoteCommand
            {
                SourceDeviceKey = LocalDeviceKey,
                SourceDeviceName = LocalDisplayName,
                TargetDeviceKey = targetKey,
                Action = "camera_share",
                Payload = new Dictionary<string, string>
                {
                    ["op"] = "stop",
                    ["session_id"] = sessionId
                },
                TtlMs = 15_000
            };
            await SendSignalingAsync(cmd).ConfigureAwait(false);
        }
        ReleaseLanFastLaneIfAutoEnabled();
    }

    public async Task StopAllIncomingCamerasAsync()
    {
        List<OrbitCameraStreamSession> snapshot;
        lock (_cameraLock)
        {
            snapshot = _activeIncomingCameras.ToList();
        }
        foreach (var s in snapshot)
        {
            RemoveIncomingCameraLocalState(s.SessionId);
        }
        IsMultiCamDirectorPresented = false;
        NotifyStateChanged();

        foreach (var s in snapshot)
        {
            var cmd = new OrbitRemoteCommand
            {
                SourceDeviceKey = LocalDeviceKey,
                SourceDeviceName = LocalDisplayName,
                TargetDeviceKey = s.DeviceKey,
                Action = "camera_share",
                Payload = new Dictionary<string, string>
                {
                    ["op"] = "stop",
                    ["session_id"] = s.SessionId
                },
                TtlMs = 15_000
            };
            await SendSignalingAsync(cmd).ConfigureAwait(false);
        }
        ReleaseLanFastLaneIfAutoEnabled();
    }

    public void RetryIncomingCamera(string sessionId)
    {
        OrbitCameraStreamSession? session = null;
        lock (_cameraLock)
        {
            session = _activeIncomingCameras.FirstOrDefault(c => c.SessionId == sessionId);
            if (session != null)
            {
                session.IsConnected = false;
                session.Fps = 0;
                session.StatusText = "Reconnecting LAN...";
            }
        }
        if (session == null) return;
        NotifyStateChanged();
        StartIncomingCameraConnectionLoop(session);
    }

    public async Task SendCameraControlAsync(string sessionId, string targetDeviceKey, string cmd, string? value = null, long? syncTsMs = null)
    {
        var payload = new Dictionary<string, string>
        {
            ["op"] = "control",
            ["session_id"] = sessionId,
            ["cmd"] = cmd
        };
        if (value != null) payload["value"] = value;
        if (syncTsMs.HasValue) payload["sync_ts_ms"] = syncTsMs.Value.ToString();

        var remote = new OrbitRemoteCommand
        {
            SourceDeviceKey = LocalDeviceKey,
            SourceDeviceName = LocalDisplayName,
            TargetDeviceKey = targetDeviceKey,
            Action = "camera_share",
            Payload = payload,
            TtlMs = 15_000
        };
        await SendSignalingAsync(remote).ConfigureAwait(false);
    }

    public async Task SendRecordAllCamerasAsync(bool start)
    {
        List<OrbitCameraStreamSession> snapshot;
        lock (_cameraLock)
        {
            snapshot = _activeIncomingCameras.ToList();
        }
        if (snapshot.Count == 0) return;
        long syncTs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + 250;
        string cmdName = start ? "rec_start" : "rec_stop";
        await Task.WhenAll(snapshot.Select(s => SendCameraControlAsync(s.SessionId, s.DeviceKey, cmdName, null, syncTs))).ConfigureAwait(false);
    }

    private void RemoveIncomingCameraLocalState(string sessionId)
    {
        if (_incomingCameraCts.TryRemove(sessionId, out var cts))
        {
            try { cts.Cancel(); cts.Dispose(); } catch { }
        }
        _incomingFrameCounts.TryRemove(sessionId, out _);
        lock (_cameraLock)
        {
            _activeIncomingCameras.RemoveAll(c => c.SessionId == sessionId);
            if (_activeIncomingCameras.Count == 0)
            {
                _incomingFpsTimer?.Dispose();
                _incomingFpsTimer = null;
            }
        }
        IncomingCameraClosed?.Invoke(sessionId);
    }

    private void EnsureIncomingFpsTimer()
    {
        if (_incomingFpsTimer != null) return;
        _incomingFpsTimer = new Timer(_ =>
        {
            bool changed = false;
            lock (_cameraLock)
            {
                foreach (var s in _activeIncomingCameras)
                {
                    int fps = 0;
                    if (_incomingFrameCounts.TryGetValue(s.SessionId, out int c))
                    {
                        fps = c;
                        _incomingFrameCounts[s.SessionId] = 0;
                    }
                    if (s.Fps != fps)
                    {
                        s.Fps = fps;
                        changed = true;
                    }
                }
            }
            if (changed) NotifyStateChanged();
        }, null, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
    }

    private void StartIncomingCameraConnectionLoop(OrbitCameraStreamSession session, int attempt = 0)
    {
        string sid = session.SessionId;
        if (_incomingCameraCts.TryRemove(sid, out var oldCts))
        {
            try { oldCts.Cancel(); oldCts.Dispose(); } catch { }
        }
        var cts = new CancellationTokenSource();
        _incomingCameraCts[sid] = cts;
        var ct = cts.Token;

        _ = Task.Run(async () =>
        {
            try
            {
                await EnsureLanFastLaneForCameraShareAsync().ConfigureAwait(false);
                var deadline = DateTime.UtcNow.AddSeconds(15);
                while (!ct.IsCancellationRequested && DateTime.UtcNow < deadline)
                {
                    if (_lanFastLane.HasPeer(session.DeviceKey)) break;
                    await Task.Delay(300, ct).ConfigureAwait(false);
                }
                if (ct.IsCancellationRequested) return;

                if (!_lanFastLane.HasPeer(session.DeviceKey))
                {
                    lock (_cameraLock)
                    {
                        var cur = _activeIncomingCameras.FirstOrDefault(c => c.SessionId == sid);
                        if (cur != null)
                        {
                            cur.IsConnected = false;
                            cur.StatusText = "LAN peer not found (same Wi-Fi?)";
                        }
                    }
                    NotifyStateChanged();
                    return;
                }

                lock (_cameraLock)
                {
                    var cur = _activeIncomingCameras.FirstOrDefault(c => c.SessionId == sid);
                    if (cur != null) cur.StatusText = "Connecting LAN stream...";
                }
                NotifyStateChanged();

                var connectStart = DateTime.UtcNow;
                bool retrying = false;
                await _lanFastLane.SubscribeCameraStreamAsync(
                    session.CameraToken,
                    session.DeviceKey,
                    onFrame: bytes =>
                    {
                        _incomingFrameCounts.AddOrUpdate(sid, 1, (_, prev) => prev + 1);
                        IncomingCameraFrameReceived?.Invoke(sid, bytes);
                    },
                    onConnected: connected =>
                    {
                        if (!connected && attempt < 2 && (DateTime.UtcNow - connectStart).TotalSeconds < 3.0)
                        {
                            retrying = true;
                        }
                        lock (_cameraLock)
                        {
                            var cur = _activeIncomingCameras.FirstOrDefault(c => c.SessionId == sid);
                            if (cur != null)
                            {
                                cur.IsConnected = connected;
                                cur.StatusText = connected
                                    ? "Live · LAN"
                                    : (retrying ? "Retrying stream..." : "Stream disconnected");
                            }
                        }
                        NotifyStateChanged();
                    },
                    ct).ConfigureAwait(false);

                if (retrying && !ct.IsCancellationRequested)
                {
                    await Task.Delay(600, ct).ConfigureAwait(false);
                    OrbitCameraStreamSession? current = null;
                    lock (_cameraLock)
                    {
                        current = _activeIncomingCameras.FirstOrDefault(c => c.SessionId == sid);
                    }
                    if (current != null && !ct.IsCancellationRequested)
                    {
                        StartIncomingCameraConnectionLoop(current, attempt + 1);
                    }
                }
            }
            catch { }
        }, ct);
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
        if (_hostedFileTokensByDropId.Remove(drop.Id, out var hostedTok))
        {
            _lanFastLane.UnregisterHostedFile(hostedTok);
        }
        NotifyStateChanged();

        string? uid = _activeUserId;
        if (string.IsNullOrWhiteSpace(uid)) return;
        try
        {
            if (!string.IsNullOrWhiteSpace(drop.StoragePath))
            {
                string? token = _supabaseClient.Auth.CurrentSession?.AccessToken;
                if (!string.IsNullOrWhiteSpace(token))
                {
                    using var req = new HttpRequestMessage(
                        HttpMethod.Delete,
                        $"{Secrets.SupabaseUrl.TrimEnd('/')}/storage/v1/object/orbit-drops/{drop.StoragePath.TrimStart('/')}");
                    req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                    req.Headers.Add("apikey", Secrets.SupabaseKey);
                    using var _ = await _httpClient.SendAsync(req).ConfigureAwait(false);
                }
            }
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
            NowPlaying = _cachedNowPlaying,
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
        NowPlaying = p.NowPlaying,
        LoreenVeil = p.LoreenVeil,
        LastInteractionMs = p.LastInteractionMs,
        Capabilities = p.Capabilities
    };

    private async Task InitGsmtcWatcherAsync()
    {
        try
        {
            await RefreshNowPlayingAsync(publishIfChanged: false).ConfigureAwait(false);
            if (_gsmtcManager != null) return;
            _gsmtcManager = await Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            if (_gsmtcManager == null) return;
            _gsmtcManager.CurrentSessionChanged += OnGsmtcCurrentSessionChanged;
            AttachGsmtcSession(_gsmtcManager.GetCurrentSession());
        }
        catch { }
    }

    private void DetachGsmtcWatcher()
    {
        try
        {
            if (_gsmtcSession != null)
            {
                _gsmtcSession.MediaPropertiesChanged -= OnGsmtcSessionChanged;
                _gsmtcSession.PlaybackInfoChanged -= OnGsmtcSessionChanged;
                _gsmtcSession = null;
            }
            if (_gsmtcManager != null)
            {
                _gsmtcManager.CurrentSessionChanged -= OnGsmtcCurrentSessionChanged;
                _gsmtcManager = null;
            }
        }
        catch { }
    }

    private void AttachGsmtcSession(Windows.Media.Control.GlobalSystemMediaTransportControlsSession? session)
    {
        if (_gsmtcSession != null)
        {
            try
            {
                _gsmtcSession.MediaPropertiesChanged -= OnGsmtcSessionChanged;
                _gsmtcSession.PlaybackInfoChanged -= OnGsmtcSessionChanged;
            }
            catch { }
        }
        _gsmtcSession = session;
        if (_gsmtcSession != null)
        {
            try
            {
                _gsmtcSession.MediaPropertiesChanged += OnGsmtcSessionChanged;
                _gsmtcSession.PlaybackInfoChanged += OnGsmtcSessionChanged;
            }
            catch { }
        }
    }

    private void OnGsmtcCurrentSessionChanged(Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager sender, Windows.Media.Control.CurrentSessionChangedEventArgs args)
    {
        try { AttachGsmtcSession(sender.GetCurrentSession()); } catch { }
        ScheduleNowPlayingRefresh();
    }

    private void OnGsmtcSessionChanged(Windows.Media.Control.GlobalSystemMediaTransportControlsSession sender, object args) => ScheduleNowPlayingRefresh();

    private void ScheduleNowPlayingRefresh()
    {
        _mediaDebounceTimer?.Dispose();
        _mediaDebounceTimer = new Timer(_ => _ = RefreshNowPlayingAsync(publishIfChanged: true), null, TimeSpan.FromMilliseconds(1500), Timeout.InfiniteTimeSpan);
    }

    private async Task RefreshNowPlayingAsync(bool publishIfChanged)
    {
        var next = await WindowsSystemRemoteController.ReadCurrentNowPlayingAsync().ConfigureAwait(false);
        string prevSig = _cachedNowPlaying == null ? "" : $"{_cachedNowPlaying.Title}|{_cachedNowPlaying.Artist}|{_cachedNowPlaying.App}|{_cachedNowPlaying.Status}";
        string nextSig = next == null ? "" : $"{next.Title}|{next.Artist}|{next.App}|{next.Status}";
        if (string.Equals(prevSig, nextSig, StringComparison.Ordinal)) return;
        _cachedNowPlaying = next;
        if (publishIfChanged && IsConnected)
            await PublishPresenceNowAsync().ConfigureAwait(false);
    }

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
                    cmd.Payload.TryGetValue("drop_id", out var dId);
                    cmd.Payload.TryGetValue("title", out var title);
                    cmd.Payload.TryGetValue("url", out var url);
                    cmd.Payload.TryGetValue("text", out var text);
                    cmd.Payload.TryGetValue("file_name", out var fName);
                    cmd.Payload.TryGetValue("file_size", out var fSizeStr);
                    cmd.Payload.TryGetValue("mime_type", out var fMime);
                    cmd.Payload.TryGetValue("storage_path", out var sPath);
                    cmd.Payload.TryGetValue("lan_token", out var lTok);
                    cmd.Payload.TryGetValue("transport", out var trans);
                    long? fSize = long.TryParse(fSizeStr, out var parsedSize) ? parsedSize : null;
                    var item = new OrbitDropItem
                    {
                        Id = !string.IsNullOrWhiteSpace(dId) ? dId : Guid.NewGuid().ToString("D").ToLowerInvariant(),
                        SourceDeviceKey = cmd.SourceDeviceKey,
                        SourceDeviceName = cmd.SourceDeviceName,
                        TargetDeviceKey = cmd.TargetDeviceKey == "all" ? null : cmd.TargetDeviceKey,
                        DropType = string.IsNullOrWhiteSpace(dType) ? "clipboard_text" : dType,
                        Title = title,
                        Url = url,
                        ContentText = text,
                        FileName = fName,
                        FileSize = fSize,
                        MimeType = fMime,
                        StoragePath = sPath,
                        LanToken = lTok,
                        Transport = trans
                    };
                    PrependUniqueDrop(item);
                    LastAckToast = $"{cmd.SourceDeviceName}: {item.NotificationBody}";
                    NotifyStateChanged();
                    if (MarkDropNotified(item.Id))
                    {
                        try { DropReceived?.Invoke(item); } catch { }
                    }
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
                    if (ok)
                    {
                        _ = Task.Run(async () =>
                        {
                            await Task.Delay(350).ConfigureAwait(false);
                            await RefreshNowPlayingAsync(publishIfChanged: true).ConfigureAwait(false);
                        });
                    }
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

                case "camera_share":
                {
                    HandleCameraShareCommand(cmd);
                    break;
                }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[OrbitConstellation] HandleBroadcastAsync error: {ex.Message}");
        }
    }

    private void HandleCameraShareCommand(OrbitRemoteCommand cmd)
    {
        string op = cmd.Payload.TryGetValue("op", out var opVal) ? opVal : string.Empty;
        string sid = cmd.Payload.TryGetValue("session_id", out var sidVal) ? sidVal : string.Empty;
        switch (op)
        {
            case "invite":
            {
                string token = cmd.Payload.TryGetValue("camera_token", out var tokVal) ? tokVal : string.Empty;
                if (string.IsNullOrWhiteSpace(sid) || string.IsNullOrWhiteSpace(token)) return;
                if (!_processedCmdSet.Add($"cam_inv_{sid}")) return;
                string facing = cmd.Payload.TryGetValue("facing", out var fVal) ? fVal : "back";
                string? platRaw = cmd.Payload.TryGetValue("platform", out var pVal) ? pVal : null;
                string? zoomRaw = cmd.Payload.TryGetValue("zoom_options", out var zVal) ? zVal : null;
                var platform = !string.IsNullOrWhiteSpace(platRaw)
                    ? OrbitDevicePlatformExtensions.FromWireValue(platRaw)
                    : (Devices.FirstOrDefault(d => string.Equals(d.DeviceKey, cmd.SourceDeviceKey, StringComparison.OrdinalIgnoreCase))?.Platform ?? OrbitDevicePlatform.Ios);
                var invite = new OrbitCameraShareInvite
                {
                    SessionId = sid,
                    CameraToken = token,
                    SourceDeviceKey = cmd.SourceDeviceKey,
                    SourceDeviceName = cmd.SourceDeviceName,
                    SourcePlatform = platform,
                    Facing = facing,
                    AvailableZooms = OrbitConstellationEngine.ParseZoomOptions(zoomRaw)
                };
                PendingCameraInvite = invite;
                LastAckToast = $"{cmd.SourceDeviceName} wants to share camera";
                CameraInviteReceived?.Invoke(invite);
                _ = Task.Run(async () =>
                {
                    await EnsureLanFastLaneForCameraShareAsync().ConfigureAwait(false);
                    ReleaseLanFastLaneIfAutoEnabled();
                });
                NotifyStateChanged();
                break;
            }

            case "stop":
            {
                if (PendingCameraInvite?.SessionId == sid)
                {
                    PendingCameraInvite = null;
                }
                bool removed = false;
                lock (_cameraLock)
                {
                    removed = _activeIncomingCameras.Any(c => c.SessionId == sid);
                }
                if (removed)
                {
                    RemoveIncomingCameraLocalState(sid);
                    lock (_cameraLock)
                    {
                        if (_activeIncomingCameras.Count == 0) IsMultiCamDirectorPresented = false;
                    }
                    ReleaseLanFastLaneIfAutoEnabled();
                    LastAckToast = $"{cmd.SourceDeviceName} stopped camera share";
                }
                NotifyStateChanged();
                break;
            }

            case "status":
            {
                lock (_cameraLock)
                {
                    var cur = _activeIncomingCameras.FirstOrDefault(c => c.SessionId == sid);
                    if (cur != null)
                    {
                        if (cmd.Payload.TryGetValue("facing", out var f)) cur.Facing = f;
                        if (cmd.Payload.TryGetValue("zoom", out var z) && double.TryParse(z, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var parsedZoom)) cur.Zoom = parsedZoom;
                        if (cmd.Payload.TryGetValue("zoom_options", out var zo) && !string.IsNullOrWhiteSpace(zo))
                            cur.AvailableZooms = OrbitConstellationEngine.ParseZoomOptions(zo);
                        if (cmd.Payload.TryGetValue("torch_on", out var t)) cur.TorchOn = t == "true";
                        if (cmd.Payload.TryGetValue("is_recording", out var r)) cur.IsRecording = r == "true";
                        if (cur.IsRecording && cmd.Payload.TryGetValue("rec_started_at_ms", out var rts) && long.TryParse(rts, out var parsedRts))
                            cur.RecStartedAtMs = parsedRts;
                        else if (!cur.IsRecording)
                            cur.RecStartedAtMs = null;
                    }
                }
                NotifyStateChanged();
                break;
            }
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

    private async Task SendSignalingAsync(OrbitRemoteCommand cmd)
    {
        var jPayload = JObject.FromObject(cmd);
        if (LanFastLaneEnabled && !string.IsNullOrWhiteSpace(cmd.TargetDeviceKey) &&
            !string.Equals(cmd.TargetDeviceKey, "all", StringComparison.OrdinalIgnoreCase))
        {
            await _lanFastLane.SendAsync("cmd", jPayload, cmd.TargetDeviceKey).ConfigureAwait(false);
        }
        if (_broadcast == null) return;
        try
        {
            var dict = jPayload.ToObject<Dictionary<string, object>>() ?? new Dictionary<string, object>();
            var envelope = new OrbitRealtimeBroadcast
            {
                Type = "broadcast",
                Event = "cmd",
                Payload = dict
            };
            await _broadcast.Send("cmd", envelope).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[OrbitConstellation] Signaling broadcast error: {ex.Message}");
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
                Id = ComputeDeterministicDeviceId(uid, LocalDeviceKey),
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
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[OrbitConstellation] Upsert orbit_devices warning: {ex.Message}");
        }
    }

    private bool MarkDropNotified(string dropId)
    {
        if (string.IsNullOrWhiteSpace(dropId)) return false;
        lock (_notifiedDropSet)
        {
            if (!_notifiedDropSet.Add(dropId)) return false;
            _notifiedDropOrder.Enqueue(dropId);
            while (_notifiedDropOrder.Count > 200)
            {
                _notifiedDropSet.Remove(_notifiedDropOrder.Dequeue());
            }
            return true;
        }
    }

    private async Task InsertDurableDropAsync(
        string id,
        string? targetDeviceKey,
        string dropType,
        string? title,
        string? url,
        string? contentText,
        string? fileName = null,
        long? fileSize = null,
        string? mimeType = null,
        string? storagePath = null,
        string? lanToken = null,
        string transport = "cloud")
    {
        string? uid = _activeUserId;
        if (string.IsNullOrWhiteSpace(uid)) return;
        try
        {
            var row = new OrbitDropRecord
            {
                Id = id,
                UserId = uid,
                SourceDeviceKey = LocalDeviceKey,
                SourceDeviceName = LocalDisplayName,
                TargetDeviceKey = targetDeviceKey == "all" ? null : targetDeviceKey,
                DropType = dropType,
                Title = title,
                Url = url,
                ContentText = contentText,
                FileName = fileName,
                FileSize = fileSize,
                MimeType = mimeType,
                StoragePath = storagePath,
                LanToken = lanToken,
                Transport = transport,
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
