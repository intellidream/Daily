import SwiftUI
import DailyCore

/// Adaptive iOS & Foldable (`SimulaDuo`) Mission Control view for Orbit · Positron.
/// Full parity with macOS & Android: inline Node/Project/Provider/Model/Mode/Worktree pills,
/// RO/EN custom voice composer, Follow-Up prompts, Allow Session approvals, 1-tap Handoff,
/// Diff viewer + Merge/Discard, in-studio Pairing & Project sheets, and Loreen Veil masking.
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
    @State private var useWorktree: Bool = true
    @State private var isFollowUpMode: Bool = false
    @State private var missionFilter: Int = 0 // 0 = All, 1 = Active, 2 = Approval
    @State private var isVeilPeeking: Bool = false
    @State private var showThoughts: Bool = false
    @State private var stagedContextLabel: String? = nil
    @State private var actionFeedback: String? = nil

    @State private var showPairingSheet: Bool = false
    @State private var showProjectSheet: Bool = false
    @State private var showDiffSheet: Bool = false

    private let providerOptions: [(id: String, label: String, short: String)] = [
        ("auto", "Auto · Smart", "AUTO"),
        ("antigravity", "Antigravity", "AGY"),
        ("ollama", "Ollama (Local)", "OLLAMA"),
        ("claude", "Claude Code", "CLAUDE"),
        ("codex", "Codex", "CODEX"),
        ("copilot", "Copilot", "COPILOT")
    ]

    private var isVeilActive: Bool {
        (settingsService.settings.isLoreenVeilActiveForTagdos || settingsService.settings.isLoreenVeilActiveForNotes) && !isVeilPeeking
    }

    private func masked(_ text: String, label: String = "••••••") -> String {
        isVeilActive ? label : text
    }

    private var awaitingApprovalCount: Int {
        store.missions.filter { $0.status == .awaitingApproval }.count
    }

    private var activeMissionCount: Int {
        store.missions.filter { !$0.status.isTerminal }.count
    }

    private var filteredMissions: [PositronMission] {
        switch missionFilter {
        case 1: return store.missions.filter { !$0.status.isTerminal }
        case 2: return store.missions.filter { $0.status == .awaitingApproval }
        default: return store.missions
        }
    }

    private var currentProviderLabel: String {
        providerOptions.first(where: { $0.id == store.selectedProviderId })?.label ?? store.selectedProviderId.capitalized
    }

    private var currentProjectLabel: String {
        store.projects.first(where: { $0.slug == selectedProjectSlug })?.displayName
            ?? store.projects.first?.displayName
            ?? (selectedProjectSlug.isEmpty ? "Project" : selectedProjectSlug)
    }

    private var currentModelLabel: String {
        if store.selectedProviderId == "auto" { return "Smart Model" }
        return store.activeModels.first(where: { $0.id == selectedModelId })?.name
            ?? store.activeModels.first?.name
            ?? (selectedModelId.isEmpty ? "Default" : selectedModelId)
    }

    private var currentNodeLabel: String {
        if store.connectionMode == .localDaemon {
            return store.health?.displayName ?? "LAN Node"
        }
        if let selected = store.nodes.first(where: { $0.deviceKey == store.selectedNodeKey }) {
            return selected.displayName
        }
        return store.nodes.first?.displayName ?? "No Node"
    }

    private var canFollowUp: Bool {
        store.connectionMode == .localDaemon && store.selectedMission != nil
    }

    private func isProviderAvailable(_ id: String) -> Bool? {
        if id == "auto" { return true }
        return store.providers.first(where: { $0.id == id })?.available
    }

    private func providerShortBadge(_ id: String) -> String {
        providerOptions.first(where: { $0.id == id })?.short ?? id.prefix(6).uppercased()
    }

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
        .sheet(isPresented: $showPairingSheet) {
            PositronIOSPairingSheet()
        }
        .sheet(isPresented: $showProjectSheet) {
            PositronIOSProjectSheet { added in
                selectedProjectSlug = added.slug
                actionFeedback = "Project '\(added.displayName)' ready."
            }
        }
        .sheet(isPresented: $showDiffSheet) {
            diffViewerSheet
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
            if selectedModelId.isEmpty {
                selectedModelId = store.activeModels.first?.id ?? ""
            }
            if let staged = store.consumeStagedDraft() {
                promptDraft = staged.prompt
                stagedContextLabel = staged.contextLabel
                isFollowUpMode = false
            }
            if store.consumeAutoDictate() {
                try? await Task.sleep(nanoseconds: 250_000_000)
                if !voice.isRecording {
                    await voice.toggleRecording(currentText: promptDraft, attachOriginalAudio: false) { text in
                        promptDraft = text
                    }
                }
            }
        }
        .onChange(of: store.stagedDraftPrompt) { _, _ in
            if let staged = store.consumeStagedDraft() {
                promptDraft = staged.prompt
                stagedContextLabel = staged.contextLabel
                isFollowUpMode = false
            }
        }
        .onChange(of: store.selectedMissionId) { _, newId in
            guard let newId else { return }
            if store.connectionMode == .localDaemon {
                Task {
                    await store.loadDiff(missionId: newId)
                    if let ms = store.selectedMission, !ms.status.isTerminal {
                        store.connectStream(missionId: newId)
                    } else {
                        store.disconnectStream()
                    }
                }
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
            VStack(spacing: 0) {
                ScrollView {
                    VStack(alignment: .leading, spacing: 12) {
                        if isLcars {
                            LCARSSegmentedRule(palette: p, height: 3, label: "ENGINEERING // POSITRON", rightEndCap: true)
                        }
                        headerCard
                        if let err = store.lastError, !err.isEmpty {
                            statusBanner(err, isError: true) { store.clearError() }
                        } else if let fb = actionFeedback {
                            statusBanner(fb, isError: false) { actionFeedback = nil }
                        }
                        if let pending = store.missions.first(where: { $0.status == .awaitingApproval && $0.pendingApproval != nil }),
                           let approval = pending.pendingApproval {
                            approvalCard(pending, approval: approval)
                        }
                        controlsStrip
                        quotaCard
                        if let ms = store.selectedMission {
                            missionDetailCard(ms)
                        }
                        missionsSection
                    }
                    .padding(.horizontal, 14)
                    .padding(.top, 8)
                    .padding(.bottom, 16)
                }
                inlineComposerBar
                    .padding(.horizontal, 12)
                    .padding(.top, 8)
                    .padding(.bottom, 12)
                    .background(isLcars ? Color.black : Color.black.opacity(0.32))
                    .overlay(alignment: .top) {
                        Rectangle()
                            .fill(isLcars ? p.primary.opacity(0.45) : Color.white.opacity(0.10))
                            .frame(height: 1)
                    }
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
                    toolbarActions(isLcars: isLcars, palette: p)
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
                    HStack {
                        if let onNavigateBack {
                            Button {
                                if isLcars { LCARSSoundEngine.shared.play(.back) }
                                onNavigateBack()
                            } label: {
                                Image(systemName: "chevron.left")
                                    .font(.system(size: 13, weight: .semibold))
                                    .foregroundColor(isLcars ? p.primary : .white)
                                    .padding(7)
                                    .background(Color.white.opacity(0.08), in: Circle())
                            }
                            .buttonStyle(.plain)
                        }
                        Text(isLcars ? "POSITRON" : "Positron")
                            .font(isLcars ? .lcars(size: 16, weight: .bold) : .system(size: 17, weight: .bold))
                            .foregroundColor(isLcars ? p.primary : .white)
                        Spacer()
                        toolbarActions(isLcars: isLcars, palette: p)
                    }
                    if isLcars {
                        LCARSSegmentedRule(palette: p, height: 3, label: "ENGINEERING // POSITRON", rightEndCap: true)
                    }
                    headerCard
                    quotaCard
                    missionsSection
                }
                .padding(14)
            }
            .frame(maxWidth: 330)
            .background(isLcars ? Color.black : Color.clear)

            Rectangle()
                .fill(isLcars ? p.primary.opacity(0.45) : Color.white.opacity(0.12))
                .frame(width: isLcars ? 2 : 1)

            VStack(spacing: 0) {
                ScrollView {
                    VStack(alignment: .leading, spacing: 12) {
                        if let err = store.lastError, !err.isEmpty {
                            statusBanner(err, isError: true) { store.clearError() }
                        } else if let fb = actionFeedback {
                            statusBanner(fb, isError: false) { actionFeedback = nil }
                        }
                        controlsStrip
                        if let pending = store.missions.first(where: { $0.status == .awaitingApproval && $0.pendingApproval != nil }),
                           let approval = pending.pendingApproval {
                            approvalCard(pending, approval: approval)
                        }
                        if let ms = store.selectedMission {
                            missionDetailCard(ms)
                        } else {
                            VStack(spacing: 10) {
                                Image(systemName: "cpu.fill")
                                    .font(.system(size: 32))
                                    .foregroundColor((isLcars ? p.primary : ThemeColors.accentCyan).opacity(0.5))
                                Text(isLcars ? "SELECT A MISSION OR DISPATCH A NEW PROMPT BELOW." : "Select a mission or dispatch a new prompt below.")
                                    .font(isLcars ? .lcars(size: 12.5, weight: .medium) : .system(size: 13))
                                    .foregroundColor(isLcars ? p.textMuted : .white.opacity(0.6))
                                    .multilineTextAlignment(.center)
                            }
                            .padding(.top, 60)
                            .frame(maxWidth: .infinity)
                        }
                    }
                    .padding(14)
                }
                inlineComposerBar
                    .padding(12)
                    .background(isLcars ? Color.black : Color.black.opacity(0.32))
                    .overlay(alignment: .top) {
                        Rectangle()
                            .fill(isLcars ? p.primary.opacity(0.45) : Color.white.opacity(0.10))
                            .frame(height: 1)
                    }
            }
            .frame(maxWidth: .infinity)
            .background(isLcars ? Color.black : Color.clear)
        }
        .background(isLcars ? Color.black : Color.clear)
    }

    private func toolbarActions(isLcars: Bool, palette p: LCARSPalette) -> some View {
        HStack(spacing: 10) {
            if settingsService.settings.isLoreenVeilActiveForTagdos || settingsService.settings.isLoreenVeilActiveForNotes {
                Button {
                    isVeilPeeking.toggle()
                } label: {
                    Image(systemName: isVeilPeeking ? "eye.fill" : "eye.slash.fill")
                        .foregroundColor(isVeilPeeking ? (isLcars ? p.accentInfo : ThemeColors.accentCyan) : (isLcars ? p.primary : .orange))
                }
            }
            Button {
                if isLcars { LCARSSoundEngine.shared.play(.scan) }
                Task { await store.refresh(forceQuotaRefresh: true) }
            } label: {
                if store.isRefreshing {
                    ProgressView().scaleEffect(0.75)
                } else {
                    Image(systemName: "arrow.clockwise")
                        .foregroundColor(isLcars ? p.secondary : .white)
                }
            }
            Button {
                if isLcars { LCARSSoundEngine.shared.play(.tap) }
                showProjectSheet = true
            } label: {
                Image(systemName: "folder.badge.plus")
                    .foregroundColor(isLcars ? p.primary : ThemeColors.accentCyan)
            }
            Button {
                if isLcars { LCARSSoundEngine.shared.play(.tap) }
                showPairingSheet = true
            } label: {
                Image(systemName: "gearshape")
                    .foregroundColor(isLcars ? p.tertiary : .white.opacity(0.85))
            }
        }
    }

    // MARK: - Header & Granular Configurability Strip

    private var headerCard: some View {
        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        let p = LCARSPalette.forSkin(skin)
        return HStack(spacing: 10) {
            Circle().fill(statusDotColor).frame(width: 9, height: 9)
            VStack(alignment: .leading, spacing: 2) {
                Text(isLcars ? nodeTitle.uppercased() : nodeTitle)
                    .font(isLcars ? .lcars(size: 13.5, weight: .bold) : .system(size: 14, weight: .bold))
                    .foregroundColor(isLcars ? p.primary : .white)
                    .lineLimit(1)
                Text(isLcars ? modeSubtitle.uppercased() : modeSubtitle)
                    .font(isLcars ? .lcars(size: 10, weight: .medium) : .system(size: 11))
                    .foregroundColor(isLcars ? p.textMuted : .white.opacity(0.65))
                    .lineLimit(1)
            }
            Spacer()
            let readyCount = store.providers.filter { $0.available }.count
            if readyCount > 1 {
                Text("\(readyCount) Engines")
                    .font(.system(size: 10, weight: .bold))
                    .foregroundColor(isLcars ? p.textOnPill : .green)
                    .padding(.horizontal, 8)
                    .padding(.vertical, 4)
                    .background(isLcars ? p.success : Color.green.opacity(0.16), in: Capsule())
            }
        }
        .padding(12)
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
            if isLcars { Rectangle().fill(p.primary).frame(width: 4) }
        }
        .overlay {
            if !isLcars {
                RoundedRectangle(cornerRadius: 16).strokeBorder(Color.white.opacity(0.14), lineWidth: 1)
            }
        }
    }

    private var controlsStrip: some View {
        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        let p = LCARSPalette.forSkin(skin)
        return ScrollView(.horizontal, showsIndicators: false) {
            HStack(spacing: 8) {
                // Node Menu
                Menu {
                    ForEach(store.nodes, id: \.deviceKey) { node in
                        Button {
                            store.selectNode(node.deviceKey)
                        } label: {
                            HStack {
                                Text("\(node.displayName) (\(node.status.capitalized))")
                                if node.deviceKey == store.selectedNodeKey { Image(systemName: "checkmark") }
                            }
                        }
                    }
                    Divider()
                    Button("Pair LAN Daemon…") { showPairingSheet = true }
                } label: {
                    selectorPill(
                        label: currentNodeLabel,
                        icon: "desktopcomputer",
                        dotColor: statusDotColor,
                        isLcars: isLcars,
                        palette: p
                    )
                }

                // Project Menu
                Menu {
                    ForEach(store.projects) { proj in
                        Button {
                            selectedProjectSlug = proj.slug
                        } label: {
                            HStack {
                                Text(proj.displayName)
                                if proj.slug == selectedProjectSlug { Image(systemName: "checkmark") }
                            }
                        }
                    }
                    Divider()
                    Button("+ Add / New Project…") { showProjectSheet = true }
                } label: {
                    selectorPill(
                        label: currentProjectLabel,
                        icon: "chevron.left.forwardslash.chevron.right",
                        dotColor: nil,
                        isLcars: isLcars,
                        palette: p
                    )
                }

                // Provider Menu
                Menu {
                    ForEach(providerOptions, id: \.id) { opt in
                        let avail = isProviderAvailable(opt.id)
                        Button {
                            store.selectedProviderId = opt.id
                            selectedModelId = store.models(for: opt.id).first?.id ?? ""
                        } label: {
                            HStack {
                                Text(avail == false ? "\(opt.label) (offline)" : opt.label)
                                if store.selectedProviderId == opt.id { Image(systemName: "checkmark") }
                            }
                        }
                    }
                } label: {
                    selectorPill(
                        label: currentProviderLabel,
                        icon: nil,
                        dotColor: isProviderAvailable(store.selectedProviderId) == false ? .orange : (isLcars ? p.success : .green),
                        isLcars: isLcars,
                        palette: p
                    )
                }

                // Model Menu
                Menu {
                    ForEach(store.activeModels) { m in
                        Button {
                            selectedModelId = m.id
                        } label: {
                            HStack {
                                Text(m.name)
                                if selectedModelId == m.id { Image(systemName: "checkmark") }
                            }
                        }
                    }
                } label: {
                    selectorPill(
                        label: currentModelLabel,
                        icon: "sparkles",
                        dotColor: nil,
                        isLcars: isLcars,
                        palette: p
                    )
                }

                // Mode Menu
                Menu {
                    ForEach(PositronExecutionMode.allCases) { m in
                        Button {
                            selectedMode = m
                        } label: {
                            HStack {
                                Text(m.displayName)
                                if selectedMode == m { Image(systemName: "checkmark") }
                            }
                        }
                    }
                } label: {
                    selectorPill(
                        label: selectedMode.shortName,
                        icon: selectedMode.iconName,
                        dotColor: nil,
                        isLcars: isLcars,
                        palette: p
                    )
                }

                // Worktree Toggle Pill
                if selectedMode != .plan {
                    Button {
                        if isLcars { LCARSSoundEngine.shared.play(.tap) }
                        useWorktree.toggle()
                    } label: {
                        HStack(spacing: 5) {
                            Image(systemName: useWorktree ? "checkmark.circle.fill" : "circle")
                                .font(.system(size: 11))
                            Text(isLcars ? "WORKTREE" : "Worktree")
                                .font(isLcars ? .lcars(size: 10.5, weight: .bold) : .system(size: 11.5, weight: .semibold))
                        }
                        .foregroundColor(useWorktree ? (isLcars ? p.success : Color(hex: "#34D399")) : .white.opacity(0.65))
                        .padding(.horizontal, 11)
                        .padding(.vertical, 7)
                        .background(
                            (useWorktree ? (isLcars ? p.success : Color(hex: "#34D399")) : Color.white).opacity(useWorktree ? 0.14 : 0.07),
                            in: Capsule()
                        )
                        .overlay(
                            Capsule().strokeBorder(
                                (useWorktree ? (isLcars ? p.success : Color(hex: "#34D399")) : Color.white).opacity(0.28),
                                lineWidth: 1
                            )
                        )
                    }
                    .buttonStyle(.plain)
                }
            }
            .padding(.vertical, 2)
        }
    }

    private func selectorPill(label: String, icon: String?, dotColor: Color?, isLcars: Bool, palette p: LCARSPalette) -> some View {
        HStack(spacing: 5) {
            if let dotColor {
                Circle().fill(dotColor).frame(width: 6.5, height: 6.5)
            }
            if let icon {
                Image(systemName: icon)
                    .font(.system(size: 10.5, weight: .semibold))
                    .foregroundColor(isLcars ? p.primary : ThemeColors.accentCyan)
            }
            Text(isLcars ? label.uppercased() : label)
                .font(isLcars ? .lcars(size: 10.5, weight: .bold) : .system(size: 11.5, weight: .semibold))
                .foregroundColor(isLcars ? p.textPrimary : .white)
                .lineLimit(1)
            Image(systemName: "chevron.down")
                .font(.system(size: 8.5, weight: .bold))
                .foregroundColor(.white.opacity(0.45))
        }
        .padding(.horizontal, 11)
        .padding(.vertical, 7)
        .background(isLcars ? p.surfaceElevated : Color.white.opacity(0.08), in: RoundedRectangle(cornerRadius: isLcars ? 8 : 50))
        .overlay(
            RoundedRectangle(cornerRadius: isLcars ? 8 : 50)
                .strokeBorder(isLcars ? p.primary.opacity(0.5) : Color.white.opacity(0.14), lineWidth: 1)
        )
    }

    // MARK: - Quotas & Engines Card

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
                Text("No quota snapshot cached yet. Pair or refresh your Mac node to sync.")
                    .font(.system(size: 11.5))
                    .foregroundColor(isLcars ? p.textMuted : .white.opacity(0.55))
            }

            if !store.providers.isEmpty {
                ScrollView(.horizontal, showsIndicators: false) {
                    HStack(spacing: 6) {
                        ForEach(store.providers) { prov in
                            HStack(spacing: 4) {
                                Circle()
                                    .fill(prov.available ? (isLcars ? p.success : Color.green) : Color.white.opacity(0.25))
                                    .frame(width: 6, height: 6)
                                Text(prov.name)
                                    .font(.system(size: 10, weight: .medium))
                                    .foregroundColor(prov.available ? (isLcars ? p.textPrimary : .white.opacity(0.88)) : .white.opacity(0.45))
                            }
                            .padding(.horizontal, 8)
                            .padding(.vertical, 3.5)
                            .background(Color.white.opacity(0.05), in: Capsule())
                        }
                    }
                }
            }
        }
        .padding(12)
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
            if isLcars { Rectangle().fill(p.secondary).frame(width: 4) }
        }
    }

    private func quotaGauge(label: String, pct: Int, color: Color) -> some View {
        VStack(alignment: .leading, spacing: 4) {
            HStack {
                Text(label)
                    .font(.system(size: 10, weight: .semibold))
                    .foregroundColor(.white.opacity(0.75))
                    .lineLimit(1)
                Spacer(minLength: 2)
                Text("\(pct)%")
                    .font(.system(size: 10, weight: .bold, design: .monospaced))
                    .foregroundColor(.white)
            }
            ProgressView(value: Double(min(max(pct, 0), 100)) / 100.0)
                .tint(pct < 25 ? .orange : color)
        }
        .frame(maxWidth: .infinity)
    }

    // MARK: - Approval Card

    private func approvalCard(_ ms: PositronMission, approval: PositronPendingApproval) -> some View {
        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        let p = LCARSPalette.forSkin(skin)
        let accent = isLcars ? p.primary : Color.orange
        return VStack(alignment: .leading, spacing: 9) {
            HStack(spacing: 8) {
                Image(systemName: "hand.raised.fill").foregroundColor(accent)
                Text(isLcars ? approval.title.uppercased() : approval.title)
                    .font(isLcars ? .lcars(size: 12.5, weight: .bold) : .system(size: 13, weight: .bold))
                    .foregroundColor(isLcars ? p.primary : .white)
                Spacer()
                if let risk = approval.riskLevel {
                    Text(risk.uppercased())
                        .font(.system(size: 9, weight: .bold))
                        .foregroundColor(risk == "high" ? (isLcars ? p.alert : .red) : accent)
                        .padding(.horizontal, 7)
                        .padding(.vertical, 2)
                        .background((risk == "high" ? (isLcars ? p.alert : Color.red) : accent).opacity(0.18), in: Capsule())
                }
            }
            if let cmd = approval.commandPreview, !cmd.isEmpty {
                Text(cmd)
                    .font(.system(size: 11, design: .monospaced))
                    .foregroundColor(isLcars ? p.accentInfo : ThemeColors.accentCyan)
                    .padding(8)
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .background(Color.black.opacity(isLcars ? 0.8 : 0.35), in: RoundedRectangle(cornerRadius: 8))
            }
            HStack(spacing: 8) {
                Button {
                    if isLcars { LCARSSoundEngine.shared.play(.confirm) }
                    Task { await store.approve(missionId: ms.id, requestId: approval.requestId, decision: "allow") }
                } label: {
                    Text(isLcars ? "APPROVE" : "Approve")
                        .font(isLcars ? .lcars(size: 11, weight: .bold) : .system(size: 12, weight: .bold))
                        .foregroundColor(isLcars ? p.textOnPill : .black)
                        .frame(maxWidth: .infinity)
                        .padding(.vertical, 8)
                        .background(Capsule().fill(isLcars ? p.success : Color.green))
                }
                .buttonStyle(.plain)

                Button {
                    if isLcars { LCARSSoundEngine.shared.play(.confirm) }
                    Task { await store.approve(missionId: ms.id, requestId: approval.requestId, decision: "allow_session") }
                } label: {
                    Text(isLcars ? "SESSION" : "Session")
                        .font(isLcars ? .lcars(size: 11, weight: .bold) : .system(size: 12, weight: .semibold))
                        .foregroundColor(.white)
                        .frame(maxWidth: .infinity)
                        .padding(.vertical, 8)
                        .background(Capsule().fill(isLcars ? p.surfaceElevated : Color.white.opacity(0.14)))
                }
                .buttonStyle(.plain)

                Button {
                    if isLcars { LCARSSoundEngine.shared.play(.alert) }
                    Task { await store.approve(missionId: ms.id, requestId: approval.requestId, decision: "deny") }
                } label: {
                    Text(isLcars ? "DENY" : "Deny")
                        .font(isLcars ? .lcars(size: 11, weight: .bold) : .system(size: 12, weight: .semibold))
                        .foregroundColor(isLcars ? p.textOnPill : .red)
                        .frame(maxWidth: .infinity)
                        .padding(.vertical, 8)
                        .background(Capsule().fill(isLcars ? p.alert : Color.red.opacity(0.18)))
                }
                .buttonStyle(.plain)
            }
        }
        .padding(12)
        .background(isLcars ? p.surfaceElevated : Color.orange.opacity(0.11), in: RoundedRectangle(cornerRadius: 14))
        .overlay(RoundedRectangle(cornerRadius: 14).strokeBorder(accent.opacity(isLcars ? 0.65 : 0.4), lineWidth: 1))
    }

    // MARK: - Missions List & Filters

    private var missionsSection: some View {
        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        let p = LCARSPalette.forSkin(skin)
        return VStack(alignment: .leading, spacing: 8) {
            HStack(spacing: 6) {
                Text(isLcars ? "MISSIONS // LOG" : "MISSIONS")
                    .font(isLcars ? .lcars(size: 11, weight: .bold) : .system(size: 10.5, weight: .bold))
                    .foregroundColor(isLcars ? p.tertiary : .white.opacity(0.6))
                Spacer()
                filterChip("All", count: nil, tag: 0, isLcars: isLcars, palette: p)
                filterChip("Active", count: activeMissionCount > 0 ? activeMissionCount : nil, tag: 1, isLcars: isLcars, palette: p)
                filterChip("Approval", count: awaitingApprovalCount > 0 ? awaitingApprovalCount : nil, tag: 2, isLcars: isLcars, palette: p, highlight: awaitingApprovalCount > 0)
            }

            if filteredMissions.isEmpty {
                Text(missionFilter == 0 ? "No missions yet. Dictate or type a prompt below." : "No missions match this filter.")
                    .font(.system(size: 12.5))
                    .foregroundColor(isLcars ? p.textMuted : .white.opacity(0.5))
                    .padding(.vertical, 14)
            } else {
                ForEach(filteredMissions) { ms in
                    missionRow(ms, isLcars: isLcars, palette: p)
                }
            }
        }
    }

    private func filterChip(_ title: String, count: Int?, tag: Int, isLcars: Bool, palette p: LCARSPalette, highlight: Bool = false) -> some View {
        let active = missionFilter == tag
        return Button {
            if isLcars { LCARSSoundEngine.shared.play(.tap) }
            missionFilter = tag
        } label: {
            HStack(spacing: 3) {
                Text(isLcars ? title.uppercased() : title)
                    .font(isLcars ? .lcars(size: 9.5, weight: .bold) : .system(size: 10.5, weight: .semibold))
                if let count {
                    Text("\(count)")
                        .font(.system(size: 9, weight: .bold, design: .monospaced))
                        .foregroundColor(.black)
                        .padding(.horizontal, 4)
                        .padding(.vertical, 0.5)
                        .background(highlight ? Color.orange : Color.white.opacity(0.55), in: Capsule())
                }
            }
            .foregroundColor(active ? (isLcars ? p.textOnPill : .black) : (isLcars ? p.textMuted : .white.opacity(0.75)))
            .padding(.horizontal, 9)
            .padding(.vertical, 4)
            .background(active ? (isLcars ? p.primary : ThemeColors.accentCyan) : Color.white.opacity(0.07), in: Capsule())
        }
        .buttonStyle(.plain)
    }

    private func missionRow(_ ms: PositronMission, isLcars: Bool, palette p: LCARSPalette) -> some View {
        let sColor = missionStatusColor(ms.status, isLcars: isLcars, palette: p)
        let selected = store.selectedMissionId == ms.id
        return Button {
            if isLcars { LCARSSoundEngine.shared.play(.tap) }
            store.selectedMissionId = ms.id
        } label: {
            HStack(spacing: 10) {
                Image(systemName: ms.status.iconName)
                    .foregroundColor(sColor)
                    .font(.system(size: 13, weight: .bold))
                VStack(alignment: .leading, spacing: 3) {
                    Text(masked(ms.displayTitle, label: "Mission ••••"))
                        .font(isLcars ? .lcars(size: 12.5, weight: .bold) : .system(size: 13, weight: .semibold))
                        .foregroundColor(isLcars ? p.textPrimary : .white)
                        .lineLimit(1)
                    HStack(spacing: 6) {
                        Text(masked(ms.projectSlug, label: "repo"))
                            .font(.system(size: 10, design: .monospaced))
                            .foregroundColor(isLcars ? p.accentInfo : ThemeColors.accentCyan)
                        Text(providerShortBadge(ms.provider))
                            .font(.system(size: 8.5, weight: .bold, design: .monospaced))
                            .foregroundColor(isLcars ? p.secondary : .white.opacity(0.75))
                            .padding(.horizontal, 5)
                            .padding(.vertical, 1)
                            .background((isLcars ? p.secondary : Color.white).opacity(0.14), in: Capsule())
                        Text(isLcars ? ms.status.displayName.uppercased() : ms.status.displayName)
                            .font(.system(size: 10))
                            .foregroundColor(sColor)
                    }
                }
                Spacer()
                Image(systemName: "chevron.right")
                    .font(.system(size: 10, weight: .bold))
                    .foregroundColor(.white.opacity(0.3))
            }
            .padding(11)
            .padding(.leading, isLcars ? 4 : 0)
            .background {
                if isLcars {
                    UnevenRoundedRectangle(topLeadingRadius: 2, bottomLeadingRadius: 2, bottomTrailingRadius: 10, topTrailingRadius: 10, style: .continuous)
                        .fill(selected ? sColor.opacity(0.18) : p.surfaceElevated)
                } else {
                    RoundedRectangle(cornerRadius: 12)
                        .fill(selected ? ThemeColors.accentCyan.opacity(0.16) : Color.white.opacity(0.05))
                }
            }
            .overlay(alignment: .leading) {
                if isLcars { Rectangle().fill(sColor).frame(width: 4) }
            }
        }
        .buttonStyle(.plain)
    }

    // MARK: - Mission Detail Card (Turns, Stream, Handoff, Diff, Stop)

    private func missionDetailCard(_ ms: PositronMission) -> some View {
        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        let p = LCARSPalette.forSkin(skin)
        let sColor = missionStatusColor(ms.status, isLcars: isLcars, palette: p)
        return VStack(alignment: .leading, spacing: 10) {
            HStack(alignment: .top, spacing: 8) {
                VStack(alignment: .leading, spacing: 3) {
                    Text(masked(ms.displayTitle, label: "Hidden Mission"))
                        .font(isLcars ? .lcars(size: 15, weight: .bold) : .system(size: 15, weight: .bold))
                        .foregroundColor(isLcars ? p.primary : .white)
                    Text("\(masked(ms.projectSlug, label: "repo")) · \(ms.provider.capitalized) · \(ms.model ?? "default") · \(ms.mode.shortName)")
                        .font(.system(size: 11, design: .monospaced))
                        .foregroundColor(isLcars ? p.textMuted : .white.opacity(0.62))
                }
                Spacer()
                Text(isLcars ? ms.status.displayName.uppercased() : ms.status.displayName)
                    .font(isLcars ? .lcars(size: 9.5, weight: .bold) : .system(size: 10, weight: .bold))
                    .foregroundColor(isLcars ? p.textOnPill : sColor)
                    .padding(.horizontal, 8)
                    .padding(.vertical, 3)
                    .background(isLcars ? sColor : sColor.opacity(0.16), in: Capsule())
            }

            // Action chips: Handoff, Diff, Stop
            HStack(spacing: 8) {
                if store.connectionMode == .localDaemon {
                    Menu {
                        ForEach(["antigravity", "ollama", "claude", "copilot", "codex"], id: \.self) { target in
                            if target != ms.provider {
                                Button("Continue on \(target.capitalized)") {
                                    Task {
                                        if await store.handoffMission(missionId: ms.id, toProvider: target) != nil {
                                            actionFeedback = "Handed off to \(target.capitalized)."
                                        }
                                    }
                                }
                            }
                        }
                    } label: {
                        Label(isLcars ? "HANDOFF" : "Handoff", systemImage: "arrow.triangle.swap")
                            .font(.system(size: 11, weight: .semibold))
                            .foregroundColor(isLcars ? p.accentInfo : ThemeColors.accentCyan)
                            .padding(.horizontal, 10)
                            .padding(.vertical, 5)
                            .background((isLcars ? p.accentInfo : ThemeColors.accentCyan).opacity(0.14), in: Capsule())
                    }
                }

                let fileCount = store.selectedDiff?.filesChanged.count ?? ms.filesChanged?.count ?? 0
                if store.connectionMode == .localDaemon || fileCount > 0 {
                    Button {
                        showDiffSheet = true
                        if store.connectionMode == .localDaemon {
                            Task { await store.loadDiff(missionId: ms.id) }
                        }
                    } label: {
                        Label(fileCount > 0 ? "Diff (\(fileCount))" : "Diff", systemImage: "doc.text.magnifyingglass")
                            .font(.system(size: 11, weight: .semibold))
                            .foregroundColor(isLcars ? p.secondary : Color(hex: "#818CF8"))
                            .padding(.horizontal, 10)
                            .padding(.vertical, 5)
                            .background((isLcars ? p.secondary : Color(hex: "#818CF8")).opacity(0.14), in: Capsule())
                    }
                    .buttonStyle(.plain)
                }

                if !ms.status.isTerminal && store.connectionMode == .localDaemon {
                    Button {
                        Task { await store.cancel(missionId: ms.id) }
                    } label: {
                        Label(isLcars ? "STOP" : "Stop", systemImage: "stop.circle.fill")
                            .font(.system(size: 11, weight: .semibold))
                            .foregroundColor(isLcars ? p.alert : .red)
                            .padding(.horizontal, 10)
                            .padding(.vertical, 5)
                            .background((isLcars ? p.alert : Color.red).opacity(0.14), in: Capsule())
                    }
                    .buttonStyle(.plain)
                }
                Spacer()
            }

            // Turns or fallback prompt/summary
            if let turns = ms.turns, !turns.isEmpty {
                ForEach(turns) { turn in
                    VStack(alignment: .leading, spacing: 6) {
                        Text(turn.prompt)
                            .font(.system(size: 12.5))
                            .foregroundColor(isLcars ? p.textPrimary : .white)
                            .padding(9)
                            .frame(maxWidth: .infinity, alignment: .trailing)
                            .background((isLcars ? p.primary : ThemeColors.accentBlue).opacity(0.18), in: RoundedRectangle(cornerRadius: 10))
                        if let resp = turn.response, !resp.isEmpty {
                            Text(resp)
                                .font(.system(size: 12.5))
                                .foregroundColor(isLcars ? p.textPrimary : .white.opacity(0.92))
                                .textSelection(.enabled)
                                .padding(9)
                                .frame(maxWidth: .infinity, alignment: .leading)
                                .background(Color.white.opacity(0.05), in: RoundedRectangle(cornerRadius: 10))
                        }
                        if let err = turn.error, !err.isEmpty {
                            Text("Error: \(err)")
                                .font(.system(size: 11.5))
                                .foregroundColor(.red)
                        }
                    }
                }
            } else {
                Text(ms.promptText)
                    .font(.system(size: 12.5))
                    .foregroundColor(.white.opacity(0.9))
                    .padding(9)
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .background(Color.white.opacity(0.05), in: RoundedRectangle(cornerRadius: 10))

                if let summary = ms.summaryMarkdown, !summary.isEmpty {
                    Text(summary)
                        .font(.system(size: 12.5))
                        .foregroundColor(.white.opacity(0.9))
                        .textSelection(.enabled)
                        .padding(9)
                        .frame(maxWidth: .infinity, alignment: .leading)
                        .background(Color.black.opacity(0.25), in: RoundedRectangle(cornerRadius: 10))
                }
            }

            // Live Streaming (LAN only, active mission)
            if !ms.status.isTerminal && (!store.streamingThoughts.isEmpty || !store.streamingTools.isEmpty || !store.streamingText.isEmpty) {
                if !store.streamingThoughts.isEmpty {
                    DisclosureGroup("Thinking", isExpanded: $showThoughts) {
                        Text(store.streamingThoughts)
                            .font(.system(size: 10.5, design: .monospaced))
                            .foregroundColor(.white.opacity(0.7))
                    }
                    .font(.system(size: 11, weight: .semibold))
                    .foregroundColor(isLcars ? p.secondary : .white.opacity(0.75))
                }
                if !store.streamingTools.isEmpty {
                    ForEach(store.streamingTools) { tool in
                        HStack(spacing: 6) {
                            Image(systemName: tool.status == "completed" ? "checkmark.circle.fill" : "gearshape.fill")
                                .font(.system(size: 10))
                                .foregroundColor(tool.status == "completed" ? .green : ThemeColors.accentCyan)
                            Text(tool.title)
                                .font(.system(size: 10.5, design: .monospaced))
                                .foregroundColor(.white.opacity(0.85))
                                .lineLimit(1)
                        }
                    }
                }
                if !store.streamingText.isEmpty {
                    Text(store.streamingText)
                        .font(.system(size: 12))
                        .foregroundColor(isLcars ? p.textPrimary : .white.opacity(0.92))
                        .padding(8)
                        .frame(maxWidth: .infinity, alignment: .leading)
                        .background(Color.white.opacity(0.05), in: RoundedRectangle(cornerRadius: 10))
                }
            }
        }
        .padding(13)
        .background(isLcars ? p.surfaceElevated : Color.white.opacity(0.06), in: RoundedRectangle(cornerRadius: 16))
        .overlay {
            if isLcars {
                RoundedRectangle(cornerRadius: 16).strokeBorder(p.primary.opacity(0.35), lineWidth: 1)
            }
        }
    }

    // MARK: - Inline Bottom Composer (RO/EN Custom Voice + Follow-Up Toggle)

    private var inlineComposerBar: some View {
        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        let p = LCARSPalette.forSkin(skin)
        return VStack(alignment: .leading, spacing: 7) {
            if canFollowUp || stagedContextLabel != nil || voice.isRecording || voice.statusError != nil {
                HStack(spacing: 8) {
                    if canFollowUp {
                        Button {
                            if isLcars { LCARSSoundEngine.shared.play(.tap) }
                            isFollowUpMode.toggle()
                        } label: {
                            HStack(spacing: 4) {
                                Image(systemName: isFollowUpMode ? "arrow.turn.down.right" : "plus.circle.fill")
                                    .font(.system(size: 10))
                                Text(isFollowUpMode ? "Follow-Up" : "New Mission")
                                    .font(.system(size: 10.5, weight: .bold))
                            }
                            .foregroundColor(isFollowUpMode ? (isLcars ? p.accentInfo : Color(hex: "#818CF8")) : (isLcars ? p.primary : ThemeColors.accentCyan))
                            .padding(.horizontal, 9)
                            .padding(.vertical, 4)
                            .background((isFollowUpMode ? Color(hex: "#818CF8") : ThemeColors.accentCyan).opacity(0.15), in: Capsule())
                        }
                        .buttonStyle(.plain)
                    }

                    if let ctx = stagedContextLabel {
                        HStack(spacing: 4) {
                            Image(systemName: "link").font(.system(size: 9))
                            Text("From \(ctx)").font(.system(size: 10, weight: .semibold)).lineLimit(1)
                            Button { stagedContextLabel = nil } label: {
                                Image(systemName: "xmark").font(.system(size: 8.5, weight: .bold))
                            }
                            .buttonStyle(.plain)
                        }
                        .foregroundColor(ThemeColors.accentCyan)
                        .padding(.horizontal, 8)
                        .padding(.vertical, 3.5)
                        .background(ThemeColors.accentCyan.opacity(0.14), in: Capsule())
                    }

                    Spacer()

                    if voice.isRecording {
                        HStack(spacing: 5) {
                            Circle().fill(isLcars ? p.alert : Color.red).frame(width: 7, height: 7)
                            Text(formatElapsed(voice.elapsedSeconds))
                                .font(.system(size: 10, weight: .bold, design: .monospaced))
                                .foregroundColor(.white)
                            HStack(spacing: 2) {
                                ForEach(0..<4, id: \.self) { idx in
                                    let h = max(3, CGFloat(voice.audioLevel) * 14 * (idx % 2 == 0 ? 1.0 : 0.65))
                                    Capsule()
                                        .fill(isLcars ? p.accentInfo : ThemeColors.accentCyan)
                                        .frame(width: 2.5, height: h)
                                        .animation(.easeOut(duration: 0.12), value: voice.audioLevel)
                                }
                            }
                        }
                    } else if let vErr = voice.statusError {
                        Text(vErr)
                            .font(.system(size: 10))
                            .foregroundColor(.orange)
                            .lineLimit(1)
                    }
                }
            }

            HStack(alignment: .bottom, spacing: 8) {
                Button {
                    if isLcars { LCARSSoundEngine.shared.play(.tap) }
                    voice.speechLocale = voice.speechLocale == .romanian ? .english : .romanian
                } label: {
                    Text(voice.speechLocale.shortLabel)
                        .font(isLcars ? .lcars(size: 10.5, weight: .bold) : .system(size: 11, weight: .bold))
                        .foregroundColor(isLcars ? p.secondary : ThemeColors.accentCyan)
                        .padding(.horizontal, 9)
                        .padding(.vertical, 10)
                        .background(isLcars ? p.secondary.opacity(0.18) : Color.white.opacity(0.08), in: RoundedRectangle(cornerRadius: 11))
                }
                .buttonStyle(.plain)

                TextField(
                    (isFollowUpMode && canFollowUp) ? "Send a follow-up…" : "Ask Positron to build, fix, or plan…",
                    text: $promptDraft,
                    axis: .vertical
                )
                .font(.system(size: 13))
                .foregroundColor(isLcars ? p.textPrimary : .white)
                .lineLimit(1...4)
                .padding(.horizontal, 11)
                .padding(.vertical, 9)
                .background(isLcars ? p.surfaceElevated : Color.white.opacity(0.08), in: RoundedRectangle(cornerRadius: 13))
                .overlay {
                    RoundedRectangle(cornerRadius: 13)
                        .strokeBorder(isLcars ? p.primary.opacity(0.5) : Color.white.opacity(0.14), lineWidth: 1)
                }

                Button {
                    if isLcars { LCARSSoundEngine.shared.play(voice.isRecording ? .back : .scan) }
                    Task {
                        await voice.toggleRecording(currentText: promptDraft, attachOriginalAudio: false) { text in
                            promptDraft = text
                        }
                    }
                } label: {
                    Image(systemName: voice.isRecording ? "stop.fill" : "mic.fill")
                        .font(.system(size: 15, weight: .bold))
                        .foregroundColor(voice.isRecording ? .white : (isLcars ? p.tertiary : ThemeColors.accentCyan))
                        .frame(width: 38, height: 38)
                        .background(voice.isRecording ? (isLcars ? p.alert : Color.red) : Color.white.opacity(0.10), in: Circle())
                }
                .buttonStyle(.plain)

                Button {
                    if isLcars { LCARSSoundEngine.shared.play(.engage) }
                    submitPrompt()
                } label: {
                    Group {
                        if store.isSending {
                            ProgressView().tint(isLcars ? p.textOnPill : .black).scaleEffect(0.75)
                        } else {
                            Image(systemName: "arrow.up")
                                .font(.system(size: 15, weight: .bold))
                                .foregroundColor(isLcars ? p.textOnPill : .black)
                        }
                    }
                    .frame(width: 38, height: 38)
                    .background(
                        promptDraft.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty || store.isSending
                            ? Color.white.opacity(0.18)
                            : (isLcars ? p.primary : ThemeColors.accentCyan),
                        in: Circle()
                    )
                }
                .buttonStyle(.plain)
                .disabled(store.isSending || promptDraft.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty)
            }
        }
    }

    // MARK: - Diff Viewer Sheet

    private var diffViewerSheet: some View {
        let isLcars = settingsService.settings.uiSkin.isLcars
        let p = LCARSPalette.forSkin(settingsService.settings.uiSkin)
        return NavigationStack {
            ScrollView {
                VStack(alignment: .leading, spacing: 12) {
                    if let ms = store.selectedMission {
                        let files = store.selectedDiff?.filesChanged ?? ms.filesChanged ?? []
                        if !files.isEmpty {
                            VStack(alignment: .leading, spacing: 6) {
                                Text("CHANGED FILES (\(files.count))")
                                    .font(.system(size: 10.5, weight: .bold))
                                    .foregroundColor(isLcars ? p.secondary : ThemeColors.accentCyan)
                                ForEach(files) { fc in
                                    HStack {
                                        Text(fc.path)
                                            .font(.system(size: 11, design: .monospaced))
                                            .foregroundColor(.white)
                                            .lineLimit(1)
                                        Spacer()
                                        Text("+\(fc.additions)").font(.system(size: 10.5, design: .monospaced)).foregroundColor(.green)
                                        Text("-\(fc.deletions)").font(.system(size: 10.5, design: .monospaced)).foregroundColor(.red)
                                    }
                                    .padding(8)
                                    .background(Color.white.opacity(0.05), in: RoundedRectangle(cornerRadius: 8))
                                }
                            }
                        }

                        if let diff = store.selectedDiff?.unifiedDiff, !diff.isEmpty {
                            ScrollView(.horizontal, showsIndicators: true) {
                                VStack(alignment: .leading, spacing: 1) {
                                    ForEach(Array(diff.split(separator: "\n", omittingEmptySubsequences: false).prefix(300).enumerated()), id: \.offset) { _, raw in
                                        let line = String(raw)
                                        let fg: Color = {
                                            if line.hasPrefix("@@") { return ThemeColors.accentCyan }
                                            if line.hasPrefix("+") && !line.hasPrefix("+++") { return .green }
                                            if line.hasPrefix("-") && !line.hasPrefix("---") { return Color(hex: "#F87171") }
                                            return .white.opacity(0.85)
                                        }()
                                        Text(line.isEmpty ? " " : line)
                                            .font(.system(size: 10.5, design: .monospaced))
                                            .foregroundColor(fg)
                                            .textSelection(.enabled)
                                    }
                                }
                                .padding(10)
                            }
                            .background(Color.black.opacity(0.5), in: RoundedRectangle(cornerRadius: 10))
                        } else {
                            Text(store.connectionMode == .localDaemon ? "No diff changes yet." : "Connect over LAN daemon to inspect full unified diff.")
                                .font(.system(size: 12.5))
                                .foregroundColor(.white.opacity(0.6))
                        }

                        if store.connectionMode == .localDaemon && ms.useWorktree == true && (ms.worktreePath?.isEmpty == false) {
                            HStack(spacing: 10) {
                                Button {
                                    Task {
                                        if await store.mergeWorktree(missionId: ms.id) {
                                            actionFeedback = "Merged cleanly."
                                            showDiffSheet = false
                                        }
                                    }
                                } label: {
                                    Text("Merge Worktree")
                                        .font(.system(size: 13, weight: .bold))
                                        .foregroundColor(.black)
                                        .frame(maxWidth: .infinity)
                                        .padding(.vertical, 10)
                                        .background(Capsule().fill(Color.green))
                                }
                                .buttonStyle(.plain)

                                Button {
                                    Task {
                                        if await store.discardWorktree(missionId: ms.id) {
                                            actionFeedback = "Worktree discarded."
                                            showDiffSheet = false
                                        }
                                    }
                                } label: {
                                    Text("Discard")
                                        .font(.system(size: 13, weight: .bold))
                                        .foregroundColor(.red)
                                        .frame(maxWidth: .infinity)
                                        .padding(.vertical, 10)
                                        .background(Capsule().fill(Color.red.opacity(0.18)))
                                }
                                .buttonStyle(.plain)
                            }
                            .padding(.top, 8)
                        }
                    }
                }
                .padding(16)
            }
            .background(Color.black.ignoresSafeArea())
            .navigationTitle(isLcars ? "WORKTREE DIFF" : "Worktree Diff")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .confirmationAction) {
                    Button("Done") { showDiffSheet = false }
                }
            }
        }
        .preferredColorScheme(.dark)
    }

    // MARK: - Helpers

    private func submitPrompt() {
        if voice.isRecording { voice.stopRecording() }
        let text = promptDraft.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !text.isEmpty else { return }
        promptDraft = ""
        actionFeedback = nil

        if isFollowUpMode, canFollowUp, let ms = store.selectedMission {
            Task { await store.sendFollowUp(missionId: ms.id, prompt: text) }
        } else {
            let slug = selectedProjectSlug.isEmpty ? (store.projects.first?.slug ?? "daily") : selectedProjectSlug
            let model = selectedModelId.isEmpty ? nil : selectedModelId
            Task {
                if await store.createMission(
                    projectSlug: slug,
                    provider: store.selectedProviderId,
                    model: model,
                    mode: selectedMode,
                    useWorktree: useWorktree,
                    prompt: text
                ) != nil {
                    stagedContextLabel = nil
                    actionFeedback = store.connectionMode == .localDaemon ? "Dispatched over LAN." : "Queued via Orbit Cloud."
                }
            }
        }
    }

    private func statusBanner(_ msg: String, isError: Bool, onDismiss: @escaping () -> Void) -> some View {
        HStack(spacing: 8) {
            Text(msg)
                .font(.system(size: 12))
                .foregroundColor(isError ? .orange : .green)
                .lineLimit(2)
            Spacer()
            Button(action: onDismiss) {
                Image(systemName: "xmark")
                    .font(.system(size: 10, weight: .bold))
                    .foregroundColor(.white.opacity(0.6))
            }
            .buttonStyle(.plain)
        }
        .padding(10)
        .background((isError ? Color.orange : Color.green).opacity(0.14), in: RoundedRectangle(cornerRadius: 10))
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
        if let selected = store.nodes.first(where: { $0.deviceKey == store.selectedNodeKey }) {
            return "\(selected.displayName) · \(selected.status.capitalized)"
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
        case .offline: return "Tap gear to pair Mac daemon"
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

// MARK: - In-Studio Pairing & Project Sheets (iOS)

private struct PositronIOSPairingSheet: View {
    @Environment(\.dismiss) private var dismiss
    @ObservedObject private var settingsService = SettingsService.shared
    @ObservedObject private var store = PositronStore.shared

    @State private var urlDraft: String = "http://192.168.1.10:19850"
    @State private var tokenDraft: String = ""
    @State private var isTesting: Bool = false
    @State private var feedback: String? = nil

    var body: some View {
        let isLcars = settingsService.settings.uiSkin.isLcars
        let p = LCARSPalette.forSkin(settingsService.settings.uiSkin)
        NavigationStack {
            Form {
                Section {
                    TextField("http://192.168.x.x:19850", text: $urlDraft)
                        .keyboardType(.URL)
                        .textInputAutocapitalization(.never)
                        .autocorrectionDisabled()
                        .font(.system(size: 13, design: .monospaced))
                    SecureField("Bearer auth_token", text: $tokenDraft)
                        .textInputAutocapitalization(.never)
                        .autocorrectionDisabled()
                        .font(.system(size: 13, design: .monospaced))
                } header: {
                    Text("LAN Fast Lane (0 Egress)")
                } footer: {
                    Text("Leave blank or off-LAN to use Lean Supabase Control Plane automatically.")
                }

                if let feedback {
                    Section {
                        Text(feedback)
                            .font(.system(size: 12.5))
                            .foregroundColor(store.connectionMode == .localDaemon ? .green : .orange)
                    }
                }
            }
            .scrollContentBackground(isLcars ? .hidden : .visible)
            .background(isLcars ? Color.black : Color.clear)
            .navigationTitle(isLcars ? "PAIR DAEMON" : "Pair Positron Daemon")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) {
                    Button("Cancel") { dismiss() }
                }
                ToolbarItem(placement: .confirmationAction) {
                    Button {
                        testAndSave()
                    } label: {
                        if isTesting {
                            ProgressView()
                        } else {
                            Text("Save & Test").foregroundColor(isLcars ? p.primary : nil)
                        }
                    }
                    .disabled(isTesting)
                }
            }
            .onAppear {
                urlDraft = settingsService.settings.positronDaemonURL
                tokenDraft = settingsService.settings.positronDaemonToken
            }
        }
        .preferredColorScheme(.dark)
    }

    private func testAndSave() {
        isTesting = true
        feedback = nil
        settingsService.update {
            $0.positronEnabled = true
            $0.positronDaemonURL = urlDraft.trimmingCharacters(in: .whitespacesAndNewlines)
            $0.positronDaemonToken = tokenDraft.trimmingCharacters(in: .whitespacesAndNewlines)
        }
        Task { @MainActor in
            await store.refresh(forceQuotaRefresh: true)
            isTesting = false
            if store.connectionMode == .localDaemon {
                feedback = "Connected to \(store.health?.displayName ?? "LAN Node")."
                try? await Task.sleep(nanoseconds: 450_000_000)
                dismiss()
            } else {
                feedback = store.lastError ?? "Daemon unreachable over LAN — using Cloud Control Plane."
            }
        }
    }
}

private struct PositronIOSProjectSheet: View {
    @Environment(\.dismiss) private var dismiss
    @ObservedObject private var store = PositronStore.shared

    let onProjectAdded: (PositronProjectInfo) -> Void

    @State private var newName: String = ""
    @State private var existingPath: String = ""
    @State private var isWorking: Bool = false
    @State private var errorText: String? = nil

    var body: some View {
        NavigationStack {
            Form {
                if store.connectionMode != .localDaemon {
                    Section {
                        Text("Connect directly to your Mac or Windows daemon over LAN to register or create new project folders.")
                            .font(.system(size: 13))
                            .foregroundColor(.secondary)
                    }
                } else {
                    Section("Create New Git Repo") {
                        TextField("e.g. Orbit Lab", text: $newName)
                        Button("Create & Register") {
                            createNew()
                        }
                        .disabled(isWorking || newName.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty)
                    }
                    Section("Register Existing Host Folder") {
                        TextField("/Users/mihai/Source/...", text: $existingPath)
                            .textInputAutocapitalization(.never)
                            .autocorrectionDisabled()
                            .font(.system(size: 13, design: .monospaced))
                        Button("Add to Allowlist") {
                            addExisting()
                        }
                        .disabled(isWorking || existingPath.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty)
                    }
                }
                if let errorText {
                    Section {
                        Text(errorText).foregroundColor(.orange).font(.system(size: 12.5))
                    }
                }
            }
            .navigationTitle("Projects")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .confirmationAction) {
                    Button("Close") { dismiss() }
                }
            }
        }
        .preferredColorScheme(.dark)
    }

    private func createNew() {
        isWorking = true
        errorText = nil
        Task { @MainActor in
            let res = await store.createLocalProject(name: newName.trimmingCharacters(in: .whitespacesAndNewlines))
            isWorking = false
            if let res {
                onProjectAdded(res)
                dismiss()
            } else {
                errorText = store.lastError ?? "Could not create project."
            }
        }
    }

    private func addExisting() {
        isWorking = true
        errorText = nil
        Task { @MainActor in
            let res = await store.addLocalProject(path: existingPath.trimmingCharacters(in: .whitespacesAndNewlines))
            isWorking = false
            if let res {
                onProjectAdded(res)
                dismiss()
            } else {
                errorText = store.lastError ?? "Could not add project."
            }
        }
    }
}
