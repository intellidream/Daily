import SwiftUI
import DailyCore
import LocalAuthentication

public struct PoesisMainView: View {
    public var isFullStudioModeExternal: Bool = false
    public var onToggleFullStudioMode: (() -> Void)? = nil
    public var onNavigateBack: (() -> Void)? = nil

    @ObservedObject private var store = PoesisStore.shared
    @ObservedObject private var settingsService = SettingsService.shared
    @ObservedObject private var scriptStore = LoreenCustomScriptStore.shared

    @State private var selectedKindFilter: PoesisEntryKind? = nil
    @State private var showDraftsOnly: Bool = false
    @State private var showFavoritesOnly: Bool = false
    @State private var showTrashMode: Bool = false
    @State private var selectedCollectionId: UUID? = nil
    @State private var searchText: String = ""
    @State private var selectedEntryId: UUID? = nil
    @State private var editingEntry: PoesisEntry? = nil
    @State private var editingIsNewEntry: Bool = false
    @State private var autoStartMicOnEditor: Bool = false
    @State private var isPeeking: Bool = false
    @State private var isReorderMode: Bool = false
    @State private var draggedEntryId: UUID? = nil
    @State private var isZenMode: Bool = false
    @State private var showingNewCollectionAlert = false
    @State private var newCollectionTitle = ""
    @State private var showingEmptyTrashConfirm = false
    @State private var entryPendingHardDelete: PoesisEntry? = nil
    @State private var toastMessage: String? = nil

    public init(
        isFullStudioModeExternal: Bool = false,
        onToggleFullStudioMode: (() -> Void)? = nil,
        onNavigateBack: (() -> Void)? = nil
    ) {
        self.isFullStudioModeExternal = isFullStudioModeExternal
        self.onToggleFullStudioMode = onToggleFullStudioMode
        self.onNavigateBack = onNavigateBack
    }

    private var globalVeil: Bool {
        settingsService.settings.isLoreenVeilActiveForPoesis
    }

    private var hasAnyVeiledEntry: Bool {
        globalVeil || store.entries.contains(where: { $0.isVeiled })
    }

    private var filteredEntries: [PoesisEntry] {
        let source = showTrashMode ? store.trashedEntries : store.entries
        return source.filter { entry in
            if !showTrashMode {
                if let k = selectedKindFilter, entry.entryKind != k { return false }
                if showDraftsOnly && !entry.isDraft { return false }
                if showFavoritesOnly && !entry.isFavorite { return false }
                if let cid = selectedCollectionId, entry.collectionId != cid { return false }
            }
            let q = searchText.trimmingCharacters(in: .whitespacesAndNewlines).lowercased()
            if !q.isEmpty {
                return entry.title.lowercased().contains(q)
                    || entry.body.lowercased().contains(q)
                    || entry.tags.contains { $0.lowercased().contains(q) }
            }
            return true
        }
    }

    public var body: some View {
        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        let p = LCARSPalette.forSkin(skin)

        GeometryReader { geo in
            let canSplitInternally = geo.size.width >= 760

            Group {
                if canSplitInternally {
                    // Wide Full Studio or wide Single-Column: 2-column [List | Folio Reader]
                    HStack(spacing: 0) {
                        if !isZenMode {
                            listColumn(isLcars: isLcars, p: p, isWide: true)
                                .frame(width: 320)
                            Divider().background(isLcars ? p.primary.opacity(0.4) : Color.white.opacity(0.1))
                        }

                        if showTrashMode {
                            trashDetailPlaceholder(isLcars: isLcars, p: p)
                        } else if let activeId = selectedEntryId ?? store.entries.first?.id,
                                  let entry = store.entries.first(where: { $0.id == activeId }) {
                            readerView(for: entry, onBack: nil)
                        } else {
                            emptyReaderPlaceholder(isLcars: isLcars, p: p)
                        }
                    }
                } else {
                    // Narrow right half-pane beside Dashboard: clean single-pane Master -> Detail (no 3 squeezed columns!)
                    if !showTrashMode,
                       let activeId = selectedEntryId,
                       let entry = store.entries.first(where: { $0.id == activeId }) {
                        readerView(for: entry, onBack: {
                            withAnimation(.easeInOut(duration: 0.2)) { selectedEntryId = nil }
                        })
                    } else {
                        listColumn(isLcars: isLcars, p: p, isWide: false)
                    }
                }
            }
            .frame(maxWidth: .infinity, maxHeight: .infinity)
        }
        .background(isLcars ? Color.black : Color(hex: "#070B14"))
        .overlay(alignment: .bottom) {
            if let toastMessage {
                Text(toastMessage)
                    .font(.system(size: 12, weight: .semibold))
                    .foregroundColor(.white)
                    .padding(.horizontal, 14)
                    .padding(.vertical, 8)
                    .background(Color.black.opacity(0.84), in: Capsule())
                    .padding(.bottom, 18)
                    .transition(.move(edge: .bottom).combined(with: .opacity))
            }
        }
        .sheet(item: $editingEntry) { entry in
            PoesisEditorSheet(
                entry: entry,
                isNewEntry: editingIsNewEntry,
                isPeeking: $isPeeking,
                autoStartDictation: autoStartMicOnEditor,
                onSave: { updated in
                    let saved = store.upsertEntry(updated, immediatePush: true)
                    selectedEntryId = saved.id
                    showTrashMode = false
                    editingIsNewEntry = false
                }
            )
        }
        .alert("New Folio Collection", isPresented: $showingNewCollectionAlert) {
            TextField("e.g. Nocturnes 2026", text: $newCollectionTitle)
            Button("Cancel", role: .cancel) { newCollectionTitle = "" }
            Button("Create") {
                _ = store.createCollection(title: newCollectionTitle)
                newCollectionTitle = ""
            }
        }
        .confirmationDialog("Empty Trash permanently?", isPresented: $showingEmptyTrashConfirm, titleVisibility: .visible) {
            Button("Delete All Forever", role: .destructive) {
                store.emptyTrash()
                showToast("Trash emptied")
            }
            Button("Cancel", role: .cancel) {}
        } message: {
            Text("All trashed entries will be permanently removed from this device and Supabase.")
        }
        .confirmationDialog(
            "Delete Forever?",
            isPresented: Binding(get: { entryPendingHardDelete != nil }, set: { if !$0 { entryPendingHardDelete = nil } }),
            titleVisibility: .visible
        ) {
            Button("Delete Forever", role: .destructive) {
                if let target = entryPendingHardDelete {
                    store.permanentlyDeleteEntry(target.id)
                    if selectedEntryId == target.id { selectedEntryId = nil }
                    showToast("Deleted forever")
                }
                entryPendingHardDelete = nil
            }
            Button("Cancel", role: .cancel) { entryPendingHardDelete = nil }
        } message: {
            Text("This action cannot be undone.")
        }
        .onAppear {
            LoreenFontRegistry.registerIfNeeded()
        }
        .task {
            consumePendingDeepLinks()
            await store.syncWithSupabase(force: false)
        }
        .onChange(of: store.pendingOpenEntryId) { _, _ in consumePendingDeepLinks() }
        .onChange(of: store.pendingStartDictation) { _, _ in consumePendingDeepLinks() }
    }

    private func readerView(for entry: PoesisEntry, onBack: (() -> Void)?) -> some View {
        PoesisFolioReaderView(
            entry: entry,
            isPeeking: isPeeking,
            isZenMode: isZenMode,
            isFullStudioMode: isFullStudioModeExternal,
            onBack: onBack,
            onToggleZen: { withAnimation(.spring(response: 0.3, dampingFraction: 0.85)) { isZenMode.toggle() } },
            onToggleFullStudio: onToggleFullStudioMode,
            onTogglePeek: { handlePeekToggle() },
            onEdit: {
                autoStartMicOnEditor = false
                editingIsNewEntry = false
                editingEntry = entry
            },
            onToggleFavorite: { store.toggleFavorite(entry.id) },
            onToggleVeil: { store.toggleVeiled(entry.id) },
            onDelete: {
                store.softDeleteEntry(entry.id)
                if selectedEntryId == entry.id { selectedEntryId = nil }
                showToast("Moved to Trash")
            },
            onStyleChange: { newStyle in
                var updated = entry
                updated.style = newStyle
                _ = store.upsertEntry(updated, immediatePush: true)
            }
        )
    }

    private func emptyReaderPlaceholder(isLcars: Bool, p: LCARSPalette) -> some View {
        VStack(spacing: 12) {
            Image(systemName: "book.pages.fill")
                .font(.system(size: 42))
                .foregroundColor(isLcars ? p.primary.opacity(0.6) : Color(hex: "#C4B5FD").opacity(0.5))
            Text(isLcars ? "SELECT OR CREATE A PERSONAL LOG" : "Select an entry or press + to begin writing")
                .font(isLcars ? .lcars(size: 15, weight: .bold) : .system(size: 15, design: .serif))
                .foregroundColor(.white.opacity(0.65))
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
    }

    private func trashDetailPlaceholder(isLcars: Bool, p: LCARSPalette) -> some View {
        VStack(spacing: 12) {
            Image(systemName: "trash")
                .font(.system(size: 40))
                .foregroundColor(.red.opacity(0.65))
            Text(isLcars ? "TRASH // 30-DAY RETENTION" : "Trash")
                .font(isLcars ? .lcars(size: 16, weight: .bold) : .system(size: 18, weight: .bold, design: .serif))
                .foregroundColor(.white.opacity(0.85))
            Text("Deleted entries remain here for 30 days before automatic purge.\nUse Restore or Delete Forever from the list.")
                .font(.system(size: 12.5))
                .foregroundColor(.white.opacity(0.55))
                .multilineTextAlignment(.center)
                .frame(maxWidth: 340)
            if !store.trashedEntries.isEmpty {
                Button("Empty Trash") {
                    showingEmptyTrashConfirm = true
                }
                .buttonStyle(.borderedProminent)
                .tint(.red)
                .padding(.top, 4)
            }
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
    }

    private func consumePendingDeepLinks() {
        if let openId = store.pendingOpenEntryId {
            selectedEntryId = openId
            showTrashMode = false
            store.pendingOpenEntryId = nil
        }
        if store.pendingStartDictation {
            let kind = store.pendingDictationKind
            store.pendingStartDictation = false
            let entry = store.makeUnsavedEntry(kind: kind)
            autoStartMicOnEditor = true
            editingIsNewEntry = true
            showTrashMode = false
            editingEntry = entry
        }
    }

    @ViewBuilder
    private func listColumn(isLcars: Bool, p: LCARSPalette, isWide: Bool) -> some View {
        let accent = isLcars ? p.primary : Color(hex: "#C4B5FD")
        let trashCount = store.trashedEntries.count

        VStack(spacing: 10) {
            VStack(alignment: .leading, spacing: 8) {
                HStack(spacing: 7) {
                    if let onNavigateBack {
                        Button {
                            if isLcars { LCARSSoundEngine.shared.play(.back) }
                            onNavigateBack()
                        } label: {
                            HStack(spacing: 3) {
                                Image(systemName: "chevron.left").font(.system(size: 11, weight: .bold))
                                if isLcars {
                                    Text("BACK").font(.lcars(size: 10, weight: .bold))
                                }
                            }
                            .foregroundColor(isLcars ? p.textOnPill : .white.opacity(0.85))
                            .padding(.horizontal, isLcars ? 9 : 7)
                            .frame(height: 28)
                            .background(
                                isLcars ? p.secondary : Color.white.opacity(0.08),
                                in: isLcars
                                    ? AnyShape(UnevenRoundedRectangle(topLeadingRadius: 14, bottomLeadingRadius: 14, bottomTrailingRadius: 3, topTrailingRadius: 3))
                                    : AnyShape(Circle())
                            )
                        }
                        .buttonStyle(.plain)
                        .help("Back to Dashboard")
                    }

                    VStack(alignment: .leading, spacing: 1) {
                        Text(isLcars ? "PERSONAL LOG" : "Poesis")
                            .font(isLcars ? .lcars(size: 19, weight: .bold) : .system(size: 20, weight: .bold, design: .serif))
                            .foregroundColor(isLcars ? p.textPrimary : .white)
                            .lineLimit(1)
                        Text(isLcars ? PoesisStardate.displayString(from: Date()) : "Poetry, Prose & Journal")
                            .font(isLcars ? .lcarsNumeric(size: 9.5, weight: .semibold) : .system(size: 10.5))
                            .foregroundColor(isLcars ? p.textMuted : .white.opacity(0.55))
                            .lineLimit(1)
                    }
                    Spacer(minLength: 4)

                    if let onToggleFullStudioMode {
                        Button {
                            if isLcars { LCARSSoundEngine.shared.play(.tap) }
                            onToggleFullStudioMode()
                        } label: {
                            Image(systemName: isFullStudioModeExternal ? "rectangle.split.2x1" : "arrow.up.left.and.arrow.down.right")
                                .font(.system(size: 11.5, weight: .semibold))
                                .foregroundColor(isFullStudioModeExternal ? accent : .white.opacity(0.8))
                                .frame(width: 28, height: 28)
                                .background(Color.white.opacity(0.08), in: Circle())
                        }
                        .buttonStyle(.plain)
                        .help(isFullStudioModeExternal ? "Split with Dashboard" : "Expand Full Studio")
                    }

                    if !showTrashMode && store.entries.count > 1 {
                        Button {
                            withAnimation(.easeInOut(duration: 0.18)) { isReorderMode.toggle() }
                        } label: {
                            Image(systemName: "arrow.up.arrow.down")
                                .font(.system(size: 11.5, weight: .semibold))
                                .foregroundColor(isReorderMode ? (isLcars ? p.textOnPill : .black) : .white.opacity(0.8))
                                .frame(width: 28, height: 28)
                                .background(isReorderMode ? accent : Color.white.opacity(0.08), in: Circle())
                        }
                        .buttonStyle(.plain)
                        .help(isReorderMode ? "Done reordering" : "Reorder entries")
                    }

                    if hasAnyVeiledEntry {
                        Button {
                            handlePeekToggle()
                        } label: {
                            Image(systemName: isPeeking ? "eye.fill" : "eye.slash.fill")
                                .font(.system(size: 12))
                                .foregroundColor(isPeeking ? .green : accent)
                                .frame(width: 28, height: 28)
                                .background(Color.white.opacity(0.08), in: Circle())
                        }
                        .buttonStyle(.plain)
                        .help(isPeeking ? "Re-veil entries" : "Reveal Loreen-veiled entries")
                    }

                    Button {
                        Task { await store.syncWithSupabase(force: true) }
                    } label: {
                        Image(systemName: store.isSyncing ? "arrow.triangle.2.circlepath" : "icloud")
                            .font(.system(size: 12))
                            .foregroundColor(.white.opacity(0.75))
                            .frame(width: 28, height: 28)
                            .background(Color.white.opacity(0.08), in: Circle())
                    }
                    .buttonStyle(.plain)
                    .help("Sync delta with Supabase")

                    Button {
                        let entry = store.makeUnsavedEntry(kind: selectedKindFilter ?? .poem, collectionId: selectedCollectionId)
                        autoStartMicOnEditor = true
                        editingIsNewEntry = true
                        showTrashMode = false
                        editingEntry = entry
                    } label: {
                        Image(systemName: "mic.fill")
                            .font(.system(size: 11.5, weight: .bold))
                            .foregroundColor(isLcars ? p.textOnPill : .black)
                            .frame(width: 28, height: 28)
                            .background(isLcars ? p.tertiary : accent, in: Circle())
                    }
                    .buttonStyle(.plain)
                    .help("Dictate new entry")

                    Button {
                        let entry = store.makeUnsavedEntry(kind: selectedKindFilter ?? .poem, collectionId: selectedCollectionId)
                        autoStartMicOnEditor = false
                        editingIsNewEntry = true
                        showTrashMode = false
                        editingEntry = entry
                    } label: {
                        Image(systemName: "plus")
                            .font(.system(size: 12.5, weight: .bold))
                            .foregroundColor(isLcars ? p.textOnPill : .black)
                            .frame(width: 28, height: 28)
                            .background(isLcars ? p.primary : Color.white, in: Circle())
                    }
                    .buttonStyle(.plain)
                    .help("New entry")
                }

                if isLcars {
                    LCARSSegmentedRule(palette: p, label: "PERSONAL LOG // FOLIO")
                }

                HStack(spacing: 6) {
                    Image(systemName: "magnifyingglass").font(.system(size: 12)).foregroundColor(.white.opacity(0.45))
                    TextField(isLcars ? "SEARCH LOGS..." : "Search entries…", text: $searchText)
                        .textFieldStyle(.plain)
                        .font(.system(size: 12.5))
                        .foregroundColor(.white)
                }
                .padding(.horizontal, 10)
                .padding(.vertical, 6)
                .background(Color.white.opacity(0.06), in: RoundedRectangle(cornerRadius: isLcars ? 6 : 9))

                ScrollView(.horizontal, showsIndicators: false) {
                    HStack(spacing: 5) {
                        filterChip("All", lcarsLabel: "ALL", isActive: !showTrashMode && selectedKindFilter == nil && !showDraftsOnly && !showFavoritesOnly, isLcars: isLcars, p: p) {
                            showTrashMode = false; selectedKindFilter = nil; showDraftsOnly = false; showFavoritesOnly = false
                        }
                        ForEach(PoesisEntryKind.allCases) { kind in
                            filterChip(kind.displayName, lcarsLabel: kind.lcarsLabel, isActive: !showTrashMode && selectedKindFilter == kind, isLcars: isLcars, p: p) {
                                showTrashMode = false
                                selectedKindFilter = (selectedKindFilter == kind) ? nil : kind
                            }
                        }
                        filterChip("Drafts", lcarsLabel: "DRAFTS", isActive: !showTrashMode && showDraftsOnly, isLcars: isLcars, p: p) {
                            showTrashMode = false; showDraftsOnly.toggle()
                        }
                        filterChip("★", lcarsLabel: "FAV", isActive: !showTrashMode && showFavoritesOnly, isLcars: isLcars, p: p) {
                            showTrashMode = false; showFavoritesOnly.toggle()
                        }
                        filterChip(
                            trashCount > 0 ? "Trash (\(trashCount))" : "Trash",
                            lcarsLabel: trashCount > 0 ? "TRASH \(trashCount)" : "TRASH",
                            isActive: showTrashMode,
                            isLcars: isLcars,
                            p: p,
                            activeColor: .red
                        ) {
                            showTrashMode.toggle()
                            if showTrashMode { selectedEntryId = nil }
                        }
                        Button { showingNewCollectionAlert = true } label: {
                            Image(systemName: "folder.badge.plus").font(.system(size: 11)).foregroundColor(accent)
                                .padding(.horizontal, 8).padding(.vertical, 4).background(Color.white.opacity(0.06), in: Capsule())
                        }
                        .buttonStyle(.plain)
                    }
                }

                if showTrashMode {
                    HStack(spacing: 8) {
                        Image(systemName: "clock.arrow.circlepath").font(.system(size: 11)).foregroundColor(.orange)
                        Text("Auto-purged after 30 days")
                            .font(.system(size: 11))
                            .foregroundColor(.white.opacity(0.75))
                        Spacer()
                        if trashCount > 0 {
                            Button("Empty Trash") {
                                showingEmptyTrashConfirm = true
                            }
                            .font(.system(size: 10.5, weight: .bold))
                            .foregroundColor(.red)
                            .buttonStyle(.plain)
                        }
                    }
                    .padding(.horizontal, 10)
                    .padding(.vertical, 6)
                    .background(Color.red.opacity(0.12), in: RoundedRectangle(cornerRadius: 8))
                }
            }
            .padding(14)

            ScrollView(showsIndicators: false) {
                if filteredEntries.isEmpty {
                    VStack(spacing: 8) {
                        Image(systemName: showTrashMode ? "trash" : "text.book.closed")
                            .font(.system(size: 28))
                            .foregroundColor(.white.opacity(0.28))
                        Text(showTrashMode ? "Trash is empty" : "No matching entries")
                            .font(.system(size: 12.5, design: .serif))
                            .foregroundColor(.white.opacity(0.5))
                    }
                    .padding(.top, 48)
                    .frame(maxWidth: .infinity)
                } else {
                    LazyVStack(spacing: 8) {
                        ForEach(filteredEntries) { entry in
                            let veiled = (globalVeil || entry.isVeiled) && !isPeeking
                            let isSelected = !showTrashMode && isWide && (selectedEntryId ?? store.entries.first?.id) == entry.id
                            entryRow(entry: entry, veiled: veiled, isSelected: isSelected, isLcars: isLcars, p: p, accent: accent)
                        }
                    }
                    .padding(.horizontal, 12)
                    .padding(.bottom, 20)
                }
            }
        }
    }

    @ViewBuilder
    private func entryRow(entry: PoesisEntry, veiled: Bool, isSelected: Bool, isLcars: Bool, p: LCARSPalette, accent: Color) -> some View {
        VStack(alignment: .leading, spacing: 6) {
            HStack {
                Text(isLcars ? entry.entryKind.lcarsLabel : entry.entryKind.displayName)
                    .font(.system(size: 9.5, weight: .bold))
                    .foregroundColor(isLcars ? p.textOnPill : accent)
                    .padding(.horizontal, 6).padding(.vertical, 2)
                    .background(isLcars ? p.secondary : accent.opacity(0.18), in: Capsule())
                if entry.isDraft && !showTrashMode {
                    Text("DRAFT").font(.system(size: 8.5, weight: .black)).foregroundColor(.orange)
                }
                if entry.isVeiled {
                    Image(systemName: "eye.slash.fill").font(.system(size: 9)).foregroundColor(accent.opacity(0.8))
                }
                Spacer()
                Text(isLcars ? "SD \(entry.stardate)" : entry.writtenAt.formatted(.dateTime.day().month(.abbreviated)))
                    .font(.system(size: 10, design: isLcars ? .monospaced : .default))
                    .foregroundColor(.white.opacity(0.45))
            }

            LoreenVeilText(entry.displayTitle, isVeiled: veiled, size: 14.5, weight: .bold, design: .serif)
                .foregroundColor(.white)
                .lineLimit(1)

            if !entry.excerpt.isEmpty {
                LoreenVeilText(entry.excerpt, isVeiled: veiled, size: 11.5, design: .serif)
                    .foregroundColor(.white.opacity(0.65))
                    .lineLimit(2)
            }

            if showTrashMode {
                HStack(spacing: 8) {
                    Button {
                        store.restoreEntry(entry.id)
                        showToast("Restored")
                    } label: {
                        Label("Restore", systemImage: "arrow.uturn.backward")
                            .font(.system(size: 10.5, weight: .semibold))
                            .foregroundColor(.green)
                            .padding(.horizontal, 9).padding(.vertical, 4)
                            .background(Color.green.opacity(0.14), in: Capsule())
                    }
                    .buttonStyle(.plain)

                    Button {
                        entryPendingHardDelete = entry
                    } label: {
                        Label("Delete Forever", systemImage: "trash.fill")
                            .font(.system(size: 10.5, weight: .semibold))
                            .foregroundColor(.red)
                            .padding(.horizontal, 9).padding(.vertical, 4)
                            .background(Color.red.opacity(0.14), in: Capsule())
                    }
                    .buttonStyle(.plain)
                    Spacer()
                }
                .padding(.top, 2)
            } else if isReorderMode {
                let visIds = filteredEntries.map(\.id)
                let curIdx = visIds.firstIndex(of: entry.id) ?? 0
                HStack(spacing: 6) {
                    Image(systemName: "line.3.horizontal").font(.system(size: 10.5)).foregroundColor(.white.opacity(0.45))
                    Text("Drag or move").font(.system(size: 10)).foregroundColor(.white.opacity(0.45))
                    Spacer()
                    Button {
                        guard curIdx > 0 else { return }
                        withAnimation(.easeInOut(duration: 0.18)) {
                            store.reorderEntry(visibleIds: visIds, movedId: entry.id, toIndex: curIdx - 1)
                        }
                    } label: {
                        Image(systemName: "chevron.up").font(.system(size: 10.5, weight: .bold))
                            .foregroundColor(curIdx > 0 ? .white : .white.opacity(0.25))
                            .frame(width: 24, height: 22).background(Color.white.opacity(0.1), in: RoundedRectangle(cornerRadius: 6))
                    }
                    .buttonStyle(.plain)
                    .disabled(curIdx == 0)

                    Button {
                        guard curIdx < visIds.count - 1 else { return }
                        withAnimation(.easeInOut(duration: 0.18)) {
                            store.reorderEntry(visibleIds: visIds, movedId: entry.id, toIndex: curIdx + 1)
                        }
                    } label: {
                        Image(systemName: "chevron.down").font(.system(size: 10.5, weight: .bold))
                            .foregroundColor(curIdx < visIds.count - 1 ? .white : .white.opacity(0.25))
                            .frame(width: 24, height: 22).background(Color.white.opacity(0.1), in: RoundedRectangle(cornerRadius: 6))
                    }
                    .buttonStyle(.plain)
                    .disabled(curIdx >= visIds.count - 1)
                }
                .padding(.top, 2)
            }
        }
        .padding(11)
        .frame(maxWidth: .infinity, alignment: .leading)
        .background(
            RoundedRectangle(cornerRadius: isLcars ? 8 : 12)
                .fill(isSelected ? (isLcars ? p.surfaceElevated : accent.opacity(0.18)) : (isLcars ? p.surface : Color.white.opacity(0.04)))
        )
        .contentShape(Rectangle())
        .onTapGesture {
            if !showTrashMode {
                selectedEntryId = entry.id
            }
        }
        .draggable(entry.id.uuidString) {
            Text(entry.displayTitle)
                .font(.system(size: 12, weight: .bold))
                .foregroundColor(.white)
                .padding(.horizontal, 10).padding(.vertical, 6)
                .background(accent.opacity(0.85), in: RoundedRectangle(cornerRadius: 8))
        }
        .dropDestination(for: String.self) { items, _ in
            guard !showTrashMode,
                  let idStr = items.first,
                  let movedId = UUID(uuidString: idStr),
                  movedId != entry.id else { return false }
            let visIds = filteredEntries.map(\.id)
            guard let targetIdx = visIds.firstIndex(of: entry.id) else { return false }
            withAnimation(.easeInOut(duration: 0.18)) {
                store.reorderEntry(visibleIds: visIds, movedId: movedId, toIndex: targetIdx)
            }
            return true
        }
        .contextMenu {
            if showTrashMode {
                Button { store.restoreEntry(entry.id); showToast("Restored") } label: {
                    Label("Restore", systemImage: "arrow.uturn.backward")
                }
                Button(role: .destructive) { entryPendingHardDelete = entry } label: {
                    Label("Delete Forever", systemImage: "trash.fill")
                }
            } else {
                let visIds = filteredEntries.map(\.id)
                let curIdx = visIds.firstIndex(of: entry.id) ?? 0
                Button {
                    autoStartMicOnEditor = false
                    editingIsNewEntry = false
                    editingEntry = entry
                } label: { Label("Edit", systemImage: "pencil") }
                if curIdx > 0 {
                    Button {
                        withAnimation(.easeInOut(duration: 0.18)) {
                            store.reorderEntry(visibleIds: visIds, movedId: entry.id, toIndex: curIdx - 1)
                        }
                    } label: { Label("Move Up", systemImage: "arrow.up") }
                }
                if curIdx < visIds.count - 1 {
                    Button {
                        withAnimation(.easeInOut(duration: 0.18)) {
                            store.reorderEntry(visibleIds: visIds, movedId: entry.id, toIndex: curIdx + 1)
                        }
                    } label: { Label("Move Down", systemImage: "arrow.down") }
                }
                Button { store.toggleFavorite(entry.id) } label: {
                    Label(entry.isFavorite ? "Unfavorite" : "Favorite", systemImage: entry.isFavorite ? "heart.slash" : "heart")
                }
                Button { store.toggleVeiled(entry.id) } label: {
                    Label(entry.isVeiled ? "Unveil Entry" : "Veil Entry (Loreen)", systemImage: entry.isVeiled ? "eye" : "eye.slash")
                }
                Divider()
                Button(role: .destructive) {
                    store.softDeleteEntry(entry.id)
                    if selectedEntryId == entry.id { selectedEntryId = nil }
                    showToast("Moved to Trash")
                } label: { Label("Move to Trash", systemImage: "trash") }
            }
        }
    }

    private func filterChip(
        _ title: String,
        lcarsLabel: String,
        isActive: Bool,
        isLcars: Bool,
        p: LCARSPalette,
        activeColor: Color? = nil,
        action: @escaping () -> Void
    ) -> some View {
        Button(action: action) {
            Text(isLcars ? lcarsLabel : title)
                .font(isLcars ? .lcars(size: 10.5, weight: .bold) : .system(size: 11, weight: .semibold))
                .foregroundColor(isActive ? (activeColor != nil ? .white : (isLcars ? p.textOnPill : .black)) : .white.opacity(0.75))
                .padding(.horizontal, 9).padding(.vertical, 4)
                .background(
                    isActive
                        ? (activeColor ?? (isLcars ? p.primary : Color(hex: "#C4B5FD")))
                        : Color.white.opacity(0.08),
                    in: Capsule()
                )
        }
        .buttonStyle(.plain)
    }

    private func handlePeekToggle() {
        if isPeeking {
            isPeeking = false
            return
        }
        if settingsService.settings.loreenVeilRequireBiometricsForPeek {
            let ctx = LAContext()
            var err: NSError?
            if ctx.canEvaluatePolicy(.deviceOwnerAuthenticationWithBiometrics, error: &err) {
                ctx.evaluatePolicy(.deviceOwnerAuthenticationWithBiometrics, localizedReason: "Reveal Loreen-veiled Poesis entries") { ok, _ in
                    if ok {
                        Task { @MainActor in isPeeking = true }
                    }
                }
                return
            }
        }
        isPeeking = true
    }

    private func showToast(_ msg: String) {
        withAnimation { toastMessage = msg }
        DispatchQueue.main.asyncAfter(deadline: .now() + 2.0) {
            withAnimation { toastMessage = nil }
        }
    }
}
