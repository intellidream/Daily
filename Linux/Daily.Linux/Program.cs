using Avalonia;
using Daily.Linux.Services;

namespace Daily.Linux;

public static class SpikeLaunchContext
{
    public static string BackendMode { get; set; } = "X11/XWayland (default)";
    public static bool UseWayland { get; set; }
    public static bool UseSoftwareRendering { get; set; }
    public static bool DisableDmabufRequested { get; set; }
    public static bool AutoGpuGuardEnabled { get; set; } = true;
    public static bool AutoGpuGuardTriggered { get; set; }
    public static string AutoGpuGuardReason { get; set; } = "Not needed";
    public static string[] RawArgs { get; set; } = [];
    public static string? InitialUri { get; set; }
    public static DateTimeOffset StartedAtUtc { get; } = DateTimeOffset.UtcNow;
}

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        SpikeLaunchContext.RawArgs = args;

        // Parse optional XDG overrides before IPC check so isolated dev/test instances don't collide.
        var dataDirOverride = ReadOptionValue(args, "--data-dir");
        var configDirOverride = ReadOptionValue(args, "--config-dir");
        LinuxStoragePaths.ConfigureOverrides(dataDirOverride, configDirOverride);
        LinuxStoragePaths.EnsureDirectories();

        AppDomain.CurrentDomain.UnhandledException += (_, ev) =>
        {
            LogFatalException("UnhandledException", ev.ExceptionObject as Exception, ev.ExceptionObject?.ToString());
        };
        TaskScheduler.UnobservedTaskException += (_, ev) =>
        {
            LogFatalException("UnobservedTaskException", ev.Exception, ev.Exception?.ToString());
            ev.SetObserved();
        };

        // Single-instance check: forward URI callback (e.g. OAuth login-callback) or activate running instance.
        if (LinuxDesktopIntegrationService.TryForwardToRunningInstance(args))
            return;

        SpikeLaunchContext.InitialUri = args.FirstOrDefault(a =>
            a.StartsWith("com.intellidream.daily.desktop://", StringComparison.OrdinalIgnoreCase)
            || a.StartsWith("daily://", StringComparison.OrdinalIgnoreCase));

        var useWayland = args.Contains("--wayland", StringComparer.OrdinalIgnoreCase);
        var forceX11 = args.Contains("--x11", StringComparer.OrdinalIgnoreCase);
        var useSoftware = args.Contains("--software", StringComparer.OrdinalIgnoreCase);
        var disableDmabuf = args.Contains("--disable-dmabuf", StringComparer.OrdinalIgnoreCase);
        var noGpuGuard = args.Contains("--no-gpu-guard", StringComparer.OrdinalIgnoreCase);

        if (forceX11)
            useWayland = false;

        SpikeLaunchContext.UseWayland = useWayland;
        SpikeLaunchContext.UseSoftwareRendering = useSoftware;
        SpikeLaunchContext.DisableDmabufRequested = disableDmabuf;
        SpikeLaunchContext.AutoGpuGuardEnabled = !noGpuGuard;
        SpikeLaunchContext.BackendMode = useWayland
            ? "Native Wayland (Avalonia.Wayland)"
            : (forceX11 ? "X11/XWayland (forced --x11)" : "X11/XWayland (default)");

        if (disableDmabuf)
        {
            Environment.SetEnvironmentVariable("WEBKIT_DISABLE_DMABUF_RENDERER", "1");
            SpikeLaunchContext.AutoGpuGuardReason = "Manual --disable-dmabuf flag";
        }
        else if (OperatingSystem.IsLinux() && !noGpuGuard)
        {
            ApplyAutoGpuGuard();
        }

        if (useSoftware)
        {
            Environment.SetEnvironmentVariable("LIBGL_ALWAYS_SOFTWARE", "1");
            Environment.SetEnvironmentVariable("WEBKIT_DISABLE_COMPOSITING_MODE", "1");
        }

        try
        {
            SQLitePCL.Batteries_V2.Init();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[SQLitePCL] Init warning: {ex.Message}");
        }

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    private static void LogFatalException(string source, Exception? ex, string? fallback)
    {
        try
        {
            var path = Path.Combine(LinuxStoragePaths.CacheDir, "crash.log");
            Directory.CreateDirectory(LinuxStoragePaths.CacheDir);
            var line = $"[{DateTimeOffset.UtcNow:O}] [{source}] {ex?.ToString() ?? fallback ?? "unknown"}\n\n";
            File.AppendAllText(path, line);
            Console.Error.Write(line);
        }
        catch { }
    }

    private static string? ReadOptionValue(string[] args, string flag)
    {
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
                return args[i + 1];
        }
        return null;
    }

    private static void ApplyAutoGpuGuard()
    {
        var existing = Environment.GetEnvironmentVariable("WEBKIT_DISABLE_DMABUF_RENDERER");
        if (!string.IsNullOrEmpty(existing))
        {
            SpikeLaunchContext.AutoGpuGuardReason = $"Respecting user env WEBKIT_DISABLE_DMABUF_RENDERER={existing}";
            return;
        }

        var sessionType = Environment.GetEnvironmentVariable("XDG_SESSION_TYPE") ?? string.Empty;
        var waylandDisplay = Environment.GetEnvironmentVariable("WAYLAND_DISPLAY") ?? string.Empty;
        var isWaylandSession = sessionType.Equals("wayland", StringComparison.OrdinalIgnoreCase)
                               || !string.IsNullOrWhiteSpace(waylandDisplay);

        var hasNvidia = File.Exists("/proc/driver/nvidia/version")
                        || Directory.Exists("/sys/module/nvidia")
                        || Directory.Exists("/sys/module/nvidia_drm");

        if (isWaylandSession && hasNvidia)
        {
            Environment.SetEnvironmentVariable("WEBKIT_DISABLE_DMABUF_RENDERER", "1");
            SpikeLaunchContext.AutoGpuGuardTriggered = true;
            SpikeLaunchContext.AutoGpuGuardReason = "Auto-enabled WEBKIT_DISABLE_DMABUF_RENDERER=1 (NVIDIA + Wayland detected)";
        }
    }

    public static AppBuilder BuildAvaloniaApp()
    {
        var builder = AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();

        var x11Options = new X11PlatformOptions
        {
            WmClass = "daily"
        };
        if (SpikeLaunchContext.UseSoftwareRendering)
        {
            x11Options.RenderingMode = [X11RenderingMode.Software];
        }
        builder = builder.With(x11Options);

        if (SpikeLaunchContext.UseWayland)
        {
            builder = builder.UseWayland();
        }

        return builder;
    }
}
