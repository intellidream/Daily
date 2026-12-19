import SwiftUI
import AppKit
import DailyCore

/// Compact Liquid Glass orb positioned beside FloatingGlassCapsule for 1-tap Feedback Hub access.
public struct QuickFeedbackFloatingOrb: View {
    @ObservedObject private var feedbackService = FeedbackService.shared
    @ObservedObject private var settingsService = SettingsService.shared
    @State private var isHovered: Bool = false

    public let onQuickCapture: () -> Void
    public let onOpenMyFeedback: () -> Void
    public let onOpenFeatureBoard: () -> Void
    public let onOpenAdminHub: () -> Void

    public init(
        onQuickCapture: @escaping () -> Void,
        onOpenMyFeedback: @escaping () -> Void,
        onOpenFeatureBoard: @escaping () -> Void,
        onOpenAdminHub: @escaping () -> Void
    ) {
        self.onQuickCapture = onQuickCapture
        self.onOpenMyFeedback = onOpenMyFeedback
        self.onOpenFeatureBoard = onOpenFeatureBoard
        self.onOpenAdminHub = onOpenAdminHub
    }

    public var body: some View {
        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        let p = LCARSPalette.forSkin(skin)
        
        Button {
            LCARSSoundEngine.shared.play(.tap)
            NSHapticFeedbackManager.defaultPerformer.perform(.generic, performanceTime: .now)
            onQuickCapture()
        } label: {
            Image(systemName: "bubble.left.and.exclamationmark.bubble.right.fill")
                .font(.system(size: 14, weight: .semibold))
                .foregroundColor(isLcars ? p.textOnPill : (isHovered ? .white : ThemeColors.accentCyan))
                .frame(width: 40, height: 40)
                .background {
                    if isLcars {
                        Capsule(style: .continuous)
                            .fill(p.tertiary.opacity(isHovered ? 0.85 : 1.0))
                    } else {
                        Circle()
                            .fill(Color.white.opacity(isHovered ? 0.18 : 0.12))
                            .background(.ultraThinMaterial, in: Circle())
                    }
                }
                .overlay {
                    if !isLcars {
                        Circle()
                            .strokeBorder(
                                LinearGradient(
                                    colors: [ThemeColors.accentCyan.opacity(0.65), Color.white.opacity(0.18)],
                                    startPoint: .topLeading,
                                    endPoint: .bottomTrailing
                                ),
                                lineWidth: 1
                            )
                    }
                }
                .shadow(color: isLcars ? .clear : ThemeColors.accentCyan.opacity(isHovered ? 0.38 : 0.2), radius: isLcars ? 0 : 10, x: 0, y: isLcars ? 0 : 4)
                .contentShape(Circle())
        }
        .buttonStyle(.plain)
        .onHover { hovering in
            withAnimation(.easeInOut(duration: 0.15)) {
                isHovered = hovering
            }
        }
        .help("Send Feedback (⌘⇧F) · Right-click for My Feedback & Feature Board")
        .contextMenu {
            Button {
                onQuickCapture()
            } label: {
                Label("Send Feedback (⌘⇧F)", systemImage: "plus.bubble.fill")
            }

            Button {
                onOpenMyFeedback()
            } label: {
                Label("My Feedback", systemImage: "tray.full")
            }

            Button {
                onOpenFeatureBoard()
            } label: {
                Label("Feature Board & Roadmap", systemImage: "arrow.up.square")
            }

            if feedbackService.isAdmin {
                Divider()
                Button {
                    onOpenAdminHub()
                } label: {
                    Label("Admin Feedback Hub", systemImage: "tray.2.fill")
                }
            }
        }
    }
}
