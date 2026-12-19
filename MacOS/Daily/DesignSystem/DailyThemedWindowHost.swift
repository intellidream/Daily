import SwiftUI
import AppKit
import DailyCore

/// Lightweight reactive wrapper for secondary AppKit-hosted `NSWindow` views
/// so they inherit live `AppUISkin` & `colorScheme` changes from `SettingsService.shared`.
public struct DailyThemedWindowHost<Content: View>: View {
    @ObservedObject private var settingsService = SettingsService.shared
    private let content: Content
    
    public init(@ViewBuilder content: () -> Content) {
        self.content = content()
    }
    
    private var resolvedColorScheme: ColorScheme? {
        if settingsService.settings.uiSkin.isLcars {
            return .dark
        }
        switch settingsService.settings.theme {
        case .system: return nil
        case .dark: return .dark
        case .light: return .light
        }
    }
    
    public var body: some View {
        content
            .preferredColorScheme(resolvedColorScheme)
            .environment(\.dailyUISkin, settingsService.settings.uiSkin)
            .background(
                MacOSWindowAccessor { window in
                    if settingsService.settings.uiSkin.isLcars {
                        window.backgroundColor = .black
                    }
                }
            )
    }
}
