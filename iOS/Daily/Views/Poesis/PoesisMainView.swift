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
            let canSplitInternally = geo.size.width >= 740

            Group {
                if canSplitInternally {
                    HStack(spacing: 0) {
                        listColumn(isLcars: isLcars, p: p, isWide: true)
                            .frame(width: 340)
                        Divider().background(isLcars ? p.primary.opacity(0.4) : Color.white.opacity(0.1))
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
        .background(isLcars ? Color.black.ignoresSafeArea() : Color(hex: "#070B14").ignoresSafeArea())
        .overlay(alignment: .bottom) {
            if let toastMessage {
                Text(toastMessage)
                    .font(.system(size: 12, weight: .semibold))
                    .foregroundColor(.white)
                    .padding(.horizontal, 14)
                    .padding(.vertical, 8)
                    .background(Color.black.opacity(0.84), in: Capsule())
                    .padding(.bottom, 86)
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
        .onAppear { LoreenFontRegistry.registerIfNeeded() }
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
            isFullStudioMode: isFullStudioModeExternal,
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
            },
            onBack: onBack
        )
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
                HStack(spacing: 8) {
                    if let onNavigateBack {
                        Button {
                            if isLcars { LCARSSoundEngine.shared.play(.back) }
                            onNavigateBack()
                        } label: {
                            if isLcars {
                                Text("BACK")
                                    .font(.lcars(size: 11, weight: .bold))
                                    .foregroundColor(p.textOnPill)
                                    .padding(.horizontal, 11)
                                    .padding(.vertical, 6)
                                    .background(
                                        UnevenRoundedRectangle(topLeadingRadius: 14, bottomLeadingRadius: 14, bottomTrailingRadius: 3, topTrailingRadius: 3)
                                            .fill(p.secondary)
                                    )
                            } else {
                                Image(systemName: "chevron.left")
                                    .font(.system(size: 13.5, weight: .bold))
                                    .foregroundColor(.white)
                                    .frame(width: 30, height: 30)
                                    .background(.ultraThinMaterial, in: Circle())
                            }
                        }
                        .buttonStyle(.plain)
                    }

                    VStack(alignment: .leading, spacing: 1) {
                        Text(isLcars ? "PERSONAL LOG" : "Poesis")
                            .font(isLcars ? .lcars(size: 19, weight: .bold) : .system(size: 21, weight: .bold, design: .serif))
                            .foregroundColor(isLcars ? p.textPrimary : .white)
                            .lineLimit(1)
                        Text(isLcars ? PoesisStardate.displayString(from: Date()) : "Poetry, Prose & Journal")
                            .font(isLcars ? .lcarsNumeric(size: 10, weight: .semibold) : .system(size: 11))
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
                                .font(.system(size: 12.5, weight: .semibold))
                                .foregroundColor(isFullStudioModeExternal ? accent : .white.opacity(0.85))
                                .frame(width: 30, height: 30)
                                .background(Color.white.opacity(0.08), in: Circle())
                        }
                        .buttonStyle(.plain)
                    }

                    if !showTrashMode && store.entries.count > 1 {
                        Button {
                            withAnimation(.easeInOut(duration: 0.2)) { isReorderMode.toggle() }
                        } label: {
                            Image(systemName: "arrow.up.arrow.down")
                                .font(.system(size: 12, weight: .semibold))
                                .foregroundColor(isReorderMode ? (isLcars ? p.textOnPill : .black) : .white.opacity(0.85))
                                .frame(width: 30, height: 30)
                                .background(isReorderMode ? accent : Color.white.opacity(0.08), in: Circle())
                        }
                        .buttonStyle(.plain)
                    }

                    if hasAnyVeiledEntry {
                        Button { handlePeekToggle() } label: {
                            Image(systemName: isPeeking ? "eye.fill" : "eye.slash.fill")
                                .font(.system(size: 12.5, weight: .semibold))
                                .foregroundColor(isPeeking ? .green : accent)
                                .frame(width: 30, height: 30)
                                .background(Color.white.opacity(0.08), in: Circle())
                        }
                        .buttonStyle(.plain)
                    }

                    Button {
                        if isLcars { LCARSSoundEngine.shared.play(.confirm) }
                        let entry = store.makeUnsavedEntry(kind: selectedKindFilter ?? .poem, collectionId: selectedCollectionId)
                        autoStartMicOnEditor = true
                        editingIsNewEntry = true
                        showTrashMode = false
                        editingEntry = entry
                    } label: {
                        Image(systemName: "mic.fill")
                            .font(.system(size: 12.5, weight: .bold))
                            .foregroundColor(isLcars ? p.textOnPill : .black)
                            .frame(width: 30, height: 30)
                            .background(isLcars ? p.tertiary : accent, in: Circle())
                    }
                    .buttonStyle(.plain)

                    Button {
                        if isLcars { LCARSSoundEngine.shared.play(.confirm) }
                        let entry = store.makeUnsavedEntry(kind: selectedKindFilter ?? .poem, collectionId: selectedCollectionId)
                        autoStartMicOnEditor = false
                        editingIsNewEntry = true
                        showTrashMode = false
                        editingEntry = entry
                    } label: {
                        Image(systemName: "plus")
                            .font(.system(size: 13.5, weight: .bold))
                            .foregroundColor(isLcars ? p.textOnPill : .black)
                            .frame(width: 30, height: 30)
                            .background(isLcars ? p.primary : Color.white, in: Circle())
                    }
                    .buttonStyle(.plain)
                }

                if isLcars {
                    LCARSSegmentedRule(palette: p, label: "PERSONAL LOG // FOLIO")
                }

                HStack(spacing: 6) {
                    Image(systemName: "magnifyingglass").font(.system(size: 12)).foregroundColor(.white.opacity(0.45))
                    TextField(isLcars ? "SEARCH LOGS..." : "Search poems, prose, tags…", text: $searchText)
                        .font(.system(size: 13))
                        .foregroundColor(.white)
                    if !searchText.isEmpty {
                        Button { searchText = "" } label: {
                            Image(systemName: "xmark.circle.fill").font(.system(size: 12)).foregroundColor(.white.opacity(0.45))
                        }
                        .buttonStyle(.plain)
                    }
                }
                .padding(.horizontal, 10)
                .padding(.vertical, 7)
                .background(Color.white.opacity(0.06), in: RoundedRectangle(cornerRadius: isLcars ? 6 : 10))
                .overlay(
                    RoundedRectangle(cornerRadius: isLcars ? 6 : 10)
                        .strokeBorder(isLcars ? p.primary.opacity(0.32) : Color.clear, lineWidth: 1)
                )

                ScrollView(.horizontal, showsIndicators: false) {
                    HStack(spacing: 6) {
                        filterChip("All", lcarsLabel: "ALL", isActive: !showTrashMode && selectedKindFilter == nil && !showDraftsOnly && !showFavoritesOnly, isLcars: isLcars, p: p) {
                            showTrashMode = false; selectedKindFilter = nil; showDraftsOnly = false; showFavoritesOnly = false
                        }
                        ForEach(PoesisEntryKind.allCases) { kind in
                            filterChip(kind.displayName, lcarsLabel: kind.lcarsLabel, isActive: !showTrashMode && selectedKindFilter == kind, isLcars: isLcars, p: p) {
                                showTrashMode = false; selectedKindFilter = (selectedKindFilter == kind) ? nil : kind
                            }
                        }
                        filterChip("Favorites", lcarsLabel: "FAV", isActive: !showTrashMode && showFavoritesOnly, isLcars: isLcars, p: p) {
                            showTrashMode = false; showFavoritesOnly.toggle()
                        }
                        filterChip("Drafts (\(store.drafts.count))", lcarsLabel: "DRAFTS \(store.drafts.count)", isActive: !showTrashMode && showDraftsOnly, isLcars: isLcars, p: p) {
                            showTrashMode = false; showDraftsOnly.toggle()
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
                            Image(systemName: "folder.badge.plus")
                                .font(.system(size: 12))
                                .foregroundColor(accent)
                                .padding(.horizontal, 9).padding(.vertical, 5)
                                .background(Color.white.opacity(0.06), in: Capsule())
                        }
                        .buttonStyle(.plain)
                    }
                }

                if showTrashMode {
                    HStack(spacing: 8) {
                        Image(systemName: "clock.arrow.circlepath").font(.system(size: 11.5)).foregroundColor(.orange)
                        Text("Auto-purged after 30 days")
                            .font(.system(size: 11.5))
                            .foregroundColor(.white.opacity(0.8))
                        Spacer()
                        if trashCount > 0 {
                            Button("Empty Trash") { showingEmptyTrashConfirm = true }
                                .font(.system(size: 11, weight: .bold))
                                .foregroundColor(.red)
                                .buttonStyle(.plain)
                        }
                    }
                    .padding(.horizontal, 10)
                    .padding(.vertical, 7)
                    .background(Color.red.opacity(0.14), in: RoundedRectangle(cornerRadius: 9))
                }
            }
            .padding(.horizontal, 16)
            .padding(.top, 12)

            if isReorderMode && !showTrashMode {
                let visIds = filteredEntries.map(\.id)
                List {
                    ForEach(filteredEntries) { entry in
                        HStack(spacing: 10) {
                            VStack(alignment: .leading, spacing: 2) {
                                Text(entry.displayTitle)
                                    .font(.system(size: 14.5, weight: .bold, design: .serif))
                                    .foregroundColor(.white)
                                    .lineLimit(1)
                                Text(isLcars ? entry.entryKind.lcarsLabel : entry.entryKind.displayName)
                                    .font(.system(size: 10, weight: .semibold))
                                    .foregroundColor(accent)
                            }
                            Spacer()
                        }
                        .listRowBackground(isLcars ? p.surface : Color.white.opacity(0.05))
                    }
                    .onMove { source, destination in
                        guard let fromIdx = source.first else { return }
                        let movedId = visIds[fromIdx]
                        let targetIdx = destination > fromIdx ? destination - 1 : destination
                        store.reorderEntry(visibleIds: visIds, movedId: movedId, toIndex: targetIdx)
                    }
                }
                .listStyle(.plain)
                .scrollContentBackground(.hidden)
                .environment(\.editMode, .constant(.active))
                .padding(.bottom, 80)
            } else {
                ScrollView(showsIndicators: false) {
                    LazyVStack(spacing: 10) {
                        if filteredEntries.isEmpty {
                            VStack(spacing: 12) {
                                Image(systemName: showTrashMode ? "trash" : "text.book.closed")
                                    .font(.system(size: 36))
                                    .foregroundColor(showTrashMode ? .red.opacity(0.5) : accent.opacity(0.55))
                                Text(showTrashMode ? "Trash is empty" : (isLcars ? "ARCHIVE EMPTY" : "No entries yet"))
                                    .font(isLcars ? .lcars(size: 15, weight: .bold) : .system(size: 16, weight: .bold, design: .serif))
                                    .foregroundColor(.white)
                                if !showTrashMode {
                                    Text("Tap + to write or 🎤 to dictate in Romanian or English.")
                                        .font(.system(size: 12))
                                        .foregroundColor(.white.opacity(0.55))
                                        .multilineTextAlignment(.center)
                                }
                            }
                            .padding(.vertical, 50)
                        } else {
                            ForEach(filteredEntries) { entry in
                                entryRow(entry, isLcars: isLcars, p: p, isSelected: !showTrashMode && isWide && (selectedEntryId ?? store.entries.first?.id) == entry.id)
                            }
                        }
                    }
                    .padding(.horizontal, 16)
                    .padding(.bottom, 100)
                }
                .refreshable {
                    await store.syncWithSupabase(force: true)
                }
            }
        }
    }

    @ViewBuilder
    private func entryRow(_ entry: PoesisEntry, isLcars: Bool, p: LCARSPalette, isSelected: Bool) -> some View {
        let veiled = (globalVeil || entry.isVeiled) && !isPeeking
        let accent = isLcars ? p.primary : Color(hex: entry.mood?.accentHex ?? entry.style.paper.accentHex)

        VStack(alignment: .leading, spacing: 6) {
            HStack(spacing: 6) {
                Text(isLcars ? entry.entryKind.lcarsLabel : entry.entryKind.displayName)
                    .font(isLcars ? .lcars(size: 9.5, weight: .bold) : .system(size: 9.5, weight: .bold))
                    .foregroundColor(isLcars ? p.textOnPill : accent)
                    .padding(.horizontal, 6).padding(.vertical, 2)
                    .background(isLcars ? p.secondary : accent.opacity(0.18), in: Capsule())

                if entry.isPinned && !showTrashMode { Image(systemName: "pin.fill").font(.system(size: 9.5)).foregroundColor(.orange) }
                if entry.isFavorite && !showTrashMode { Image(systemName: "heart.fill").font(.system(size: 9.5)).foregroundColor(.pink) }
                if veiled { Image(systemName: "eye.slash.fill").font(.system(size: 9.5)).foregroundColor(accent) }
                if entry.isDraft && !showTrashMode { Text("DRAFT").font(.system(size: 8.5, weight: .black)).foregroundColor(.orange) }
                Spacer()
                Text(isLcars ? "SD \(entry.stardate)" : entry.writtenAt.formatted(.dateTime.day().month(.abbreviated)))
                    .font(isLcars ? .lcarsNumeric(size: 10, weight: .medium) : .system(size: 10))
                    .foregroundColor(isLcars ? p.textMuted : .white.opacity(0.45))
            }

            LoreenVeilText(entry.displayTitle, isVeiled: veiled, size: 16, weight: .bold, design: .serif)
                .foregroundColor(.white)
                .lineLimit(1)

            if !entry.excerpt.isEmpty {
                LoreenVeilText(entry.excerpt, isVeiled: veiled, size: 12.5, design: .serif)
                    .foregroundColor(isLcars ? p.textMuted : .white.opacity(0.68))
                    .lineLimit(3)
                    .lineSpacing(2.5)
                    .multilineTextAlignment(.leading)
            }

            if showTrashMode {
                HStack(spacing: 8) {
                    Button {
                        store.restoreEntry(entry.id)
                        showToast("Restored")
                    } label: {
                        Label("Restore", systemImage: "arrow.uturn.backward")
                            .font(.system(size: 11, weight: .semibold))
                            .foregroundColor(.green)
                            .padding(.horizontal, 10).padding(.vertical, 5)
                            .background(Color.green.opacity(0.15), in: Capsule())
                    }
                    .buttonStyle(.plain)

                    Button {
                        entryPendingHardDelete = entry
                    } label: {
                        Label("Delete Forever", systemImage: "trash.fill")
                            .font(.system(size: 11, weight: .semibold))
                            .foregroundColor(.red)
                            .padding(.horizontal, 10).padding(.vertical, 5)
                            .background(Color.red.opacity(0.15), in: Capsule())
                    }
                    .buttonStyle(.plain)
                    Spacer()
                }
                .padding(.top, 2)
            }
        }
        .padding(13)
        .padding(.leading, isLcars ? 4 : 0)
        .frame(maxWidth: .infinity, alignment: .leading)
        .background {
            if isLcars {
                RoundedRectangle(cornerRadius: 10, style: .continuous)
                    .fill(isSelected ? p.surfaceElevated : p.surface)
                    .overlay(alignment: .leading) {
                        RoundedRectangle(cornerRadius: 10, style: .continuous)
                            .fill(isSelected ? p.primary : p.tertiary)
                            .frame(width: 4)
                    }
            } else {
                RoundedRectangle(cornerRadius: 16, style: .continuous)
                    .fill(isSelected ? accent.opacity(0.16) : Color.white.opacity(0.045))
                    .overlay(
                        RoundedRectangle(cornerRadius: 16, style: .continuous)
                            .strokeBorder(isSelected ? accent.opacity(0.45) : Color.white.opacity(0.08), lineWidth: 1)
                    )
            }
        }
        .contentShape(Rectangle())
        .onTapGesture {
            if !showTrashMode {
                if isLcars { LCARSSoundEngine.shared.play(.tap) }
                selectedEntryId = entry.id
            }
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
                Button { store.togglePinned(entry.id) } label: {
                    Label(entry.isPinned ? "Unpin" : "Pin", systemImage: entry.isPinned ? "pin.slash" : "pin")
                }
                let visIds = filteredEntries.map(\.id)
                let curIdx = visIds.firstIndex(of: entry.id) ?? 0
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
                    Label(entry.isVeiled ? "Unveil" : "Loreen Veil", systemImage: entry.isVeiled ? "eye" : "eye.slash")
                }
                Button { store.sendToTagdosQuickNote(entry) } label: {
                    Label("Send to TagDoS Notes", systemImage: "note.text.badge.plus")
                }
                Button(role: .destructive) {
                    store.softDeleteEntry(entry.id)
                    if selectedEntryId == entry.id { selectedEntryId = nil }
                    showToast("Moved to Trash")
                } label: {
                    Label("Move to Trash", systemImage: "trash")
                }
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
        Button {
            if isLcars { LCARSSoundEngine.shared.play(.tab) }
            action()
        } label: {
            Text(isLcars ? lcarsLabel : title)
                .font(isLcars ? .lcars(size: 11, weight: .bold) : .system(size: 11.5, weight: .semibold))
                .foregroundColor(isActive ? (activeColor != nil ? .white : (isLcars ? p.textOnPill : .black)) : .white.opacity(0.75))
                .padding(.horizontal, 10).padding(.vertical, 5)
                .background(isActive ? (activeColor ?? (isLcars ? p.primary : Color(hex: "#C4B5FD"))) : Color.white.opacity(0.08), in: Capsule())
        }
        .buttonStyle(.plain)
    }

    private func emptyReaderPlaceholder(isLcars: Bool, p: LCARSPalette) -> some View {
        VStack(spacing: 12) {
            Image(systemName: "book.pages.fill")
                .font(.system(size: 42))
                .foregroundColor(isLcars ? p.primary.opacity(0.6) : Color(hex: "#C4B5FD").opacity(0.5))
            Text(isLcars ? "SELECT A PERSONAL LOG" : "Select an entry to read in Folio view")
                .font(isLcars ? .lcars(size: 15, weight: .bold) : .system(size: 15, design: .serif))
                .foregroundColor(.white.opacity(0.65))
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
    }

    private func trashDetailPlaceholder(isLcars: Bool, p: LCARSPalette) -> some View {
        VStack(spacing: 12) {
            Image(systemName: "trash").font(.system(size: 40)).foregroundColor(.red.opacity(0.65))
            Text(isLcars ? "TRASH // 30-DAY RETENTION" : "Trash")
                .font(isLcars ? .lcars(size: 16, weight: .bold) : .system(size: 18, weight: .bold, design: .serif))
                .foregroundColor(.white.opacity(0.85))
            Text("Deleted entries remain here for 30 days before automatic purge.")
                .font(.system(size: 12.5))
                .foregroundColor(.white.opacity(0.55))
                .multilineTextAlignment(.center)
                .frame(maxWidth: 320)
            if !store.trashedEntries.isEmpty {
                Button("Empty Trash") { showingEmptyTrashConfirm = true }
                    .buttonStyle(.borderedProminent)
                    .tint(.red)
            }
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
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
