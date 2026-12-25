import UIKit
import DailyCore

/// Synchronizes the iOS Home Screen / App Switcher icon with the active `AppUISkin`
/// when `syncAppIconWithSkin` is enabled (default ON).
/// Uses zero network / zero Supabase egress.
@MainActor
public final class AppIconManager {
    public static let shared = AppIconManager()
    private var isUpdating = false

    private init() {}

    public func targetAlternateIconName(for skin: AppUISkin, syncEnabled: Bool) -> String? {
        guard syncEnabled else { return nil }
        switch skin {
        case .liquidGlass:
            return nil
        case .lcarsClassic:
            return "AppIconLcarsClassic"
        case .lcarsPicard:
            return "AppIconLcarsPicard"
        }
    }

    public func syncIcon(for skin: AppUISkin? = nil, syncEnabled: Bool? = nil) {
        let settings = SettingsService.shared.settings
        let effectiveSkin = skin ?? settings.uiSkin
        let effectiveSync = syncEnabled ?? settings.syncAppIconWithSkin
        let targetName = targetAlternateIconName(for: effectiveSkin, syncEnabled: effectiveSync)

        guard UIApplication.shared.supportsAlternateIcons else { return }
        guard UIApplication.shared.alternateIconName != targetName else { return }
        guard !isUpdating else { return }

        isUpdating = true
        UIApplication.shared.setAlternateIconName(targetName) { [weak self] error in
            Task { @MainActor in
                self?.isUpdating = false
                if let error {
                    print("[AppIconManager] Failed to switch icon to \(targetName ?? "primary"): \(error.localizedDescription)")
                }
            }
        }
    }
}
