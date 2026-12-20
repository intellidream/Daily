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
    @State private var inspectorTab: Int = 0 // 0 = Diff & Worktree, 1 = Quotas & Providers
    @State private var showSetupSheet: Bool = false
    @State private var showProjectSheet: Bool = false
    @State private var showThoughts: Bool = false
    @State private var actionFeedback: String? = nil
    @State private var stagedContextLabel: String? = nil
    @State private var isVeilPeeking: Bool = false

    private var isVeilActive: Bool {
        (settingsService.settings.isLoreenVeilActiveForTagdos || settingsService.settings.isLoreenVeilActiveForNotes) && !isVeilPeeking
    }

    private func masked(_ text: String, label: String = "••••••") -> String {
        isVeilActive ? label : text
    }

    public init(onNavigateBack: (() -> Void)? = nil) {
        self.onNavigateBack = onNavigateBack
    }

    public var body: some View {
        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        let p = LCARSPalette.forSkin(skin)
        return HStack(spacing: 0) {
            missionRail
                .frame(width: 256)
                .background(isLcars ? Color.black : Color.black.opacity(0.22))
                .overlay(alignment: .trailing) {
                    Rectangle().fill(isLcars ? p.primary.opacity(0.45) : Color.white.opacity(0.08)).frame(width: isLcars ? 2 : 1)
                }

            centerCanvas
                .frame(minWidth: 420, maxWidth: .infinity, maxHeight: .infinity)
                .background(isLcars ? Color.black : Color.clear)

            if showInspector {
                Rectangle().fill(isLcars ? p.secondary.opacity(0.45) : Color.white.opacity(0.08)).frame(width: isLcars ? 2 : 1)
                auxiliaryDrawer
                    .frame(width: 310)
                    .background(isLcars ? Color.black : Color.black.opacity(0.18))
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
                                .padding(6)
                                .background(Color.white.opacity(0.08), in: Circle())
                        }
                    }
                    .buttonStyle(.plain)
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
                }
                .buttonStyle(.plain)
                .help("Refresh nodes, quotas & missions")
            }
            .padding(.horizontal, 14)
            .padding(.top, 16)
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
                        .foregroundColor(.white.opacity(0.9))
                        .lineLimit(1)
                    Spacer()
                    Image(systemName: "gearshape")
                        .font(.system(size: 10))
                        .foregroundColor(.white.opacity(0.5))
                }
                .padding(.horizontal, 10)
                .padding(.vertical, 6)
                .background(Color.white.opacity(0.07), in: RoundedRectangle(cornerRadius: 8))
            }
            .buttonStyle(.plain)
            .padding(.horizontal, 12)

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

            Rectangle().fill(isLcars ? p.primary.opacity(0.35) : Color.white.opacity(0.08)).frame(height: 1).padding(.horizontal, 12)

            ScrollView(.vertical, showsIndicators: false) {
                LazyVStack(spacing: 6) {
                    if store.missions.isEmpty {
                        VStack(spacing: 6) {
                            Image(systemName: "sparkles")
                                .font(.system(size: 20))
                                .foregroundColor(.white.opacity(0.25))
                            Text("No missions yet.\nStart one below or dictate from Watch.")
                                .font(.system(size: 11))
                                .foregroundColor(.white.opacity(0.45))
                                .multilineTextAlignment(.center)
                        }
                        .padding(.top, 36)
                        .padding(.horizontal, 16)
                    } else {
                        ForEach(store.missions) { ms in
                            missionRow(ms)
                        }
                    }
                }
                .padding(.horizontal, 10)
                .padding(.bottom, 16)
            }
        }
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
                HStack(spacing: 6) {
                    Text(masked(ms.projectSlug, label: "repo"))
                        .font(.system(size: 10, weight: .medium, design: .monospaced))
                        .foregroundColor((isLcars ? p.accentInfo : ThemeColors.accentCyan).opacity(0.9))
                    if let branch = ms.worktreeBranch, !branch.isEmpty {
                        Text(branch.replacingOccurrences(of: "positron/", with: ""))
                            .font(.system(size: 9, design: .monospaced))
                            .foregroundColor(isLcars ? p.textMuted : .white.opacity(0.45))
                            .lineLimit(1)
                    }
                    Spacer()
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
                .padding(.vertical, 10)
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
                        }
                        .padding(10)
                        .background((isLcars ? p.alert : Color.orange).opacity(0.12), in: RoundedRectangle(cornerRadius: 10))
                    }

                    if let actionFeedback {
                        Text(actionFeedback)
                            .font(.system(size: 11, weight: .semibold))
                            .foregroundColor(isLcars ? p.success : .green)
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
                .padding(14)
                .background(isLcars ? Color.black : Color.black.opacity(0.20))
        }
    }

    private var quotaHeaderStrip: some View {
        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        let p = LCARSPalette.forSkin(skin)
        return HStack(spacing: 12) {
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
            Spacer()
            if settingsService.settings.isLoreenVeilActiveForTagdos || settingsService.settings.isLoreenVeilActiveForNotes {
                Button {
                    isVeilPeeking.toggle()
                } label: {
                    Image(systemName: isVeilPeeking ? "eye.fill" : "eye.slash.fill")
                        .font(.system(size: 12, weight: .semibold))
                        .foregroundColor(isVeilPeeking ? (isLcars ? p.accentInfo : ThemeColors.accentCyan) : (isLcars ? p.primary : .orange))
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
                    .foregroundColor(showInspector ? (isLcars ? p.primary : ThemeColors.accentCyan) : .white.opacity(0.6))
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
            GeometryReader { geo in
                ZStack(alignment: .leading) {
                    Capsule().fill(Color.white.opacity(0.12))
                    Capsule().fill(color)
                        .frame(width: max(2, geo.size.width * CGFloat(min(max(pct, 0), 100)) / 100))
                }
            }
            .frame(width: 48, height: 6)
            Text("\(pct)%")
                .font(isLcars ? .lcarsNumeric(size: 10, weight: .bold) : .system(size: 10, weight: .bold, design: .monospaced))
                .foregroundColor(.white)
        }
        .padding(.horizontal, 9)
        .padding(.vertical, 5)
        .background(isLcars ? color.opacity(0.14) : Color.white.opacity(0.06), in: Capsule())
    }

    private var emptyComposerCanvas: some View {
        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        let p = LCARSPalette.forSkin(skin)
        return VStack(alignment: .leading, spacing: 14) {
            if isLcars {
                LCARSSegmentedRule(palette: p, height: 3, label: "MISSION CONTROL // DISPATCH", rightEndCap: true)
            }
            HStack(spacing: 10) {
                Image(systemName: "cpu.fill")
                    .font(.system(size: 26))
                    .foregroundStyle(
                        isLcars
                            ? AnyShapeStyle(p.primary)
                            : AnyShapeStyle(LinearGradient(colors: [ThemeColors.accentCyan, Color(hex: "#818CF8")], startPoint: .topLeading, endPoint: .bottomTrailing))
                    )
                VStack(alignment: .leading, spacing: 2) {
                    Text(isLcars ? "POSITRON MISSION CONTROL" : "Positron Mission Control")
                        .font(isLcars ? .lcars(size: 20, weight: .bold) : .system(size: 20, weight: .bold, design: .rounded))
                        .foregroundColor(isLcars ? p.primary : .white)
                    Text(isLcars ? "ISOLATED GIT WORKTREES · LIVE STREAMING · ZERO SUPABASE EGRESS" : "Isolated Git worktrees · Live streaming · Zero Supabase egress")
                        .font(isLcars ? .lcars(size: 11, weight: .medium) : .system(size: 12))
                        .foregroundColor(isLcars ? p.textMuted : .white.opacity(0.6))
                }
            }
            .padding(.top, isLcars ? 12 : 28)

            HStack(spacing: 10) {
                quickSuggestion("Inspect build health", prompt: "Inspect the current branch status and summarize any pending build or test risks.", index: 0)
                quickSuggestion("Review recent changes", prompt: "Summarize the last 5 git commits and flag any potential regressions.", index: 1)
                quickSuggestion("Plan next refactor", prompt: "Propose a lean refactoring plan without editing any files.", index: 2)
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
                .foregroundColor(isLcars ? p.textPrimary : .white.opacity(0.85))
                .padding(.horizontal, 12)
                .padding(.vertical, 9)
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
                VStack(alignment: .leading, spacing: 4) {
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
                        if let m = ms.model { Label(m, systemImage: "sparkles") }
                        Label(ms.mode.shortName, systemImage: ms.mode.iconName)
                        if let tok = ms.usage?.totalTokens, tok > 0 {
                            Text("\(tok) tok")
                                .font(.system(size: 10, design: .monospaced))
                        }
                    }
                    .font(.system(size: 11))
                    .foregroundColor(.white.opacity(0.6))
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
                        Label("Handoff", systemImage: "arrow.triangle.swap")
                            .font(.system(size: 11, weight: .semibold))
                            .foregroundColor(ThemeColors.accentCyan)
                            .padding(.horizontal, 10)
                            .padding(.vertical, 5)
                            .background(ThemeColors.accentCyan.opacity(0.14), in: Capsule())
                    }
                    .menuStyle(.borderlessButton)
                    .fixedSize()
                }
                if !ms.status.isTerminal && store.connectionMode == .localDaemon {
                    Button {
                        Task { await store.cancel(missionId: ms.id) }
                    } label: {
                        Label("Stop", systemImage: "stop.circle.fill")
                            .font(.system(size: 11, weight: .semibold))
                            .foregroundColor(.red)
                            .padding(.horizontal, 10)
                            .padding(.vertical, 5)
                            .background(Color.red.opacity(0.14), in: Capsule())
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
                // Cloud-only summary view
                userBubble(ms.promptText)
                if let summary = ms.summaryMarkdown, !summary.isEmpty {
                    agentBubble(summary)
                } else if ms.status == .queued || ms.status == .running {
                    HStack(spacing: 8) {
                        ProgressView().scaleEffect(0.7)
                        Text("Waiting for agent summary…")
                            .font(.system(size: 12))
                            .foregroundColor(.white.opacity(0.6))
                    }
                }
            }

            // Live Streaming Overlay
            if !ms.status.isTerminal && (!store.streamingThoughts.isEmpty || !store.streamingText.isEmpty || !store.streamingTools.isEmpty) {
                if !store.streamingThoughts.isEmpty {
                    DisclosureGroup("Thinking", isExpanded: $showThoughts) {
                        Text(store.streamingThoughts)
                            .font(.system(size: 11, design: .monospaced))
                            .foregroundColor(.white.opacity(0.65))
                            .textSelection(.enabled)
                    }
                    .font(.system(size: 11, weight: .semibold))
                    .foregroundColor(.white.opacity(0.7))
                    .padding(10)
                    .background(Color.white.opacity(0.04), in: RoundedRectangle(cornerRadius: 10))
                }
                if !store.streamingTools.isEmpty {
                    VStack(alignment: .leading, spacing: 4) {
                        ForEach(store.streamingTools) { tool in
                            HStack(spacing: 6) {
                                Image(systemName: tool.status == "completed" ? "checkmark.circle.fill" : (tool.status == "failed" ? "xmark.circle.fill" : "gearshape.fill"))
                                    .foregroundColor(tool.status == "completed" ? .green : (tool.status == "failed" ? .red : ThemeColors.accentCyan))
                                    .font(.system(size: 10))
                                Text(tool.title)
                                    .font(.system(size: 11, weight: .medium, design: .monospaced))
                                    .foregroundColor(.white.opacity(0.85))
                                    .lineLimit(1)
                            }
                            .padding(.horizontal, 8)
                            .padding(.vertical, 4)
                            .background(Color.white.opacity(0.05), in: RoundedRectangle(cornerRadius: 6))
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
        VStack(alignment: .leading, spacing: 10) {
            HStack(spacing: 8) {
                Image(systemName: "hand.raised.fill")
                    .foregroundColor(.orange)
                Text(approval.title)
                    .font(.system(size: 13, weight: .bold))
                    .foregroundColor(.white)
                Spacer()
                if let risk = approval.riskLevel {
                    Text(risk.uppercased())
                        .font(.system(size: 9, weight: .bold))
                        .foregroundColor(risk == "high" ? .red : .orange)
                        .padding(.horizontal, 7)
                        .padding(.vertical, 3)
                        .background((risk == "high" ? Color.red : Color.orange).opacity(0.18), in: Capsule())
                }
            }
            if let cmd = approval.commandPreview, !cmd.isEmpty {
                Text(cmd)
                    .font(.system(size: 11, design: .monospaced))
                    .foregroundColor(ThemeColors.accentCyan)
                    .textSelection(.enabled)
                    .padding(8)
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .background(Color.black.opacity(0.35), in: RoundedRectangle(cornerRadius: 8))
            }
            HStack(spacing: 8) {
                Button {
                    Task { await store.approve(missionId: ms.id, requestId: approval.requestId, decision: "allow") }
                } label: {
                    Text("Approve")
                        .font(.system(size: 12, weight: .bold))
                        .foregroundColor(.black)
                        .padding(.horizontal, 14)
                        .padding(.vertical, 6)
                        .background(Capsule().fill(Color.green))
                }
                .buttonStyle(.plain)

                Button {
                    Task { await store.approve(missionId: ms.id, requestId: approval.requestId, decision: "allow_session") }
                } label: {
                    Text("Allow Session")
                        .font(.system(size: 12, weight: .semibold))
                        .foregroundColor(.white)
                        .padding(.horizontal, 12)
                        .padding(.vertical, 6)
                        .background(Capsule().fill(Color.white.opacity(0.12)))
                }
                .buttonStyle(.plain)

                Button {
                    Task { await store.approve(missionId: ms.id, requestId: approval.requestId, decision: "deny") }
                } label: {
                    Text("Deny")
                        .font(.system(size: 12, weight: .semibold))
                        .foregroundColor(.red)
                        .padding(.horizontal, 12)
                        .padding(.vertical, 6)
                        .background(Capsule().fill(Color.red.opacity(0.16)))
                }
                .buttonStyle(.plain)
            }
        }
        .padding(12)
        .background(Color.orange.opacity(0.10), in: RoundedRectangle(cornerRadius: 12))
        .overlay(RoundedRectangle(cornerRadius: 12).strokeBorder(Color.orange.opacity(0.35), lineWidth: 1))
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
        HStack {
            Spacer(minLength: 48)
            Text(text)
                .font(.system(size: 13))
                .foregroundColor(.white)
                .textSelection(.enabled)
                .padding(.horizontal, 12)
                .padding(.vertical, 9)
                .background(ThemeColors.accentBlue.opacity(0.28), in: RoundedRectangle(cornerRadius: 12))
                .overlay(RoundedRectangle(cornerRadius: 12).strokeBorder(ThemeColors.accentCyan.opacity(0.25), lineWidth: 1))
        }
    }

    private func agentBubble(_ text: String) -> some View {
        VStack(alignment: .leading, spacing: 4) {
            Text(text)
                .font(.system(size: 13))
                .foregroundColor(.white.opacity(0.92))
                .textSelection(.enabled)
                .frame(maxWidth: .infinity, alignment: .leading)
        }
        .padding(12)
        .background(Color.white.opacity(0.05), in: RoundedRectangle(cornerRadius: 12))
    }

    // MARK: - Composer

    private var promptComposer: some View {
        VStack(spacing: 8) {
            HStack(spacing: 8) {
                Picker("", selection: $selectedProjectSlug) {
                    ForEach(store.projects) { p in
                        Text(p.displayName).tag(p.slug)
                    }
                }
                .labelsHidden()
                .frame(maxWidth: 140)

                if store.connectionMode == .localDaemon {
                    Button {
                        showProjectSheet = true
                    } label: {
                        Image(systemName: "plus.circle.fill")
                            .font(.system(size: 15, weight: .semibold))
                            .foregroundColor(ThemeColors.accentCyan)
                    }
                    .buttonStyle(.plain)
                    .help("Add existing repo or create a new Git project")
                }

                if let ctx = stagedContextLabel {
                    HStack(spacing: 6) {
                        Image(systemName: "link")
                            .font(.system(size: 10))
                        Text("From \(ctx)")
                            .font(.system(size: 10.5, weight: .semibold))
                        Button {
                            stagedContextLabel = nil
                        } label: {
                            Image(systemName: "xmark")
                                .font(.system(size: 9, weight: .bold))
                        }
                        .buttonStyle(.plain)
                    }
                    .foregroundColor(ThemeColors.accentCyan)
                    .padding(.horizontal, 8)
                    .padding(.vertical, 4)
                    .background(ThemeColors.accentCyan.opacity(0.14), in: Capsule())
                }

                Picker("", selection: $store.selectedProviderId) {
                    Text("Auto · Smart").tag("auto")
                    Text("Antigravity").tag("antigravity")
                    Text("Ollama (Local)").tag("ollama")
                    Text("Claude Code").tag("claude")
                    Text("Codex").tag("codex")
                    Text("Copilot").tag("copilot")
                }
                .labelsHidden()
                .frame(maxWidth: 130)
                .onChange(of: store.selectedProviderId) { _, newProv in
                    let list = store.models(for: newProv)
                    selectedModelId = list.first?.id ?? ""
                }

                Picker("", selection: $selectedModelId) {
                    ForEach(store.activeModels) { m in
                        Text(m.name).tag(m.id)
                    }
                }
                .labelsHidden()
                .frame(maxWidth: 190)

                Picker("", selection: $selectedMode) {
                    ForEach(PositronExecutionMode.allCases) { m in
                        Text(m.shortName).tag(m)
                    }
                }
                .pickerStyle(.segmented)
                .frame(maxWidth: 210)

                Toggle("Worktree", isOn: $useWorktree)
                    .toggleStyle(.checkbox)
                    .font(.system(size: 11))
                    .foregroundColor(.white.opacity(0.8))
                // Custom RO/EN On-Device Voice Dictation Bar (Feedback Hub parity)
                HStack(spacing: 4) {
                    ForEach(FeedbackSpeechLocale.allCases) { loc in
                        Button {
                            voice.speechLocale = loc
                        } label: {
                            Text(loc.shortLabel)
                                .font(.system(size: 10, weight: .bold))
                                .foregroundColor(voice.speechLocale == loc ? .black : .white.opacity(0.65))
                                .padding(.horizontal, 6)
                                .padding(.vertical, 3)
                                .background(voice.speechLocale == loc ? ThemeColors.accentCyan : Color.white.opacity(0.08), in: Capsule())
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
                            .font(.system(size: 11, weight: .bold))
                        if voice.isRecording {
                            Text(formatElapsed(voice.elapsedSeconds))
                                .font(.system(size: 10, weight: .bold, design: .monospaced))
                        }
                    }
                    .foregroundColor(voice.isRecording ? .white : ThemeColors.accentCyan)
                    .padding(.horizontal, 9)
                    .padding(.vertical, 5)
                    .background(voice.isRecording ? Color.red : Color.white.opacity(0.08), in: Capsule())
                }
                .buttonStyle(.plain)
                .help(voice.isRecording ? "Stop dictation" : "Dictate prompt on-device (\(voice.speechLocale.shortLabel))")

                Spacer()
            }

            if voice.isRecording {
                HStack(spacing: 8) {
                    Circle().fill(Color.red).frame(width: 7, height: 7)
                    Text("Listening (\(voice.speechLocale.shortLabel)) · \(voice.isUsingOnDeviceStt ? "On-Device" : "Cloud STT")")
                        .font(.system(size: 10.5, weight: .semibold))
                        .foregroundColor(.white.opacity(0.85))
                    HStack(spacing: 2) {
                        ForEach(0..<6, id: \.self) { idx in
                            let h = max(3, CGFloat(voice.audioLevel) * 14 * (idx % 2 == 0 ? 1.0 : 0.7))
                            Capsule()
                                .fill(ThemeColors.accentCyan)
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

            HStack(alignment: .bottom, spacing: 10) {
                let skin = settingsService.settings.uiSkin
                let isLcars = skin.isLcars
                let p = LCARSPalette.forSkin(skin)
                TextField(
                    isCreatingNew ? "Describe a coding task…" : "Send a follow-up prompt…",
                    text: $promptDraft,
                    axis: .vertical
                )
                .textFieldStyle(.plain)
                .font(.system(size: 13))
                .foregroundColor(isLcars ? p.textPrimary : .white)
                .lineLimit(1...5)
                .padding(10)
                .background(isLcars ? p.surfaceElevated : Color.white.opacity(0.07), in: RoundedRectangle(cornerRadius: 10))
                .overlay {
                    if isLcars {
                        RoundedRectangle(cornerRadius: 10).strokeBorder(p.primary.opacity(0.55), lineWidth: 1.5)
                    }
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
                    .padding(.horizontal, 14)
                    .padding(.vertical, 9)
                    .background(
                        isLcars
                            ? AnyShape(UnevenRoundedRectangle(topLeadingRadius: 3, bottomLeadingRadius: 3, bottomTrailingRadius: 14, topTrailingRadius: 14, style: .continuous)).fill(p.primary)
                            : AnyShape(Capsule()).fill(ThemeColors.accentCyan)
                    )
                }
                .buttonStyle(.plain)
                .disabled(store.isSending || promptDraft.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty)
            }
        }
    }

    // MARK: - Right Auxiliary Drawer

    private var auxiliaryDrawer: some View {
        VStack(alignment: .leading, spacing: 10) {
            Picker("", selection: $inspectorTab) {
                Text("Diff & Git").tag(0)
                Text("Quotas").tag(1)
            }
            .pickerStyle(.segmented)
            .padding(.horizontal, 12)
            .padding(.top, 14)

            ScrollView(.vertical, showsIndicators: true) {
                if inspectorTab == 0 {
                    diffTabContent
                } else {
                    quotasTabContent
                }
            }
            .padding(.horizontal, 12)
            .padding(.bottom, 16)
        }
    }

    @ViewBuilder
    private var diffTabContent: some View {
        VStack(alignment: .leading, spacing: 10) {
            if let ms = store.selectedMission, !isCreatingNew {
                if let branch = ms.worktreeBranch, !branch.isEmpty {
                    Text(branch)
                        .font(.system(size: 11, weight: .semibold, design: .monospaced))
                        .foregroundColor(ThemeColors.accentCyan)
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
                            Text("Merge")
                                .font(.system(size: 11, weight: .bold))
                                .foregroundColor(.black)
                                .padding(.horizontal, 10)
                                .padding(.vertical, 5)
                                .background(Capsule().fill(Color.green))
                        }
                        .buttonStyle(.plain)

                        Button {
                            Task {
                                if await store.discardWorktree(missionId: ms.id) {
                                    actionFeedback = "Worktree discarded."
                                }
                            }
                        } label: {
                            Text("Discard")
                                .font(.system(size: 11, weight: .semibold))
                                .foregroundColor(.red)
                                .padding(.horizontal, 10)
                                .padding(.vertical, 5)
                                .background(Capsule().fill(Color.red.opacity(0.16)))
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
                        .foregroundColor(.white.opacity(0.45))
                } else {
                    ForEach(files) { fc in
                        HStack {
                            Text(fc.path)
                                .font(.system(size: 11, design: .monospaced))
                                .foregroundColor(.white.opacity(0.9))
                                .lineLimit(1)
                            Spacer()
                            Text("+\(fc.additions)")
                                .font(.system(size: 10, design: .monospaced))
                                .foregroundColor(.green)
                            Text("-\(fc.deletions)")
                                .font(.system(size: 10, design: .monospaced))
                                .foregroundColor(.red)
                        }
                    }
                }

                if let diff = store.selectedDiff?.unifiedDiff, !diff.isEmpty {
                    Text(diff)
                        .font(.system(size: 10, design: .monospaced))
                        .foregroundColor(.white.opacity(0.85))
                        .textSelection(.enabled)
                        .padding(8)
                        .frame(maxWidth: .infinity, alignment: .leading)
                        .background(Color.black.opacity(0.35), in: RoundedRectangle(cornerRadius: 8))
                }
            } else {
                Text("Select a mission to inspect its isolated Git worktree and unified diff.")
                    .font(.system(size: 11))
                    .foregroundColor(.white.opacity(0.45))
            }
        }
    }

    @ViewBuilder
    private var quotasTabContent: some View {
        VStack(alignment: .leading, spacing: 12) {
            if let q = store.quotas {
                ForEach(q.providers) { pq in
                    VStack(alignment: .leading, spacing: 6) {
                        HStack {
                            Text(pq.provider.capitalized)
                                .font(.system(size: 12, weight: .bold))
                                .foregroundColor(.white)
                            Spacer()
                            Text(pq.source)
                                .font(.system(size: 9, design: .monospaced))
                                .foregroundColor(.white.opacity(0.5))
                        }
                        ForEach(pq.groups ?? []) { g in
                            Text(g.name)
                                .font(.system(size: 10, weight: .semibold))
                                .foregroundColor(.white.opacity(0.7))
                            ForEach(g.buckets) { b in
                                VStack(alignment: .leading, spacing: 3) {
                                    HStack {
                                        Text(b.name)
                                            .font(.system(size: 10))
                                            .foregroundColor(.white.opacity(0.8))
                                        Spacer()
                                        Text("\(b.remainingPercent)%")
                                            .font(.system(size: 10, weight: .bold, design: .monospaced))
                                            .foregroundColor(.white)
                                    }
                                    ProgressView(value: min(max(b.remainingFraction, 0), 1))
                                        .tint(b.remainingPercent < 25 ? .orange : ThemeColors.accentCyan)
                                    if let rt = b.resetTime, !rt.isEmpty {
                                        Text("Reset: \(rt)")
                                            .font(.system(size: 9, design: .monospaced))
                                            .foregroundColor(.white.opacity(0.45))
                                    }
                                }
                            }
                        }
                    }
                    .padding(10)
                    .background(Color.white.opacity(0.05), in: RoundedRectangle(cornerRadius: 10))
                }
            }

            Divider().background(Color.white.opacity(0.08))
            Text("Detected Providers")
                .font(.system(size: 11, weight: .bold))
                .foregroundColor(.white.opacity(0.8))
            ForEach(store.providers) { p in
                HStack {
                    Circle().fill(p.available ? Color.green : Color.white.opacity(0.25)).frame(width: 7, height: 7)
                    Text(p.name)
                        .font(.system(size: 11))
                        .foregroundColor(.white.opacity(0.85))
                    Spacer()
                    Text(p.available ? (p.version ?? "Ready") : "Not installed")
                        .font(.system(size: 10, design: .monospaced))
                        .foregroundColor(.white.opacity(0.45))
                }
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
