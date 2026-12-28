using System.Diagnostics;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using Avalonia;
using SQLite;
using Tmds.DBus.Protocol;

namespace Daily.Linux.Services;

public sealed record DiagnosticSnapshot(
    DateTimeOffset CapturedAtUtc,
    string OsPrettyName,
    string OsId,
    string OsVersion,
    string KernelRelease,
    string Architecture,
    string DotNetVersion,
    string GlibcVersion,
    string SessionType,
    string CurrentDesktop,
    string WaylandDisplay,
    string X11Display,
    string ActiveBackend,
    string WebKitDmabufEnv,
    string GpuGuardStatus,
    IReadOnlyList<string> Gpus,
    string NvidiaDriver,
    int VulkanIcdCount,
    bool HasWebKit41,
    bool HasWebKit60,
    bool HasWpeWebKit,
    bool HasGtk3,
    bool HasGtk4,
    bool SessionBusConnected,
    bool SystemBusConnected,
    bool HasNotifications,
    string GnomeBannersSetting,
    bool HasSecretsKeyring,
    bool HasScreenSaver,
    bool HasMutterIdleMonitor,
    bool HasStatusNotifierTray,
    bool HasUPower,
    bool HasLogin1,
    bool HasAvahi,
    IReadOnlyList<string> ActiveMprisPlayers,
    string BatterySummary,
    string AudioVolumeSummary,
    string OllamaStatus,
    string PositronStatus,
    string SqlitePath,
    string SqliteJournalMode,
    string SqliteQuickCheck,
    double SqliteRoundTripMs,
    string? SqliteError);

public static class LinuxDiagnosticsService
{
    private sealed class SpikeProbeRow
    {
        [PrimaryKey]
        public string Id { get; set; } = string.Empty;
        public string Payload { get; set; } = string.Empty;
        public long CreatedAtUtcMs { get; set; }
    }

    public static async Task<DiagnosticSnapshot> CaptureAsync(CancellationToken ct = default)
    {
        var osValues = ReadOsRelease();
        var osPretty = osValues.GetValueOrDefault("PRETTY_NAME", RuntimeInformation.OSDescription);
        var osId = osValues.GetValueOrDefault("ID", OperatingSystem.IsLinux() ? "linux" : "other");
        var osVersion = osValues.GetValueOrDefault("VERSION_ID", "unknown");

        var kernelTask = RunCommandAsync("uname", "-r", 1500, ct);
        var glibcTask = OperatingSystem.IsLinux()
            ? RunCommandAsync("ldd", "--version", 1500, ct)
            : Task.FromResult("N/A (non-Linux host)");
        var ldconfigTask = OperatingSystem.IsLinux()
            ? RunCommandAsync("ldconfig", "-p", 2000, ct)
            : Task.FromResult(string.Empty);
        var lspciTask = OperatingSystem.IsLinux()
            ? RunCommandAsync("lspci", "-nn", 2000, ct)
            : Task.FromResult(string.Empty);
        var audioTask = OperatingSystem.IsLinux()
            ? ProbeAudioVolumeAsync(ct)
            : Task.FromResult("N/A (non-Linux host)");
        var dbusTask = OperatingSystem.IsLinux()
            ? ProbeDBusAsync(ct)
            : Task.FromResult(DBusProbeResult.Unavailable);
        var bannersTask = LinuxNotificationService.ReadGnomeShowBannersAsync(ct);
        var batteryTask = ProbeBatterySummaryAsync(ct);
        var ollamaTask = ProbeHttpAsync("http://127.0.0.1:11434/api/tags", "Ollama", ct);
        var positronTask = ProbeHttpAsync("http://127.0.0.1:19850/v1/health", "Positron", ct);
        var sqliteTask = BenchmarkSqliteAsync();

        await Task.WhenAll(
            kernelTask, glibcTask, ldconfigTask, lspciTask,
            audioTask, dbusTask, bannersTask, batteryTask, ollamaTask, positronTask, sqliteTask).ConfigureAwait(false);

        var kernel = FirstLine(kernelTask.Result, Environment.OSVersion.VersionString);
        var glibc = FirstLine(glibcTask.Result, "unknown");
        var ldconfig = ldconfigTask.Result;
        var gpus = ReadGpus(lspciTask.Result);
        var nvidiaDriver = ReadNvidiaDriverVersion();
        var vulkanIcdCount = CountVulkanIcds();
        var dbus = dbusTask.Result;
        var sqlite = sqliteTask.Result;

        var sessionType = Environment.GetEnvironmentVariable("XDG_SESSION_TYPE") ?? "(unset)";
        var currentDesktop = Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP") ?? "(unset)";
        var waylandDisplay = Environment.GetEnvironmentVariable("WAYLAND_DISPLAY") ?? "(unset)";
        var x11Display = Environment.GetEnvironmentVariable("DISPLAY") ?? "(unset)";
        var dmabufEnv = Environment.GetEnvironmentVariable("WEBKIT_DISABLE_DMABUF_RENDERER") ?? "(unset)";

        return new DiagnosticSnapshot(
            CapturedAtUtc: DateTimeOffset.UtcNow,
            OsPrettyName: osPretty,
            OsId: osId,
            OsVersion: osVersion,
            KernelRelease: kernel,
            Architecture: RuntimeInformation.OSArchitecture.ToString(),
            DotNetVersion: RuntimeInformation.FrameworkDescription,
            GlibcVersion: glibc,
            SessionType: sessionType,
            CurrentDesktop: currentDesktop,
            WaylandDisplay: waylandDisplay,
            X11Display: x11Display,
            ActiveBackend: SpikeLaunchContext.BackendMode,
            WebKitDmabufEnv: dmabufEnv,
            GpuGuardStatus: SpikeLaunchContext.AutoGpuGuardReason,
            Gpus: gpus,
            NvidiaDriver: nvidiaDriver,
            VulkanIcdCount: vulkanIcdCount,
            HasWebKit41: ldconfig.Contains("libwebkit2gtk-4.1", StringComparison.OrdinalIgnoreCase),
            HasWebKit60: ldconfig.Contains("libwebkitgtk-6.0", StringComparison.OrdinalIgnoreCase),
            HasWpeWebKit: ldconfig.Contains("libWPEWebKit-2.0", StringComparison.OrdinalIgnoreCase)
                          && ldconfig.Contains("libWPEBackend-fdo", StringComparison.OrdinalIgnoreCase),
            HasGtk3: ldconfig.Contains("libgtk-3.so", StringComparison.OrdinalIgnoreCase),
            HasGtk4: ldconfig.Contains("libgtk-4.so", StringComparison.OrdinalIgnoreCase),
            SessionBusConnected: dbus.SessionConnected,
            SystemBusConnected: dbus.SystemConnected,
            HasNotifications: dbus.HasNotifications,
            GnomeBannersSetting: bannersTask.Result,
            HasSecretsKeyring: dbus.HasSecrets,
            HasScreenSaver: dbus.HasScreenSaver,
            HasMutterIdleMonitor: dbus.HasMutterIdleMonitor,
            HasStatusNotifierTray: dbus.HasStatusNotifier,
            HasUPower: dbus.HasUPower,
            HasLogin1: dbus.HasLogin1,
            HasAvahi: dbus.HasAvahi,
            ActiveMprisPlayers: dbus.MprisPlayers,
            BatterySummary: batteryTask.Result,
            AudioVolumeSummary: audioTask.Result,
            OllamaStatus: ollamaTask.Result,
            PositronStatus: positronTask.Result,
            SqlitePath: sqlite.Path,
            SqliteJournalMode: sqlite.JournalMode,
            SqliteQuickCheck: sqlite.QuickCheck,
            SqliteRoundTripMs: sqlite.ElapsedMs,
            SqliteError: sqlite.Error);
    }

    public static string FormatReport(DiagnosticSnapshot s, double renderScaling, PixelSize windowPixelSize, Size windowDipSize, double lastFps, double lastFrameMs, string activeSkin, string webViewStatus)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# Daily.Linux Phase 0 Spike Report");
        sb.AppendLine($"- **Captured (UTC):** {s.CapturedAtUtc:O}");
        sb.AppendLine($"- **OS:** {s.OsPrettyName} (`{s.OsId}` {s.OsVersion})");
        sb.AppendLine($"- **Kernel / Arch:** `{s.KernelRelease}` / `{s.Architecture}`");
        sb.AppendLine($"- **Runtime / glibc:** `{s.DotNetVersion}` / `{s.GlibcVersion}`");
        sb.AppendLine($"- **Session / Desktop:** `{s.SessionType}` / `{s.CurrentDesktop}`");
        sb.AppendLine($"- **WAYLAND_DISPLAY / DISPLAY:** `{s.WaylandDisplay}` / `{s.X11Display}`");
        sb.AppendLine($"- **Avalonia Backend:** `{s.ActiveBackend}`");
        sb.AppendLine($"- **Window Size & DPI:** `{windowDipSize.Width:0}x{windowDipSize.Height:0}` DIP | `{windowPixelSize.Width}x{windowPixelSize.Height}` px | RenderScaling `{renderScaling:0.00}x`");
        sb.AppendLine($"- **Active Skin:** `{activeSkin}`");
        sb.AppendLine($"- **WEBKIT_DISABLE_DMABUF_RENDERER:** `{s.WebKitDmabufEnv}` ({s.GpuGuardStatus})");
        sb.AppendLine($"- **GPUs ({s.Gpus.Count}):** {(s.Gpus.Count == 0 ? "none detected" : string.Join(" | ", s.Gpus))}");
        sb.AppendLine($"- **NVIDIA Driver:** `{s.NvidiaDriver}` | **Vulkan ICDs:** `{s.VulkanIcdCount}`");
        sb.AppendLine($"- **Native Libs:** WebKitGTK 4.1=`{Bool(s.HasWebKit41)}` | WebKitGTK 6.0=`{Bool(s.HasWebKit60)}` | WPE WebKit=`{Bool(s.HasWpeWebKit)}` | GTK3=`{Bool(s.HasGtk3)}` | GTK4=`{Bool(s.HasGtk4)}`");
        sb.AppendLine($"- **WebView Status:** {webViewStatus}");
        sb.AppendLine($"- **Cosmos Skia GPU:** `{lastFps:0.0} FPS` (`{lastFrameMs:0.00} ms/frame`)");
        sb.AppendLine($"- **SQLite WAL:** `{s.SqliteJournalMode}` | quick_check=`{s.SqliteQuickCheck}` | round-trip=`{s.SqliteRoundTripMs:0.00} ms` {(s.SqliteError != null ? $"ERROR: {s.SqliteError}" : "")}");
        sb.AppendLine($"- **D-Bus Session:** `{Bool(s.SessionBusConnected)}` (Notifications=`{Bool(s.HasNotifications)}`, GNOME show-banners=`{s.GnomeBannersSetting}`, Secrets=`{Bool(s.HasSecretsKeyring)}`, ScreenSaver=`{Bool(s.HasScreenSaver)}`, MutterIdle=`{Bool(s.HasMutterIdleMonitor)}`, Tray=`{Bool(s.HasStatusNotifierTray)}`)");
        sb.AppendLine($"- **D-Bus System:** `{Bool(s.SystemBusConnected)}` (UPower=`{Bool(s.HasUPower)}`, login1=`{Bool(s.HasLogin1)}`, Avahi=`{Bool(s.HasAvahi)}`)");
        sb.AppendLine($"- **MPRIS2 Players:** {(s.ActiveMprisPlayers.Count == 0 ? "none active" : string.Join(", ", s.ActiveMprisPlayers))}");
        sb.AppendLine($"- **Battery:** {s.BatterySummary}");
        sb.AppendLine($"- **Audio Volume:** {s.AudioVolumeSummary}");
        sb.AppendLine($"- **Ollama (`:11434`):** {s.OllamaStatus}");
        sb.AppendLine($"- **Positron (`:19850`):** {s.PositronStatus}");
        return sb.ToString();
    }

    private static string Bool(bool v) => v ? "YES" : "NO";

    private static Dictionary<string, string> ReadOsRelease()
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        const string path = "/etc/os-release";
        if (!File.Exists(path)) return map;
        try
        {
            foreach (var raw in File.ReadAllLines(path))
            {
                var idx = raw.IndexOf('=');
                if (idx <= 0) continue;
                var key = raw[..idx].Trim();
                var val = raw[(idx + 1)..].Trim().Trim('"');
                map[key] = val;
            }
        }
        catch { }
        return map;
    }

    private static List<string> ReadGpus(string lspciOutput)
    {
        var gpus = new List<string>();
        if (!string.IsNullOrWhiteSpace(lspciOutput))
        {
            foreach (var line in lspciOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                if (line.Contains("VGA compatible controller", StringComparison.OrdinalIgnoreCase)
                    || line.Contains("3D controller", StringComparison.OrdinalIgnoreCase)
                    || line.Contains("Display controller", StringComparison.OrdinalIgnoreCase))
                {
                    gpus.Add(line.Trim());
                }
            }
        }

        if (gpus.Count == 0 && Directory.Exists("/sys/class/drm"))
        {
            try
            {
                foreach (var cardDir in Directory.GetDirectories("/sys/class/drm", "card*"))
                {
                    var uevent = Path.Combine(cardDir, "device", "uevent");
                    if (!File.Exists(uevent)) continue;
                    var driver = File.ReadAllLines(uevent)
                        .FirstOrDefault(l => l.StartsWith("DRIVER=", StringComparison.Ordinal))
                        ?.Split('=')[1];
                    if (!string.IsNullOrWhiteSpace(driver))
                        gpus.Add($"{Path.GetFileName(cardDir)}: driver={driver}");
                }
            }
            catch { }
        }

        return gpus;
    }

    private static string ReadNvidiaDriverVersion()
    {
        const string path = "/proc/driver/nvidia/version";
        if (!File.Exists(path)) return "Not present";
        try
        {
            return FirstLine(File.ReadAllText(path), "Present");
        }
        catch
        {
            return "Present (unreadable)";
        }
    }

    private static int CountVulkanIcds()
    {
        const string dir = "/usr/share/vulkan/icd.d";
        if (!Directory.Exists(dir)) return 0;
        try { return Directory.GetFiles(dir, "*.json").Length; }
        catch { return 0; }
    }

    private static async Task<string> ProbeBatterySummaryAsync(CancellationToken ct)
    {
        if (!OperatingSystem.IsLinux())
            return "N/A (non-Linux host)";

        // Primary: UPower DisplayDevice over D-Bus System bus (works reliably on Qualcomm qcom-battmgr & modern laptops)
        try
        {
            var address = DBusAddress.System;
            if (!string.IsNullOrEmpty(address))
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(TimeSpan.FromSeconds(2));

                using var connection = new DBusConnection(address);
                await connection.ConnectAsync().AsTask().WaitAsync(cts.Token).ConfigureAwait(false);

                static MessageBuffer BuildGetAllMessage(DBusConnection conn)
                {
                    using var writer = conn.GetMessageWriter();
                    writer.WriteMethodCallHeader(
                        destination: "org.freedesktop.UPower",
                        path: "/org/freedesktop/UPower/devices/DisplayDevice",
                        @interface: "org.freedesktop.DBus.Properties",
                        member: "GetAll",
                        signature: "s");
                    writer.WriteString("org.freedesktop.UPower.Device");
                    return writer.CreateMessage();
                }

                var props = await connection.CallMethodAsync(
                    BuildGetAllMessage(connection),
                    static (Message msg, object? _) =>
                    {
                        var reader = msg.GetBodyReader();
                        return reader.ReadDictionaryOfStringToVariantValue();
                    },
                    null).WaitAsync(cts.Token).ConfigureAwait(false);

                var isPresent = props.TryGetValue("IsPresent", out var presentVar) && presentVar.GetBool();
                if (isPresent)
                {
                    var pct = props.TryGetValue("Percentage", out var pctVar) ? pctVar.GetDouble() : double.NaN;
                    var stateCode = props.TryGetValue("State", out var stateVar) ? stateVar.GetUInt32() : 0u;
                    var energyRate = props.TryGetValue("EnergyRate", out var rateVar) ? rateVar.GetDouble() : 0.0;

                    var stateLabel = stateCode switch
                    {
                        1 => "Charging",
                        2 => "Discharging",
                        3 => "Empty",
                        4 => "Fully Charged",
                        5 => "Pending Charge",
                        6 => "Pending Discharge",
                        _ => "Unknown"
                    };

                    var pctText = double.IsNaN(pct) ? "?" : $"{pct:0}";
                    var wattsText = energyRate > 0.05 ? $" ({energyRate:0.0} W)" : string.Empty;
                    return $"UPower: {pctText}% [{stateLabel}]{wattsText}";
                }
            }
        }
        catch
        {
            // Fall through to sysfs fallback below.
        }

        return ReadSysfsBatterySummary();
    }

    private static string ReadSysfsBatterySummary()
    {
        const string dir = "/sys/class/power_supply";
        if (!Directory.Exists(dir)) return "N/A";
        try
        {
            var bats = Directory.GetDirectories(dir, "BAT*")
                .Concat(Directory.GetDirectories(dir, "qcom-battmgr-bat*"))
                .Distinct()
                .ToList();
            if (bats.Count == 0) return "No battery (AC / Desktop)";

            var parts = new List<string>();
            foreach (var bat in bats)
            {
                var name = Path.GetFileName(bat);
                var cap = TryReadText(Path.Combine(bat, "capacity"));
                if (string.IsNullOrWhiteSpace(cap))
                {
                    cap = TryComputeRatioPercent(Path.Combine(bat, "energy_now"), Path.Combine(bat, "energy_full"))
                          ?? TryComputeRatioPercent(Path.Combine(bat, "charge_now"), Path.Combine(bat, "charge_full"))
                          ?? "?";
                }

                var status = TryReadText(Path.Combine(bat, "status")) ?? "?";
                var powerRaw = TryReadText(Path.Combine(bat, "power_now"));
                var watts = "";
                if (long.TryParse(powerRaw, out var uW) && uW > 0)
                    watts = $" ({uW / 1_000_000.0:0.0} W)";
                parts.Add($"{name}: {cap}% [{status}]{watts}");
            }
            return string.Join(" · ", parts);
        }
        catch (Exception ex)
        {
            return $"Error ({ex.Message})";
        }
    }

    private static string? TryComputeRatioPercent(string nowPath, string fullPath)
    {
        var nowRaw = TryReadText(nowPath);
        var fullRaw = TryReadText(fullPath);
        if (double.TryParse(nowRaw, out var now) && double.TryParse(fullRaw, out var full) && full > 0)
        {
            var pct = Math.Clamp(now / full * 100.0, 0.0, 100.0);
            return $"{pct:0}";
        }
        return null;
    }

    private static async Task<string> ProbeAudioVolumeAsync(CancellationToken ct)
    {
        var wpctl = await RunCommandAsync("wpctl", "get-volume @DEFAULT_AUDIO_SINK@", 1200, ct).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(wpctl) && wpctl.Contains("Volume:", StringComparison.OrdinalIgnoreCase))
            return $"PipeWire ({wpctl.Trim()})";

        var pactl = await RunCommandAsync("pactl", "get-sink-volume @DEFAULT_SINK@", 1200, ct).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(pactl))
            return $"Pulse ({FirstLine(pactl, pactl.Trim())})";

        return "Unavailable (no wpctl/pactl response)";
    }

    private sealed record DBusProbeResult(
        bool SessionConnected,
        bool SystemConnected,
        bool HasNotifications,
        bool HasSecrets,
        bool HasScreenSaver,
        bool HasMutterIdleMonitor,
        bool HasStatusNotifier,
        bool HasUPower,
        bool HasLogin1,
        bool HasAvahi,
        IReadOnlyList<string> MprisPlayers)
    {
        public static readonly DBusProbeResult Unavailable = new(
            false, false, false, false, false, false, false, false, false, false, []);
    }

    private static async Task<DBusProbeResult> ProbeDBusAsync(CancellationToken ct)
    {
        var sessionNames = new HashSet<string>(StringComparer.Ordinal);
        var systemNames = new HashSet<string>(StringComparer.Ordinal);
        var sessionOk = false;
        var systemOk = false;

        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(2));
            var names = await ListDBusNamesAsync(DBusAddress.Session, timeoutCts.Token).ConfigureAwait(false);
            foreach (var n in names) sessionNames.Add(n);
            sessionOk = true;
        }
        catch { }

        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(2));
            var names = await ListDBusNamesAsync(DBusAddress.System, timeoutCts.Token).ConfigureAwait(false);
            foreach (var n in names) systemNames.Add(n);
            systemOk = true;
        }
        catch { }

        var mpris = sessionNames
            .Where(n => n.StartsWith("org.mpris.MediaPlayer2.", StringComparison.Ordinal))
            .Select(n => n["org.mpris.MediaPlayer2.".Length..])
            .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new DBusProbeResult(
            SessionConnected: sessionOk,
            SystemConnected: systemOk,
            HasNotifications: sessionNames.Contains("org.freedesktop.Notifications"),
            HasSecrets: sessionNames.Contains("org.freedesktop.secrets"),
            HasScreenSaver: sessionNames.Contains("org.gnome.ScreenSaver") || sessionNames.Contains("org.freedesktop.ScreenSaver"),
            HasMutterIdleMonitor: sessionNames.Contains("org.gnome.Mutter.IdleMonitor"),
            HasStatusNotifier: sessionNames.Contains("org.kde.StatusNotifierWatcher"),
            HasUPower: systemNames.Contains("org.freedesktop.UPower"),
            HasLogin1: systemNames.Contains("org.freedesktop.login1"),
            HasAvahi: systemNames.Contains("org.freedesktop.Avahi"),
            MprisPlayers: mpris);
    }

    private static async Task<string[]> ListDBusNamesAsync(string? address, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(address))
            throw new InvalidOperationException("D-Bus address unavailable");

        using var connection = new DBusConnection(address);
        await connection.ConnectAsync().AsTask().WaitAsync(ct).ConfigureAwait(false);

        static MessageBuffer BuildListNamesMessage(DBusConnection conn)
        {
            using var writer = conn.GetMessageWriter();
            writer.WriteMethodCallHeader(
                destination: "org.freedesktop.DBus",
                path: "/org/freedesktop/DBus",
                @interface: "org.freedesktop.DBus",
                member: "ListNames");
            return writer.CreateMessage();
        }

        return await connection.CallMethodAsync(
            BuildListNamesMessage(connection),
            static (Message msg, object? _) =>
            {
                var reader = msg.GetBodyReader();
                return reader.ReadArrayOfString();
            },
            null).WaitAsync(ct).ConfigureAwait(false);
    }

    private static async Task<string> ProbeHttpAsync(string url, string label, CancellationToken ct)
    {
        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromMilliseconds(500) };
            using var response = await client.GetAsync(url, ct).ConfigureAwait(false);
            return $"Online (HTTP {(int)response.StatusCode})";
        }
        catch
        {
            return $"Not running ({label} offline)";
        }
    }

    private static async Task<(string Path, string JournalMode, string QuickCheck, double ElapsedMs, string? Error)> BenchmarkSqliteAsync()
    {
        var dataHome = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        if (string.IsNullOrWhiteSpace(dataHome))
            dataHome = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");

        var dir = Path.Combine(dataHome, "DailySpike");
        var dbPath = Path.Combine(dir, "spike.db3");

        try
        {
            Directory.CreateDirectory(dir);
            var sw = Stopwatch.StartNew();
            var conn = new SQLiteAsyncConnection(dbPath);
            var mode = await conn.ExecuteScalarAsync<string>("PRAGMA journal_mode=WAL;").ConfigureAwait(false) ?? "unknown";
            var check = await conn.ExecuteScalarAsync<string>("PRAGMA quick_check(1);").ConfigureAwait(false) ?? "unknown";
            await conn.CreateTableAsync<SpikeProbeRow>().ConfigureAwait(false);
            var row = new SpikeProbeRow
            {
                Id = "probe",
                Payload = "Daily.Linux Phase 0 WAL OK",
                CreatedAtUtcMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
            };
            await conn.InsertOrReplaceAsync(row).ConfigureAwait(false);
            _ = await conn.FindAsync<SpikeProbeRow>("probe").ConfigureAwait(false);
            await conn.DeleteAsync<SpikeProbeRow>("probe").ConfigureAwait(false);
            sw.Stop();
            await conn.CloseAsync().ConfigureAwait(false);
            return (dbPath, mode, check, sw.Elapsed.TotalMilliseconds, null);
        }
        catch (Exception ex)
        {
            return (dbPath, "error", "error", 0, ex.Message);
        }
    }

    private static async Task<string> RunCommandAsync(string fileName, string arguments, int timeoutMs, CancellationToken ct)
    {
        try
        {
            using var process = new Process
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
            if (!process.Start()) return string.Empty;

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(timeoutMs);

            var stdout = await process.StandardOutput.ReadToEndAsync(timeoutCts.Token).ConfigureAwait(false);
            await process.WaitForExitAsync(timeoutCts.Token).ConfigureAwait(false);
            return stdout.Trim();
        }
        catch
        {
            return string.Empty;
        }
    }

    private static string? TryReadText(string path)
    {
        try { return File.Exists(path) ? File.ReadAllText(path).Trim() : null; }
        catch { return null; }
    }

    private static string FirstLine(string value, string fallback)
    {
        if (string.IsNullOrWhiteSpace(value)) return fallback;
        var line = value.Split('\n', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim();
        return string.IsNullOrWhiteSpace(line) ? fallback : line;
    }
}
