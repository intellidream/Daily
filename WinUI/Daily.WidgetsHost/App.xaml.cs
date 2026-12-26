using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Daily.Services;
using Daily.Services.Finances;
using Daily.Services.Health;
using Daily_WinUI.DesktopWidgets;
using Daily_WinUI.Services;
using Daily_WinUI.Services.Cosmos;
using Daily_WinUI.WidgetsHost;
using Daily_WinUI.WidgetsHost.Services;

namespace Daily_WinUI;

public partial class App : Application
{
    public static new App Current => (App)Application.Current;
    public static Supabase.Client? SupabaseClient => null;
    public IServiceProvider? Services { get; private set; }
    public DispatcherQueue DispatcherQueue { get; private set; } = null!;
    public object? MainWindow => null;

    private readonly List<Window> _activeSecondaryWindows = new();
    public IReadOnlyList<Window> ActiveSecondaryWindows => _activeSecondaryWindows;

    private DateTime _startedAtUtc = DateTime.UtcNow;
    private DispatcherTimer? _refreshTimer;
    private long _exeWriteUtcTicks;

    public void RegisterSecondaryWindow(Window window)
    {
        _activeSecondaryWindows.Add(window);
        window.Closed += (s, e) =>
        {
            _activeSecondaryWindows.Remove(window);
        };
    }

    public void CloseAllSecondaryWindows()
    {
        var copy = _activeSecondaryWindows.ToList();
        foreach (var w in copy)
        {
            try { w.Close(); } catch { }
        }
        _activeSecondaryWindows.Clear();
    }

    public static void LogDiagnostic(string message)
    {
        try
        {
            var logPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "daily_widgetshost_debug.log");
            File.AppendAllText(logPath, $"[{DateTime.UtcNow:yyyy-MM-dd HH:mm:ss.fff}] [PID={Environment.ProcessId}] {message}\r\n");
        }
        catch { }
    }

    public App()
    {
        this.UnhandledException += (s, e) =>
        {
            LogDiagnostic($"UNHANDLED XAML EXCEPTION: {e.Exception}");
            e.Handled = true;
        };

        AppDomain.CurrentDomain.UnhandledException += (s, e) =>
        {
            LogDiagnostic($"UNHANDLED APPDOMAIN EXCEPTION: {e.ExceptionObject}");
        };

        TaskScheduler.UnobservedTaskException += (s, e) =>
        {
            LogDiagnostic($"UNOBSERVED TASK EXCEPTION: {e.Exception}");
            e.SetObserved();
        };

        // CRITICAL MSIX FIX: Do NOT call this.InitializeComponent() here.
        // When Daily.WidgetsHost runs packaged inside Daily.WinUI's MSIX identity,
        // ms-appx:///App.xaml resolves to Daily.WinUI's App.xbf (which references GlassWidgetContainer).
        // Building Resources in C# avoids any cross-exe App.xbf collision while keeping
        // XamlTypeInfo.g.cs generated from App.xaml.
        try
        {
            Resources.MergedDictionaries.Add(new XamlControlsResources());
            Resources["TablerIconsFont"] = new FontFamily("ms-appx:///Assets/Fonts/tabler-icons.ttf#tabler-icons");
            Resources["LoreenFont"] = new FontFamily("ms-appx:///Assets/Fonts/Loreen-Regular.ttf#Loreen");
            Resources["LcarsFont"] = new FontFamily("ms-appx:///Assets/Fonts/Antonio-Regular.ttf#Antonio");
        }
        catch (Exception ex)
        {
            LogDiagnostic($"Resource initialization warning: {ex.Message}");
        }
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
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

        LogDiagnostic("OnLaunched entered");
        DispatcherQueue = DispatcherQueue.GetForCurrentThread();

        var services = new ServiceCollection();
        ConfigureServices(services);
        Services = services.BuildServiceProvider();

        // Mark this process as the WidgetsHost so DesktopWidgetManager executes locally
        WidgetsHostIpc.IsRunningInHostProcess = true;

        LogDiagnostic($"Calling DesktopWidgetManager.Instance.Initialize() (DB={DailyStoragePaths.DatabasePath})...");
        DesktopWidgetManager.Instance.Initialize();
        LogDiagnostic("DesktopWidgetManager.Instance.Initialize() completed.");

        // Start bidirectional Named Pipe listener for IPC v2 commands from Daily.WinUI
        StartIpcListener();

        // Start parent-exit watcher when running in LinkedToMainApp mode
        StartParentExitWatcherIfLinked();

        // Periodic maintenance timer: refresh weather & widget data from local SQLite with 0 idle CPU
        _refreshTimer = new DispatcherTimer();
        UpdateRefreshTimerFromSettings();
        _refreshTimer.Tick += (s, e) =>
        {
            try
            {
                DesktopWidgetManager.Instance.RefreshAllWidgets();
            }
            catch { }
        };
        _refreshTimer.Start();
    }

    private void UpdateRefreshTimerFromSettings()
    {
        if (_refreshTimer == null) return;
        var mins = Math.Clamp(SettingsService.Load().DesktopWidgetsRefreshMinutes, 5, 120);
        var desired = TimeSpan.FromMinutes(mins);
        if (_refreshTimer.Interval != desired)
        {
            _refreshTimer.Interval = desired;
            LogDiagnostic($"Refresh timer interval updated to {mins} min.");
        }
    }

    private void StartParentExitWatcherIfLinked()
    {
        if (!string.Equals(HostRuntimeConfig.LifecycleMode, WidgetsHostLifecycleMode.LinkedToMainApp, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }
        int parentPid = HostRuntimeConfig.ParentPid;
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

            LogDiagnostic($"Parent PID {parentPid} exited while in LinkedToMainApp mode. Shutting down cleanly.");
            DispatcherQueue?.TryEnqueue(() =>
            {
                try { CloseAllSecondaryWindows(); } catch { }
                Environment.Exit(0);
            });
            await Task.Delay(1000);
            Environment.Exit(0);
        });
    }

    private void ConfigureServices(IServiceCollection services)
    {
        // Core Database (explicitly anchored to unified DailyStoragePaths.DataDir)
        var db = new DatabaseService(DailyStoragePaths.DataDir);
        services.AddSingleton<IDatabaseService>(db);

        // Lean local SQLite-first implementations for desktop widgets
        services.AddSingleton<IHabitsService, WidgetsHostHabitsService>();
        services.AddSingleton<IHealthHubService, WidgetsHostHealthService>();
        services.AddSingleton<IFinancesService, WidgetsHostFinancesService>();
        services.AddSingleton<ITagdosService, WidgetsHostTagdosService>();

        // Standalone clients
        services.AddSingleton<WeatherClient>();
        services.AddSingleton<LocationService>();
        services.AddSingleton(AstronomyService.Shared);
    }

    private string BuildStatusJson()
    {
        var settings = SettingsService.Load();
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
            LifecycleMode = WidgetsHostLifecycleMode.Normalize(HostRuntimeConfig.LifecycleMode),
            RefreshMinutes = Math.Clamp(settings.DesktopWidgetsRefreshMinutes, 5, 120),
            StartedAtUtc = _startedAtUtc,
            WidgetCount = DesktopWidgetManager.Instance.ActiveWidgets.Count
        };
        return JsonSerializer.Serialize(status);
    }

    private void StartIpcListener()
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
                        LogDiagnostic("[IPC] Received shutdown command.");
                        try { writer.WriteLine("ok"); } catch { }
                        DispatcherQueue?.TryEnqueue(() =>
                        {
                            // Do NOT call HideAll() here — HideAll() persists DesktopWidgetsEnabled=false!
                            try { CloseAllSecondaryWindows(); } catch { }
                            Environment.Exit(0);
                        });
                        continue;
                    }

                    try { writer.WriteLine("ok"); } catch { }
                    DispatcherQueue?.TryEnqueue(() => HandleIpcCommand(command));
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[WidgetsHost IPC] Error: {ex.Message}");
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

    private void HandleIpcCommand(string cmd)
    {
        LogDiagnostic($"[IPC] Handling command: '{cmd}'");
        SettingsService.Reload();

        if (cmd.Equals("reload_config", StringComparison.OrdinalIgnoreCase))
        {
            UpdateRefreshTimerFromSettings();
            DesktopWidgetManager.Instance.ApplySkinToAllWidgets();
            DesktopWidgetManager.Instance.RefreshAllWidgets();
        }
        else if (cmd.Equals("refresh", StringComparison.OrdinalIgnoreCase))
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
