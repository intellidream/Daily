using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Microsoft.UI.Xaml;
using Daily_WinUI.DesktopWidgets;

namespace Daily_WinUI.WidgetsHost;

public static class HostRuntimeConfig
{
    public static string LifecycleMode { get; set; } = WidgetsHostLifecycleMode.Independent;
    public static int ParentPid { get; set; }
}

public static class Program
{
    private static void Log(string msg)
    {
        try
        {
            var p = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "daily_widgetshost_debug.log");
            File.AppendAllText(p, $"[{DateTime.UtcNow:yyyy-MM-dd HH:mm:ss.fff}] [PID={Environment.ProcessId}] {msg}\r\n");
        }
        catch { }
    }

    private static List<string> ParseRuntimeArgsAndFilterCommands(string[]? args)
    {
        var ipcCommands = new List<string>();
        if (args == null || args.Length == 0) return ipcCommands;

        // First configure shared storage path overrides (--data-dir, --settings-dir, --cosmos-cache-dir)
        DailyStoragePaths.ConfigureFromArgs(args);

        for (int i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            if (string.IsNullOrWhiteSpace(arg)) continue;

            if (arg.Equals("--data-dir", StringComparison.OrdinalIgnoreCase) ||
                arg.Equals("--settings-dir", StringComparison.OrdinalIgnoreCase) ||
                arg.Equals("--cosmos-cache-dir", StringComparison.OrdinalIgnoreCase))
            {
                i++; // skip value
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
                HostRuntimeConfig.LifecycleMode = WidgetsHostLifecycleMode.Normalize(arg["--lifecycle=".Length..]);
                continue;
            }
            if (arg.Equals("--lifecycle", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                HostRuntimeConfig.LifecycleMode = WidgetsHostLifecycleMode.Normalize(args[++i]);
                continue;
            }
            if (arg.StartsWith("--parent-pid=", StringComparison.OrdinalIgnoreCase))
            {
                if (int.TryParse(arg["--parent-pid=".Length..], out var ppid) && ppid > 0)
                {
                    HostRuntimeConfig.ParentPid = ppid;
                }
                continue;
            }
            if (arg.Equals("--parent-pid", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                if (int.TryParse(args[++i], out var ppid) && ppid > 0)
                {
                    HostRuntimeConfig.ParentPid = ppid;
                }
                continue;
            }

            ipcCommands.Add(arg);
        }

        return ipcCommands;
    }

    [STAThread]
    public static void Main(string[] args)
    {
        var forwardCommands = ParseRuntimeArgsAndFilterCommands(args);

        Log($"Main enter. Args: {(args != null ? string.Join(" ", args) : "none")}");
        Log($"Identity: IsPackaged={DailyStoragePaths.IsPackaged}, PFN={DailyStoragePaths.PackageFamilyName ?? "<none>"}, Version={DailyStoragePaths.AppVersion}");
        Log($"Paths: DataDir={DailyStoragePaths.DataDir}, SettingsDir={DailyStoragePaths.SettingsDir}, CosmosCacheDir={DailyStoragePaths.CosmosCacheDir}");
        Log($"Lifecycle: Mode={HostRuntimeConfig.LifecycleMode}, ParentPid={HostRuntimeConfig.ParentPid}");

        try
        {
            WinRT.ComWrappersSupport.InitializeComWrappers();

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
                Log($"Another instance is running, forwarding command '{cmd}' and exiting.");
                WidgetsHostIpc.SendCommandAsync(cmd, 1200).GetAwaiter().GetResult();
                return;
            }

            Application.Start((p) =>
            {
                try
                {
                    var context = new Microsoft.UI.Dispatching.DispatcherQueueSynchronizationContext(
                        Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread());
                    System.Threading.SynchronizationContext.SetSynchronizationContext(context);
                    new App();
                }
                catch (Exception ex)
                {
                    Log($"Exception inside Application.Start callback: {ex}");
                    throw;
                }
            });

            Log("Application.Start finished.");
            GC.KeepAlive(mutex);
        }
        catch (Exception ex)
        {
            Log($"FATAL EXCEPTION in Main: {ex}");
        }
    }
}
