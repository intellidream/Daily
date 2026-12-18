using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Daily_WinUI.Services;

/// <summary>
/// Strictly localhost-only (127.0.0.1) HTTP MJPEG server for OBS Studio Media/Browser Source -> OBS Virtual Camera.
/// Never opens external interfaces and triggers zero Windows Firewall UAC prompts.
/// </summary>
public sealed class OrbitLocalObsMjpegServer
{
    private sealed class HttpStreamClient
    {
        public string Id { get; } = Guid.NewGuid().ToString("N");
        public required TcpClient Tcp { get; init; }
        public required NetworkStream Stream { get; init; }
        public string? TargetSlug { get; init; }
        public int IsWriting;
    }

    public static OrbitLocalObsMjpegServer Shared { get; } = new();

    private TcpListener? _listener;
    private CancellationTokenSource? _cts;
    private volatile bool _isRunning;
    private volatile string? _focusedSessionId;
    private readonly ConcurrentDictionary<string, string> _sessionToSlug = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, string> _slugToSession = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, HttpStreamClient> _clients = new();

    public int? ActivePort { get; private set; }
    public bool IsRunning => _isRunning;
    public event Action? StateChanged;

    private OrbitLocalObsMjpegServer() { }

    public void EnsureStarted()
    {
        if (_isRunning) return;
        _isRunning = true;
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        try
        {
            var listener = new TcpListener(IPAddress.Loopback, 19847);
            listener.Start();
            _listener = listener;
            ActivePort = ((IPEndPoint)listener.LocalEndpoint).Port;
        }
        catch
        {
            try
            {
                var listener = new TcpListener(IPAddress.Loopback, 0);
                listener.Start();
                _listener = listener;
                ActivePort = ((IPEndPoint)listener.LocalEndpoint).Port;
            }
            catch
            {
                _isRunning = false;
                ActivePort = null;
                StateChanged?.Invoke();
                return;
            }
        }

        StateChanged?.Invoke();
        _ = Task.Run(() => AcceptLoopAsync(_listener!, ct), ct);
    }

    public void Stop()
    {
        _isRunning = false;
        try { _cts?.Cancel(); _cts?.Dispose(); } catch { }
        _cts = null;
        try { _listener?.Stop(); } catch { }
        _listener = null;
        foreach (var kv in _clients)
        {
            try { kv.Value.Tcp.Close(); } catch { }
        }
        _clients.Clear();
        _sessionToSlug.Clear();
        _slugToSession.Clear();
        _focusedSessionId = null;
        ActivePort = null;
        StateChanged?.Invoke();
    }

    public void SetFocusedSession(string? sessionId) => _focusedSessionId = sessionId;

    public void RegisterSession(string sessionId, string slug)
    {
        string uniqueSlug = slug;
        if (_slugToSession.TryGetValue(uniqueSlug, out var existing) && !string.Equals(existing, sessionId, StringComparison.OrdinalIgnoreCase))
        {
            uniqueSlug = $"{slug}-{(sessionId.Length > 4 ? sessionId[..4] : sessionId)}";
        }
        _sessionToSlug[sessionId] = uniqueSlug;
        _slugToSession[uniqueSlug] = sessionId;
        _focusedSessionId ??= sessionId;
    }

    public void UnregisterSession(string sessionId)
    {
        if (_sessionToSlug.TryRemove(sessionId, out var slug))
        {
            _slugToSession.TryRemove(slug, out _);
        }
        if (string.Equals(_focusedSessionId, sessionId, StringComparison.OrdinalIgnoreCase))
        {
            string? next = null;
            foreach (var k in _sessionToSlug.Keys) { next = k; break; }
            _focusedSessionId = next;
        }
    }

    public string? ActiveStreamUrl(bool htmlWrapper = false)
        => ActivePort is int p ? (htmlWrapper ? $"http://127.0.0.1:{p}/cam/active" : $"http://127.0.0.1:{p}/cam/active.mjpeg") : null;

    public string? StreamUrl(string slug, bool htmlWrapper = false)
        => ActivePort is int p ? (htmlWrapper ? $"http://127.0.0.1:{p}/cam/{slug}" : $"http://127.0.0.1:{p}/cam/{slug}.mjpeg") : null;

    public void PushFrame(string sessionId, byte[] jpegBytes)
    {
        if (!_isRunning || _clients.IsEmpty || jpegBytes.Length == 0) return;

        string? activeSid = _focusedSessionId;
        if (activeSid == null)
        {
            foreach (var k in _sessionToSlug.Keys) { activeSid = k; break; }
        }

        byte[] headerBytes = Encoding.ASCII.GetBytes($"--orbitframe\r\nContent-Type: image/jpeg\r\nContent-Length: {jpegBytes.Length}\r\n\r\n");
        byte[] crlf = Encoding.ASCII.GetBytes("\r\n");

        foreach (var kv in _clients)
        {
            var client = kv.Value;
            bool matches = client.TargetSlug != null
                ? (_slugToSession.TryGetValue(client.TargetSlug, out var mapped) && string.Equals(mapped, sessionId, StringComparison.OrdinalIgnoreCase))
                : string.Equals(activeSid, sessionId, StringComparison.OrdinalIgnoreCase);
            if (!matches) continue;
            if (Interlocked.CompareExchange(ref client.IsWriting, 1, 0) != 0) continue;

            _ = Task.Run(async () =>
            {
                try
                {
                    await client.Stream.WriteAsync(headerBytes).ConfigureAwait(false);
                    await client.Stream.WriteAsync(jpegBytes).ConfigureAwait(false);
                    await client.Stream.WriteAsync(crlf).ConfigureAwait(false);
                    await client.Stream.FlushAsync().ConfigureAwait(false);
                    Interlocked.Exchange(ref client.IsWriting, 0);
                }
                catch
                {
                    _clients.TryRemove(kv.Key, out _);
                    try { client.Tcp.Close(); } catch { }
                }
            });
        }
    }

    private async Task AcceptLoopAsync(TcpListener listener, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && _isRunning)
        {
            try
            {
                var tcp = await listener.AcceptTcpClientAsync(ct).ConfigureAwait(false);
                _ = Task.Run(() => HandleClientAsync(tcp), ct);
            }
            catch
            {
                if (ct.IsCancellationRequested || !_isRunning) break;
            }
        }
    }

    private async Task HandleClientAsync(TcpClient tcp)
    {
        try
        {
            tcp.NoDelay = true;
            var net = tcp.GetStream();
            byte[] buf = new byte[4096];
            int read = await net.ReadAsync(buf).ConfigureAwait(false);
            if (read <= 0) { tcp.Close(); return; }

            string req = Encoding.ASCII.GetString(buf, 0, read);
            string firstLine = req.Split('\n')[0];
            string[] parts = firstLine.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            string rawPath = parts.Length >= 2 ? parts[1] : "/";
            string cleanPath = rawPath.Split('?')[0];

            if (cleanPath.EndsWith(".mjpeg", StringComparison.OrdinalIgnoreCase))
            {
                string trimmed = cleanPath.Replace("/cam/", "", StringComparison.OrdinalIgnoreCase)
                    .Replace(".mjpeg", "", StringComparison.OrdinalIgnoreCase)
                    .Trim('/');
                string? targetSlug = (string.IsNullOrEmpty(trimmed) || string.Equals(trimmed, "active", StringComparison.OrdinalIgnoreCase))
                    ? null
                    : trimmed;

                if (targetSlug != null && !_slugToSession.ContainsKey(targetSlug))
                {
                    await SendTextResponseAsync(net, "404 Not Found", "text/plain", "Camera stream not active").ConfigureAwait(false);
                    tcp.Close();
                    return;
                }

                string hdr = "HTTP/1.1 200 OK\r\nContent-Type: multipart/x-mixed-replace; boundary=orbitframe\r\nCache-Control: no-cache, no-store, must-revalidate\r\nPragma: no-cache\r\nConnection: close\r\n\r\n";
                await net.WriteAsync(Encoding.ASCII.GetBytes(hdr)).ConfigureAwait(false);
                await net.FlushAsync().ConfigureAwait(false);

                var client = new HttpStreamClient { Tcp = tcp, Stream = net, TargetSlug = targetSlug };
                _clients[client.Id] = client;
                return;
            }

            string streamTarget = cleanPath.StartsWith("/cam/", StringComparison.OrdinalIgnoreCase)
                ? $"/cam/{(cleanPath[5..].Trim('/') is { Length: > 0 } s ? s : "active")}.mjpeg"
                : "/cam/active.mjpeg";
            string html = $"<!doctype html><html><head><meta charset=\"utf-8\"><style>html,body{{margin:0;padding:0;width:100%;height:100%;background:#000;overflow:hidden}}img{{width:100%;height:100%;object-fit:contain;display:block}}</style></head><body><img src=\"{streamTarget}\"/></body></html>";
            await SendTextResponseAsync(net, "200 OK", "text/html; charset=utf-8", html).ConfigureAwait(false);
            tcp.Close();
        }
        catch
        {
            try { tcp.Close(); } catch { }
        }
    }

    private static async Task SendTextResponseAsync(NetworkStream net, string status, string contentType, string body)
    {
        byte[] bodyBytes = Encoding.UTF8.GetBytes(body);
        byte[] hdrBytes = Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\nContent-Type: {contentType}\r\nContent-Length: {bodyBytes.Length}\r\nConnection: close\r\n\r\n");
        await net.WriteAsync(hdrBytes).ConfigureAwait(false);
        await net.WriteAsync(bodyBytes).ConfigureAwait(false);
        await net.FlushAsync().ConfigureAwait(false);
    }
}
