import SwiftUI
import AppKit
import UniformTypeIdentifiers
import DailyCore

public enum PrismStudioTab: String, CaseIterable, Identifiable {
    case copilot = "Co-Pilot"
    case vault = "Vault"

    public var id: String { rawValue }
}

private enum PrismVaultScope: Equatable {
    case all
    case unfiled
    case folder(UUID)
}

/// Right-hand Assisted Exploration & Clipping Vault Studio Pane for macOS.
public struct PrismSideStudioPane: View {
    @Binding public var activeStudioTab: PrismStudioTab
    @ObservedObject public var engine: PrismWebEngineModel
    @ObservedObject private var prismStore = PrismStore.shared
    @ObservedObject private var settingsService = SettingsService.shared

    public let onOpenUrlInPrism: (String, String?) -> Void
    public let onOpenPhotoViewer: (() -> Void)?
    public let onOpenHistory: (() -> Void)?
    public let onOpenTrash: (() -> Void)?
    public let onClosePane: (() -> Void)?
    public let canToggleFloatingMode: Bool
    public let isFloatingMode: Bool
    public let onToggleFloatingMode: (() -> Void)?

    @State private var turns: [PrismCoPilotTurn] = []
    @State private var isGeneratingTurn: Bool = false
    @State private var customQuestion: String = ""

    @State private var selectedClipFilter: PrismClipType? = nil
    @State private var selectedTagFilter: String? = nil
    @State private var vaultSearchQuery: String = ""
    @State private var vaultScope: PrismVaultScope = .all
    @State private var isMultiSelectMode: Bool = false
    @State private var selectedClipIds: Set<UUID> = []
    @State private var lastOpenedClipId: UUID? = nil
    @State private var editingClip: PrismClip? = nil
    @State private var editNoteText: String = ""
    @State private var editTagsText: String = ""
    @State private var showFolderEditorSheet: Bool = false
    @State private var editingFolderTarget: PrismFolder? = nil
    @State private var folderParentId: UUID? = nil
    @State private var folderDraftName: String = PrismFolder.defaultName
    @State private var folderDraftColorHex: String = PrismFolder.defaultColorHex
    @State private var folderPendingDelete: PrismFolder? = nil
    @State private var showConfirmBulkDelete: Bool = false
    @State private var inspectedImageInput: PrismEphemeralImageInput? = nil

    public init(
        activeStudioTab: Binding<PrismStudioTab>,
        engine: PrismWebEngineModel,
        onOpenUrlInPrism: @escaping (String, String?) -> Void,
        onOpenPhotoViewer: (() -> Void)? = nil,
        onOpenHistory: (() -> Void)? = nil,
        onOpenTrash: (() -> Void)? = nil,
        onClosePane: (() -> Void)? = nil,
        canToggleFloatingMode: Bool = false,
        isFloatingMode: Bool = false,
        onToggleFloatingMode: (() -> Void)? = nil
    ) {
        self._activeStudioTab = activeStudioTab
        self.engine = engine
        self.onOpenUrlInPrism = onOpenUrlInPrism
        self.onOpenPhotoViewer = onOpenPhotoViewer
        self.onOpenHistory = onOpenHistory
        self.onOpenTrash = onOpenTrash
        self.onClosePane = onClosePane
        self.canToggleFloatingMode = canToggleFloatingMode
        self.isFloatingMode = isFloatingMode
        self.onToggleFloatingMode = onToggleFloatingMode
    }

    private var currentFolderId: UUID? {
        if case .folder(let id) = vaultScope { return id }
        return nil
    }

    private var visibleChildFolders: [PrismFolder] {
        switch vaultScope {
        case .all:
            return prismStore.childFolders(of: nil)
        case .unfiled:
            return []
        case .folder(let id):
            return prismStore.childFolders(of: id)
        }
    }

    private var allUniqueTags: [String] {
        Array(Set(prismStore.clips.flatMap(\.tags))).sorted()
    }

    private var filteredClips: [PrismClip] {
        let q = vaultSearchQuery.trimmingCharacters(in: .whitespacesAndNewlines).lowercased()
        return prismStore.clips.filter { clip in
            // When searching with no query inside a specific scope, filter strictly by scope.
            // While typing a search query inside `All` or a folder, match within that folder subtree.
            switch vaultScope {
            case .all:
                break
            case .unfiled:
                if clip.folderId != nil { return false }
            case .folder(let folderId):
                if q.isEmpty {
                    if clip.folderId != folderId { return false }
                } else {
                    let subtree = prismStore.descendantFolderIds(of: folderId)
                    guard let clipFolderId = clip.folderId, subtree.contains(clipFolderId) else { return false }
                }
            }
            if let typeFilter = selectedClipFilter, clip.clipType != typeFilter {
                return false
            }
            if let tagFilter = selectedTagFilter, !clip.tags.contains(tagFilter) {
                return false
            }
            if !q.isEmpty {
                let hay = "\(clip.title) \(clip.domain) \(clip.contentText) \(clip.userNote) \(clip.tags.joined(separator: " "))".lowercased()
                return hay.contains(q)
            }
            return true
        }
    }

    public var body: some View {
        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        let p = LCARSPalette.forSkin(skin)
        return VStack(spacing: 0) {
            headerSwitcher

            coPilotActionsStrip

            if isLcars {
                LCARSSegmentedRule(palette: p, height: 3, label: activeStudioTab == .copilot ? "SCIENCE // CO-PILOT" : "DATA // VAULT", rightEndCap: true)
                    .padding(.horizontal, 12)
                    .padding(.bottom, 6)
            } else {
                Divider().background(Color.white.opacity(0.10))
            }

            if activeStudioTab == .copilot {
                coPilotBody
            } else {
                vaultBody
            }
        }
        .background(isLcars ? Color.black : ThemeColors.panelSurface.opacity(0.88))
        .onAppear {
            Task { @MainActor in
                await prismStore.syncWithSupabase()
            }
        }
        .sheet(item: $editingClip) { clip in
            clipAnnotationSheet(for: clip)
        }
        .sheet(isPresented: $showFolderEditorSheet) {
            folderEditorSheet
        }
        .alert(
            "Delete Folder \"\(folderPendingDelete?.name ?? "")\"?",
            isPresented: Binding(
                get: { folderPendingDelete != nil },
                set: { if !$0 { folderPendingDelete = nil } }
            ),
            presenting: folderPendingDelete
        ) { folder in
            let nestedClips = prismStore.clipCount(inFolder: folder.id, includeSubfolders: true)
            let hasSubfolders = prismStore.descendantFolderIds(of: folder.id).count > 1

            Button("Delete Folder Only (Keep Clips)") {
                if case .folder(let currentId) = vaultScope, currentId == folder.id {
                    vaultScope = folder.parentId.map { .folder($0) } ?? .all
                }
                prismStore.deleteFolder(folder.id, deleteContents: false)
                engine.showToast("Deleted folder (clips kept)")
                folderPendingDelete = nil
            }

            if nestedClips > 0 || hasSubfolders {
                Button("Delete Folder & \(nestedClips) Clip(s)", role: .destructive) {
                    let subtree = prismStore.descendantFolderIds(of: folder.id)
                    if case .folder(let currentId) = vaultScope, subtree.contains(currentId) {
                        vaultScope = folder.parentId.map { .folder($0) } ?? .all
                    }
                    prismStore.deleteFolder(folder.id, deleteContents: true)
                    engine.showToast("Moved folder & \(nestedClips) clip(s) to Vault Trash")
                    folderPendingDelete = nil
                }
            }

            Button("Cancel", role: .cancel) {
                folderPendingDelete = nil
            }
        } message: { folder in
            let nestedClips = prismStore.clipCount(inFolder: folder.id, includeSubfolders: true)
            if nestedClips > 0 {
                Text("Choose whether to keep the \(nestedClips) clip(s) inside (moving them up to the parent level) or move the folder and its contents to Vault Trash.")
            } else {
                Text("This moves the empty folder to Vault Trash.")
            }
        }
        .alert("Delete \(selectedClipIds.count) Selected Clip(s)?", isPresented: $showConfirmBulkDelete) {
            Button("Delete", role: .destructive) {
                let ids = Array(selectedClipIds)
                prismStore.deleteClips(ids)
                engine.showToast("Moved \(ids.count) clip(s) to Vault Trash")
                selectedClipIds.removeAll()
                isMultiSelectMode = false
            }
            Button("Cancel", role: .cancel) { }
        } message: {
            Text("Selected clips will be moved to Vault Trash and can be restored within 30 days.")
        }
    }

    // MARK: - Top Studio Switcher

    private var headerSwitcher: some View {
        HStack(spacing: 6) {
            HStack(spacing: 3) {
                studioTabButton(tab: .copilot, icon: "sparkles", badge: nil)
                studioTabButton(tab: .vault, icon: "tray.full.fill", badge: prismStore.clips.count)
            }
            .padding(3)
            .background(Color.white.opacity(0.06), in: Capsule())

            Spacer(minLength: 4)

            if prismStore.isSyncing {
                ProgressView()
                    .controlSize(.mini)
                    .tint(ThemeColors.accentCyan)
                    .help("Syncing with Supabase...")
            }

            if let onOpenPhotoViewer = onOpenPhotoViewer {
                Button(action: onOpenPhotoViewer) {
                    Image(systemName: "photo.on.rectangle.angled")
                        .font(.system(size: 11, weight: .semibold))
                        .foregroundColor(ThemeColors.accentCyan)
                        .frame(width: 26, height: 26)
                        .background(Color.white.opacity(0.08), in: Circle())
                }
                .buttonStyle(.plain)
                .help("Photo Viewer")

                Rectangle()
                    .fill(Color.white.opacity(0.16))
                    .frame(width: 1, height: 15)
                    .padding(.horizontal, 1)
            }

            if let onOpenHistory = onOpenHistory {
                Button(action: onOpenHistory) {
                    Image(systemName: "clock.arrow.circlepath")
                        .font(.system(size: 11, weight: .semibold))
                        .foregroundColor(.white.opacity(0.82))
                        .frame(width: 26, height: 26)
                        .background(Color.white.opacity(0.08), in: Circle())
                }
                .buttonStyle(.plain)
                .help("Local Browsing History (⌘Y)")
            }

            if let onOpenTrash = onOpenTrash {
                Button {
                    Task { @MainActor in
                        await prismStore.loadRemoteTrash()
                    }
                    onOpenTrash()
                } label: {
                    ZStack(alignment: .topTrailing) {
                        Image(systemName: "trash")
                            .font(.system(size: 11, weight: .semibold))
                            .foregroundColor(.white.opacity(0.82))
                            .frame(width: 26, height: 26)
                            .background(Color.white.opacity(0.08), in: Circle())
                        if prismStore.totalTrashedCount > 0 {
                            Circle()
                                .fill(Color(hex: "#EF4444"))
                                .frame(width: 6, height: 6)
                                .offset(x: 1, y: -1)
                        }
                    }
                }
                .buttonStyle(.plain)
                .help("Vault Trash (Recently Deleted)")
            }

            if canToggleFloatingMode, let onToggleFloatingMode = onToggleFloatingMode {
                Button(action: onToggleFloatingMode) {
                    Image(systemName: isFloatingMode ? "sidebar.right" : "macwindow.on.rectangle")
                        .font(.system(size: 11, weight: .semibold))
                        .foregroundColor(.white.opacity(0.82))
                        .frame(width: 26, height: 26)
                        .background(Color.white.opacity(0.08), in: Circle())
                }
                .buttonStyle(.plain)
                .help(isFloatingMode ? "Dock Studio Side-by-Side" : "Float Studio Pane")
            }

            if let onClosePane = onClosePane {
                Button(action: onClosePane) {
                    Image(systemName: "xmark")
                        .font(.system(size: 11, weight: .bold))
                        .foregroundColor(.white.opacity(0.75))
                        .frame(width: 26, height: 26)
                        .background(Color.white.opacity(0.08), in: Circle())
                }
                .buttonStyle(.plain)
                .help("Close Studio Pane")
            }
        }
        .padding(.horizontal, 12)
        .padding(.vertical, 9)
    }

    private func studioTabButton(tab: PrismStudioTab, icon: String, badge: Int?) -> some View {
        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        let p = LCARSPalette.forSkin(skin)
        let isSelected = (activeStudioTab == tab)
        let tabColor = tab == .copilot ? p.primary : p.secondary
        return Button {
            if isLcars { LCARSSoundEngine.shared.play(.tab) }
            withAnimation(.spring(response: 0.28, dampingFraction: 0.8)) {
                activeStudioTab = tab
            }
        } label: {
            ViewThatFits(in: .horizontal) {
                HStack(spacing: 4) {
                    Image(systemName: icon)
                        .font(.system(size: 11, weight: .semibold))
                    Text(isLcars ? tab.rawValue.uppercased() : tab.rawValue)
                        .font(isLcars ? .lcars(size: 11, weight: .bold) : .system(size: 11.5, weight: .semibold))
                        .lineLimit(1)
                    if let badge = badge, badge > 0 {
                        Text("\(badge)")
                            .font(isLcars ? .lcarsNumeric(size: 9.5, weight: .bold) : .system(size: 9.5, weight: .bold, design: .rounded))
                            .lineLimit(1)
                            .padding(.horizontal, 5)
                            .padding(.vertical, 1)
                            .background((isLcars && isSelected ? Color.black.opacity(0.22) : Color.white.opacity(isSelected ? 0.22 : 0.10)), in: Capsule())
                    }
                }
                .fixedSize(horizontal: true, vertical: false)

                HStack(spacing: 4) {
                    Text(isLcars ? tab.rawValue.uppercased() : tab.rawValue)
                        .font(isLcars ? .lcars(size: 11, weight: .bold) : .system(size: 11.5, weight: .semibold))
                        .lineLimit(1)
                    if let badge = badge, badge > 0 {
                        Text("\(badge)")
                            .font(isLcars ? .lcarsNumeric(size: 9.5, weight: .bold) : .system(size: 9.5, weight: .bold, design: .rounded))
                            .lineLimit(1)
                            .padding(.horizontal, 5)
                            .padding(.vertical, 1)
                            .background((isLcars && isSelected ? Color.black.opacity(0.22) : Color.white.opacity(isSelected ? 0.22 : 0.10)), in: Capsule())
                    }
                }
                .fixedSize(horizontal: true, vertical: false)
            }
            .foregroundColor(isSelected ? (isLcars ? p.textOnPill : .white) : (isLcars ? p.textPrimary : .white.opacity(0.65)))
            .padding(.horizontal, 9)
            .frame(height: 28)
            .background {
                if isSelected {
                    if isLcars {
                        UnevenRoundedRectangle(
                            topLeadingRadius: tab == .copilot ? 14 : 4,
                            bottomLeadingRadius: tab == .copilot ? 14 : 4,
                            bottomTrailingRadius: tab == .copilot ? 4 : 14,
                            topTrailingRadius: tab == .copilot ? 4 : 14,
                            style: .continuous
                        )
                        .fill(tabColor)
                    } else {
                        Capsule()
                            .fill(LinearGradient(
                                colors: [ThemeColors.accentBlue.opacity(0.75), ThemeColors.accentCyan.opacity(0.45)],
                                startPoint: .topLeading,
                                endPoint: .bottomTrailing
                            ))
                    }
                }
            }
        }
        .buttonStyle(.plain)
    }

    // MARK: - Co-Pilot Action Chips (Available in both Co-Pilot & Vault)

    private var coPilotActionsStrip: some View {
        VStack(spacing: 6) {
            LazyVGrid(columns: [GridItem(.flexible(), spacing: 6), GridItem(.flexible(), spacing: 6)], spacing: 6) {
                ForEach(PrismCoPilotAction.allCases) { action in
                    Button {
                        if activeStudioTab != .copilot {
                            withAnimation(.spring(response: 0.28, dampingFraction: 0.82)) {
                                activeStudioTab = .copilot
                            }
                        }
                        triggerCoPilotAction(action)
                    } label: {
                        HStack(spacing: 5) {
                            Image(systemName: action.iconName)
                                .font(.system(size: 10.5, weight: .semibold))
                                .foregroundColor(Color(hex: action.accentHex))
                            Text(action.title)
                                .font(.system(size: 11, weight: .semibold))
                                .foregroundColor(.white.opacity(0.92))
                                .lineLimit(1)
                            Spacer(minLength: 0)
                        }
                        .padding(.horizontal, 9)
                        .padding(.vertical, 6)
                        .frame(maxWidth: .infinity, alignment: .leading)
                        .background(Color(hex: action.accentHex).opacity(0.14), in: RoundedRectangle(cornerRadius: 8))
                        .overlay(RoundedRectangle(cornerRadius: 8).strokeBorder(Color(hex: action.accentHex).opacity(0.35), lineWidth: 1))
                    }
                    .buttonStyle(.plain)
                    .disabled(isGeneratingTurn || engine.currentURLString.isEmpty)
                    .help("Run \(action.title) on current page")
                }
            }
        }
        .padding(.horizontal, 14)
        .padding(.vertical, 8)
        .background(Color.black.opacity(0.20))
    }

    // MARK: - Co-Pilot Body

    private var coPilotBody: some View {
        VStack(spacing: 0) {
            ScrollView(.vertical, showsIndicators: false) {
                VStack(alignment: .leading, spacing: 12) {
                    if isGeneratingTurn {
                        HStack(spacing: 10) {
                            ProgressView()
                                .controlSize(.small)
                                .tint(ThemeColors.accentCyan)
                            Text("Synthesizing page insights...")
                                .font(.system(size: 12, weight: .medium))
                                .foregroundColor(ThemeColors.fgMutedDark)
                        }
                        .padding(12)
                        .frame(maxWidth: .infinity, alignment: .leading)
                        .background(Color.white.opacity(0.05), in: RoundedRectangle(cornerRadius: 12))
                    }

                    if turns.isEmpty && !isGeneratingTurn {
                        VStack(alignment: .leading, spacing: 8) {
                            HStack(spacing: 6) {
                                Image(systemName: "sparkles")
                                    .foregroundColor(ThemeColors.accentCyan)
                                Text("Prism Assisted Exploration")
                                    .font(.system(size: 13, weight: .bold))
                                    .foregroundColor(.white)
                            }
                            Text(engine.currentURLString.isEmpty
                                 ? "Open any web page to summarize articles, extract tasks straight into TagDoS, isolate numbers/prices, or ask questions about the page."
                                 : "Tap a quick chip above or ask any question about \"\(engine.pageTitle.isEmpty ? PrismSearchEngine.extractCleanDomain(from: engine.currentURLString) : engine.pageTitle)\".")
                                .font(.system(size: 12))
                                .foregroundColor(ThemeColors.fgMutedDark)
                                .fixedSize(horizontal: false, vertical: true)
                        }
                        .padding(14)
                        .background(Color.white.opacity(0.05), in: RoundedRectangle(cornerRadius: 14))
                    }

                    ForEach(turns) { turn in
                        coPilotTurnCard(turn)
                    }
                }
                .padding(14)
            }

            Divider().background(Color.white.opacity(0.10))

            // Freeform Contextual Q&A Bar
            HStack(spacing: 8) {
                TextField("Ask about this page...", text: $customQuestion)
                    .textFieldStyle(.plain)
                    .font(.system(size: 12.5))
                    .foregroundColor(.white)
                    .onSubmit {
                        submitCustomQuestion()
                    }

                Button {
                    submitCustomQuestion()
                } label: {
                    Image(systemName: "arrow.up.circle.fill")
                        .font(.system(size: 20))
                        .foregroundColor(customQuestion.trimmingCharacters(in: .whitespaces).isEmpty || engine.currentURLString.isEmpty
                                         ? Color.white.opacity(0.25)
                                         : ThemeColors.accentCyan)
                }
                .buttonStyle(.plain)
                .disabled(customQuestion.trimmingCharacters(in: .whitespaces).isEmpty || engine.currentURLString.isEmpty || isGeneratingTurn)
            }
            .padding(.horizontal, 12)
            .padding(.vertical, 9)
            .background(Color.white.opacity(0.07), in: RoundedRectangle(cornerRadius: 12))
            .padding(12)
        }
    }

    private func coPilotTurnCard(_ turn: PrismCoPilotTurn) -> some View {
        VStack(alignment: .leading, spacing: 10) {
            HStack {
                Text(turn.prompt)
                    .font(.system(size: 11.5, weight: .bold))
                    .foregroundColor(ThemeColors.accentCyan)
                    .lineLimit(1)
                Spacer()
                Text(turn.isAiGenerated ? "Gemini Flash" : "Local Extract")
                    .font(.system(size: 9.5, weight: .semibold))
                    .foregroundColor(ThemeColors.fgMutedDark)
                    .padding(.horizontal, 6)
                    .padding(.vertical, 2)
                    .background(Color.white.opacity(0.07), in: Capsule())
            }

            Text(turn.responseMarkdown)
                .font(.system(size: 12.5))
                .foregroundColor(.white.opacity(0.94))
                .textSelection(.enabled)
                .fixedSize(horizontal: false, vertical: true)

            if !turn.keyBullets.isEmpty {
                VStack(alignment: .leading, spacing: 5) {
                    ForEach(turn.keyBullets, id: \.self) { bullet in
                        HStack(alignment: .top, spacing: 6) {
                            Circle()
                                .fill(ThemeColors.accentCyan)
                                .frame(width: 5, height: 5)
                                .padding(.top, 5)
                            Text(bullet)
                                .font(.system(size: 12))
                                .foregroundColor(.white.opacity(0.86))
                                .textSelection(.enabled)
                                .fixedSize(horizontal: false, vertical: true)
                        }
                    }
                }
            }

            HStack(spacing: 8) {
                Button {
                    _ = prismStore.saveAISummaryClip(turn: turn)
                    engine.showToast("Saved AI Note to Vault")
                } label: {
                    Label("Save to Vault", systemImage: "tray.and.arrow.down.fill")
                        .font(.system(size: 11, weight: .semibold))
                        .foregroundColor(ThemeColors.accentCyan)
                        .padding(.horizontal, 9)
                        .padding(.vertical, 5)
                        .background(ThemeColors.accentCyan.opacity(0.14), in: Capsule())
                }
                .buttonStyle(.plain)

                if !turn.extractedTasks.isEmpty {
                    Button {
                        prismStore.sendTasksToTagdosQuickNote(
                            tasks: turn.extractedTasks,
                            pageTitle: turn.pageTitle,
                            sourceUrl: turn.sourceUrl
                        )
                        engine.showToast("Sent \(turn.extractedTasks.count) task(s) to TagDoS")
                    } label: {
                        Label("→ TagDoS", systemImage: "checklist")
                            .font(.system(size: 11, weight: .semibold))
                            .foregroundColor(Color(hex: "#FFB300"))
                            .padding(.horizontal, 9)
                            .padding(.vertical, 5)
                            .background(Color(hex: "#FFB300").opacity(0.15), in: Capsule())
                    }
                    .buttonStyle(.plain)
                }

                Spacer()
            }
        }
        .padding(12)
        .background(Color.white.opacity(0.06), in: RoundedRectangle(cornerRadius: 14))
        .overlay(RoundedRectangle(cornerRadius: 14).strokeBorder(Color.white.opacity(0.10), lineWidth: 1))
    }

    public func triggerCoPilotAction(_ action: PrismCoPilotAction, overrideSelectedText: String? = nil) {
        guard !engine.currentURLString.isEmpty else { return }
        activeStudioTab = .copilot
        isGeneratingTurn = true

        Task {
            let ctx = await engine.extractPageContext()
            let sel = overrideSelectedText ?? ctx.selectedText
            let turn = await PrismCoPilotService.shared.runAction(
                action,
                pageTitle: ctx.title.isEmpty ? engine.pageTitle : ctx.title,
                pageUrl: ctx.url.isEmpty ? engine.currentURLString : ctx.url,
                bodyText: ctx.bodyText,
                selectedText: sel,
                apiKey: settingsService.settings.geminiApiKey
            )
            withAnimation(.spring(response: 0.3, dampingFraction: 0.8)) {
                turns.insert(turn, at: 0)
                isGeneratingTurn = false
            }
        }
    }

    private func submitCustomQuestion() {
        let q = customQuestion.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !q.isEmpty, !engine.currentURLString.isEmpty else { return }
        customQuestion = ""
        isGeneratingTurn = true

        Task {
            let ctx = await engine.extractPageContext()
            let turn = await PrismCoPilotService.shared.askQuestion(
                question: q,
                pageTitle: ctx.title.isEmpty ? engine.pageTitle : ctx.title,
                pageUrl: ctx.url.isEmpty ? engine.currentURLString : ctx.url,
                bodyText: ctx.bodyText,
                selectedText: ctx.selectedText,
                apiKey: settingsService.settings.geminiApiKey
            )
            withAnimation(.spring(response: 0.3, dampingFraction: 0.8)) {
                turns.insert(turn, at: 0)
                isGeneratingTurn = false
            }
        }
    }

    // MARK: - Vault Body

    private var vaultBody: some View {
        VStack(spacing: 0) {
            // Search Box + Inline Manual Refresh
            HStack(spacing: 8) {
                HStack(spacing: 8) {
                    Image(systemName: "magnifyingglass")
                        .font(.system(size: 12))
                        .foregroundColor(ThemeColors.fgMutedDark)
                    TextField("Search links, quotes, images, #tags...", text: $vaultSearchQuery)
                        .textFieldStyle(.plain)
                        .font(.system(size: 12.5))
                        .foregroundColor(.white)
                    if !vaultSearchQuery.isEmpty {
                        Button {
                            vaultSearchQuery = ""
                        } label: {
                            Image(systemName: "xmark.circle.fill")
                                .font(.system(size: 12))
                                .foregroundColor(ThemeColors.fgMutedDark)
                        }
                        .buttonStyle(.plain)
                    }
                }
                .padding(.horizontal, 10)
                .padding(.vertical, 7)
                .background(Color.white.opacity(0.07), in: RoundedRectangle(cornerRadius: 10))

                Button {
                    prismStore.setLocalOnlyMode(!prismStore.isLocalOnlyMode)
                } label: {
                    HStack(spacing: 4) {
                        Image(systemName: prismStore.isLocalOnlyMode ? "lock.shield.fill" : "icloud")
                            .font(.system(size: 10.5, weight: .semibold))
                        Text(prismStore.isLocalOnlyMode ? "Local-Only" : "Cloud")
                            .font(.system(size: 10.5, weight: .semibold))
                            .lineLimit(1)
                    }
                    .foregroundColor(prismStore.isLocalOnlyMode ? Color(hex: "#10B981") : ThemeColors.fgMutedDark)
                    .padding(.horizontal, 8)
                    .padding(.vertical, 5)
                    .background(
                        prismStore.isLocalOnlyMode ? Color(hex: "#10B981").opacity(0.16) : Color.white.opacity(0.07),
                        in: Capsule()
                    )
                    .overlay(
                        Capsule().strokeBorder(
                            prismStore.isLocalOnlyMode ? Color(hex: "#10B981").opacity(0.4) : Color.clear,
                            lineWidth: 1
                        )
                    )
                }
                .buttonStyle(.plain)
                .fixedSize(horizontal: true, vertical: false)
                .help(prismStore.isLocalOnlyMode
                    ? "Prism is 100% Local-Only (0 Cloud sync). Click to enable Cloud Sync."
                    : "Cloud Sync active. Click to switch Prism to 100% Local-Only.")

                Button {
                    Task { @MainActor in
                        await prismStore.syncWithSupabase(forceFullPull: true)
                    }
                } label: {
                    Image(systemName: "arrow.clockwise")
                        .font(.system(size: 11.5, weight: .semibold))
                        .foregroundColor(prismStore.isSyncing ? ThemeColors.accentCyan : ThemeColors.fgMutedDark)
                        .frame(width: 28, height: 28)
                        .background(Color.white.opacity(0.07), in: Circle())
                }
                .buttonStyle(.plain)
                .disabled(prismStore.isSyncing || prismStore.isLocalOnlyMode)
                .opacity(prismStore.isLocalOnlyMode ? 0.4 : 1.0)
                .help(prismStore.isLocalOnlyMode ? "Disabled in Local-Only mode" : "Refresh Vault from Supabase")
            }
            .padding(.horizontal, 14)
            .padding(.top, 10)

            // Folder Scope + Multi-Select Toolbar
            vaultFoldersToolbar
                .padding(.horizontal, 14)
                .padding(.top, 8)

            if isMultiSelectMode {
                bulkSelectionBar
                    .padding(.horizontal, 14)
                    .padding(.top, 6)
            }

            // Type Filter Grid (mouse-friendly, zero horizontal scrolling needed)
            LazyVGrid(columns: [GridItem(.adaptive(minimum: 68), spacing: 6)], spacing: 6) {
                filterChip(title: "All", icon: "square.grid.2x2", isSelected: selectedClipFilter == nil) {
                    selectedClipFilter = nil
                }
                ForEach(PrismClipType.allCases, id: \.self) { type in
                    filterChip(
                        title: type.displayName,
                        icon: type.iconName,
                        accentHex: type.accentHex,
                        isSelected: selectedClipFilter == type
                    ) {
                        selectedClipFilter = (selectedClipFilter == type) ? nil : type
                    }
                }
            }
            .padding(.horizontal, 14)
            .padding(.vertical, 8)

            if !allUniqueTags.isEmpty {
                ScrollView(.horizontal, showsIndicators: false) {
                    HStack(spacing: 6) {
                        ForEach(allUniqueTags, id: \.self) { tag in
                            let active = (selectedTagFilter == tag)
                            Button {
                                selectedTagFilter = active ? nil : tag
                            } label: {
                                Text("#\(tag)")
                                    .font(.system(size: 10.5, weight: .semibold))
                                    .foregroundColor(active ? .black : ThemeColors.accentCyan)
                                    .padding(.horizontal, 8)
                                    .padding(.vertical, 3)
                                    .background(active ? ThemeColors.accentCyan : ThemeColors.accentCyan.opacity(0.12), in: Capsule())
                            }
                            .buttonStyle(.plain)
                        }
                    }
                    .padding(.horizontal, 14)
                    .padding(.bottom, 6)
                }
            }

            Divider().background(Color.white.opacity(0.08))

            ScrollViewReader { scrollProxy in
                ScrollView(.vertical, showsIndicators: false) {
                    LazyVStack(spacing: 10) {
                        if vaultSearchQuery.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty && !visibleChildFolders.isEmpty {
                            VStack(alignment: .leading, spacing: 6) {
                                ForEach(visibleChildFolders) { folder in
                                    folderRowCard(folder)
                                }
                            }
                        }

                        if filteredClips.isEmpty && visibleChildFolders.isEmpty {
                            VStack(spacing: 8) {
                                Image(systemName: currentFolderId != nil ? "folder" : "tray")
                                    .font(.system(size: 26))
                                    .foregroundColor(ThemeColors.fgMutedDark)
                                Text(currentFolderId != nil ? "This folder is empty" : "Your Prism Vault is clean")
                                    .font(.system(size: 13, weight: .semibold))
                                    .foregroundColor(.white)
                                Text("Save links from the Omnibox, highlight quotes on any page, right-click an image, or move clips here.")
                                    .font(.system(size: 11.5))
                                    .foregroundColor(ThemeColors.fgMutedDark)
                                    .multilineTextAlignment(.center)
                            }
                            .padding(24)
                        } else {
                            ForEach(filteredClips) { clip in
                                vaultClipCard(clip)
                                    .id(clip.id)
                            }
                        }
                    }
                    .padding(14)
                }
                .onChange(of: prismStore.focusedVaultClipId) { _, targetId in
                    guard let targetId,
                          let targetClip = prismStore.clips.first(where: { $0.id == targetId }) else { return }
                    vaultSearchQuery = ""
                    selectedTagFilter = nil
                    if let selectedClipFilter, selectedClipFilter != targetClip.clipType {
                        self.selectedClipFilter = nil
                    }
                    if let folderId = targetClip.folderId {
                        vaultScope = .folder(folderId)
                    } else if vaultScope != .all {
                        vaultScope = .unfiled
                    }
                    DispatchQueue.main.asyncAfter(deadline: .now() + 0.08) {
                        withAnimation(.easeInOut(duration: 0.25)) {
                            scrollProxy.scrollTo(targetId, anchor: .center)
                        }
                    }
                }
            }
        }
    }

    private func filterChip(title: String, icon: String, accentHex: String? = nil, isSelected: Bool, action: @escaping () -> Void) -> some View {
        let tint = accentHex.map { Color(hex: $0) } ?? ThemeColors.accentCyan
        return Button(action: action) {
            HStack(spacing: 4) {
                Image(systemName: icon)
                    .font(.system(size: 10.5, weight: .semibold))
                Text(title)
                    .font(.system(size: 11, weight: .semibold))
                    .lineLimit(1)
            }
            .fixedSize(horizontal: true, vertical: false)
            .foregroundColor(isSelected ? .white : .white.opacity(0.70))
            .padding(.horizontal, 8)
            .frame(maxWidth: .infinity)
            .frame(height: 26)
            .background(isSelected ? tint.opacity(0.28) : Color.white.opacity(0.06), in: Capsule())
            .overlay(Capsule().strokeBorder(isSelected ? tint.opacity(0.65) : Color.white.opacity(0.10), lineWidth: 1))
        }
        .buttonStyle(.plain)
    }

    private func sendClipToPositron(_ clip: PrismClip) {
        let snippet = clip.contentText.isEmpty ? "" : "\n\nContext:\n\(clip.contentText.prefix(1200))"
        let draft = "From Prism (\(clip.title) — \(clip.sourceUrl)):\(snippet)"
        PositronStore.shared.stageDraft(prompt: draft, contextLabel: "Prism")
        if let u = URL(string: "daily://positron") {
            NSWorkspace.shared.open(u)
        }
    }

    private func openClipInCurrentTab(_ clip: PrismClip) {
        guard !clip.sourceUrl.isEmpty else { return }
        lastOpenedClipId = clip.id
        onOpenUrlInPrism(clip.sourceUrl, clip.title)
    }

    private func vaultClipCard(_ clip: PrismClip) -> some View {
        let accent = Color(hex: clip.clipType.accentHex)
        let isSelected = selectedClipIds.contains(clip.id)
        let activeDomainMatch = lastOpenedClipId == clip.id
            && !clip.domain.isEmpty
            && PrismSearchEngine.extractCleanDomain(from: engine.currentURLString)
                .caseInsensitiveCompare(clip.domain) == .orderedSame
        let isActiveInCurrentTab = !engine.currentURLString.isEmpty
            && (clip.matchesActiveUrl(engine.currentURLString) || activeDomainMatch)
        let isHighlighted = isMultiSelectMode ? isSelected : isActiveInCurrentTab
        let assignedFolder = prismStore.folder(by: clip.folderId)
        return VStack(alignment: .leading, spacing: 8) {
            HStack(spacing: 6) {
                if isMultiSelectMode {
                    Button {
                        toggleClipSelection(clip.id)
                    } label: {
                        Image(systemName: isSelected ? "checkmark.circle.fill" : "circle")
                            .font(.system(size: 14, weight: .semibold))
                            .foregroundColor(isSelected ? ThemeColors.accentCyan : .white.opacity(0.45))
                    }
                    .buttonStyle(.plain)
                }

                Image(systemName: clip.clipType.iconName)
                    .font(.system(size: 11, weight: .bold))
                    .foregroundColor(accent)
                Text(clip.domain.isEmpty ? clip.clipType.singularLabel : clip.domain)
                    .font(.system(size: 10.5, weight: .semibold))
                    .foregroundColor(accent)
                    .lineLimit(1)

                if prismStore.isLocalOnlyClip(clip.id) {
                    Image(systemName: "lock.shield.fill")
                        .font(.system(size: 9.5, weight: .semibold))
                        .foregroundColor(Color(hex: "#10B981"))
                        .help("Stored strictly locally on this device")
                }

                if !isMultiSelectMode && isActiveInCurrentTab {
                    HStack(spacing: 4) {
                        Circle()
                            .fill(ThemeColors.accentCyan)
                            .frame(width: 5, height: 5)
                        Text("Active")
                            .font(.system(size: 9.5, weight: .bold))
                            .foregroundColor(ThemeColors.accentCyan)
                    }
                    .padding(.horizontal, 6)
                    .padding(.vertical, 2)
                    .background(ThemeColors.accentCyan.opacity(0.16), in: Capsule())
                }

                if let assignedFolder, vaultScope == .all {
                    HStack(spacing: 3) {
                        Image(systemName: "folder.fill")
                            .font(.system(size: 9))
                            .foregroundColor(Color(hex: assignedFolder.colorHex))
                        Text(assignedFolder.name)
                            .font(.system(size: 9.5, weight: .semibold))
                            .foregroundColor(.white.opacity(0.80))
                            .lineLimit(1)
                    }
                    .padding(.horizontal, 6)
                    .padding(.vertical, 2)
                    .background(Color(hex: assignedFolder.colorHex).opacity(0.16), in: Capsule())
                }

                Spacer()

                Menu {
                    Button {
                        prismStore.moveClips([clip.id], toFolder: nil)
                        engine.showToast("Moved to Unfiled")
                    } label: {
                        Label("Unfiled (Root)", systemImage: clip.folderId == nil ? "checkmark" : "tray")
                    }

                    if !prismStore.folders.isEmpty {
                        Divider()
                        ForEach(prismStore.flattenedFolderHierarchy()) { node in
                            Button {
                                prismStore.moveClips([clip.id], toFolder: node.folder.id)
                                engine.showToast("Moved to \(node.folder.name)")
                            } label: {
                                let indent = String(repeating: "  ", count: node.depth)
                                let prefix = clip.folderId == node.folder.id ? "✓ " : ""
                                Text("\(indent)\(prefix)\(node.folder.name)")
                            }
                        }
                    }

                    Divider()
                    Button {
                        presentCreateFolderSheet(parentId: currentFolderId)
                    } label: {
                        Label("New Folder...", systemImage: "folder.badge.plus")
                    }
                } label: {
                    Image(systemName: "folder")
                        .font(.system(size: 11))
                        .foregroundColor(assignedFolder != nil ? Color(hex: assignedFolder!.colorHex) : .white.opacity(0.55))
                }
                .menuStyle(.borderlessButton)
                .frame(width: 20)
                .help("Move to Folder")

                Button {
                    prismStore.toggleFavoriteClip(clip.id)
                } label: {
                    Image(systemName: clip.isFavorite ? "star.fill" : "star")
                        .font(.system(size: 11.5))
                        .foregroundColor(clip.isFavorite ? Color(hex: "#FFD166") : .white.opacity(0.45))
                }
                .buttonStyle(.plain)

                Button {
                    sendClipToPositron(clip)
                } label: {
                    Image(systemName: "cpu.fill")
                        .font(.system(size: 11))
                        .foregroundColor(Color(hex: "#38BDF8"))
                }
                .buttonStyle(.plain)
                .help("Send clip to Positron Studio")

                Button {
                    editingClip = clip
                    editNoteText = clip.userNote
                    editTagsText = clip.tags.joined(separator: ", ")
                } label: {
                    Image(systemName: "tag")
                        .font(.system(size: 11))
                        .foregroundColor(.white.opacity(0.55))
                }
                .buttonStyle(.plain)
                .help("Edit Note & Tags")

                Button {
                    prismStore.deleteClip(clip.id)
                } label: {
                    Image(systemName: "trash")
                        .font(.system(size: 11))
                        .foregroundColor(.white.opacity(0.45))
                }
                .buttonStyle(.plain)
                .help("Delete Clip")
            }

            HStack(alignment: .top, spacing: 10) {
                VStack(alignment: .leading, spacing: 6) {
                    Button {
                        if isMultiSelectMode {
                            toggleClipSelection(clip.id)
                        } else {
                            openClipInCurrentTab(clip)
                        }
                    } label: {
                        Text(clip.title)
                            .font(.system(size: 13, weight: .bold, design: .rounded))
                            .foregroundColor(.white)
                            .lineLimit(2)
                            .multilineTextAlignment(.leading)
                            .frame(maxWidth: .infinity, alignment: .leading)
                    }
                    .buttonStyle(.plain)

                    if clip.clipType != .image && !clip.contentText.isEmpty {
                        Text(clip.contentText)
                            .font(.system(size: 12))
                            .foregroundColor(.white.opacity(0.86))
                            .lineLimit(5)
                            .padding(8)
                            .frame(maxWidth: .infinity, alignment: .leading)
                            .background(Color.white.opacity(0.05), in: RoundedRectangle(cornerRadius: 8))
                    }
                }
                .frame(maxWidth: .infinity, alignment: .leading)

                if clip.clipType != .image,
                   let thumbUrlString = clip.resolvedLinkThumbnailUrl,
                   let thumbUrl = URL(string: thumbUrlString) {
                    Button {
                        PrismWindowManager.shared.openImageEditorWindow(
                            input: PrismEphemeralImageInput(
                                title: clip.title.isEmpty ? "Image Preview" : clip.title,
                                remoteUrl: thumbUrlString
                            )
                        )
                    } label: {
                        AsyncImage(url: thumbUrl) { phase in
                            if case .success(let image) = phase {
                                image
                                    .resizable()
                                    .scaledToFill()
                                    .frame(width: 56, height: 56)
                                    .clipShape(RoundedRectangle(cornerRadius: 10))
                                    .overlay(
                                        RoundedRectangle(cornerRadius: 10)
                                            .strokeBorder(Color.white.opacity(0.14), lineWidth: 1)
                                    )
                            }
                        }
                    }
                    .buttonStyle(.plain)
                    .help("Zoom / Rotate / Crop Locally (no Vault duplicate)")
                }
            }

            if clip.clipType == .image {
                PrismClipImageView(clip: clip) { data, remoteUrl in
                    PrismWindowManager.shared.openImageEditorWindow(
                        input: PrismEphemeralImageInput(
                            title: clip.title.isEmpty ? "Clipped Image" : clip.title,
                            initialData: data,
                            remoteUrl: remoteUrl
                        )
                    )
                }
                if !clip.contentText.isEmpty {
                    Text(clip.contentText)
                        .font(.system(size: 12))
                        .foregroundColor(.white.opacity(0.86))
                        .lineLimit(5)
                        .padding(8)
                        .frame(maxWidth: .infinity, alignment: .leading)
                        .background(Color.white.opacity(0.05), in: RoundedRectangle(cornerRadius: 8))
                }
            }

            if !clip.userNote.isEmpty {
                Text(clip.userNote)
                    .font(.system(size: 11.5, weight: .medium))
                    .foregroundColor(ThemeColors.accentCyan.opacity(0.9))
                    .lineLimit(2)
            }

            if !clip.tags.isEmpty {
                HStack(spacing: 4) {
                    ForEach(clip.tags, id: \.self) { t in
                        Text("#\(t)")
                            .font(.system(size: 10, weight: .semibold))
                            .foregroundColor(ThemeColors.fgMutedDark)
                            .padding(.horizontal, 6)
                            .padding(.vertical, 2)
                            .background(Color.white.opacity(0.06), in: Capsule())
                    }
                }
            }

            HStack(spacing: 8) {
                Button {
                    _ = prismStore.sendClipToTagdos(clip)
                    engine.showToast("Mirrored to TagDoS (#prism)")
                } label: {
                    Label(clip.tagdosNoteId != nil ? "In TagDoS" : "→ TagDoS", systemImage: clip.tagdosNoteId != nil ? "checkmark.circle.fill" : "checklist")
                        .font(.system(size: 10.5, weight: .semibold))
                        .foregroundColor(Color(hex: "#FFB300"))
                        .padding(.horizontal, 8)
                        .padding(.vertical, 4)
                        .background(Color(hex: "#FFB300").opacity(0.13), in: Capsule())
                }
                .buttonStyle(.plain)

                Button {
                    prismStore.saveUrlToNewsReadLater(
                        url: clip.sourceUrl,
                        title: clip.title,
                        previewImageUrl: clip.previewImageUrl,
                        summary: clip.contentText
                    )
                    engine.showToast("Added to News Read Later")
                } label: {
                    Label("Read Later", systemImage: "bookmark")
                        .font(.system(size: 10.5, weight: .semibold))
                        .foregroundColor(ThemeColors.accentCyan)
                        .padding(.horizontal, 8)
                        .padding(.vertical, 4)
                        .background(ThemeColors.accentCyan.opacity(0.13), in: Capsule())
                }
                .buttonStyle(.plain)

                Spacer()
            }
        }
        .padding(12)
        .background((isHighlighted ? ThemeColors.accentCyan.opacity(0.14) : Color.white.opacity(0.06)), in: RoundedRectangle(cornerRadius: 14))
        .overlay(
            RoundedRectangle(cornerRadius: 14)
                .strokeBorder(
                    (isHighlighted ? ThemeColors.accentCyan.opacity(isMultiSelectMode ? 0.60 : 0.85) : Color.white.opacity(0.10)),
                    lineWidth: (!isMultiSelectMode && isActiveInCurrentTab) ? 1.5 : 1
                )
        )
        .contentShape(RoundedRectangle(cornerRadius: 14))
        .onTapGesture {
            if isMultiSelectMode {
                toggleClipSelection(clip.id)
            } else {
                openClipInCurrentTab(clip)
            }
        }
    }

    // MARK: - Hierarchical Folders UI

    private var vaultFoldersToolbar: some View {
        VStack(alignment: .leading, spacing: 6) {
            HStack(spacing: 6) {
                Button {
                    vaultScope = .all
                } label: {
                    HStack(spacing: 4) {
                        Image(systemName: "tray.full.fill")
                            .font(.system(size: 10))
                        Text("All (\(prismStore.clips.count))")
                            .font(.system(size: 11, weight: .semibold))
                            .lineLimit(1)
                    }
                    .foregroundColor(vaultScope == .all ? .black : .white.opacity(0.82))
                    .padding(.horizontal, 9)
                    .padding(.vertical, 5)
                    .background(vaultScope == .all ? ThemeColors.accentCyan : Color.white.opacity(0.07), in: Capsule())
                }
                .buttonStyle(.plain)

                Button {
                    vaultScope = .unfiled
                } label: {
                    HStack(spacing: 4) {
                        Image(systemName: "tray")
                            .font(.system(size: 10))
                        Text("Unfiled (\(prismStore.clipCount(inFolder: nil)))")
                            .font(.system(size: 11, weight: .semibold))
                            .lineLimit(1)
                    }
                    .foregroundColor(vaultScope == .unfiled ? .black : .white.opacity(0.82))
                    .padding(.horizontal, 9)
                    .padding(.vertical, 5)
                    .background(vaultScope == .unfiled ? ThemeColors.accentCyan : Color.white.opacity(0.07), in: Capsule())
                }
                .buttonStyle(.plain)

                Spacer()

                Button {
                    presentCreateFolderSheet(parentId: currentFolderId)
                } label: {
                    Label("Folder", systemImage: "folder.badge.plus")
                        .font(.system(size: 11, weight: .semibold))
                        .foregroundColor(.white)
                        .padding(.horizontal, 9)
                        .padding(.vertical, 5)
                        .background(Color.white.opacity(0.09), in: Capsule())
                }
                .buttonStyle(.plain)
                .help("Create New Folder")

                Button {
                    isMultiSelectMode.toggle()
                    if !isMultiSelectMode {
                        selectedClipIds.removeAll()
                    }
                } label: {
                    Text(isMultiSelectMode ? "Done" : "Select")
                        .font(.system(size: 11, weight: .semibold))
                        .foregroundColor(isMultiSelectMode ? .black : ThemeColors.accentCyan)
                        .padding(.horizontal, 9)
                        .padding(.vertical, 5)
                        .background(isMultiSelectMode ? ThemeColors.accentCyan : ThemeColors.accentCyan.opacity(0.14), in: Capsule())
                }
                .buttonStyle(.plain)
            }

            if let folderId = currentFolderId {
                let crumbs = prismStore.folderBreadcrumb(for: folderId)
                ScrollView(.horizontal, showsIndicators: false) {
                    HStack(spacing: 4) {
                        Button {
                            vaultScope = .all
                        } label: {
                            Image(systemName: "house.fill")
                                .font(.system(size: 10.5))
                                .foregroundColor(ThemeColors.accentCyan)
                        }
                        .buttonStyle(.plain)

                        ForEach(crumbs) { crumb in
                            Image(systemName: "chevron.right")
                                .font(.system(size: 9, weight: .bold))
                                .foregroundColor(ThemeColors.fgMutedDark)

                            Button {
                                vaultScope = .folder(crumb.id)
                            } label: {
                                HStack(spacing: 4) {
                                    Image(systemName: "folder.fill")
                                        .font(.system(size: 10))
                                        .foregroundColor(Color(hex: crumb.colorHex))
                                    Text(crumb.name)
                                        .font(.system(size: 11, weight: crumb.id == folderId ? .bold : .medium))
                                        .foregroundColor(crumb.id == folderId ? .white : .white.opacity(0.75))
                                }
                            }
                            .buttonStyle(.plain)
                        }
                    }
                }
            }
        }
    }

    private var bulkSelectionBar: some View {
        HStack(spacing: 8) {
            Button {
                let visibleIds = Set(filteredClips.map(\.id))
                if !visibleIds.isEmpty && visibleIds.isSubset(of: selectedClipIds) {
                    selectedClipIds.subtract(visibleIds)
                } else {
                    selectedClipIds.formUnion(visibleIds)
                }
            } label: {
                let visibleIds = Set(filteredClips.map(\.id))
                let allSelected = !visibleIds.isEmpty && visibleIds.isSubset(of: selectedClipIds)
                Text(allSelected ? "Clear All" : "Select All")
                    .font(.system(size: 11, weight: .semibold))
                    .foregroundColor(.white)
            }
            .buttonStyle(.plain)

            Text("\(selectedClipIds.count) selected")
                .font(.system(size: 11))
                .foregroundColor(ThemeColors.fgMutedDark)

            Spacer()

            Menu {
                Button {
                    let ids = Array(selectedClipIds)
                    prismStore.moveClips(ids, toFolder: nil)
                    engine.showToast("Moved \(ids.count) clip(s) to Unfiled")
                    selectedClipIds.removeAll()
                    isMultiSelectMode = false
                } label: {
                    Label("Unfiled (Root)", systemImage: "tray")
                }

                if !prismStore.folders.isEmpty {
                    Divider()
                    ForEach(prismStore.flattenedFolderHierarchy()) { node in
                        Button {
                            let ids = Array(selectedClipIds)
                            prismStore.moveClips(ids, toFolder: node.folder.id)
                            engine.showToast("Moved \(ids.count) clip(s) to \(node.folder.name)")
                            selectedClipIds.removeAll()
                            isMultiSelectMode = false
                        } label: {
                            let indent = String(repeating: "  ", count: node.depth)
                            Text("\(indent)\(node.folder.name)")
                        }
                    }
                }
            } label: {
                Label("Move (\(selectedClipIds.count))", systemImage: "folder.badge.gearshape")
                    .font(.system(size: 11, weight: .semibold))
                    .lineLimit(1)
                    .fixedSize(horizontal: true, vertical: false)
                    .foregroundColor(.black)
                    .padding(.horizontal, 10)
                    .padding(.vertical, 5)
                    .background(selectedClipIds.isEmpty ? Color.white.opacity(0.25) : ThemeColors.accentCyan, in: Capsule())
            }
            .menuStyle(.borderlessButton)
            .disabled(selectedClipIds.isEmpty)

            Button {
                showConfirmBulkDelete = true
            } label: {
                Label("Delete (\(selectedClipIds.count))", systemImage: "trash")
                    .font(.system(size: 11, weight: .semibold))
                    .lineLimit(1)
                    .fixedSize(horizontal: true, vertical: false)
                    .foregroundColor(selectedClipIds.isEmpty ? .white.opacity(0.45) : Color(hex: "#FF6B6B"))
                    .padding(.horizontal, 10)
                    .padding(.vertical, 5)
                    .background(
                        selectedClipIds.isEmpty ? Color.white.opacity(0.12) : Color(hex: "#EF4444").opacity(0.22),
                        in: Capsule()
                    )
            }
            .buttonStyle(.plain)
            .disabled(selectedClipIds.isEmpty)
        }
        .padding(.horizontal, 10)
        .padding(.vertical, 6)
        .background(Color.white.opacity(0.06), in: RoundedRectangle(cornerRadius: 10))
    }

    private func folderRowCard(_ folder: PrismFolder) -> some View {
        let count = prismStore.clipCount(inFolder: folder.id, includeSubfolders: true)
        let childCount = prismStore.childFolders(of: folder.id).count
        let tint = Color(hex: folder.colorHex)
        return HStack(spacing: 10) {
            Button {
                vaultScope = .folder(folder.id)
            } label: {
                HStack(spacing: 9) {
                    Image(systemName: "folder.fill")
                        .font(.system(size: 15, weight: .semibold))
                        .foregroundColor(tint)
                        .frame(width: 24)
                    VStack(alignment: .leading, spacing: 1) {
                        Text(folder.name)
                            .font(.system(size: 12.5, weight: .semibold))
                            .foregroundColor(.white)
                            .lineLimit(1)
                        Text(childCount > 0 ? "\(count) clips · \(childCount) subfolders" : "\(count) clips")
                            .font(.system(size: 10.5))
                            .foregroundColor(ThemeColors.fgMutedDark)
                    }
                    Spacer()
                }
                .contentShape(Rectangle())
            }
            .buttonStyle(.plain)

            Menu {
                Button {
                    presentCreateFolderSheet(parentId: folder.id)
                } label: {
                    Label("New Subfolder", systemImage: "folder.badge.plus")
                }

                Button {
                    editingFolderTarget = folder
                    folderParentId = folder.parentId
                    folderDraftName = folder.name
                    folderDraftColorHex = folder.colorHex
                    showFolderEditorSheet = true
                } label: {
                    Label("Rename / Color", systemImage: "pencil")
                }

                Menu("Move Folder To...") {
                    Button("Top Level") {
                        prismStore.updateFolder(folder.id, parentId: .some(nil))
                    }
                    ForEach(prismStore.flattenedFolderHierarchy(excluding: folder.id)) { node in
                        Button {
                            prismStore.updateFolder(folder.id, parentId: .some(node.folder.id))
                        } label: {
                            Text("\(String(repeating: "  ", count: node.depth))\(node.folder.name)")
                        }
                    }
                }

                Divider()
                Button(role: .destructive) {
                    folderPendingDelete = folder
                } label: {
                    Label("Delete Folder…", systemImage: "trash")
                }
            } label: {
                Image(systemName: "ellipsis.circle")
                    .font(.system(size: 13))
                    .foregroundColor(.white.opacity(0.60))
            }
            .menuStyle(.borderlessButton)
            .frame(width: 22)

            Button {
                vaultScope = .folder(folder.id)
            } label: {
                Image(systemName: "chevron.right")
                    .font(.system(size: 10.5, weight: .bold))
                    .foregroundColor(ThemeColors.fgMutedDark)
            }
            .buttonStyle(.plain)
        }
        .padding(.horizontal, 10)
        .padding(.vertical, 8)
        .background(Color.white.opacity(0.05), in: RoundedRectangle(cornerRadius: 11))
        .overlay(RoundedRectangle(cornerRadius: 11).strokeBorder(tint.opacity(0.28), lineWidth: 1))
    }

    private func toggleClipSelection(_ id: UUID) {
        if selectedClipIds.contains(id) {
            selectedClipIds.remove(id)
        } else {
            selectedClipIds.insert(id)
        }
    }

    private func presentCreateFolderSheet(parentId: UUID?) {
        editingFolderTarget = nil
        folderParentId = parentId
        folderDraftName = PrismFolder.defaultName
        folderDraftColorHex = PrismFolder.defaultColorHex
        showFolderEditorSheet = true
    }

    private var folderEditorSheet: some View {
        VStack(alignment: .leading, spacing: 14) {
            Text(editingFolderTarget == nil ? "New Vault Folder" : "Edit Vault Folder")
                .font(.system(size: 16, weight: .bold, design: .rounded))
                .foregroundColor(.white)

            VStack(alignment: .leading, spacing: 6) {
                Text("Folder Name")
                    .font(.system(size: 11.5, weight: .semibold))
                    .foregroundColor(ThemeColors.fgMutedDark)
                TextField(PrismFolder.defaultName, text: $folderDraftName)
                    .textFieldStyle(.roundedBorder)
            }

            VStack(alignment: .leading, spacing: 6) {
                Text("Color")
                    .font(.system(size: 11.5, weight: .semibold))
                    .foregroundColor(ThemeColors.fgMutedDark)
                HStack(spacing: 8) {
                    ForEach(PrismFolder.paletteHexes, id: \.self) { hex in
                        Button {
                            folderDraftColorHex = hex
                        } label: {
                            Circle()
                                .fill(Color(hex: hex))
                                .frame(width: 22, height: 22)
                                .overlay(
                                    Circle()
                                        .strokeBorder(.white, lineWidth: folderDraftColorHex == hex ? 2.5 : 0)
                                )
                        }
                        .buttonStyle(.plain)
                    }
                }
            }

            HStack {
                Button("Cancel") {
                    showFolderEditorSheet = false
                }
                Spacer()
                Button(editingFolderTarget == nil ? "Create" : "Save") {
                    if let target = editingFolderTarget {
                        prismStore.updateFolder(target.id, name: folderDraftName, colorHex: folderDraftColorHex)
                    } else {
                        let created = prismStore.createFolder(name: folderDraftName, parentId: folderParentId, colorHex: folderDraftColorHex)
                        vaultScope = .folder(created.id)
                    }
                    showFolderEditorSheet = false
                }
                .buttonStyle(.borderedProminent)
            }
        }
        .padding(20)
        .frame(width: 340)
        .background(Color(hex: "#121829"))
    }

    private func clipAnnotationSheet(for clip: PrismClip) -> some View {
        VStack(alignment: .leading, spacing: 14) {
            Text("Annotate Clip")
                .font(.system(size: 16, weight: .bold, design: .rounded))
                .foregroundColor(.white)

            Text(clip.title)
                .font(.system(size: 12.5, weight: .medium))
                .foregroundColor(ThemeColors.fgMutedDark)
                .lineLimit(1)

            VStack(alignment: .leading, spacing: 6) {
                Text("Personal Note")
                    .font(.system(size: 11.5, weight: .semibold))
                    .foregroundColor(ThemeColors.fgMutedDark)
                TextField("Why this matters...", text: $editNoteText)
                    .textFieldStyle(.roundedBorder)
            }

            VStack(alignment: .leading, spacing: 6) {
                Text("Tags (comma separated)")
                    .font(.system(size: 11.5, weight: .semibold))
                    .foregroundColor(ThemeColors.fgMutedDark)
                TextField("tech, architecture, buy", text: $editTagsText)
                    .textFieldStyle(.roundedBorder)
            }

            HStack {
                Button("Cancel") {
                    editingClip = nil
                }
                Spacer()
                Button("Save") {
                    let parsedTags = editTagsText
                        .components(separatedBy: CharacterSet(charactersIn: ", "))
                        .map { $0.trimmingCharacters(in: .whitespacesAndNewlines) }
                        .filter { !$0.isEmpty }
                    prismStore.updateClipTagsAndNote(clip.id, userNote: editNoteText, tags: parsedTags)
                    editingClip = nil
                }
                .buttonStyle(.borderedProminent)
            }
        }
        .padding(20)
        .frame(width: 380)
        .background(Color(hex: "#121829"))
    }
}

// MARK: - Vault Trash Sheet (`is_deleted = true`, Restore + Selective/Full Hard Purge, 30-day Auto-Purge)

public struct PrismVaultTrashSheet: View {
    @Environment(\.dismiss) private var dismiss
    @ObservedObject public var engine: PrismWebEngineModel
    @ObservedObject private var prismStore = PrismStore.shared
    @ObservedObject private var settingsService = SettingsService.shared

    @State private var trashFilterTab: String = "all"
    @State private var trashMultiSelect: Bool = false
    @State private var selectedTrashKeys: Set<String> = []
    @State private var confirmEmptyTrash: Bool = false

    public init(engine: PrismWebEngineModel) {
        self.engine = engine
    }

    public var body: some View {
        let clips = prismStore.trashedClips
        let folders = prismStore.trashedFolders
        let pins = prismStore.trashedPinnedSites
        let showClips = (trashFilterTab == "all" || trashFilterTab == "clips")
        let showFolders = (trashFilterTab == "all" || trashFilterTab == "folders")
        let showPins = (trashFilterTab == "all" || trashFilterTab == "pins")

        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        let p = LCARSPalette.forSkin(skin)

        VStack(spacing: 0) {
            HStack(spacing: 10) {
                Label(isLcars ? "VAULT // TRASH" : "Vault Trash", systemImage: "trash")
                    .font(isLcars ? .lcars(size: 15, weight: .bold) : .system(size: 15, weight: .bold, design: .rounded))
                    .foregroundColor(isLcars ? p.primary : .white)

                if prismStore.isLoadingTrash {
                    ProgressView().controlSize(.small)
                }

                Spacer()

                if prismStore.totalTrashedCount > 0 {
                    Button {
                        trashMultiSelect.toggle()
                        if !trashMultiSelect { selectedTrashKeys.removeAll() }
                    } label: {
                        Text(trashMultiSelect ? "Done" : "Select")
                            .font(.system(size: 11.5, weight: .semibold))
                            .foregroundColor(trashMultiSelect ? .black : ThemeColors.accentCyan)
                            .padding(.horizontal, 9)
                            .padding(.vertical, 4)
                            .background(trashMultiSelect ? ThemeColors.accentCyan : ThemeColors.accentCyan.opacity(0.14), in: Capsule())
                    }
                    .buttonStyle(.plain)

                    Button("Empty Trash", role: .destructive) {
                        confirmEmptyTrash = true
                    }
                    .font(.system(size: 11.5, weight: .semibold))
                    .foregroundColor(.red.opacity(0.92))
                    .buttonStyle(.plain)
                }

                Button("Close") { dismiss() }
                    .buttonStyle(.borderedProminent)
                    .controlSize(.small)
            }
            .padding(14)

            HStack(spacing: 6) {
                trashFilterChip(id: "all", label: "All (\(prismStore.totalTrashedCount))")
                trashFilterChip(id: "clips", label: "Clips (\(clips.count))")
                trashFilterChip(id: "folders", label: "Folders (\(folders.count))")
                trashFilterChip(id: "pins", label: "Pins (\(pins.count))")
                Spacer()
            }
            .padding(.horizontal, 14)
            .padding(.bottom, 6)

            Text("Deleted items stay recoverable for 30 days, then are permanently purged automatically.")
                .font(.system(size: 10.5))
                .foregroundColor(ThemeColors.fgMutedDark)
                .frame(maxWidth: .infinity, alignment: .leading)
                .padding(.horizontal, 14)
                .padding(.bottom, 8)

            if trashMultiSelect && !selectedTrashKeys.isEmpty {
                HStack(spacing: 10) {
                    Text("\(selectedTrashKeys.count) selected")
                        .font(.system(size: 11.5, weight: .semibold))
                        .foregroundColor(.white)
                    Spacer()
                    Button("Restore Selected") {
                        restoreSelectedTrashItems()
                    }
                    .font(.system(size: 11.5, weight: .semibold))
                    .foregroundColor(.black)
                    .padding(.horizontal, 10)
                    .padding(.vertical, 4)
                    .background(ThemeColors.accentCyan, in: Capsule())
                    .buttonStyle(.plain)

                    Button("Delete Forever") {
                        Task { await purgeSelectedTrashItems() }
                    }
                    .font(.system(size: 11.5, weight: .semibold))
                    .foregroundColor(.white)
                    .padding(.horizontal, 10)
                    .padding(.vertical, 4)
                    .background(Color.red.opacity(0.80), in: Capsule())
                    .buttonStyle(.plain)
                }
                .padding(.horizontal, 14)
                .padding(.vertical, 6)
                .background(Color.white.opacity(0.06))
            }

            Divider().background(Color.white.opacity(0.10))

            ScrollView(.vertical, showsIndicators: false) {
                LazyVStack(spacing: 8) {
                    if prismStore.totalTrashedCount == 0 {
                        VStack(spacing: 8) {
                            Image(systemName: "checkmark.circle")
                                .font(.system(size: 28))
                                .foregroundColor(ThemeColors.accentCyan)
                            Text("Trash is Empty")
                                .font(.system(size: 13.5, weight: .semibold))
                                .foregroundColor(.white)
                            Text("Deleted clips, folders, and pinned sites appear here for recovery or permanent cleanup.")
                                .font(.system(size: 11.5))
                                .foregroundColor(ThemeColors.fgMutedDark)
                                .multilineTextAlignment(.center)
                        }
                        .padding(30)
                    } else {
                        if showClips {
                            ForEach(clips) { clip in
                                trashItemRow(
                                    key: "c:\(clip.id.uuidString)",
                                    icon: clip.clipType.iconName,
                                    tint: Color(hex: clip.clipType.accentHex),
                                    title: clip.title,
                                    subtitle: "\(clip.clipType.singularLabel) · \(clip.domain)",
                                    deletedAt: clip.updatedAt,
                                    onRestore: {
                                        prismStore.restoreClip(clip.id)
                                        engine.showToast("Clip Restored")
                                    },
                                    onDeleteForever: {
                                        Task {
                                            await prismStore.permanentlyDeleteTrashItems(clipIds: [clip.id])
                                            engine.showToast("Deleted Permanently")
                                        }
                                    }
                                )
                            }
                        }
                        if showFolders {
                            ForEach(folders) { folder in
                                trashItemRow(
                                    key: "f:\(folder.id.uuidString)",
                                    icon: "folder.fill",
                                    tint: Color(hex: folder.colorHex),
                                    title: folder.name,
                                    subtitle: "Folder",
                                    deletedAt: folder.updatedAt,
                                    onRestore: {
                                        prismStore.restoreFolder(folder.id)
                                        engine.showToast("Folder Restored")
                                    },
                                    onDeleteForever: {
                                        Task {
                                            await prismStore.permanentlyDeleteTrashItems(folderIds: [folder.id])
                                            engine.showToast("Deleted Permanently")
                                        }
                                    }
                                )
                            }
                        }
                        if showPins {
                            ForEach(pins) { pin in
                                trashItemRow(
                                    key: "p:\(pin.id.uuidString)",
                                    icon: "pin.fill",
                                    tint: Color(hex: "#FFD166"),
                                    title: pin.title,
                                    subtitle: "Pinned Site · \(pin.domain)",
                                    deletedAt: pin.updatedAt,
                                    onRestore: {
                                        prismStore.restorePinnedSite(pin.id)
                                        engine.showToast("Pinned Site Restored")
                                    },
                                    onDeleteForever: {
                                        Task {
                                            await prismStore.permanentlyDeleteTrashItems(pinIds: [pin.id])
                                            engine.showToast("Deleted Permanently")
                                        }
                                    }
                                )
                            }
                        }
                    }
                }
                .padding(14)
            }
        }
        .frame(width: 500, height: 540)
        .background(ThemeColors.panelSurface)
        .task {
            await prismStore.loadRemoteTrash()
        }
        .alert("Empty Trash Permanently?", isPresented: $confirmEmptyTrash) {
            Button("Empty Trash (\(prismStore.totalTrashedCount))", role: .destructive) {
                Task {
                    await prismStore.emptyTrash()
                    engine.showToast("Trash Emptied Permanently")
                }
            }
            Button("Cancel", role: .cancel) {}
        } message: {
            Text("This permanently deletes \(clips.count) clip(s), \(folders.count) folder(s), and \(pins.count) pinned site(s) from Supabase, Storage, and local cache. Active Vault items are unaffected.")
        }
    }

    private func trashFilterChip(id: String, label: String) -> some View {
        let active = (trashFilterTab == id)
        return Button {
            trashFilterTab = id
        } label: {
            Text(label)
                .font(.system(size: 11, weight: .semibold))
                .foregroundColor(active ? .black : .white.opacity(0.82))
                .padding(.horizontal, 9)
                .padding(.vertical, 4)
                .background(active ? ThemeColors.accentCyan : Color.white.opacity(0.08), in: Capsule())
        }
        .buttonStyle(.plain)
    }

    private func trashItemRow(
        key: String,
        icon: String,
        tint: Color,
        title: String,
        subtitle: String,
        deletedAt: Date,
        onRestore: @escaping () -> Void,
        onDeleteForever: @escaping () -> Void
    ) -> some View {
        let daysLeft = PrismTrashRetention.daysRemaining(deletedAt: deletedAt)
        let isSelected = selectedTrashKeys.contains(key)
        return HStack(spacing: 10) {
            if trashMultiSelect {
                Button {
                    if isSelected { selectedTrashKeys.remove(key) } else { selectedTrashKeys.insert(key) }
                } label: {
                    Image(systemName: isSelected ? "checkmark.circle.fill" : "circle")
                        .font(.system(size: 15))
                        .foregroundColor(isSelected ? ThemeColors.accentCyan : .white.opacity(0.45))
                }
                .buttonStyle(.plain)
            }

            Image(systemName: icon)
                .font(.system(size: 14, weight: .semibold))
                .foregroundColor(tint)
                .frame(width: 24)

            VStack(alignment: .leading, spacing: 2) {
                Text(title)
                    .font(.system(size: 12.5, weight: .semibold))
                    .foregroundColor(.white)
                    .lineLimit(1)
                Text("\(subtitle) · \(daysLeft)d left")
                    .font(.system(size: 10.5))
                    .foregroundColor(ThemeColors.fgMutedDark)
                    .lineLimit(1)
            }

            Spacer()

            Button("Restore", action: onRestore)
                .font(.system(size: 11, weight: .semibold))
                .foregroundColor(.black)
                .padding(.horizontal, 9)
                .padding(.vertical, 4)
                .background(ThemeColors.accentCyan, in: Capsule())
                .buttonStyle(.plain)

            Button(action: onDeleteForever) {
                Image(systemName: "trash.slash.fill")
                    .font(.system(size: 12))
                    .foregroundColor(.red.opacity(0.85))
                    .padding(5)
            }
            .buttonStyle(.plain)
            .help("Delete Forever")
        }
        .padding(.horizontal, 10)
        .padding(.vertical, 8)
        .background(Color.white.opacity(0.05), in: RoundedRectangle(cornerRadius: 10))
    }

    private func restoreSelectedTrashItems() {
        for key in selectedTrashKeys {
            let parts = key.split(separator: ":", maxSplits: 1).map(String.init)
            guard parts.count == 2, let uuid = UUID(uuidString: parts[1]) else { continue }
            switch parts[0] {
            case "c": prismStore.restoreClip(uuid)
            case "f": prismStore.restoreFolder(uuid)
            case "p": prismStore.restorePinnedSite(uuid)
            default: break
            }
        }
        selectedTrashKeys.removeAll()
        trashMultiSelect = false
        engine.showToast("Selected Items Restored")
    }

    private func purgeSelectedTrashItems() async {
        var clipIds: [UUID] = []
        var folderIds: [UUID] = []
        var pinIds: [UUID] = []
        for key in selectedTrashKeys {
            let parts = key.split(separator: ":", maxSplits: 1).map(String.init)
            guard parts.count == 2, let uuid = UUID(uuidString: parts[1]) else { continue }
            switch parts[0] {
            case "c": clipIds.append(uuid)
            case "f": folderIds.append(uuid)
            case "p": pinIds.append(uuid)
            default: break
            }
        }
        selectedTrashKeys.removeAll()
        trashMultiSelect = false
        await prismStore.permanentlyDeleteTrashItems(clipIds: clipIds, folderIds: folderIds, pinIds: pinIds)
        engine.showToast("Deleted Permanently")
    }
}

/// On-demand cached image preview for `PrismClip` (`image` type).
private struct PrismClipImageView: View {
    let clip: PrismClip
    var onInspect: ((Data?, String?) -> Void)? = nil
    @State private var loadedImage: NSImage? = nil
    @State private var loadedData: Data? = nil
    @State private var isDownloading: Bool = false

    var body: some View {
        ZStack(alignment: .topTrailing) {
            if let img = loadedImage {
                Image(nsImage: img)
                    .resizable()
                    .scaledToFit()
                    .frame(maxHeight: 170)
                    .clipShape(RoundedRectangle(cornerRadius: 10))
                    .onTapGesture {
                        onInspect?(loadedData, clip.previewImageUrl ?? clip.sourceUrl)
                    }

                if onInspect != nil {
                    Button {
                        onInspect?(loadedData, clip.previewImageUrl ?? clip.sourceUrl)
                    } label: {
                        Image(systemName: "arrow.up.left.and.arrow.down.right")
                            .font(.system(size: 10, weight: .bold))
                            .foregroundColor(.white)
                            .padding(6)
                            .background(Color.black.opacity(0.65), in: Circle())
                    }
                    .buttonStyle(.plain)
                    .padding(6)
                    .help("Zoom / Rotate / Crop Image")
                }
            } else if isDownloading {
                HStack(spacing: 8) {
                    ProgressView().controlSize(.small)
                    Text("Loading cached image...")
                        .font(.system(size: 11))
                        .foregroundColor(ThemeColors.fgMutedDark)
                }
                .frame(height: 84)
                .frame(maxWidth: .infinity)
                .background(Color.white.opacity(0.04), in: RoundedRectangle(cornerRadius: 10))
            } else {
                Button {
                    downloadOnDemand()
                } label: {
                    HStack(spacing: 6) {
                        Image(systemName: "arrow.down.circle.fill")
                            .foregroundColor(ThemeColors.accentCyan)
                        Text("Load Clipped Image")
                            .font(.system(size: 11.5, weight: .semibold))
                            .foregroundColor(.white)
                    }
                    .frame(height: 68)
                    .frame(maxWidth: .infinity)
                    .background(Color.white.opacity(0.05), in: RoundedRectangle(cornerRadius: 10))
                }
                .buttonStyle(.plain)
            }
        }
        .onAppear {
            if let localURL = PrismAttachmentManager.shared.existingLocalFileURL(for: clip),
               let data = try? Data(contentsOf: localURL),
               let nsImg = NSImage(data: data) {
                loadedData = data
                loadedImage = nsImg
            } else {
                downloadOnDemand()
            }
        }
    }

    private func downloadOnDemand() {
        guard !isDownloading else { return }
        isDownloading = true
        Task {
            if let url = try? await PrismAttachmentManager.shared.downloadClipImage(for: clip),
               let data = try? Data(contentsOf: url),
               let nsImg = NSImage(data: data) {
                await MainActor.run {
                    self.loadedData = data
                    self.loadedImage = nsImg
                    self.isDownloading = false
                }
            } else {
                await MainActor.run {
                    self.isDownloading = false
                }
            }
        }
    }
}

public struct PrismEphemeralImageInput: Identifiable, Sendable {
    public let id = UUID()
    public let title: String
    public let initialData: Data?
    public let remoteUrl: String?

    public init(title: String, initialData: Data? = nil, remoteUrl: String? = nil) {
        self.title = title
        self.initialData = initialData
        self.remoteUrl = remoteUrl
    }
}

/// Non-persistent Image Zoom, Rotate (±90°) & Crop studio for macOS.
/// Edits remain strictly ephemeral unless the user explicitly chooses "Save Copy Locally..." — zero Vault duplicates!
public struct PrismEphemeralImageInspectorSheet: View {
    public let input: PrismEphemeralImageInput
    public let isStandaloneWindow: Bool
    public let onClose: (() -> Void)?
    @Environment(\.dismiss) private var dismiss

    @State private var baseCGImage: CGImage? = nil
    @State private var workingCGImage: CGImage? = nil
    @State private var isLoadingImage: Bool = true
    @State private var zoomScale: CGFloat = 1.0
    @State private var gestureBaseZoom: CGFloat = 1.0
    @State private var panOffset: CGSize = .zero
    @State private var dragStartPan: CGSize? = nil
    @State private var viewportSize: CGSize = .zero
    @State private var lastHoverLocation: CGPoint? = nil
    @State private var isCroppingMode: Bool = false
    @State private var cropStartNorm: CGPoint? = nil
    @State private var cropEndNorm: CGPoint? = nil
    @State private var statusMessage: String? = nil
    @State private var eventMonitor: Any? = nil

    public init(
        input: PrismEphemeralImageInput,
        isStandaloneWindow: Bool = false,
        onClose: (() -> Void)? = nil
    ) {
        self.input = input
        self.isStandaloneWindow = isStandaloneWindow
        self.onClose = onClose
    }

    private func closeEditor() {
        if let onClose {
            onClose()
        } else {
            dismiss()
        }
    }

    public var body: some View {
        VStack(spacing: 0) {
            if isStandaloneWindow {
                HStack(spacing: 8) {
                    Image(systemName: "photo.artframe")
                        .font(.system(size: 11.5, weight: .semibold))
                        .foregroundColor(ThemeColors.accentCyan)
                    Text(input.title)
                        .font(.system(size: 12, weight: .semibold))
                        .foregroundColor(.white.opacity(0.92))
                        .lineLimit(1)
                    if let cg = workingCGImage {
                        Text("• \(cg.width) × \(cg.height) px")
                            .font(.system(size: 11, design: .monospaced))
                            .foregroundColor(.white.opacity(0.55))
                    }
                    Spacer()
                }
                .padding(.leading, 78)
                .padding(.trailing, 14)
                .frame(height: 28)
                .background(ThemeColors.panelElevated.opacity(0.94))
            }

            HStack(spacing: 8) {
                if !isStandaloneWindow {
                    Label(input.title, systemImage: "photo.artframe")
                        .font(.system(size: 13.5, weight: .bold, design: .rounded))
                        .foregroundColor(.white)
                        .lineLimit(1)
                        .frame(maxWidth: 200, alignment: .leading)
                }

                ScrollView(.horizontal, showsIndicators: false) {
                    HStack(spacing: 6) {
                        HStack(spacing: 4) {
                            Button {
                                applyAnchoredZoom(to: zoomScale - 0.25, anchor: nil)
                            } label: {
                                Image(systemName: "minus.magnifyingglass")
                            }
                            .buttonStyle(.bordered)
                            .help("Zoom Out (-)")

                            Button("\(Int(round(zoomScale * 100)))%") {
                                resetZoomAndPan(animate: true)
                            }
                            .buttonStyle(.bordered)
                            .help("Reset Zoom (0)")

                            Button {
                                applyAnchoredZoom(to: zoomScale + 0.25, anchor: nil)
                            } label: {
                                Image(systemName: "plus.magnifyingglass")
                            }
                            .buttonStyle(.bordered)
                            .help("Zoom In (+)")
                        }

                        Divider().frame(height: 18)

                        HStack(spacing: 4) {
                            Button { rotateWorkingImage(clockwise: false) } label: {
                                Image(systemName: "rotate.left")
                            }
                            .buttonStyle(.bordered)
                            .disabled(workingCGImage == nil)
                            .help("Rotate Left 90° (L)")

                            Button { rotateWorkingImage(clockwise: true) } label: {
                                Image(systemName: "rotate.right")
                            }
                            .buttonStyle(.bordered)
                            .disabled(workingCGImage == nil)
                            .help("Rotate Right 90° (R)")

                            Button { flipWorkingImage(horizontal: true) } label: {
                                Image(systemName: "arrow.left.and.right.righttriangle.left.righttriangle.right")
                            }
                            .buttonStyle(.bordered)
                            .disabled(workingCGImage == nil)
                            .help("Flip Horizontal (H)")

                            Button { flipWorkingImage(horizontal: false) } label: {
                                Image(systemName: "arrow.up.and.down.righttriangle.up.righttriangle.down")
                            }
                            .buttonStyle(.bordered)
                            .disabled(workingCGImage == nil)
                            .help("Flip Vertical (V)")

                            Button {
                                isCroppingMode.toggle()
                                if isCroppingMode {
                                    resetZoomAndPan(animate: false)
                                }
                                cropStartNorm = nil
                                cropEndNorm = nil
                            } label: {
                                Label(isCroppingMode ? "Cancel Crop" : "Crop", systemImage: "crop")
                            }
                            .buttonStyle(.bordered)
                            .tint(isCroppingMode ? ThemeColors.accentCyan : nil)
                            .disabled(workingCGImage == nil)

                            if let rect = currentNormalizedCropRect, rect.width > 0.03, rect.height > 0.03 {
                                Button("Apply Crop") {
                                    applyNormalizedCrop(rect)
                                }
                                .buttonStyle(.borderedProminent)
                                .tint(Color(hex: "#10B981"))
                            }

                            Button("Reset") {
                                workingCGImage = baseCGImage
                                resetZoomAndPan(animate: false)
                                isCroppingMode = false
                                cropStartNorm = nil
                                cropEndNorm = nil
                                statusMessage = "Restored original view"
                            }
                            .buttonStyle(.bordered)
                            .disabled(baseCGImage == nil)
                        }
                    }
                }

                Button {
                    saveModifiedCopyLocally()
                } label: {
                    Label("Save Copy", systemImage: "square.and.arrow.down")
                }
                .buttonStyle(.borderedProminent)
                .tint(ThemeColors.accentCyan)
                .fixedSize(horizontal: true, vertical: false)
                .disabled(workingCGImage == nil)

                Button("Done") { closeEditor() }
                    .fixedSize(horizontal: true, vertical: false)
            }
            .padding(.horizontal, 12)
            .padding(.vertical, 8)
            .background(ThemeColors.panelElevated)

            Divider().background(Color.white.opacity(0.10))

            ZStack {
                ThemeColors.panelCanvas
                if let cg = workingCGImage {
                    let nsImg = NSImage(cgImage: cg, size: NSSize(width: cg.width, height: cg.height))
                    GeometryReader { outerGeo in
                        let fit = editorFitSize(cg: cg, viewport: outerGeo.size)
                        let scaledW = fit.width * zoomScale
                        let scaledH = fit.height * zoomScale

                        ZStack(alignment: .center) {
                            ZStack {
                                Image(nsImage: nsImg)
                                    .resizable()
                                    .scaledToFit()
                                    .frame(width: scaledW, height: scaledH)

                                if let rect = currentNormalizedCropRect {
                                    Rectangle()
                                        .fill(ThemeColors.accentCyan.opacity(0.18))
                                        .overlay(Rectangle().stroke(ThemeColors.accentCyan, lineWidth: 2))
                                        .frame(width: rect.width * scaledW, height: rect.height * scaledH)
                                        .position(
                                            x: (rect.minX + rect.width / 2) * scaledW,
                                            y: (rect.minY + rect.height / 2) * scaledH
                                        )
                                }
                            }
                            .frame(width: scaledW, height: scaledH)
                            .contentShape(Rectangle())
                            .gesture(
                                DragGesture(minimumDistance: 2)
                                    .onChanged { val in
                                        guard isCroppingMode, scaledW > 0, scaledH > 0 else { return }
                                        if cropStartNorm == nil {
                                            cropStartNorm = CGPoint(
                                                x: max(0, min(1, val.startLocation.x / scaledW)),
                                                y: max(0, min(1, val.startLocation.y / scaledH))
                                            )
                                        }
                                        cropEndNorm = CGPoint(
                                            x: max(0, min(1, val.location.x / scaledW)),
                                            y: max(0, min(1, val.location.y / scaledH))
                                        )
                                    },
                                including: isCroppingMode ? .all : .none
                            )
                            .offset(x: panOffset.width, y: panOffset.height)
                        }
                        .frame(width: outerGeo.size.width, height: outerGeo.size.height, alignment: .center)
                        .contentShape(Rectangle())
                        .clipped()
                        .onAppear {
                            viewportSize = outerGeo.size
                            panOffset = clampPan(panOffset, scale: zoomScale, cg: cg, viewport: outerGeo.size)
                        }
                        .onChange(of: outerGeo.size) { _, newSize in
                            viewportSize = newSize
                            panOffset = clampPan(panOffset, scale: zoomScale, cg: cg, viewport: newSize)
                        }
                        .onContinuousHover(coordinateSpace: .local) { phase in
                            switch phase {
                            case .active(let pt):
                                lastHoverLocation = pt
                            case .ended:
                                lastHoverLocation = nil
                            }
                        }
                        .onTapGesture(count: 2, coordinateSpace: .local) { location in
                            guard !isCroppingMode else { return }
                            handleDoubleClickZoom(at: location)
                        }
                        .gesture(
                            DragGesture(minimumDistance: 3)
                                .onChanged { val in
                                    guard !isCroppingMode else { return }
                                    let base = dragStartPan ?? panOffset
                                    if dragStartPan == nil { dragStartPan = base }
                                    let candidate = CGSize(
                                        width: base.width + val.translation.width,
                                        height: base.height + val.translation.height
                                    )
                                    panOffset = clampPan(candidate, scale: zoomScale, cg: cg, viewport: outerGeo.size)
                                }
                                .onEnded { _ in
                                    dragStartPan = nil
                                },
                            including: isCroppingMode ? .none : .all
                        )
                        .simultaneousGesture(
                            MagnificationGesture()
                                .onChanged { val in
                                    guard !isCroppingMode else { return }
                                    let next = max(0.25, min(6.0, gestureBaseZoom * val))
                                    applyAnchoredZoom(to: next, anchor: lastHoverLocation, updateBase: false)
                                }
                                .onEnded { _ in
                                    gestureBaseZoom = zoomScale
                                }
                        )
                    }
                } else if isLoadingImage {
                    ProgressView("Loading full-resolution image...")
                        .tint(ThemeColors.accentCyan)
                } else {
                    Text("Unable to load image")
                        .foregroundColor(ThemeColors.fgMutedDark)
                }
            }
            .frame(maxWidth: .infinity, maxHeight: .infinity)

            HStack {
                Text(statusMessage ?? "Ephemeral edits only — mouse wheel / pinch zooms, Vault stays unchanged.")
                    .font(.system(size: 11))
                    .foregroundColor(ThemeColors.fgMutedDark)
                Spacer()
                if let cg = workingCGImage {
                    Text("\(cg.width) × \(cg.height) px")
                        .font(.system(size: 11, weight: .semibold, design: .monospaced))
                        .foregroundColor(.white.opacity(0.75))
                }
            }
            .padding(.horizontal, 14)
            .padding(.vertical, 7)
            .background(ThemeColors.panelElevated)
        }
        .frame(
            minWidth: 680,
            idealWidth: isStandaloneWindow ? nil : 940,
            maxWidth: isStandaloneWindow ? .infinity : nil,
            minHeight: 500,
            idealHeight: isStandaloneWindow ? nil : 700,
            maxHeight: isStandaloneWindow ? .infinity : nil
        )
        .onAppear { installEditorEventMonitor() }
        .onDisappear { removeEditorEventMonitor() }
        .task(id: input.id) { await loadInitialImage() }
    }

    private func installEditorEventMonitor() {
        guard eventMonitor == nil else { return }
        eventMonitor = NSEvent.addLocalMonitorForEvents(matching: [.keyDown, .scrollWheel]) { event in
            if event.type == .scrollWheel {
                guard event.window == nil || event.window == NSApp.keyWindow else { return event }
                let isMouseWheel = !event.hasPreciseScrollingDeltas
                let hasModifier = !event.modifierFlags.intersection([.command, .control, .option]).isEmpty
                if isMouseWheel || hasModifier {
                    let delta = event.scrollingDeltaY
                    guard abs(delta) > 0.01 else { return event }
                    let factor: CGFloat = delta > 0 ? 1.10 : 0.91
                    applyAnchoredZoom(to: zoomScale * factor, anchor: lastHoverLocation)
                    return nil
                }
                if event.hasPreciseScrollingDeltas, zoomScale > 1.01, lastHoverLocation != nil, let cg = workingCGImage {
                    let dx = event.scrollingDeltaX
                    let dy = event.scrollingDeltaY
                    guard abs(dx) > 0.01 || abs(dy) > 0.01 else { return event }
                    panOffset = clampPan(
                        CGSize(width: panOffset.width + dx, height: panOffset.height + dy),
                        scale: zoomScale,
                        cg: cg,
                        viewport: viewportSize
                    )
                    return nil
                }
                return event
            }

            if let responder = NSApp.keyWindow?.firstResponder, responder is NSTextView || responder is NSTextField {
                return event
            }
            if event.keyCode == 53 { // Escape
                closeEditor()
                return nil
            }
            guard let ch = event.charactersIgnoringModifiers?.lowercased() else { return event }
            switch ch {
            case "+", "=":
                applyAnchoredZoom(to: zoomScale + 0.25, anchor: nil); return nil
            case "-":
                applyAnchoredZoom(to: zoomScale - 0.25, anchor: nil); return nil
            case "0":
                resetZoomAndPan(animate: true); return nil
            case "r":
                rotateWorkingImage(clockwise: true); return nil
            case "l":
                rotateWorkingImage(clockwise: false); return nil
            case "h":
                flipWorkingImage(horizontal: true); return nil
            case "v":
                flipWorkingImage(horizontal: false); return nil
            default:
                return event
            }
        }
    }

    private func removeEditorEventMonitor() {
        if let m = eventMonitor {
            NSEvent.removeMonitor(m)
            eventMonitor = nil
        }
    }

    private var currentNormalizedCropRect: CGRect? {
        guard isCroppingMode, let s = cropStartNorm, let e = cropEndNorm else { return nil }
        return CGRect(
            x: min(s.x, e.x),
            y: min(s.y, e.y),
            width: abs(e.x - s.x),
            height: abs(e.y - s.y)
        )
    }

    private func loadInitialImage() async {
        isLoadingImage = true
        var imageData = input.initialData
        if imageData == nil, let urlStr = input.remoteUrl, let url = URL(string: urlStr) {
            var req = URLRequest(url: url, timeoutInterval: 18)
            req.setValue("Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15", forHTTPHeaderField: "User-Agent")
            imageData = try? await URLSession.shared.data(for: req).0
        }
        if let data = imageData,
           let nsImg = NSImage(data: data),
           let cg = nsImg.cgImage(forProposedRect: nil, context: nil, hints: nil) {
            baseCGImage = cg
            workingCGImage = cg
        }
        isLoadingImage = false
    }

    private func editorFitSize(cg: CGImage, viewport: CGSize) -> CGSize {
        let availW = max(120, viewport.width - 32)
        let availH = max(120, viewport.height - 32)
        let imgAspect = CGFloat(cg.width) / max(1, CGFloat(cg.height))
        let boxAspect = availW / availH
        let fitW = imgAspect > boxAspect ? availW : (availH * imgAspect)
        let fitH = imgAspect > boxAspect ? (availW / imgAspect) : availH
        return CGSize(width: fitW, height: fitH)
    }

    private func clampPan(_ pan: CGSize, scale: CGFloat, cg: CGImage, viewport: CGSize) -> CGSize {
        guard viewport.width > 0, viewport.height > 0 else { return .zero }
        let fit = editorFitSize(cg: cg, viewport: viewport)
        let maxX = max(0, (fit.width * scale - viewport.width) / 2)
        let maxY = max(0, (fit.height * scale - viewport.height) / 2)
        return CGSize(
            width: max(-maxX, min(maxX, pan.width)),
            height: max(-maxY, min(maxY, pan.height))
        )
    }

    private func resetZoomAndPan(animate: Bool) {
        dragStartPan = nil
        let apply = {
            zoomScale = 1.0
            gestureBaseZoom = 1.0
            panOffset = .zero
        }
        if animate {
            withAnimation(.easeInOut(duration: 0.18), apply)
        } else {
            apply()
        }
    }

    private func applyAnchoredZoom(to targetScale: CGFloat, anchor: CGPoint?, animate: Bool = false, updateBase: Bool = true) {
        let s1 = zoomScale
        let s2 = max(0.25, min(6.0, targetScale))
        guard let cg = workingCGImage, viewportSize.width > 0, viewportSize.height > 0 else {
            zoomScale = s2
            if updateBase { gestureBaseZoom = s2 }
            if s2 <= 1.0 { panOffset = .zero }
            return
        }
        let cx = viewportSize.width / 2
        let cy = viewportSize.height / 2
        let p = anchor ?? CGPoint(x: cx, y: cy)
        let ux = p.x - cx
        let uy = p.y - cy
        let ratio = s2 / max(0.01, s1)
        let rawPan = CGSize(
            width: ux - (ux - panOffset.width) * ratio,
            height: uy - (uy - panOffset.height) * ratio
        )
        let clamped = clampPan(rawPan, scale: s2, cg: cg, viewport: viewportSize)
        let apply = {
            zoomScale = s2
            if updateBase { gestureBaseZoom = s2 }
            panOffset = clamped
        }
        if animate {
            withAnimation(.easeInOut(duration: 0.18), apply)
        } else {
            apply()
        }
    }

    private func handleDoubleClickZoom(at location: CGPoint) {
        guard let cg = workingCGImage, viewportSize.width > 0, viewportSize.height > 0 else { return }
        if zoomScale > 1.15 {
            resetZoomAndPan(animate: true)
            return
        }
        let s1 = max(0.01, zoomScale)
        let s2: CGFloat = 2.5
        let ux = location.x - viewportSize.width / 2
        let uy = location.y - viewportSize.height / 2
        let imgX = (ux - panOffset.width) / s1
        let imgY = (uy - panOffset.height) / s1
        let rawPan = CGSize(width: -imgX * s2, height: -imgY * s2)
        let clamped = clampPan(rawPan, scale: s2, cg: cg, viewport: viewportSize)
        withAnimation(.easeInOut(duration: 0.18)) {
            zoomScale = s2
            gestureBaseZoom = s2
            panOffset = clamped
        }
    }

    private func rotateWorkingImage(clockwise: Bool) {
        guard let cg = workingCGImage, let rotated = PrismCGImageTransforms.rotate(cg, clockwise: clockwise) else { return }
        workingCGImage = rotated
        resetZoomAndPan(animate: false)
        cropStartNorm = nil
        cropEndNorm = nil
        statusMessage = clockwise ? "Rotated +90° (ephemeral)" : "Rotated -90° (ephemeral)"
    }

    private func flipWorkingImage(horizontal: Bool) {
        guard let cg = workingCGImage, let flipped = PrismCGImageTransforms.flip(cg, horizontal: horizontal) else { return }
        workingCGImage = flipped
        resetZoomAndPan(animate: false)
        cropStartNorm = nil
        cropEndNorm = nil
        statusMessage = horizontal ? "Flipped Horizontal (ephemeral)" : "Flipped Vertical (ephemeral)"
    }

    private func applyNormalizedCrop(_ rect: CGRect) {
        guard let cg = workingCGImage, let cropped = PrismCGImageTransforms.crop(cg, normalizedRect: rect) else { return }
        workingCGImage = cropped
        isCroppingMode = false
        cropStartNorm = nil
        cropEndNorm = nil
        resetZoomAndPan(animate: false)
        statusMessage = "Cropped to \(cropped.width) × \(cropped.height) (ephemeral)"
    }

    private func saveModifiedCopyLocally() {
        guard let cg = workingCGImage else { return }
        if let fileName = PrismCGImageTransforms.saveCopyWithPanel(cg: cg, suggestedName: input.title) {
            statusMessage = "Saved copy to \(fileName)"
        }
    }
}
