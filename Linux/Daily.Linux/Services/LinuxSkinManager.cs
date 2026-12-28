namespace Daily.Linux.Services;

/// <summary>
/// Central skin state manager for Liquid Glass, LCARS Classic (TNG), and LCARS Modern (Picard).
/// </summary>
public sealed class LinuxSkinManager
{
    private readonly LinuxDesktopIntegrationService _desktop;

    public AppUiSkin CurrentSkin { get; private set; }
    public event Action<AppUiSkin>? SkinChanged;

    public LinuxSkinManager(LinuxDesktopIntegrationService desktop)
    {
        _desktop = desktop;
        CurrentSkin = AppUiSkinExtensions.Parse(LinuxSettingsService.Load().UiSkin);
    }

    public static string GetOrbitIconUri(AppUiSkin skin) => skin switch
    {
        AppUiSkin.LcarsClassic => "avares://Daily.Linux/Assets/OrbitIconLcarsClassic-256.png",
        AppUiSkin.LcarsPicard => "avares://Daily.Linux/Assets/OrbitIconLcarsPicard-256.png",
        _ => "avares://Daily.Linux/Assets/OrbitIcon-256.png"
    };

    public void SetSkin(AppUiSkin skin, bool persist = true)
    {
        CurrentSkin = skin;
        if (persist)
        {
            var settings = LinuxSettingsService.Update(s => s.UiSkin = skin.ToStorageKey());
            if (settings.SyncAppIconWithSkin)
                _desktop.UpdateDesktopIcon(skin);
        }

        SkinChanged?.Invoke(skin);
    }

    public void SyncDesktopIconPreference()
    {
        var settings = LinuxSettingsService.Load();
        _desktop.UpdateDesktopIcon(settings.SyncAppIconWithSkin ? CurrentSkin : AppUiSkin.LiquidGlass);
    }
}
