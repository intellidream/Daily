using System.Diagnostics;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using Daily.Models;
using Daily_WinUI.Services;
using Newtonsoft.Json.Linq;

namespace Daily.Linux.Services;

public sealed record LanCameraPeer(string Name, string Host, int Port, string Txt);

public sealed record V4l2Status(
    bool ModuleLoaded,
    bool HasFfmpeg,
    IReadOnlyList<string> VideoDevices,
    bool BridgeRunning,
    string? ActiveDevice);

/// <summary>
/// Wraps shared OrbitLocalObsMjpegServer (127.0.0.1:19847), adds Avahi mDNS discovery
/// (`_orbit-mesh._tcp`), direct MJPEG ingest, and optional Linux-exclusive v4l2loopback bridge.
/// </summary>
public sealed class LinuxMultiCamService : IDisposable
{
    private readonly HttpClient _http = new() { Timeout = Timeout.InfiniteTimeSpan };
    private CancellationTokenSource? _ingestCts;
    private string? _activeSessionId;
    private Process? _v4l2Process;
    private string? _activeV4l2Device;
    private long _lastPreviewTicks;

    public bool IsServerRunning => OrbitLocalObsMjpegServer.Shared.IsRunning;
    public string? ActiveObsUrl => OrbitLocalObsMjpegServer.Shared.ActiveStreamUrl(htmlWrapper: false);
    public bool IsIngesting => _ingestCts != null;
    public string? ActiveIngestUrl { get; private set; }
    public string? LastStatus { get; private set; }

    public event Action<byte[]>? PreviewFrameReceived;
    public event Action? StateChanged;

    public void StartObsServer()
    {
        OrbitLocalObsMjpegServer.Shared.EnsureStarted();
        LastStatus = ActiveObsUrl != null ? $"OBS MJPEG server listening: {ActiveObsUrl}" : "Failed to start OBS MJPEG server";
        StateChanged?.Invoke();
    }

    public void StopObsServer()
    {
        StopIngest();
        OrbitLocalObsMjpegServer.Shared.Stop();
        LastStatus = "OBS MJPEG server stopped.";
        StateChanged?.Invoke();
    }

    public async Task<List<LanCameraPeer>> DiscoverLanPeersAsync(CancellationToken ct = default)
    {
        var peers = new List<LanCameraPeer>();
        if (!OperatingSystem.IsLinux()) return peers;

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "avahi-browse",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            psi.ArgumentList.Add("-t");
            psi.ArgumentList.Add("-r");
            psi.ArgumentList.Add("-p");
            psi.ArgumentList.Add("_orbit-mesh._tcp");

            using var p = Process.Start(psi);
            if (p == null)
            {
                LastStatus = "avahi-browse not available (install avahi-utils).";
                return peers;
            }

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(3));
            var output = await p.StandardOutput.ReadToEndAsync(cts.Token).ConfigureAwait(false);
            await p.WaitForExitAsync(cts.Token).ConfigureAwait(false);

            // Parseable format: =;iface;IPv4;name;type;domain;hostname;address;port;txt
            foreach (var raw in output.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                if (!raw.StartsWith("=;", StringComparison.Ordinal)) continue;
                var parts = raw.Split(';');
                if (parts.Length < 9) continue;
                var name = parts[3];
                var host = parts[7];
                if (!int.TryParse(parts[8], out var port)) continue;
                var txt = parts.Length > 9 ? parts[9] : "";
                peers.Add(new LanCameraPeer(name, host, port, txt));
            }
            LastStatus = $"Avahi scan found {peers.Count} _orbit-mesh._tcp peer(s).";
        }
        catch (Exception ex)
        {
            LastStatus = $"Avahi discovery unavailable: {ex.Message} (install avahi-utils)";
        }
        StateChanged?.Invoke();
        return peers;
    }

    public void StartMjpegIngest(string sessionName, string mjpegUrl)
    {
        StopIngest();
        StartObsServer();

        var slug = new string((sessionName ?? "cam").ToLowerInvariant().Where(c => char.IsLetterOrDigit(c) || c == '-').ToArray());
        if (string.IsNullOrWhiteSpace(slug)) slug = "cam";

        _activeSessionId = Guid.NewGuid().ToString("N");
        OrbitLocalObsMjpegServer.Shared.RegisterSession(_activeSessionId, slug);
        OrbitLocalObsMjpegServer.Shared.SetFocusedSession(_activeSessionId);

        ActiveIngestUrl = mjpegUrl.Trim();
        _ingestCts = new CancellationTokenSource();
        var ct = _ingestCts.Token;
        var sessionId = _activeSessionId;

        LastStatus = $"Connecting to {ActiveIngestUrl}...";
        StateChanged?.Invoke();

        _ = Task.Run(() => IngestLoopAsync(sessionId, ActiveIngestUrl!, ct), ct);
    }

    public static string DeriveLanAuthToken(string userId) => OrbitConstellationEngine.ComputeLanAuthToken(userId);

    public void StartOrbitTcpIngest(string sessionName, string host, int port, string cameraToken, string authToken)
    {
        StopIngest();
        StartObsServer();

        var slug = new string((sessionName ?? "cam").ToLowerInvariant().Where(c => char.IsLetterOrDigit(c) || c == '-').ToArray());
        if (string.IsNullOrWhiteSpace(slug)) slug = "cam";

        _activeSessionId = Guid.NewGuid().ToString("N");
        OrbitLocalObsMjpegServer.Shared.RegisterSession(_activeSessionId, slug);
        OrbitLocalObsMjpegServer.Shared.SetFocusedSession(_activeSessionId);

        ActiveIngestUrl = $"orbit-tcp://{host}:{port}";
        _ingestCts = new CancellationTokenSource();
        var ct = _ingestCts.Token;
        var sessionId = _activeSessionId;

        LastStatus = $"Subscribing Orbit LAN camera {host}:{port}...";
        StateChanged?.Invoke();

        _ = Task.Run(() => OrbitTcpIngestLoopAsync(sessionId, host, port, cameraToken, authToken, ct), ct);
    }

    private async Task OrbitTcpIngestLoopAsync(
        string sessionId,
        string host,
        int port,
        string cameraToken,
        string authToken,
        CancellationToken ct)
    {
        try
        {
            var envelope = new JObject
            {
                ["auth"] = authToken,
                ["event"] = "cam_subscribe",
                ["payload"] = new JObject { ["camera_token"] = cameraToken }
            };
            var reqBytes = Encoding.UTF8.GetBytes(envelope.ToString(Newtonsoft.Json.Formatting.None) + "\n");

            using var client = new TcpClient { NoDelay = true };
            using var connectCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            connectCts.CancelAfter(TimeSpan.FromSeconds(3));
            await client.ConnectAsync(host, port, connectCts.Token).ConfigureAwait(false);
            client.ReceiveTimeout = 10_000;

            await using var net = client.GetStream();
            await net.WriteAsync(reqBytes, ct).ConfigureAwait(false);
            await net.FlushAsync(ct).ConfigureAwait(false);

            var headerBytes = new List<byte>(256);
            var one = new byte[1];
            while (true)
            {
                var r = await net.ReadAsync(one, ct).ConfigureAwait(false);
                if (r <= 0) { LastStatus = "Orbit LAN camera closed before header."; return; }
                if (one[0] == (byte)'\n') break;
                headerBytes.Add(one[0]);
                if (headerBytes.Count > 16_384) { LastStatus = "Orbit LAN camera header too large."; return; }
            }

            var hdr = JObject.Parse(Encoding.UTF8.GetString(headerBytes.ToArray()));
            if (hdr["ok"]?.Value<bool>() != true)
            {
                LastStatus = $"Orbit LAN camera rejected: {hdr["error"]?.ToString() ?? "unauthorized"}";
                return;
            }

            LastStatus = $"Streaming Orbit LAN camera {host}:{port} → OBS {ActiveObsUrl}";
            StateChanged?.Invoke();

            var lenBuf = new byte[4];
            while (!ct.IsCancellationRequested)
            {
                if (!await ReadExactAsync(net, lenBuf, 4, ct).ConfigureAwait(false)) break;
                int frameLen = (lenBuf[0] << 24) | (lenBuf[1] << 16) | (lenBuf[2] << 8) | lenBuf[3];
                if (frameLen <= 0 || frameLen > 2_000_000) break;
                var frameBuf = new byte[frameLen];
                if (!await ReadExactAsync(net, frameBuf, frameLen, ct).ConfigureAwait(false)) break;

                OrbitLocalObsMjpegServer.Shared.PushFrame(sessionId, frameBuf);
                var nowTicks = Environment.TickCount64;
                if (nowTicks - _lastPreviewTicks >= 66)
                {
                    _lastPreviewTicks = nowTicks;
                    PreviewFrameReceived?.Invoke(frameBuf);
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            LastStatus = $"Orbit TCP stream ended: {ex.Message}";
        }
        finally
        {
            StateChanged?.Invoke();
        }
    }

    private static async Task<bool> ReadExactAsync(Stream stream, byte[] buffer, int count, CancellationToken ct)
    {
        int offset = 0;
        while (offset < count)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(offset, count - offset), ct).ConfigureAwait(false);
            if (read <= 0) return false;
            offset += read;
        }
        return true;
    }

    public void StopIngest()
    {
        try { _ingestCts?.Cancel(); _ingestCts?.Dispose(); } catch { }
        _ingestCts = null;
        if (_activeSessionId != null)
        {
            OrbitLocalObsMjpegServer.Shared.UnregisterSession(_activeSessionId);
            _activeSessionId = null;
        }
        ActiveIngestUrl = null;
        StateChanged?.Invoke();
    }

    private async Task IngestLoopAsync(string sessionId, string url, CancellationToken ct)
    {
        try
        {
            using var resp = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            resp.EnsureSuccessStatusCode();
            await using var stream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);

            var buf = new byte[16384];
            var frameBuf = new List<byte>(65536);
            bool inFrame = false;
            byte prev = 0;

            LastStatus = $"Streaming {url} → OBS {ActiveObsUrl}";
            StateChanged?.Invoke();

            while (!ct.IsCancellationRequested)
            {
                var read = await stream.ReadAsync(buf, ct).ConfigureAwait(false);
                if (read <= 0) break;

                for (int i = 0; i < read; i++)
                {
                    var b = buf[i];
                    if (!inFrame)
                    {
                        if (prev == 0xFF && b == 0xD8)
                        {
                            frameBuf.Clear();
                            frameBuf.Add(0xFF);
                            frameBuf.Add(0xD8);
                            inFrame = true;
                        }
                    }
                    else
                    {
                        frameBuf.Add(b);
                        if (prev == 0xFF && b == 0xD9)
                        {
                            var jpeg = frameBuf.ToArray();
                            inFrame = false;
                            OrbitLocalObsMjpegServer.Shared.PushFrame(sessionId, jpeg);

                            var nowTicks = Environment.TickCount64;
                            if (nowTicks - _lastPreviewTicks >= 66) // ~15fps preview
                            {
                                _lastPreviewTicks = nowTicks;
                                PreviewFrameReceived?.Invoke(jpeg);
                            }
                        }
                        else if (frameBuf.Count > 4 * 1024 * 1024)
                        {
                            // Guard against corrupt unbounded stream
                            inFrame = false;
                            frameBuf.Clear();
                        }
                    }
                    prev = b;
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            LastStatus = $"Stream ended: {ex.Message}";
        }
        finally
        {
            StateChanged?.Invoke();
        }
    }

    public V4l2Status ProbeV4l2Loopback()
    {
        var loaded = Directory.Exists("/sys/module/v4l2loopback");
        var devs = new List<string>();
        if (OperatingSystem.IsLinux() && Directory.Exists("/dev"))
        {
            try
            {
                devs = Directory.GetFiles("/dev", "video*")
                    .OrderBy(d => d, StringComparer.Ordinal)
                    .ToList();
            }
            catch { }
        }
        var hasFfmpeg = CheckCommandExists("ffmpeg");
        var running = _v4l2Process != null && !_v4l2Process.HasExited;
        return new V4l2Status(loaded, hasFfmpeg, devs, running, running ? _activeV4l2Device : null);
    }

    public (bool Ok, string Message) StartV4l2Bridge(string devicePath)
    {
        StopV4l2Bridge();
        StartObsServer();
        var src = ActiveObsUrl;
        if (string.IsNullOrWhiteSpace(src)) return (false, "OBS MJPEG server not running.");

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "ffmpeg",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true
            };
            psi.ArgumentList.Add("-re");
            psi.ArgumentList.Add("-f");
            psi.ArgumentList.Add("mjpeg");
            psi.ArgumentList.Add("-i");
            psi.ArgumentList.Add(src);
            psi.ArgumentList.Add("-f");
            psi.ArgumentList.Add("v4l2");
            psi.ArgumentList.Add("-pix_fmt");
            psi.ArgumentList.Add("yuv420p");
            psi.ArgumentList.Add(devicePath);

            _v4l2Process = Process.Start(psi);
            _activeV4l2Device = devicePath;
            if (_v4l2Process != null)
            {
                var proc = _v4l2Process;
                _ = Task.Run(async () =>
                {
                    try
                    {
                        string? lastLine = null;
                        string? line;
                        while ((line = await proc.StandardError.ReadLineAsync().ConfigureAwait(false)) != null)
                        {
                            if (!string.IsNullOrWhiteSpace(line)) lastLine = line;
                        }
                        if (!string.IsNullOrWhiteSpace(lastLine) && proc.HasExited && proc.ExitCode != 0)
                        {
                            LastStatus = $"v4l2 stderr: {lastLine}";
                            StateChanged?.Invoke();
                        }
                    }
                    catch { }
                });
            }
            LastStatus = $"v4l2loopback bridge active → {devicePath}";
            StateChanged?.Invoke();
            return (true, LastStatus);
        }
        catch (Exception ex)
        {
            LastStatus = $"v4l2 bridge error: {ex.Message}";
            StateChanged?.Invoke();
            return (false, LastStatus);
        }
    }

    public void StopV4l2Bridge()
    {
        try
        {
            if (_v4l2Process != null && !_v4l2Process.HasExited)
                _v4l2Process.Kill(entireProcessTree: true);
            _v4l2Process?.Dispose();
        }
        catch { }
        _v4l2Process = null;
        _activeV4l2Device = null;
        StateChanged?.Invoke();
    }

    private static bool CheckCommandExists(string cmd)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo("which", cmd)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            });
            p?.WaitForExit(1000);
            return p?.ExitCode == 0;
        }
        catch { return false; }
    }

    public void Dispose()
    {
        StopV4l2Bridge();
        StopIngest();
        _http.Dispose();
    }
}
