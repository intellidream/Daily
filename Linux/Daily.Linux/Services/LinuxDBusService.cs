using System.Diagnostics;
using Tmds.DBus.Protocol;

namespace Daily.Linux.Services;

/// <summary>
/// Persistent singleton D-Bus Session & System Bus manager for Daily.Linux.
/// Keeps the D-Bus sender connection alive for the lifetime of the app so GNOME Shell
/// never cancels notification banners on sender disconnect, and monitors login1/ScreenSaver
/// for sleep/lock anti-egress hibernation.
/// </summary>
public sealed class LinuxDBusService : IAsyncDisposable
{
    private readonly SemaphoreSlim _sessionLock = new(1, 1);
    private readonly SemaphoreSlim _systemLock = new(1, 1);
    private DBusConnection? _sessionConnection;
    private DBusConnection? _systemConnection;
    private readonly List<IDisposable> _watchers = [];
    private bool _watchersStarted;
    private bool _disposed;

    public static LinuxDBusService? Current { get; private set; }

    public bool IsSessionConnected => _sessionConnection != null;
    public bool IsSystemConnected => _systemConnection != null;
    public bool IsSleeping { get; private set; }
    public bool IsScreenLocked { get; private set; }

    public event Action<bool>? SleepStateChanged;
    public event Action<bool>? ScreenLockChanged;

    public LinuxDBusService()
    {
        Current = this;
    }

    public async Task<DBusConnection?> GetSessionConnectionAsync(CancellationToken ct = default)
    {
        if (!OperatingSystem.IsLinux() || _disposed) return null;
        if (_sessionConnection != null) return _sessionConnection;

        await _sessionLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_sessionConnection != null || _disposed) return _sessionConnection;
            var address = DBusAddress.Session;
            if (string.IsNullOrEmpty(address)) return null;

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(2));

            var conn = new DBusConnection(address);
            await conn.ConnectAsync().AsTask().WaitAsync(cts.Token).ConfigureAwait(false);
            _sessionConnection = conn;
            return conn;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[LinuxDBus] Session bus connect warning: {ex.Message}");
            return null;
        }
        finally
        {
            _sessionLock.Release();
        }
    }

    public async Task<DBusConnection?> GetSystemConnectionAsync(CancellationToken ct = default)
    {
        if (!OperatingSystem.IsLinux() || _disposed) return null;
        if (_systemConnection != null) return _systemConnection;

        await _systemLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_systemConnection != null || _disposed) return _systemConnection;
            var address = DBusAddress.System;
            if (string.IsNullOrEmpty(address)) return null;

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(2));

            var conn = new DBusConnection(address);
            await conn.ConnectAsync().AsTask().WaitAsync(cts.Token).ConfigureAwait(false);
            _systemConnection = conn;
            return conn;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[LinuxDBus] System bus connect warning: {ex.Message}");
            return null;
        }
        finally
        {
            _systemLock.Release();
        }
    }

    public async Task StartPowerAndLockWatchersAsync(CancellationToken ct = default)
    {
        if (!OperatingSystem.IsLinux() || _watchersStarted || _disposed) return;
        _watchersStarted = true;

        // 1. System Bus: org.freedesktop.login1.Manager.PrepareForSleep(bool)
        try
        {
            var sys = await GetSystemConnectionAsync(ct).ConfigureAwait(false);
            if (sys != null)
            {
                var rule = new MatchRule
                {
                    Type = MessageType.Signal,
                    Sender = "org.freedesktop.login1",
                    Path = "/org/freedesktop/login1",
                    Interface = "org.freedesktop.login1.Manager",
                    Member = "PrepareForSleep"
                };

                var watcher = await sys.AddMatchAsync(
                    rule,
                    static (Message msg, object? _) => msg.GetBodyReader().ReadBool(),
                    (Notification<bool> n) =>
                    {
                        if (n.HasValue)
                        {
                            IsSleeping = n.Value;
                            SleepStateChanged?.Invoke(n.Value);
                        }
                    },
                    emitOnCapturedContext: false).ConfigureAwait(false);

                _watchers.Add(watcher);
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[LinuxDBus] login1 PrepareForSleep watch warning: {ex.Message}");
        }

        // 2. Session Bus: GNOME / freedesktop ScreenSaver.ActiveChanged(bool)
        try
        {
            var sess = await GetSessionConnectionAsync(ct).ConfigureAwait(false);
            if (sess != null)
            {
                foreach (var (iface, path) in new[]
                {
                    ("org.gnome.ScreenSaver", "/org/gnome/ScreenSaver"),
                    ("org.freedesktop.ScreenSaver", "/org/freedesktop/ScreenSaver")
                })
                {
                    try
                    {
                        var rule = new MatchRule
                        {
                            Type = MessageType.Signal,
                            Path = path,
                            Interface = iface,
                            Member = "ActiveChanged"
                        };

                        var watcher = await sess.AddMatchAsync(
                            rule,
                            static (Message msg, object? _) => msg.GetBodyReader().ReadBool(),
                            (Notification<bool> n) =>
                            {
                                if (n.HasValue && IsScreenLocked != n.Value)
                                {
                                    IsScreenLocked = n.Value;
                                    ScreenLockChanged?.Invoke(n.Value);
                                }
                            },
                            emitOnCapturedContext: false).ConfigureAwait(false);

                        _watchers.Add(watcher);
                    }
                    catch { }
                }
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[LinuxDBus] ScreenSaver ActiveChanged watch warning: {ex.Message}");
        }
    }

    public async Task<(bool Ok, string Detail)> SendNotificationAsync(
        string title,
        string body,
        byte urgency = 1,
        CancellationToken ct = default)
    {
        if (!OperatingSystem.IsLinux())
            return (false, "Desktop D-Bus notifications are only active on Linux.");

        var bannersTask = ReadGnomeShowBannersAsync(ct);
        string? dbusError = null;

        try
        {
            var conn = await GetSessionConnectionAsync(ct).ConfigureAwait(false);
            if (conn != null)
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(TimeSpan.FromSeconds(2));

                MessageBuffer BuildNotifyMessage()
                {
                    using var writer = conn.GetMessageWriter();
                    writer.WriteMethodCallHeader(
                        destination: "org.freedesktop.Notifications",
                        path: "/org/freedesktop/Notifications",
                        @interface: "org.freedesktop.Notifications",
                        member: "Notify",
                        signature: "susssasa{sv}i");

                    writer.WriteString("DayOne");
                    writer.WriteUInt32(0);
                    writer.WriteString("daily");
                    writer.WriteString(title);
                    writer.WriteString(body);
                    writer.WriteArray(Array.Empty<string>());

                    writer.WriteDictionary(new Dictionary<string, VariantValue>
                    {
                        ["desktop-entry"] = VariantValue.String("daily"),
                        ["urgency"] = VariantValue.Byte(urgency),
                        ["transient"] = VariantValue.Bool(false)
                    });

                    writer.WriteInt32(5000);
                    return writer.CreateMessage();
                }

                var id = await conn.CallMethodAsync(
                    BuildNotifyMessage(),
                    static (Message msg, object? _) => msg.GetBodyReader().ReadUInt32(),
                    null).WaitAsync(cts.Token).ConfigureAwait(false);

                var banners = await bannersTask.ConfigureAwait(false);
                var suffix = FormatBannersNote(banners);
                return (true, $"Sent via persistent D-Bus (id={id}, urgency={urgency}, desktop-entry=daily){suffix}");
            }

            dbusError = "Persistent Session Bus connection unavailable";
        }
        catch (Exception ex)
        {
            dbusError = $"{ex.GetType().Name}: {ex.Message}";
        }

        // Fallback to notify-send while explicitly preserving the D-Bus error
        try
        {
            var urgencyArg = urgency switch
            {
                0 => "low",
                2 => "critical",
                _ => "normal"
            };

            using var p = Process.Start(new ProcessStartInfo
            {
                FileName = "notify-send",
                ArgumentList = { "-a", "DayOne", "-i", "daily", "-u", urgencyArg, "-t", "5000", title, body },
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            });
            if (p != null)
            {
                await p.WaitForExitAsync(ct).ConfigureAwait(false);
                var stderr = (await p.StandardError.ReadToEndAsync(ct).ConfigureAwait(false)).Trim();
                var banners = await bannersTask.ConfigureAwait(false);
                var suffix = FormatBannersNote(banners);
                if (p.ExitCode == 0)
                    return (true, $"Sent via notify-send fallback (D-Bus failed: {dbusError}){suffix}");
                return (false, $"D-Bus failed ({dbusError}); notify-send exit={p.ExitCode}: {stderr}{suffix}");
            }
        }
        catch (Exception ex)
        {
            return (false, $"D-Bus failed ({dbusError}); notify-send failed ({ex.GetType().Name}: {ex.Message})");
        }

        return (false, $"D-Bus failed ({dbusError}); no notification daemon available");
    }

    public static async Task<string> ReadGnomeShowBannersAsync(CancellationToken ct = default)
    {
        if (!OperatingSystem.IsLinux())
            return "N/A (non-Linux host)";

        try
        {
            using var p = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = "gsettings",
                    Arguments = "get org.gnome.desktop.notifications show-banners",
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                }
            };
            if (!p.Start()) return "N/A";

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(1));
            var stdout = (await p.StandardOutput.ReadToEndAsync(cts.Token).ConfigureAwait(false)).Trim();
            await p.WaitForExitAsync(cts.Token).ConfigureAwait(false);
            return p.ExitCode == 0 && !string.IsNullOrWhiteSpace(stdout) ? stdout : "N/A";
        }
        catch
        {
            return "N/A";
        }
    }

    private static string FormatBannersNote(string banners)
    {
        if (string.Equals(banners, "false", StringComparison.OrdinalIgnoreCase))
            return " — GNOME show-banners=false (Do Not Disturb is ON!)";
        if (string.Equals(banners, "true", StringComparison.OrdinalIgnoreCase))
            return " (GNOME show-banners=true)";
        return string.Empty;
    }

    public ValueTask DisposeAsync()
    {
        _disposed = true;
        foreach (var w in _watchers)
        {
            try { w.Dispose(); } catch { }
        }
        _watchers.Clear();

        try { _sessionConnection?.Dispose(); } catch { }
        try { _systemConnection?.Dispose(); } catch { }
        _sessionConnection = null;
        _systemConnection = null;
        return ValueTask.CompletedTask;
    }
}
