using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Daily_WinUI.Services;

namespace Daily_WinUI.DesktopWidgets;

public static class WidgetsHostLifecycleMode
{
    public const string Independent = "Independent";
    public const string LinkedToMainApp = "LinkedToMainApp";

    public static string Normalize(string? value)
    {
        if (string.Equals(value, LinkedToMainApp, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(value, "linked", StringComparison.OrdinalIgnoreCase))
        {
            return LinkedToMainApp;
        }
        return Independent;
    }
}

public sealed class WidgetsHostStatus
{
    public int ProtocolVersion { get; set; }
    public string HostVersion { get; set; } = string.Empty;
    public int Pid { get; set; }
    public string ExePath { get; set; } = string.Empty;
    public long ExeWriteUtcTicks { get; set; }
    public bool IsPackaged { get; set; }
    public string PackageFamilyName { get; set; } = string.Empty;
    public string DataDir { get; set; } = string.Empty;
    public string SettingsDir { get; set; } = string.Empty;
    public string DbPath { get; set; } = string.Empty;
    public bool DbExists { get; set; }
    public string LifecycleMode { get; set; } = WidgetsHostLifecycleMode.Independent;
    public int RefreshMinutes { get; set; } = 15;
    public DateTime StartedAtUtc { get; set; }
    public int WidgetCount { get; set; }
}

public sealed class WidgetsHostDiagnostics
{
    public bool IsHostAvailable { get; set; }
    public bool IsHostRunning { get; set; }
    public WidgetsHostStatus? Status { get; set; }
    public bool IsUnifiedDb { get; set; }
    public bool HasVersionOrPathMismatch { get; set; }
    public string? MismatchReason { get; set; }
    public string ExpectedExePath { get; set; } = string.Empty;
    public string ExpectedDataDir { get; set; } = string.Empty;
    public string ExpectedSettingsDir { get; set; } = string.Empty;
    public bool LegacySplitBrainFileDetected { get; set; }
}

public static class WidgetsHostIpc
{
    public const string MutexName = "Daily_WidgetsHost_SingleInstance_Mutex";
    public const string PipeName = "Daily_WidgetsHost_IpcPipe";
    public const int ProtocolVersion = 2;

    private static readonly SemaphoreSlim _lifecycleLock = new(1, 1);
    private static readonly JsonSerializerOptions _jsonOptions = new() { PropertyNameCaseInsensitive = true };

    private static readonly object _jobLock = new();
    private static IntPtr _linkedJobHandle = IntPtr.Zero;

    /// <summary>
    /// True when this code is executing inside the Daily.WidgetsHost.exe process.
    /// </summary>
    public static bool IsRunningInHostProcess { get; set; } = false;

    // ── Windows JobObject P/Invoke (LinkedToMainApp lifecycle) ──
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateJobObjectW(IntPtr lpJobAttributes, string? lpName);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetInformationJobObject(
        IntPtr hJob,
        int jobObjectInfoClass,
        ref JOBOBJECT_EXTENDED_LIMIT_INFORMATION lpJobObjectInfo,
        int cbJobObjectInfoLength);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AssignProcessToJobObject(IntPtr hJob, IntPtr hProcess);

    private const int JobObjectExtendedLimitInformation = 9;
    private const uint JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE = 0x00002000;

    [StructLayout(LayoutKind.Sequential)]
    private struct JOBOBJECT_BASIC_LIMIT_INFORMATION
    {
        public long PerProcessUserTimeLimit;
        public long PerJobUserTimeLimit;
        public uint LimitFlags;
        public UIntPtr MinimumWorkingSetSize;
        public UIntPtr MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public UIntPtr Affinity;
        public uint PriorityClass;
        public uint SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IO_COUNTERS
    {
        public ulong ReadOperationCount;
        public ulong WriteOperationCount;
        public ulong OtherOperationCount;
        public ulong ReadTransferCount;
        public ulong WriteTransferCount;
        public ulong OtherTransferCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JOBOBJECT_EXTENDED_LIMIT_INFORMATION
    {
        public JOBOBJECT_BASIC_LIMIT_INFORMATION BasicLimitInformation;
        public IO_COUNTERS IoInfo;
        public UIntPtr ProcessMemoryLimit;
        public UIntPtr JobMemoryLimit;
        public UIntPtr PeakProcessMemoryUsed;
        public UIntPtr PeakJobMemoryUsed;
    }

    private static IntPtr GetOrCreateLinkedJobHandle()
    {
        lock (_jobLock)
        {
            if (_linkedJobHandle != IntPtr.Zero) return _linkedJobHandle;

            try
            {
                var hJob = CreateJobObjectW(IntPtr.Zero, null);
                if (hJob == IntPtr.Zero) return IntPtr.Zero;

                var info = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION();
                info.BasicLimitInformation.LimitFlags = JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE;

                if (SetInformationJobObject(
                    hJob,
                    JobObjectExtendedLimitInformation,
                    ref info,
                    Marshal.SizeOf<JOBOBJECT_EXTENDED_LIMIT_INFORMATION>()))
                {
                    _linkedJobHandle = hJob;
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[WidgetsHostIpc] JobObject setup failed: {ex.Message}");
            }

            return _linkedJobHandle;
        }
    }

    public static int? ReadRecordedHostPid()
    {
        try
        {
            var pidPath = DailyStoragePaths.WidgetsHostPidFilePath;
            if (!File.Exists(pidPath)) return null;
            var raw = File.ReadAllText(pidPath).Trim();
            if (int.TryParse(raw, out int pid) && pid > 0)
            {
                return pid;
            }
        }
        catch { }
        return null;
    }

    public static bool IsKnownWidgetsHostPid(int pid)
    {
        if (pid <= 0) return false;
        var recorded = ReadRecordedHostPid();
        return recorded.HasValue && recorded.Value == pid;
    }

    public static string GetHostExecutablePath()
    {
        // Unified single-binary host mode: Daily.WinUI.exe --widgets-host
        // Guarantees identical MSIX identity, resources.pri, App.xbf, and zero 0x80000012 collisions.
        var selfExe = Environment.ProcessPath;
        if (!string.IsNullOrEmpty(selfExe) && File.Exists(selfExe) &&
            Path.GetFileName(selfExe).Equals("Daily.WinUI.exe", StringComparison.OrdinalIgnoreCase))
        {
            return selfExe;
        }

        var localMainExe = Path.Combine(AppContext.BaseDirectory, "Daily.WinUI.exe");
        if (File.Exists(localMainExe))
        {
            return localMainExe;
        }

        return selfExe ?? localMainExe;
    }

    public static bool IsHostAvailable()
    {
        if (IsRunningInHostProcess) return false;
        return File.Exists(GetHostExecutablePath());
    }

    public static bool IsHostRunning()
    {
        if (IsRunningInHostProcess) return true;
        try
        {
            using var mutex = Mutex.OpenExisting(MutexName);
            return true;
        }
        catch
        {
            try
            {
                var recorded = ReadRecordedHostPid();
                if (recorded.HasValue && recorded.Value != Environment.ProcessId)
                {
                    try
                    {
                        using var proc = Process.GetProcessById(recorded.Value);
                        if (!proc.HasExited) return true;
                    }
                    catch { }
                }

                return Process.GetProcessesByName("Daily.WidgetsHost").Length > 0;
            }
            catch
            {
                return false;
            }
        }
    }

    public static async Task<string?> SendCommandWithResponseAsync(string command, int timeoutMs = 1500)
    {
        try
        {
            using var client = new NamedPipeClientStream(".", PipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
            using var cts = new CancellationTokenSource(timeoutMs);
            await client.ConnectAsync(cts.Token);
            using var writer = new StreamWriter(client, leaveOpen: true) { AutoFlush = true };
            using var reader = new StreamReader(client, leaveOpen: true);
            await writer.WriteLineAsync(command.AsMemory(), cts.Token);
            var response = await reader.ReadLineAsync(cts.Token);
            return response;
        }
        catch
        {
            return null;
        }
    }

    private static async Task<bool> SendLegacyOneWayCommandAsync(string command, int timeoutMs = 800)
    {
        try
        {
            using var client = new NamedPipeClientStream(".", PipeName, PipeDirection.Out, PipeOptions.Asynchronous);
            using var cts = new CancellationTokenSource(timeoutMs);
            await client.ConnectAsync(cts.Token);
            using var writer = new StreamWriter(client) { AutoFlush = true };
            await writer.WriteLineAsync(command.AsMemory(), cts.Token);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static async Task<bool> SendCommandAsync(string command, int timeoutMs = 1500)
    {
        var resp = await SendCommandWithResponseAsync(command, timeoutMs);
        if (resp != null) return true;
        return await SendLegacyOneWayCommandAsync(command, Math.Min(timeoutMs, 600));
    }

    public static async Task<WidgetsHostStatus?> GetHostStatusAsync(int timeoutMs = 1200)
    {
        var json = await SendCommandWithResponseAsync("status", timeoutMs);
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            return JsonSerializer.Deserialize<WidgetsHostStatus>(json, _jsonOptions);
        }
        catch
        {
            return null;
        }
    }

    public static async Task<WidgetsHostDiagnostics> GetDiagnosticsAsync()
    {
        var expectedExe = GetHostExecutablePath();
        var expectedData = DailyStoragePaths.DataDir;
        var expectedSettings = DailyStoragePaths.SettingsDir;
        var diag = new WidgetsHostDiagnostics
        {
            IsHostAvailable = IsHostAvailable(),
            IsHostRunning = IsHostRunning(),
            ExpectedExePath = expectedExe,
            ExpectedDataDir = expectedData,
            ExpectedSettingsDir = expectedSettings
        };

        try
        {
            if (DailyStoragePaths.IsPackaged)
            {
                var legacyDb = DailyStoragePaths.GetLegacyUnpackagedDatabasePath();
                diag.LegacySplitBrainFileDetected =
                    !DailyStoragePaths.PathsEqual(legacyDb, DailyStoragePaths.DatabasePath) &&
                    File.Exists(legacyDb);
            }
        }
        catch { }

        if (!diag.IsHostRunning)
        {
            return diag;
        }

        var status = await GetHostStatusAsync(1200);
        diag.Status = status;

        if (status == null)
        {
            diag.HasVersionOrPathMismatch = true;
            diag.MismatchReason = "Host does not support IPC v2 status handshake (legacy instance or unresponsive).";
            return diag;
        }

        diag.IsUnifiedDb =
            status.IsPackaged == DailyStoragePaths.IsPackaged &&
            DailyStoragePaths.PathsEqual(status.DataDir, expectedData) &&
            DailyStoragePaths.PathsEqual(status.SettingsDir, expectedSettings);

        var reasons = new List<string>();
        if (status.ProtocolVersion != ProtocolVersion)
        {
            reasons.Add($"IPC v{status.ProtocolVersion} != v{ProtocolVersion}");
        }
        if (status.IsPackaged != DailyStoragePaths.IsPackaged)
        {
            reasons.Add(status.IsPackaged ? "Host is packaged while DayOne is unpackaged" : "Host is unpackaged (split-brain MSIX)");
        }
        if (!DailyStoragePaths.PathsEqual(status.DataDir, expectedData))
        {
            reasons.Add("Database directory mismatch");
        }
        if (!DailyStoragePaths.PathsEqual(status.SettingsDir, expectedSettings))
        {
            reasons.Add("Settings directory mismatch");
        }
        if (File.Exists(expectedExe))
        {
            if (!DailyStoragePaths.PathsEqual(status.ExePath, expectedExe))
            {
                reasons.Add("Executable path mismatch");
            }
            else
            {
                var expectedTicks = File.GetLastWriteTimeUtc(expectedExe).Ticks;
                if (Math.Abs(status.ExeWriteUtcTicks - expectedTicks) > TimeSpan.TicksPerSecond * 2)
                {
                    reasons.Add("Newer host build available");
                }
            }
        }

        var desiredMode = WidgetsHostLifecycleMode.Normalize(SettingsService.Load().DesktopWidgetsLifecycleMode);
        if (!string.Equals(status.LifecycleMode, desiredMode, StringComparison.OrdinalIgnoreCase))
        {
            reasons.Add($"Lifecycle mode {status.LifecycleMode} != {desiredMode}");
        }

        if (reasons.Count > 0)
        {
            diag.HasVersionOrPathMismatch = true;
            diag.MismatchReason = string.Join(" · ", reasons);
        }

        return diag;
    }

    public static void EnsureHostRunning()
    {
        _ = EnsureHostRunningAsync();
    }

    public static async Task<bool> EnsureHostRunningAsync(bool forceRestart = false)
    {
        if (IsRunningInHostProcess) return true;

        var exePath = GetHostExecutablePath();
        if (!File.Exists(exePath)) return false;

        await _lifecycleLock.WaitAsync();
        try
        {
            var desiredMode = WidgetsHostLifecycleMode.Normalize(SettingsService.Load().DesktopWidgetsLifecycleMode);

            if (!forceRestart && IsHostRunning())
            {
                var status = await GetHostStatusAsync(1200);
                if (status != null && IsStatusHealthy(status, exePath, desiredMode))
                {
                    return true;
                }

                // Mismatched or legacy host: cleanly shut it down before starting the unified version
                await ShutdownAndCleanupProcessesAsync();
            }
            else if (forceRestart && IsHostRunning())
            {
                await ShutdownAndCleanupProcessesAsync();
            }

            StartHostProcess(exePath, desiredMode);

            // Wait up to ~3s for IPC v2 pipe handshake readiness
            for (int i = 0; i < 12; i++)
            {
                await Task.Delay(250);
                var status = await GetHostStatusAsync(600);
                if (status != null)
                {
                    return true;
                }
            }

            return IsHostRunning();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[WidgetsHostIpc] EnsureHostRunningAsync warning: {ex.Message}");
            return false;
        }
        finally
        {
            _lifecycleLock.Release();
        }
    }

    private static bool IsStatusHealthy(WidgetsHostStatus status, string expectedExePath, string desiredMode)
    {
        if (status.ProtocolVersion != ProtocolVersion) return false;
        if (status.IsPackaged != DailyStoragePaths.IsPackaged) return false;
        if (!DailyStoragePaths.PathsEqual(status.DataDir, DailyStoragePaths.DataDir)) return false;
        if (!DailyStoragePaths.PathsEqual(status.SettingsDir, DailyStoragePaths.SettingsDir)) return false;
        if (!DailyStoragePaths.PathsEqual(status.ExePath, expectedExePath)) return false;
        if (!string.Equals(status.LifecycleMode, desiredMode, StringComparison.OrdinalIgnoreCase)) return false;

        try
        {
            var expectedTicks = File.GetLastWriteTimeUtc(expectedExePath).Ticks;
            if (Math.Abs(status.ExeWriteUtcTicks - expectedTicks) > TimeSpan.TicksPerSecond * 2)
            {
                return false;
            }
        }
        catch { }

        return true;
    }

    private static void StartHostProcess(string exePath, string lifecycleMode)
    {
        var argsList = new List<string>
        {
            "--widgets-host",
            $"--data-dir \"{DailyStoragePaths.DataDir}\"",
            $"--settings-dir \"{DailyStoragePaths.SettingsDir}\"",
            $"--cosmos-cache-dir \"{DailyStoragePaths.CosmosCacheDir}\"",
            $"--lifecycle={lifecycleMode}"
        };

        bool isLinked = string.Equals(lifecycleMode, WidgetsHostLifecycleMode.LinkedToMainApp, StringComparison.OrdinalIgnoreCase);
        if (isLinked)
        {
            argsList.Add($"--parent-pid={Environment.ProcessId}");
        }

        // CRITICAL: UseShellExecute = false invokes CreateProcessW directly so a packaged MSIX parent
        // passes its package identity token natively to the sibling Daily.WinUI.exe --widgets-host process.
        var psi = new ProcessStartInfo
        {
            FileName = exePath,
            Arguments = string.Join(" ", argsList),
            WorkingDirectory = Path.GetDirectoryName(exePath) ?? AppContext.BaseDirectory,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        var proc = Process.Start(psi);
        if (isLinked && proc != null)
        {
            try
            {
                var hJob = GetOrCreateLinkedJobHandle();
                if (hJob != IntPtr.Zero)
                {
                    AssignProcessToJobObject(hJob, proc.Handle);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[WidgetsHostIpc] AssignProcessToJobObject warning: {ex.Message}");
            }
        }
    }

    private static List<Process> GetTargetedHostProcesses()
    {
        var list = new List<Process>();
        var seen = new HashSet<int>();

        // 1. Recorded sibling host PID (NEVER include our own main Daily.WinUI PID!)
        var recorded = ReadRecordedHostPid();
        if (recorded.HasValue && recorded.Value != Environment.ProcessId && seen.Add(recorded.Value))
        {
            try
            {
                var p = Process.GetProcessById(recorded.Value);
                if (!p.HasExited) list.Add(p);
                else p.Dispose();
            }
            catch { }
        }

        // 2. Any legacy Daily.WidgetsHost.exe processes
        foreach (var proc in Process.GetProcessesByName("Daily.WidgetsHost"))
        {
            if (proc.Id != Environment.ProcessId && seen.Add(proc.Id))
            {
                list.Add(proc);
            }
            else
            {
                proc.Dispose();
            }
        }

        return list;
    }

    private static async Task ShutdownAndCleanupProcessesAsync()
    {
        // 1. Try graceful shutdown on v2 pipe, then fallback to v1 one-way pipe
        var resp = await SendCommandWithResponseAsync("shutdown", 700);
        if (resp == null)
        {
            await SendLegacyOneWayCommandAsync("shutdown", 500);
        }

        // 2. Wait up to 1500ms for recorded host PID / legacy host processes to exit cleanly
        var deadline = DateTime.UtcNow.AddMilliseconds(1500);
        while (DateTime.UtcNow < deadline)
        {
            var alive = GetTargetedHostProcesses();
            bool anyAlive = alive.Count > 0;
            foreach (var p in alive) p.Dispose();
            if (!anyAlive && !IsHostRunning())
            {
                return;
            }
            await Task.Delay(120);
        }

        // 3. Terminate ONLY targeted host/orphan processes (never main Daily.WinUI.exe)
        foreach (var proc in GetTargetedHostProcesses())
        {
            try
            {
                proc.Kill(entireProcessTree: true);
                proc.WaitForExit(1000);
            }
            catch { }
            finally
            {
                proc.Dispose();
            }
        }
    }

    public static Task<bool> RestartHostAsync()
    {
        return EnsureHostRunningAsync(forceRestart: true);
    }

    public static async Task<WidgetsHostDiagnostics> RepairHostAsync()
    {
        if (IsRunningInHostProcess)
        {
            return await GetDiagnosticsAsync();
        }

        await _lifecycleLock.WaitAsync();
        try
        {
            await ShutdownAndCleanupProcessesAsync();
            await WidgetsHostAutoStartManager.RepairAutoStartAsync();
        }
        finally
        {
            _lifecycleLock.Release();
        }

        var settings = SettingsService.Reload();
        if (settings.DesktopWidgetsEnabled && IsHostAvailable())
        {
            await EnsureHostRunningAsync(forceRestart: false);
        }

        return await GetDiagnosticsAsync();
    }

    /// <summary>
    /// Called ONLY on true app Exit (never on Close-to-Tray).
    /// Shuts down Daily.WidgetsHost synchronously if lifecycle mode is LinkedToMainApp.
    /// </summary>
    public static void ShutdownHostIfLinked()
    {
        if (IsRunningInHostProcess) return;
        try
        {
            var mode = WidgetsHostLifecycleMode.Normalize(SettingsService.Load().DesktopWidgetsLifecycleMode);
            if (!string.Equals(mode, WidgetsHostLifecycleMode.LinkedToMainApp, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            if (!IsHostRunning()) return;

            // Execute on a thread-pool thread to guarantee zero UI-thread SynchronizationContext deadlock
            var sent = Task.Run(() =>
            {
                try
                {
                    using var client = new NamedPipeClientStream(".", PipeName, PipeDirection.InOut);
                    client.Connect(450);
                    using var writer = new StreamWriter(client, leaveOpen: true) { AutoFlush = true };
                    writer.WriteLine("shutdown");
                    return true;
                }
                catch
                {
                    try
                    {
                        using var legacy = new NamedPipeClientStream(".", PipeName, PipeDirection.Out);
                        legacy.Connect(300);
                        using var writer = new StreamWriter(legacy, leaveOpen: true) { AutoFlush = true };
                        writer.WriteLine("shutdown");
                        return true;
                    }
                    catch
                    {
                        return false;
                    }
                }
            }).Wait(750);

            if (!sent)
            {
                Debug.WriteLine("[WidgetsHostIpc] ShutdownHostIfLinked timed out or pipe unavailable; JobObject/parent watcher will terminate host.");
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[WidgetsHostIpc] ShutdownHostIfLinked warning: {ex.Message}");
        }
    }

    public static void ForwardNavigationToMainApp(int tabIndex)
    {
        Task.Run(async () =>
        {
            try
            {
                using var client = new NamedPipeClientStream(".", "DailyWinUI_ProtocolPipe", PipeDirection.Out);
                using var cts = new CancellationTokenSource(600);
                await client.ConnectAsync(cts.Token);
                using var writer = new StreamWriter(client) { AutoFlush = true };
                await writer.WriteLineAsync($"nav:{tabIndex}".AsMemory(), cts.Token);
                return;
            }
            catch
            {
                // Main app is not running; launch it
            }

            try
            {
                if (DailyStoragePaths.IsPackaged)
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = $"com.intellidream.daily.desktop://navigate?tab={tabIndex}",
                        UseShellExecute = true
                    });
                    return;
                }

                var winUiExe = FindUnpackagedMainAppExe();
                if (!string.IsNullOrEmpty(winUiExe) && File.Exists(winUiExe))
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = winUiExe,
                        Arguments = $"--nav:{tabIndex}",
                        UseShellExecute = true
                    });
                }
                else
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = $"com.intellidream.daily.desktop://navigate?tab={tabIndex}",
                        UseShellExecute = true
                    });
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[WidgetsHostIpc] Failed to launch main app: {ex.Message}");
            }
        });
    }

    public static void NotifyMainApp(string command)
    {
        if (string.IsNullOrWhiteSpace(command)) return;
        Task.Run(async () =>
        {
            try
            {
                using var client = new NamedPipeClientStream(".", "DailyWinUI_ProtocolPipe", PipeDirection.Out);
                using var cts = new CancellationTokenSource(600);
                await client.ConnectAsync(cts.Token);
                using var writer = new StreamWriter(client) { AutoFlush = true };
                await writer.WriteLineAsync(command.AsMemory(), cts.Token);
            }
            catch { }
        });
    }

    public static void ForwardUriToMainApp(string uriString)
    {
        if (string.IsNullOrWhiteSpace(uriString)) return;
        Task.Run(async () =>
        {
            try
            {
                using var client = new NamedPipeClientStream(".", "DailyWinUI_ProtocolPipe", PipeDirection.Out);
                using var cts = new CancellationTokenSource(700);
                await client.ConnectAsync(cts.Token);
                using var writer = new StreamWriter(client) { AutoFlush = true };
                await writer.WriteLineAsync(uriString.AsMemory(), cts.Token);
                return;
            }
            catch
            {
                // Main app is not running; launch it with URI
            }

            try
            {
                if (DailyStoragePaths.IsPackaged)
                {
                    var launchUri = uriString.StartsWith("daily://", StringComparison.OrdinalIgnoreCase)
                        ? "com.intellidream.daily.desktop://" + uriString["daily://".Length..]
                        : uriString;
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = launchUri,
                        UseShellExecute = true
                    });
                    return;
                }

                var winUiExe = FindUnpackagedMainAppExe();
                if (!string.IsNullOrEmpty(winUiExe) && File.Exists(winUiExe))
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = winUiExe,
                        Arguments = $"\"{uriString}\"",
                        UseShellExecute = true
                    });
                }
                else
                {
                    ForwardNavigationToMainApp(3);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[WidgetsHostIpc] ForwardUriToMainApp failed: {ex.Message}");
            }
        });
    }

    private static string? FindUnpackagedMainAppExe()
    {
        var baseDir = AppContext.BaseDirectory;

        // Parent directory when running inside WidgetsHost\ subfolder
        try
        {
            var parentExe = Path.GetFullPath(Path.Combine(baseDir, "..", "Daily.WinUI.exe"));
            if (File.Exists(parentExe)) return parentExe;
        }
        catch { }

        // Same directory fallback
        var sameDirExe = Path.Combine(baseDir, "Daily.WinUI.exe");
        if (File.Exists(sameDirExe)) return sameDirExe;

        // Dev bin search fallback
        try
        {
            var dir = new DirectoryInfo(baseDir);
            while (dir != null && !dir.Name.Equals("WinUI", StringComparison.OrdinalIgnoreCase) && dir.Parent != null)
            {
                dir = dir.Parent;
            }
            if (dir != null && dir.Name.Equals("WinUI", StringComparison.OrdinalIgnoreCase))
            {
                var winUiBin = Path.Combine(dir.FullName, "Daily.WinUI", "bin");
                if (Directory.Exists(winUiBin))
                {
                    var candidates = Directory.GetFiles(winUiBin, "Daily.WinUI.exe", SearchOption.AllDirectories);
                    if (candidates.Length > 0)
                    {
                        return candidates.OrderByDescending(File.GetLastWriteTimeUtc).First();
                    }
                }
            }
        }
        catch { }

        return null;
    }
}
