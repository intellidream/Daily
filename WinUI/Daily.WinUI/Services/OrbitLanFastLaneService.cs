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
    private sealed record HostedFileEntry(string FilePath, string FileName, long FileSize, DateTime ExpiresUtc);

    private readonly ConcurrentDictionary<string, LanPeer> _peers = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, string> _watcherIdToDeviceKey = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, HostedFileEntry> _hostedFiles = new(StringComparer.OrdinalIgnoreCase);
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
        _watcherIdToDeviceKey.Clear();
        _hostedFiles.Clear();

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

    public bool HasPeer(string deviceKey) => _isEnabled && _peers.ContainsKey(deviceKey);

    public async Task<bool> ProbePeerAsync(string deviceKey)
    {
        if (!_isEnabled || string.IsNullOrEmpty(_authToken)) return false;
        if (!_peers.TryGetValue(deviceKey, out var peer)) return false;

        try
        {
            var ping = new JObject
            {
                ["auth"] = _authToken,
                ["event"] = "ping",
                ["payload"] = new JObject()
            };
            byte[] reqBytes = Encoding.UTF8.GetBytes(ping.ToString(Newtonsoft.Json.Formatting.None) + "\n");
            using var cts = new CancellationTokenSource(650);
            using var client = new TcpClient();
            await client.ConnectAsync(peer.Host, peer.Port, cts.Token).ConfigureAwait(false);
            using var stream = client.GetStream();
            await stream.WriteAsync(reqBytes, cts.Token).ConfigureAwait(false);
            await stream.FlushAsync(cts.Token).ConfigureAwait(false);
            byte[] buf = new byte[64];
            int r = await stream.ReadAsync(buf, cts.Token).ConfigureAwait(false);
            if (r > 0) return true;
        }
        catch { }

        _peers.TryRemove(deviceKey, out _);
        PeersChanged?.Invoke();
        return false;
    }

    public void RegisterHostedFile(string token, string filePath, string fileName, long fileSize)
    {
        var now = DateTime.UtcNow;
        foreach (var kv in _hostedFiles)
        {
            if (kv.Value.ExpiresUtc <= now) _hostedFiles.TryRemove(kv.Key, out _);
        }
        _hostedFiles[token] = new HostedFileEntry(filePath, fileName, fileSize, now.AddMinutes(15));
    }

    public void UnregisterHostedFile(string token)
    {
        _hostedFiles.TryRemove(token, out _);
    }

    public async Task SubscribeCameraStreamAsync(
        string cameraToken,
        string sourceDeviceKey,
        Action<byte[]> onFrame,
        Action<bool> onConnected,
        CancellationToken ct)
    {
        if (!_isEnabled || string.IsNullOrEmpty(_authToken))
        {
            onConnected(false);
            return;
        }
        if (!_peers.TryGetValue(sourceDeviceKey, out var peer))
        {
            onConnected(false);
            return;
        }

        try
        {
            var envelope = new JObject
            {
                ["auth"] = _authToken,
                ["event"] = "cam_subscribe",
                ["payload"] = new JObject { ["camera_token"] = cameraToken }
            };
            byte[] reqBytes = Encoding.UTF8.GetBytes(envelope.ToString(Newtonsoft.Json.Formatting.None) + "\n");

            using var client = new TcpClient { NoDelay = true };
            using var connectCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            connectCts.CancelAfter(2500);
            await client.ConnectAsync(peer.Host, peer.Port, connectCts.Token).ConfigureAwait(false);
            client.ReceiveTimeout = 10_000;

            using var net = client.GetStream();
            await net.WriteAsync(reqBytes, ct).ConfigureAwait(false);
            await net.FlushAsync(ct).ConfigureAwait(false);

            var headerBytes = new List<byte>(256);
            byte[] one = new byte[1];
            while (true)
            {
                int r = await net.ReadAsync(one, ct).ConfigureAwait(false);
                if (r <= 0) { onConnected(false); return; }
                if (one[0] == (byte)'\n') break;
                headerBytes.Add(one[0]);
                if (headerBytes.Count > 16_384) { onConnected(false); return; }
            }

            var hdr = JObject.Parse(Encoding.UTF8.GetString(headerBytes.ToArray()));
            if (hdr["ok"]?.Value<bool>() != true) { onConnected(false); return; }

            onConnected(true);
            byte[] lenBuf = new byte[4];
            while (!ct.IsCancellationRequested && _isEnabled)
            {
                if (!await ReadExactAsync(net, lenBuf, 4, ct).ConfigureAwait(false)) break;
                int frameLen = (lenBuf[0] << 24) | (lenBuf[1] << 16) | (lenBuf[2] << 8) | lenBuf[3];
                if (frameLen <= 0 || frameLen > 2_000_000) break;
                byte[] frameBuf = new byte[frameLen];
                if (!await ReadExactAsync(net, frameBuf, frameLen, ct).ConfigureAwait(false)) break;
                onFrame(frameBuf);
            }
        }
        catch { }
        finally
        {
            onConnected(false);
        }
    }

    private static async Task<bool> ReadExactAsync(Stream stream, byte[] buffer, int count, CancellationToken ct)
    {
        int offset = 0;
        while (offset < count)
        {
            int read = await stream.ReadAsync(buffer.AsMemory(offset, count - offset), ct).ConfigureAwait(false);
            if (read <= 0) return false;
            offset += read;
        }
        return true;
    }

    public async Task<bool> DownloadFileAsync(string lanToken, string sourceDeviceKey, string destPath, CancellationToken ct = default)
    {
        if (!_isEnabled || string.IsNullOrEmpty(_authToken)) return false;
        if (!_peers.TryGetValue(sourceDeviceKey, out var peer)) return false;

        try
        {
            var envelope = new JObject
            {
                ["auth"] = _authToken,
                ["event"] = "file_fetch",
                ["payload"] = new JObject { ["lan_token"] = lanToken }
            };
            byte[] reqBytes = Encoding.UTF8.GetBytes(envelope.ToString(Newtonsoft.Json.Formatting.None) + "\n");

            using var client = new TcpClient();
            using var connectCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            connectCts.CancelAfter(2000);
            await client.ConnectAsync(peer.Host, peer.Port, connectCts.Token).ConfigureAwait(false);
            client.ReceiveTimeout = 30_000;

            using var net = client.GetStream();
            await net.WriteAsync(reqBytes, ct).ConfigureAwait(false);
            await net.FlushAsync(ct).ConfigureAwait(false);

            var headerBytes = new List<byte>(256);
            byte[] one = new byte[1];
            while (true)
            {
                int r = await net.ReadAsync(one, ct).ConfigureAwait(false);
                if (r <= 0) return false;
                if (one[0] == (byte)'\n') break;
                headerBytes.Add(one[0]);
                if (headerBytes.Count > 16_384) return false;
            }

            var hdr = JObject.Parse(Encoding.UTF8.GetString(headerBytes.ToArray()));
            if (hdr["ok"]?.Value<bool>() != true) return false;
            long expected = hdr["file_size"]?.Value<long>() ?? -1;
            if (expected < 0) return false;

            string? dir = Path.GetDirectoryName(destPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            long written = 0;
            byte[] buf = new byte[65_536];
            await using var fs = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None, 65_536, useAsync: true);
            while (true)
            {
                int r = await net.ReadAsync(buf, ct).ConfigureAwait(false);
                if (r <= 0) break;
                await fs.WriteAsync(buf.AsMemory(0, r), ct).ConfigureAwait(false);
                written += r;
            }
            await fs.FlushAsync(ct).ConfigureAwait(false);
            return written >= expected;
        }
        catch
        {
            return false;
        }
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
        TryIndexPeer(args.Id, args.Properties);
    }

    private void OnWatcherUpdated(DeviceWatcher sender, DeviceInformationUpdate args)
    {
        TryIndexPeer(args.Id, args.Properties);
    }

    private void OnWatcherRemoved(DeviceWatcher sender, DeviceInformationUpdate args)
    {
        if (_watcherIdToDeviceKey.TryRemove(args.Id, out var dk) && _peers.TryRemove(dk, out _))
        {
            PeersChanged?.Invoke();
        }
    }

    private void TryIndexPeer(string watcherId, IReadOnlyDictionary<string, object> props)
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
                _watcherIdToDeviceKey[watcherId] = dk;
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
            var lineBytes = new List<byte>(1024);
            byte[] one = new byte[1];
            while (true)
            {
                int r = await input.ReadAsync(one).ConfigureAwait(false);
                if (r <= 0 || one[0] == (byte)'\n') break;
                lineBytes.Add(one[0]);
                if (lineBytes.Count > 65_536) return;
            }
            if (lineBytes.Count == 0) return;
            string line = Encoding.UTF8.GetString(lineBytes.ToArray());

            var obj = JObject.Parse(line);
            string? auth = obj["auth"]?.ToString();
            if (!string.Equals(auth, _authToken, StringComparison.Ordinal)) return;
            string? eventName = obj["event"]?.ToString();
            if (string.IsNullOrWhiteSpace(eventName) || obj["payload"] is not JObject payload) return;

            if (string.Equals(eventName, "ping", StringComparison.Ordinal))
            {
                using var outStream = socket.OutputStream.AsStreamForWrite();
                byte[] pong = Encoding.UTF8.GetBytes("{\"ok\":true}\n");
                await outStream.WriteAsync(pong).ConfigureAwait(false);
                await outStream.FlushAsync().ConfigureAwait(false);
                return;
            }

            if (string.Equals(eventName, "file_fetch", StringComparison.Ordinal))
            {
                using var outStream = socket.OutputStream.AsStreamForWrite();
                string token = payload["lan_token"]?.ToString() ?? string.Empty;
                if (!_hostedFiles.TryGetValue(token, out var entry) || entry.ExpiresUtc <= DateTime.UtcNow || !File.Exists(entry.FilePath))
                {
                    byte[] err = Encoding.UTF8.GetBytes("{\"ok\":false,\"error\":\"not_found\"}\n");
                    await outStream.WriteAsync(err).ConfigureAwait(false);
                    await outStream.FlushAsync().ConfigureAwait(false);
                    return;
                }

                var hdr = new JObject
                {
                    ["ok"] = true,
                    ["file_size"] = entry.FileSize,
                    ["file_name"] = entry.FileName
                };
                byte[] hdrBytes = Encoding.UTF8.GetBytes(hdr.ToString(Newtonsoft.Json.Formatting.None) + "\n");
                await outStream.WriteAsync(hdrBytes).ConfigureAwait(false);

                byte[] buf = new byte[65_536];
                await using var fs = new FileStream(entry.FilePath, FileMode.Open, FileAccess.Read, FileShare.Read, 65_536, useAsync: true);
                while (true)
                {
                    int read = await fs.ReadAsync(buf).ConfigureAwait(false);
                    if (read <= 0) break;
                    await outStream.WriteAsync(buf.AsMemory(0, read)).ConfigureAwait(false);
                }
                await outStream.FlushAsync().ConfigureAwait(false);
                return;
            }

            IncomingMessageReceived?.Invoke(eventName, payload);
        }
        catch { }
    }

    public void Dispose() => Stop();
}
