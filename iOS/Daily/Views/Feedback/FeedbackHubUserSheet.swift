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
        NavigationStack {
            ZStack {
                LinearGradient(
                    colors: [ThemeColors.bgStop0, ThemeColors.bgStop1, ThemeColors.bgStop2],
                    startPoint: .topLeading,
                    endPoint: .bottomTrailing
                )
                .ignoresSafeArea()

                ScrollView {
                    VStack(alignment: .leading, spacing: 14) {
                        Picker("Tab", selection: $selectedTab) {
                            ForEach(FeedbackUserHubTab.allCases) { tab in
                                Text(tab.rawValue).tag(tab)
                            }
                        }
                        .pickerStyle(.segmented)

                        if let err = deleteError ?? feedbackService.lastErrorMessage {
                            Text(err)
                                .font(.system(size: 12, weight: .medium))
                                .foregroundColor(.red)
                                .padding(10)
                                .frame(maxWidth: .infinity, alignment: .leading)
                                .background(Color.red.opacity(0.14), in: RoundedRectangle(cornerRadius: 10))
                        }

                        if !authService.isAuthenticated {
                            GlassCard(cornerRadius: 14, padding: 18) {
                                Text("Sign in to DayOne to view your submitted feedback, delete items under GDPR, and vote on the Feature Board.")
                                    .font(.system(size: 12.5))
                                    .foregroundColor(ThemeColors.fgMutedDark)
                            }
                        } else if selectedTab == .myFeedback {
                            myFeedbackList
                        } else {
                            featureBoardList
                        }
                    }
                    .padding(16)
                }
            }
            .navigationTitle("Feedback Hub")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) {
                    Button("Done") { dismiss() }
                }
                ToolbarItem(placement: .primaryAction) {
                    Button {
                        showCaptureSheet = true
                    } label: {
                        Image(systemName: "plus")
                    }
                }
            }
            .task {
                if authService.isAuthenticated {
                    await feedbackService.fetchMyFeedback()
                    await feedbackService.fetchProposals()
                }
            }
            .refreshable {
                if selectedTab == .myFeedback {
                    await feedbackService.fetchMyFeedback(forceRefresh: true)
                } else {
                    await feedbackService.fetchProposals(forceRefresh: true)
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
                Text("Immediately removes the feedback text, diagnostics, and all attached screenshots or audio from cloud storage.")
            }
        }
    }

    private var myFeedbackList: some View {
        VStack(alignment: .leading, spacing: 12) {
            if feedbackService.isLoadingMyFeedback && feedbackService.myFeedback.isEmpty {
                ProgressView().tint(ThemeColors.accentCyan)
                    .frame(maxWidth: .infinity, minHeight: 160)
            } else if feedbackService.myFeedback.isEmpty {
                GlassCard(cornerRadius: 14, padding: 18) {
                    Text("No identified feedback yet. Submissions sent anonymously are never linked to your account.")
                        .font(.system(size: 12.5))
                        .foregroundColor(ThemeColors.fgMutedDark)
                }
            } else {
                ForEach(feedbackService.myFeedback) { item in
                    GlassCard(cornerRadius: 14, padding: 14) {
                        VStack(alignment: .leading, spacing: 8) {
                            HStack {
                                Label(item.feedbackKind.displayName, systemImage: item.feedbackKind.iconName)
                                    .font(.system(size: 11.5, weight: .semibold))
                                    .foregroundColor(ThemeColors.accentCyan)
                                Text("· \(item.feedbackModule.displayName)")
                                    .font(.system(size: 11))
                                    .foregroundColor(ThemeColors.fgMutedDark)
                                Spacer()
                                Text(item.feedbackStatus.displayName)
                                    .font(.system(size: 10.5, weight: .bold))
                                    .foregroundColor(ThemeColors.accentCyan)
                                    .padding(.horizontal, 8)
                                    .padding(.vertical, 3)
                                    .background(ThemeColors.accentCyan.opacity(0.15), in: Capsule())
                            }

                            Text(item.title.isEmpty ? "Feedback" : item.title)
                                .font(.system(size: 14, weight: .semibold))
                                .foregroundColor(.white)

                            Text(item.body)
                                .font(.system(size: 12.5))
                                .foregroundColor(.white.opacity(0.85))
                                .lineLimit(4)

                            if let reply = item.publicReply, !reply.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty {
                                VStack(alignment: .leading, spacing: 3) {
                                    Text("Admin Reply")
                                        .font(.system(size: 11, weight: .bold))
                                        .foregroundColor(ThemeColors.success)
                                    Text(reply)
                                        .font(.system(size: 12))
                                        .foregroundColor(.white)
                                }
                                .padding(10)
                                .frame(maxWidth: .infinity, alignment: .leading)
                                .background(ThemeColors.success.opacity(0.12), in: RoundedRectangle(cornerRadius: 10))
                            }

                            HStack {
                                Text(String(item.createdAt.prefix(10)))
                                    .font(.system(size: 11, design: .monospaced))
                                    .foregroundColor(ThemeColors.fgMutedDark)
                                Spacer()
                                Button(role: .destructive) {
                                    deleteTarget = item
                                } label: {
                                    Label("Delete (GDPR)", systemImage: "trash")
                                        .font(.system(size: 11.5, weight: .semibold))
                                        .foregroundColor(.red)
                                }
                                .buttonStyle(.plain)
                            }
                        }
                    }
                }
            }
        }
    }

    private var featureBoardList: some View {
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
                GlassCard(cornerRadius: 14, padding: 18) {
                    Text("No feature proposals in this filter yet.")
                        .font(.system(size: 12.5))
                        .foregroundColor(ThemeColors.fgMutedDark)
                }
            } else {
                ForEach(filtered) { prop in
                    GlassCard(cornerRadius: 14, padding: 14) {
                        HStack(alignment: .top, spacing: 12) {
                            Button {
                                Task { await feedbackService.toggleVote(proposalId: prop.id) }
                            } label: {
                                VStack(spacing: 2) {
                                    Image(systemName: prop.hasUserVoted ? "chevron.up.circle.fill" : "chevron.up.circle")
                                        .font(.system(size: 18, weight: .bold))
                                    Text("\(prop.voteCount)")
                                        .font(.system(size: 13, weight: .bold, design: .rounded))
                                }
                                .foregroundColor(prop.hasUserVoted ? ThemeColors.accentCyan : .white.opacity(0.8))
                                .frame(width: 48, height: 50)
                                .background(
                                    RoundedRectangle(cornerRadius: 10)
                                        .fill(prop.hasUserVoted ? ThemeColors.accentCyan.opacity(0.2) : Color.white.opacity(0.06))
                                )
                            }
                            .buttonStyle(.plain)

                            VStack(alignment: .leading, spacing: 5) {
                                HStack {
                                    Text(prop.feedbackModule.displayName)
                                        .font(.system(size: 11, weight: .semibold))
                                        .foregroundColor(ThemeColors.accentCyan)
                                    Spacer()
                                    Text(prop.proposalStatus.displayName)
                                        .font(.system(size: 10, weight: .bold))
                                        .foregroundColor(.white)
                                        .padding(.horizontal, 7)
                                        .padding(.vertical, 3)
                                        .background(Color.white.opacity(0.12), in: Capsule())
                                }
                                Text(prop.title)
                                    .font(.system(size: 14, weight: .semibold))
                                    .foregroundColor(.white)
                                Text(prop.description)
                                    .font(.system(size: 12))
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
}
