import SwiftUI
import AppKit
import AVFoundation
import DailyCore

private enum AdminConsoleTab: String, CaseIterable, Identifiable {
    case inbox = "Inbox"
    case proposals = "Proposals"
    var id: String { rawValue }
}

public struct FeedbackAdminConsoleView: View {
    @Environment(\.dismiss) private var dismiss
    @ObservedObject private var feedbackService = FeedbackService.shared

    @State private var activeTab: AdminConsoleTab = .inbox
    @State private var filterStatus: String = "all"
    @State private var filterKind: String = "all"
    @State private var filterModule: String = "all"
    @State private var filterPlatform: String = "all"
    @State private var searchQuery: String = ""

    @State private var selectedItemId: String? = nil
    @State private var detail: AdminFeedbackDetailItem? = nil
    @State private var detailAttachments: [AdminFeedbackAttachment] = []
    @State private var signedMedia: [AdminSignedMediaItem] = []
    @State private var isLoadingDetail: Bool = false
    @State private var isLoadingMedia: Bool = false

    // Editable triage fields
    @State private var editStatus: FeedbackStatus = .new
    @State private var editSeverity: FeedbackSeverity = .medium
    @State private var editAdminNotes: String = ""
    @State private var editPublicReply: String = ""
    @State private var isSavingTriage: Bool = false
    @State private var isRetriaging: Bool = false
    @State private var statusToast: String? = nil

    // Modals & Audio player
    @State private var showDigestSheet: Bool = false
    @State private var showPromoteSheet: Bool = false
    @State private var isTouchIdOn: Bool = false
    @State private var audioPlayer: AVAudioPlayer? = nil
    @State private var playingMediaId: String? = nil

    public init() {}

    public var body: some View {
        ZStack {
            LinearGradient(
                colors: [ThemeColors.bgStop0, ThemeColors.bgStop1, ThemeColors.bgStop2],
                startPoint: .topLeading,
                endPoint: .bottomTrailing
            )
            .ignoresSafeArea()

            VStack(spacing: 0) {
                topToolbar
                Divider().background(Color.white.opacity(0.12))

                if let toast = statusToast {
                    HStack {
                        Image(systemName: "info.circle.fill")
                            .foregroundColor(ThemeColors.accentCyan)
                        Text(toast)
                            .font(.system(size: 12, weight: .medium))
                            .foregroundColor(.white)
                        Spacer()
                    }
                    .padding(.horizontal, 18)
                    .padding(.vertical, 7)
                    .background(ThemeColors.accentCyan.opacity(0.15))
                }

                if activeTab == .inbox {
                    inboxSplitView
                } else {
                    proposalsManagementView
                }
            }
        }
        .frame(minWidth: 960, idealWidth: 1140, maxWidth: 1380, minHeight: 680, idealHeight: 800)
        .task {
            isTouchIdOn = feedbackService.requireAdminBiometrics
            await feedbackService.fetchAdminInbox()
            if selectedItemId == nil, let first = feedbackService.adminInbox.first {
                await selectItem(first.id)
            }
        }
        .onDisappear {
            stopAudio()
            feedbackService.lockAdmin()
        }
        .sheet(isPresented: $showDigestSheet) {
            MacFeedbackDigestSheet()
        }
        .sheet(isPresented: $showPromoteSheet) {
            if let detail {
                MacPromoteProposalSheet(item: detail) { created in
                    statusToast = "Promoted to Feature Board: \(created.title)"
                    Task { await refreshInbox() }
                }
            }
        }
    }

    // MARK: - Top Toolbar

    private var topToolbar: some View {
        VStack(spacing: 10) {
            HStack(spacing: 10) {
                HStack(spacing: 8) {
                    Image(systemName: "tray.2.fill")
                        .font(.system(size: 16, weight: .bold))
                        .foregroundColor(ThemeColors.accentCyan)
                    Text("Feedback Hub · Admin")
                        .font(.system(size: 15, weight: .bold, design: .rounded))
                        .foregroundColor(.white)
                        .lineLimit(1)
                        .fixedSize()
                    HStack(spacing: 4) {
                        Image(systemName: feedbackService.isGeminiConfigured ? "sparkles" : "cpu")
                            .font(.system(size: 10, weight: .bold))
                        Text(feedbackService.isGeminiConfigured ? "Gemini 3.5" : "Deterministic")
                            .font(.system(size: 10.5, weight: .bold))
                            .lineLimit(1)
                            .fixedSize()
                    }
                    .foregroundColor(feedbackService.isGeminiConfigured ? ThemeColors.success : ThemeColors.warning)
                    .padding(.horizontal, 8)
                    .padding(.vertical, 3)
                    .background((feedbackService.isGeminiConfigured ? ThemeColors.success : ThemeColors.warning).opacity(0.14), in: Capsule())
                    .help(feedbackService.isGeminiConfigured ? "Gemini 3.5 Flash Lite Active" : "Deterministic fallback (GEMINI_API_KEY not configured)")
                }

                Spacer()

                Picker("", selection: $activeTab) {
                    ForEach(AdminConsoleTab.allCases) { tab in
                        Text(tab.rawValue).tag(tab)
                    }
                }
                .labelsHidden()
                .pickerStyle(.segmented)
                .frame(width: 184)
                .onChange(of: activeTab) { _, newTab in
                    if newTab == .proposals {
                        Task { await feedbackService.fetchProposals(forceRefresh: true) }
                    }
                }

                Button {
                    showDigestSheet = true
                    Task { await feedbackService.generateAIDigest() }
                } label: {
                    HStack(spacing: 5) {
                        Image(systemName: "sparkles")
                        Text("AI Digest")
                            .lineLimit(1)
                    }
                    .font(.system(size: 12, weight: .semibold))
                    .foregroundColor(.white)
                    .fixedSize()
                    .padding(.horizontal, 10)
                    .padding(.vertical, 6)
                    .background(
                        RoundedRectangle(cornerRadius: 8, style: .continuous)
                            .fill(Color.white.opacity(0.08))
                            .overlay(RoundedRectangle(cornerRadius: 8, style: .continuous).strokeBorder(Color.white.opacity(0.16), lineWidth: 1))
                    )
                }
                .buttonStyle(.plain)

                Button {
                    Task { await refreshInbox() }
                } label: {
                    Image(systemName: "arrow.clockwise")
                        .font(.system(size: 12, weight: .semibold))
                        .foregroundColor(ThemeColors.accentCyan)
                        .padding(7)
                        .background(
                            RoundedRectangle(cornerRadius: 8, style: .continuous)
                                .fill(Color.white.opacity(0.08))
                                .overlay(RoundedRectangle(cornerRadius: 8, style: .continuous).strokeBorder(Color.white.opacity(0.16), lineWidth: 1))
                        )
                }
                .buttonStyle(.plain)
                .help("Refresh Inbox")

                Button {
                    feedbackService.lockAdmin()
                    dismiss()
                } label: {
                    Text("Done")
                        .font(.system(size: 12, weight: .semibold))
                        .foregroundColor(.white)
                        .lineLimit(1)
                        .fixedSize()
                        .padding(.horizontal, 14)
                        .padding(.vertical, 6)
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
            }

            HStack(spacing: 8) {
                toolbarKpiBadge(icon: "tray.fill", text: "\(feedbackService.adminNewCount) New", color: ThemeColors.accentCyan)
                toolbarKpiBadge(icon: "exclamationmark.triangle.fill", text: "\(feedbackService.adminCriticalCount) Crit", color: .red)
                toolbarKpiBadge(icon: "tray.2", text: "\(feedbackService.adminTotalCount) Total", color: .white.opacity(0.88))

                Spacer()

                if feedbackService.canUseBiometrics {
                    Toggle(isOn: Binding(
                        get: { isTouchIdOn },
                        set: { newVal in
                            Task {
                                let ok = await feedbackService.setRequireBiometrics(newVal)
                                isTouchIdOn = ok ? newVal : feedbackService.requireAdminBiometrics
                            }
                        }
                    )) {
                        Label(feedbackService.biometryTypeString, systemImage: "touchid")
                            .font(.system(size: 11.5, weight: .medium))
                            .lineLimit(1)
                            .fixedSize()
                    }
                    .toggleStyle(.checkbox)
                }

                Button {
                    Task {
                        do {
                            let res = try await feedbackService.sweepExpiredMedia()
                            statusToast = "Swept \(res.purgedAttachments) expired attachment(s), removed \(res.removedObjects) object(s)."
                        } catch {
                            statusToast = "Sweep failed: \(error.localizedDescription)"
                        }
                    }
                } label: {
                    HStack(spacing: 5) {
                        Image(systemName: "trash.slash")
                        Text("Sweep Media")
                            .lineLimit(1)
                    }
                    .font(.system(size: 11.5, weight: .semibold))
                    .foregroundColor(ThemeColors.fgMutedDark)
                    .fixedSize()
                    .padding(.horizontal, 10)
                    .padding(.vertical, 5)
                    .background(
                        RoundedRectangle(cornerRadius: 8, style: .continuous)
                            .fill(Color.white.opacity(0.06))
                            .overlay(RoundedRectangle(cornerRadius: 8, style: .continuous).strokeBorder(Color.white.opacity(0.12), lineWidth: 1))
                    )
                }
                .buttonStyle(.plain)
            }
        }
        .padding(.horizontal, 18)
        .padding(.vertical, 10)
    }

    private func toolbarKpiBadge(icon: String, text: String, color: Color) -> some View {
        HStack(spacing: 5) {
            Image(systemName: icon)
                .font(.system(size: 10, weight: .bold))
            Text(text)
                .font(.system(size: 11, weight: .bold, design: .monospaced))
                .lineLimit(1)
                .fixedSize()
        }
        .foregroundColor(color)
        .padding(.horizontal, 9)
        .padding(.vertical, 4)
        .background(
            Capsule()
                .fill(color.opacity(0.10))
                .overlay(Capsule().strokeBorder(color.opacity(0.24), lineWidth: 1))
        )
    }

    // MARK: - Split View (Inbox + Detail)

    private var inboxSplitView: some View {
        VStack(spacing: 0) {
            filterBar
            Divider().background(Color.white.opacity(0.08))

            HSplitView {
                inboxListPane
                    .frame(minWidth: 340, idealWidth: 400, maxWidth: 480)
                detailInspectorPane
                    .frame(minWidth: 520, maxWidth: .infinity, maxHeight: .infinity)
            }
        }
    }

    private var filterBar: some View {
        HStack(spacing: 10) {
            TextField("Search title, body, summary...", text: $searchQuery)
                .textFieldStyle(.plain)
                .font(.system(size: 12.5))
                .padding(.horizontal, 10)
                .padding(.vertical, 6)
                .background(Color.white.opacity(0.06), in: RoundedRectangle(cornerRadius: 8))
                .frame(maxWidth: 240)
                .onSubmit { Task { await refreshInbox() } }

            Picker("", selection: $filterStatus) {
                Text("All Status").tag("all")
                ForEach(FeedbackStatus.allCases) { s in Text(s.displayName).tag(s.rawValue) }
            }
            .labelsHidden()
            .frame(width: 125)

            Picker("", selection: $filterKind) {
                Text("All Kinds").tag("all")
                ForEach(FeedbackKind.allCases) { k in Text(k.displayName).tag(k.rawValue) }
            }
            .labelsHidden()
            .frame(width: 115)

            Picker("", selection: $filterModule) {
                Text("All Modules").tag("all")
                ForEach(FeedbackModule.allCases) { m in Text(m.displayName).tag(m.rawValue) }
            }
            .labelsHidden()
            .frame(width: 135)

            Picker("", selection: $filterPlatform) {
                Text("All Platforms").tag("all")
                ForEach(FeedbackPlatform.allCases) { p in Text(p.displayName).tag(p.rawValue) }
            }
            .labelsHidden()
            .frame(width: 125)

            Spacer()

            Button {
                Task { await refreshInbox() }
            } label: {
                Text("Apply")
                    .font(.system(size: 12, weight: .semibold))
                    .foregroundColor(.white)
                    .padding(.horizontal, 12)
                    .padding(.vertical, 6)
                    .background(
                        RoundedRectangle(cornerRadius: 8, style: .continuous)
                            .fill(Color.white.opacity(0.08))
                            .overlay(RoundedRectangle(cornerRadius: 8, style: .continuous).strokeBorder(Color.white.opacity(0.16), lineWidth: 1))
                    )
            }
            .buttonStyle(.plain)
        }
        .padding(.horizontal, 18)
        .padding(.vertical, 9)
        .onChange(of: filterStatus) { _, _ in Task { await refreshInbox() } }
        .onChange(of: filterKind) { _, _ in Task { await refreshInbox() } }
        .onChange(of: filterModule) { _, _ in Task { await refreshInbox() } }
        .onChange(of: filterPlatform) { _, _ in Task { await refreshInbox() } }
    }

    private var inboxListPane: some View {
        ScrollView {
            LazyVStack(spacing: 8) {
                if feedbackService.isLoadingAdminInbox && feedbackService.adminInbox.isEmpty {
                    ProgressView().tint(ThemeColors.accentCyan).padding(.top, 60)
                } else if feedbackService.adminInbox.isEmpty {
                    Text("No feedback matches current filters.")
                        .font(.system(size: 13))
                        .foregroundColor(ThemeColors.fgMutedDark)
                        .padding(.top, 60)
                } else {
                    ForEach(feedbackService.adminInbox) { item in
                        Button {
                            Task { await selectItem(item.id) }
                        } label: {
                            VStack(alignment: .leading, spacing: 6) {
                                HStack(spacing: 6) {
                                    severityDot(item.feedbackSeverity)
                                    Text(item.feedbackKind.displayName.uppercased())
                                        .font(.system(size: 10, weight: .bold))
                                        .foregroundColor(ThemeColors.accentCyan)
                                    Text("· \(item.feedbackModule.displayName)")
                                        .font(.system(size: 10.5))
                                        .foregroundColor(ThemeColors.fgMutedDark)
                                    Spacer()
                                    Text(item.platform.uppercased())
                                        .font(.system(size: 9.5, weight: .bold, design: .monospaced))
                                        .foregroundColor(.white.opacity(0.75))
                                        .padding(.horizontal, 5)
                                        .padding(.vertical, 2)
                                        .background(Color.white.opacity(0.08), in: RoundedRectangle(cornerRadius: 4))
                                }

                                Text(item.title.isEmpty ? item.body : item.title)
                                    .font(.system(size: 13, weight: .semibold))
                                    .foregroundColor(.white)
                                    .lineLimit(1)

                                Text(item.aiSummary ?? item.body)
                                    .font(.system(size: 11.5))
                                    .foregroundColor(ThemeColors.fgMutedDark)
                                    .lineLimit(2)

                                HStack(spacing: 8) {
                                    Text(item.feedbackStatus.displayName)
                                        .font(.system(size: 10, weight: .bold))
                                        .foregroundColor(ThemeColors.accentBlue)
                                    if (item.attachmentCount ?? 0) > 0 {
                                        Label("\(item.attachmentCount ?? 0)", systemImage: item.hasAudio == true ? "waveform" : "photo")
                                            .font(.system(size: 10))
                                            .foregroundColor(ThemeColors.fgMutedDark)
                                    }
                                    Spacer()
                                    Text(item.isAnonymous ? "Anon" : "Identified")
                                        .font(.system(size: 10))
                                        .foregroundColor(ThemeColors.fgMutedDark)
                                }
                            }
                            .padding(11)
                            .frame(maxWidth: .infinity, alignment: .leading)
                            .background(
                                RoundedRectangle(cornerRadius: 12)
                                    .fill(selectedItemId == item.id ? ThemeColors.accentCyan.opacity(0.18) : Color.white.opacity(0.04))
                                    .overlay(
                                        RoundedRectangle(cornerRadius: 12)
                                            .strokeBorder(selectedItemId == item.id ? ThemeColors.accentCyan.opacity(0.55) : Color.white.opacity(0.08), lineWidth: 1)
                                    )
                            )
                        }
                        .buttonStyle(.plain)
                    }
                }
            }
            .padding(12)
        }
    }

    private var detailInspectorPane: some View {
        ScrollView {
            if isLoadingDetail {
                ProgressView().tint(ThemeColors.accentCyan)
                    .frame(maxWidth: .infinity, minHeight: 240)
            } else if let item = detail {
                VStack(alignment: .leading, spacing: 16) {
                    // Header & metadata
                    GlassCard(cornerRadius: 14, padding: 14) {
                        VStack(alignment: .leading, spacing: 8) {
                            HStack {
                                Label(item.kind.uppercased(), systemImage: "tag.fill")
                                    .font(.system(size: 11, weight: .bold))
                                    .foregroundColor(ThemeColors.accentCyan)
                                Text("· \(item.module) · \(item.platform) \(item.appVersion) · OS \(item.osVersion)")
                                    .font(.system(size: 11, design: .monospaced))
                                    .foregroundColor(ThemeColors.fgMutedDark)
                                Spacer()
                                Text(item.isAnonymous ? "Anonymous" : "User: \(item.userId?.prefix(8) ?? "-")")
                                    .font(.system(size: 11, design: .monospaced))
                                    .foregroundColor(ThemeColors.fgMutedDark)
                            }

                            Text(item.title.isEmpty ? "Feedback" : item.title)
                                .font(.system(size: 17, weight: .bold))
                                .foregroundColor(.white)

                            Text(item.body)
                                .font(.system(size: 13.5))
                                .foregroundColor(.white.opacity(0.92))
                                .textSelection(.enabled)

                            VStack(alignment: .leading, spacing: 6) {
                                HStack {
                                    Text("AI Triage Summary (\(item.aiSentiment ?? "neutral"))")
                                        .font(.system(size: 11, weight: .bold))
                                        .foregroundColor(ThemeColors.accentCyan)
                                    Spacer()
                                    Button {
                                        Task { await retriage(itemId: item.id) }
                                    } label: {
                                        HStack(spacing: 4) {
                                            if isRetriaging {
                                                ProgressView().scaleEffect(0.55)
                                            } else {
                                                Image(systemName: "sparkles")
                                            }
                                            Text(isRetriaging ? "Analyzing..." : "Re-analyze AI")
                                                .lineLimit(1)
                                        }
                                        .font(.system(size: 10.5, weight: .semibold))
                                        .foregroundColor(ThemeColors.accentCyan)
                                        .padding(.horizontal, 8)
                                        .padding(.vertical, 3)
                                        .background(ThemeColors.accentCyan.opacity(0.14), in: Capsule())
                                    }
                                    .buttonStyle(.plain)
                                    .disabled(isRetriaging)
                                }
                                if let summary = item.aiSummary, !summary.isEmpty {
                                    Text(summary)
                                        .font(.system(size: 12))
                                        .foregroundColor(.white.opacity(0.85))
                                } else {
                                    Text("No AI triage summary yet.")
                                        .font(.system(size: 12))
                                        .foregroundColor(ThemeColors.fgMutedDark)
                                }
                                if let tags = item.aiTags, !tags.isEmpty {
                                    HStack(spacing: 6) {
                                        ForEach(tags, id: \.self) { tag in
                                            Text("#\(tag)")
                                                .font(.system(size: 10.5, design: .monospaced))
                                                .foregroundColor(ThemeColors.accentCyan)
                                                .padding(.horizontal, 6)
                                                .padding(.vertical, 2)
                                                .background(ThemeColors.accentCyan.opacity(0.12), in: Capsule())
                                        }
                                    }
                                }
                            }
                            .padding(10)
                            .frame(maxWidth: .infinity, alignment: .leading)
                            .background(ThemeColors.accentCyan.opacity(0.08), in: RoundedRectangle(cornerRadius: 10))
                        }
                    }

                    // Lazy Attachments Card
                    if !detailAttachments.isEmpty {
                        GlassCard(cornerRadius: 14, padding: 14) {
                            VStack(alignment: .leading, spacing: 10) {
                                HStack {
                                    Label("Attachments (\(detailAttachments.count))", systemImage: "paperclip")
                                        .font(.system(size: 13, weight: .semibold))
                                        .foregroundColor(.white)
                                    Spacer()
                                    if signedMedia.isEmpty {
                                        Button {
                                            Task { await loadLazyMedia(for: item.id) }
                                        } label: {
                                            HStack(spacing: 5) {
                                                if isLoadingMedia { ProgressView().scaleEffect(0.65) }
                                                Text(isLoadingMedia ? "Loading..." : "Load Attachments (Lazy)")
                                                    .lineLimit(1)
                                            }
                                            .font(.system(size: 12, weight: .semibold))
                                            .foregroundColor(ThemeColors.accentCyan)
                                            .padding(.horizontal, 10)
                                            .padding(.vertical, 6)
                                            .background(
                                                RoundedRectangle(cornerRadius: 8, style: .continuous)
                                                    .fill(ThemeColors.accentCyan.opacity(0.12))
                                                    .overlay(RoundedRectangle(cornerRadius: 8, style: .continuous).strokeBorder(ThemeColors.accentCyan.opacity(0.32), lineWidth: 1))
                                            )
                                        }
                                        .buttonStyle(.plain)
                                    }
                                }

                                if signedMedia.isEmpty {
                                    ForEach(detailAttachments) { att in
                                        Text("• \(att.kind.uppercased()) · \(att.mimeType) · \(att.sizeBytes / 1024) KB\(att.purgedAt != nil ? " (Expired & Purged)" : "")")
                                            .font(.system(size: 11.5, design: .monospaced))
                                            .foregroundColor(ThemeColors.fgMutedDark)
                                    }
                                } else {
                                    ForEach(signedMedia) { media in
                                        if media.kind == "audio" {
                                            HStack {
                                                Button {
                                                    toggleMediaAudio(media)
                                                } label: {
                                                    HStack(spacing: 5) {
                                                        Image(systemName: playingMediaId == media.attachmentId ? "stop.fill" : "play.fill")
                                                        Text(playingMediaId == media.attachmentId ? "Stop Audio" : "Play Audio (\(Int(media.durationSec ?? 0))s · \(media.sizeBytes / 1024) KB)")
                                                            .lineLimit(1)
                                                    }
                                                    .font(.system(size: 12, weight: .semibold))
                                                    .foregroundColor(.white)
                                                    .padding(.horizontal, 10)
                                                    .padding(.vertical, 6)
                                                    .background(
                                                        RoundedRectangle(cornerRadius: 8, style: .continuous)
                                                            .fill(Color.white.opacity(0.08))
                                                            .overlay(RoundedRectangle(cornerRadius: 8, style: .continuous).strokeBorder(Color.white.opacity(0.16), lineWidth: 1))
                                                    )
                                                }
                                                .buttonStyle(.plain)
                                                Spacer()
                                            }
                                        } else if let urlStr = media.signedUrl, let url = URL(string: urlStr) {
                                            AsyncImage(url: url) { phase in
                                                switch phase {
                                                case .success(let image):
                                                    image
                                                        .resizable()
                                                        .scaledToFit()
                                                        .frame(maxHeight: 280)
                                                        .cornerRadius(10)
                                                case .failure:
                                                    Text("Failed to load signed image")
                                                        .font(.system(size: 11))
                                                        .foregroundColor(.red)
                                                default:
                                                    ProgressView().tint(ThemeColors.accentCyan)
                                                }
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }

                    // Sanitized Diagnostics JSON
                    if let pretty = item.prettyDiagnosticsJson {
                        DisclosureGroup("Sanitized Diagnostics JSON") {
                            ScrollView {
                                Text(pretty)
                                    .font(.system(size: 11, design: .monospaced))
                                    .foregroundColor(ThemeColors.accentCyan)
                                    .textSelection(.enabled)
                                    .frame(maxWidth: .infinity, alignment: .leading)
                                    .padding(10)
                            }
                            .frame(maxHeight: 200)
                            .background(Color.black.opacity(0.35), in: RoundedRectangle(cornerRadius: 8))
                        }
                        .padding(14)
                        .background(Color.white.opacity(0.05), in: RoundedRectangle(cornerRadius: 14))
                    }

                    // Triage & Reply Form
                    GlassCard(cornerRadius: 14, padding: 14) {
                        VStack(alignment: .leading, spacing: 12) {
                            Text("Triage, Notes & User Reply")
                                .font(.system(size: 13, weight: .semibold))
                                .foregroundColor(.white)

                            HStack(spacing: 16) {
                                Picker("Status", selection: $editStatus) {
                                    ForEach(FeedbackStatus.allCases) { s in Text(s.displayName).tag(s) }
                                }
                                Picker("Severity", selection: $editSeverity) {
                                    ForEach(FeedbackSeverity.allCases) { s in Text(s.displayName).tag(s) }
                                }
                            }

                            VStack(alignment: .leading, spacing: 4) {
                                Text("Private Admin Notes (never visible to users)")
                                    .font(.system(size: 11.5, weight: .medium))
                                    .foregroundColor(ThemeColors.fgMutedDark)
                                TextEditor(text: $editAdminNotes)
                                    .font(.system(size: 12.5))
                                    .scrollContentBackground(.hidden)
                                    .frame(height: 64)
                                    .padding(6)
                                    .background(Color.black.opacity(0.25), in: RoundedRectangle(cornerRadius: 8))
                            }

                            VStack(alignment: .leading, spacing: 4) {
                                Text(item.isAnonymous ? "Public Reply (disabled for anonymous submissions)" : "Public Reply (visible in user's My Feedback)")
                                    .font(.system(size: 11.5, weight: .medium))
                                    .foregroundColor(ThemeColors.fgMutedDark)
                                TextEditor(text: $editPublicReply)
                                    .font(.system(size: 12.5))
                                    .scrollContentBackground(.hidden)
                                    .frame(height: 64)
                                    .padding(6)
                                    .background(Color.black.opacity(0.25), in: RoundedRectangle(cornerRadius: 8))
                                    .disabled(item.isAnonymous)
                            }

                            HStack(spacing: 10) {
                                Button {
                                    Task { await saveTriage(for: item) }
                                } label: {
                                    Text(isSavingTriage ? "Saving..." : "Save Triage")
                                        .font(.system(size: 12.5, weight: .semibold))
                                        .foregroundColor(.white)
                                        .lineLimit(1)
                                        .padding(.horizontal, 16)
                                        .padding(.vertical, 8)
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
                                .disabled(isSavingTriage)

                                Button {
                                    showPromoteSheet = true
                                } label: {
                                    HStack(spacing: 5) {
                                        Image(systemName: "arrow.up.forward.square")
                                        Text("Promote to Feature Board")
                                            .lineLimit(1)
                                    }
                                    .font(.system(size: 12, weight: .semibold))
                                    .foregroundColor(.white)
                                    .padding(.horizontal, 12)
                                    .padding(.vertical, 8)
                                    .background(
                                        RoundedRectangle(cornerRadius: 8, style: .continuous)
                                            .fill(Color.white.opacity(0.08))
                                            .overlay(RoundedRectangle(cornerRadius: 8, style: .continuous).strokeBorder(Color.white.opacity(0.16), lineWidth: 1))
                                    )
                                }
                                .buttonStyle(.plain)

                                Spacer()

                                Button(role: .destructive) {
                                    Task {
                                        try? await feedbackService.deleteMyFeedback(id: item.id)
                                        detail = nil
                                        selectedItemId = nil
                                        statusToast = "Feedback and Storage attachments permanently deleted."
                                        await refreshInbox()
                                    }
                                } label: {
                                    Label("Delete", systemImage: "trash")
                                        .font(.system(size: 12, weight: .semibold))
                                        .foregroundColor(.red)
                                }
                                .buttonStyle(.plain)
                            }
                        }
                    }
                }
                .padding(18)
            } else {
                Text("Select a feedback item on the left to inspect.")
                    .font(.system(size: 13))
                    .foregroundColor(ThemeColors.fgMutedDark)
                    .frame(maxWidth: .infinity, minHeight: 300)
            }
        }
    }

    // MARK: - Proposals Tab

    private var proposalsManagementView: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 12) {
                ForEach(feedbackService.proposals) { prop in
                    GlassCard(cornerRadius: 14, padding: 14) {
                        HStack(spacing: 14) {
                            VStack {
                                Text("\(prop.voteCount)")
                                    .font(.system(size: 16, weight: .bold, design: .rounded))
                                    .foregroundColor(ThemeColors.accentCyan)
                                Text("votes")
                                    .font(.system(size: 10))
                                    .foregroundColor(ThemeColors.fgMutedDark)
                            }
                            .frame(width: 48)

                            VStack(alignment: .leading, spacing: 4) {
                                Text(prop.title)
                                    .font(.system(size: 14, weight: .semibold))
                                    .foregroundColor(.white)
                                Text(prop.description)
                                    .font(.system(size: 12))
                                    .foregroundColor(ThemeColors.fgMutedDark)
                                    .lineLimit(2)
                            }

                            Spacer()

                            Menu(prop.proposalStatus.displayName) {
                                ForEach(ProposalStatus.allCases) { st in
                                    Button(st.displayName) {
                                        Task {
                                            try? await feedbackService.updateProposalStatus(proposalId: prop.id, status: st)
                                        }
                                    }
                                }
                            }
                            .frame(width: 140)
                        }
                    }
                }
            }
            .padding(20)
        }
    }

    // MARK: - Helpers

    private func severityDot(_ sev: FeedbackSeverity) -> some View {
        let color: Color = switch sev {
        case .critical: .red
        case .high: .orange
        case .medium: ThemeColors.accentCyan
        case .low: ThemeColors.fgMutedDark
        }
        return Circle().fill(color).frame(width: 8, height: 8)
    }

    private func refreshInbox() async {
        await feedbackService.fetchAdminInbox(
            status: filterStatus,
            kind: filterKind,
            module: filterModule,
            platform: filterPlatform,
            search: searchQuery
        )
    }

    private func selectItem(_ id: String) async {
        selectedItemId = id
        signedMedia = []
        stopAudio()
        isLoadingDetail = true
        defer { isLoadingDetail = false }

        do {
            let res = try await feedbackService.fetchAdminDetail(feedbackId: id)
            detail = res.item
            detailAttachments = res.attachments
            editStatus = FeedbackStatus(rawValue: res.item.status) ?? .new
            editSeverity = FeedbackSeverity(rawValue: res.item.severity) ?? .medium
            editAdminNotes = res.item.adminNotes ?? ""
            editPublicReply = res.item.publicReply ?? ""
        } catch {
            statusToast = "Failed to load detail: \(error.localizedDescription)"
        }
    }

    private func loadLazyMedia(for feedbackId: String) async {
        isLoadingMedia = true
        defer { isLoadingMedia = false }
        do {
            signedMedia = try await feedbackService.fetchSignedMediaUrls(feedbackId: feedbackId)
        } catch {
            statusToast = "Media fetch failed: \(error.localizedDescription)"
        }
    }

    private func saveTriage(for item: AdminFeedbackDetailItem) async {
        isSavingTriage = true
        defer { isSavingTriage = false }
        do {
            let updated = try await feedbackService.updateFeedback(
                feedbackId: item.id,
                status: editStatus,
                severity: editSeverity,
                adminNotes: editAdminNotes,
                publicReply: item.isAnonymous ? nil : editPublicReply
            )
            detail = updated
            statusToast = "Saved triage changes."
            await refreshInbox()
        } catch {
            statusToast = "Save failed: \(error.localizedDescription)"
        }
    }

    private func retriage(itemId: String) async {
        isRetriaging = true
        defer { isRetriaging = false }
        do {
            let res = try await feedbackService.retriageFeedback(feedbackId: itemId)
            if let updated = res.item {
                detail = updated
                statusToast = res.aiEngine == "gemini"
                    ? "AI triage updated via Gemini 3.5."
                    : "Retriaged with deterministic fallback."
                await refreshInbox()
            } else {
                statusToast = res.error ?? "Gemini call returned no structured output."
            }
        } catch {
            statusToast = "AI re-analyze failed: \(error.localizedDescription)"
        }
    }

    private func toggleMediaAudio(_ media: AdminSignedMediaItem) {
        if playingMediaId == media.attachmentId {
            stopAudio()
            return
        }
        guard let urlStr = media.signedUrl, let url = URL(string: urlStr) else { return }
        Task {
            do {
                let (data, _) = try await URLSession.shared.data(from: url)
                let player = try AVAudioPlayer(data: data)
                player.play()
                audioPlayer = player
                playingMediaId = media.attachmentId
            } catch {
                statusToast = "Audio playback failed: \(error.localizedDescription)"
            }
        }
    }

    private func stopAudio() {
        audioPlayer?.stop()
        audioPlayer = nil
        playingMediaId = nil
    }
}

// MARK: - AI Digest & Promote Sheets

private struct MacFeedbackDigestSheet: View {
    @Environment(\.dismiss) private var dismiss
    @ObservedObject private var feedbackService = FeedbackService.shared

    var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            HStack {
                Label("AI Feedback Digest & Theme Discovery", systemImage: "sparkles")
                    .font(.system(size: 16, weight: .bold))
                    .foregroundColor(.white)
                Spacer()
                if let digest = feedbackService.adminDigest {
                    Button {
                        NSPasteboard.general.clearContents()
                        NSPasteboard.general.setString(digest.markdownReport, forType: .string)
                    } label: {
                        Text("Copy Markdown")
                            .font(.system(size: 12, weight: .semibold))
                            .foregroundColor(.white)
                            .padding(.horizontal, 12)
                            .padding(.vertical, 6)
                            .background(
                                RoundedRectangle(cornerRadius: 8, style: .continuous)
                                    .fill(Color.white.opacity(0.08))
                                    .overlay(RoundedRectangle(cornerRadius: 8, style: .continuous).strokeBorder(Color.white.opacity(0.16), lineWidth: 1))
                            )
                    }
                    .buttonStyle(.plain)
                }
                Button("Close") { dismiss() }
            }

            if !feedbackService.isGeminiConfigured {
                Text("Using deterministic clustering fallback because GEMINI_API_KEY is not yet configured in Supabase Edge Function Secrets.")
                    .font(.system(size: 11.5))
                    .foregroundColor(ThemeColors.warning)
                    .padding(10)
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .background(ThemeColors.warning.opacity(0.12), in: RoundedRectangle(cornerRadius: 8))
            }

            if feedbackService.isGeneratingDigest {
                ProgressView("Analyzing open feedback...").tint(ThemeColors.accentCyan)
                    .frame(maxWidth: .infinity, minHeight: 200)
            } else if let digest = feedbackService.adminDigest {
                ScrollView {
                    VStack(alignment: .leading, spacing: 12) {
                        Text(digest.executiveSummary)
                            .font(.system(size: 13.5, weight: .medium))
                            .foregroundColor(.white)

                        ForEach(digest.themes) { theme in
                            VStack(alignment: .leading, spacing: 4) {
                                HStack {
                                    Text(theme.clusterTitle)
                                        .font(.system(size: 13, weight: .bold))
                                        .foregroundColor(ThemeColors.accentCyan)
                                    Spacer()
                                    Text("\(theme.count) · \(theme.severity.uppercased())")
                                        .font(.system(size: 11, design: .monospaced))
                                        .foregroundColor(ThemeColors.fgMutedDark)
                                }
                                Text(theme.recommendation)
                                    .font(.system(size: 12))
                                    .foregroundColor(.white.opacity(0.88))
                            }
                            .padding(10)
                            .background(Color.white.opacity(0.05), in: RoundedRectangle(cornerRadius: 10))
                        }
                    }
                }
            }
        }
        .padding(20)
        .frame(minWidth: 620, minHeight: 480)
        .background(ThemeColors.bgStop0)
    }
}

private struct MacPromoteProposalSheet: View {
    @Environment(\.dismiss) private var dismiss
    let item: AdminFeedbackDetailItem
    let onPromoted: (FeatureProposal) -> Void

    @State private var title: String
    @State private var description: String
    @State private var module: FeedbackModule
    @State private var status: ProposalStatus = .planned
    @State private var forceManual: Bool = false
    @State private var errorMsg: String? = nil

    init(item: AdminFeedbackDetailItem, onPromoted: @escaping (FeatureProposal) -> Void) {
        self.item = item
        self.onPromoted = onPromoted
        self._title = State(initialValue: item.title.isEmpty ? "Community Idea" : item.title)
        self._description = State(initialValue: item.aiSummary ?? item.body)
        self._module = State(initialValue: FeedbackModule(rawValue: item.module) ?? .other)
        self._forceManual = State(initialValue: !item.allowPublicPromotion)
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            Text("Promote to Public Feature Board")
                .font(.system(size: 16, weight: .bold))
                .foregroundColor(.white)

            if !item.allowPublicPromotion {
                Text("Note: Submitter did not check public promotion consent. Rewrite clean PII-free text before promoting.")
                    .font(.system(size: 11.5))
                    .foregroundColor(ThemeColors.warning)
            }

            if let errorMsg {
                Text(errorMsg).font(.system(size: 12)).foregroundColor(.red)
            }

            TextField("Public Proposal Title", text: $title)
                .textFieldStyle(.roundedBorder)

            TextEditor(text: $description)
                .frame(height: 110)

            HStack {
                Picker("Module", selection: $module) {
                    ForEach(FeedbackModule.allCases) { m in Text(m.displayName).tag(m) }
                }
                Picker("Status", selection: $status) {
                    ForEach(ProposalStatus.allCases) { s in Text(s.displayName).tag(s) }
                }
            }

            HStack {
                Spacer()
                Button("Cancel") { dismiss() }
                Button("Publish Proposal") {
                    Task {
                        do {
                            let created = try await FeedbackService.shared.promoteToProposal(
                                feedbackId: item.id,
                                title: title,
                                description: description,
                                module: module,
                                status: status,
                                forceCleanManual: forceManual
                            )
                            onPromoted(created)
                            dismiss()
                        } catch {
                            errorMsg = error.localizedDescription
                        }
                    }
                }
                .buttonStyle(.borderedProminent)
            }
        }
        .padding(20)
        .frame(minWidth: 500, minHeight: 360)
        .background(ThemeColors.bgStop0)
    }
}
