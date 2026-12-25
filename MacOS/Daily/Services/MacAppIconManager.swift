import AppKit
import DailyCore

/// Synchronizes the macOS Dock & Cmd+Tab icon with the active `AppUISkin`
/// when `syncAppIconWithSkin` is enabled (default ON).
/// Resets `applicationIconImage = nil` to restore the canonical signed C-TNG bundle icon.
@MainActor
public final class MacAppIconManager {
    public static let shared = MacAppIconManager()
    private var lastAppliedAssetName: String? = "__unset__"

    private init() {}

    public func targetImageName(for skin: AppUISkin, syncEnabled: Bool) -> String? {
        guard syncEnabled else { return nil }
        switch skin {
        case .liquidGlass:
            return nil
        case .lcarsClassic:
            return "DockIconLcarsClassic"
        case .lcarsPicard:
            return "DockIconLcarsPicard"
        }
    }

    public func syncIcon(for skin: AppUISkin? = nil, syncEnabled: Bool? = nil, force: Bool = false) {
        let settings = SettingsService.shared.settings
        let effectiveSkin = skin ?? settings.uiSkin
        let effectiveSync = syncEnabled ?? settings.syncAppIconWithSkin
        let assetName = targetImageName(for: effectiveSkin, syncEnabled: effectiveSync)

        if !force && lastAppliedAssetName == assetName {
            return
        }
        lastAppliedAssetName = assetName

        if let assetName, let image = NSImage(named: assetName) {
            NSApplication.shared.applicationIconImage = image
        } else {
            NSApplication.shared.applicationIconImage = nil
        }
        NSApp.dockTile.display()
    }
}
