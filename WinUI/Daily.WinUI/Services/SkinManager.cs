using Microsoft.UI;
using Microsoft.UI.Composition.SystemBackdrops;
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
        }

        if (!DesktopWidgets.WidgetsHostIpc.IsRunningInHostProcess && DesktopWidgets.WidgetsHostIpc.IsHostRunning())
        {
            _ = DesktopWidgets.WidgetsHostIpc.SendCommandAsync("skin");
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
