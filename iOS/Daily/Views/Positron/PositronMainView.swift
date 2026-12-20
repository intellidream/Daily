import SwiftUI
import DailyCore

/// Adaptive iOS & Foldable (`SimulaDuo`) Mission Control view for Orbit · Positron.
/// Uses Lean Supabase Control Plane on 5G and seamlessly upgrades to LAN OAP/1 when configured.
public struct PositronMainView: View {
    public let onNavigateBack: (() -> Void)?

    @Environment(\.horizontalSizeClass) private var horizontalSizeClass
    @ObservedObject private var store = PositronStore.shared
    @ObservedObject private var settingsService = SettingsService.shared
    @StateObject private var voice = FeedbackVoiceController()

    @State private var promptDraft: String = ""
    @State private var selectedProjectSlug: String = ""
    @State private var selectedModelId: String = ""
    @State private var selectedMode: PositronExecutionMode = .safeWorktree
    @State private var showComposerSheet: Bool = false
    @State private var autoStartVoiceOnSheet: Bool = false

    public init(onNavigateBack: (() -> Void)? = nil) {
        self.onNavigateBack = onNavigateBack
    }

    public var body: some View {
        Group {
            if horizontalSizeClass == .regular {
                foldableSplitLayout
            } else {
                compactPhoneLayout
            }
        }
        .sheet(isPresented: $showComposerSheet) {
            composerSheet
        }
        .task {
            selectedModelId = settingsService.settings.positronDefaultModel
            if let m = PositronExecutionMode(rawValue: settingsService.settings.positronDefaultMode) {
                selectedMode = m
            }
            await store.refresh()
            if selectedProjectSlug.isEmpty {
                selectedProjectSlug = store.projects.first?.slug ?? "daily"
            }
        }
        .onDisappear {
            voice.stopRecording()
            store.disconnectStream()
        }
    }

    // MARK: - Compact iPhone Layout

    private var compactPhoneLayout: some View {
        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        let p = LCARSPalette.forSkin(skin)
        return NavigationStack {
            ScrollView {
                VStack(alignment: .leading, spacing: 14) {
                    if isLcars {
                        LCARSSegmentedRule(palette: p, height: 3, label: "ENGINEERING // POSITRON", rightEndCap: true)
                    }
                    headerCard
                    quotaCard
                    if let err = store.lastError, !err.isEmpty {
                        errorBanner(err)
                    }
                    missionsSection
                }
                .padding(.horizontal, 16)
                .padding(.bottom, 100)
            }
            .background(isLcars ? Color.black : Color.clear)
            .navigationTitle(isLcars ? "POSITRON" : "Positron")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                if let onNavigateBack {
                    ToolbarItem(placement: .topBarLeading) {
                        Button {
                            if isLcars { LCARSSoundEngine.shared.play(.back) }
                            onNavigateBack()
                        } label: {
                            if isLcars {
                                HStack(spacing: 3) {
                                    Image(systemName: "chevron.left").font(.system(size: 11, weight: .black))
                                    Text("BACK").font(.lcars(size: 11, weight: .bold))
                                }
                                .foregroundColor(p.textOnPill)
                                .padding(.horizontal, 9)
                                .frame(height: 28)
                                .background(UnevenRoundedRectangle(topLeadingRadius: 14, bottomLeadingRadius: 14, bottomTrailingRadius: 3, topTrailingRadius: 3, style: .continuous).fill(p.primary))
                            } else {
                                Image(systemName: "chevron.left")
                            }
                        }
                    }
                }
                ToolbarItem(placement: .topBarTrailing) {
                    HStack(spacing: 12) {
                        Button {
                            if isLcars { LCARSSoundEngine.shared.play(.scan) }
                            Task { await store.refresh(forceQuotaRefresh: true) }
                        } label: {
                            Image(systemName: "arrow.clockwise")
                                .foregroundColor(isLcars ? p.secondary : .white)
                        }
                        Button {
                            if isLcars { LCARSSoundEngine.shared.play(.tap) }
                            showComposerSheet = true
                        } label: {
                            Image(systemName: "plus.circle.fill")
                                .foregroundColor(isLcars ? p.primary : ThemeColors.accentCyan)
                        }
                    }
                }
            }
        }
    }

    // MARK: - Foldable (`SimulaDuo`) Dual-Pane Layout

    private var foldableSplitLayout: some View {
        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        let p = LCARSPalette.forSkin(skin)
        return HStack(spacing: 0) {
            ScrollView {
                VStack(alignment: .leading, spacing: 12) {
                    if isLcars {
                        LCARSSegmentedRule(palette: p, height: 3, label: "ENGINEERING // POSITRON", rightEndCap: true)
                    }
                    headerCard
                    quotaCard
                    Button {
                        if isLcars { LCARSSoundEngine.shared.play(.engage) }
                        showComposerSheet = true
                    } label: {
                        Label(isLcars ? "NEW VOICE / CODE PROMPT" : "New Voice / Code Prompt", systemImage: "mic.fill")
                            .font(isLcars ? .lcars(size: 13, weight: .bold) : .system(size: 13, weight: .bold))
                            .foregroundColor(isLcars ? p.textOnPill : .black)
                            .frame(maxWidth: .infinity)
                            .padding(.vertical, 10)
                            .background(
                                isLcars
                                    ? AnyShape(UnevenRoundedRectangle(topLeadingRadius: 3, bottomLeadingRadius: 3, bottomTrailingRadius: 14, topTrailingRadius: 14, style: .continuous)).fill(p.primary)
                                    : AnyShape(RoundedRectangle(cornerRadius: 12)).fill(ThemeColors.accentCyan)
                            )
                    }
                    .buttonStyle(.plain)
                    missionsSection
                }
                .padding(14)
            }
            .frame(maxWidth: 340)
            .background(isLcars ? Color.black : Color.clear)

            Rectangle()
                .fill(isLcars ? p.primary.opacity(0.45) : Color.white.opacity(0.12))
                .frame(width: isLcars ? 2 : 1)

            ScrollView {
                if let ms = store.selectedMission {
                    missionDetailCard(ms)
                        .padding(16)
                } else {
                    VStack(spacing: 10) {
                        Image(systemName: "cpu.fill")
                            .font(.system(size: 32))
                            .foregroundColor((isLcars ? p.primary : ThemeColors.accentCyan).opacity(0.5))
                        Text(isLcars ? "SELECT A MISSION TO INSPECT STATUS, APPROVALS & SUMMARY." : "Select a mission to inspect status, approvals & summary.")
                            .font(isLcars ? .lcars(size: 12.5, weight: .medium) : .system(size: 13))
                            .foregroundColor(isLcars ? p.textMuted : .white.opacity(0.6))
                            .multilineTextAlignment(.center)
                    }
                    .padding(.top, 80)
                    .frame(maxWidth: .infinity)
                }
            }
            .frame(maxWidth: .infinity)
            .background(isLcars ? Color.black : Color.clear)
        }
        .background(isLcars ? Color.black : Color.clear)
    }

    // MARK: - Shared Cards

    private var headerCard: some View {
        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        let p = LCARSPalette.forSkin(skin)
        return HStack(spacing: 10) {
            Circle()
                .fill(statusDotColor)
                .frame(width: 9, height: 9)
            VStack(alignment: .leading, spacing: 2) {
                Text(isLcars ? nodeTitle.uppercased() : nodeTitle)
                    .font(isLcars ? .lcars(size: 13.5, weight: .bold) : .system(size: 14, weight: .bold))
                    .foregroundColor(isLcars ? p.primary : .white)
                Text(isLcars ? modeSubtitle.uppercased() : modeSubtitle)
                    .font(isLcars ? .lcars(size: 10.5, weight: .medium) : .system(size: 11))
                    .foregroundColor(isLcars ? p.textMuted : .white.opacity(0.65))
            }
            Spacer()
            Button {
                if isLcars { LCARSSoundEngine.shared.play(.engage) }
                autoStartVoiceOnSheet = true
                showComposerSheet = true
            } label: {
                HStack(spacing: 4) {
                    Image(systemName: "mic.fill")
                    Text(isLcars ? "PROMPT" : "Prompt")
                }
                .font(isLcars ? .lcars(size: 12, weight: .bold) : .system(size: 12, weight: .bold))
                .foregroundColor(isLcars ? p.textOnPill : .black)
                .padding(.horizontal, 12)
                .padding(.vertical, 7)
                .background(
                    isLcars
                        ? AnyShape(UnevenRoundedRectangle(topLeadingRadius: 3, bottomLeadingRadius: 3, bottomTrailingRadius: 14, topTrailingRadius: 14, style: .continuous)).fill(p.primary)
                        : AnyShape(Capsule()).fill(ThemeColors.accentCyan)
                )
            }
            .buttonStyle(.plain)
        }
        .padding(14)
        .padding(.leading, isLcars ? 4 : 0)
        .background {
            if isLcars {
                UnevenRoundedRectangle(topLeadingRadius: 2, bottomLeadingRadius: 2, bottomTrailingRadius: 12, topTrailingRadius: 12, style: .continuous)
                    .fill(p.surfaceElevated)
            } else {
                RoundedRectangle(cornerRadius: 16).fill(Color.white.opacity(0.08))
            }
        }
        .overlay(alignment: .leading) {
            if isLcars {
                Rectangle().fill(p.primary).frame(width: 4)
            }
        }
        .overlay {
            if !isLcars {
                RoundedRectangle(cornerRadius: 16).strokeBorder(Color.white.opacity(0.14), lineWidth: 1)
            }
        }
    }

    private var quotaCard: some View {
        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        let p = LCARSPalette.forSkin(skin)
        return VStack(alignment: .leading, spacing: 10) {
            HStack {
                Text("MODEL QUOTAS")
                    .font(isLcars ? .lcars(size: 11, weight: .bold) : .system(size: 10, weight: .bold))
                    .foregroundColor(isLcars ? p.secondary : ThemeColors.accentCyan)
                Spacer()
                if store.isRefreshing {
                    ProgressView().scaleEffect(0.7)
                }
            }

            if let q = store.quotas {
                HStack(spacing: 10) {
                    if let g5 = q.geminiFiveHourPct {
                        quotaGauge(label: "Gemini 5h", pct: g5, color: isLcars ? p.primary : ThemeColors.accentCyan)
                    }
                    if let gw = q.geminiWeeklyPct {
                        quotaGauge(label: "Weekly", pct: gw, color: isLcars ? p.tertiary : Color(hex: "#818CF8"))
                    }
                    if let tp = q.thirdPartyFiveHourPct {
                        quotaGauge(label: "Claude/GPT", pct: tp, color: isLcars ? p.accentInfo : Color(hex: "#34D399"))
                    }
                }
            } else {
                Text("No quota snapshot cached yet. Connect your Mac node to sync.")
                    .font(.system(size: 12))
                    .foregroundColor(isLcars ? p.textMuted : .white.opacity(0.55))
            }
        }
        .padding(14)
        .padding(.leading, isLcars ? 4 : 0)
        .background {
            if isLcars {
                UnevenRoundedRectangle(topLeadingRadius: 2, bottomLeadingRadius: 2, bottomTrailingRadius: 12, topTrailingRadius: 12, style: .continuous)
                    .fill(p.surfaceElevated)
            } else {
                RoundedRectangle(cornerRadius: 16).fill(Color.white.opacity(0.06))
            }
        }
        .overlay(alignment: .leading) {
            if isLcars {
                Rectangle().fill(p.secondary).frame(width: 4)
            }
        }
    }

    private func quotaGauge(label: String, pct: Int, color: Color) -> some View {
        VStack(alignment: .leading, spacing: 4) {
            HStack {
                Text(label)
                    .font(.system(size: 10, weight: .semibold))
                    .foregroundColor(.white.opacity(0.7))
                    .lineLimit(1)
                Spacer()
                Text("\(pct)%")
                    .font(.system(size: 11, weight: .bold, design: .monospaced))
                    .foregroundColor(.white)
            }
            ProgressView(value: Double(min(max(pct, 0), 100)) / 100.0)
                .tint(pct < 25 ? .orange : color)
        }
        .frame(maxWidth: .infinity)
    }

    private var missionsSection: some View {
        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        let p = LCARSPalette.forSkin(skin)
        return VStack(alignment: .leading, spacing: 10) {
            Text(isLcars ? "MISSIONS // LOG (\(store.missions.count))" : "MISSIONS")
                .font(isLcars ? .lcars(size: 11, weight: .bold) : .system(size: 10, weight: .bold))
                .foregroundColor(isLcars ? p.secondary : .white.opacity(0.6))

            if store.missions.isEmpty {
                Text("No coding missions yet. Tap Prompt to send your first task via voice or keyboard.")
                    .font(isLcars ? .lcars(size: 12.5, weight: .medium) : .system(size: 13))
                    .foregroundColor(isLcars ? p.textMuted : .white.opacity(0.55))
                    .padding(14)
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .background(
                        isLcars
                            ? AnyShape(UnevenRoundedRectangle(topLeadingRadius: 2, bottomLeadingRadius: 2, bottomTrailingRadius: 12, topTrailingRadius: 12, style: .continuous)).fill(p.surfaceElevated)
                            : AnyShape(RoundedRectangle(cornerRadius: 14)).fill(Color.white.opacity(0.05))
                    )
                    .overlay(alignment: .leading) {
                        if isLcars {
                            Rectangle().fill(p.tertiary).frame(width: 4)
                        }
                    }
            } else {
                ForEach(store.missions) { ms in
                    missionRow(ms)
                }
            }
        }
    }

    private func missionRow(_ ms: PositronMission) -> some View {
        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        let p = LCARSPalette.forSkin(skin)
        let isSelected = store.selectedMissionId == ms.id
        let statusCol = missionStatusColor(ms.status, isLcars: isLcars, palette: p)
        return Button {
            if isLcars { LCARSSoundEngine.shared.play(.tap) }
            store.selectedMissionId = ms.id
        } label: {
            VStack(alignment: .leading, spacing: 6) {
                HStack {
                    Image(systemName: ms.status.iconName)
                        .foregroundColor(statusCol)
                        .font(.system(size: 12, weight: .bold))
                    Text(ms.displayTitle)
                        .font(isLcars ? .lcars(size: 13.5, weight: .bold) : .system(size: 14, weight: .semibold))
                        .foregroundColor(isLcars ? p.textPrimary : .white)
                        .lineLimit(1)
                    Spacer()
                    Text(isLcars ? ms.status.displayName.uppercased() : ms.status.displayName)
                        .font(isLcars ? .lcars(size: 10, weight: .bold) : .system(size: 10, weight: .bold))
                        .foregroundColor(isLcars ? p.textOnPill : statusCol)
                        .padding(.horizontal, isLcars ? 7 : 0)
                        .padding(.vertical, isLcars ? 2 : 0)
                        .background {
                            if isLcars {
                                Capsule().fill(statusCol)
                            }
                        }
                }
                HStack(spacing: 8) {
                    Text(ms.projectSlug)
                        .font(.system(size: 11, design: .monospaced))
                        .foregroundColor(isLcars ? p.accentInfo : ThemeColors.accentCyan)
                    if let br = ms.worktreeBranch, !br.isEmpty {
                        Text(br.replacingOccurrences(of: "positron/", with: ""))
                            .font(.system(size: 10, design: .monospaced))
                            .foregroundColor(isLcars ? p.textMuted : .white.opacity(0.5))
                            .lineLimit(1)
                    }
                    Spacer()
                }
                if horizontalSizeClass == .compact && isSelected {
                    Rectangle()
                        .fill(isLcars ? statusCol.opacity(0.45) : Color.white.opacity(0.1))
                        .frame(height: 1)
                    missionDetailCard(ms)
                }
            }
            .padding(12)
            .padding(.leading, isLcars ? 4 : 0)
            .frame(maxWidth: .infinity, alignment: .leading)
            .background {
                if isLcars {
                    UnevenRoundedRectangle(topLeadingRadius: 2, bottomLeadingRadius: 2, bottomTrailingRadius: 12, topTrailingRadius: 12, style: .continuous)
                        .fill(isSelected ? statusCol.opacity(0.16) : p.surfaceElevated)
                } else {
                    RoundedRectangle(cornerRadius: 14)
                        .fill(isSelected ? ThemeColors.accentCyan.opacity(0.14) : Color.white.opacity(0.06))
                }
            }
            .overlay(alignment: .leading) {
                if isLcars {
                    Rectangle().fill(statusCol).frame(width: 4)
                }
            }
            .overlay {
                if isLcars && isSelected {
                    UnevenRoundedRectangle(topLeadingRadius: 2, bottomLeadingRadius: 2, bottomTrailingRadius: 12, topTrailingRadius: 12, style: .continuous)
                        .strokeBorder(statusCol.opacity(0.75), lineWidth: 1.5)
                }
            }
        }
        .buttonStyle(.plain)
    }

    @ViewBuilder
    private func missionDetailCard(_ ms: PositronMission) -> some View {
        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        let p = LCARSPalette.forSkin(skin)
        VStack(alignment: .leading, spacing: 10) {
            Text(ms.promptText)
                .font(.system(size: 13, weight: .medium))
                .foregroundColor(isLcars ? p.textPrimary : .white.opacity(0.9))

            if let approval = ms.pendingApproval {
                VStack(alignment: .leading, spacing: 8) {
                    Label(isLcars ? approval.title.uppercased() : approval.title, systemImage: "hand.raised.fill")
                        .font(isLcars ? .lcars(size: 12, weight: .bold) : .system(size: 12, weight: .bold))
                        .foregroundColor(isLcars ? p.primary : .orange)
                    if let cmd = approval.commandPreview {
                        Text(cmd)
                            .font(.system(size: 11, design: .monospaced))
                            .foregroundColor(isLcars ? p.accentInfo : ThemeColors.accentCyan)
                            .padding(8)
                            .frame(maxWidth: .infinity, alignment: .leading)
                            .background(Color.black.opacity(isLcars ? 0.85 : 0.35), in: RoundedRectangle(cornerRadius: 8))
                    }
                    HStack(spacing: 10) {
                        Button {
                            if isLcars { LCARSSoundEngine.shared.play(.confirm) }
                            Task { await store.approve(missionId: ms.id, requestId: approval.requestId, decision: "allow") }
                        } label: {
                            Text(isLcars ? "APPROVE" : "Approve")
                                .font(isLcars ? .lcars(size: 12, weight: .bold) : .system(size: 13, weight: .semibold))
                                .foregroundColor(isLcars ? p.textOnPill : .black)
                                .padding(.horizontal, 14)
                                .padding(.vertical, 7)
                                .background(
                                    isLcars
                                        ? AnyShape(UnevenRoundedRectangle(topLeadingRadius: 12, bottomLeadingRadius: 12, bottomTrailingRadius: 3, topTrailingRadius: 3, style: .continuous)).fill(p.success)
                                        : AnyShape(RoundedRectangle(cornerRadius: 8)).fill(Color.green)
                                )
                        }
                        .buttonStyle(.plain)

                        Button {
                            if isLcars { LCARSSoundEngine.shared.play(.alert) }
                            Task { await store.approve(missionId: ms.id, requestId: approval.requestId, decision: "deny") }
                        } label: {
                            Text(isLcars ? "DENY" : "Deny")
                                .font(isLcars ? .lcars(size: 12, weight: .bold) : .system(size: 13, weight: .semibold))
                                .foregroundColor(isLcars ? p.textOnPill : .red)
                                .padding(.horizontal, 14)
                                .padding(.vertical, 7)
                                .background(
                                    isLcars
                                        ? AnyShape(UnevenRoundedRectangle(topLeadingRadius: 3, bottomLeadingRadius: 3, bottomTrailingRadius: 12, topTrailingRadius: 12, style: .continuous)).fill(p.alert)
                                        : AnyShape(RoundedRectangle(cornerRadius: 8)).fill(Color.red.opacity(0.18))
                                )
                        }
                        .buttonStyle(.plain)
                    }
                }
                .padding(10)
                .padding(.leading, isLcars ? 4 : 0)
                .background {
                    if isLcars {
                        UnevenRoundedRectangle(topLeadingRadius: 2, bottomLeadingRadius: 2, bottomTrailingRadius: 12, topTrailingRadius: 12, style: .continuous)
                            .fill(p.primary.opacity(0.14))
                    } else {
                        RoundedRectangle(cornerRadius: 12).fill(Color.orange.opacity(0.12))
                    }
                }
                .overlay(alignment: .leading) {
                    if isLcars {
                        Rectangle().fill(p.primary).frame(width: 4)
                    }
                }
            }

            if let summary = ms.summaryMarkdown, !summary.isEmpty {
                Text(summary)
                    .font(.system(size: 12))
                    .foregroundColor(isLcars ? p.textPrimary.opacity(0.9) : .white.opacity(0.85))
                    .textSelection(.enabled)
            }
            if let files = ms.filesChanged, !files.isEmpty {
                Text("Changed files: \(files.map(\.path).joined(separator: ", "))")
                    .font(.system(size: 10, design: .monospaced))
                    .foregroundColor(isLcars ? p.textMuted : .white.opacity(0.55))
            }
        }
    }

    private var composerSheet: some View {
        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        let p = LCARSPalette.forSkin(skin)
        return NavigationStack {
            VStack(spacing: 0) {
                if isLcars {
                    LCARSSegmentedRule(palette: p, height: 3, label: "NEW MISSION // DISPATCH", rightEndCap: true)
                        .padding(.horizontal, 16)
                        .padding(.top, 8)
                        .padding(.bottom, 4)
                        .background(Color.black)
                }
                Form {
                    Section {
                        Picker("Project", selection: $selectedProjectSlug) {
                            if store.projects.isEmpty {
                                Text("daily").tag("daily")
                            } else {
                                ForEach(store.projects) { proj in
                                    Text(proj.displayName).tag(proj.slug)
                                }
                            }
                        }
                        Picker("Model", selection: $selectedModelId) {
                            ForEach(store.activeModels) { m in
                                Text(m.name).tag(m.id)
                            }
                        }
                        Picker("Mode", selection: $selectedMode) {
                            ForEach(PositronExecutionMode.allCases) { m in
                                Text(m.displayName).tag(m)
                            }
                        }
                    } header: {
                        Text(isLcars ? "TARGET // PARAMETERS" : "Target")
                            .font(isLcars ? .lcars(size: 11, weight: .bold) : nil)
                            .foregroundColor(isLcars ? p.primary : nil)
                    }
                    .listRowBackground(isLcars ? p.surfaceElevated : nil)

                    Section {
                        VStack(alignment: .leading, spacing: 10) {
                            HStack(spacing: 10) {
                                // RO / EN capsule selector
                                HStack(spacing: 4) {
                                    ForEach(FeedbackSpeechLocale.allCases) { loc in
                                        let isLoc = voice.speechLocale == loc
                                        Button {
                                            if isLcars { LCARSSoundEngine.shared.play(.tap) }
                                            voice.speechLocale = loc
                                        } label: {
                                            Text(loc.shortLabel)
                                                .font(isLcars ? .lcars(size: 11, weight: .bold) : .system(size: 11, weight: .bold))
                                                .foregroundColor(isLoc ? (isLcars ? p.textOnPill : .black) : (isLcars ? p.textPrimary : .primary))
                                                .padding(.horizontal, 10)
                                                .padding(.vertical, 6)
                                                .background(
                                                    isLoc ? (isLcars ? p.secondary : ThemeColors.accentCyan) : (isLcars ? Color.white.opacity(0.10) : Color.secondary.opacity(0.18)),
                                                    in: Capsule()
                                                )
                                        }
                                        .buttonStyle(.plain)
                                    }
                                }

                                Spacer()

                                Button {
                                    if isLcars { LCARSSoundEngine.shared.play(voice.isRecording ? .back : .scan) }
                                    Task {
                                        await voice.toggleRecording(currentText: promptDraft, attachOriginalAudio: false) { text in
                                            promptDraft = text
                                        }
                                    }
                                } label: {
                                    HStack(spacing: 6) {
                                        Image(systemName: voice.isRecording ? "stop.fill" : "mic.fill")
                                            .font(.system(size: 13, weight: .bold))
                                        Text(voice.isRecording ? (isLcars ? "STOP \(formatElapsed(voice.elapsedSeconds))" : "Stop \(formatElapsed(voice.elapsedSeconds))") : (isLcars ? "DICTATE" : "Dictate"))
                                            .font(isLcars ? .lcars(size: 12.5, weight: .bold) : .system(size: 13, weight: .bold))
                                    }
                                    .foregroundColor(voice.isRecording ? (isLcars ? p.textOnPill : .white) : (isLcars ? p.textOnPill : .black))
                                    .padding(.horizontal, 14)
                                    .padding(.vertical, 8)
                                    .background(
                                        voice.isRecording ? (isLcars ? p.alert : Color.red) : (isLcars ? p.primary : ThemeColors.accentCyan),
                                        in: Capsule()
                                    )
                                }
                                .buttonStyle(.plain)
                            }

                            if voice.isRecording {
                                HStack(spacing: 8) {
                                    Circle().fill(isLcars ? p.alert : Color.red).frame(width: 8, height: 8)
                                    Text(voice.isUsingOnDeviceStt ? "On-Device · Listening…" : "Listening…")
                                        .font(.system(size: 12, weight: .medium))
                                        .foregroundColor(isLcars ? p.textMuted : .secondary)
                                    Spacer()
                                    HStack(spacing: 3) {
                                        ForEach(0..<6, id: \.self) { idx in
                                            let h = max(4, CGFloat(voice.audioLevel) * 18 * (idx % 2 == 0 ? 1.0 : 0.65))
                                            Capsule()
                                                .fill(isLcars ? p.accentInfo : ThemeColors.accentCyan)
                                                .frame(width: 3, height: h)
                                                .animation(.easeOut(duration: 0.12), value: voice.audioLevel)
                                        }
                                    }
                                }
                            } else if let vErr = voice.statusError {
                                Text(vErr)
                                    .font(.system(size: 12))
                                    .foregroundColor(isLcars ? p.alert : .orange)
                            }
                        }
                        .padding(.vertical, 4)
                    } header: {
                        Text(isLcars ? "VOICE COMMLINK // RO · EN" : "Voice Dictation (On-Device RO / EN)")
                            .font(isLcars ? .lcars(size: 11, weight: .bold) : nil)
                            .foregroundColor(isLcars ? p.secondary : nil)
                    }
                    .listRowBackground(isLcars ? p.surfaceElevated : nil)

                    Section {
                        TextField("Speak above or type your fix, feature, or check…", text: $promptDraft, axis: .vertical)
                            .lineLimit(3...8)
                            .foregroundColor(isLcars ? p.textPrimary : nil)
                    } header: {
                        Text(isLcars ? "CODING DIRECTIVE" : "Coding Prompt")
                            .font(isLcars ? .lcars(size: 11, weight: .bold) : nil)
                            .foregroundColor(isLcars ? p.tertiary : nil)
                    }
                    .listRowBackground(isLcars ? p.surfaceElevated : nil)
                }
                .scrollContentBackground(isLcars ? .hidden : .visible)
                .background(isLcars ? Color.black : Color.clear)
            }
            .background(isLcars ? Color.black : Color.clear)
            .onAppear {
                if autoStartVoiceOnSheet {
                    autoStartVoiceOnSheet = false
                    Task {
                        try? await Task.sleep(nanoseconds: 250_000_000)
                        if !voice.isRecording {
                            await voice.toggleRecording(currentText: promptDraft, attachOriginalAudio: false) { text in
                                promptDraft = text
                            }
                        }
                    }
                }
            }
            .onDisappear {
                voice.stopRecording()
            }
            .navigationTitle(isLcars ? "NEW MISSION" : "New Positron Mission")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) {
                    Button {
                        if isLcars { LCARSSoundEngine.shared.play(.back) }
                        voice.stopRecording()
                        showComposerSheet = false
                    } label: {
                        if isLcars {
                            Text("CANCEL")
                                .font(.lcars(size: 11, weight: .bold))
                                .foregroundColor(p.textOnPill)
                                .padding(.horizontal, 10)
                                .padding(.vertical, 5)
                                .background(p.tertiary, in: Capsule())
                        } else {
                            Text("Cancel")
                        }
                    }
                }
                ToolbarItem(placement: .confirmationAction) {
                    Button {
                        if isLcars { LCARSSoundEngine.shared.play(.engage) }
                        voice.stopRecording()
                        let prompt = promptDraft.trimmingCharacters(in: .whitespacesAndNewlines)
                        guard !prompt.isEmpty else { return }
                        promptDraft = ""
                        showComposerSheet = false
                        Task {
                            _ = await store.createMission(
                                projectSlug: selectedProjectSlug.isEmpty ? "daily" : selectedProjectSlug,
                                model: selectedModelId.isEmpty ? nil : selectedModelId,
                                mode: selectedMode,
                                useWorktree: true,
                                prompt: prompt
                            )
                        }
                    } label: {
                        if isLcars {
                            Text("DISPATCH")
                                .font(.lcars(size: 11, weight: .bold))
                                .foregroundColor(p.textOnPill)
                                .padding(.horizontal, 12)
                                .padding(.vertical, 5)
                                .background(p.primary, in: Capsule())
                        } else {
                            Text("Dispatch")
                        }
                    }
                    .disabled(promptDraft.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty)
                }
            }
        }
        .preferredColorScheme(isLcars ? .dark : nil)
    }

    private func errorBanner(_ msg: String) -> some View {
        Text(msg)
            .font(.system(size: 12))
            .foregroundColor(.orange)
            .padding(10)
            .frame(maxWidth: .infinity, alignment: .leading)
            .background(Color.orange.opacity(0.12), in: RoundedRectangle(cornerRadius: 10))
    }

    private var statusDotColor: Color {
        switch store.connectionMode {
        case .localDaemon: return .green
        case .cloudControlPlane: return Color(hex: "#38BDF8")
        case .offline: return .orange
        }
    }

    private var nodeTitle: String {
        if store.connectionMode == .localDaemon {
            return store.health?.displayName ?? "LAN Node"
        }
        if let first = store.nodes.first {
            return "\(first.displayName) · \(first.status.capitalized)"
        }
        return "Positron Cloud"
    }

    private var modeSubtitle: String {
        switch store.connectionMode {
        case .localDaemon: return "Direct LAN · 0 bytes egress"
        case .cloudControlPlane: return "Lean Supabase Control Plane"
        case .offline: return "Sign in or start Mac daemon"
        }
    }

    private func formatElapsed(_ sec: Double) -> String {
        let total = max(0, Int(sec))
        return String(format: "%d:%02d", total / 60, total % 60)
    }

    private func missionStatusColor(_ s: PositronMissionStatus, isLcars: Bool = false, palette: LCARSPalette? = nil) -> Color {
        if isLcars, let palette {
            switch s {
            case .queued: return palette.textMuted
            case .running: return palette.accentInfo
            case .awaitingApproval: return palette.primary
            case .completed: return palette.success
            case .failed: return palette.alert
            case .cancelled: return palette.textMuted
            }
        }
        switch s {
        case .queued: return .gray
        case .running: return ThemeColors.accentCyan
        case .awaitingApproval: return .orange
        case .completed: return .green
        case .failed: return .red
        case .cancelled: return .secondary
        }
    }
}
