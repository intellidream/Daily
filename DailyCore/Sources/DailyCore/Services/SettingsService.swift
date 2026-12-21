import Foundation
import Combine
#if canImport(WidgetKit)
import WidgetKit
#endif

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
        storage.syncActiveUISkinMirror(loaded.uiSkin)
    }
    
    /// Update settings in place and persist changes to AppGroup storage.
    public func update(_ mutator: (inout AppSettings) -> Void) {
        let oldSkin = settings.uiSkin
        mutator(&settings)
        ActiveUISkinCache.current = settings.uiSkin
        storage.saveSettings(settings)
        #if canImport(WidgetKit)
        if settings.uiSkin != oldSkin {
            WidgetCenter.shared.reloadAllTimelines()
        }
        #endif
    }
    
    /// Reset settings to their factory defaults.
    public func resetToDefaults() {
        let oldSkin = settings.uiSkin
        let defaults = AppSettings()
        ActiveUISkinCache.current = defaults.uiSkin
        settings = defaults
        storage.saveSettings(settings)
        #if canImport(WidgetKit)
        if defaults.uiSkin != oldSkin {
            WidgetCenter.shared.reloadAllTimelines()
        }
        #endif
    }
}
