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

    [JsonProperty("now_playing", NullValueHandling = NullValueHandling.Ignore)]
    public OrbitNowPlaying? NowPlaying { get; set; }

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
    private int _heartbeatTick;
    private string _lastLoggedPeerSig = string.Empty;
    private DateTime _lastDbUpsertUtc = DateTime.MinValue;
    private string _lastDbSig = string.Empty;
    private bool _isConnected;
    private int _heartbeatRunning;
    private readonly SemaphoreSlim _startLock = new(1, 1);
    private readonly SemaphoreSlim _presenceTrackLock = new(1, 1);
    private readonly SemaphoreSlim _refreshLock = new(1, 1);
    private readonly object _fleetLock = new();
    private List<OrbitDeviceRecord> _dbRecords = [];
    private readonly Dictionary<string, OrbitPresencePayload> _livePresences = new(StringComparer.OrdinalIgnoreCase);
    private DateTime _lastPresenceTriggeredRefreshUtc = DateTime.MinValue;
    private readonly HashSet<string> _processedCmdIds = new(StringComparer.OrdinalIgnoreCase);
    private readonly Queue<string> _processedCmdOrder = new();
    private readonly Supabase.Gotrue.Interfaces.IGotrueClient<Supabase.Gotrue.User, Supabase.Gotrue.Session>.AuthEventHandler _authListener;
    private readonly Action _wakeHandler;

    public string LocalDeviceKey { get; }
    public string LocalDisplayName { get; }
    public bool IsConnected => _isConnected && _channel != null && _channel.IsJoined && _supabase.Realtime.Socket?.IsConnected == true;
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

        _authListener = (authSender, state) =>
        {
            if (state == Supabase.Gotrue.Constants.AuthState.SignedIn)
            {
                _ = Task.Run(StartAsync);
            }
            else if (state == Supabase.Gotrue.Constants.AuthState.SignedOut)
            {
                _ = Task.Run(StopAsync);
            }
            else if (state == Supabase.Gotrue.Constants.AuthState.TokenRefreshed)
            {
                var token = _supabase.Auth.CurrentSession?.AccessToken;
                if (!string.IsNullOrWhiteSpace(token))
                {
                    try { _supabase.Realtime.SetAuth(token); } catch { }
                }
                if (!App.IsPausedForPower)
                {
                    _ = Task.Run(async () =>
                    {
                        try
                        {
                            await Task.Delay(350).ConfigureAwait(false);
                            if (App.IsPausedForPower) return;
                            if (!IsConnected)
                            {
                                await StartAsync(forceRecreate: true).ConfigureAwait(false);
                            }
                            else
                            {
                                var tracked = await PublishPresenceNowAsync().ConfigureAwait(false);
                                if (!tracked && !App.IsPausedForPower)
                                    await StartAsync(forceRecreate: true).ConfigureAwait(false);
                            }
                        }
                        catch (Exception ex)
                        {
                            Console.Error.WriteLine($"[LinuxOrbit] TokenRefreshed recovery warning: {ex.Message}");
                        }
                    });
                }
            }
        };
        try { _supabase.Auth.AddStateChangedListener(_authListener); } catch { }

        _wakeHandler = () =>
        {
            if (App.IsPausedForPower || string.IsNullOrWhiteSpace(_supabase.Auth.CurrentUser?.Id)) return;
            _ = Task.Run(async () =>
            {
                try
                {
                    await StartAsync(forceRecreate: true).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine($"[LinuxOrbit] Wake reconnect warning: {ex.Message}");
                }
            });
        };
        try { _sessionGuardian.OnSystemWakeDetected += _wakeHandler; } catch { }

        try
        {
            _supabase.Realtime.AddStateChangedHandler((rtSender, state) =>
            {
                if (state == Supabase.Realtime.Constants.SocketState.Open)
                {
                    if (!IsConnected && !App.IsPausedForPower && !string.IsNullOrWhiteSpace(_supabase.Auth.CurrentUser?.Id))
                    {
                        _ = Task.Run(async () =>
                        {
                            try
                            {
                                await Task.Delay(500).ConfigureAwait(false);
                                if (!IsConnected && !App.IsPausedForPower)
                                    await StartAsync(forceRecreate: true).ConfigureAwait(false);
                            }
                            catch (Exception ex)
                            {
                                Console.Error.WriteLine($"[LinuxOrbit] Socket Open reconnect warning: {ex.Message}");
                            }
                        });
                    }
                }
                else if (state is Supabase.Realtime.Constants.SocketState.Close or Supabase.Realtime.Constants.SocketState.Error)
                {
                    if (_isConnected)
                    {
                        _isConnected = false;
                        StateChanged?.Invoke();
                    }
                }
            });
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[LinuxOrbit] Realtime state handler warning: {ex.Message}");
        }
    }

    public async Task ForceResyncPresenceAsync(bool forceReconnect = false)
    {
        if (App.IsPausedForPower) return;

        try
        {
            await _sessionGuardian.EnsureValidSessionAsync(forceRefresh: false)
                .WaitAsync(TimeSpan.FromSeconds(8))
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[LinuxOrbit] ForceResync session check warning: {ex.Message}");
        }

        bool needReconnect = forceReconnect || !IsConnected || _presence == null;
        if (!needReconnect)
        {
            SyncPresenceFromCurrentState();
            var tracked = await PublishPresenceNowAsync().ConfigureAwait(false);
            if (!tracked)
                needReconnect = true;
        }

        if (needReconnect)
        {
            await StartAsync(forceRecreate: true).ConfigureAwait(false);
        }
    }

    public Task StartAsync() => StartAsync(forceRecreate: false);

    public async Task StartAsync(bool forceRecreate)
    {
        var userId = _supabase.Auth.CurrentUser?.Id?.ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(userId) || App.IsPausedForPower) return;
        if (!forceRecreate && IsConnected && _activeUserId == userId)
        {
            SyncPresenceFromCurrentState();
            await PublishPresenceNowAsync().ConfigureAwait(false);
            return;
        }

        if (!await _startLock.WaitAsync(TimeSpan.FromSeconds(12)).ConfigureAwait(false))
        {
            Console.Error.WriteLine("[LinuxOrbit] StartAsync skipped: previous start still in progress.");
            return;
        }
        try
        {
            userId = _supabase.Auth.CurrentUser?.Id?.ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(userId) || App.IsPausedForPower) return;
            if (!forceRecreate && IsConnected && _activeUserId == userId)
            {
                SyncPresenceFromCurrentState();
                await PublishPresenceNowAsync().ConfigureAwait(false);
                return;
            }

            try
            {
                await _sessionGuardian.EnsureValidSessionAsync(forceRefresh: false)
                    .WaitAsync(TimeSpan.FromSeconds(8))
                    .ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[LinuxOrbit] StartAsync session check warning: {ex.Message}");
            }

            await StopInternalAsync().ConfigureAwait(false);
            _activeUserId = userId;

            var channelName = $"orbit_remote:{userId}";
            async Task<bool> TrySubscribeChannelAsync()
            {
                if (!await _sessionGuardian.EnsureRealtimeConnectedAsync()
                    .WaitAsync(TimeSpan.FromSeconds(8))
                    .ConfigureAwait(false))
                {
                    Console.Error.WriteLine("[LinuxOrbit] EnsureRealtimeConnectedAsync returned false.");
                    return false;
                }

                try
                {
                    var subs = _supabase.Realtime.Subscriptions.Values.ToArray();
                    foreach (var existing in subs)
                    {
                        if (string.Equals(existing.Topic, $"realtime:{channelName}", StringComparison.OrdinalIgnoreCase))
                        {
                            try { existing.Unsubscribe(); } catch { }
                            try { _supabase.Realtime.Remove(existing); } catch { }
                        }
                    }
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine($"[LinuxOrbit] Existing channel cleanup warning: {ex.Message}");
                }

                var channel = _supabase.Realtime.Channel(channelName);
                var broadcast = channel.Register<LinuxOrbitRealtimeBroadcast>(broadcastSelf: false, broadcastAck: true);
                broadcast.AddBroadcastEventHandler((sender, msg) =>
                {
                    _ = HandleIncomingBroadcastAsync(sender, msg);
                });

                RealtimePresence<LinuxOrbitRealtimePresence>? presence = null;
                try
                {
                    presence = channel.Register<LinuxOrbitRealtimePresence>(LocalDeviceKey);
                    _presence = presence;
                    presence.AddPresenceEventHandler(Supabase.Realtime.Interfaces.IRealtimePresence.EventType.Sync, (_, _) => SyncPresenceFromCurrentState());
                    presence.AddPresenceEventHandler(Supabase.Realtime.Interfaces.IRealtimePresence.EventType.Join, (_, _) => SyncPresenceFromCurrentState());
                    presence.AddPresenceEventHandler(Supabase.Realtime.Interfaces.IRealtimePresence.EventType.Leave, (_, _) => SyncPresenceFromCurrentState());
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine($"[LinuxOrbit] Presence register warning: {ex.Message}");
                }

                await channel.Subscribe().WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false);
                _channel = channel;
                _broadcast = broadcast;
                _presence = presence;
                _isConnected = true;
                return true;
            }

            bool subscribed = false;
            try
            {
                subscribed = await TrySubscribeChannelAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[LinuxOrbit] Realtime subscribe warning (attempt 1): {ex.Message}");
                _isConnected = false;
            }

            if (!subscribed && !App.IsPausedForPower)
            {
                try
                {
                    Console.Error.WriteLine("[LinuxOrbit] Recycling Realtime transport and retrying subscribe once...");
                    try { _channel?.Unsubscribe(); } catch { }
                    if (_channel != null)
                    {
                        try { _supabase.Realtime.Remove(_channel); } catch { }
                    }
                    _presence = null;
                    _channel = null;
                    _broadcast = null;
                    try { _supabase.Realtime.Disconnect(); } catch { }
                    await Task.Delay(350).ConfigureAwait(false);
                    subscribed = await TrySubscribeChannelAsync().ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine($"[LinuxOrbit] Realtime connect warning (attempt 2): {ex.Message}");
                    _isConnected = false;
                }
            }

            if (subscribed)
            {
                SyncPresenceFromCurrentState();
                await PublishPresenceNowAsync().ConfigureAwait(false);
                SyncPresenceFromCurrentState();
                Console.Error.WriteLine($"[LinuxOrbit] Subscribed to {channelName} (socketConnected={_supabase.Realtime.Socket?.IsConnected == true}, channelJoined={_channel?.IsJoined == true}).");

                // Merge any delayed presence_state frame that arrives shortly after join
                _ = Task.Run(async () =>
                {
                    try
                    {
                        await Task.Delay(700).ConfigureAwait(false);
                        if (IsConnected) SyncPresenceFromCurrentState();
                    }
                    catch { }
                });
            }
            else
            {
                _isConnected = false;
                Console.Error.WriteLine("[LinuxOrbit] Staying on REST until next retry.");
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

    private void SyncPresenceFromCurrentState()
    {
        var presence = _presence;
        if (presence == null) return;

        KeyValuePair<string, List<LinuxOrbitRealtimePresence>>[]? snapshot = null;
        for (int attempt = 0; attempt < 2; attempt++)
        {
            try
            {
                var state = presence.CurrentState;
                if (state == null) return;
                snapshot = state.ToArray();
                break;
            }
            catch (InvalidOperationException)
            {
                // Concurrent modification from WebSocket receive thread — retry once
                if (attempt == 1) return;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[LinuxOrbit] SyncPresence snapshot warning: {ex.Message}");
                return;
            }
        }

        if (snapshot == null) return;

        bool shouldRefreshDb = false;
        string? peerLogLine = null;
        try
        {
            var seenKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var peerNames = new List<string>();

            lock (_fleetLock)
            {
                foreach (var kvp in snapshot)
                {
                    LinuxOrbitRealtimePresence[]? items = null;
                    try { items = kvp.Value?.ToArray(); }
                    catch (InvalidOperationException) { continue; }
                    var first = items != null && items.Length > 0 ? items[0] : null;
                    if (first == null) continue;
                    var key = string.IsNullOrWhiteSpace(first.DeviceKey) ? kvp.Key : first.DeviceKey;
                    if (string.IsNullOrWhiteSpace(key)) continue;
                    seenKeys.Add(key);
                    var mapped = MapToWirePayload(first);
                    _livePresences[key] = mapped;
                    peerNames.Add($"{mapped.DisplayName}({mapped.Platform})");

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

            peerNames.Sort(StringComparer.OrdinalIgnoreCase);
            var sig = $"{seenKeys.Count}:{string.Join(",", peerNames)}";
            if (!string.Equals(sig, _lastLoggedPeerSig, StringComparison.Ordinal))
            {
                _lastLoggedPeerSig = sig;
                peerLogLine = $"[LinuxOrbit] Presence sync: {seenKeys.Count} live [{string.Join(", ", peerNames)}]";
            }

            if (peerLogLine != null)
                Console.Error.WriteLine(peerLogLine);

            RebuildMergedFleet();
            if (shouldRefreshDb)
                _ = RefreshFleetAndDropsAsync();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[LinuxOrbit] SyncPresence warning: {ex.Message}");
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
        _heartbeatTick = 0;
        _heartbeatTimer = new Timer(_ =>
        {
            if (App.IsPausedForPower) return;
            if (Interlocked.CompareExchange(ref _heartbeatRunning, 1, 0) != 0) return;
            _ = Task.Run(async () =>
            {
                try
                {
                    if (!IsConnected)
                    {
                        await StartAsync(forceRecreate: true).ConfigureAwait(false);
                        return;
                    }
                    _heartbeatTick++;
                    SyncPresenceFromCurrentState();
                    var tracked = await PublishPresenceNowAsync().ConfigureAwait(false);
                    if (!tracked && !App.IsPausedForPower)
                    {
                        await StartAsync(forceRecreate: true).ConfigureAwait(false);
                        return;
                    }
                    await UpsertLocalDeviceAsync(force: false).ConfigureAwait(false);
                    if (_heartbeatTick % 7 == 0)
                        await RefreshFleetAndDropsAsync().ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine($"[LinuxOrbit] Heartbeat warning: {ex.Message}");
                }
                finally
                {
                    Interlocked.Exchange(ref _heartbeatRunning, 0);
                }
            });
        }, null, TimeSpan.FromSeconds(45), TimeSpan.FromSeconds(45));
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
        NowPlaying = p.NowPlaying,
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
        OrbitNowPlaying? nowPlaying = null;
        try { battery = await _sysControl.GetBatteryStatusAsync().ConfigureAwait(false); } catch { }
        try { audio = await _sysControl.GetAudioStateAsync().ConfigureAwait(false); } catch { }
        try
        {
            var players = await _sysControl.GetActivePlayersAsync().ConfigureAwait(false);
            var active = players.FirstOrDefault(p =>
                string.Equals(p.PlaybackStatus, "Playing", StringComparison.OrdinalIgnoreCase)
                || string.Equals(p.PlaybackStatus, "Paused", StringComparison.OrdinalIgnoreCase));
            if (active != null && (!string.IsNullOrWhiteSpace(active.Title) || !string.IsNullOrWhiteSpace(active.Identity)))
            {
                var status = string.Equals(active.PlaybackStatus, "Playing", StringComparison.OrdinalIgnoreCase) ? "playing" : "paused";
                nowPlaying = new OrbitNowPlaying
                {
                    Title = string.IsNullOrWhiteSpace(active.Title) ? FormatMprisAppName(active.Identity) : active.Title.Trim(),
                    Artist = string.IsNullOrWhiteSpace(active.Artist) ? null : active.Artist.Trim(),
                    App = FormatMprisAppName(active.Identity),
                    Status = status,
                    UpdatedAtMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
                };
            }
        }
        catch { }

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
            NowPlaying = nowPlaying,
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

    public async Task NotifyLocalMediaChangedAsync()
    {
        if (!_isConnected || App.IsPausedForPower) return;
        await Task.Delay(350).ConfigureAwait(false);
        await PublishPresenceNowAsync().ConfigureAwait(false);
    }

    private static string FormatMprisAppName(string? identity)
    {
        var raw = (identity ?? string.Empty).Trim().ToLowerInvariant();
        if (raw.Contains("spotify")) return "Spotify";
        if (raw.Contains("chromium")) return "Chromium";
        if (raw.Contains("chrome")) return "Chrome";
        if (raw.Contains("brave")) return "Brave";
        if (raw.Contains("firefox")) return "Firefox";
        if (raw.Contains("vlc")) return "VLC";
        if (raw.Contains("mpv")) return "mpv";
        if (raw.Contains("rhythmbox")) return "Rhythmbox";
        if (raw.Contains("celluloid")) return "Celluloid";
        return string.IsNullOrWhiteSpace(identity) ? "Media" : char.ToUpperInvariant(identity[0]) + identity[1..];
    }

    private async Task<bool> PublishPresenceNowAsync()
    {
        if (App.IsPausedForPower) return false;
        if (!await _presenceTrackLock.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false))
        {
            Console.Error.WriteLine("[LinuxOrbit] Presence track skipped: lock busy.");
            return false;
        }
        try
        {
            var presence = _presence;
            var channel = _channel;
            if (presence == null || channel == null || !channel.IsJoined || _supabase.Realtime.Socket?.IsConnected != true)
                return false;

            var payload = await BuildPresencePayloadAsync().ConfigureAwait(false);
            lock (_fleetLock)
            {
                _livePresences[LocalDeviceKey] = MapToWirePayload(payload);
            }
            RebuildMergedFleet();
            await presence.Track(payload).WaitAsync(TimeSpan.FromSeconds(6)).ConfigureAwait(false);
            return true;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[LinuxOrbit] Presence track warning: {ex.Message}");
            _isConnected = false;
            StateChanged?.Invoke();
            return false;
        }
        finally
        {
            _presenceTrackLock.Release();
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
            await _sessionGuardian.ExecuteWithAuthRetryAsync(
                () => _supabase.From<OrbitDeviceRecord>()
                    .Upsert(row, new QueryOptions
                    {
                        Upsert = true,
                        OnConflict = "user_id,device_key",
                        Returning = QueryOptions.ReturnType.Minimal
                    }),
                "OrbitUpsertDevice")
                .WaitAsync(TimeSpan.FromSeconds(8))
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

        if (!await _refreshLock.WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false))
        {
            Console.Error.WriteLine("[LinuxOrbit] RefreshFleetAndDropsAsync skipped: previous refresh still running.");
            return;
        }

        try
        {
            // 1. Read active fleet devices and merge with live Realtime Presence
            var devResp = await _sessionGuardian.ExecuteWithAuthRetryAsync(
                () => _supabase.From<OrbitDeviceRecord>()
                    .Where(d => d.UserId == userId && d.IsActive == true)
                    .Order(d => d.LastSeenAt, Supabase.Postgrest.Constants.Ordering.Descending)
                    .Limit(32)
                    .Get(),
                "OrbitRefreshDevices")
                .WaitAsync(TimeSpan.FromSeconds(10))
                .ConfigureAwait(false);

            var now = DateTime.UtcNow;
            var validRecords = (devResp?.Models ?? [])
                .Where(r => r != null && !string.IsNullOrWhiteSpace(r.DeviceKey))
                .ToList();

            lock (_fleetLock)
            {
                _dbRecords = validRecords;
            }

            if (!IsConnected)
            {
                var localPayload = await BuildPresencePayloadAsync().ConfigureAwait(false);
                lock (_fleetLock)
                {
                    if (!_livePresences.ContainsKey(LocalDeviceKey))
                        _livePresences[LocalDeviceKey] = MapToWirePayload(localPayload);
                }
            }
            else
            {
                SyncPresenceFromCurrentState();
            }

            RebuildMergedFleet();

            // 2. Read unconsumed, non-expired drops
            var dropResp = await _sessionGuardian.ExecuteWithAuthRetryAsync(
                () => _supabase.From<OrbitDropRecord>()
                    .Where(d => d.UserId == userId && d.IsConsumed == false)
                    .Order(d => d.CreatedAt, Supabase.Postgrest.Constants.Ordering.Descending)
                    .Limit(40)
                    .Get(),
                "OrbitRefreshDrops")
                .WaitAsync(TimeSpan.FromSeconds(10))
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

            if (LastToast?.StartsWith("Refresh error:", StringComparison.Ordinal) == true)
                LastToast = null;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[LinuxOrbit] Refresh warning: {ex}");
            LastToast = $"Refresh error: {ex.Message}";
        }
        finally
        {
            _refreshLock.Release();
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
        if (_broadcast == null || !IsConnected) return;
        try
        {
            var ack = new OrbitCommandAck
            {
                CmdId = cmd.CmdId ?? string.Empty,
                DeviceKey = LocalDeviceKey,
                DeviceName = LocalDisplayName,
                Ok = ok,
                Message = message ?? string.Empty
            };
            var dict = JObject.FromObject(ack).ToObject<Dictionary<string, object>>() ?? new Dictionary<string, object>();
            var envelope = new LinuxOrbitRealtimeBroadcast
            {
                Type = "broadcast",
                Event = "ack",
                Payload = dict
            };
            await _broadcast.Send("ack", envelope).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[LinuxOrbit] SendAck warning: {ex.Message}");
        }
    }

    private async Task HandleIncomingBroadcastAsync(Supabase.Realtime.Interfaces.IRealtimeBroadcast? sender, BaseBroadcast? msg)
    {
        try
        {
            var current = (sender as RealtimeBroadcast<LinuxOrbitRealtimeBroadcast>)?.Current();
            var eventName = (msg?.Event ?? current?.Event ?? string.Empty).Trim().ToLowerInvariant();
            var rawPayload = msg?.Payload ?? current?.Payload;
            var rawJson = JsonConvert.SerializeObject(rawPayload);
            if (string.IsNullOrWhiteSpace(rawJson) || rawJson == "null") return;

            var jObj = JObject.Parse(rawJson);
            var inner = (jObj["cmd_id"] != null || jObj["action"] != null || jObj["ok"] != null)
                ? jObj
                : (jObj["payload"] as JObject ?? jObj);

            Console.Error.WriteLine($"[LinuxOrbit] RX broadcast event={eventName} action={inner["action"]} from={inner["source_device_name"] ?? inner["device_name"]} target={inner["target_device_key"]}");

            if (eventName == "ack")
            {
                var target = inner["target_device_key"]?.ToString();
                if (!string.IsNullOrWhiteSpace(target) && !string.Equals(target, LocalDeviceKey, StringComparison.OrdinalIgnoreCase) && target != "all")
                    return;
                var srcKey = inner["device_key"]?.ToString() ?? inner["source_device_key"]?.ToString();
                if (string.Equals(srcKey, LocalDeviceKey, StringComparison.OrdinalIgnoreCase))
                    return;
                var srcName = inner["device_name"]?.ToString() ?? inner["source_device_name"]?.ToString() ?? "Peer";
                var ackMsg = inner["message"]?.ToString() ?? (inner["ok"]?.Value<bool>() == true ? "OK" : "Failed");
                LastToast = $"{srcName}: {ackMsg}";
                StateChanged?.Invoke();
                return;
            }

            if (eventName != "cmd")
                return;

            var cmd = inner.ToObject<OrbitRemoteCommand>();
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
                    if (ok) _ = NotifyLocalMediaChangedAsync();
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
                    if (res.Ok) _ = NotifyLocalMediaChangedAsync();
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
                    LastToast = $"Find Ring from {cmd.SourceDeviceName}";
                    StateChanged?.Invoke();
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
                    LastToast = $"Nudge from {cmd.SourceDeviceName}";
                    StateChanged?.Invoke();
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
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[LinuxOrbit] HandleIncomingBroadcast error: {ex.Message}");
        }
    }

    public async ValueTask DisposeAsync()
    {
        try { _sessionGuardian.OnSystemWakeDetected -= _wakeHandler; } catch { }
        try { _supabase.Auth.RemoveStateChangedListener(_authListener); } catch { }
        await StopAsync().ConfigureAwait(false);
    }
}
