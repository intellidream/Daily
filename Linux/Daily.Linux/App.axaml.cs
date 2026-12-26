using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Daily.Linux.Services;

namespace Daily.Linux;

public enum SpikeSkin
{
    LiquidGlass,
    LcarsClassic,
    LcarsPicard
}

public partial class App : Application
{
    private TrayIcon? _trayIcon;
    private MainWindow? _mainWindow;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            _mainWindow = new MainWindow();
            desktop.MainWindow = _mainWindow;
            SetupTrayIcon(desktop);
        }

        base.OnFrameworkInitializationCompleted();
    }

    public void UpdateTrayIconForSkin(SpikeSkin skin)
    {
        if (_trayIcon == null) return;
        try
        {
            var iconUri = GetOrbitIconUri(skin);
            using var stream = AssetLoader.Open(new Uri(iconUri));
            _trayIcon.Icon = new WindowIcon(stream);
        }
        catch { }
    }

    public static string GetOrbitIconUri(SpikeSkin skin) => skin switch
    {
        SpikeSkin.LcarsClassic => "avares://Daily.Linux/Assets/OrbitIconLcarsClassic-256.png",
        SpikeSkin.LcarsPicard => "avares://Daily.Linux/Assets/OrbitIconLcarsPicard-256.png",
        _ => "avares://Daily.Linux/Assets/OrbitIcon-256.png"
    };

    private void SetupTrayIcon(IClassicDesktopStyleApplicationLifetime desktop)
    {
        try
        {
            var menu = new NativeMenu();

            var showItem = new NativeMenuItem("Show DayOne Spike");
            showItem.Click += (_, _) =>
            {
                if (_mainWindow == null) return;
                _mainWindow.Show();
                _mainWindow.WindowState = WindowState.Normal;
                _mainWindow.Activate();
            };

            var glassItem = new NativeMenuItem("Skin: Liquid Glass");
            glassItem.Click += (_, _) => _mainWindow?.ApplySkin(SpikeSkin.LiquidGlass);

            var classicItem = new NativeMenuItem("Skin: LCARS Classic (TNG)");
            classicItem.Click += (_, _) => _mainWindow?.ApplySkin(SpikeSkin.LcarsClassic);

            var picardItem = new NativeMenuItem("Skin: LCARS Modern (Picard)");
            picardItem.Click += (_, _) => _mainWindow?.ApplySkin(SpikeSkin.LcarsPicard);

            var notifyItem = new NativeMenuItem("Send Test Notification");
            notifyItem.Click += async (_, _) =>
            {
                await LinuxNotificationService.SendTestNotificationAsync(
                    "DayOne Daily (Linux Spike)",
                    "Tray menu D-Bus notification OK!");
            };

            var quitItem = new NativeMenuItem("Quit");
            quitItem.Click += (_, _) => desktop.Shutdown();

            menu.Items.Add(showItem);
            menu.Items.Add(new NativeMenuItemSeparator());
            menu.Items.Add(glassItem);
            menu.Items.Add(classicItem);
            menu.Items.Add(picardItem);
            menu.Items.Add(new NativeMenuItemSeparator());
            menu.Items.Add(notifyItem);
            menu.Items.Add(new NativeMenuItemSeparator());
            menu.Items.Add(quitItem);

            using var iconStream = AssetLoader.Open(new Uri(GetOrbitIconUri(SpikeSkin.LiquidGlass)));
            _trayIcon = new TrayIcon
            {
                Icon = new WindowIcon(iconStream),
                ToolTipText = "DayOne Daily — Phase 0 Linux Spike",
                Menu = menu,
                IsVisible = true
            };

            _trayIcon.Clicked += (_, _) =>
            {
                if (_mainWindow == null) return;
                _mainWindow.Show();
                _mainWindow.Activate();
            };

            var icons = new TrayIcons { _trayIcon };
            TrayIcon.SetIcons(this, icons);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[TrayIcon] Init warning: {ex.Message}");
        }
    }
}
