import SwiftUI
import DailyCore

public enum FeedbackUserHubTab: String, CaseIterable, Identifiable {
    case myFeedback = "My Feedback"
    case featureBoard = "Feature Board"

    public var id: String { rawValue }
}

public struct FeedbackHubUserSheet: View {
    @Environment(\.dismiss) private var dismiss
    @ObservedObject private var feedbackService = FeedbackService.shared
    @ObservedObject private var authService = AuthService.shared

    @State private var selectedTab: FeedbackUserHubTab
    @State private var proposalStatusFilter: String = "all"
    @State private var showCaptureSheet = false
    @State private var deleteTarget: MyFeedbackItem? = nil
    @State private var deleteError: String? = nil

    public init(initialTab: FeedbackUserHubTab = .myFeedback) {
        self._selectedTab = State(initialValue: initialTab)
    }

    public var body: some View {
        ZStack {
            LinearGradient(
                colors: [ThemeColors.bgStop0, ThemeColors.bgStop1, ThemeColors.bgStop2],
                startPoint: .topLeading,
                endPoint: .bottomTrailing
            )
            .ignoresSafeArea()

            VStack(spacing: 0) {
                topBar
                Divider().background(Color.white.opacity(0.12))

                if let err = deleteError ?? feedbackService.lastErrorMessage {
                    Text(err)
                        .font(.system(size: 12, weight: .medium))
                        .foregroundColor(.red)
                        .padding(10)
                        .frame(maxWidth: .infinity, alignment: .leading)
                        .background(Color.red.opacity(0.14))
                }

                ScrollView {
                    VStack(alignment: .leading, spacing: 14) {
                        if !authService.isAuthenticated {
                            signInPrompt
                        } else if selectedTab == .myFeedback {
                            myFeedbackView
                        } else {
                            featureBoardView
                        }
                    }
                    .padding(20)
                }
            }
        }
        .frame(minWidth: 700, idealWidth: 760, minHeight: 620, idealHeight: 700)
        .task {
            if authService.isAuthenticated {
                await feedbackService.fetchMyFeedback()
                await feedbackService.fetchProposals()
            }
        }
        .sheet(isPresented: $showCaptureSheet) {
            FeedbackQuickCaptureSheet(initialModule: .settings)
        }
        .confirmationDialog(
            "Permanently delete this feedback (GDPR Art. 17)?",
            isPresented: Binding(get: { deleteTarget != nil }, set: { if !$0 { deleteTarget = nil } }),
            titleVisibility: .visible
        ) {
            Button("Delete Permanently", role: .destructive) {
                if let target = deleteTarget {
                    Task {
                        do {
                            try await feedbackService.deleteMyFeedback(id: target.id)
                        } catch {
                            deleteError = error.localizedDescription
                        }
                    }
                }
                deleteTarget = nil
            }
            Button("Cancel", role: .cancel) { deleteTarget = nil }
        } message: {
            Text("Removes the feedback text, diagnostics, and all attached screenshots/audio from Supabase Storage immediately.")
        }
    }

    private var topBar: some View {
        HStack(spacing: 12) {
            Picker("", selection: $selectedTab) {
                ForEach(FeedbackUserHubTab.allCases) { tab in
                    Text(tab.rawValue).tag(tab)
                }
            }
            .labelsHidden()
            .pickerStyle(.segmented)
            .frame(width: 250)

            Spacer()

            Button {
                Task {
                    if selectedTab == .myFeedback {
                        await feedbackService.fetchMyFeedback(forceRefresh: true)
                    } else {
                        await feedbackService.fetchProposals(forceRefresh: true)
                    }
                }
            } label: {
                Image(systemName: "arrow.clockwise")
                    .font(.system(size: 13, weight: .semibold))
                    .foregroundColor(ThemeColors.accentCyan)
                    .padding(7)
                    .background(Color.white.opacity(0.08), in: RoundedRectangle(cornerRadius: 8))
            }
            .buttonStyle(.plain)

            Button {
                showCaptureSheet = true
            } label: {
                HStack(spacing: 5) {
                    Image(systemName: "plus")
                    Text("New")
                        .lineLimit(1)
                }
                .font(.system(size: 12.5, weight: .semibold))
                .foregroundColor(.white)
                .padding(.horizontal, 12)
                .padding(.vertical, 7)
                .background(
                    RoundedRectangle(cornerRadius: 8, style: .continuous)
                        .fill(
                            LinearGradient(
                                colors: [ThemeColors.accentCyan, ThemeColors.accentBlue],
                                startPoint: .leading,
                                endPoint: .trailing
                            )
                        )
                )
            }
            .buttonStyle(.plain)

            Button("Done") { dismiss() }
                .buttonStyle(.plain)
                .font(.system(size: 12.5, weight: .medium))
                .foregroundColor(ThemeColors.fgMutedDark)
                .padding(.horizontal, 10)
                .padding(.vertical, 6)
        }
        .padding(.horizontal, 20)
        .padding(.vertical, 14)
    }

    private var signInPrompt: some View {
        GlassCard(cornerRadius: 14, padding: 20) {
            VStack(spacing: 8) {
                Image(systemName: "person.badge.key.fill")
                    .font(.system(size: 28))
                    .foregroundColor(ThemeColors.accentCyan)
                Text("Sign in required")
                    .font(.system(size: 15, weight: .bold))
                    .foregroundColor(.white)
                Text("Sign in to DayOne to view your submitted feedback, receive replies, delete items under GDPR, and vote on the Feature Board.")
                    .font(.system(size: 12))
                    .foregroundColor(ThemeColors.fgMutedDark)
                    .multilineTextAlignment(.center)
            }
            .frame(maxWidth: .infinity)
        }
    }

    private var myFeedbackView: some View {
        VStack(alignment: .leading, spacing: 12) {
            if feedbackService.isLoadingMyFeedback && feedbackService.myFeedback.isEmpty {
                ProgressView().tint(ThemeColors.accentCyan)
                    .frame(maxWidth: .infinity, minHeight: 160)
            } else if feedbackService.myFeedback.isEmpty {
                GlassCard(cornerRadius: 14, padding: 24) {
                    VStack(spacing: 8) {
                        Text("No identified feedback yet")
                            .font(.system(size: 14, weight: .semibold))
                            .foregroundColor(.white)
                        Text("Submissions sent anonymously are never linked to your account and won't appear here.")
                            .font(.system(size: 12))
                            .foregroundColor(ThemeColors.fgMutedDark)
                    }
                    .frame(maxWidth: .infinity)
                }
            } else {
                ForEach(feedbackService.myFeedback) { item in
                    GlassCard(cornerRadius: 14, padding: 14) {
                        VStack(alignment: .leading, spacing: 8) {
                            HStack {
                                Label(item.feedbackKind.displayName, systemImage: item.feedbackKind.iconName)
                                    .font(.system(size: 11.5, weight: .semibold))
                                    .foregroundColor(ThemeColors.accentCyan)
                                Text("· \(item.feedbackModule.displayName) · \(item.platform.uppercased())")
                                    .font(.system(size: 11))
                                    .foregroundColor(ThemeColors.fgMutedDark)
                                Spacer()
                                statusPill(item.feedbackStatus.displayName, status: item.feedbackStatus)
                            }

                            Text(item.title.isEmpty ? "Feedback" : item.title)
                                .font(.system(size: 14, weight: .semibold))
                                .foregroundColor(.white)

                            Text(item.body)
                                .font(.system(size: 12.5))
                                .foregroundColor(.white.opacity(0.85))
                                .lineLimit(4)

                            if let reply = item.publicReply, !reply.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty {
                                VStack(alignment: .leading, spacing: 4) {
                                    Text("Admin Reply")
                                        .font(.system(size: 11, weight: .bold))
                                        .foregroundColor(ThemeColors.success)
                                    Text(reply)
                                        .font(.system(size: 12.5))
                                        .foregroundColor(.white)
                                }
                                .padding(10)
                                .frame(maxWidth: .infinity, alignment: .leading)
                                .background(ThemeColors.success.opacity(0.12), in: RoundedRectangle(cornerRadius: 10))
                            }

                            HStack {
                                Text(item.createdAt.prefix(10))
                                    .font(.system(size: 11, design: .monospaced))
                                    .foregroundColor(ThemeColors.fgMutedDark)
                                Spacer()
                                Button(role: .destructive) {
                                    deleteTarget = item
                                } label: {
                                    Label("Delete (GDPR)", systemImage: "trash")
                                        .font(.system(size: 11.5, weight: .semibold))
                                        .foregroundColor(Color.red.opacity(0.9))
                                }
                                .buttonStyle(.plain)
                            }
                        }
                    }
                }
            }
        }
    }

    private var featureBoardView: some View {
        VStack(alignment: .leading, spacing: 12) {
            ScrollView(.horizontal, showsIndicators: false) {
                HStack(spacing: 8) {
                    filterChip("All", value: "all")
                    ForEach(ProposalStatus.allCases) { st in
                        filterChip(st.displayName, value: st.rawValue)
                    }
                }
            }

            let filtered = feedbackService.proposals.filter {
                proposalStatusFilter == "all" || $0.status == proposalStatusFilter
            }

            if feedbackService.isLoadingProposals && feedbackService.proposals.isEmpty {
                ProgressView().tint(ThemeColors.accentCyan)
                    .frame(maxWidth: .infinity, minHeight: 160)
            } else if filtered.isEmpty {
                GlassCard(cornerRadius: 14, padding: 24) {
                    Text("No feature proposals in this filter yet. Ideas you allow for public promotion can be curated here!")
                        .font(.system(size: 12.5))
                        .foregroundColor(ThemeColors.fgMutedDark)
                        .frame(maxWidth: .infinity)
                }
            } else {
                ForEach(filtered) { prop in
                    GlassCard(cornerRadius: 14, padding: 14) {
                        HStack(alignment: .top, spacing: 14) {
                            Button {
                                Task { await feedbackService.toggleVote(proposalId: prop.id) }
                            } label: {
                                VStack(spacing: 3) {
                                    Image(systemName: prop.hasUserVoted ? "chevron.up.circle.fill" : "chevron.up.circle")
                                        .font(.system(size: 18, weight: .bold))
                                    Text("\(prop.voteCount)")
                                        .font(.system(size: 13, weight: .bold, design: .rounded))
                                }
                                .foregroundColor(prop.hasUserVoted ? ThemeColors.accentCyan : .white.opacity(0.8))
                                .frame(width: 52, height: 54)
                                .background(
                                    RoundedRectangle(cornerRadius: 12)
                                        .fill(prop.hasUserVoted ? ThemeColors.accentCyan.opacity(0.2) : Color.white.opacity(0.06))
                                        .overlay(
                                            RoundedRectangle(cornerRadius: 12)
                                                .strokeBorder(prop.hasUserVoted ? ThemeColors.accentCyan.opacity(0.55) : Color.white.opacity(0.12), lineWidth: 1)
                                        )
                                )
                            }
                            .buttonStyle(.plain)

                            VStack(alignment: .leading, spacing: 6) {
                                HStack {
                                    Text(prop.feedbackModule.displayName)
                                        .font(.system(size: 11, weight: .semibold))
                                        .foregroundColor(ThemeColors.accentCyan)
                                    Spacer()
                                    Text(prop.proposalStatus.displayName)
                                        .font(.system(size: 10.5, weight: .bold))
                                        .foregroundColor(.white)
                                        .padding(.horizontal, 8)
                                        .padding(.vertical, 3)
                                        .background(proposalColor(prop.proposalStatus).opacity(0.25), in: Capsule())
                                }
                                Text(prop.title)
                                    .font(.system(size: 14.5, weight: .semibold))
                                    .foregroundColor(.white)
                                Text(prop.description)
                                    .font(.system(size: 12.5))
                                    .foregroundColor(ThemeColors.fgMutedDark)
                            }
                        }
                    }
                }
            }
        }
    }

    private func filterChip(_ title: String, value: String) -> some View {
        Button {
            proposalStatusFilter = value
        } label: {
            Text(title)
                .font(.system(size: 11.5, weight: .semibold))
                .foregroundColor(proposalStatusFilter == value ? .white : ThemeColors.fgMutedDark)
                .padding(.horizontal, 10)
                .padding(.vertical, 5)
                .background(
                    Capsule().fill(proposalStatusFilter == value ? ThemeColors.accentCyan.opacity(0.28) : Color.white.opacity(0.06))
                )
        }
        .buttonStyle(.plain)
    }

    private func statusPill(_ title: String, status: FeedbackStatus) -> some View {
        let color: Color = switch status {
        case .new: ThemeColors.accentCyan
        case .triaged, .planned: ThemeColors.accentBlue
        case .inProgress: ThemeColors.warning
        case .resolved: ThemeColors.success
        case .wontFix, .duplicate: ThemeColors.fgMutedDark
        }
        return Text(title)
            .font(.system(size: 10.5, weight: .bold))
            .foregroundColor(color)
            .padding(.horizontal, 8)
            .padding(.vertical, 3)
            .background(color.opacity(0.16), in: Capsule())
    }

    private func proposalColor(_ st: ProposalStatus) -> Color {
        switch st {
        case .underReview: return ThemeColors.fgMutedDark
        case .planned: return ThemeColors.accentBlue
        case .inProgress: return ThemeColors.warning
        case .shipped: return ThemeColors.success
        case .declined: return .red
        }
    }
}
