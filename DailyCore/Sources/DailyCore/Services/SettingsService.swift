import Foundation
import Combine

/// Thread-safe settings manager for DayOne, persisting preferences across app lifecycles
/// and notifying UI subscribers when settings change.
@MainActor
public final class SettingsService: ObservableObject {
    public static let shared = SettingsService()
    
    @Published public private(set) var settings: AppSettings
    
    private let storage: GroupDefaults
    
    public init(storage: GroupDefaults = .shared) {
        self.storage = storage
        let loaded = storage.loadSettings()
        self.settings = loaded
        ActiveUISkinCache.current = loaded.uiSkin
    }
    
    /// Update settings in place and persist changes to AppGroup storage.
    public func update(_ mutator: (inout AppSettings) -> Void) {
        mutator(&settings)
        ActiveUISkinCache.current = settings.uiSkin
        storage.saveSettings(settings)
    }
    
    /// Reset settings to their factory defaults.
    public func resetToDefaults() {
        let defaults = AppSettings()
        ActiveUISkinCache.current = defaults.uiSkin
        settings = defaults
        storage.saveSettings(settings)
    }
}
