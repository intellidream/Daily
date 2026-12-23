import SwiftUI
import DailyCore
import AppKit

/// Minimalist Antigravity App-style Agentic Coding Studio for macOS (100% App Sandbox safe).
/// Connects to local `positron-daemon` (0 bytes Supabase egress) with seamless cloud control plane fallback.
public struct PositronMainView: View {
    public let onNavigateBack: (() -> Void)?

    @ObservedObject private var store = PositronStore.shared
    @ObservedObject private var settingsService = SettingsService.shared
    @StateObject private var voice = FeedbackVoiceController()

    @State private var promptDraft: String = ""
    @State private var selectedProjectSlug: String = ""
    @State private var selectedModelId: String = ""
    @State private var selectedMode: PositronExecutionMode = .safeWorktree
    @State private var useWorktree: Bool = true
    @State private var isCreatingNew: Bool = true
    @State private var showInspector: Bool = true
    @State private var didApplyInitialWidthRule: Bool = false
    @State private var inspectorTab: Int = 0 // 0 = Diff & Worktree, 1 = Quotas & Providers
    @State private var missionFilter: Int = 0 // 0 = All, 1 = Active, 2 = Approval
    @State private var showSetupSheet: Bool = false
    @State private var showProjectSheet: Bool = false
    @State private var showThoughts: Bool = false
    @State private var actionFeedback: String? = nil
    @State private var stagedContextLabel: String? = nil
    @State private var isVeilPeeking: Bool = false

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
        if let p = store.projects.first(where: { $0.slug == selectedProjectSlug }) {
            return p.displayName
        }
        return store.projects.first?.displayName ?? "Project"
    }

    private var currentModelLabel: String {
        if store.selectedProviderId == "auto" {
            return "Smart Router"
        }
        if let found = store.activeModels.first(where: { $0.id == selectedModelId }) {
            return found.name
        }
        return store.activeModels.first?.name ?? (selectedModelId.isEmpty ? "Default" : selectedModelId)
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
        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        let p = LCARSPalette.forSkin(skin)
        return GeometryReader { geo in
            let totalW = geo.size.width
            let railW: CGFloat = totalW < 1050 ? 232 : 252
            let drawerW: CGFloat = totalW < 1180 ? 276 : 304

            HStack(spacing: 0) {
                missionRail
                    .frame(width: railW)
                    .background(isLcars ? Color.black : Color.black.opacity(0.22))
                    .overlay(alignment: .trailing) {
                        Rectangle()
                            .fill(isLcars ? p.primary.opacity(0.45) : Color.white.opacity(0.08))
                            .frame(width: isLcars ? 2 : 1)
                    }

                centerCanvas
                    .frame(minWidth: 420, maxWidth: .infinity, maxHeight: .infinity)
                    .background(isLcars ? Color.black : Color.clear)

                if showInspector {
                    Rectangle()
                        .fill(isLcars ? p.secondary.opacity(0.45) : Color.white.opacity(0.08))
                        .frame(width: isLcars ? 2 : 1)
                    auxiliaryDrawer
                        .frame(width: drawerW)
                        .background(isLcars ? Color.black : Color.black.opacity(0.18))
                        .transition(.move(edge: .trailing).combined(with: .opacity))
                }
            }
            .onAppear {
                if !didApplyInitialWidthRule {
                    didApplyInitialWidthRule = true
                    if totalW > 0 && totalW < 1080 {
                        showInspector = false
                    }
                }
            }
        }
        .background(isLcars ? Color.black : Color.clear)
        .frame(maxWidth: .infinity, maxHeight: .infinity)
        .sheet(isPresented: $showSetupSheet) {
            PositronSetupSheet()
        }
        .sheet(isPresented: $showProjectSheet) {
            PositronProjectSheet { added in
                selectedProjectSlug = added.slug
                actionFeedback = "Project '\(added.displayName)' ready & synced."
            }
        }
        .task {
            selectedModelId = settingsService.settings.positronDefaultModel
            if let m = PositronExecutionMode(rawValue: settingsService.settings.positronDefaultMode) {
                selectedMode = m
            }
            await store.refresh()
            if selectedProjectSlug.isEmpty {
                selectedProjectSlug = store.projects.first?.slug ?? ""
            }
            if selectedModelId.isEmpty {
                selectedModelId = store.activeModels.first?.id ?? ""
            }
            if let staged = store.consumeStagedDraft() {
                promptDraft = staged.prompt
                stagedContextLabel = staged.contextLabel
                isCreatingNew = true
            }
            if let sel = store.selectedMissionId, store.connectionMode == .localDaemon {
                await store.loadDiff(missionId: sel)
            }
        }
        .onChange(of: store.stagedDraftPrompt) { _, _ in
            if let staged = store.consumeStagedDraft() {
                promptDraft = staged.prompt
                stagedContextLabel = staged.contextLabel
                isCreatingNew = true
            }
        }
        .onDisappear {
            voice.stopRecording()
            store.disconnectStream()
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
    }

    // MARK: - Left Mission Rail

    private var missionRail: some View {
        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        let p = LCARSPalette.forSkin(skin)
        return VStack(alignment: .leading, spacing: 10) {
            HStack(spacing: 8) {
                if let onNavigateBack {
                    Button {
                        if isLcars { LCARSSoundEngine.shared.play(.back) }
                        onNavigateBack()
                    } label: {
                        if isLcars {
                            HStack(spacing: 3) {
                                Image(systemName: "chevron.left").font(.system(size: 10.5, weight: .black))
                                Text("BACK").font(.lcars(size: 10.5, weight: .bold))
                            }
                            .foregroundColor(p.textOnPill)
                            .padding(.horizontal, 9)
                            .frame(height: 26)
                            .background(UnevenRoundedRectangle(topLeadingRadius: 13, bottomLeadingRadius: 13, bottomTrailingRadius: 3, topTrailingRadius: 3, style: .continuous).fill(p.primary))
                        } else {
                            Image(systemName: "chevron.left")
                                .font(.system(size: 12, weight: .semibold))
                                .foregroundColor(.white.opacity(0.75))
                                .frame(width: 26, height: 26)
                                .background(Color.white.opacity(0.08), in: Circle())
                        }
                    }
                    .buttonStyle(.plain)
                    .help("Back to Dashboard")
                }
                Image(systemName: "cpu.fill")
                    .foregroundColor(isLcars ? p.primary : Color(hex: "#38BDF8"))
                Text(isLcars ? "POSITRON" : "Positron")
                    .font(isLcars ? .lcars(size: 15, weight: .bold) : .system(size: 16, weight: .bold, design: .rounded))
                    .foregroundColor(isLcars ? p.primary : .white)
                Spacer()
                Button {
                    if isLcars { LCARSSoundEngine.shared.play(.scan) }
                    Task { await store.refresh(forceQuotaRefresh: true) }
                } label: {
                    Image(systemName: "arrow.clockwise")
                        .font(.system(size: 12, weight: .semibold))
                        .foregroundColor(isLcars ? p.secondary : .white.opacity(0.7))
                        .rotationEffect(.degrees(store.isRefreshing ? 360 : 0))
                        .animation(store.isRefreshing ? .linear(duration: 0.9).repeatForever(autoreverses: false) : .default, value: store.isRefreshing)
                }
                .buttonStyle(.plain)
                .help("Refresh nodes, quotas & missions")
            }
            .padding(.horizontal, 14)
            .padding(.top, isLcars ? 12 : 34)

            if isLcars {
                LCARSSegmentedRule(palette: p, height: 3, label: "ENG // POSITRON", rightEndCap: true)
                    .padding(.horizontal, 14)
            }

            // Connection pill
            Button {
                showSetupSheet = true
            } label: {
                HStack(spacing: 6) {
                    Circle()
                        .fill(connectionColor)
                        .frame(width: 7, height: 7)
                    Text(connectionLabel)
                        .font(.system(size: 11, weight: .semibold))
                        .foregroundColor(isLcars ? p.textPrimary : .white.opacity(0.9))
                        .lineLimit(1)
                    Spacer()
                    Image(systemName: "gearshape")
                        .font(.system(size: 10))
                        .foregroundColor(isLcars ? p.secondary : .white.opacity(0.55))
                }
                .padding(.horizontal, 10)
                .padding(.vertical, 7)
                .background(isLcars ? p.surfaceElevated : Color.white.opacity(0.07), in: RoundedRectangle(cornerRadius: 8))
                .overlay {
                    if isLcars {
                        RoundedRectangle(cornerRadius: 8).strokeBorder(p.secondary.opacity(0.45), lineWidth: 1)
                    }
                }
            }
            .buttonStyle(.plain)
            .padding(.horizontal, 12)

            // Node selector (when multiple nodes or cloud mode)
            if store.nodes.count > 1 || store.connectionMode == .cloudControlPlane {
                nodeSelectorMenu(isLcars: isLcars, palette: p)
                    .padding(.horizontal, 12)
            }

            Button {
                if isLcars { LCARSSoundEngine.shared.play(.engage) }
                isCreatingNew = true
                store.selectedMissionId = nil
                store.disconnectStream()
            } label: {
                HStack(spacing: 6) {
                    Image(systemName: "plus.circle.fill")
                    Text(isLcars ? "NEW MISSION" : "New Mission")
                        .font(isLcars ? .lcars(size: 12, weight: .bold) : .system(size: 12, weight: .semibold))
                    Spacer()
                }
                .foregroundColor(isLcars ? p.textOnPill : .black)
                .padding(.horizontal, 12)
                .padding(.vertical, 8)
                .background(
                    isLcars
                        ? AnyShape(UnevenRoundedRectangle(topLeadingRadius: 3, bottomLeadingRadius: 3, bottomTrailingRadius: 14, topTrailingRadius: 14, style: .continuous)).fill(p.primary)
                        : AnyShape(RoundedRectangle(cornerRadius: 10)).fill(ThemeColors.accentCyan)
                )
            }
            .buttonStyle(.plain)
            .padding(.horizontal, 12)

            // Mission Filter Pills
            HStack(spacing: 5) {
                missionFilterPill(title: "All", count: nil, tag: 0, isLcars: isLcars, palette: p)
                missionFilterPill(title: "Active", count: activeMissionCount > 0 ? activeMissionCount : nil, tag: 1, isLcars: isLcars, palette: p)
                missionFilterPill(title: "Approval", count: awaitingApprovalCount > 0 ? awaitingApprovalCount : nil, tag: 2, isLcars: isLcars, palette: p, highlightCount: awaitingApprovalCount > 0)
            }
            .padding(.horizontal, 12)

            Rectangle()
                .fill(isLcars ? p.primary.opacity(0.35) : Color.white.opacity(0.08))
                .frame(height: 1)
                .padding(.horizontal, 12)

            ScrollView(.vertical, showsIndicators: false) {
                LazyVStack(spacing: 6) {
                    if filteredMissions.isEmpty {
                        VStack(spacing: 6) {
                            Image(systemName: "sparkles")
                                .font(.system(size: 20))
                                .foregroundColor(.white.opacity(0.25))
                            Text(missionFilter == 0 ? "No missions yet.\nStart one below or dictate from Watch." : "No missions match this filter.")
                                .font(.system(size: 11))
                                .foregroundColor(isLcars ? p.textMuted : .white.opacity(0.45))
                                .multilineTextAlignment(.center)
                        }
                        .padding(.top, 36)
                        .padding(.horizontal, 16)
                    } else {
                        ForEach(filteredMissions) { ms in
                            missionRow(ms)
                        }
                    }
                }
                .padding(.horizontal, 10)
                .padding(.bottom, 22)
            }
        }
    }

    private func nodeSelectorMenu(isLcars: Bool, palette p: LCARSPalette) -> some View {
        let activeNode = store.nodes.first(where: { $0.deviceKey == store.selectedNodeKey }) ?? store.nodes.first
        return Menu {
            ForEach(store.nodes, id: \.deviceKey) { node in
                Button {
                    store.selectNode(node.deviceKey)
                } label: {
                    HStack {
                        Text("\(node.displayName) · \(node.status.capitalized)")
                        if node.deviceKey == store.selectedNodeKey {
                            Image(systemName: "checkmark")
                        }
                    }
                }
            }
            Divider()
            Button("Pair Local Daemon…") {
                showSetupSheet = true
            }
        } label: {
            HStack(spacing: 6) {
                Circle()
                    .fill((activeNode?.status.lowercased() == "online") ? Color.green : Color.gray)
                    .frame(width: 6, height: 6)
                Text(activeNode?.displayName ?? "Select Node")
                    .font(isLcars ? .lcars(size: 11, weight: .bold) : .system(size: 11, weight: .semibold))
                    .foregroundColor(isLcars ? p.textPrimary : .white.opacity(0.88))
                    .lineLimit(1)
                Spacer()
                Image(systemName: "chevron.up.chevron.down")
                    .font(.system(size: 9, weight: .semibold))
                    .foregroundColor(.white.opacity(0.5))
            }
            .padding(.horizontal, 10)
            .padding(.vertical, 6)
            .background(isLcars ? p.surfaceElevated : Color.white.opacity(0.06), in: RoundedRectangle(cornerRadius: 8))
        }
        .menuStyle(.borderlessButton)
    }

    private func missionFilterPill(title: String, count: Int?, tag: Int, isLcars: Bool, palette p: LCARSPalette, highlightCount: Bool = false) -> some View {
        let selected = missionFilter == tag
        return Button {
            if isLcars { LCARSSoundEngine.shared.play(.tap) }
            missionFilter = tag
        } label: {
            HStack(spacing: 4) {
                Text(isLcars ? title.uppercased() : title)
                    .font(isLcars ? .lcars(size: 9.5, weight: .bold) : .system(size: 10.5, weight: .semibold))
                    .lineLimit(1)
                if let count {
                    Text("\(count)")
                        .font(.system(size: 9, weight: .bold, design: .monospaced))
                        .foregroundColor(highlightCount ? .black : (selected ? .black : .white.opacity(0.85)))
                        .padding(.horizontal, 4)
                        .padding(.vertical, 1)
                        .background(highlightCount ? Color.orange : Color.white.opacity(selected ? 0.45 : 0.16), in: Capsule())
                }
            }
            .foregroundColor(selected ? (isLcars ? p.textOnPill : .black) : (isLcars ? p.textMuted : .white.opacity(0.75)))
            .frame(maxWidth: .infinity)
            .padding(.vertical, 5)
            .background(
                selected
                    ? (isLcars ? p.primary : ThemeColors.accentCyan)
                    : (isLcars ? p.surfaceElevated : Color.white.opacity(0.06)),
                in: Capsule()
            )
        }
        .buttonStyle(.plain)
    }

    private func missionRow(_ ms: PositronMission) -> some View {
        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        let p = LCARSPalette.forSkin(skin)
        let isSelected = !isCreatingNew && store.selectedMissionId == ms.id
        let sColor = statusColor(ms.status, isLcars: isLcars, palette: p)
        return Button {
            if isLcars { LCARSSoundEngine.shared.play(.tap) }
            isCreatingNew = false
            store.selectedMissionId = ms.id
        } label: {
            VStack(alignment: .leading, spacing: 5) {
                HStack(spacing: 6) {
                    Image(systemName: ms.status.iconName)
                        .font(.system(size: 10, weight: .bold))
                        .foregroundColor(sColor)
                    Text(masked(ms.displayTitle, label: "Mission ••••"))
                        .font(isLcars ? .lcars(size: 12, weight: .bold) : .system(size: 12, weight: .semibold))
                        .foregroundColor(isLcars ? p.textPrimary : .white)
                        .lineLimit(1)
                }
                HStack(spacing: 5) {
                    Text(masked(ms.projectSlug, label: "repo"))
                        .font(.system(size: 10, weight: .medium, design: .monospaced))
                        .foregroundColor((isLcars ? p.accentInfo : ThemeColors.accentCyan).opacity(0.9))
                        .lineLimit(1)
                    Text(providerShortBadge(ms.provider))
                        .font(.system(size: 8.5, weight: .bold, design: .monospaced))
                        .foregroundColor(isLcars ? p.secondary : .white.opacity(0.75))
                        .padding(.horizontal, 5)
                        .padding(.vertical, 1.5)
                        .background((isLcars ? p.secondary : Color.white).opacity(isLcars ? 0.16 : 0.1), in: Capsule())
                    Spacer(minLength: 2)
                }
            }
            .padding(10)
            .padding(.leading, isLcars ? 4 : 0)
            .frame(maxWidth: .infinity, alignment: .leading)
            .background {
                if isLcars {
                    UnevenRoundedRectangle(topLeadingRadius: 2, bottomLeadingRadius: 2, bottomTrailingRadius: 10, topTrailingRadius: 10, style: .continuous)
                        .fill(isSelected ? sColor.opacity(0.18) : p.surfaceElevated)
                } else {
                    RoundedRectangle(cornerRadius: 10, style: .continuous)
                        .fill(isSelected ? ThemeColors.accentCyan.opacity(0.18) : Color.white.opacity(0.04))
                }
            }
            .overlay(alignment: .leading) {
                if isLcars {
                    Rectangle().fill(sColor).frame(width: 4)
                }
            }
            .overlay {
                if isLcars {
                    if isSelected {
                        UnevenRoundedRectangle(topLeadingRadius: 2, bottomLeadingRadius: 2, bottomTrailingRadius: 10, topTrailingRadius: 10, style: .continuous)
                            .strokeBorder(sColor.opacity(0.7), lineWidth: 1.5)
                    }
                } else {
                    RoundedRectangle(cornerRadius: 10, style: .continuous)
                        .strokeBorder(isSelected ? ThemeColors.accentCyan.opacity(0.45) : Color.clear, lineWidth: 1)
                }
            }
        }
        .buttonStyle(.plain)
    }

    // MARK: - Center Canvas

    private var centerCanvas: some View {
        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        let p = LCARSPalette.forSkin(skin)
        return VStack(spacing: 0) {
            quotaHeaderStrip
                .padding(.horizontal, 16)
                .padding(.top, isLcars ? 10 : 32)
                .padding(.bottom, 10)
                .background(isLcars ? Color.black : Color.white.opacity(0.03))
                .overlay(alignment: .bottom) {
                    Rectangle().fill(isLcars ? p.secondary.opacity(0.45) : Color.white.opacity(0.08)).frame(height: isLcars ? 2 : 1)
                }

            ScrollView(.vertical, showsIndicators: true) {
                VStack(alignment: .leading, spacing: 14) {
                    if let err = store.lastError, !err.isEmpty {
                        HStack(spacing: 8) {
                            Image(systemName: "exclamationmark.triangle.fill")
                                .foregroundColor(isLcars ? p.alert : .orange)
                            Text(err)
                                .font(.system(size: 12))
                                .foregroundColor(isLcars ? p.textPrimary : .white.opacity(0.9))
                            Spacer()
                            Button("Setup") { showSetupSheet = true }
                                .buttonStyle(.plain)
                                .font(isLcars ? .lcars(size: 11, weight: .bold) : .system(size: 11, weight: .bold))
                                .foregroundColor(isLcars ? p.primary : ThemeColors.accentCyan)
                            Button {
                                store.clearError()
                            } label: {
                                Image(systemName: "xmark")
                                    .font(.system(size: 10, weight: .bold))
                                    .foregroundColor(.white.opacity(0.6))
                            }
                            .buttonStyle(.plain)
                        }
                        .padding(10)
                        .background((isLcars ? p.alert : Color.orange).opacity(0.12), in: RoundedRectangle(cornerRadius: 10))
                    }

                    if let actionFeedback {
                        HStack {
                            Image(systemName: "checkmark.circle.fill")
                                .font(.system(size: 11))
                            Text(actionFeedback)
                                .font(.system(size: 11, weight: .semibold))
                            Spacer()
                            Button {
                                self.actionFeedback = nil
                            } label: {
                                Image(systemName: "xmark").font(.system(size: 9, weight: .bold))
                            }
                            .buttonStyle(.plain)
                        }
                        .foregroundColor(isLcars ? p.success : .green)
                        .padding(.horizontal, 10)
                        .padding(.vertical, 6)
                        .background((isLcars ? p.success : Color.green).opacity(0.12), in: RoundedRectangle(cornerRadius: 8))
                    }

                    if !isCreatingNew, let ms = store.selectedMission {
                        missionDetailCanvas(ms)
                    } else {
                        emptyComposerCanvas
                    }
                }
                .padding(18)
                .frame(maxWidth: .infinity, alignment: .leading)
            }

            Rectangle().fill(isLcars ? p.primary.opacity(0.45) : Color.white.opacity(0.08)).frame(height: isLcars ? 2 : 1)
            promptComposer
                .padding(.horizontal, 16)
                .padding(.top, 12)
                .padding(.bottom, isLcars ? 14 : 24)
                .background(isLcars ? Color.black : Color.black.opacity(0.24))
        }
    }

    private var quotaHeaderStrip: some View {
        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        let p = LCARSPalette.forSkin(skin)
        return HStack(spacing: 10) {
            ScrollView(.horizontal, showsIndicators: false) {
                HStack(spacing: 8) {
                    if let q = store.quotas {
                        if let g5 = q.geminiFiveHourPct {
                            miniQuotaPill(label: isLcars ? "GEMINI 5H" : "Gemini 5h", pct: g5, color: isLcars ? p.primary : ThemeColors.accentCyan)
                        }
                        if let gw = q.geminiWeeklyPct {
                            miniQuotaPill(label: isLcars ? "GEMINI WK" : "Gemini Wk", pct: gw, color: isLcars ? p.secondary : Color(hex: "#818CF8"))
                        }
                        if let tp = q.thirdPartyFiveHourPct {
                            miniQuotaPill(label: isLcars ? "CLAUDE/GPT" : "Claude/GPT", pct: tp, color: isLcars ? p.accentInfo : Color(hex: "#34D399"))
                        }
                    } else {
                        Text(isLcars ? "CONNECT DAEMON TO LOAD LIVE QUOTAS" : "Connect daemon to load live quotas")
                            .font(isLcars ? .lcars(size: 11, weight: .medium) : .system(size: 11))
                            .foregroundColor(isLcars ? p.textMuted : .white.opacity(0.5))
                    }
                }
            }
            if settingsService.settings.isLoreenVeilActiveForTagdos || settingsService.settings.isLoreenVeilActiveForNotes {
                Button {
                    isVeilPeeking.toggle()
                } label: {
                    Image(systemName: isVeilPeeking ? "eye.fill" : "eye.slash.fill")
                        .font(.system(size: 12, weight: .semibold))
                        .foregroundColor(isVeilPeeking ? (isLcars ? p.accentInfo : ThemeColors.accentCyan) : (isLcars ? p.primary : .orange))
                        .frame(width: 26, height: 26)
                        .background(Color.white.opacity(0.06), in: Circle())
                }
                .buttonStyle(.plain)
                .help("Temporarily peek behind Loreen Veil")
            }
            Button {
                if isLcars { LCARSSoundEngine.shared.play(.tap) }
                withAnimation(.easeInOut(duration: 0.2)) { showInspector.toggle() }
            } label: {
                Image(systemName: "sidebar.right")
                    .font(.system(size: 13, weight: .semibold))
                    .foregroundColor(showInspector ? (isLcars ? p.primary : ThemeColors.accentCyan) : .white.opacity(0.65))
                    .frame(width: 26, height: 26)
                    .background(showInspector ? (isLcars ? p.primary : ThemeColors.accentCyan).opacity(0.14) : Color.white.opacity(0.06), in: RoundedRectangle(cornerRadius: 7))
            }
            .buttonStyle(.plain)
            .help("Toggle Diff & Quotas Drawer")
        }
    }

    private func miniQuotaPill(label: String, pct: Int, color: Color) -> some View {
        let isLcars = settingsService.settings.uiSkin.isLcars
        return HStack(spacing: 6) {
            Text(label)
                .font(isLcars ? .lcars(size: 10, weight: .bold) : .system(size: 10, weight: .semibold))
                .foregroundColor(.white.opacity(0.75))
                .lineLimit(1)
            GeometryReader { geo in
                ZStack(alignment: .leading) {
                    Capsule().fill(Color.white.opacity(0.12))
                    Capsule().fill(pct < 25 ? .orange : color)
                        .frame(width: max(2, geo.size.width * CGFloat(min(max(pct, 0), 100)) / 100))
                }
            }
            .frame(width: 44, height: 6)
            Text("\(pct)%")
                .font(isLcars ? .lcarsNumeric(size: 10, weight: .bold) : .system(size: 10, weight: .bold, design: .monospaced))
                .foregroundColor(.white)
        }
        .fixedSize(horizontal: true, vertical: false)
        .padding(.horizontal, 9)
        .padding(.vertical, 5)
        .background(isLcars ? color.opacity(0.14) : Color.white.opacity(0.06), in: Capsule())
    }

    private var emptyComposerCanvas: some View {
        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        let p = LCARSPalette.forSkin(skin)
        return VStack(alignment: .leading, spacing: 18) {
            if isLcars {
                LCARSSegmentedRule(palette: p, height: 3, label: "MISSION CONTROL // DISPATCH", rightEndCap: true)
            }
            HStack(spacing: 12) {
                Image(systemName: "cpu.fill")
                    .font(.system(size: 28))
                    .foregroundStyle(
                        isLcars
                            ? AnyShapeStyle(p.primary)
                            : AnyShapeStyle(LinearGradient(colors: [ThemeColors.accentCyan, Color(hex: "#818CF8")], startPoint: .topLeading, endPoint: .bottomTrailing))
                    )
                VStack(alignment: .leading, spacing: 3) {
                    Text(isLcars ? "POSITRON MISSION CONTROL" : "Positron Mission Control")
                        .font(isLcars ? .lcars(size: 20, weight: .bold) : .system(size: 20, weight: .bold, design: .rounded))
                        .foregroundColor(isLcars ? p.primary : .white)
                    Text(isLcars ? "ISOLATED GIT WORKTREES · LIVE STREAMING · ZERO SUPABASE EGRESS" : "Isolated Git worktrees · Live streaming · Zero Supabase egress")
                        .font(isLcars ? .lcars(size: 11, weight: .medium) : .system(size: 12))
                        .foregroundColor(isLcars ? p.textMuted : .white.opacity(0.6))
                }
            }
            .padding(.top, isLcars ? 10 : 20)

            LazyVGrid(columns: [GridItem(.adaptive(minimum: 165), spacing: 10)], spacing: 10) {
                quickSuggestion("Inspect build health", prompt: "Inspect the current branch status and summarize any pending build or test risks.", index: 0)
                quickSuggestion("Review recent changes", prompt: "Summarize the last 5 git commits and flag any potential regressions.", index: 1)
                quickSuggestion("Plan next refactor", prompt: "Propose a lean refactoring plan without editing any files.", index: 2)
            }

            if !store.providers.isEmpty {
                VStack(alignment: .leading, spacing: 8) {
                    Text(isLcars ? "DETECTED ENGINES" : "Detected Engines")
                        .font(isLcars ? .lcars(size: 10.5, weight: .bold) : .system(size: 11, weight: .semibold))
                        .foregroundColor(isLcars ? p.secondary : .white.opacity(0.6))
                    LazyVGrid(columns: [GridItem(.adaptive(minimum: 130), spacing: 8)], spacing: 8) {
                        ForEach(store.providers) { prov in
                            HStack(spacing: 6) {
                                Circle()
                                    .fill(prov.available ? (isLcars ? p.success : Color.green) : Color.white.opacity(0.25))
                                    .frame(width: 7, height: 7)
                                Text(prov.name)
                                    .font(.system(size: 11, weight: .medium))
                                    .foregroundColor(prov.available ? (isLcars ? p.textPrimary : .white.opacity(0.9)) : .white.opacity(0.45))
                                    .lineLimit(1)
                                Spacer(minLength: 0)
                            }
                            .padding(.horizontal, 10)
                            .padding(.vertical, 6)
                            .background(isLcars ? p.surfaceElevated : Color.white.opacity(0.05), in: RoundedRectangle(cornerRadius: 8))
                        }
                    }
                }
                .padding(.top, 4)
            }
        }
    }

    private func quickSuggestion(_ title: String, prompt: String, index: Int = 0) -> some View {
        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        let p = LCARSPalette.forSkin(skin)
        let accent = p.pillColor(forIndex: index)
        return Button {
            if isLcars { LCARSSoundEngine.shared.play(.tap) }
            promptDraft = prompt
            if title.contains("Plan") { selectedMode = .plan }
        } label: {
            Text(isLcars ? title.uppercased() : title)
                .font(isLcars ? .lcars(size: 11.5, weight: .bold) : .system(size: 12, weight: .semibold))
                .foregroundColor(isLcars ? p.textPrimary : .white.opacity(0.88))
                .frame(maxWidth: .infinity, alignment: .leading)
                .padding(.horizontal, 12)
                .padding(.vertical, 10)
                .padding(.leading, isLcars ? 4 : 0)
                .background {
                    if isLcars {
                        UnevenRoundedRectangle(topLeadingRadius: 2, bottomLeadingRadius: 2, bottomTrailingRadius: 10, topTrailingRadius: 10, style: .continuous)
                            .fill(p.surfaceElevated)
                    } else {
                        RoundedRectangle(cornerRadius: 10).fill(Color.white.opacity(0.06))
                    }
                }
                .overlay(alignment: .leading) {
                    if isLcars {
                        Rectangle().fill(accent).frame(width: 4)
                    }
                }
                .overlay {
                    if !isLcars {
                        RoundedRectangle(cornerRadius: 10).strokeBorder(Color.white.opacity(0.1), lineWidth: 1)
                    }
                }
        }
        .buttonStyle(.plain)
    }

    @ViewBuilder
    private func missionDetailCanvas(_ ms: PositronMission) -> some View {
        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        let p = LCARSPalette.forSkin(skin)
        let sColor = statusColor(ms.status, isLcars: isLcars, palette: p)
        VStack(alignment: .leading, spacing: 14) {
            // Mission header
            HStack(alignment: .top, spacing: 10) {
                VStack(alignment: .leading, spacing: 5) {
                    HStack(spacing: 8) {
                        Text(masked(ms.displayTitle, label: "Hidden Mission"))
                            .font(isLcars ? .lcars(size: 17, weight: .bold) : .system(size: 17, weight: .bold))
                            .foregroundColor(isLcars ? p.primary : .white)
                        Text(isLcars ? ms.status.displayName.uppercased() : ms.status.displayName)
                            .font(isLcars ? .lcars(size: 10, weight: .bold) : .system(size: 10, weight: .bold))
                            .foregroundColor(isLcars ? p.textOnPill : sColor)
                            .padding(.horizontal, 8)
                            .padding(.vertical, 3)
                            .background((isLcars ? sColor : sColor.opacity(0.16)), in: Capsule())
                    }
                    HStack(spacing: 10) {
                        Label(masked(ms.projectSlug, label: "repo"), systemImage: "folder.fill")
                        Label(ms.provider.capitalized, systemImage: "cpu")
                        if let m = ms.model, !m.isEmpty { Label(m, systemImage: "sparkles") }
                        Label(ms.mode.shortName, systemImage: ms.mode.iconName)
                        if let tok = ms.usage?.totalTokens, tok > 0 {
                            Text("\(tok) tok")
                                .font(.system(size: 10, design: .monospaced))
                        }
                    }
                    .font(.system(size: 11))
                    .foregroundColor(isLcars ? p.textMuted : .white.opacity(0.62))
                }
                Spacer()
                if store.connectionMode == .localDaemon {
                    Menu {
                        ForEach(["antigravity", "ollama", "claude", "copilot", "codex"], id: \.self) { target in
                            if target != ms.provider {
                                Button("Continue on \(target.capitalized)") {
                                    Task {
                                        if await store.handoffMission(missionId: ms.id, toProvider: target) != nil {
                                            actionFeedback = "Handed off mission to \(target.capitalized)."
                                        }
                                    }
                                }
                            }
                        }
                    } label: {
                        Label(isLcars ? "HANDOFF" : "Handoff", systemImage: "arrow.triangle.swap")
                            .font(isLcars ? .lcars(size: 10.5, weight: .bold) : .system(size: 11, weight: .semibold))
                            .foregroundColor(isLcars ? p.accentInfo : ThemeColors.accentCyan)
                            .padding(.horizontal, 10)
                            .padding(.vertical, 5)
                            .background((isLcars ? p.accentInfo : ThemeColors.accentCyan).opacity(0.14), in: Capsule())
                    }
                    .menuStyle(.borderlessButton)
                    .fixedSize()
                }
                if !ms.status.isTerminal && store.connectionMode == .localDaemon {
                    Button {
                        Task { await store.cancel(missionId: ms.id) }
                    } label: {
                        Label(isLcars ? "STOP" : "Stop", systemImage: "stop.circle.fill")
                            .font(isLcars ? .lcars(size: 10.5, weight: .bold) : .system(size: 11, weight: .semibold))
                            .foregroundColor(isLcars ? p.alert : .red)
                            .padding(.horizontal, 10)
                            .padding(.vertical, 5)
                            .background((isLcars ? p.alert : Color.red).opacity(0.14), in: Capsule())
                    }
                    .buttonStyle(.plain)
                }
            }

            // Approval Card (Human-in-the-Loop)
            if let approval = ms.pendingApproval {
                approvalCard(ms, approval: approval)
            }

            // Historical turns
            if let turns = ms.turns, !turns.isEmpty {
                ForEach(turns) { turn in
                    turnView(turn)
                }
            } else {
                userBubble(ms.promptText)
                if let summary = ms.summaryMarkdown, !summary.isEmpty {
                    agentBubble(summary)
                } else if ms.status == .queued || ms.status == .running {
                    HStack(spacing: 8) {
                        ProgressView().scaleEffect(0.7)
                        Text("Waiting for agent summary…")
                            .font(.system(size: 12))
                            .foregroundColor(isLcars ? p.textMuted : .white.opacity(0.6))
                    }
                }
            }

            // Live Streaming Overlay
            if !ms.status.isTerminal && (!store.streamingThoughts.isEmpty || !store.streamingText.isEmpty || !store.streamingTools.isEmpty) {
                if !store.streamingThoughts.isEmpty {
                    DisclosureGroup("Thinking", isExpanded: $showThoughts) {
                        Text(store.streamingThoughts)
                            .font(.system(size: 11, design: .monospaced))
                            .foregroundColor(isLcars ? p.textMuted : .white.opacity(0.65))
                            .textSelection(.enabled)
                    }
                    .font(isLcars ? .lcars(size: 11, weight: .bold) : .system(size: 11, weight: .semibold))
                    .foregroundColor(isLcars ? p.secondary : .white.opacity(0.7))
                    .padding(10)
                    .background(isLcars ? p.surfaceElevated : Color.white.opacity(0.04), in: RoundedRectangle(cornerRadius: 10))
                }
                if !store.streamingTools.isEmpty {
                    VStack(alignment: .leading, spacing: 4) {
                        ForEach(store.streamingTools) { tool in
                            HStack(spacing: 6) {
                                Image(systemName: tool.status == "completed" ? "checkmark.circle.fill" : (tool.status == "failed" ? "xmark.circle.fill" : "gearshape.fill"))
                                    .foregroundColor(tool.status == "completed" ? (isLcars ? p.success : .green) : (tool.status == "failed" ? (isLcars ? p.alert : .red) : (isLcars ? p.accentInfo : ThemeColors.accentCyan)))
                                    .font(.system(size: 10))
                                Text(tool.title)
                                    .font(.system(size: 11, weight: .medium, design: .monospaced))
                                    .foregroundColor(isLcars ? p.textPrimary : .white.opacity(0.85))
                                    .lineLimit(1)
                            }
                            .padding(.horizontal, 8)
                            .padding(.vertical, 4)
                            .background(isLcars ? p.surfaceElevated : Color.white.opacity(0.05), in: RoundedRectangle(cornerRadius: 6))
                        }
                    }
                }
                if !store.streamingText.isEmpty {
                    agentBubble(store.streamingText)
                }
            }
        }
    }

    private func approvalCard(_ ms: PositronMission, approval: PositronPendingApproval) -> some View {
        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        let p = LCARSPalette.forSkin(skin)
        let accent = isLcars ? p.primary : Color.orange
        return VStack(alignment: .leading, spacing: 10) {
            HStack(spacing: 8) {
                Image(systemName: "hand.raised.fill")
                    .foregroundColor(accent)
                Text(isLcars ? approval.title.uppercased() : approval.title)
                    .font(isLcars ? .lcars(size: 12.5, weight: .bold) : .system(size: 13, weight: .bold))
                    .foregroundColor(isLcars ? p.primary : .white)
                Spacer()
                if let risk = approval.riskLevel {
                    Text(risk.uppercased())
                        .font(.system(size: 9, weight: .bold))
                        .foregroundColor(risk == "high" ? (isLcars ? p.alert : .red) : accent)
                        .padding(.horizontal, 7)
                        .padding(.vertical, 3)
                        .background((risk == "high" ? (isLcars ? p.alert : Color.red) : accent).opacity(0.18), in: Capsule())
                }
            }
            if let cmd = approval.commandPreview, !cmd.isEmpty {
                Text(cmd)
                    .font(.system(size: 11, design: .monospaced))
                    .foregroundColor(isLcars ? p.accentInfo : ThemeColors.accentCyan)
                    .textSelection(.enabled)
                    .padding(8)
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .background(Color.black.opacity(isLcars ? 0.75 : 0.35), in: RoundedRectangle(cornerRadius: 8))
            }
            HStack(spacing: 8) {
                Button {
                    if isLcars { LCARSSoundEngine.shared.play(.confirm) }
                    Task { await store.approve(missionId: ms.id, requestId: approval.requestId, decision: "allow") }
                } label: {
                    Text(isLcars ? "APPROVE" : "Approve")
                        .font(isLcars ? .lcars(size: 11.5, weight: .bold) : .system(size: 12, weight: .bold))
                        .foregroundColor(isLcars ? p.textOnPill : .black)
                        .padding(.horizontal, 14)
                        .padding(.vertical, 6)
                        .background(Capsule().fill(isLcars ? p.success : Color.green))
                }
                .buttonStyle(.plain)

                Button {
                    if isLcars { LCARSSoundEngine.shared.play(.confirm) }
                    Task { await store.approve(missionId: ms.id, requestId: approval.requestId, decision: "allow_session") }
                } label: {
                    Text(isLcars ? "ALLOW SESSION" : "Allow Session")
                        .font(isLcars ? .lcars(size: 11, weight: .bold) : .system(size: 12, weight: .semibold))
                        .foregroundColor(isLcars ? p.textPrimary : .white)
                        .padding(.horizontal, 12)
                        .padding(.vertical, 6)
                        .background(Capsule().fill(isLcars ? p.surfaceElevated : Color.white.opacity(0.12)))
                        .overlay {
                            if isLcars { Capsule().strokeBorder(p.secondary.opacity(0.6), lineWidth: 1) }
                        }
                }
                .buttonStyle(.plain)

                Button {
                    if isLcars { LCARSSoundEngine.shared.play(.alert) }
                    Task { await store.approve(missionId: ms.id, requestId: approval.requestId, decision: "deny") }
                } label: {
                    Text(isLcars ? "DENY" : "Deny")
                        .font(isLcars ? .lcars(size: 11.5, weight: .bold) : .system(size: 12, weight: .semibold))
                        .foregroundColor(isLcars ? p.textOnPill : .red)
                        .padding(.horizontal, 12)
                        .padding(.vertical, 6)
                        .background(Capsule().fill(isLcars ? p.alert : Color.red.opacity(0.16)))
                }
                .buttonStyle(.plain)
            }
        }
        .padding(12)
        .background(isLcars ? p.surfaceElevated : Color.orange.opacity(0.10), in: RoundedRectangle(cornerRadius: 12))
        .overlay(RoundedRectangle(cornerRadius: 12).strokeBorder(accent.opacity(isLcars ? 0.65 : 0.35), lineWidth: isLcars ? 1.5 : 1))
    }

    private func turnView(_ turn: PositronTurnRecord) -> some View {
        VStack(alignment: .leading, spacing: 8) {
            userBubble(turn.prompt)
            if let resp = turn.response, !resp.isEmpty {
                agentBubble(resp)
            }
            if let err = turn.error, !err.isEmpty {
                Text("Error: \(err)")
                    .font(.system(size: 12))
                    .foregroundColor(.red)
            }
        }
    }

    private func userBubble(_ text: String) -> some View {
        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        let p = LCARSPalette.forSkin(skin)
        return HStack {
            Spacer(minLength: 48)
            Text(text)
                .font(.system(size: 13))
                .foregroundColor(isLcars ? p.textPrimary : .white)
                .textSelection(.enabled)
                .padding(.horizontal, 12)
                .padding(.vertical, 9)
                .background(
                    isLcars ? p.primary.opacity(0.18) : ThemeColors.accentBlue.opacity(0.28),
                    in: RoundedRectangle(cornerRadius: 12)
                )
                .overlay(
                    RoundedRectangle(cornerRadius: 12)
                        .strokeBorder((isLcars ? p.primary : ThemeColors.accentCyan).opacity(isLcars ? 0.55 : 0.25), lineWidth: 1)
                )
        }
    }

    private func agentBubble(_ text: String) -> some View {
        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        let p = LCARSPalette.forSkin(skin)
        return VStack(alignment: .leading, spacing: 4) {
            Text(text)
                .font(.system(size: 13))
                .foregroundColor(isLcars ? p.textPrimary : .white.opacity(0.92))
                .textSelection(.enabled)
                .frame(maxWidth: .infinity, alignment: .leading)
        }
        .padding(12)
        .background(isLcars ? p.surfaceElevated : Color.white.opacity(0.05), in: RoundedRectangle(cornerRadius: 12))
        .overlay {
            if isLcars {
                RoundedRectangle(cornerRadius: 12).strokeBorder(p.accentInfo.opacity(0.28), lineWidth: 1)
            }
        }
    }

    // MARK: - Spacious Multi-Row Composer

    private var promptComposer: some View {
        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        let p = LCARSPalette.forSkin(skin)
        return VStack(alignment: .leading, spacing: 10) {
            // Row 1: Target & Engine Glass Pill Menus (scrollable horizontally — zero clipping at any width)
            ScrollView(.horizontal, showsIndicators: false) {
                HStack(spacing: 8) {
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
                        if store.connectionMode == .localDaemon {
                            Divider()
                            Button("+ Add / New Project…") {
                                showProjectSheet = true
                            }
                        }
                    } label: {
                        composerPillLabel(icon: "folder.fill", text: currentProjectLabel, isLcars: isLcars, palette: p, accent: isLcars ? p.primary : ThemeColors.accentCyan)
                    }
                    .menuStyle(.borderlessButton)
                    .fixedSize()

                    if store.connectionMode == .localDaemon {
                        Button {
                            showProjectSheet = true
                        } label: {
                            Image(systemName: "plus")
                                .font(.system(size: 11, weight: .bold))
                                .foregroundColor(isLcars ? p.textOnPill : ThemeColors.accentCyan)
                                .frame(width: 24, height: 24)
                                .background(isLcars ? p.primary : ThemeColors.accentCyan.opacity(0.16), in: Circle())
                        }
                        .buttonStyle(.plain)
                        .help("Add existing repo or create a new Git project")
                    }

                    Menu {
                        ForEach(providerOptions, id: \.id) { opt in
                            let avail = isProviderAvailable(opt.id)
                            Button {
                                store.selectedProviderId = opt.id
                                selectedModelId = store.models(for: opt.id).first?.id ?? ""
                            } label: {
                                HStack {
                                    Text(avail == false ? "\(opt.label) (unavailable)" : opt.label)
                                    if store.selectedProviderId == opt.id { Image(systemName: "checkmark") }
                                }
                            }
                        }
                    } label: {
                        composerPillLabel(
                            icon: nil,
                            text: currentProviderLabel,
                            isLcars: isLcars,
                            palette: p,
                            dotColor: isProviderAvailable(store.selectedProviderId) == false ? .orange : (isLcars ? p.success : .green)
                        )
                    }
                    .menuStyle(.borderlessButton)
                    .fixedSize()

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
                        composerPillLabel(icon: "sparkles", text: currentModelLabel, isLcars: isLcars, palette: p, accent: isLcars ? p.secondary : Color(hex: "#818CF8"))
                    }
                    .menuStyle(.borderlessButton)
                    .fixedSize()

                    if let ctx = stagedContextLabel {
                        HStack(spacing: 5) {
                            Image(systemName: "link").font(.system(size: 9.5))
                            Text("From \(ctx)").font(.system(size: 10.5, weight: .semibold)).lineLimit(1)
                            Button {
                                stagedContextLabel = nil
                            } label: {
                                Image(systemName: "xmark").font(.system(size: 8.5, weight: .bold))
                            }
                            .buttonStyle(.plain)
                        }
                        .foregroundColor(isLcars ? p.accentInfo : ThemeColors.accentCyan)
                        .padding(.horizontal, 9)
                        .padding(.vertical, 5)
                        .background((isLcars ? p.accentInfo : ThemeColors.accentCyan).opacity(0.14), in: Capsule())
                    }
                }
            }

            // Row 2: Mode, Worktree, Follow-Up state & Custom RO/EN Voice Controls
            HStack(spacing: 8) {
                HStack(spacing: 2) {
                    ForEach(PositronExecutionMode.allCases) { mode in
                        let active = selectedMode == mode
                        Button {
                            if isLcars { LCARSSoundEngine.shared.play(.tap) }
                            selectedMode = mode
                        } label: {
                            Text(isLcars ? mode.shortName.uppercased() : mode.shortName)
                                .font(isLcars ? .lcars(size: 10, weight: .bold) : .system(size: 10.5, weight: .semibold))
                                .foregroundColor(active ? (isLcars ? p.textOnPill : .black) : (isLcars ? p.textMuted : .white.opacity(0.7)))
                                .padding(.horizontal, 9)
                                .padding(.vertical, 5)
                                .background(active ? (isLcars ? p.primary : ThemeColors.accentCyan) : Color.clear, in: Capsule())
                        }
                        .buttonStyle(.plain)
                    }
                }
                .padding(2)
                .background(isLcars ? p.surfaceElevated : Color.white.opacity(0.06), in: Capsule())

                if selectedMode != .plan {
                    Button {
                        if isLcars { LCARSSoundEngine.shared.play(.tap) }
                        useWorktree.toggle()
                    } label: {
                        HStack(spacing: 4) {
                            Image(systemName: useWorktree ? "checkmark.circle.fill" : "circle")
                                .font(.system(size: 10.5))
                            Text(isLcars ? "WORKTREE" : "Worktree")
                                .font(isLcars ? .lcars(size: 10, weight: .bold) : .system(size: 10.5, weight: .semibold))
                        }
                        .foregroundColor(useWorktree ? (isLcars ? p.success : Color(hex: "#34D399")) : .white.opacity(0.6))
                        .padding(.horizontal, 9)
                        .padding(.vertical, 5)
                        .background(
                            (useWorktree ? (isLcars ? p.success : Color(hex: "#34D399")) : Color.white).opacity(useWorktree ? 0.14 : 0.06),
                            in: Capsule()
                        )
                    }
                    .buttonStyle(.plain)
                }

                if !isCreatingNew, store.selectedMission != nil {
                    HStack(spacing: 4) {
                        Text(isLcars ? "FOLLOW-UP" : "Follow-Up")
                            .font(isLcars ? .lcars(size: 9.5, weight: .bold) : .system(size: 10, weight: .bold))
                        Button {
                            isCreatingNew = true
                        } label: {
                            Image(systemName: "xmark")
                                .font(.system(size: 8.5, weight: .bold))
                        }
                        .buttonStyle(.plain)
                        .help("Switch to New Mission")
                    }
                    .foregroundColor(isLcars ? p.accentInfo : Color(hex: "#818CF8"))
                    .padding(.horizontal, 8)
                    .padding(.vertical, 4)
                    .background((isLcars ? p.accentInfo : Color(hex: "#818CF8")).opacity(0.16), in: Capsule())
                }

                Spacer(minLength: 6)

                HStack(spacing: 3) {
                    ForEach(FeedbackSpeechLocale.allCases) { loc in
                        Button {
                            voice.speechLocale = loc
                        } label: {
                            Text(loc.shortLabel)
                                .font(.system(size: 10, weight: .bold))
                                .foregroundColor(voice.speechLocale == loc ? (isLcars ? p.textOnPill : .black) : .white.opacity(0.65))
                                .padding(.horizontal, 6)
                                .padding(.vertical, 4)
                                .background(voice.speechLocale == loc ? (isLcars ? p.secondary : ThemeColors.accentCyan) : Color.white.opacity(0.08), in: Capsule())
                        }
                        .buttonStyle(.plain)
                    }
                }

                Button {
                    Task {
                        await voice.toggleRecording(currentText: promptDraft, attachOriginalAudio: false) { text in
                            promptDraft = text
                        }
                    }
                } label: {
                    HStack(spacing: 4) {
                        Image(systemName: voice.isRecording ? "stop.fill" : "mic.fill")
                            .font(.system(size: 10.5, weight: .bold))
                        Text(voice.isRecording ? formatElapsed(voice.elapsedSeconds) : (isLcars ? "VOICE" : "Voice"))
                            .font(isLcars ? .lcars(size: 10, weight: .bold) : .system(size: 10.5, weight: .semibold, design: voice.isRecording ? .monospaced : .default))
                    }
                    .foregroundColor(voice.isRecording ? .white : (isLcars ? p.tertiary : ThemeColors.accentCyan))
                    .padding(.horizontal, 10)
                    .padding(.vertical, 5)
                    .background(voice.isRecording ? (isLcars ? p.alert : Color.red) : (isLcars ? p.tertiary.opacity(0.18) : Color.white.opacity(0.08)), in: Capsule())
                }
                .buttonStyle(.plain)
                .help(voice.isRecording ? "Stop dictation" : "Dictate prompt on-device (\(voice.speechLocale.shortLabel))")
            }

            if voice.isRecording {
                HStack(spacing: 8) {
                    Circle().fill(isLcars ? p.alert : Color.red).frame(width: 7, height: 7)
                    Text("Listening (\(voice.speechLocale.shortLabel)) · \(voice.isUsingOnDeviceStt ? "On-Device" : "Cloud STT")")
                        .font(.system(size: 10.5, weight: .semibold))
                        .foregroundColor(.white.opacity(0.85))
                    HStack(spacing: 2) {
                        ForEach(0..<6, id: \.self) { idx in
                            let h = max(3, CGFloat(voice.audioLevel) * 14 * (idx % 2 == 0 ? 1.0 : 0.7))
                            Capsule()
                                .fill(isLcars ? p.accentInfo : ThemeColors.accentCyan)
                                .frame(width: 3, height: h)
                                .animation(.easeOut(duration: 0.12), value: voice.audioLevel)
                        }
                    }
                    Spacer()
                }
                .padding(.horizontal, 4)
            } else if let vErr = voice.statusError {
                Text(vErr)
                    .font(.system(size: 10.5))
                    .foregroundColor(.orange)
                    .frame(maxWidth: .infinity, alignment: .leading)
            }

            // Row 3: Prompt Input + Launch/Send
            HStack(alignment: .bottom, spacing: 10) {
                TextField(
                    isCreatingNew ? "Describe a coding task…" : "Send a follow-up prompt…",
                    text: $promptDraft,
                    axis: .vertical
                )
                .textFieldStyle(.plain)
                .font(.system(size: 13))
                .foregroundColor(isLcars ? p.textPrimary : .white)
                .lineLimit(1...5)
                .padding(11)
                .background(isLcars ? p.surfaceElevated : Color.white.opacity(0.07), in: RoundedRectangle(cornerRadius: 12))
                .overlay {
                    RoundedRectangle(cornerRadius: 12)
                        .strokeBorder(isLcars ? p.primary.opacity(0.55) : Color.white.opacity(0.10), lineWidth: isLcars ? 1.5 : 1)
                }
                .onSubmit {
                    submitPrompt()
                }

                Button {
                    if isLcars { LCARSSoundEngine.shared.play(.engage) }
                    submitPrompt()
                } label: {
                    HStack(spacing: 5) {
                        if store.isSending {
                            ProgressView().scaleEffect(0.6)
                        } else {
                            Image(systemName: "arrow.up.circle.fill")
                                .font(.system(size: 16))
                        }
                        Text(isLcars ? (isCreatingNew ? "LAUNCH" : "SEND") : (isCreatingNew ? "Launch" : "Send"))
                            .font(isLcars ? .lcars(size: 12, weight: .bold) : .system(size: 12, weight: .bold))
                    }
                    .foregroundColor(isLcars ? p.textOnPill : .black)
                    .padding(.horizontal, 16)
                    .padding(.vertical, 10)
                    .background(
                        isLcars
                            ? AnyShape(UnevenRoundedRectangle(topLeadingRadius: 3, bottomLeadingRadius: 3, bottomTrailingRadius: 14, topTrailingRadius: 14, style: .continuous)).fill(p.primary)
                            : AnyShape(Capsule()).fill(ThemeColors.accentCyan)
                    )
                }
                .buttonStyle(.plain)
                .keyboardShortcut(.return, modifiers: .command)
                .disabled(store.isSending || promptDraft.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty)
            }
        }
        .padding(12)
        .background(isLcars ? Color.black : Color.white.opacity(0.04), in: RoundedRectangle(cornerRadius: 16))
        .overlay {
            RoundedRectangle(cornerRadius: 16)
                .strokeBorder(isLcars ? p.primary.opacity(0.45) : Color.white.opacity(0.09), lineWidth: 1)
        }
    }

    private func composerPillLabel(icon: String?, text: String, isLcars: Bool, palette p: LCARSPalette, accent: Color? = nil, dotColor: Color? = nil) -> some View {
        HStack(spacing: 5) {
            if let dotColor {
                Circle().fill(dotColor).frame(width: 6.5, height: 6.5)
            }
            if let icon {
                Image(systemName: icon)
                    .font(.system(size: 10, weight: .semibold))
                    .foregroundColor(accent ?? (isLcars ? p.primary : ThemeColors.accentCyan))
            }
            Text(text)
                .font(isLcars ? .lcars(size: 10.5, weight: .bold) : .system(size: 11, weight: .semibold))
                .foregroundColor(isLcars ? p.textPrimary : .white.opacity(0.9))
                .lineLimit(1)
            Image(systemName: "chevron.down")
                .font(.system(size: 8.5, weight: .bold))
                .foregroundColor(.white.opacity(0.45))
        }
        .padding(.horizontal, 10)
        .padding(.vertical, 5.5)
        .background(isLcars ? p.surfaceElevated : Color.white.opacity(0.08), in: Capsule())
        .overlay {
            Capsule().strokeBorder(isLcars ? p.primary.opacity(0.45) : Color.white.opacity(0.12), lineWidth: 1)
        }
    }

    // MARK: - Right Auxiliary Drawer

    private var auxiliaryDrawer: some View {
        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        let p = LCARSPalette.forSkin(skin)
        return VStack(alignment: .leading, spacing: 10) {
            HStack(spacing: 4) {
                drawerTabButton(title: "Diff & Git", tag: 0, isLcars: isLcars, palette: p)
                drawerTabButton(title: "Quotas", tag: 1, isLcars: isLcars, palette: p)
            }
            .padding(3)
            .background(isLcars ? p.surfaceElevated : Color.white.opacity(0.06), in: Capsule())
            .padding(.horizontal, 12)
            .padding(.top, isLcars ? 12 : 32)

            ScrollView(.vertical, showsIndicators: true) {
                if inspectorTab == 0 {
                    diffTabContent
                } else {
                    quotasTabContent
                }
            }
            .padding(.horizontal, 12)
            .padding(.bottom, 22)
        }
    }

    private func drawerTabButton(title: String, tag: Int, isLcars: Bool, palette p: LCARSPalette) -> some View {
        let active = inspectorTab == tag
        return Button {
            if isLcars { LCARSSoundEngine.shared.play(.tap) }
            inspectorTab = tag
        } label: {
            Text(isLcars ? title.uppercased() : title)
                .font(isLcars ? .lcars(size: 10.5, weight: .bold) : .system(size: 11, weight: .semibold))
                .foregroundColor(active ? (isLcars ? p.textOnPill : .black) : (isLcars ? p.textMuted : .white.opacity(0.75)))
                .frame(maxWidth: .infinity)
                .padding(.vertical, 5)
                .background(active ? (isLcars ? p.primary : ThemeColors.accentCyan) : Color.clear, in: Capsule())
        }
        .buttonStyle(.plain)
    }

    @ViewBuilder
    private var diffTabContent: some View {
        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        let p = LCARSPalette.forSkin(skin)
        VStack(alignment: .leading, spacing: 10) {
            if let ms = store.selectedMission, !isCreatingNew {
                HStack {
                    if let branch = ms.worktreeBranch, !branch.isEmpty {
                        Text(branch)
                            .font(.system(size: 11, weight: .semibold, design: .monospaced))
                            .foregroundColor(isLcars ? p.accentInfo : ThemeColors.accentCyan)
                            .lineLimit(1)
                    } else {
                        Text("Worktree Inspector")
                            .font(.system(size: 11, weight: .semibold))
                            .foregroundColor(isLcars ? p.textMuted : .white.opacity(0.65))
                    }
                    Spacer()
                    if store.connectionMode == .localDaemon {
                        Button {
                            Task { await store.loadDiff(missionId: ms.id) }
                        } label: {
                            Image(systemName: "arrow.clockwise")
                                .font(.system(size: 10.5, weight: .semibold))
                                .foregroundColor(isLcars ? p.secondary : ThemeColors.accentCyan)
                        }
                        .buttonStyle(.plain)
                        .help("Refresh Git diff")
                    }
                }

                if store.connectionMode == .localDaemon && ms.useWorktree == true && (ms.worktreePath?.isEmpty == false) {
                    HStack(spacing: 6) {
                        Button {
                            Task {
                                if await store.mergeWorktree(missionId: ms.id) {
                                    actionFeedback = "Merged cleanly into primary repo."
                                }
                            }
                        } label: {
                            Text(isLcars ? "MERGE" : "Merge")
                                .font(isLcars ? .lcars(size: 10.5, weight: .bold) : .system(size: 11, weight: .bold))
                                .foregroundColor(isLcars ? p.textOnPill : .black)
                                .padding(.horizontal, 11)
                                .padding(.vertical, 5)
                                .background(Capsule().fill(isLcars ? p.success : Color.green))
                        }
                        .buttonStyle(.plain)

                        Button {
                            Task {
                                if await store.discardWorktree(missionId: ms.id) {
                                    actionFeedback = "Worktree discarded."
                                }
                            }
                        } label: {
                            Text(isLcars ? "DISCARD" : "Discard")
                                .font(isLcars ? .lcars(size: 10.5, weight: .bold) : .system(size: 11, weight: .semibold))
                                .foregroundColor(isLcars ? p.textOnPill : .red)
                                .padding(.horizontal, 11)
                                .padding(.vertical, 5)
                                .background(Capsule().fill(isLcars ? p.alert : Color.red.opacity(0.16)))
                        }
                        .buttonStyle(.plain)
                    }
                }

                // 1-Tap Escape Hatches (Sandbox-safe NSWorkspace reveal)
                if let openPath = (ms.worktreePath?.isEmpty == false ? ms.worktreePath : ms.projectPath) {
                    HStack(spacing: 6) {
                        Button {
                            NSWorkspace.shared.selectFile(nil, inFileViewerRootedAtPath: openPath)
                        } label: {
                            Label("Finder", systemImage: "folder")
                                .font(.system(size: 10, weight: .semibold))
                        }
                        .buttonStyle(.bordered)
                        .controlSize(.small)

                        Button {
                            NSPasteboard.general.clearContents()
                            NSPasteboard.general.setString(openPath, forType: .string)
                            actionFeedback = "Copied path to clipboard."
                        } label: {
                            Label("Copy Path", systemImage: "doc.on.doc")
                                .font(.system(size: 10, weight: .semibold))
                        }
                        .buttonStyle(.bordered)
                        .controlSize(.small)
                    }
                }

                let files = store.selectedDiff?.filesChanged ?? ms.filesChanged ?? []
                if files.isEmpty {
                    Text("No file changes yet.")
                        .font(.system(size: 11))
                        .foregroundColor(isLcars ? p.textMuted : .white.opacity(0.45))
                } else {
                    VStack(alignment: .leading, spacing: 4) {
                        ForEach(files) { fc in
                            HStack {
                                Text(fc.path)
                                    .font(.system(size: 10.5, design: .monospaced))
                                    .foregroundColor(isLcars ? p.textPrimary : .white.opacity(0.9))
                                    .lineLimit(1)
                                Spacer()
                                Text("+\(fc.additions)")
                                    .font(.system(size: 10, design: .monospaced))
                                    .foregroundColor(isLcars ? p.success : .green)
                                Text("-\(fc.deletions)")
                                    .font(.system(size: 10, design: .monospaced))
                                    .foregroundColor(isLcars ? p.alert : .red)
                            }
                            .padding(.horizontal, 8)
                            .padding(.vertical, 4)
                            .background(isLcars ? p.surfaceElevated : Color.white.opacity(0.04), in: RoundedRectangle(cornerRadius: 6))
                        }
                    }
                }

                if let diff = store.selectedDiff?.unifiedDiff, !diff.isEmpty {
                    syntaxDiffView(diff, isLcars: isLcars, palette: p)
                }
            } else {
                Text("Select a mission to inspect its isolated Git worktree and unified diff.")
                    .font(.system(size: 11))
                    .foregroundColor(isLcars ? p.textMuted : .white.opacity(0.45))
            }
        }
    }

    private func syntaxDiffView(_ diff: String, isLcars: Bool, palette p: LCARSPalette) -> some View {
        let lines = diff.split(separator: "\n", omittingEmptySubsequences: false).prefix(260)
        return ScrollView(.horizontal, showsIndicators: true) {
            VStack(alignment: .leading, spacing: 1) {
                ForEach(Array(lines.enumerated()), id: \.offset) { _, rawLine in
                    let line = String(rawLine)
                    let fg: Color = {
                        if line.hasPrefix("@@") { return isLcars ? p.accentInfo : ThemeColors.accentCyan }
                        if line.hasPrefix("+") && !line.hasPrefix("+++") { return isLcars ? p.success : .green }
                        if line.hasPrefix("-") && !line.hasPrefix("---") { return isLcars ? p.alert : Color(hex: "#F87171") }
                        return .white.opacity(0.82)
                    }()
                    let bg: Color = {
                        if line.hasPrefix("+") && !line.hasPrefix("+++") { return (isLcars ? p.success : Color.green).opacity(0.10) }
                        if line.hasPrefix("-") && !line.hasPrefix("---") { return (isLcars ? p.alert : Color.red).opacity(0.10) }
                        return Color.clear
                    }()
                    Text(line.isEmpty ? " " : line)
                        .font(.system(size: 10, design: .monospaced))
                        .foregroundColor(fg)
                        .textSelection(.enabled)
                        .padding(.horizontal, 4)
                        .frame(maxWidth: .infinity, alignment: .leading)
                        .background(bg)
                }
            }
            .padding(6)
        }
        .background(Color.black.opacity(isLcars ? 0.85 : 0.40), in: RoundedRectangle(cornerRadius: 8))
        .overlay {
            if isLcars {
                RoundedRectangle(cornerRadius: 8).strokeBorder(p.secondary.opacity(0.35), lineWidth: 1)
            }
        }
    }

    @ViewBuilder
    private var quotasTabContent: some View {
        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        let p = LCARSPalette.forSkin(skin)
        VStack(alignment: .leading, spacing: 12) {
            if let q = store.quotas {
                ForEach(q.providers) { pq in
                    VStack(alignment: .leading, spacing: 6) {
                        HStack {
                            Text(isLcars ? pq.provider.uppercased() : pq.provider.capitalized)
                                .font(isLcars ? .lcars(size: 11.5, weight: .bold) : .system(size: 12, weight: .bold))
                                .foregroundColor(isLcars ? p.primary : .white)
                            Spacer()
                            Text(pq.source)
                                .font(.system(size: 9, design: .monospaced))
                                .foregroundColor(isLcars ? p.textMuted : .white.opacity(0.5))
                        }
                        ForEach(pq.groups ?? []) { g in
                            Text(g.name)
                                .font(.system(size: 10, weight: .semibold))
                                .foregroundColor(isLcars ? p.secondary : .white.opacity(0.7))
                            ForEach(g.buckets) { b in
                                VStack(alignment: .leading, spacing: 3) {
                                    HStack {
                                        Text(b.name)
                                            .font(.system(size: 10))
                                            .foregroundColor(isLcars ? p.textPrimary : .white.opacity(0.8))
                                        Spacer()
                                        Text("\(b.remainingPercent)%")
                                            .font(.system(size: 10, weight: .bold, design: .monospaced))
                                            .foregroundColor(isLcars ? p.textPrimary : .white)
                                    }
                                    ProgressView(value: min(max(b.remainingFraction, 0), 1))
                                        .tint(b.remainingPercent < 25 ? (isLcars ? p.alert : .orange) : (isLcars ? p.primary : ThemeColors.accentCyan))
                                    if let rt = b.resetTime, !rt.isEmpty {
                                        Text("Reset: \(rt)")
                                            .font(.system(size: 9, design: .monospaced))
                                            .foregroundColor(isLcars ? p.textMuted : .white.opacity(0.45))
                                    }
                                }
                            }
                        }
                    }
                    .padding(10)
                    .background(isLcars ? p.surfaceElevated : Color.white.opacity(0.05), in: RoundedRectangle(cornerRadius: 10))
                }
            }

            Divider().background(isLcars ? p.secondary.opacity(0.35) : Color.white.opacity(0.08))
            Text(isLcars ? "DETECTED PROVIDERS" : "Detected Providers")
                .font(isLcars ? .lcars(size: 10.5, weight: .bold) : .system(size: 11, weight: .bold))
                .foregroundColor(isLcars ? p.secondary : .white.opacity(0.8))
            ForEach(store.providers) { prov in
                HStack {
                    Circle()
                        .fill(prov.available ? (isLcars ? p.success : Color.green) : Color.white.opacity(0.25))
                        .frame(width: 7, height: 7)
                    Text(prov.name)
                        .font(.system(size: 11))
                        .foregroundColor(isLcars ? p.textPrimary : .white.opacity(0.85))
                    Spacer()
                    Text(prov.available ? (prov.version ?? "Ready") : "Not installed")
                        .font(.system(size: 10, design: .monospaced))
                        .foregroundColor(isLcars ? p.textMuted : .white.opacity(0.45))
                }
                .padding(.vertical, 2)
            }
        }
    }

    // MARK: - Helpers

    private func submitPrompt() {
        if voice.isRecording {
            voice.stopRecording()
        }
        let text = promptDraft.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !text.isEmpty else { return }
        let slug = selectedProjectSlug.isEmpty ? (store.projects.first?.slug ?? "daily") : selectedProjectSlug
        let model = selectedModelId.isEmpty ? nil : selectedModelId
        promptDraft = ""
        actionFeedback = nil

        if !isCreatingNew, let ms = store.selectedMission {
            Task { await store.sendFollowUp(missionId: ms.id, prompt: text) }
        } else {
            Task {
                if await store.createMission(projectSlug: slug, provider: store.selectedProviderId, model: model, mode: selectedMode, useWorktree: useWorktree, prompt: text) != nil {
                    isCreatingNew = false
                    stagedContextLabel = nil
                }
            }
        }
    }

    private var connectionLabel: String {
        switch store.connectionMode {
        case .localDaemon: return "\(store.health?.displayName ?? "Node") · Local"
        case .cloudControlPlane: return "Cloud Control Plane"
        case .offline: return "Not Paired — Setup"
        }
    }

    private var connectionColor: Color {
        switch store.connectionMode {
        case .localDaemon: return .green
        case .cloudControlPlane: return Color(hex: "#38BDF8")
        case .offline: return .orange
        }
    }

    private func formatElapsed(_ sec: Double) -> String {
        let total = max(0, Int(sec))
        return String(format: "%d:%02d", total / 60, total % 60)
    }

    private func statusColor(_ status: PositronMissionStatus, isLcars: Bool = false, palette: LCARSPalette? = nil) -> Color {
        if isLcars, let palette {
            switch status {
            case .queued: return palette.textMuted
            case .running: return palette.accentInfo
            case .awaitingApproval: return palette.primary
            case .completed: return palette.success
            case .failed: return palette.alert
            case .cancelled: return palette.textMuted
            }
        }
        switch status {
        case .queued: return .gray
        case .running: return ThemeColors.accentCyan
        case .awaitingApproval: return .orange
        case .completed: return .green
        case .failed: return .red
        case .cancelled: return .secondary
        }
    }
}
