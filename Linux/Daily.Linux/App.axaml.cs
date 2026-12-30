using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using Avalonia.Threading;
using Daily.Configuration;
using Daily.Linux.Services;
using Daily.Linux.Views;
using Daily.Services;
using Daily.Services.Auth;
using Daily.Services.Finances;
using Daily.Services.Health;
using Daily_WinUI.Services.Cosmos;
using Microsoft.Extensions.DependencyInjection;

namespace Daily.Linux;

public partial class App : Application
{
    private TrayIcon? _trayIcon;
    private MainWindow? _mainWindow;
    private GlanceWindow? _glanceWindow;
    private bool _isExiting;

    private static volatile bool _isPausedForPower;
    public static IServiceProvider Services { get; private set; } = null!;
    public static bool IsExiting => (Current as App)?._isExiting ?? false;
    public static bool IsPausedForPower
    {
        get => _isPausedForPower;
        private set => _isPausedForPower = value;
    }

    public event Action<bool>? PowerPauseChanged;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        var serviceCollection = new ServiceCollection();
        ConfigureServices(serviceCollection);
        Services = serviceCollection.BuildServiceProvider();

        var desktopIntegration = Services.GetRequiredService<LinuxDesktopIntegrationService>();
        var dbus = Services.GetRequiredService<LinuxDBusService>();
        var skinManager = Services.GetRequiredService<LinuxSkinManager>();

        // Keep IPC server active for single-instance activation & OAuth callbacks.
        desktopIntegration.StartIpcServer();
        desktopIntegration.UriReceived += HandleIncomingUri;
        desktopIntegration.ActivateRequested += () => Dispatcher.UIThread.Post(ShowMainWindow);

        dbus.SleepStateChanged += _ => UpdatePowerPauseState(dbus);
        dbus.ScreenLockChanged += _ => UpdatePowerPauseState(dbus);

        // Background desktop entry registration & D-Bus signal watchers (zero UI block)
        _ = Task.Run(async () =>
        {
            var settings = LinuxSettingsService.Load();
            await desktopIntegration.EnsureDesktopIntegrationAsync(skinManager.CurrentSkin, settings.SyncAppIconWithSkin).ConfigureAwait(false);
            await dbus.StartPowerAndLockWatchersAsync().ConfigureAwait(false);
        });

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var widgetHost = Services.GetRequiredService<LinuxWidgetHostService>();
            widgetHost.OpenRouteRequested += route => Dispatcher.UIThread.Post(() =>
            {
                ShowMainWindow();
                _mainWindow?.NavigateTo(route);
            });
            skinManager.SkinChanged += skin => Dispatcher.UIThread.Post(() =>
            {
                _glanceWindow?.ApplySkin(skin);
                widgetHost.ApplySkin(skin);
            });

            _mainWindow = new MainWindow();
            desktop.MainWindow = _mainWindow;
            SetupTrayIcon(desktop, skinManager);
            widgetHost.RestoreEnabledWidgets();

            desktop.ShutdownRequested += (_, _) =>
            {
                _isExiting = true;
                try { _glanceWindow?.Close(); } catch { }
                widgetHost.CloseAll();
                try { Services.GetService<LinuxMultiCamService>()?.Dispose(); } catch { }
                desktopIntegration.Dispose();
                _ = dbus.DisposeAsync();
            };

            if (!string.IsNullOrWhiteSpace(SpikeLaunchContext.InitialUri))
                HandleIncomingUri(SpikeLaunchContext.InitialUri);
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static void ConfigureServices(IServiceCollection services)
    {
        // Singleton Linux desktop infrastructure
        services.AddSingleton<LinuxStoragePathsMarker>();
        services.AddSingleton<LinuxDesktopIntegrationService>();
        services.AddSingleton<LinuxDBusService>();
        services.AddSingleton<LinuxSkinManager>();

        // Supabase Client configured with zero-prompt LinuxSessionPersistence
        services.AddSingleton(_ =>
        {
            var options = new Supabase.SupabaseOptions
            {
                AutoRefreshToken = true,
                AutoConnectRealtime = true,
                SessionHandler = new LinuxSessionPersistence()
            };
            return new Supabase.Client(Secrets.SupabaseUrl, Secrets.SupabaseKey, options);
        });

        services.AddSingleton<ISupabaseSessionGuardian, SupabaseSessionGuardian>();
        services.AddSingleton<LinuxAuthService>();

        // Shared DayOne/Daily C# Core + Phase 2 Services
        services.AddLogging();
        services.AddHttpClient<YahooFinanceService>();
        services.AddHttpClient<FinnhubService>();
        services.AddHttpClient<MacroService>();
        services.AddHttpClient<LinuxWeatherService>();
        services.AddHttpClient<LinuxCosmosTelemetryService>();
        services.AddHttpClient<LinuxUserAvatarService>();
        services.AddSingleton<LinuxLocalAiService>();
        services.AddSingleton<LinuxSmartBriefingService>();
        services.AddSingleton<LinuxWidgetHostService>();

        services.AddSingleton<IDatabaseService>(_ => new DatabaseService(LinuxStoragePaths.DataDir));
        services.AddSingleton<LinuxHealthService>();
        services.AddSingleton<IHealthService>(sp => sp.GetRequiredService<LinuxHealthService>());
        services.AddSingleton<IRssFeedService>(sp => new RssFeedService(
            renderedHtmlService: null,
            databaseService: sp.GetRequiredService<IDatabaseService>(),
            syncService: sp.GetRequiredService<ISyncService>()));
        services.AddSingleton<IRssArticleService, RssArticleService>();
        services.AddHttpClient<LinuxArticleReaderService>();
        services.AddSingleton<IPoesisService>(sp => new PoesisService(
            sp.GetRequiredService<IDatabaseService>(),
            sp.GetRequiredService<Supabase.Client>()));
        services.AddSingleton<LinuxPrismService>();
        services.AddSingleton<LinuxCalendarService>();
        services.AddSingleton<LinuxSystemControlService>();
        services.AddSingleton<LinuxOrbitConstellationService>();
        services.AddSingleton<LinuxMultiCamService>();
        services.AddSingleton<LinuxPositronService>();
        services.AddSingleton<IAstronomyService>(_ => AstronomyService.Shared);
        services.AddSingleton(_ => CosmosCatalogRepository.Shared);
        services.AddSingleton<ITagdosService, TagdosService>();
        services.AddSingleton<ISyncService, SyncService>();
        services.AddSingleton<ISeederService, LinuxSeederService>();
        services.AddSingleton<IRefreshService, RefreshService>();
        services.AddSingleton<ISettingsService, Daily.Services.SettingsService>();
        services.AddSingleton<IHabitsRepository, HabitsRepository>();
        services.AddSingleton<IHabitsService, HabitsService>();
        services.AddSingleton<IFinancesService, FinancesService>();
        services.AddSingleton<IMacroService>(sp => sp.GetRequiredService<MacroService>());
        services.AddSingleton<IHeatmapService, HeatmapService>();
    }

    private sealed class LinuxStoragePathsMarker;

    private void UpdatePowerPauseState(LinuxDBusService dbus)
    {
        var paused = dbus.IsSleeping || dbus.IsScreenLocked;
        if (IsPausedForPower == paused) return;
        IsPausedForPower = paused;
        PowerPauseChanged?.Invoke(paused);
    }

    private void HandleIncomingUri(string rawUri)
    {
        if (string.IsNullOrWhiteSpace(rawUri)) return;

        // 1. Check OAuth PKCE callback first
        if (rawUri.Contains("login-callback", StringComparison.OrdinalIgnoreCase)
            && LinuxAuthService.TryCompleteOAuthFromCallbackUrl(rawUri))
        {
            Dispatcher.UIThread.Post(ShowMainWindow);
            return;
        }

        // 2. Otherwise dispatch deep link to MainWindow or Glance
        if (rawUri.Contains("glance", StringComparison.OrdinalIgnoreCase))
        {
            Dispatcher.UIThread.Post(ShowGlanceWindow);
            return;
        }
        if (rawUri.Contains("briefing", StringComparison.OrdinalIgnoreCase))
        {
            Dispatcher.UIThread.Post(() =>
            {
                ShowMainWindow();
                _mainWindow?.OpenSmartBriefing(forceRefresh: false);
            });
            return;
        }

        Dispatcher.UIThread.Post(() =>
        {
            ShowMainWindow();
            _mainWindow?.HandleDeepLink(rawUri);
        });
    }

    public void ShowGlanceWindow()
    {
        if (_glanceWindow == null)
        {
            _glanceWindow = new GlanceWindow();
            _glanceWindow.OpenFullAppRequested += route =>
            {
                ShowMainWindow();
                _mainWindow?.NavigateTo(route);
            };
            _glanceWindow.OpenBriefingRequested += () =>
            {
                ShowMainWindow();
                _mainWindow?.OpenSmartBriefing(forceRefresh: false);
            };
            _glanceWindow.ToggleVeilRequested += () => _mainWindow?.ToggleLoreenVeil();
            _glanceWindow.ExitAppRequested += RequestExplicitExit;
        }
        _glanceWindow.ApplySkin(Services.GetRequiredService<LinuxSkinManager>().CurrentSkin);
        _glanceWindow.PositionNearTopRight(_mainWindow);
        _glanceWindow.Show();
        _glanceWindow.Activate();
        _ = _glanceWindow.RefreshDataAsync();
    }

    public void HideGlanceWindow()
    {
        try { _glanceWindow?.Hide(); } catch { }
    }

    public void ToggleGlanceWindow()
    {
        if (_glanceWindow != null && _glanceWindow.IsVisible)
            _glanceWindow.Hide();
        else
            ShowGlanceWindow();
    }

    public void ShowMainWindow()
    {
        if (_mainWindow == null) return;
        _mainWindow.Show();
        if (_mainWindow.WindowState == WindowState.Minimized)
            _mainWindow.WindowState = WindowState.Normal;
        _mainWindow.Activate();
    }

    public void RequestExplicitExit()
    {
        _isExiting = true;
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.Shutdown();
    }

    public void UpdateTrayIconForSkin(AppUiSkin skin)
    {
        if (_trayIcon == null) return;
        try
        {
            var settings = LinuxSettingsService.Load();
            var iconSkin = settings.SyncAppIconWithSkin ? skin : AppUiSkin.LiquidGlass;
            var iconUri = LinuxSkinManager.GetOrbitIconUri(iconSkin);
            using var stream = AssetLoader.Open(new Uri(iconUri));
            _trayIcon.Icon = new WindowIcon(stream);
        }
        catch { }
    }

    private void SetupTrayIcon(IClassicDesktopStyleApplicationLifetime desktop, LinuxSkinManager skinManager)
    {
        try
        {
            var menu = new NativeMenu();

            var glanceItem = new NativeMenuItem("Open DayOne Glance");
            glanceItem.Click += (_, _) => ToggleGlanceWindow();

            var showItem = new NativeMenuItem("Open Full DayOne");
            showItem.Click += (_, _) => ShowMainWindow();

            var briefItem = new NativeMenuItem("Smart Briefing");
            briefItem.Click += (_, _) => { ShowMainWindow(); _mainWindow?.OpenSmartBriefing(false); };

            var widgetsItem = new NativeMenuItem("Toggle Desktop Widgets");
            widgetsItem.Click += (_, _) => Services.GetRequiredService<LinuxWidgetHostService>().ToggleAnyWidget();

            var syncItem = new NativeMenuItem("Sync Now");
            syncItem.Click += (_, _) => _mainWindow?.TriggerManualSync();

            var veilItem = new NativeMenuItem("Toggle Loreen Veil");
            veilItem.Click += (_, _) => _mainWindow?.ToggleLoreenVeil();

            var glassItem = new NativeMenuItem("Skin: Liquid Glass");
            glassItem.Click += (_, _) => skinManager.SetSkin(AppUiSkin.LiquidGlass);

            var classicItem = new NativeMenuItem("Skin: LCARS Classic (TNG)");
            classicItem.Click += (_, _) => skinManager.SetSkin(AppUiSkin.LcarsClassic);

            var picardItem = new NativeMenuItem("Skin: LCARS Modern (Picard)");
            picardItem.Click += (_, _) => skinManager.SetSkin(AppUiSkin.LcarsPicard);

            var notifyItem = new NativeMenuItem("Send Test Notification");
            notifyItem.Click += async (_, _) =>
            {
                var dbus = Services.GetRequiredService<LinuxDBusService>();
                await dbus.SendNotificationAsync("DayOne Daily", "Persistent D-Bus tray notification OK!");
            };

            var quitItem = new NativeMenuItem("Quit DayOne");
            quitItem.Click += (_, _) => RequestExplicitExit();

            menu.Items.Add(glanceItem);
            menu.Items.Add(showItem);
            menu.Items.Add(briefItem);
            menu.Items.Add(widgetsItem);
            menu.Items.Add(new NativeMenuItemSeparator());
            menu.Items.Add(syncItem);
            menu.Items.Add(veilItem);
            menu.Items.Add(new NativeMenuItemSeparator());
            menu.Items.Add(glassItem);
            menu.Items.Add(classicItem);
            menu.Items.Add(picardItem);
            menu.Items.Add(new NativeMenuItemSeparator());
            menu.Items.Add(notifyItem);
            menu.Items.Add(new NativeMenuItemSeparator());
            menu.Items.Add(quitItem);

            var settings = LinuxSettingsService.Load();
            var initialSkin = settings.SyncAppIconWithSkin ? skinManager.CurrentSkin : AppUiSkin.LiquidGlass;
            using var iconStream = AssetLoader.Open(new Uri(LinuxSkinManager.GetOrbitIconUri(initialSkin)));

            _trayIcon = new TrayIcon
            {
                Icon = new WindowIcon(iconStream),
                ToolTipText = "DayOne Daily — Linux Native",
                Menu = menu,
                IsVisible = true
            };

            _trayIcon.Clicked += (_, _) =>
            {
                if (LinuxSettingsService.Load().GlanceOpenOnTrayClick)
                    ToggleGlanceWindow();
                else
                    ShowMainWindow();
            };

            TrayIcon.SetIcons(this, new TrayIcons { _trayIcon });
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[TrayIcon] Init warning: {ex.Message}");
        }
    }
}
