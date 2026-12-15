import SwiftUI
import UIKit
import AVFoundation
import DailyCore

private enum IOSAdminFeedbackTab: String, CaseIterable, Identifiable {
    case inbox = "Inbox"
    case proposals = "Proposals"
    var id: String { rawValue }
}

public struct FeedbackAdminConsoleView: View {
    @Environment(\.dismiss) private var dismiss
    @ObservedObject private var feedbackService = FeedbackService.shared

    @State private var activeTab: IOSAdminFeedbackTab = .inbox
    @State private var filterStatus: String = "all"
    @State private var filterModule: String = "all"
    @State private var searchQuery: String = ""
    @State private var showDigestSheet: Bool = false
    @State private var isBiometricsOn: Bool = false
    @State private var statusToast: String? = nil

    public init() {}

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
                        headerCountersCard

                        Picker("Tab", selection: $activeTab) {
                            ForEach(IOSAdminFeedbackTab.allCases) { tab in
                                Text(tab.rawValue).tag(tab)
                            }
                        }
                        .pickerStyle(.segmented)
                        .onChange(of: activeTab) { _, tab in
                            if tab == .proposals {
                                Task { await feedbackService.fetchProposals(forceRefresh: true) }
                            }
                        }

                        if let toast = statusToast {
                            Text(toast)
                                .font(.system(size: 12, weight: .medium))
                                .foregroundColor(ThemeColors.accentCyan)
                        }

                        if activeTab == .inbox {
                            inboxSection
                        } else {
                            proposalsSection
                        }

                        biometricSecurityCard
                    }
                    .padding(16)
                }
            }
            .navigationTitle("Feedback Admin")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) {
                    Button("Done") {
                        feedbackService.lockAdmin()
                        dismiss()
                    }
                }
                ToolbarItemGroup(placement: .primaryAction) {
                    Button {
                        showDigestSheet = true
                        Task { await feedbackService.generateAIDigest() }
                    } label: {
                        Image(systemName: "sparkles")
                    }
                    Button {
                        Task { await refreshInbox() }
                    } label: {
                        Image(systemName: "arrow.clockwise")
                    }
                }
            }
            .task {
                isBiometricsOn = feedbackService.requireAdminBiometrics
                await refreshInbox()
            }
            .onDisappear {
                feedbackService.lockAdmin()
            }
            .sheet(isPresented: $showDigestSheet) {
                IOSFeedbackDigestSheet()
            }
        }
    }

    private var headerCountersCard: some View {
        GlassCard(cornerRadius: 16, padding: 14) {
            VStack(alignment: .leading, spacing: 8) {
                HStack {
                    Text("\(feedbackService.adminNewCount) New · \(feedbackService.adminCriticalCount) Critical · \(feedbackService.adminTotalCount) Total")
                        .font(.system(size: 13, weight: .bold, design: .monospaced))
                        .foregroundColor(.white)
                    Spacer()
                }
                HStack {
                    Text(feedbackService.isGeminiConfigured ? "Gemini 2.5 Flash Active" : "Deterministic AI (Key Pending)")
                        .font(.system(size: 11, weight: .semibold))
                        .foregroundColor(feedbackService.isGeminiConfigured ? ThemeColors.success : ThemeColors.warning)
                    Spacer()
                    Button("Sweep Media") {
                        Task {
                            if let res = try? await feedbackService.sweepExpiredMedia() {
                                statusToast = "Swept \(res.purgedAttachments) expired item(s)."
                            }
                        }
                    }
                    .font(.system(size: 11.5, weight: .semibold))
                    .foregroundColor(ThemeColors.accentCyan)
                }
            }
        }
    }

    private var inboxSection: some View {
        VStack(alignment: .leading, spacing: 10) {
            HStack(spacing: 8) {
                TextField("Search...", text: $searchQuery)
                    .font(.system(size: 13))
                    .foregroundColor(.white)
                    .padding(8)
                    .background(Color.white.opacity(0.07), in: RoundedRectangle(cornerRadius: 9))
                    .onSubmit { Task { await refreshInbox() } }

                Picker("Status", selection: $filterStatus) {
                    Text("All").tag("all")
                    ForEach(FeedbackStatus.allCases) { s in Text(s.displayName).tag(s.rawValue) }
                }
                .tint(ThemeColors.accentCyan)

                Picker("Module", selection: $filterModule) {
                    Text("All").tag("all")
                    ForEach(FeedbackModule.allCases) { m in Text(m.displayName).tag(m.rawValue) }
                }
                .tint(ThemeColors.accentCyan)
            }
            .onChange(of: filterStatus) { _, _ in Task { await refreshInbox() } }
            .onChange(of: filterModule) { _, _ in Task { await refreshInbox() } }

            if feedbackService.isLoadingAdminInbox && feedbackService.adminInbox.isEmpty {
                ProgressView().tint(ThemeColors.accentCyan)
                    .frame(maxWidth: .infinity, minHeight: 160)
            } else if feedbackService.adminInbox.isEmpty {
                GlassCard(cornerRadius: 14, padding: 18) {
                    Text("No feedback items match current filters.")
                        .font(.system(size: 12.5))
                        .foregroundColor(ThemeColors.fgMutedDark)
                }
            } else {
                ForEach(feedbackService.adminInbox) { item in
                    NavigationLink {
                        IOSFeedbackAdminDetailView(feedbackId: item.id) {
                            Task { await refreshInbox() }
                        }
                    } label: {
                        GlassCard(cornerRadius: 14, padding: 13) {
                            VStack(alignment: .leading, spacing: 6) {
                                HStack {
                                    Text(item.feedbackKind.displayName.uppercased())
                                        .font(.system(size: 10.5, weight: .bold))
                                        .foregroundColor(ThemeColors.accentCyan)
                                    Text("· \(item.feedbackModule.displayName) · \(item.platform.uppercased())")
                                        .font(.system(size: 10.5))
                                        .foregroundColor(ThemeColors.fgMutedDark)
                                    Spacer()
                                    Text(item.feedbackSeverity.displayName.uppercased())
                                        .font(.system(size: 10, weight: .bold))
                                        .foregroundColor(item.feedbackSeverity == .critical ? .red : ThemeColors.warning)
                                }
                                Text(item.title.isEmpty ? item.body : item.title)
                                    .font(.system(size: 13.5, weight: .semibold))
                                    .foregroundColor(.white)
                                    .lineLimit(1)
                                Text(item.aiSummary ?? item.body)
                                    .font(.system(size: 12))
                                    .foregroundColor(ThemeColors.fgMutedDark)
                                    .lineLimit(2)
                                HStack {
                                    Text(item.feedbackStatus.displayName)
                                        .font(.system(size: 10.5, weight: .bold))
                                        .foregroundColor(ThemeColors.accentBlue)
                                    if (item.attachmentCount ?? 0) > 0 {
                                        Label("\(item.attachmentCount ?? 0)", systemImage: item.hasAudio == true ? "waveform" : "photo")
                                            .font(.system(size: 10.5))
                                            .foregroundColor(ThemeColors.fgMutedDark)
                                    }
                                    Spacer()
                                    Image(systemName: "chevron.right")
                                        .font(.system(size: 11))
                                        .foregroundColor(ThemeColors.fgMutedDark)
                                }
                            }
                        }
                    }
                    .buttonStyle(.plain)
                }
            }
        }
    }

    private var proposalsSection: some View {
        VStack(alignment: .leading, spacing: 10) {
            ForEach(feedbackService.proposals) { prop in
                GlassCard(cornerRadius: 14, padding: 13) {
                    VStack(alignment: .leading, spacing: 6) {
                        HStack {
                            Text("\(prop.voteCount) votes · \(prop.feedbackModule.displayName)")
                                .font(.system(size: 11, weight: .bold))
                                .foregroundColor(ThemeColors.accentCyan)
                            Spacer()
                            Menu(prop.proposalStatus.displayName) {
                                ForEach(ProposalStatus.allCases) { st in
                                    Button(st.displayName) {
                                        Task { try? await feedbackService.updateProposalStatus(proposalId: prop.id, status: st) }
                                    }
                                }
                            }
                            .font(.system(size: 11.5, weight: .semibold))
                        }
                        Text(prop.title)
                            .font(.system(size: 14, weight: .semibold))
                            .foregroundColor(.white)
                        Text(prop.description)
                            .font(.system(size: 12))
                            .foregroundColor(ThemeColors.fgMutedDark)
                            .lineLimit(2)
                    }
                }
            }
        }
    }

    private var biometricSecurityCard: some View {
        GlassCard(cornerRadius: 14, padding: 14) {
            Toggle(isOn: Binding(
                get: { isBiometricsOn },
                set: { newVal in
                    Task {
                        let ok = await feedbackService.setRequireBiometrics(newVal)
                        isBiometricsOn = ok ? newVal : feedbackService.requireAdminBiometrics
                    }
                }
            )) {
                VStack(alignment: .leading, spacing: 2) {
                    Text("Require \(feedbackService.biometryTypeString) to Open Hub")
                        .font(.system(size: 13, weight: .medium))
                        .foregroundColor(.white)
                    Text("Locks automatically when closing or backgrounding DayOne.")
                        .font(.system(size: 11))
                        .foregroundColor(ThemeColors.fgMutedDark)
                }
            }
            .tint(ThemeColors.accentCyan)
        }
    }

    private func refreshInbox() async {
        await feedbackService.fetchAdminInbox(
            status: filterStatus,
            module: filterModule,
            search: searchQuery
        )
    }
}

private struct IOSFeedbackAdminDetailView: View {
    @Environment(\.dismiss) private var dismiss
    let feedbackId: String
    let onChanged: () -> Void

    @State private var detail: AdminFeedbackDetailItem? = nil
    @State private var attachments: [AdminFeedbackAttachment] = []
    @State private var signedMedia: [AdminSignedMediaItem] = []
    @State private var isLoadingMedia = false

    @State private var editStatus: FeedbackStatus = .new
    @State private var editSeverity: FeedbackSeverity = .medium
    @State private var editAdminNotes: String = ""
    @State private var editPublicReply: String = ""
    @State private var statusMsg: String? = nil
    @State private var audioPlayer: AVAudioPlayer? = nil
    @State private var playingId: String? = nil
    @State private var showPromoteSheet = false

    var body: some View {
        ZStack {
            LinearGradient(
                colors: [ThemeColors.bgStop0, ThemeColors.bgStop1, ThemeColors.bgStop2],
                startPoint: .topLeading,
                endPoint: .bottomTrailing
            )
            .ignoresSafeArea()

            ScrollView {
                if let item = detail {
                    VStack(alignment: .leading, spacing: 14) {
                        if let statusMsg {
                            Text(statusMsg)
                                .font(.system(size: 12, weight: .semibold))
                                .foregroundColor(ThemeColors.accentCyan)
                        }

                        GlassCard(cornerRadius: 14, padding: 14) {
                            VStack(alignment: .leading, spacing: 8) {
                                Text("\(item.kind.uppercased()) · \(item.module) · \(item.platform) \(item.appVersion)")
                                    .font(.system(size: 11, design: .monospaced))
                                    .foregroundColor(ThemeColors.accentCyan)
                                Text(item.title.isEmpty ? "Feedback" : item.title)
                                    .font(.system(size: 16, weight: .bold))
                                    .foregroundColor(.white)
                                Text(item.body)
                                    .font(.system(size: 13.5))
                                    .foregroundColor(.white.opacity(0.9))
                                    .textSelection(.enabled)
                                if let summary = item.aiSummary, !summary.isEmpty {
                                    Text("AI: \(summary)")
                                        .font(.system(size: 12))
                                        .foregroundColor(ThemeColors.fgMutedDark)
                                        .padding(8)
                                        .background(ThemeColors.accentCyan.opacity(0.1), in: RoundedRectangle(cornerRadius: 8))
                                }
                            }
                        }

                        if !attachments.isEmpty {
                            GlassCard(cornerRadius: 14, padding: 14) {
                                VStack(alignment: .leading, spacing: 10) {
                                    HStack {
                                        Text("Attachments (\(attachments.count))")
                                            .font(.system(size: 13, weight: .semibold))
                                            .foregroundColor(.white)
                                        Spacer()
                                        if signedMedia.isEmpty {
                                            Button(isLoadingMedia ? "Loading..." : "Load Media") {
                                                Task {
                                                    isLoadingMedia = true
                                                    signedMedia = (try? await FeedbackService.shared.fetchSignedMediaUrls(feedbackId: item.id)) ?? []
                                                    isLoadingMedia = false
                                                }
                                            }
                                            .font(.system(size: 12, weight: .semibold))
                                            .foregroundColor(ThemeColors.accentCyan)
                                        }
                                    }

                                    ForEach(signedMedia) { media in
                                        if media.kind == "audio" {
                                            Button {
                                                toggleAudio(media)
                                            } label: {
                                                Label(
                                                    playingId == media.attachmentId ? "Stop Audio" : "Play Audio (\(Int(media.durationSec ?? 0))s)",
                                                    systemImage: playingId == media.attachmentId ? "stop.fill" : "play.fill"
                                                )
                                            }
                                            .buttonStyle(GlassButtonStyle(variant: .secondary, cornerRadius: 8))
                                        } else if let s = media.signedUrl, let url = URL(string: s) {
                                            AsyncImage(url: url) { phase in
                                                if case .success(let img) = phase {
                                                    img.resizable().scaledToFit().frame(maxHeight: 260).cornerRadius(10)
                                                } else {
                                                    ProgressView().tint(ThemeColors.accentCyan)
                                                }
                                            }
                                        }
                                    }
                                }
                            }
                        }

                        if let pretty = item.prettyDiagnosticsJson {
                            DisclosureGroup("Diagnostics JSON") {
                                Text(pretty)
                                    .font(.system(size: 10.5, design: .monospaced))
                                    .foregroundColor(ThemeColors.accentCyan)
                                    .frame(maxWidth: .infinity, alignment: .leading)
                            }
                            .padding(12)
                            .background(Color.white.opacity(0.06), in: RoundedRectangle(cornerRadius: 12))
                        }

                        GlassCard(cornerRadius: 14, padding: 14) {
                            VStack(alignment: .leading, spacing: 10) {
                                HStack {
                                    Picker("Status", selection: $editStatus) {
                                        ForEach(FeedbackStatus.allCases) { s in Text(s.displayName).tag(s) }
                                    }
                                    Picker("Severity", selection: $editSeverity) {
                                        ForEach(FeedbackSeverity.allCases) { s in Text(s.displayName).tag(s) }
                                    }
                                }
                                TextField("Private Admin Notes", text: $editAdminNotes, axis: .vertical)
                                    .lineLimit(2...5)
                                    .padding(8)
                                    .background(Color.black.opacity(0.25), in: RoundedRectangle(cornerRadius: 8))
                                TextField(item.isAnonymous ? "Anonymous (no replies)" : "Public Reply to User", text: $editPublicReply, axis: .vertical)
                                    .lineLimit(2...5)
                                    .padding(8)
                                    .background(Color.black.opacity(0.25), in: RoundedRectangle(cornerRadius: 8))
                                    .disabled(item.isAnonymous)

                                Button("Save Triage") {
                                    Task {
                                        if let updated = try? await FeedbackService.shared.updateFeedback(
                                            feedbackId: item.id,
                                            status: editStatus,
                                            severity: editSeverity,
                                            adminNotes: editAdminNotes,
                                            publicReply: item.isAnonymous ? nil : editPublicReply
                                        ) {
                                            detail = updated
                                            statusMsg = "Saved."
                                            onChanged()
                                        }
                                    }
                                }
                                .buttonStyle(GlassButtonStyle(variant: .primary, cornerRadius: 10))

                                Button("Promote to Feature Board") {
                                    showPromoteSheet = true
                                }
                                .buttonStyle(GlassButtonStyle(variant: .secondary, cornerRadius: 10))

                                Button(role: .destructive) {
                                    Task {
                                        try? await FeedbackService.shared.deleteMyFeedback(id: item.id)
                                        onChanged()
                                        dismiss()
                                    }
                                } label: {
                                    Text("Delete Permanently")
                                        .font(.system(size: 13, weight: .semibold))
                                        .foregroundColor(.red)
                                }
                            }
                        }
                    }
                    .padding(16)
                } else {
                    ProgressView().tint(ThemeColors.accentCyan).padding(.top, 80)
                }
            }
        }
        .navigationTitle("Inspect Feedback")
        .task {
            if let res = try? await FeedbackService.shared.fetchAdminDetail(feedbackId: feedbackId) {
                detail = res.item
                attachments = res.attachments
                editStatus = FeedbackStatus(rawValue: res.item.status) ?? .new
                editSeverity = FeedbackSeverity(rawValue: res.item.severity) ?? .medium
                editAdminNotes = res.item.adminNotes ?? ""
                editPublicReply = res.item.publicReply ?? ""
            }
        }
        .onDisappear {
            audioPlayer?.stop()
        }
        .sheet(isPresented: $showPromoteSheet) {
            if let detail {
                IOSPromoteProposalSheet(item: detail) { prop in
                    statusMsg = "Promoted: \(prop.title)"
                    onChanged()
                }
            }
        }
    }

    private func toggleAudio(_ media: AdminSignedMediaItem) {
        if playingId == media.attachmentId {
            audioPlayer?.stop()
            playingId = nil
            return
        }
        guard let s = media.signedUrl, let url = URL(string: s) else { return }
        Task {
            if let (data, _) = try? await URLSession.shared.data(from: url),
               let p = try? AVAudioPlayer(data: data) {
                try? AVAudioSession.sharedInstance().setCategory(.playback, mode: .default)
                try? AVAudioSession.sharedInstance().setActive(true)
                p.play()
                audioPlayer = p
                playingId = media.attachmentId
            }
        }
    }
}

private struct IOSFeedbackDigestSheet: View {
    @Environment(\.dismiss) private var dismiss
    @ObservedObject private var feedbackService = FeedbackService.shared

    var body: some View {
        NavigationStack {
            ScrollView {
                VStack(alignment: .leading, spacing: 12) {
                    if !feedbackService.isGeminiConfigured {
                        Text("Using deterministic clustering fallback (GEMINI_API_KEY pending in Supabase Secrets).")
                            .font(.system(size: 11.5))
                            .foregroundColor(ThemeColors.warning)
                            .padding(10)
                            .background(ThemeColors.warning.opacity(0.12), in: RoundedRectangle(cornerRadius: 8))
                    }
                    if feedbackService.isGeneratingDigest {
                        ProgressView("Generating digest...").tint(ThemeColors.accentCyan)
                    } else if let digest = feedbackService.adminDigest {
                        Text(digest.executiveSummary)
                            .font(.system(size: 13.5, weight: .medium))
                            .foregroundColor(.white)
                        ForEach(digest.themes) { theme in
                            GlassCard(cornerRadius: 12, padding: 12) {
                                VStack(alignment: .leading, spacing: 4) {
                                    Text("\(theme.clusterTitle) (\(theme.count))")
                                        .font(.system(size: 13, weight: .bold))
                                        .foregroundColor(ThemeColors.accentCyan)
                                    Text(theme.recommendation)
                                        .font(.system(size: 12))
                                        .foregroundColor(.white.opacity(0.85))
                                }
                            }
                        }
                    }
                }
                .padding(16)
            }
            .background(ThemeColors.bgStop0.ignoresSafeArea())
            .navigationTitle("AI Digest")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) { Button("Done") { dismiss() } }
                if let digest = feedbackService.adminDigest {
                    ToolbarItem(placement: .primaryAction) {
                        ShareLink(item: digest.markdownReport) {
                            Image(systemName: "square.and.arrow.up")
                        }
                    }
                }
            }
        }
    }
}

private struct IOSPromoteProposalSheet: View {
    @Environment(\.dismiss) private var dismiss
    let item: AdminFeedbackDetailItem
    let onPromoted: (FeatureProposal) -> Void

    @State private var title: String
    @State private var description: String
    @State private var module: FeedbackModule
    @State private var status: ProposalStatus = .planned
    @State private var forceManual: Bool

    init(item: AdminFeedbackDetailItem, onPromoted: @escaping (FeatureProposal) -> Void) {
        self.item = item
        self.onPromoted = onPromoted
        self._title = State(initialValue: item.title.isEmpty ? "Community Idea" : item.title)
        self._description = State(initialValue: item.aiSummary ?? item.body)
        self._module = State(initialValue: FeedbackModule(rawValue: item.module) ?? .other)
        self._forceManual = State(initialValue: !item.allowPublicPromotion)
    }

    var body: some View {
        NavigationStack {
            Form {
                if !item.allowPublicPromotion {
                    Text("Submitter did not opt in to public promotion. Ensure text is completely PII-free.")
                        .font(.caption)
                        .foregroundColor(.orange)
                }
                TextField("Title", text: $title)
                TextField("Description", text: $description, axis: .vertical).lineLimit(3...6)
                Picker("Module", selection: $module) {
                    ForEach(FeedbackModule.allCases) { m in Text(m.displayName).tag(m) }
                }
                Picker("Status", selection: $status) {
                    ForEach(ProposalStatus.allCases) { s in Text(s.displayName).tag(s) }
                }
            }
            .navigationTitle("Promote to Board")
            .toolbar {
                ToolbarItem(placement: .cancellationAction) { Button("Cancel") { dismiss() } }
                ToolbarItem(placement: .confirmationAction) {
                    Button("Publish") {
                        Task {
                            if let created = try? await FeedbackService.shared.promoteToProposal(
                                feedbackId: item.id,
                                title: title,
                                description: description,
                                module: module,
                                status: status,
                                forceCleanManual: forceManual
                            ) {
                                onPromoted(created)
                                dismiss()
                            }
                        }
                    }
                }
            }
        }
    }
}
