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
                }

                Text("Send fast text or on-device voice feedback, attach redacted screenshots, track replies, or vote on upcoming features.")
                    .font(.system(size: 12))
                    .foregroundColor(ThemeColors.fgMutedDark)

                Button {
                    showCaptureSheet = true
                } label: {
                    HStack {
                        Image(systemName: "plus.bubble.fill")
                        Text("Send Feedback")
                    }
                }
                .buttonStyle(GlassButtonStyle(variant: .primary, cornerRadius: 10))

                HStack(spacing: 10) {
                    Button {
                        initialHubTab = .myFeedback
                        showUserHubSheet = true
                    } label: {
                        HStack(spacing: 5) {
                            Image(systemName: "tray.full")
                            Text("My Feedback")
                        }
                        .font(.system(size: 12.5, weight: .semibold))
                        .frame(maxWidth: .infinity)
                    }
                    .buttonStyle(GlassButtonStyle(variant: .secondary, cornerRadius: 10))

                    Button {
                        initialHubTab = .featureBoard
                        showUserHubSheet = true
                    } label: {
                        HStack(spacing: 5) {
                            Image(systemName: "arrow.up.square")
                            Text("Feature Board")
                        }
                        .font(.system(size: 12.5, weight: .semibold))
                        .frame(maxWidth: .infinity)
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
                            .font(.system(size: 14, weight: .medium))
                            .foregroundColor(.white)
                        Text("Shows a floating glass Feedback button next to the navigation bar.")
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
