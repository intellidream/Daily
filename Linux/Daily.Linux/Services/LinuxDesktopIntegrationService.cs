using System.Diagnostics;
using System.Net.Sockets;
using System.Text;
using Avalonia.Platform;

namespace Daily.Linux.Services;

/// <summary>
/// Manages ~/.local/share/applications/daily.desktop, URI scheme handlers (daily:// & com.intellidream.daily.desktop://),
/// icon sync, and single-instance Unix domain socket IPC forwarding.
/// </summary>
public sealed class LinuxDesktopIntegrationService : IDisposable
{
    private Socket? _listener;
    private CancellationTokenSource? _cts;
    private Task? _acceptLoop;

    public string DesktopFilePath => Path.Combine(LinuxStoragePaths.LocalApplicationsDir, "daily.desktop");
    public string InstalledIconPath => Path.Combine(LinuxStoragePaths.LocalIconsDir, "daily.png");
    public bool IsDesktopFileRegistered => File.Exists(DesktopFilePath);
    public string? LastStatus { get; private set; }

    public event Action<string>? UriReceived;
    public event Action? ActivateRequested;

    /// <summary>
    /// If another instance is already listening on the Unix socket, forwards either the URI arg
    /// or an "activate" message and returns true so this secondary process can exit immediately.
    /// </summary>
    public static bool TryForwardToRunningInstance(string[] args)
    {
        if (!OperatingSystem.IsLinux()) return false;

        var socketPath = LinuxStoragePaths.IpcSocketPath;
        if (!File.Exists(socketPath)) return false;

        var uriArg = args.FirstOrDefault(a =>
            a.StartsWith("com.intellidream.daily.desktop://", StringComparison.OrdinalIgnoreCase)
            || a.StartsWith("daily://", StringComparison.OrdinalIgnoreCase));

        try
        {
            using var client = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            client.Connect(new UnixDomainSocketEndPoint(socketPath));

            var payload = uriArg != null ? $"uri:{uriArg}\n" : "activate\n";
            var bytes = Encoding.UTF8.GetBytes(payload);
            client.Send(bytes);
            return true;
        }
        catch
        {
            // Stale socket file — primary instance is gone.
            return false;
        }
    }

    public void StartIpcServer()
    {
        if (!OperatingSystem.IsLinux()) return;
        if (_listener != null) return;

        try
        {
            var socketPath = LinuxStoragePaths.IpcSocketPath;
            if (File.Exists(socketPath))
            {
                try { File.Delete(socketPath); } catch { }
            }

            _listener = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            _listener.Bind(new UnixDomainSocketEndPoint(socketPath));
            _listener.Listen(8);

            _cts = new CancellationTokenSource();
            var token = _cts.Token;
            _acceptLoop = Task.Run(() => AcceptLoopAsync(_listener, token), token);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[LinuxIPC] Failed to bind Unix socket: {ex.Message}");
        }
    }

    private async Task AcceptLoopAsync(Socket listener, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                using var client = await listener.AcceptAsync(ct).ConfigureAwait(false);
                var buf = new byte[4096];
                var read = await client.ReceiveAsync(buf, SocketFlags.None, ct).ConfigureAwait(false);
                if (read <= 0) continue;

                var msg = Encoding.UTF8.GetString(buf, 0, read).Trim();
                if (msg.StartsWith("uri:", StringComparison.Ordinal))
                {
                    var uri = msg["uri:".Length..].Trim();
                    if (!string.IsNullOrEmpty(uri))
                        UriReceived?.Invoke(uri);
                }
                else if (msg.Equals("activate", StringComparison.OrdinalIgnoreCase))
                {
                    ActivateRequested?.Invoke();
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch
            {
                // Keep listening on transient client disconnects.
            }
        }
    }

    public async Task EnsureDesktopIntegrationAsync(AppUiSkin skin = AppUiSkin.LiquidGlass, bool syncIconWithSkin = true)
    {
        if (!OperatingSystem.IsLinux())
        {
            LastStatus = "Desktop entry registration skipped (non-Linux host)";
            return;
        }

        try
        {
            Directory.CreateDirectory(LinuxStoragePaths.LocalApplicationsDir);
            Directory.CreateDirectory(LinuxStoragePaths.LocalIconsDir);

            UpdateDesktopIcon(syncIconWithSkin ? skin : AppUiSkin.LiquidGlass);

            var exePath = Environment.ProcessPath ?? "Daily.Linux";
            var escapedExec = exePath.Contains(' ') ? $"\"{exePath}\"" : exePath;

            var desktopContent = $"""
                [Desktop Entry]
                Type=Application
                Name=DayOne Daily
                Comment=DayOne Daily Personal OS & Life Studio
                Exec={escapedExec} %U
                Icon=daily
                Terminal=false
                Categories=Utility;Productivity;
                StartupWMClass=Daily.Linux
                MimeType=x-scheme-handler/com.intellidream.daily.desktop;x-scheme-handler/daily;
                """;

            await File.WriteAllTextAsync(DesktopFilePath, desktopContent + "\n", Encoding.UTF8).ConfigureAwait(false);

            await RunBestEffortAsync("xdg-mime", "default daily.desktop x-scheme-handler/com.intellidream.daily.desktop").ConfigureAwait(false);
            await RunBestEffortAsync("xdg-mime", "default daily.desktop x-scheme-handler/daily").ConfigureAwait(false);
            await RunBestEffortAsync("update-desktop-database", $"\"{LinuxStoragePaths.LocalApplicationsDir}\"").ConfigureAwait(false);

            LastStatus = $"Registered {DesktopFilePath}";
        }
        catch (Exception ex)
        {
            LastStatus = $"Desktop registration warning: {ex.Message}";
        }
    }

    public void UpdateDesktopIcon(AppUiSkin skin)
    {
        if (!OperatingSystem.IsLinux()) return;
        try
        {
            Directory.CreateDirectory(LinuxStoragePaths.LocalIconsDir);
            var uri = LinuxSkinManager.GetOrbitIconUri(skin);
            using var stream = AssetLoader.Open(new Uri(uri));
            using var fs = File.Create(InstalledIconPath);
            stream.CopyTo(fs);
        }
        catch { }
    }

    private static async Task RunBestEffortAsync(string fileName, string arguments)
    {
        try
        {
            using var p = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = fileName,
                    Arguments = arguments,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                }
            };
            if (!p.Start()) return;
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            await p.WaitForExitAsync(cts.Token).ConfigureAwait(false);
        }
        catch { }
    }

    public void Dispose()
    {
        try { _cts?.Cancel(); } catch { }
        try { _listener?.Dispose(); } catch { }
        _listener = null;
        try
        {
            if (OperatingSystem.IsLinux() && File.Exists(LinuxStoragePaths.IpcSocketPath))
                File.Delete(LinuxStoragePaths.IpcSocketPath);
        }
        catch { }
    }
}
