import SwiftUI
import UIKit
import DailyCore

/// Compact 44x44 Liquid Glass orb placed next to FloatingGlassCapsule for 1-tap Feedback Hub access.
public struct QuickFeedbackFloatingOrb: View {
    @ObservedObject private var feedbackService = FeedbackService.shared
    @ObservedObject private var settingsService = SettingsService.shared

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

    private func triggerHaptic() {
        if settingsService.settings.hapticsEnabled {
            UIImpactFeedbackGenerator(style: .medium).impactOccurred()
        }
    }

    public var body: some View {
        Button {
            triggerHaptic()
            onQuickCapture()
        } label: {
            Image(systemName: "bubble.left.and.exclamationmark.bubble.right.fill")
                .font(.system(size: 15, weight: .semibold))
                .foregroundColor(ThemeColors.accentCyan)
                .frame(width: 44, height: 44)
                .background {
                    Circle()
                        .fill(Color.white.opacity(0.12))
                        .background(.ultraThinMaterial, in: Circle())
                }
                .overlay {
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
                .shadow(color: Color.black.opacity(0.4), radius: 14, x: 0, y: 6)
        }
        .buttonStyle(.plain)
        .accessibilityLabel("Send Feedback")
        .contextMenu {
            Button {
                onQuickCapture()
            } label: {
                Label("Send Feedback", systemImage: "plus.bubble.fill")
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
