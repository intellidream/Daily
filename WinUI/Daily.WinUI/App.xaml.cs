using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.UI.Xaml;
using Daily.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Daily_WinUI;

public partial class App : Application
{
    private Window? _window;
    private readonly bool _isWidgetsHostMode;
    private Microsoft.UI.Dispatching.DispatcherQueue? _hostDispatcherQueue;
    public MainWindow? MainWindow => _window as MainWindow;
    public Microsoft.UI.Dispatching.DispatcherQueue? DispatcherQueue => _window?.DispatcherQueue ?? _hostDispatcherQueue ?? Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
    public static Supabase.Client SupabaseClient { get; private set; } = null!;
    public IServiceProvider Services { get; private set; } = null!;
    public static new App Current => (App)Application.Current;
    private Supabase.Gotrue.Interfaces.IGotrueClient<Supabase.Gotrue.User, Supabase.Gotrue.Session>.AuthEventHandler? _centralAuthListener;
    private readonly object _widgetRefreshSync = new();
    private System.Threading.CancellationTokenSource? _widgetRefreshCts;
    private long _suppressWidgetRefreshUntilTicks;
    private bool _widgetRefreshBridgesSubscribed;

    internal void SetHostServices(IServiceProvider sp, Microsoft.UI.Dispatching.DispatcherQueue dq)
    {
        Services = sp;
        _hostDispatcherQueue = dq;
    }

    private readonly System.Collections.Generic.List<Window> _activeSecondaryWindows = new();
    public System.Collections.Generic.IReadOnlyList<Window> ActiveSecondaryWindows => _activeSecondaryWindows;

    public void RegisterSecondaryWindow(Window window)
    {
        _activeSecondaryWindows.Add(window);
        if (window is not DesktopWidgets.DesktopWidgetWindow)
        {
            Daily_WinUI.Services.SkinManager.ApplyToWindow(window, window is TaskbarCompanionWindow);
        }
        window.Closed += (s, e) =>
        {
            _activeSecondaryWindows.Remove(window);
        };
    }

    public void CloseAllSecondaryWindows()
    {
        var windowsToClose = _activeSecondaryWindows.ToList();
        foreach (var window in windowsToClose)
        {
            try
            {
                window.Close();
            }
            catch { }
        }
        _activeSecondaryWindows.Clear();
    }

    /// <summary>
    /// Custom entry point. Runs BEFORE the WinUI Application is created.
    ///  1. Registers the protocol for the current unpackaged exe.
    ///  2. Single-instance gate – a second process redirects and returns immediately.
    ///  3. Subscribes to Activated so the running instance receives the callback.
    /// </summary>
    [System.STAThreadAttribute]
    static void Main(string[] args)
    {
        WinRT.ComWrappersSupport.InitializeComWrappers();

        // Dedicated lean out-of-process Desktop Widgets Host mode (shares MSIX identity, PRI & DB)
        if (DesktopWidgets.WidgetsHostRunner.ShouldRunAsWidgetsHost(args))
        {
            DesktopWidgets.WidgetsHostRunner.Run(args);
            return;
        }

        LogDebug($"Main started. Args: {(args != null ? string.Join(" | ", args) : "null")}");

        // ── Single-Instance gate via named Mutex + named pipe for URI forwarding ──
        const string MutexName   = "DailyWinUI_SingleInstance_Mutex";
        const string PipeName    = "DailyWinUI_ProtocolPipe";

        bool createdNew;
        System.Threading.Mutex? mutex = null;
        try
        {
            mutex = new System.Threading.Mutex(true, MutexName, out createdNew);
        }
        catch (System.Threading.AbandonedMutexException)
        {
            createdNew = true;
        }

        if (!createdNew)
        {
            LogDebug("Another instance is running. Checking version/path and handling forwarding.");
            // Another instance is running. If we were launched by a protocol URL,
            // forward it via named pipe so the running instance can handle it.
            var activationArgs = Microsoft.Windows.AppLifecycle.AppInstance
                .GetCurrent().GetActivatedEventArgs();

            string? uriToForward = null;
            if (activationArgs.Kind == Microsoft.Windows.AppLifecycle.ExtendedActivationKind.Protocol)
            {
                var proto = activationArgs.Data as Windows.ApplicationModel.Activation.IProtocolActivatedEventArgs;
                uriToForward = proto?.Uri?.ToString();
            }

            string message = "show";
            if (args != null)
            {
                foreach (var arg in args)
                {
                    if (arg.Equals("--companion", StringComparison.OrdinalIgnoreCase) ||
                        arg.Equals("--quickdrop", StringComparison.OrdinalIgnoreCase) ||
                        arg.Equals("-c", StringComparison.OrdinalIgnoreCase))
                    {
                        message = "companion";
                        break;
                    }
                    else if (arg.Equals("--sidebar", StringComparison.OrdinalIgnoreCase))
                    {
                        message = "sidebar";
                        break;
                    }
                    else if (arg.StartsWith("--nav:", StringComparison.OrdinalIgnoreCase))
                    {
                        message = "nav:" + arg.Substring("--nav:".Length);
                        break;
                    }
                    else if (arg.StartsWith("----ms-protocol:", StringComparison.OrdinalIgnoreCase))
                    {
                        uriToForward = arg.Substring("----ms-protocol:".Length);
                        break;
                    }
                }
            }

            if (message == "show" && !string.IsNullOrEmpty(uriToForward))
            {
                message = uriToForward;
            }

            // If this is a direct app launch ("show") and the running tray instance is an older build
            // or from a different output directory (e.g. stale MSIX / x64 vs AnyCPU bin folder),
            // terminate the stale tray instance so this newly built binary takes over cleanly.
            bool replacedStaleInstance = false;
            if (message == "show" && string.IsNullOrEmpty(uriToForward))
            {
                try
                {
                    var currentExe = System.Environment.ProcessPath;
                    if (!string.IsNullOrEmpty(currentExe) && File.Exists(currentExe))
                    {
                        var currentWriteUtc = File.GetLastWriteTimeUtc(currentExe);
                        var procName = Path.GetFileNameWithoutExtension(currentExe);
                        var myPid = System.Environment.ProcessId;

                        foreach (var proc in System.Diagnostics.Process.GetProcessesByName(procName))
                        {
                            if (proc.Id == myPid) continue;
                            if (DesktopWidgets.WidgetsHostIpc.IsKnownWidgetsHostPid(proc.Id)) continue;

                            bool shouldReplace = false;
                            try
                            {
                                var runningExe = proc.MainModule?.FileName;
                                if (!string.IsNullOrEmpty(runningExe) && File.Exists(runningExe))
                                {
                                    var runningWriteUtc = File.GetLastWriteTimeUtc(runningExe);
                                    if (!string.Equals(currentExe, runningExe, StringComparison.OrdinalIgnoreCase) ||
                                        currentWriteUtc > runningWriteUtc.AddSeconds(2))
                                    {
                                        shouldReplace = true;
                                    }
                                }
                            }
                            catch
                            {
                                // Packaged vs unpackaged elevation/sandbox boundary — replace stale instance
                                shouldReplace = true;
                            }

                            if (shouldReplace)
                            {
                                LogDebug($"Replacing older/different running instance PID={proc.Id} with '{currentExe}'.");
                                try
                                {
                                    using var exitClient = new System.IO.Pipes.NamedPipeClientStream(".", PipeName, System.IO.Pipes.PipeDirection.Out);
                                    exitClient.Connect(500);
                                    using var exitWriter = new System.IO.StreamWriter(exitClient);
                                    exitWriter.WriteLine("exit");
                                    exitWriter.Flush();
                                }
                                catch { }

                                try
                                {
                                    if (!proc.WaitForExit(1000))
                                    {
                                        proc.Kill();
                                        proc.WaitForExit(1500);
                                    }
                                }
                                catch { }

                                replacedStaleInstance = true;
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    LogDebug($"Stale instance check warning: {ex.Message}");
                }
            }

            if (replacedStaleInstance)
            {
                try { mutex?.Dispose(); } catch { }
                try
                {
                    mutex = new System.Threading.Mutex(true, MutexName, out createdNew);
                }
                catch (System.Threading.AbandonedMutexException)
                {
                    createdNew = true;
                }
            }

            if (!createdNew)
            {
                try
                {
                    LogDebug($"Connecting to pipe '{PipeName}'...");
                    using var client = new System.IO.Pipes.NamedPipeClientStream(".", PipeName,
                        System.IO.Pipes.PipeDirection.Out);
                    client.Connect(2000); // 2 second timeout
                    LogDebug("Connected to pipe. Writing message...");
                    using var writer = new System.IO.StreamWriter(client);
                    writer.WriteLine(message);
                    writer.Flush();
                    LogDebug("Message written successfully.");
                }
                catch (Exception ex)
                {
                    LogDebug($"Pipe write failed: {ex.Message}");
                    // Bring the running window to front
                    var existing = System.Diagnostics.Process.GetProcessesByName(
                        System.IO.Path.GetFileNameWithoutExtension(System.Environment.ProcessPath ?? "Daily.WinUI"));
                    foreach (var p in existing)
                    {
                        if (DesktopWidgets.WidgetsHostIpc.IsKnownWidgetsHostPid(p.Id)) continue;
                        if (p.Id != System.Diagnostics.Process.GetCurrentProcess().Id && p.MainWindowHandle != IntPtr.Zero)
                        {
                            ShowWindow(p.MainWindowHandle, 9); // SW_RESTORE
                            SetForegroundWindow(p.MainWindowHandle);
                            break;
                        }
                    }
                }
                return;
            }
        }

        // We are the main instance — keep mutex alive
        GC.KeepAlive(mutex);
        LogDebug("This is the main instance.");

        // ── Register protocol handler pointing to this exe ──
        // ── Register protocol handler pointing to this exe ──
        RegisterProtocolDirectly("com.intellidream.daily.desktop", "DayOne");

        // ── Start listening for protocol URIs forwarded from second instances ──
        System.Threading.Tasks.Task.Run(() =>
        {
            LogDebug("Pipe server listener thread started.");
            while (true)
            {
                try
                {
                    using var server = new System.IO.Pipes.NamedPipeServerStream(PipeName,
                        System.IO.Pipes.PipeDirection.In,
                        System.IO.Pipes.NamedPipeServerStream.MaxAllowedServerInstances,
                        System.IO.Pipes.PipeTransmissionMode.Message,
                        System.IO.Pipes.PipeOptions.Asynchronous);
                    server.WaitForConnection();
                    LogDebug("Pipe server accepted connection.");
                    using var reader = new System.IO.StreamReader(server);
                    var line = reader.ReadLine();
                    LogDebug($"Pipe server read line: '{line}'");
                    if (!string.IsNullOrEmpty(line))
                    {
                        if (line.Equals("show", StringComparison.OrdinalIgnoreCase))
                        {
                            System.Diagnostics.Debug.WriteLine("[Pipe] Received show command");
                            var app = App.Current;
                            if (app?.MainWindow != null)
                            {
                                app.MainWindow.DispatcherQueue.TryEnqueue(() =>
                                {
                                    app.MainWindow.ShowAndActivate();
                                });
                            }
                        }
                        else if (line.Equals("nav:settings-data", StringComparison.OrdinalIgnoreCase) ||
                                 line.Equals("nav:settings", StringComparison.OrdinalIgnoreCase))
                        {
                            var targetTag = line.EndsWith("-data", StringComparison.OrdinalIgnoreCase) ? "Data" : null;
                            var app = App.Current;
                            if (app?.MainWindow != null)
                            {
                                app.MainWindow.DispatcherQueue.TryEnqueue(() =>
                                {
                                    app.MainWindow.ShowAndActivate();
                                    var sw = new SettingsWindow(targetTag);
                                    sw.Activate();
                                });
                            }
                        }
                        else if (line.StartsWith("nav:", StringComparison.OrdinalIgnoreCase) && int.TryParse(line.Substring(4), out int tabIndex))
                        {
                            System.Diagnostics.Debug.WriteLine($"[Pipe] Received nav:{tabIndex} command");
                            var app = App.Current;
                            if (app?.MainWindow != null)
                            {
                                app.MainWindow.DispatcherQueue.TryEnqueue(() =>
                                {
                                    app.MainWindow.ShowAndActivate();
                                    app.MainWindow.NavigateToTab(tabIndex);
                                });
                            }
                        }
                        else if (line.Equals("sidebar", StringComparison.OrdinalIgnoreCase))
                        {
                            System.Diagnostics.Debug.WriteLine("[Pipe] Received sidebar command");
                            var app = App.Current;
                            if (app?.MainWindow != null)
                            {
                                app.MainWindow.DispatcherQueue.TryEnqueue(() =>
                                {
                                    app.MainWindow.ShowAndActivate();
                                    app.MainWindow.ToggleSidebar();
                                });
                            }
                        }
                        else if (line.Equals("refresh", StringComparison.OrdinalIgnoreCase))
                        {
                            System.Diagnostics.Debug.WriteLine("[Pipe] Received refresh command");
                            var app = App.Current;
                            if (app?.MainWindow != null)
                            {
                                app.MainWindow.DispatcherQueue.TryEnqueue(async () =>
                                {
                                    await app.MainWindow.TriggerCurrentViewRefreshAsync();
                                });
                            }
                        }
                        else if (line.Equals("habits:external-changed", StringComparison.OrdinalIgnoreCase))
                        {
                            System.Diagnostics.Debug.WriteLine("[Pipe] Received habits:external-changed command");
                            var app = App.Current;
                            app?.DispatcherQueue?.TryEnqueue(async () =>
                            {
                                app.SuppressWidgetRefreshTemporarily();
                                try
                                {
                                    var signedInId = SupabaseClient?.Auth?.CurrentUser?.Id;
                                    if (!string.IsNullOrWhiteSpace(signedInId) &&
                                        app.Services?.GetService<Daily.Services.IHabitsRepository>() is { } habitsRepo)
                                    {
                                        await habitsRepo.MigrateGuestDataAsync(signedInId);
                                    }
                                }
                                catch { }

                                if (app.Services?.GetService<Daily.Services.IHabitsService>() is Daily.Services.HabitsService concreteHabits)
                                {
                                    concreteHabits.NotifyExternalUpdate();
                                }
                                var syncService = app.Services?.GetService<Daily.Services.ISyncService>();
                                if (syncService != null)
                                {
                                    _ = syncService.PushAsync(Daily.Services.SyncScope.Habits);
                                }
                            });
                        }
                        else if (line.Equals("tagdos:external-changed", StringComparison.OrdinalIgnoreCase))
                        {
                            System.Diagnostics.Debug.WriteLine("[Pipe] Received tagdos:external-changed command");
                            var app = App.Current;
                            app?.DispatcherQueue?.TryEnqueue(() =>
                            {
                                app.SuppressWidgetRefreshTemporarily();
                                var tagdosSvc = app.Services?.GetService<Daily.Services.ITagdosService>();
                                if (tagdosSvc != null)
                                {
                                    _ = tagdosSvc.ReloadFromLocalAsync();
                                }
                            });
                        }
                        else if (line.Equals("companion", StringComparison.OrdinalIgnoreCase) ||
                                 line.Equals("quickdrop", StringComparison.OrdinalIgnoreCase) ||
                                 line.Equals("flyout", StringComparison.OrdinalIgnoreCase))
                        {
                            System.Diagnostics.Debug.WriteLine("[Pipe] Received companion/quickdrop command");
                            var app = App.Current;
                            if (app?.MainWindow != null)
                            {
                                app.MainWindow.DispatcherQueue.TryEnqueue(() =>
                                {
                                    app.MainWindow.ToggleTaskbarCompanion();
                                });
                            }
                        }
                        else if (line.Equals("hide", StringComparison.OrdinalIgnoreCase) ||
                                 line.Equals("minimize", StringComparison.OrdinalIgnoreCase))
                        {
                            System.Diagnostics.Debug.WriteLine("[Pipe] Received hide/minimize command");
                            var app = App.Current;
                            if (app?.MainWindow != null)
                            {
                                app.MainWindow.DispatcherQueue.TryEnqueue(() =>
                                {
                                    app.MainWindow.AppWindow.Hide();
                                });
                            }
                        }
                        else if (line.Equals("settings", StringComparison.OrdinalIgnoreCase))
                        {
                            System.Diagnostics.Debug.WriteLine("[Pipe] Received settings command");
                            var app = App.Current;
                            if (app?.MainWindow != null)
                            {
                                app.MainWindow.DispatcherQueue.TryEnqueue(() =>
                                {
                                    app.MainWindow.ShowAndActivate();
                                    app.MainWindow.OpenSettings();
                                });
                            }
                        }
                        else if (line.Equals("widgets:toggle", StringComparison.OrdinalIgnoreCase))
                        {
                            System.Diagnostics.Debug.WriteLine("[Pipe] Received widgets:toggle command");
                            var app = App.Current;
                            app?.MainWindow?.DispatcherQueue.TryEnqueue(() =>
                            {
                                DesktopWidgets.DesktopWidgetManager.Instance.ToggleVisibility();
                            });
                        }
                        else if (line.Equals("widgets:lock", StringComparison.OrdinalIgnoreCase))
                        {
                            System.Diagnostics.Debug.WriteLine("[Pipe] Received widgets:lock command");
                            var app = App.Current;
                            app?.MainWindow?.DispatcherQueue.TryEnqueue(() =>
                            {
                                var settings = Daily_WinUI.Services.SettingsService.Load();
                                settings.DesktopWidgetsLocked = !settings.DesktopWidgetsLocked;
                                DesktopWidgets.DesktopWidgetManager.Instance.SetAllLocked(settings.DesktopWidgetsLocked);
                            });
                        }
                        else if (line.Equals("widgets:refresh", StringComparison.OrdinalIgnoreCase))
                        {
                            System.Diagnostics.Debug.WriteLine("[Pipe] Received widgets:refresh command");
                            var app = App.Current;
                            app?.MainWindow?.DispatcherQueue.TryEnqueue(() =>
                            {
                                DesktopWidgets.DesktopWidgetManager.Instance.RefreshAllWidgets();
                            });
                        }
                        else if (line.Equals("widgets:reset", StringComparison.OrdinalIgnoreCase))
                        {
                            System.Diagnostics.Debug.WriteLine("[Pipe] Received widgets:reset command");
                            var app = App.Current;
                            app?.MainWindow?.DispatcherQueue.TryEnqueue(() =>
                            {
                                DesktopWidgets.DesktopWidgetManager.Instance.ResetToDefaults();
                            });
                        }
                        else if (line.Equals("exit", StringComparison.OrdinalIgnoreCase))
                        {
                            System.Diagnostics.Debug.WriteLine("[Pipe] Received exit command");
                            var app = App.Current;
                            app?.MainWindow?.DispatcherQueue.TryEnqueue(() =>
                            {
                                app.MainWindow.ExitApp();
                            });
                        }
                        else if (Uri.TryCreate(line, UriKind.Absolute, out var uri))
                        {
                            LogDebug($"Pipe server parsed URI: {uri}. Handling...");
                            HandleProtocolUri(uri);
                        }
                        else
                        {
                            LogDebug($"Pipe server failed to parse URI: {line}");
                        }
                    }
                }
                catch (Exception ex)
                {
                    LogDebug($"Pipe server error: {ex.Message}");
                    System.Threading.Thread.Sleep(500);
                }
            }
        });

        // ── Start the app normally ──
        Microsoft.UI.Xaml.Application.Start((p) =>
        {
            var context = new Microsoft.UI.Dispatching.DispatcherQueueSynchronizationContext(
                Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread());
            System.Threading.SynchronizationContext.SetSynchronizationContext(context);
            new App();
        });
    }

    public static void LogDiagnostic(string message)
    {
        try
        {
            var logPath = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "daily_debug.log");
            System.IO.File.AppendAllText(logPath, $"[{DateTime.UtcNow:yyyy-MM-dd HH:mm:ss.fff}] {message}\r\n");
        }
        catch { }
    }

    public App() : this(false) { }

    public App(bool isWidgetsHostMode)
    {
        _isWidgetsHostMode = isWidgetsHostMode;
        this.UnhandledException += (s, e) =>
        {
            if (_isWidgetsHostMode)
            {
                try
                {
                    var p = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "daily_widgetshost_debug.log");
                    File.AppendAllText(p, $"[{DateTime.UtcNow:yyyy-MM-dd HH:mm:ss.fff}] [PID={Environment.ProcessId}] UNHANDLED XAML EXCEPTION: {e.Exception}\r\n");
                }
                catch { }
            }
            LogDiagnostic($"UNHANDLED XAML EXCEPTION: {e.Exception}");
            Console.WriteLine("UNHANDLED XAML EXCEPTION: " + e.Exception);
            e.Handled = true;
        };

        AppDomain.CurrentDomain.UnhandledException += (s, e) =>
        {
            if (_isWidgetsHostMode)
            {
                try
                {
                    var p = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "daily_widgetshost_debug.log");
                    File.AppendAllText(p, $"[{DateTime.UtcNow:yyyy-MM-dd HH:mm:ss.fff}] [PID={Environment.ProcessId}] UNHANDLED APPDOMAIN EXCEPTION: {e.ExceptionObject}\r\n");
                }
                catch { }
            }
            LogDiagnostic($"UNHANDLED APPDOMAIN EXCEPTION: {e.ExceptionObject}");
            Console.WriteLine("UNHANDLED APPDOMAIN EXCEPTION: " + e.ExceptionObject);
        };

        TaskScheduler.UnobservedTaskException += (s, e) =>
        {
            LogDiagnostic($"UNOBSERVED TASK EXCEPTION: {e.Exception}");
            Console.WriteLine("UNOBSERVED TASK EXCEPTION: " + e.Exception);
            e.SetObserved();
        };

        if (!_isWidgetsHostMode)
        {
            Syncfusion.Licensing.SyncfusionLicenseProvider.RegisterLicense(Secrets.SyncfusionLicenseKey);

            try
            {
                var access = Windows.ApplicationModel.LimitedAccessFeatures.TryUnlockFeature(
                    "com.microsoft.windows.ai.languagemodel",
                    "bm83TtgNO2HbnbBAf79aIQ==",
                    "1z32rh13vfry6 has registered their use of com.microsoft.windows.ai.languagemodel with Microsoft and agrees to the terms of use.");
                Console.WriteLine($"[App] Phi Silica LAF unlock status: {access.Status}");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[App] Phi Silica LAF unlock exception: {ex.Message}");
            }
        }

        this.InitializeComponent();
    }

    protected override void OnLaunched(Microsoft.UI.Xaml.LaunchActivatedEventArgs args)
    {
        if (_isWidgetsHostMode)
        {
            DesktopWidgets.WidgetsHostRunner.OnHostAppLaunched(this);
            return;
        }

        LogDiagnostic("OnLaunched entered");
        var services = new Microsoft.Extensions.DependencyInjection.ServiceCollection();
        ConfigureServices(services);
        Services = services.BuildServiceProvider();

        Daily_WinUI.Services.LoreenCustomScriptStore.Shared.Initialize();

        // Start initialization in background task so UI thread is completely unblocked
        InitializationTask = Task.Run(async () =>
        {
            await InitializeAsync();
            await Daily_WinUI.Services.LoreenCustomScriptStore.Shared.SyncIfNeededAsync();
        });

        // Listen for Windows network connectivity and power/display wake changes
        Windows.Networking.Connectivity.NetworkInformation.NetworkStatusChanged += OnNetworkStatusChanged;
        try
        {
            Microsoft.Windows.System.Power.PowerManager.SystemSuspendStatusChanged += OnPowerOrDisplayStatusChanged;
            Microsoft.Windows.System.Power.PowerManager.DisplayStatusChanged += OnPowerOrDisplayStatusChanged;
        }
        catch (Exception ex)
        {
            LogDiagnostic($"PowerManager subscription warning: {ex.Message}");
        }

        bool startInTray = false;
        var cmdArgs = System.Environment.GetCommandLineArgs();
        foreach (var arg in cmdArgs)
        {
            if (arg.Equals("--tray", StringComparison.OrdinalIgnoreCase) ||
                arg.Equals("--minimized", StringComparison.OrdinalIgnoreCase) ||
                arg.Equals("--background", StringComparison.OrdinalIgnoreCase))
            {
                startInTray = true;
                break;
            }
        }

        _window = new MainWindow();
        if (!startInTray)
        {
            _window.Activate();
            LogDiagnostic("MainWindow created and activated");

            foreach (var arg in cmdArgs)
            {
                if (arg.Equals("--nav:settings-data", StringComparison.OrdinalIgnoreCase) ||
                    arg.Equals("--nav:settings", StringComparison.OrdinalIgnoreCase))
                {
                    var targetTag = arg.EndsWith("-data", StringComparison.OrdinalIgnoreCase) ? "Data" : null;
                    _window.DispatcherQueue.TryEnqueue(() =>
                    {
                        var sw = new SettingsWindow(targetTag);
                        sw.Activate();
                    });
                    break;
                }
            }
        }
        else
        {
            LogDiagnostic("MainWindow created in tray mode (hidden)");
        }

        // Initialize Windows 11 Desktop Widgets on Desktop Wallpaper layer
        try
        {
            DesktopWidgets.DesktopWidgetManager.Instance.Initialize();
            _ = DesktopWidgets.WidgetsHostAutoStartManager.ReconcileOnStartupAsync();
            LogDiagnostic("DesktopWidgetManager initialized successfully");
        }
        catch (Exception ex)
        {
            LogDiagnostic($"DesktopWidgetManager initialization warning: {ex.Message}");
        }

        // Handle initial launch activation (covers cold-start via protocol click)
        var appActivatedArgs = Microsoft.Windows.AppLifecycle.AppInstance.GetCurrent().GetActivatedEventArgs();
        HandleActivation(appActivatedArgs);
    }

    private readonly TaskCompletionSource<bool> _sessionRestoredTcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public Task SessionRestoredTask => _sessionRestoredTcs.Task;

    private readonly TaskCompletionSource<bool> _preferencesHydratedTcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public Task PreferencesHydratedTask => _preferencesHydratedTcs.Task;

    public Task InitializationTask { get; private set; } = Task.CompletedTask;

    private void ConfigureServices(Microsoft.Extensions.DependencyInjection.IServiceCollection services)
    {
        var options = new Supabase.SupabaseOptions
        {
            // Disabled intentionally: SupabaseSessionGuardian manages deterministic JWT refresh
            // using real 'exp' claims without Gotrue's buggy Timer/SetSession DestroySession behavior,
            // and connects Realtime single-flight after session hydration using publishable-key handshake headers.
            AutoRefreshToken = false,
            AutoConnectRealtime = false,
            SessionHandler = new Daily_WinUI.Services.WinUISessionPersistence()
        };
        SupabaseClient = new Supabase.Client(Secrets.SupabaseUrl, Secrets.SupabaseKey, options);
        SupabaseClient.Realtime.GetHeaders = () => new System.Collections.Generic.Dictionary<string, string>
        {
            { "apikey", Secrets.SupabaseKey }
        };

        // Keep central listener alive to propagate token refreshes and prevent garbage collection
        _centralAuthListener = (sender, state) =>
        {
            if (state == Supabase.Gotrue.Constants.AuthState.SignedIn || 
                state == Supabase.Gotrue.Constants.AuthState.TokenRefreshed)
            {
                var session = SupabaseClient.Auth.CurrentSession;
                if (session != null && !string.IsNullOrEmpty(session.AccessToken))
                {
                    System.Diagnostics.Debug.WriteLine("[App] Central Auth: Propagating access token to Realtime client.");
                    new Daily_WinUI.Services.WinUISessionPersistence().SaveSession(session);
                    SupabaseClient.Realtime.SetAuth(session.AccessToken);
                }
            }
            else if (state == Supabase.Gotrue.Constants.AuthState.SignedOut)
            {
                if (Daily_WinUI.Services.WinUISessionPersistence.AllowDestroySession)
                {
                    System.Diagnostics.Debug.WriteLine("[App] Central Auth: Clearing access token from Realtime client.");
                    SupabaseClient.Realtime.SetAuth(null);
                }
            }
        };
        SupabaseClient.Auth.AddStateChangedListener(_centralAuthListener);

        services.AddSingleton(SupabaseClient);
        services.AddSingleton<Daily.Services.Auth.ISupabaseSessionGuardian, Daily.Services.Auth.SupabaseSessionGuardian>();
        services.AddSingleton(Daily_WinUI.Services.SupabaseAdminService.Shared);

        // Core Services
        services.AddSingleton<Daily.Services.IDatabaseService>(_ => new Daily.Services.DatabaseService(DesktopWidgets.DailyStoragePaths.DataDir));
        services.AddSingleton<Daily.Services.ISyncService, Daily.Services.SyncService>();
        services.AddSingleton<Daily.Services.IRssFeedService, Daily.Services.RssFeedService>();
        services.AddSingleton<Daily.Services.IRssArticleService, Daily.Services.RssArticleService>();
        services.AddSingleton<Daily.Services.ISeederService, Daily.Services.SeederService>();
        services.AddSingleton<Daily.Services.ISettingsService, Daily.Services.SettingsService>();
        services.AddSingleton<Daily_WinUI.Services.WinUIAuthService>();
        services.AddSingleton<Daily_WinUI.Services.WinUIWidgetService>();
        services.AddSingleton<Daily_WinUI.Services.SmartBriefingService>();
        services.AddSingleton<Daily_WinUI.Services.SmartBriefingCacheManager>();
        services.AddSingleton<Daily_WinUI.Services.IBehaviorService, Daily_WinUI.Services.BehaviorService>();
        services.AddSingleton<Daily.Services.IHabitsRepository, Daily.Services.HabitsRepository>();
        services.AddSingleton<Daily.Services.IHabitsService, Daily.Services.HabitsService>();
        services.AddSingleton<Daily.Services.IRefreshService, Daily.Services.RefreshService>();
        
        // TagDoS Service
        services.AddSingleton<Daily.Services.ITagdosService, Daily.Services.TagdosService>();
        services.AddSingleton<Daily.Services.IPoesisService, Daily.Services.PoesisService>();

        // Prism Assisted Web Studio Service
        services.AddSingleton<Daily_WinUI.Services.IPrismService, Daily_WinUI.Services.PrismService>();
        // Positron Agentic Coding Studio Service
        services.AddSingleton<Daily_WinUI.Services.IPositronService, Daily_WinUI.Services.PositronService>();
        services.AddSingleton<Daily_WinUI.Services.OrbitConstellationService>();
        services.AddSingleton<Daily_WinUI.Services.IOrbitConstellationService>(sp => sp.GetRequiredService<Daily_WinUI.Services.OrbitConstellationService>());
        services.AddSingleton<Daily_WinUI.Services.NewsPerspectiveService>();
        
        // Calendar Service
        services.AddHttpClient<Daily_WinUI.Services.ICalendarService, Daily_WinUI.Services.CalendarService>();
        
        // Finances Services
        services.AddHttpClient<Daily.Services.Finances.YahooFinanceService>();
        services.AddHttpClient<Daily.Services.Finances.FinnhubService>();
        services.AddHttpClient<Daily.Services.Finances.MacroService>();
        services.AddSingleton<Daily.Services.Finances.IFinancesService, Daily.Services.Finances.FinancesService>();
        services.AddTransient<Daily.Services.Finances.IMacroService>(sp => sp.GetRequiredService<Daily.Services.Finances.MacroService>());
        services.AddSingleton<Daily.Services.Finances.IHeatmapService, Daily.Services.Finances.HeatmapService>();
        
        // Dummy services to satisfy SyncService dependencies
        services.AddSingleton<Daily.Services.Health.INativeHealthStore, Daily.Services.Health.MockNativeHealthStore>();
        // Health Hub Service (Canonical Health & Vitals Data Layer)
        services.AddSingleton<Daily_WinUI.Services.IHealthHubService>(sp =>
            new Daily_WinUI.Services.HealthHubService(
                sp.GetRequiredService<Supabase.Client>(),
                sp.GetRequiredService<Daily.Services.IDatabaseService>(),
                sp.GetService<Microsoft.Extensions.Logging.ILogger<Daily_WinUI.Services.HealthHubService>>(),
                sp.GetService<Daily.Services.Auth.ISupabaseSessionGuardian>()
            )
        );
        services.AddSingleton<Daily.Services.Health.IHealthService>(sp => (Daily.Services.Health.IHealthService)sp.GetRequiredService<Daily_WinUI.Services.IHealthHubService>());
        services.AddSingleton<Daily_WinUI.Services.HealthHubService>(sp => (Daily_WinUI.Services.HealthHubService)sp.GetRequiredService<Daily_WinUI.Services.IHealthHubService>());

        // Local AI Services
        services.AddSingleton<Daily_WinUI.Services.AIManager>();
        services.AddSingleton<Daily_WinUI.Services.OnnxGenAiSmartService>();
        services.AddSingleton<Daily_WinUI.Services.ISmartIntelligenceService, Daily_WinUI.Services.SmartIntelligenceCoordinator>();
        services.AddHttpClient<Daily_WinUI.Services.ModelDownloadManager>();
        services.AddSingleton<Daily_WinUI.Services.ModelDownloadManager>(sp =>
        {
            var factory = sp.GetRequiredService<System.Net.Http.IHttpClientFactory>();
            var client = factory.CreateClient(typeof(Daily_WinUI.Services.ModelDownloadManager).FullName ?? nameof(Daily_WinUI.Services.ModelDownloadManager));
            return new Daily_WinUI.Services.ModelDownloadManager(client);
        });
    }

    private async Task InitializeAsync()
    {
        LogDiagnostic("InitializeAsync started");
        try
        {
            var initSupabaseTask = SupabaseClient.InitializeAsync();
            await Task.WhenAny(initSupabaseTask, Task.Delay(3500));
            LogDiagnostic("InitializeAsync: Supabase init finished or timed out");
        }
        catch (Exception ex)
        {
            LogDiagnostic($"InitializeAsync: Supabase initialization warning: {ex.Message}");
            System.Diagnostics.Debug.WriteLine($"[App] Supabase initialization warning: {ex.Message}");
        }

        // Deterministic Session Hydration & Proactive Refresh Guardian
        var sessionGuardian = Services.GetRequiredService<Daily.Services.Auth.ISupabaseSessionGuardian>();
        sessionGuardian.OnSystemWakeDetected += () => TriggerWakeCatchUpSync("WallClockWake");
        try
        {
            var hydrated = await sessionGuardian.HydrateOrRefreshOnStartupAsync();
            LogDiagnostic($"InitializeAsync: SessionGuardian hydrated={hydrated}, User={SupabaseClient.Auth.CurrentSession?.User?.Email}");
            if (hydrated)
            {
                _ = Task.Run(() => sessionGuardian.EnsureRealtimeConnectedAsync());
            }
        }
        catch (Exception ex)
        {
            LogDiagnostic($"InitializeAsync: SessionGuardian hydration warning: {ex.Message}");
        }
        sessionGuardian.StartBackgroundGuardian();

        _sessionRestoredTcs.TrySetResult(true);

        try
        {
            // Initialize Database & Start Background Sync
            var db = Services.GetRequiredService<Daily.Services.IDatabaseService>();
            await db.InitializeAsync();
            LogDiagnostic("InitializeAsync: Database initialized");

            var settingsService = Services.GetRequiredService<Daily.Services.ISettingsService>();
            await settingsService.InitializeAsync();
            LogDiagnostic("InitializeAsync: SettingsService initialized");

            // Signal user preferences hydration barrier
            _preferencesHydratedTcs.TrySetResult(true);

            var userId = SupabaseClient.Auth.CurrentSession?.User?.Id ?? "local_user";
            var seeder = Services.GetRequiredService<Daily.Services.ISeederService>();
            await seeder.SeedRssFeedsAsync(userId);
            LogDiagnostic("InitializeAsync: Feeds seeded");

            var rssService = Services.GetRequiredService<Daily.Services.IRssFeedService>();
            await rssService.InitializeCustomFeedsAsync();
            LogDiagnostic("InitializeAsync: Custom feeds initialized");

            var articleService = Services.GetRequiredService<Daily.Services.IRssArticleService>();
            await articleService.InitializeAsync();
            LogDiagnostic("InitializeAsync: Articles service initialized");

            var habitsService = Services.GetRequiredService<Daily.Services.IHabitsService>();
            await habitsService.InitializeAsync();
            LogDiagnostic("InitializeAsync: Habits service initialized");

            var healthService = Services.GetRequiredService<Daily.Services.Health.IHealthService>();
            await healthService.InitializeAsync();
            LogDiagnostic("InitializeAsync: Health service initialized");
        }
        catch (Exception ex)
        {
            _preferencesHydratedTcs.TrySetResult(false);
            LogDiagnostic($"InitializeAsync: Core services init error: {ex}");
        }

        LogDiagnostic("InitializeAsync: COMPLETED");

        SubscribeWidgetRefreshBridges();

        // Refresh desktop widgets now that SQLite DB, Habits, Health, and Supabase session are initialized
        MainWindow?.DispatcherQueue.TryEnqueue(() =>
        {
            DesktopWidgets.DesktopWidgetManager.Instance.RefreshAllWidgets();
        });

        if (SupabaseClient.Auth.CurrentSession != null)
        {
            var syncService = Services.GetRequiredService<Daily.Services.ISyncService>();
            syncService.StartBackgroundSync();

            // Asynchronously sync TagDoS and calendars on startup
            _ = Task.Run(async () =>
            {
                try
                {
                    var tagdosService = Services.GetService<Daily.Services.ITagdosService>();
                    if (tagdosService != null)
                    {
                        await tagdosService.SyncWithRemoteAsync();
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[App] Initial TagDoS sync failed: {ex.Message}");
                }

                try
                {
                    var prismService = Services.GetService<Daily_WinUI.Services.IPrismService>();
                    if (prismService != null)
                    {
                        await prismService.SyncWithRemoteAsync();
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[App] Initial Prism sync failed: {ex.Message}");
                }

                try
                {
                    var constellationService = Services.GetService<Daily_WinUI.Services.IOrbitConstellationService>();
                    if (constellationService != null)
                    {
                        await constellationService.StartAsync();
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[App] Initial Constellation start failed: {ex.Message}");
                }

                try
                {
                    var calendarService = Services.GetRequiredService<Daily_WinUI.Services.ICalendarService>();
                    await calendarService.SyncAllCalendarsAsync();
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[App] Initial calendar sync failed: {ex.Message}");
                }
            });
        }
    }

    internal void SuppressWidgetRefreshTemporarily(int milliseconds = 700)
    {
        var untilTicks = DateTime.UtcNow.AddMilliseconds(milliseconds).Ticks;
        System.Threading.Interlocked.Exchange(ref _suppressWidgetRefreshUntilTicks, untilTicks);
    }

    private void SubscribeWidgetRefreshBridges()
    {
        if (_widgetRefreshBridgesSubscribed || Services == null || DesktopWidgets.WidgetsHostIpc.IsRunningInHostProcess)
            return;

        _widgetRefreshBridgesSubscribed = true;

        if (Services.GetService<Daily.Services.IHabitsService>() is { } habitsService)
        {
            habitsService.OnHabitsUpdated += ScheduleDesktopWidgetsRefresh;
        }
        if (Services.GetService<Daily.Services.Finances.IFinancesService>() is { } financesService)
        {
            financesService.OnSmartLedgerUpdated += ScheduleDesktopWidgetsRefresh;
        }
        if (Services.GetService<Daily_WinUI.Services.IHealthHubService>() is { } healthHubService)
        {
            healthHubService.OnDailySummaryChanged += _ => ScheduleDesktopWidgetsRefresh();
        }
        if (Services.GetService<Daily.Services.ITagdosService>() is { } tagdosService)
        {
            tagdosService.DataChanged += (_, _) => ScheduleDesktopWidgetsRefresh();
        }
        Daily_WinUI.Services.TagdosNotificationScheduler.Instance.Start(Services);
        if (Services.GetService<Daily.Services.ISyncService>() is { } syncService)
        {
            syncService.OnHabitsPulled += ScheduleDesktopWidgetsRefresh;
            syncService.OnFinancesPulled += ScheduleDesktopWidgetsRefresh;
            syncService.OnTagdosPulled += ScheduleDesktopWidgetsRefresh;
            syncService.OnPreferencesPulled += ScheduleDesktopWidgetsRefresh;
        }
    }

    private void ScheduleDesktopWidgetsRefresh()
    {
        if (DesktopWidgets.WidgetsHostIpc.IsRunningInHostProcess)
            return;

        var suppressUntilTicks = System.Threading.Interlocked.Read(ref _suppressWidgetRefreshUntilTicks);
        if (DateTime.UtcNow.Ticks < suppressUntilTicks)
            return;

        System.Threading.CancellationToken token;
        lock (_widgetRefreshSync)
        {
            _widgetRefreshCts?.Cancel();
            _widgetRefreshCts?.Dispose();
            _widgetRefreshCts = new System.Threading.CancellationTokenSource();
            token = _widgetRefreshCts.Token;
        }

        _ = System.Threading.Tasks.Task.Run(async () =>
        {
            try
            {
                await System.Threading.Tasks.Task.Delay(120, token);
                if (token.IsCancellationRequested) return;
                DesktopWidgets.DesktopWidgetManager.Instance.RefreshAllWidgets();
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[App] Scheduled widget refresh failed: {ex.Message}");
            }
        });
    }

    /// <summary>
    /// Called from the named pipe listener with the forwarded URI from the OAuth callback.
    /// </summary>
    internal static void HandleProtocolUri(Uri uri)
    {
        LogDebug($"HandleProtocolUri entered with URI: {uri}");

        var code = "";
        string queryToParse = "";

        if (!string.IsNullOrEmpty(uri.Query)) queryToParse = uri.Query.TrimStart('?');
        else if (!string.IsNullOrEmpty(uri.Fragment)) queryToParse = uri.Fragment.TrimStart('#');

        LogDebug($"Parsing query/fragment: '{queryToParse}'");

        // Check for TagDoS deep-link (daily://tagdos?streamId=...&clusterIndex=...&pillId=...&edit=1)
        if (uri.Host.Equals("tagdos", StringComparison.OrdinalIgnoreCase) || uri.AbsolutePath.Contains("tagdos", StringComparison.OrdinalIgnoreCase))
        {
            if (App.Current?.MainWindow is MainWindow tagdosMw)
            {
                tagdosMw.DispatcherQueue.TryEnqueue(() =>
                {
                    App.Current?.Services?.GetService<Daily.Services.ITagdosService>()?.HandleDeepLink(uri);
                    tagdosMw.ShowAndActivate();
                    tagdosMw.NavigateToTab(3);
                });
                return;
            }
        }

        // Check for deep-link tab navigation (e.g. com.intellidream.daily.desktop://navigate?tab=5 or daily://prism)
        if (uri.Host.Equals("prism", StringComparison.OrdinalIgnoreCase) || uri.AbsolutePath.Contains("prism", StringComparison.OrdinalIgnoreCase))
        {
            string? targetUrl = null;
            foreach (var part in queryToParse.Split('&'))
            {
                var kv = part.Split('=');
                if (kv.Length == 2 && kv[0].Equals("url", StringComparison.OrdinalIgnoreCase))
                {
                    targetUrl = System.Net.WebUtility.UrlDecode(kv[1]);
                    break;
                }
            }

            if (App.Current?.MainWindow is MainWindow prismMw)
            {
                prismMw.DispatcherQueue.TryEnqueue(() =>
                {
                    if (!string.IsNullOrWhiteSpace(targetUrl))
                    {
                        App.Current?.Services?.GetService<Daily_WinUI.Services.IPrismService>()?.RequestOpenUrlInPrism(targetUrl);
                    }
                    prismMw.ShowAndActivate();
                    prismMw.NavigateToTab(10);
                });
                return;
            }
        }

        if (uri.Host.Equals("positron", StringComparison.OrdinalIgnoreCase) || uri.AbsolutePath.Contains("positron", StringComparison.OrdinalIgnoreCase))
        {
            if (App.Current?.MainWindow is MainWindow posMw)
            {
                posMw.DispatcherQueue.TryEnqueue(() =>
                {
                    var posSvc = App.Current?.Services?.GetService<Daily_WinUI.Services.IPositronService>();
                    foreach (var part in queryToParse.Split('&'))
                    {
                        var kv = part.Split('=', 2);
                        if (kv.Length == 2 && kv[0].Equals("prompt", StringComparison.OrdinalIgnoreCase))
                        {
                            posSvc?.StageDraft(System.Net.WebUtility.UrlDecode(kv[1]));
                        }
                    }
                    if (uri.AbsolutePath.Contains("pair", StringComparison.OrdinalIgnoreCase))
                    {
                        posSvc?.ApplyPairingUri(uri);
                    }
                    posMw.ShowAndActivate();
                    posMw.NavigateToTab(11);
                });
                return;
            }
        }

        if (uri.Host.Equals("navigate", StringComparison.OrdinalIgnoreCase) || uri.AbsolutePath.Contains("navigate"))
        {
            var tabVal = "";
            foreach (var part in queryToParse.Split('&'))
            {
                var kv = part.Split('=');
                if (kv.Length == 2 && kv[0].Equals("tab", StringComparison.OrdinalIgnoreCase))
                {
                    tabVal = kv[1];
                    break;
                }
            }
            if (int.TryParse(tabVal, out int tabIndex))
            {
                if (App.Current?.MainWindow is MainWindow mw)
                {
                    mw.DispatcherQueue.TryEnqueue(() =>
                    {
                        mw.ShowAndActivate();
                        mw.NavigateToTab(tabIndex);
                    });
                    return;
                }
            }
        }

        if (!string.IsNullOrEmpty(queryToParse))
        {
            foreach (var part in queryToParse.Split('&'))
            {
                var kv = part.Split('=');
                if (kv.Length == 2 && kv[0] == "code")
                {
                    code = System.Net.WebUtility.UrlDecode(kv[1]);
                    LogDebug($"Found code: '{code}'");
                    break;
                }
            }
        }

        if (!string.IsNullOrEmpty(code))
        {
            var tcs = Daily_WinUI.Services.WinUIAuthService.OAuthCallbackTcs;
            LogDebug($"TCS state: null={tcs == null}, TaskCompleted={(tcs != null ? tcs.Task.IsCompleted.ToString() : "N/A")}");
            if (tcs != null && !tcs.Task.IsCompleted)
            {
                LogDebug("Setting TCS Result...");
                tcs.TrySetResult(code);
            }
            else
            {
                LogDebug("TCS was null or already completed.");
            }
        }
        else
        {
            LogDebug("No code extracted from URI.");
        }

        // Bring main window to front
        var app = App.Current;
        if (app?.MainWindow != null)
        {
            app.MainWindow.DispatcherQueue.TryEnqueue(() =>
            {
                app.MainWindow.ShowAndActivate();
            });
        }
    }

    /// <summary>
    /// Parses the protocol URI for the OAuth code and sets the TCS on WinUIAuthService.
    /// </summary>
    internal static void HandleActivation(Microsoft.Windows.AppLifecycle.AppActivationArguments args)
    {
        string? uriString = null;
        if (args.Kind == Microsoft.Windows.AppLifecycle.ExtendedActivationKind.Protocol)
        {
            var protocolArgs = args.Data as Windows.ApplicationModel.Activation.IProtocolActivatedEventArgs;
            uriString = protocolArgs?.Uri?.ToString();
        }

        // Unpackaged apps launched via HKCU registry open-commands might activate as Launch instead of Protocol.
        // Check command-line args as fallback to retrieve the protocol URL.
        if (string.IsNullOrEmpty(uriString))
        {
            var cmdArgs = System.Environment.GetCommandLineArgs();
            foreach (var arg in cmdArgs)
            {
                if (arg.StartsWith("----ms-protocol:", StringComparison.OrdinalIgnoreCase))
                {
                    uriString = arg.Substring("----ms-protocol:".Length);
                    break;
                }
            }
        }

        if (!string.IsNullOrEmpty(uriString) && Uri.TryCreate(uriString, UriKind.Absolute, out var uri))
        {
            System.Diagnostics.Debug.WriteLine($"[WinUIAuth] Protocol Activated: {uri}");
            var code = "";
            string queryToParse = "";

            if (!string.IsNullOrEmpty(uri.Query)) queryToParse = uri.Query.TrimStart('?');
            else if (!string.IsNullOrEmpty(uri.Fragment)) queryToParse = uri.Fragment.TrimStart('#');

            System.Diagnostics.Debug.WriteLine($"[WinUIAuth] Query to parse: {queryToParse}");

            if (!string.IsNullOrEmpty(queryToParse))
            {
                var parts = queryToParse.Split('&');
                foreach (var part in parts)
                {
                    var kv = part.Split('=');
                    if (kv.Length == 2 && kv[0] == "code")
                    {
                        code = System.Net.WebUtility.UrlDecode(kv[1]);
                        System.Diagnostics.Debug.WriteLine("[WinUIAuth] Code found!");
                        break;
                    }
                }
            }

            if (!string.IsNullOrEmpty(code))
            {
                var tcs = Daily_WinUI.Services.WinUIAuthService.OAuthCallbackTcs;
                if (tcs != null && !tcs.Task.IsCompleted)
                {
                    System.Diagnostics.Debug.WriteLine("[WinUIAuth] Setting TCS Result...");
                    tcs.TrySetResult(code);
                }
                else
                {
                    System.Diagnostics.Debug.WriteLine($"[WinUIAuth] TCS is null or already completed! (tcs null: {tcs == null})");
                }
            }
            else
            {
                System.Diagnostics.Debug.WriteLine("[WinUIAuth] No code found in URI.");
            }

            // Bring window to front
            var app = App.Current;
            if (app?.MainWindow != null)
            {
                app.MainWindow.DispatcherQueue.TryEnqueue(() =>
                {
                    app.MainWindow.ShowAndActivate();
                });
            }
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    static extern bool SetForegroundWindow(IntPtr hWnd);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet = System.Runtime.InteropServices.CharSet.Auto, SetLastError = true)]
    private static extern void SHChangeNotify(int wEventId, uint uFlags, IntPtr dwItem1, IntPtr dwItem2);

    private static void RegisterProtocolDirectly(string scheme, string appName)
    {
        var exePath = System.Environment.ProcessPath ?? System.Reflection.Assembly.GetExecutingAssembly().Location;
        var command = $"\"{exePath}\" \"%1\"";

        using var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey($@"Software\Classes\{scheme}");
        key.SetValue("", $"URL:{scheme}");
        key.SetValue("URL Protocol", "");

        using var appKey = key.CreateSubKey("Application");
        appKey.SetValue("ApplicationName", appName);

        using var cmdKey = key.CreateSubKey(@"shell\open\command");
        cmdKey.SetValue("", command);

        try
        {
            SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero); // SHCNE_ASSOCCHANGED
            LogDebug($"[Protocol] Registered {scheme} -> {exePath} and flushed associations.");
        }
        catch (Exception ex)
        {
            LogDebug($"[Protocol] Registered {scheme} -> {exePath} but flush failed: {ex.Message}");
        }
    }

    private static void LogDebug(string message)
    {
        try
        {
            var logPath = System.IO.Path.Combine(System.AppDomain.CurrentDomain.BaseDirectory, "protocol_debug.log");
            System.IO.File.AppendAllText(logPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}{System.Environment.NewLine}");
        }
        catch { }
    }

    private DateTime _lastWakeSyncUtc = DateTime.MinValue;

    private void OnPowerOrDisplayStatusChanged(object? sender, object e)
    {
        try
        {
            if (Microsoft.Windows.System.Power.PowerManager.DisplayStatus == Microsoft.Windows.System.Power.DisplayStatus.On)
            {
                TriggerWakeCatchUpSync("PowerDisplayResume");
            }
        }
        catch { }
    }

    internal void TriggerWakeCatchUpSync(string source)
    {
        var nowUtc = DateTime.UtcNow;
        if ((nowUtc - _lastWakeSyncUtc) < TimeSpan.FromSeconds(20))
            return;

        _lastWakeSyncUtc = nowUtc;
        System.Threading.Tasks.Task.Run(async () =>
        {
            try
            {
                await System.Threading.Tasks.Task.Delay(2000);
                var guardian = Services?.GetService<Daily.Services.Auth.ISupabaseSessionGuardian>();
                if (guardian != null)
                {
                    await guardian.EnsureValidSessionAsync();
                }

                try { await SupabaseClient.Realtime.ConnectAsync(); } catch { }

                var syncService = Services?.GetService<Daily.Services.ISyncService>();
                if (syncService != null)
                {
                    await syncService.SyncAsync(Daily.Services.SyncScope.All);
                }

                var healthService = Services?.GetService<Daily.Services.Health.IHealthService>();
                if (healthService != null)
                {
                    await healthService.PullDeltasAsync();
                }

                if (MainWindow != null)
                {
                    MainWindow.DispatcherQueue.TryEnqueue(() =>
                    {
                        if (MainWindow.MainFrame?.Content is MainPage mp)
                        {
                            _ = mp.RefreshSilentFromBackgroundAsync();
                        }
                    });
                }
                LogDiagnostic($"Wake catch-up sync ({source}) completed.");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[App] Wake catch-up sync ({source}) failed: {ex.Message}");
            }
        });
    }

    private void OnNetworkStatusChanged(object sender)
    {
        try
        {
            var profile = Windows.Networking.Connectivity.NetworkInformation.GetInternetConnectionProfile();
            if (profile != null && profile.GetNetworkConnectivityLevel() == Windows.Networking.Connectivity.NetworkConnectivityLevel.InternetAccess)
            {
                System.Diagnostics.Debug.WriteLine("[App] Windows internet connectivity restored. Connecting Realtime and syncing...");
                TriggerWakeCatchUpSync("NetworkRestored");
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[App] Error handling network status change: {ex.Message}");
        }
    }
}


