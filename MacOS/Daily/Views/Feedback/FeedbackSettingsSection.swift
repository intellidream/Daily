import SwiftUI
import DailyCore

public struct FeedbackSettingsSection: View {
    @ObservedObject private var feedbackService = FeedbackService.shared
    @State private var showCaptureSheet = false
    @State private var showUserHubSheet = false
    @State private var initialHubTab: FeedbackUserHubTab = .myFeedback

    public init() {}

    public var body: some View {
        GlassCard(cornerRadius: 18, padding: 18) {
            VStack(alignment: .leading, spacing: 14) {
                HStack(spacing: 8) {
                    Image(systemName: "bubble.left.and.exclamationmark.bubble.right.fill")
                        .foregroundColor(ThemeColors.accentCyan)
                    Text("Feedback Hub & Feature Board")
                        .font(.system(size: 16, weight: .semibold))
                        .foregroundColor(.white)
                    Spacer()
                    Text("⌘⇧F")
                        .font(.system(size: 10.5, weight: .semibold, design: .monospaced))
                        .foregroundColor(ThemeColors.fgMutedDark)
                        .padding(.horizontal, 7)
                        .padding(.vertical, 3)
                        .background(Color.white.opacity(0.08), in: Capsule())
                }

                Text("Report bugs, dictate ideas with on-device voice, inspect exact telemetry, track admin replies, or vote on upcoming features.")
                    .font(.system(size: 12))
                    .foregroundColor(ThemeColors.fgMutedDark)

                HStack(spacing: 10) {
                    Button {
                        showCaptureSheet = true
                    } label: {
                        HStack(spacing: 6) {
                            Image(systemName: "plus.bubble.fill")
                            Text("Send Feedback")
                        }
                        .font(.system(size: 13, weight: .semibold))
                    }
                    .buttonStyle(GlassButtonStyle(variant: .primary, cornerRadius: 10))

                    Button {
                        initialHubTab = .myFeedback
                        showUserHubSheet = true
                    } label: {
                        HStack(spacing: 6) {
                            Image(systemName: "tray.full")
                            Text("My Feedback")
                        }
                        .font(.system(size: 12.5, weight: .semibold))
                    }
                    .buttonStyle(GlassButtonStyle(variant: .secondary, cornerRadius: 10))

                    Button {
                        initialHubTab = .featureBoard
                        showUserHubSheet = true
                    } label: {
                        HStack(spacing: 6) {
                            Image(systemName: "arrow.up.square")
                            Text("Feature Board")
                        }
                        .font(.system(size: 12.5, weight: .semibold))
                    }
                    .buttonStyle(GlassButtonStyle(variant: .secondary, cornerRadius: 10))
                }

                Divider()
                    .background(Color.white.opacity(0.12))

                Toggle(isOn: Binding(
                    get: { feedbackService.showQuickFeedbackButton },
                    set: { feedbackService.setShowQuickFeedbackButton($0) }
                )) {
                    VStack(alignment: .leading, spacing: 2) {
                        Text("Show Quick Feedback Button")
                            .font(.system(size: 13.5, weight: .medium))
                            .foregroundColor(.white)
                        Text("Displays a floating glass Feedback button next to the navigation capsule.")
                            .font(.system(size: 11))
                            .foregroundColor(ThemeColors.fgMutedDark)
                    }
                }
                .tint(ThemeColors.accentCyan)
            }
        }
        .sheet(isPresented: $showCaptureSheet) {
            FeedbackQuickCaptureSheet(initialModule: .settings)
        }
        .sheet(isPresented: $showUserHubSheet) {
            FeedbackHubUserSheet(initialTab: initialHubTab)
        }
    }
}
