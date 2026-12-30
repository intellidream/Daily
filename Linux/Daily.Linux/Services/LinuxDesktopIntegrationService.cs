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
    private Task? _registrationTask;

    public string DesktopFilePath => Path.Combine(LinuxStoragePaths.LocalApplicationsDir, "daily.desktop");
    public string InstalledIconPath => Path.Combine(LinuxStoragePaths.LocalIconsDir, "daily.png");
    public bool IsDesktopFileRegistered => File.Exists(DesktopFilePath);
    public string? LastStatus { get; private set; }
    public Task EnsureDesktopIntegrationTask => _registrationTask ?? Task.CompletedTask;

    public event Action<string>? UriReceived;
    public event Action? ActivateRequested;

    /// <summary>
    /// If another instance is already listening on the Unix socket, forwards either the URI arg
    /// or an "activate" message and returns true so this secondary process can exit immediately.
    /// NOTE: Do NOT call File.Exists() on Unix domain sockets — on Linux File.Exists checks S_ISREG
    /// and always returns false for S_IFSOCK sockets!
    /// </summary>
    public static bool TryForwardToRunningInstance(string[] args)
    {
        if (!OperatingSystem.IsLinux()) return false;

        var socketPath = LinuxStoragePaths.IpcSocketPath;
        var uriArg = args.FirstOrDefault(a =>
            a.StartsWith("com.intellidream.daily.desktop://", StringComparison.OrdinalIgnoreCase)
            || a.StartsWith("daily://", StringComparison.OrdinalIgnoreCase));

        try
        {
            using var client = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            client.SendTimeout = 1500;
            client.ReceiveTimeout = 1500;
            client.Connect(new UnixDomainSocketEndPoint(socketPath));

            var payload = uriArg != null ? $"uri:{uriArg}\n" : "activate\n";
            var bytes = Encoding.UTF8.GetBytes(payload);
            client.Send(bytes);
            client.Shutdown(SocketShutdown.Send);

            // Wait briefly for primary instance ack so the kernel delivers bytes before exit.
            var ackBuf = new byte[16];
            var ackLen = client.Receive(ackBuf);
            var ack = ackLen > 0 ? Encoding.UTF8.GetString(ackBuf, 0, ackLen).Trim() : "(empty)";

            LogIpcTrace(uriArg != null
                ? $"FORWARDED uri scheme={(Uri.TryCreate(uriArg, UriKind.Absolute, out var u) ? u.Scheme + "://" + u.Host : "uri")} ack={ack}"
                : $"FORWARDED activate ack={ack}");
            return true;
        }
        catch (Exception ex)
        {
            if (uriArg != null)
                LogIpcTrace($"CONNECT_FAILED socket={socketPath} err={ex.GetType().Name}: {ex.Message}");
            // No active listener (or stale socket file) — continue booting as primary instance.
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
            try
            {
                if (Path.Exists(socketPath))
                    File.Delete(socketPath);
            }
            catch { }

            _listener = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            _listener.Bind(new UnixDomainSocketEndPoint(socketPath));
            _listener.Listen(8);

            _cts = new CancellationTokenSource();
            var token = _cts.Token;
            _acceptLoop = Task.Run(() => AcceptLoopAsync(_listener, token), token);
            LogIpcTrace($"LISTENING socket={socketPath} pid={Environment.ProcessId}");
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[LinuxIPC] Failed to bind Unix socket: {ex.Message}");
            LogIpcTrace($"BIND_FAILED err={ex.GetType().Name}: {ex.Message}");
        }
    }

    private async Task AcceptLoopAsync(Socket listener, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                using var client = await listener.AcceptAsync(ct).ConfigureAwait(false);
                var buf = new byte[8192];
                using var ms = new MemoryStream();
                int read;
                while ((read = await client.ReceiveAsync(buf, SocketFlags.None, ct).ConfigureAwait(false)) > 0)
                {
                    ms.Write(buf, 0, read);
                    if (Array.IndexOf(buf, (byte)'\n', 0, read) >= 0 || ms.Length >= 32768)
                        break;
                }

                var msg = Encoding.UTF8.GetString(ms.ToArray()).Trim();
                if (msg.StartsWith("uri:", StringComparison.Ordinal))
                {
                    var uri = msg["uri:".Length..].Trim();
                    if (!string.IsNullOrEmpty(uri))
                    {
                        LogIpcTrace($"RECEIVED uri scheme={(Uri.TryCreate(uri, UriKind.Absolute, out var u) ? u.Scheme + "://" + u.Host : "uri")}");
                        UriReceived?.Invoke(uri);
                    }
                }
                else if (msg.Equals("activate", StringComparison.OrdinalIgnoreCase))
                {
                    LogIpcTrace("RECEIVED activate");
                    ActivateRequested?.Invoke();
                }

                try
                {
                    await client.SendAsync(Encoding.UTF8.GetBytes("OK\n"), SocketFlags.None, ct).ConfigureAwait(false);
                }
                catch { }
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

    public Task EnsureDesktopIntegrationAsync(AppUiSkin skin = AppUiSkin.LiquidGlass, bool syncIconWithSkin = true)
    {
        _registrationTask = EnsureDesktopIntegrationCoreAsync(skin, syncIconWithSkin);
        return _registrationTask;
    }

    private async Task EnsureDesktopIntegrationCoreAsync(AppUiSkin skin, bool syncIconWithSkin)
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
            var exeName = Path.GetFileName(exePath);
            if (string.Equals(exeName, "dotnet", StringComparison.OrdinalIgnoreCase))
            {
                LastStatus = "Skipped .desktop Exec= update (running via dotnet host)";
                LogIpcTrace("SKIP_DESKTOP_DOTNET_HOST");
                return;
            }
            var escapedExec = exePath.Contains(' ') ? $"\"{exePath}\"" : exePath;

            var desktopContent = $"""
                [Desktop Entry]
                Type=Application
                Name=DayOne Daily
                Comment=DayOne Daily Personal OS & Life Studio
                Exec={escapedExec} %u
                Icon={InstalledIconPath}
                Terminal=false
                StartupNotify=true
                Categories=Utility;Productivity;
                StartupWMClass=daily
                MimeType=x-scheme-handler/com.intellidream.daily.desktop;x-scheme-handler/daily;
                """;

            await File.WriteAllTextAsync(
                DesktopFilePath,
                desktopContent + "\n",
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)).ConfigureAwait(false);
            try
            {
                File.SetUnixFileMode(DesktopFilePath,
                    UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
            }
            catch { }

            await RunBestEffortAsync("update-desktop-database", LinuxStoragePaths.LocalApplicationsDir).ConfigureAwait(false);
            await RunBestEffortAsync("xdg-mime", "default", "daily.desktop", "x-scheme-handler/com.intellidream.daily.desktop").ConfigureAwait(false);
            await RunBestEffortAsync("xdg-mime", "default", "daily.desktop", "x-scheme-handler/daily").ConfigureAwait(false);
            await RunBestEffortAsync("gio", "mime", "x-scheme-handler/com.intellidream.daily.desktop", "daily.desktop").ConfigureAwait(false);
            await RunBestEffortAsync("gio", "mime", "x-scheme-handler/daily", "daily.desktop").ConfigureAwait(false);

            LastStatus = $"Registered {DesktopFilePath} (xdg-mime + gio mime)";
            LogIpcTrace($"REGISTERED desktop={DesktopFilePath} exec={exePath}");
        }
        catch (Exception ex)
        {
            LastStatus = $"Desktop registration warning: {ex.Message}";
            LogIpcTrace($"REGISTER_FAILED err={ex.Message}");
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

    private static async Task RunBestEffortAsync(string fileName, params string[] args)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = fileName,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            foreach (var arg in args) psi.ArgumentList.Add(arg);

            using var p = Process.Start(psi);
            if (p == null) return;
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            await p.WaitForExitAsync(cts.Token).ConfigureAwait(false);
            if (p.ExitCode != 0)
            {
                var stderr = (await p.StandardError.ReadToEndAsync(cts.Token).ConfigureAwait(false)).Trim();
                LogIpcTrace($"CMD_WARN {fileName} {string.Join(' ', args)} exit={p.ExitCode} err={stderr}");
            }
        }
        catch (Exception ex)
        {
            LogIpcTrace($"CMD_ERR {fileName} {ex.GetType().Name}: {ex.Message}");
        }
    }

    private static void LogIpcTrace(string line)
    {
        try
        {
            LinuxStoragePaths.EnsureDirectories();
            var logPath = Path.Combine(LinuxStoragePaths.CacheDir, "ipc_debug.log");
            File.AppendAllText(logPath, $"{DateTimeOffset.UtcNow:O} [pid={Environment.ProcessId}] {line}\n");
        }
        catch { }
    }

    public static string AutostartFilePath
    {
        get
        {
            var xdg = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
            var root = !string.IsNullOrWhiteSpace(xdg)
                ? xdg
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");
            return Path.Combine(root, "autostart", "daily.desktop");
        }
    }

    public static bool IsLaunchAtLoginEnabled() => File.Exists(AutostartFilePath);

    public (bool Ok, string Message) SetLaunchAtLogin(bool enabled)
    {
        if (!OperatingSystem.IsLinux())
            return (false, "Autostart is only supported on Linux.");

        try
        {
            if (!enabled)
            {
                if (File.Exists(AutostartFilePath)) File.Delete(AutostartFilePath);
                return (true, "Disabled Launch at Login.");
            }

            var exePath = Environment.ProcessPath ?? "Daily.Linux";
            if (string.Equals(Path.GetFileName(exePath), "dotnet", StringComparison.OrdinalIgnoreCase))
                return (false, "Skipped autostart while running via dotnet host.");

            var dir = Path.GetDirectoryName(AutostartFilePath)!;
            Directory.CreateDirectory(dir);
            var escapedExec = exePath.Contains(' ') ? $"\"{exePath}\"" : exePath;
            var content = $"""
                [Desktop Entry]
                Type=Application
                Name=DayOne Daily
                Comment=DayOne Daily Personal OS & Life Studio
                Exec={escapedExec}
                Icon={InstalledIconPath}
                Terminal=false
                X-GNOME-Autostart-enabled=true
                StartupWMClass=daily
                """;
            File.WriteAllText(AutostartFilePath, content + "\n", new UTF8Encoding(false));
            return (true, $"Enabled XDG Autostart ({AutostartFilePath}).");
        }
        catch (Exception ex)
        {
            return (false, $"Autostart error: {ex.Message}");
        }
    }

    public void Dispose()
    {
        try { _cts?.Cancel(); } catch { }
        try { _listener?.Dispose(); } catch { }
        _listener = null;
        try
        {
            if (OperatingSystem.IsLinux() && Path.Exists(LinuxStoragePaths.IpcSocketPath))
                File.Delete(LinuxStoragePaths.IpcSocketPath);
        }
        catch { }
    }
}
