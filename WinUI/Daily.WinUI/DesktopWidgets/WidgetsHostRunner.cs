#if !WIDGETS_HOST
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Daily.Services;
using Daily.Services.Finances;
using Daily.Services.Health;
using Daily_WinUI.Services;
using Daily_WinUI.Services.Cosmos;
using Daily_WinUI.WidgetsHost.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;

namespace Daily_WinUI.DesktopWidgets;

/// <summary>
/// Runs Daily.WinUI.exe as a lean, dedicated out-of-process Desktop Widgets Host
/// sharing DayOne's exact MSIX identity, resources.pri, App.xbf, and LocalCache storage
/// without loading MainWindow, Supabase, Syncfusion, WebView2, or LLamaSharp.
/// </summary>
public static class WidgetsHostRunner
{
    public static string LifecycleMode { get; private set; } = WidgetsHostLifecycleMode.Independent;
    public static int ParentPid { get; private set; }

    private static DateTime _startedAtUtc = DateTime.UtcNow;
    private static long _exeWriteUtcTicks;
    private static DispatcherTimer? _refreshTimer;
    private static DispatcherQueue? _hostDispatcherQueue;

    private static void Log(string msg)
    {
        try
        {
            var p = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "daily_widgetshost_debug.log");
            File.AppendAllText(p, $"[{DateTime.UtcNow:yyyy-MM-dd HH:mm:ss.fff}] [PID={Environment.ProcessId}] {msg}\r\n");
        }
        catch { }
    }

    public static bool ShouldRunAsWidgetsHost(string[]? args)
    {
        if (args != null)
        {
            foreach (var arg in args)
            {
                if (string.Equals(arg, "--widgets-host", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
        }

        try
        {
            var activated = AppInstance.GetCurrent().GetActivatedEventArgs();
            if (activated.Kind == ExtendedActivationKind.StartupTask &&
                activated.Data is Windows.ApplicationModel.Activation.IStartupTaskActivatedEventArgs startupArgs &&
                string.Equals(startupArgs.TaskId, WidgetsHostAutoStartManager.StartupTaskId, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        catch
        {
            // Ignore when AppLifecycle activation args aren't available
        }

        return false;
    }

    private static List<string> ParseRuntimeArgsAndFilterCommands(string[]? args)
    {
        var ipcCommands = new List<string>();
        if (args == null || args.Length == 0) return ipcCommands;

        DailyStoragePaths.ConfigureFromArgs(args);

        for (int i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            if (string.IsNullOrWhiteSpace(arg)) continue;

            if (arg.Equals("--widgets-host", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            if (arg.Equals("--data-dir", StringComparison.OrdinalIgnoreCase) ||
                arg.Equals("--settings-dir", StringComparison.OrdinalIgnoreCase) ||
                arg.Equals("--cosmos-cache-dir", StringComparison.OrdinalIgnoreCase))
            {
                i++;
                continue;
            }
            if (arg.StartsWith("--data-dir=", StringComparison.OrdinalIgnoreCase) ||
                arg.StartsWith("--settings-dir=", StringComparison.OrdinalIgnoreCase) ||
                arg.StartsWith("--cosmos-cache-dir=", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            if (arg.StartsWith("--lifecycle=", StringComparison.OrdinalIgnoreCase))
            {
                LifecycleMode = WidgetsHostLifecycleMode.Normalize(arg["--lifecycle=".Length..]);
                continue;
            }
            if (arg.Equals("--lifecycle", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                LifecycleMode = WidgetsHostLifecycleMode.Normalize(args[++i]);
                continue;
            }
            if (arg.StartsWith("--parent-pid=", StringComparison.OrdinalIgnoreCase))
            {
                if (int.TryParse(arg["--parent-pid=".Length..], out var ppid) && ppid > 0)
                {
                    ParentPid = ppid;
                }
                continue;
            }
            if (arg.Equals("--parent-pid", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                if (int.TryParse(args[++i], out var ppid) && ppid > 0)
                {
                    ParentPid = ppid;
                }
                continue;
            }

            ipcCommands.Add(arg);
        }

        return ipcCommands;
    }

    private static void WritePidFile()
    {
        try
        {
            Directory.CreateDirectory(DailyStoragePaths.SettingsDir);
            File.WriteAllText(DailyStoragePaths.WidgetsHostPidFilePath, Environment.ProcessId.ToString());
        }
        catch { }
    }

    private static void CleanupPidFileIfOwned()
    {
        try
        {
            var pidPath = DailyStoragePaths.WidgetsHostPidFilePath;
            if (!File.Exists(pidPath)) return;
            var content = File.ReadAllText(pidPath).Trim();
            if (int.TryParse(content, out int recordedPid) && recordedPid == Environment.ProcessId)
            {
                File.Delete(pidPath);
            }
        }
        catch { }
    }

    public static void Run(string[]? args)
    {
        var forwardCommands = ParseRuntimeArgsAndFilterCommands(args);

        Log($"Host mode enter. Args: {(args != null ? string.Join(" ", args) : "none")}");
        Log($"Identity: IsPackaged={DailyStoragePaths.IsPackaged}, PFN={DailyStoragePaths.PackageFamilyName ?? "<none>"}, Version={DailyStoragePaths.AppVersion}");
        Log($"Paths: DataDir={DailyStoragePaths.DataDir}, SettingsDir={DailyStoragePaths.SettingsDir}, CosmosCacheDir={DailyStoragePaths.CosmosCacheDir}");
        Log($"Lifecycle: Mode={LifecycleMode}, ParentPid={ParentPid}");

        try
        {
            bool createdNew;
            Mutex? mutex = null;
            try
            {
                mutex = new Mutex(true, WidgetsHostIpc.MutexName, out createdNew);
            }
            catch (AbandonedMutexException)
            {
                createdNew = true;
            }

            Log($"Mutex check: createdNew={createdNew}");

            if (!createdNew)
            {
                var cmd = forwardCommands.Count > 0 ? string.Join(" ", forwardCommands) : "show_all";
                Log($"Another host instance is running, forwarding command '{cmd}' and exiting.");
                WidgetsHostIpc.SendCommandAsync(cmd, 1200).GetAwaiter().GetResult();
                return;
            }

            WidgetsHostIpc.IsRunningInHostProcess = true;
            WritePidFile();
            AppDomain.CurrentDomain.ProcessExit += (_, _) => CleanupPidFileIfOwned();

            Application.Start(_ =>
            {
                try
                {
                    var context = new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread());
                    SynchronizationContext.SetSynchronizationContext(context);
                    new App(isWidgetsHostMode: true);
                }
                catch (Exception ex)
                {
                    Log($"Exception inside host Application.Start callback: {ex}");
                    throw;
                }
            });

            Log("Host Application.Start finished.");
            CleanupPidFileIfOwned();
            GC.KeepAlive(mutex);
        }
        catch (Exception ex)
        {
            Log($"FATAL EXCEPTION in WidgetsHostRunner.Run: {ex}");
            CleanupPidFileIfOwned();
        }
    }

    public static void OnHostAppLaunched(App app)
    {
        _startedAtUtc = DateTime.UtcNow;
        try
        {
            var exe = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(exe) && File.Exists(exe))
            {
                _exeWriteUtcTicks = File.GetLastWriteTimeUtc(exe).Ticks;
            }
        }
        catch { }

        Log("OnHostAppLaunched entered");
        _hostDispatcherQueue = DispatcherQueue.GetForCurrentThread();

        var services = new ServiceCollection();
        ConfigureHostServices(services);
        app.SetHostServices(services.BuildServiceProvider(), _hostDispatcherQueue);

        WidgetsHostIpc.IsRunningInHostProcess = true;

        Log($"Calling DesktopWidgetManager.Instance.Initialize() (DB={DailyStoragePaths.DatabasePath})...");
        DesktopWidgetManager.Instance.Initialize();
        Log($"DesktopWidgetManager.Instance.Initialize() completed. ActiveWidgets={DesktopWidgetManager.Instance.ActiveWidgets.Count}");

        StartIpcListener();
        StartParentExitWatcherIfLinked();

        _refreshTimer = new DispatcherTimer();
        UpdateRefreshTimerFromSettings();
        _refreshTimer.Tick += (_, _) =>
        {
            try
            {
                DesktopWidgetManager.Instance.RefreshAllWidgets();
            }
            catch { }
        };
        _refreshTimer.Start();
    }

    private static void ConfigureHostServices(IServiceCollection services)
    {
        var db = new DatabaseService(DailyStoragePaths.DataDir);
        services.AddSingleton<IDatabaseService>(db);

        services.AddSingleton<IHabitsService, WidgetsHostHabitsService>();
        services.AddSingleton<IHealthHubService, WidgetsHostHealthService>();
        services.AddSingleton<IFinancesService, WidgetsHostFinancesService>();
        services.AddSingleton<ITagdosService, WidgetsHostTagdosService>();

        services.AddSingleton<WeatherClient>();
        services.AddSingleton<LocationService>();
        services.AddSingleton(AstronomyService.Shared);
    }

    private static void UpdateRefreshTimerFromSettings()
    {
        if (_refreshTimer == null) return;
        var mins = Math.Clamp(Daily_WinUI.Services.SettingsService.Load().DesktopWidgetsRefreshMinutes, 5, 120);
        var desired = TimeSpan.FromMinutes(mins);
        if (_refreshTimer.Interval != desired)
        {
            _refreshTimer.Interval = desired;
            Log($"Refresh timer interval updated to {mins} min.");
        }
    }

    private static void StartParentExitWatcherIfLinked()
    {
        if (!string.Equals(LifecycleMode, WidgetsHostLifecycleMode.LinkedToMainApp, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }
        int parentPid = ParentPid;
        if (parentPid <= 0) return;

        _ = Task.Run(async () =>
        {
            try
            {
                using var parentProc = Process.GetProcessById(parentPid);
                await parentProc.WaitForExitAsync();
            }
            catch
            {
                // Parent already exited or inaccessible
            }

            Log($"Parent PID {parentPid} exited while in LinkedToMainApp mode. Shutting down host cleanly.");
            _hostDispatcherQueue?.TryEnqueue(() =>
            {
                try { App.Current?.CloseAllSecondaryWindows(); } catch { }
                CleanupPidFileIfOwned();
                Environment.Exit(0);
            });
            await Task.Delay(1000);
            CleanupPidFileIfOwned();
            Environment.Exit(0);
        });
    }

    private static string BuildStatusJson()
    {
        var settings = Daily_WinUI.Services.SettingsService.Load();
        var status = new WidgetsHostStatus
        {
            ProtocolVersion = WidgetsHostIpc.ProtocolVersion,
            HostVersion = DailyStoragePaths.AppVersion,
            Pid = Environment.ProcessId,
            ExePath = Environment.ProcessPath ?? string.Empty,
            ExeWriteUtcTicks = _exeWriteUtcTicks,
            IsPackaged = DailyStoragePaths.IsPackaged,
            PackageFamilyName = DailyStoragePaths.PackageFamilyName ?? string.Empty,
            DataDir = DailyStoragePaths.DataDir,
            SettingsDir = DailyStoragePaths.SettingsDir,
            DbPath = DailyStoragePaths.DatabasePath,
            DbExists = File.Exists(DailyStoragePaths.DatabasePath),
            LifecycleMode = WidgetsHostLifecycleMode.Normalize(LifecycleMode),
            RefreshMinutes = Math.Clamp(settings.DesktopWidgetsRefreshMinutes, 5, 120),
            StartedAtUtc = _startedAtUtc,
            WidgetCount = DesktopWidgetManager.Instance.ActiveWidgets.Count
        };
        return JsonSerializer.Serialize(status);
    }

    private static void StartIpcListener()
    {
        var thread = new Thread(() =>
        {
            while (true)
            {
                try
                {
                    using var server = new NamedPipeServerStream(
                        WidgetsHostIpc.PipeName,
                        PipeDirection.InOut,
                        NamedPipeServerStream.MaxAllowedServerInstances,
                        PipeTransmissionMode.Byte,
                        PipeOptions.Asynchronous);

                    server.WaitForConnection();
                    using var reader = new StreamReader(server, leaveOpen: true);
                    using var writer = new StreamWriter(server, leaveOpen: true) { AutoFlush = true };

                    var line = reader.ReadLine();
                    if (string.IsNullOrWhiteSpace(line)) continue;

                    string command = line.Trim();

                    if (command.Equals("status", StringComparison.OrdinalIgnoreCase) ||
                        command.Equals("hello", StringComparison.OrdinalIgnoreCase))
                    {
                        writer.WriteLine(BuildStatusJson());
                        continue;
                    }

                    if (command.Equals("ping", StringComparison.OrdinalIgnoreCase))
                    {
                        writer.WriteLine("pong");
                        continue;
                    }

                    if (command.Equals("shutdown", StringComparison.OrdinalIgnoreCase))
                    {
                        Log("[IPC] Received shutdown command.");
                        try { writer.WriteLine("ok"); } catch { }
                        _hostDispatcherQueue?.TryEnqueue(() =>
                        {
                            // Do NOT call HideAll() here — HideAll() persists DesktopWidgetsEnabled=false!
                            try { App.Current?.CloseAllSecondaryWindows(); } catch { }
                            CleanupPidFileIfOwned();
                            Environment.Exit(0);
                        });
                        continue;
                    }

                    try { writer.WriteLine("ok"); } catch { }
                    _hostDispatcherQueue?.TryEnqueue(() => HandleIpcCommand(command));
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[WidgetsHostRunner IPC] Error: {ex.Message}");
                    Thread.Sleep(150);
                }
            }
        })
        {
            IsBackground = true,
            Name = "WidgetsHost_IpcListener"
        };
        thread.Start();
    }

    private static void HandleIpcCommand(string cmd)
    {
        Log($"[IPC] Handling command: '{cmd}'");
        Daily_WinUI.Services.SettingsService.Reload();

        if (cmd.Equals("reload_config", StringComparison.OrdinalIgnoreCase) ||
            cmd.Equals("refresh", StringComparison.OrdinalIgnoreCase))
        {
            UpdateRefreshTimerFromSettings();
            DesktopWidgetManager.Instance.ApplySkinToAllWidgets();
            DesktopWidgetManager.Instance.RefreshAllWidgets();
        }
        else if (cmd.Equals("skin", StringComparison.OrdinalIgnoreCase))
        {
            DesktopWidgetManager.Instance.ApplySkinToAllWidgets();
        }
        else if (cmd.Equals("show_all", StringComparison.OrdinalIgnoreCase))
        {
            DesktopWidgetManager.Instance.ShowAll();
        }
        else if (cmd.Equals("hide_all", StringComparison.OrdinalIgnoreCase))
        {
            DesktopWidgetManager.Instance.HideAll();
        }
        else if (cmd.Equals("lock", StringComparison.OrdinalIgnoreCase))
        {
            DesktopWidgetManager.Instance.SetAllLocked(true);
        }
        else if (cmd.Equals("unlock", StringComparison.OrdinalIgnoreCase))
        {
            DesktopWidgetManager.Instance.SetAllLocked(false);
        }
        else if (cmd.Equals("reset", StringComparison.OrdinalIgnoreCase))
        {
            DesktopWidgetManager.Instance.ResetToDefaults();
        }
        else if (cmd.StartsWith("add:", StringComparison.OrdinalIgnoreCase) || cmd.StartsWith("add_widget:", StringComparison.OrdinalIgnoreCase))
        {
            var parts = cmd.Split(':');
            if (parts.Length >= 5 &&
                Enum.TryParse<DesktopWidgetType>(parts[1], true, out var type) &&
                Enum.TryParse<DesktopWidgetSize>(parts[2], true, out var size) &&
                int.TryParse(parts[3], out int x) &&
                int.TryParse(parts[4], out int y))
            {
                DesktopWidgetManager.Instance.AddWidget(type, size, x, y);
            }
            else if (parts.Length >= 3 &&
                     Enum.TryParse<DesktopWidgetType>(parts[1], true, out var simpleType) &&
                     Enum.TryParse<DesktopWidgetSize>(parts[2], true, out var simpleSize))
            {
                DesktopWidgetManager.Instance.AddWidget(simpleType, simpleSize, 100, 100);
            }
        }
    }
}
#endif
