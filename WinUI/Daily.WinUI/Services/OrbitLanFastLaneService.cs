using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Daily.Models;
using Newtonsoft.Json.Linq;
using Windows.Devices.Enumeration;
using Windows.Networking;
using Windows.Networking.Connectivity;
using Windows.Networking.ServiceDiscovery.Dnssd;
using Windows.Networking.Sockets;
using Windows.Storage.Streams;

namespace Daily_WinUI.Services;

/// <summary>
/// Strictly opt-in LAN Fast Lane (_orbit-mesh._tcp.local) for Windows 11.
/// Zero sockets or DNS-SD watchers are opened until StartAsync is explicitly invoked.
/// </summary>
public sealed class OrbitLanFastLaneService : IDisposable
{
    private const string DnssdProtocolFilter =
        "System.Devices.AepService.ProtocolId:=\"{4526e8c1-8aac-4153-9b16-55e86ada0e54}\" " +
        "AND System.Devices.Dnssd.ServiceName:=\"_orbit-mesh._tcp\" " +
        "AND System.Devices.Dnssd.Domain:=\"local\"";

    private sealed record LanPeer(string Host, int Port);

    private readonly ConcurrentDictionary<string, LanPeer> _peers = new(StringComparer.OrdinalIgnoreCase);
    private StreamSocketListener? _listener;
    private DnssdServiceInstance? _dnssdInstance;
    private DeviceWatcher? _watcher;
    private volatile bool _isEnabled;
    private string _authToken = string.Empty;
    private string _userTag = string.Empty;
    private string _localDeviceKey = string.Empty;

    public bool IsEnabled => _isEnabled;
    public int PeerCount => _peers.Count;

    public event Action<string, JObject>? IncomingMessageReceived;
    public event Action? PeersChanged;

    public async Task StartAsync(string userId, string localDeviceKey, string platform)
    {
        Stop();
        _authToken = OrbitConstellationEngine.ComputeLanAuthToken(userId);
        _userTag = _authToken[..12];
        _localDeviceKey = localDeviceKey;
        _isEnabled = true;

        try
        {
            var listener = new StreamSocketListener();
            listener.ConnectionReceived += OnConnectionReceived;
            await listener.BindServiceNameAsync(string.Empty);
            _listener = listener;

            if (ushort.TryParse(listener.Information.LocalPort, out ushort port) && port > 0)
            {
                var hostName = NetworkInformation.GetHostNames()
                    .FirstOrDefault(h => h.Type == HostNameType.Ipv4 &&
                                         !string.Equals(h.CanonicalName, "127.0.0.1", StringComparison.Ordinal))
                    ?? NetworkInformation.GetHostNames().FirstOrDefault(h => h.Type == HostNameType.DomainName);

                if (hostName != null)
                {
                    string suffix = localDeviceKey.Length > 6 ? localDeviceKey[^6..] : localDeviceKey;
                    var instance = new DnssdServiceInstance($"Orbit-{suffix}._orbit-mesh._tcp.local.", hostName, port);
                    instance.TextAttributes["dk"] = localDeviceKey;
                    instance.TextAttributes["u"] = _userTag;
                    instance.TextAttributes["p"] = platform;
                    await instance.RegisterStreamSocketListenerAsync(listener);
                    _dnssdInstance = instance;
                }
            }

            StartWatcher();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[OrbitLanFastLane] Start warning: {ex.Message}");
        }
    }

    public void Stop()
    {
        _isEnabled = false;
        _peers.Clear();

        try
        {
            if (_watcher != null)
            {
                _watcher.Added -= OnWatcherAddedOrUpdated;
                _watcher.Updated -= OnWatcherUpdated;
                _watcher.Removed -= OnWatcherRemoved;
                if (_watcher.Status is DeviceWatcherStatus.Started or DeviceWatcherStatus.EnumerationCompleted)
                {
                    _watcher.Stop();
                }
            }
        }
        catch { }
        _watcher = null;

        try { _dnssdInstance = null; } catch { }
        try
        {
            if (_listener != null)
            {
                _listener.ConnectionReceived -= OnConnectionReceived;
                _listener.Dispose();
            }
        }
        catch { }
        _listener = null;
        PeersChanged?.Invoke();
    }

    public async Task<bool> SendAsync(string eventName, JObject payload, string targetDeviceKey)
    {
        if (!_isEnabled || string.IsNullOrEmpty(_authToken)) return false;
        if (!_peers.TryGetValue(targetDeviceKey, out var peer)) return false;

        try
        {
            var envelope = new JObject
            {
                ["auth"] = _authToken,
                ["event"] = eventName,
                ["payload"] = payload
            };
            byte[] bytes = Encoding.UTF8.GetBytes(envelope.ToString(Newtonsoft.Json.Formatting.None) + "\n");

            using var cts = new CancellationTokenSource(800);
            using var client = new TcpClient();
            await client.ConnectAsync(peer.Host, peer.Port, cts.Token).ConfigureAwait(false);
            using var stream = client.GetStream();
            await stream.WriteAsync(bytes, cts.Token).ConfigureAwait(false);
            await stream.FlushAsync(cts.Token).ConfigureAwait(false);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private void StartWatcher()
    {
        var props = new[]
        {
            "System.Devices.Dnssd.HostName",
            "System.Devices.Dnssd.PortNumber",
            "System.Devices.Dnssd.TextAttributes"
        };
        var watcher = DeviceInformation.CreateWatcher(DnssdProtocolFilter, props, DeviceInformationKind.AssociationEndpointService);
        watcher.Added += OnWatcherAddedOrUpdated;
        watcher.Updated += OnWatcherUpdated;
        watcher.Removed += OnWatcherRemoved;
        watcher.Start();
        _watcher = watcher;
    }

    private void OnWatcherAddedOrUpdated(DeviceWatcher sender, DeviceInformation args)
    {
        TryIndexPeer(args.Properties);
    }

    private void OnWatcherUpdated(DeviceWatcher sender, DeviceInformationUpdate args)
    {
        TryIndexPeer(args.Properties);
    }

    private void OnWatcherRemoved(DeviceWatcher sender, DeviceInformationUpdate args)
    {
        // Peer TTL / fallback handles stale endpoints automatically
    }

    private void TryIndexPeer(IReadOnlyDictionary<string, object> props)
    {
        try
        {
            if (!_isEnabled) return;
            if (!props.TryGetValue("System.Devices.Dnssd.HostName", out var hostObj) || hostObj is not string host || string.IsNullOrWhiteSpace(host))
                return;
            if (!props.TryGetValue("System.Devices.Dnssd.PortNumber", out var portObj))
                return;
            int port = Convert.ToInt32(portObj);
            if (port <= 0) return;

            if (!props.TryGetValue("System.Devices.Dnssd.TextAttributes", out var txtObj) || txtObj is not IEnumerable<string> attrs)
                return;

            string? dk = null;
            string? u = null;
            foreach (string kv in attrs)
            {
                int eq = kv.IndexOf('=');
                if (eq <= 0) continue;
                string k = kv[..eq];
                string v = kv[(eq + 1)..];
                if (k == "dk") dk = v;
                else if (k == "u") u = v;
            }

            if (!string.IsNullOrWhiteSpace(dk)
                && !string.Equals(dk, _localDeviceKey, StringComparison.OrdinalIgnoreCase)
                && string.Equals(u, _userTag, StringComparison.Ordinal))
            {
                _peers[dk] = new LanPeer(host, port);
                PeersChanged?.Invoke();
            }
        }
        catch { }
    }

    private async void OnConnectionReceived(StreamSocketListener sender, StreamSocketListenerConnectionReceivedEventArgs args)
    {
        try
        {
            using var socket = args.Socket;
            using var input = socket.InputStream.AsStreamForRead();
            using var reader = new StreamReader(input, Encoding.UTF8);
            string? line = await reader.ReadLineAsync().ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(line)) return;

            var obj = JObject.Parse(line);
            string? auth = obj["auth"]?.ToString();
            if (!string.Equals(auth, _authToken, StringComparison.Ordinal)) return;
            string? eventName = obj["event"]?.ToString();
            if (string.IsNullOrWhiteSpace(eventName) || obj["payload"] is not JObject payload) return;

            IncomingMessageReceived?.Invoke(eventName, payload);
        }
        catch { }
    }

    public void Dispose() => Stop();
}
