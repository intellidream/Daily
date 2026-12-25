using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.UI;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Daily_WinUI.Services;

/// <summary>
/// Manages live switching between Liquid Glass and LCARS UI skins across all open WinUI windows
/// without tearing down RootFrame or active WebView2 instances.
/// Strictly local persistence via Daily.WinUI/Services/SettingsService.cs (zero Supabase egress).
/// </summary>
public static class SkinManager
{
    private static readonly Uri ClassicUri = new("ms-appx:///Themes/LcarsClassicTheme.xaml");
    private static readonly Uri PicardUri = new("ms-appx:///Themes/LcarsPicardTheme.xaml");

    private static ResourceDictionary? _activeSkinDictionary;
    private static ElementTheme _savedLiquidGlassTheme = ElementTheme.Default;
    private static bool _hasSavedLiquidGlassTheme;

    public static AppUiSkin CurrentSkin { get; private set; } = AppUiSkin.LiquidGlass;
    public static bool IsLcars => CurrentSkin.IsLcars();
    public static LcarsPalette CurrentPalette => LcarsPalette.ForSkin(CurrentSkin);

    public static event Action<AppUiSkin>? SkinChanged;

    public static void InitializeFromSettings()
    {
        var settings = SettingsService.Load();
        ApplySkin(AppUiSkinExtensions.Parse(settings.UiSkin), persist: false);
    }

    public static bool ShouldSyncAppIcon => SettingsService.Load().SyncAppIconWithSkin;

    public static string GetWindowIconPath()
    {
        if (!ShouldSyncAppIcon) return "Assets/AppIcon.ico";
        return CurrentSkin switch
        {
            AppUiSkin.LcarsClassic => "Assets/AppIconLcarsClassic.ico",
            AppUiSkin.LcarsPicard => "Assets/AppIconLcarsPicard.ico",
            _ => "Assets/AppIcon.ico"
        };
    }

    public static string GetTrayIconPath(bool isLightTheme)
    {
        if (ShouldSyncAppIcon)
        {
            if (CurrentSkin == AppUiSkin.LcarsClassic) return "Assets/TrayIconLcarsClassic.ico";
            if (CurrentSkin == AppUiSkin.LcarsPicard) return "Assets/TrayIconLcarsPicard.ico";
        }
        return isLightTheme ? "Assets/TrayIconLightTheme.ico" : "Assets/TrayIconDarkTheme.ico";
    }

    public static string GetOrbitLogo256Uri()
    {
        if (!ShouldSyncAppIcon) return "ms-appx:///Assets/OrbitIcon-256.png";
        return CurrentSkin switch
        {
            AppUiSkin.LcarsClassic => "ms-appx:///Assets/OrbitIconLcarsClassic-256.png",
            AppUiSkin.LcarsPicard => "ms-appx:///Assets/OrbitIconLcarsPicard-256.png",
            _ => "ms-appx:///Assets/OrbitIcon-256.png"
        };
    }

    public static string GetOrbitLogoUnplated32Uri()
    {
        if (!ShouldSyncAppIcon) return "ms-appx:///Assets/OrbitIcon-Unplated-128.png";
        return CurrentSkin switch
        {
            AppUiSkin.LcarsClassic => "ms-appx:///Assets/OrbitIconLcarsClassic-Unplated-128.png",
            AppUiSkin.LcarsPicard => "ms-appx:///Assets/OrbitIconLcarsPicard-Unplated-128.png",
            _ => "ms-appx:///Assets/OrbitIcon-Unplated-128.png"
        };
    }

    public static void ApplyWindowIcon(AppWindow? appWindow)
    {
        if (appWindow == null) return;
        string relPath = GetWindowIconPath();
        string fullPath = Path.Combine(AppContext.BaseDirectory, relPath.Replace('/', Path.DirectorySeparatorChar));
        string resolved = File.Exists(fullPath) ? fullPath : relPath;
        try
        {
            appWindow.SetTaskbarIcon(resolved);
            appWindow.SetTitleBarIcon(resolved);
        }
        catch
        {
            try { appWindow.SetIcon(resolved); } catch { }
        }
    }

    public static void RefreshAppIcons()
    {
        var app = App.Current;
        if (app == null) return;
        ApplyWindowIcon(app.MainWindow?.AppWindow);
        foreach (var secWindow in app.ActiveSecondaryWindows)
        {
            if (secWindow is DesktopWidgets.DesktopWidgetWindow) continue;
            ApplyWindowIcon(secWindow.AppWindow);
        }
        if (!DesktopWidgets.WidgetsHostIpc.IsRunningInHostProcess)
        {
            SchedulePinnedTaskbarShortcutSync();
        }
        SkinChanged?.Invoke(CurrentSkin);
    }

    private static void SchedulePinnedTaskbarShortcutSync()
    {
        try
        {
            var thread = new System.Threading.Thread(SyncPinnedTaskbarShortcut)
            {
                IsBackground = true,
                Name = "DailyPinnedShortcutSync"
            };
            thread.SetApartmentState(System.Threading.ApartmentState.STA);
            thread.Start();
        }
        catch { }
    }

    public static void SyncPinnedTaskbarShortcut()
    {
        try
        {
            string lnkPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "Microsoft", "Internet Explorer", "Quick Launch", "User Pinned", "TaskBar", "Daily.lnk");
            if (!File.Exists(lnkPath)) return;

            var iconRel = GetWindowIconPath().Replace('/', Path.DirectorySeparatorChar);
            var desiredIcon = Path.Combine(AppContext.BaseDirectory, iconRel);
            if (!File.Exists(desiredIcon)) return;

            var link = (IShellLinkW)new ShellLink();
            var persist = (IPersistFile)link;
            persist.Load(lnkPath, 2 /* STGM_READWRITE */);

            var targetBuf = new StringBuilder(512);
            link.GetPath(targetBuf, targetBuf.Capacity, IntPtr.Zero, 0);
            string target = targetBuf.ToString();
            if (!target.EndsWith("Daily.WinUI.exe", StringComparison.OrdinalIgnoreCase)) return;

            var currentIconBuf = new StringBuilder(512);
            link.GetIconLocation(currentIconBuf, currentIconBuf.Capacity, out int currentIdx);
            if (string.Equals(currentIconBuf.ToString(), desiredIcon, StringComparison.OrdinalIgnoreCase) && currentIdx == 0)
                return;

            link.SetIconLocation(desiredIcon, 0);
            persist.Save(lnkPath, true);
            SHChangeNotify(0x00002000 /* SHCNE_UPDATEITEM */, 0x0005 /* SHCNF_PATHW */, lnkPath, IntPtr.Zero);
            SHChangeNotify(0x08000000 /* SHCNE_ASSOCCHANGED */, 0x0000 /* SHCNF_IDLIST */, null, IntPtr.Zero);
        }
        catch
        {
            // Best-effort shortcut icon update; ignore if shell/shortcut is locked or unavailable.
        }
    }

    [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLink { }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
    private interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cch, IntPtr pfd, uint fFlags);
        void GetIDList(out IntPtr ppidl);
        void SetIDList(IntPtr pidl);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cch);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cch);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cch);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
        void GetHotkey(out short pwHotkey);
        void SetHotkey(short wHotkey);
        void GetShowCmd(out int piShowCmd);
        void SetShowCmd(int iShowCmd);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cch, out int piIcon);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, uint dwReserved);
        void Resolve(IntPtr hwnd, uint fFlags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
    }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("0000010b-0000-0000-C000-000000000046")]
    private interface IPersistFile
    {
        void GetClassID(out Guid pClassID);
        void IsDirty();
        void Load([MarshalAs(UnmanagedType.LPWStr)] string pszFileName, uint dwMode);
        void Save([MarshalAs(UnmanagedType.LPWStr)] string pszFileName, [MarshalAs(UnmanagedType.Bool)] bool fRemember);
        void SaveCompleted([MarshalAs(UnmanagedType.LPWStr)] string pszFileName);
        void GetCurFile([MarshalAs(UnmanagedType.LPWStr)] out string ppszFileName);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern void SHChangeNotify(uint wEventId, uint uFlags, string? dwItem1, IntPtr dwItem2);

    public static void ApplySkin(AppUiSkin skin, bool persist = false)
    {
        var app = App.Current;
        if (app == null) return;

        if (persist)
        {
            var settings = SettingsService.Load();
            settings.UiSkin = skin.ToStorageKey();
            SettingsService.Save(settings);
        }

        // Capture user's preferred Light/Dark before locking into OLED LCARS
        if (skin.IsLcars() && !CurrentSkin.IsLcars())
        {
            if (app.MainWindow?.Content is FrameworkElement mwRoot)
            {
                _savedLiquidGlassTheme = mwRoot.RequestedTheme;
                _hasSavedLiquidGlassTheme = true;
            }
        }

        CurrentSkin = skin;

        // 1. Swap active LCARS dictionary cleanly in Application.Current.Resources.MergedDictionaries
        //    (preserve XamlControlsResources at index 0).
        var merged = app.Resources.MergedDictionaries;
        if (_activeSkinDictionary != null)
        {
            merged.Remove(_activeSkinDictionary);
            _activeSkinDictionary = null;
        }

        if (skin == AppUiSkin.LcarsClassic)
        {
            _activeSkinDictionary = new ResourceDictionary { Source = ClassicUri };
            merged.Add(_activeSkinDictionary);
        }
        else if (skin == AppUiSkin.LcarsPicard)
        {
            _activeSkinDictionary = new ResourceDictionary { Source = PicardUri };
            merged.Add(_activeSkinDictionary);
        }

        // 2. Apply backdrop, OLED background, and pulse RequestedTheme to re-evaluate {ThemeResource}
        //    live across cached pages (RootFrame.CacheSize = 11) without page reload.
        if (app.MainWindow != null)
        {
            ApplyToWindow(app.MainWindow, isCompanionAcrylic: false);
            ApplyWindowIcon(app.MainWindow.AppWindow);
        }

        foreach (var secWindow in app.ActiveSecondaryWindows)
        {
            if (secWindow is DesktopWidgets.DesktopWidgetWindow desktopWidget)
            {
                desktopWidget.ApplySkin();
                continue;
            }
            bool isCompanion = secWindow is TaskbarCompanionWindow;
            ApplyToWindow(secWindow, isCompanionAcrylic: isCompanion);
            ApplyWindowIcon(secWindow.AppWindow);
        }

        if (!DesktopWidgets.WidgetsHostIpc.IsRunningInHostProcess)
        {
            SchedulePinnedTaskbarShortcutSync();
            if (DesktopWidgets.WidgetsHostIpc.IsHostRunning())
            {
                _ = DesktopWidgets.WidgetsHostIpc.SendCommandAsync("skin");
            }
        }

        SkinChanged?.Invoke(skin);
    }

    public static void ApplyToWindow(Window window, bool isCompanionAcrylic = false)
    {
        try
        {
            bool isLcars = CurrentSkin.IsLcars();
            if (isLcars)
            {
                window.SystemBackdrop = null;
            }
            else
            {
                window.SystemBackdrop = isCompanionAcrylic
                    ? new DesktopAcrylicBackdrop()
                    : new MicaBackdrop { Kind = MicaKind.Base };
            }

            if (window.Content is FrameworkElement root)
            {
                if (root is Panel panel)
                {
                    panel.Background = isLcars
                        ? new SolidColorBrush(Colors.Black)
                        : new SolidColorBrush(Colors.Transparent);
                }

                if (isLcars)
                {
                    // Pulse theme so WinUI re-resolves all {ThemeResource} brushes immediately
                    if (root.RequestedTheme == ElementTheme.Dark)
                    {
                        root.RequestedTheme = ElementTheme.Light;
                    }
                    root.RequestedTheme = ElementTheme.Dark;
                }
                else
                {
                    var restore = _hasSavedLiquidGlassTheme ? _savedLiquidGlassTheme : ElementTheme.Default;
                    var pulse = restore == ElementTheme.Light ? ElementTheme.Dark : ElementTheme.Light;
                    root.RequestedTheme = pulse;
                    root.RequestedTheme = restore;
                }
            }
        }
        catch
        {
            // Defensive: closing/unloaded secondary windows must not break skin switching.
        }
    }
}
