using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using Daily.Models;
using Tmds.DBus.Protocol;

namespace Daily.Linux.Services;

public sealed record MprisPlayerInfo(
    string BusName,
    string Identity,
    string PlaybackStatus,
    string Title,
    string Artist,
    string Album);

public sealed record LinuxAudioState(
    int VolumePct,
    bool IsMuted,
    string Backend);

public sealed record LinuxBatteryStatus(
    int? Percent,
    OrbitBatteryState State,
    double? Watts,
    string Summary);

/// <summary>
/// Pure managed Linux system remote & hardware controller (MPRIS2, PipeWire/WirePlumber,
/// UPower DisplayDevice, ScreenSaver/login1 Lock & Suspend, and Find-My-Linux chime).
/// Zero extra native packages required.
/// </summary>
public sealed class LinuxSystemControlService
{
    private readonly LinuxDBusService _dbus;

    public LinuxSystemControlService(LinuxDBusService dbus)
    {
        _dbus = dbus;
    }

    // ── MPRIS2 Media Control ────────────────────────────────────────────────

    public async Task<List<MprisPlayerInfo>> GetActivePlayersAsync(CancellationToken ct = default)
    {
        var results = new List<MprisPlayerInfo>();
        if (!OperatingSystem.IsLinux()) return results;

        try
        {
            var conn = await _dbus.GetSessionConnectionAsync(ct).ConfigureAwait(false);
            if (conn == null) return results;

            MessageBuffer BuildListNames()
            {
                using var w = conn.GetMessageWriter();
                w.WriteMethodCallHeader(
                    destination: "org.freedesktop.DBus",
                    path: "/org/freedesktop/DBus",
                    @interface: "org.freedesktop.DBus",
                    member: "ListNames");
                return w.CreateMessage();
            }

            var names = await conn.CallMethodAsync(
                BuildListNames(),
                static (Message msg, object? _) => msg.GetBodyReader().ReadArrayOfString(),
                null).WaitAsync(TimeSpan.FromSeconds(2), ct).ConfigureAwait(false);

            var mprisNames = names
                .Where(n => n.StartsWith("org.mpris.MediaPlayer2.", StringComparison.Ordinal))
                .Distinct(StringComparer.Ordinal)
                .ToList();

            foreach (var bus in mprisNames)
            {
                var identity = bus["org.mpris.MediaPlayer2.".Length..].Split('.')[0];
                var status = await ReadMprisStringPropertyAsync(conn, bus, "org.mpris.MediaPlayer2.Player", "PlaybackStatus", ct)
                    .ConfigureAwait(false) ?? "Stopped";

                var (title, artist, album) = await ReadMprisMetadataAsync(conn, bus, ct).ConfigureAwait(false);
                if (string.IsNullOrWhiteSpace(title) && await HasCommandAsync("playerctl").ConfigureAwait(false))
                {
                    var shortName = bus["org.mpris.MediaPlayer2.".Length..];
                    var pStatus = await RunCommandAsync("playerctl", ["-p", shortName, "status"], 1000, ct).ConfigureAwait(false);
                    var pTitle = await RunCommandAsync("playerctl", ["-p", shortName, "metadata", "xesam:title"], 1000, ct).ConfigureAwait(false);
                    var pArtist = await RunCommandAsync("playerctl", ["-p", shortName, "metadata", "xesam:artist"], 1000, ct).ConfigureAwait(false);
                    var pAlbum = await RunCommandAsync("playerctl", ["-p", shortName, "metadata", "xesam:album"], 1000, ct).ConfigureAwait(false);
                    if (!string.IsNullOrWhiteSpace(pStatus)) status = pStatus.Trim();
                    if (!string.IsNullOrWhiteSpace(pTitle)) title = pTitle.Trim();
                    if (!string.IsNullOrWhiteSpace(pArtist)) artist = pArtist.Trim();
                    if (!string.IsNullOrWhiteSpace(pAlbum)) album = pAlbum.Trim();
                }

                results.Add(new MprisPlayerInfo(bus, identity, status, title, artist, album));
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[LinuxSystemControl] MPRIS list warning: {ex.Message}");
        }

        // Playing players first
        return results
            .OrderByDescending(p => string.Equals(p.PlaybackStatus, "Playing", StringComparison.OrdinalIgnoreCase))
            .ThenBy(p => p.Identity, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public async Task<(bool Ok, string Message)> SendMediaCommandAsync(string action, string? busName = null, CancellationToken ct = default)
    {
        if (!OperatingSystem.IsLinux()) return (false, "MPRIS2 only available on Linux.");

        var member = (action ?? "").Trim().ToLowerInvariant() switch
        {
            "play" => "Play",
            "pause" => "Pause",
            "next" => "Next",
            "prev" or "previous" => "Previous",
            "stop" => "Stop",
            _ => "PlayPause"
        };

        try
        {
            var conn = await _dbus.GetSessionConnectionAsync(ct).ConfigureAwait(false);
            if (conn != null)
            {
                var targetBus = busName;
                if (string.IsNullOrWhiteSpace(targetBus))
                {
                    var players = await GetActivePlayersAsync(ct).ConfigureAwait(false);
                    targetBus = players.FirstOrDefault()?.BusName;
                }

                if (!string.IsNullOrWhiteSpace(targetBus))
                {
                    MessageBuffer BuildCall()
                    {
                        using var w = conn.GetMessageWriter();
                        w.WriteMethodCallHeader(
                            destination: targetBus,
                            path: "/org/mpris/MediaPlayer2",
                            @interface: "org.mpris.MediaPlayer2.Player",
                            member: member);
                        return w.CreateMessage();
                    }

                    await conn.CallMethodAsync(BuildCall()).WaitAsync(TimeSpan.FromSeconds(2), ct).ConfigureAwait(false);
                    return (true, $"{member} sent to {targetBus["org.mpris.MediaPlayer2.".Length..]}");
                }
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[LinuxSystemControl] MPRIS command warning: {ex.Message}");
        }

        // Fallback to playerctl if installed
        var pctlCmd = member switch
        {
            "PlayPause" => "play-pause",
            _ => member.ToLowerInvariant()
        };
        var outStr = await RunCommandAsync("playerctl", [pctlCmd], 1500, ct).ConfigureAwait(false);
        return outStr != null ? (true, $"Sent via playerctl: {pctlCmd}") : (false, "No active MPRIS2 player found.");
    }

    private static async Task<string?> ReadMprisStringPropertyAsync(
        DBusConnection conn, string bus, string iface, string prop, CancellationToken ct)
    {
        try
        {
            MessageBuffer BuildGet()
            {
                using var w = conn.GetMessageWriter();
                w.WriteMethodCallHeader(
                    destination: bus,
                    path: "/org/mpris/MediaPlayer2",
                    @interface: "org.freedesktop.DBus.Properties",
                    member: "Get",
                    signature: "ss");
                w.WriteString(iface);
                w.WriteString(prop);
                return w.CreateMessage();
            }

            return await conn.CallMethodAsync(
                BuildGet(),
                static (Message msg, object? _) =>
                {
                    var v = msg.GetBodyReader().ReadVariantValue();
                    return v.Type == VariantValueType.String ? v.GetString() : v.ToString();
                },
                null).WaitAsync(TimeSpan.FromSeconds(1), ct).ConfigureAwait(false);
        }
        catch
        {
            return null;
        }
    }

    private static async Task<(string Title, string Artist, string Album)> ReadMprisMetadataAsync(
        DBusConnection conn, string bus, CancellationToken ct)
    {
        try
        {
            MessageBuffer BuildGet()
            {
                using var w = conn.GetMessageWriter();
                w.WriteMethodCallHeader(
                    destination: bus,
                    path: "/org/mpris/MediaPlayer2",
                    @interface: "org.freedesktop.DBus.Properties",
                    member: "Get",
                    signature: "ss");
                w.WriteString("org.mpris.MediaPlayer2.Player");
                w.WriteString("Metadata");
                return w.CreateMessage();
            }

            return await conn.CallMethodAsync(
                BuildGet(),
                static (Message msg, object? _) =>
                {
                    var title = "";
                    var artist = "";
                    var album = "";
                    var reader = msg.GetBodyReader();
                    var outer = reader.ReadVariantValue();
                    if (outer.Type == VariantValueType.Dictionary)
                    {
                        foreach (var kv in outer.GetDictionary<string, VariantValue>())
                        {
                            try
                            {
                                if (kv.Key == "xesam:title" && kv.Value.Type == VariantValueType.String)
                                    title = kv.Value.GetString();
                                else if (kv.Key == "xesam:album" && kv.Value.Type == VariantValueType.String)
                                    album = kv.Value.GetString();
                                else if (kv.Key == "xesam:artist")
                                {
                                    if (kv.Value.Type == VariantValueType.Array)
                                        artist = string.Join(", ", kv.Value.GetArray<string>());
                                    else if (kv.Value.Type == VariantValueType.String)
                                        artist = kv.Value.GetString();
                                }
                            }
                            catch { }
                        }
                    }
                    return (title, artist, album);
                },
                null).WaitAsync(TimeSpan.FromSeconds(1), ct).ConfigureAwait(false);
        }
        catch
        {
            return ("", "", "");
        }
    }

    // ── PipeWire / WirePlumber Audio ────────────────────────────────────────

    public async Task<LinuxAudioState> GetAudioStateAsync(CancellationToken ct = default)
    {
        if (!OperatingSystem.IsLinux()) return new LinuxAudioState(50, false, "non-Linux");

        var wp = await RunCommandAsync("wpctl", ["get-volume", "@DEFAULT_AUDIO_SINK@"], 1500, ct).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(wp))
        {
            var m = Regex.Match(wp, @"([0-9]+(?:\.[0-9]+)?)");
            if (m.Success && double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var vol))
            {
                var pct = (int)Math.Clamp(Math.Round(vol * 100.0), 0, 150);
                var muted = wp.Contains("MUTED", StringComparison.OrdinalIgnoreCase);
                return new LinuxAudioState(pct, muted, "PipeWire");
            }
        }

        var pa = await RunCommandAsync("pactl", ["get-sink-volume", "@DEFAULT_SINK@"], 1500, ct).ConfigureAwait(false);
        var paMute = await RunCommandAsync("pactl", ["get-sink-mute", "@DEFAULT_SINK@"], 1500, ct).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(pa))
        {
            var m = Regex.Match(pa, @"(\d+)%");
            if (m.Success && int.TryParse(m.Groups[1].Value, out var pct))
            {
                var muted = paMute?.Contains("yes", StringComparison.OrdinalIgnoreCase) == true;
                return new LinuxAudioState(Math.Clamp(pct, 0, 150), muted, "PulseAudio");
            }
        }

        return new LinuxAudioState(0, false, "Unavailable");
    }

    public async Task<(bool Ok, string Message)> SetVolumePercentAsync(int pct, CancellationToken ct = default)
    {
        if (!OperatingSystem.IsLinux()) return (false, "Audio control only available on Linux.");
        var clamped = Math.Clamp(pct, 0, 100);

        var wp = await RunCommandAsync("wpctl", ["set-volume", "@DEFAULT_AUDIO_SINK@", $"{clamped}%"], 1500, ct).ConfigureAwait(false);
        if (wp != null) return (true, $"Volume set to {clamped}% (PipeWire)");

        var pa = await RunCommandAsync("pactl", ["set-sink-volume", "@DEFAULT_SINK@", $"{clamped}%"], 1500, ct).ConfigureAwait(false);
        return pa != null ? (true, $"Volume set to {clamped}% (PulseAudio)") : (false, "wpctl/pactl unavailable.");
    }

    public async Task<(bool Ok, string Message)> AdjustVolumeAsync(int deltaPct, CancellationToken ct = default)
    {
        var cur = await GetAudioStateAsync(ct).ConfigureAwait(false);
        return await SetVolumePercentAsync(Math.Clamp(cur.VolumePct + deltaPct, 0, 100), ct).ConfigureAwait(false);
    }

    public async Task<(bool Ok, string Message)> ToggleMuteAsync(CancellationToken ct = default)
    {
        if (!OperatingSystem.IsLinux()) return (false, "Audio control only available on Linux.");

        var wp = await RunCommandAsync("wpctl", ["set-mute", "@DEFAULT_AUDIO_SINK@", "toggle"], 1500, ct).ConfigureAwait(false);
        if (wp != null) return (true, "Mute toggled (PipeWire)");

        var pa = await RunCommandAsync("pactl", ["set-sink-mute", "@DEFAULT_SINK@", "toggle"], 1500, ct).ConfigureAwait(false);
        return pa != null ? (true, "Mute toggled (PulseAudio)") : (false, "wpctl/pactl unavailable.");
    }

    // ── UPower Battery (DisplayDevice) ──────────────────────────────────────

    public async Task<LinuxBatteryStatus> GetBatteryStatusAsync(CancellationToken ct = default)
    {
        if (!OperatingSystem.IsLinux())
            return new LinuxBatteryStatus(null, OrbitBatteryState.Unknown, null, "Non-Linux host");

        try
        {
            var sys = await _dbus.GetSystemConnectionAsync(ct).ConfigureAwait(false);
            if (sys != null)
            {
                var pct = await ReadSystemDoublePropAsync(sys, "org.freedesktop.UPower", "/org/freedesktop/UPower/devices/DisplayDevice", "org.freedesktop.UPower.Device", "Percentage", ct).ConfigureAwait(false);
                var stateNum = await ReadSystemUIntPropAsync(sys, "org.freedesktop.UPower", "/org/freedesktop/UPower/devices/DisplayDevice", "org.freedesktop.UPower.Device", "State", ct).ConfigureAwait(false);
                var watts = await ReadSystemDoublePropAsync(sys, "org.freedesktop.UPower", "/org/freedesktop/UPower/devices/DisplayDevice", "org.freedesktop.UPower.Device", "EnergyRate", ct).ConfigureAwait(false);

                if (pct.HasValue)
                {
                    var state = stateNum switch
                    {
                        1 => OrbitBatteryState.Charging,
                        4 => OrbitBatteryState.Full,
                        2 or 3 => OrbitBatteryState.Unplugged,
                        _ => OrbitBatteryState.Unknown
                    };
                    var label = state switch
                    {
                        OrbitBatteryState.Charging => "Charging",
                        OrbitBatteryState.Full => "Full",
                        OrbitBatteryState.Unplugged => "Discharging",
                        _ => "Unknown"
                    };
                    var wPart = watts.HasValue && watts.Value > 0.05 ? $" ({watts.Value:0.0} W)" : "";
                    return new LinuxBatteryStatus((int)Math.Round(pct.Value), state, watts, $"UPower: {pct.Value:0}% [{label}]{wPart}");
                }
            }
        }
        catch { }

        return new LinuxBatteryStatus(null, OrbitBatteryState.Unknown, null, "Battery unavailable");
    }

    private static async Task<double?> ReadSystemDoublePropAsync(DBusConnection conn, string dest, string path, string iface, string prop, CancellationToken ct)
    {
        try
        {
            MessageBuffer BuildGet()
            {
                using var w = conn.GetMessageWriter();
                w.WriteMethodCallHeader(dest, path, "org.freedesktop.DBus.Properties", "Get", "ss");
                w.WriteString(iface);
                w.WriteString(prop);
                return w.CreateMessage();
            }
            return await conn.CallMethodAsync(BuildGet(), static (Message msg, object? _) =>
            {
                var v = msg.GetBodyReader().ReadVariantValue();
                return v.Type == VariantValueType.Double ? (double?)v.GetDouble() : null;
            }, null).WaitAsync(TimeSpan.FromSeconds(1), ct).ConfigureAwait(false);
        }
        catch { return null; }
    }

    private static async Task<uint?> ReadSystemUIntPropAsync(DBusConnection conn, string dest, string path, string iface, string prop, CancellationToken ct)
    {
        try
        {
            MessageBuffer BuildGet()
            {
                using var w = conn.GetMessageWriter();
                w.WriteMethodCallHeader(dest, path, "org.freedesktop.DBus.Properties", "Get", "ss");
                w.WriteString(iface);
                w.WriteString(prop);
                return w.CreateMessage();
            }
            return await conn.CallMethodAsync(BuildGet(), static (Message msg, object? _) =>
            {
                var v = msg.GetBodyReader().ReadVariantValue();
                return v.Type == VariantValueType.UInt32 ? (uint?)v.GetUInt32() : null;
            }, null).WaitAsync(TimeSpan.FromSeconds(1), ct).ConfigureAwait(false);
        }
        catch { return null; }
    }

    // ── Session Lock, Suspend & Find Ring ───────────────────────────────────

    public async Task<(bool Ok, string Message)> LockSessionAsync(CancellationToken ct = default)
    {
        if (!OperatingSystem.IsLinux()) return (false, "Lock only available on Linux.");

        var r = await RunCommandAsync("loginctl", ["lock-session"], 2000, ct).ConfigureAwait(false);
        if (r != null) return (true, "Locked session via loginctl.");

        try
        {
            var conn = await _dbus.GetSessionConnectionAsync(ct).ConfigureAwait(false);
            if (conn != null)
            {
                MessageBuffer BuildLock()
                {
                    using var w = conn.GetMessageWriter();
                    w.WriteMethodCallHeader("org.gnome.ScreenSaver", "/org/gnome/ScreenSaver", "org.gnome.ScreenSaver", "Lock");
                    return w.CreateMessage();
                }
                await conn.CallMethodAsync(BuildLock()).WaitAsync(TimeSpan.FromSeconds(2), ct).ConfigureAwait(false);
                return (true, "Locked session via org.gnome.ScreenSaver.");
            }
        }
        catch (Exception ex)
        {
            return (false, $"Lock failed: {ex.Message}");
        }
        return (false, "No screen lock backend found.");
    }

    public async Task<(bool Ok, string Message)> SuspendSystemAsync(CancellationToken ct = default)
    {
        if (!OperatingSystem.IsLinux()) return (false, "Suspend only available on Linux.");

        try
        {
            var sys = await _dbus.GetSystemConnectionAsync(ct).ConfigureAwait(false);
            if (sys != null)
            {
                MessageBuffer BuildSuspend()
                {
                    using var w = connWriter(sys);
                    w.WriteMethodCallHeader("org.freedesktop.login1", "/org/freedesktop/login1", "org.freedesktop.login1.Manager", "Suspend", "b");
                    w.WriteBool(true);
                    return w.CreateMessage();
                }
                await sys.CallMethodAsync(BuildSuspend()).WaitAsync(TimeSpan.FromSeconds(2), ct).ConfigureAwait(false);
                return (true, "Suspend requested via login1.");
            }
        }
        catch { }

        var r = await RunCommandAsync("systemctl", ["suspend"], 2000, ct).ConfigureAwait(false);
        return r != null ? (true, "Suspend requested via systemctl.") : (false, "Suspend unavailable.");

        static MessageWriter connWriter(DBusConnection c) => c.GetMessageWriter();
    }

    public async Task TriggerFindRingAsync(string sourceName, CancellationToken ct = default)
    {
        await _dbus.SendNotificationAsync(
            "Find My Linux — Ping!",
            $"Ring requested by {sourceName}.",
            urgency: 2,
            ct: ct).ConfigureAwait(false);

        _ = Task.Run(async () =>
        {
            for (int i = 0; i < 3; i++)
            {
                LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Alert, forcePreview: true);
                await Task.Delay(650).ConfigureAwait(false);
            }
        });
    }

    private static async Task<bool> HasCommandAsync(string cmd)
    {
        var res = await RunCommandAsync("which", [cmd], 800, CancellationToken.None).ConfigureAwait(false);
        return !string.IsNullOrWhiteSpace(res);
    }

    private static async Task<string?> RunCommandAsync(string fileName, string[] args, int timeoutMs, CancellationToken ct)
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
            foreach (var a in args) psi.ArgumentList.Add(a);

            using var p = Process.Start(psi);
            if (p == null) return null;

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(timeoutMs);
            var stdout = await p.StandardOutput.ReadToEndAsync(cts.Token).ConfigureAwait(false);
            await p.WaitForExitAsync(cts.Token).ConfigureAwait(false);
            return p.ExitCode == 0 ? stdout : null;
        }
        catch
        {
            return null;
        }
    }
}
