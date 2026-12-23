import SwiftUI
import DailyCore
import LocalAuthentication

public struct PoesisMainView: View {
    public var onNavigateBack: (() -> Void)? = nil

    @ObservedObject private var store = PoesisStore.shared
    @ObservedObject private var settingsService = SettingsService.shared
    @Environment(\.horizontalSizeClass) private var hSizeClass

    @State private var selectedKindFilter: PoesisEntryKind? = nil
    @State private var showDraftsOnly: Bool = false
    @State private var showFavoritesOnly: Bool = false
    @State private var selectedCollectionId: UUID? = nil
    @State private var searchText: String = ""
    @State private var selectedEntryId: UUID? = nil
    @State private var editingEntry: PoesisEntry? = nil
    @State private var autoStartMicOnEditor: Bool = false
    @State private var isPeeking: Bool = false
    @State private var showingNewCollectionAlert = false
    @State private var newCollectionTitle = ""

    public init(onNavigateBack: (() -> Void)? = nil) {
        self.onNavigateBack = onNavigateBack
    }

    private var globalVeil: Bool {
        settingsService.settings.isLoreenVeilActiveForPoesis
    }

    private var filteredEntries: [PoesisEntry] {
        store.entries.filter { entry in
            if let k = selectedKindFilter, entry.entryKind != k { return false }
            if showDraftsOnly && !entry.isDraft { return false }
            if showFavoritesOnly && !entry.isFavorite { return false }
            if let cid = selectedCollectionId, entry.collectionId != cid { return false }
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
        let isWide = hSizeClass == .regular

        Group {
            if isWide {
                // Foldable iPhone Duo / iPad Dual-Pane
                HStack(spacing: 0) {
                    listColumn(isLcars: isLcars, p: p, isWide: true)
                        .frame(width: 340)
                    Divider().background(isLcars ? p.primary.opacity(0.4) : Color.white.opacity(0.1))
                    if let activeId = selectedEntryId, let entry = store.entries.first(where: { $0.id == activeId }) {
                        PoesisFolioReaderView(
                            entry: entry,
                            isPeeking: isPeeking,
                            onEdit: {
                                autoStartMicOnEditor = false
                                editingEntry = entry
                            },
                            onToggleFavorite: { store.toggleFavorite(entry.id) },
                            onToggleVeil: { store.toggleVeiled(entry.id) },
                            onDelete: {
                                store.softDeleteEntry(entry.id)
                                selectedEntryId = nil
                            }
                        )
                    } else {
                        emptyReaderPlaceholder(isLcars: isLcars, p: p)
                    }
                }
            } else {
                // Compact iPhone: Master -> Folio Reader
                if let activeId = selectedEntryId, let entry = store.entries.first(where: { $0.id == activeId }) {
                    PoesisFolioReaderView(
                        entry: entry,
                        isPeeking: isPeeking,
                        onEdit: {
                            autoStartMicOnEditor = false
                            editingEntry = entry
                        },
                        onToggleFavorite: { store.toggleFavorite(entry.id) },
                        onToggleVeil: { store.toggleVeiled(entry.id) },
                        onDelete: {
                            store.softDeleteEntry(entry.id)
                            selectedEntryId = nil
                        },
                        onBack: { selectedEntryId = nil }
                    )
                } else {
                    listColumn(isLcars: isLcars, p: p, isWide: false)
                }
            }
        }
        .background(isLcars ? Color.black.ignoresSafeArea() : Color(hex: "#070B14").ignoresSafeArea())
        .sheet(item: $editingEntry) { entry in
            PoesisEditorSheet(
                entry: entry,
                autoStartDictation: autoStartMicOnEditor,
                onSave: { updated in
                    let saved = store.upsertEntry(updated, immediatePush: true)
                    selectedEntryId = saved.id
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
        .task {
            consumePendingDeepLinks()
            await store.syncWithSupabase(force: false)
        }
        .onChange(of: store.pendingOpenEntryId) { _, _ in
            consumePendingDeepLinks()
        }
        .onChange(of: store.pendingStartDictation) { _, _ in
            consumePendingDeepLinks()
        }
    }

    private func consumePendingDeepLinks() {
        if let openId = store.pendingOpenEntryId {
            selectedEntryId = openId
            store.pendingOpenEntryId = nil
        }
        if store.pendingStartDictation {
            let kind = store.pendingDictationKind
            store.pendingStartDictation = false
            let entry = store.createNewEntry(kind: kind)
            autoStartMicOnEditor = true
            editingEntry = entry
        }
    }

    @ViewBuilder
    private func listColumn(isLcars: Bool, p: LCARSPalette, isWide: Bool) -> some View {
        let accent = isLcars ? p.primary : Color(hex: "#C4B5FD")

        VStack(spacing: 10) {
            // Top Chrome Header
            VStack(alignment: .leading, spacing: 8) {
                HStack(spacing: 10) {
                    if let onNavigateBack {
                        Button {
                            if isLcars { LCARSSoundEngine.shared.play(.back) }
                            onNavigateBack()
                        } label: {
                            if isLcars {
                                Text("BACK")
                                    .font(.lcars(size: 11.5, weight: .bold))
                                    .foregroundColor(p.textOnPill)
                                    .padding(.horizontal, 12)
                                    .padding(.vertical, 6)
                                    .background(
                                        UnevenRoundedRectangle(topLeadingRadius: 14, bottomLeadingRadius: 14, bottomTrailingRadius: 3, topTrailingRadius: 3)
                                            .fill(p.secondary)
                                    )
                            } else {
                                Image(systemName: "chevron.left")
                                    .font(.system(size: 14, weight: .bold))
                                    .foregroundColor(.white)
                                    .frame(width: 32, height: 32)
                                    .background(.ultraThinMaterial, in: Circle())
                            }
                        }
                        .buttonStyle(.plain)
                    }

                    VStack(alignment: .leading, spacing: 1) {
                        Text(isLcars ? "PERSONAL LOG" : "Poesis")
                            .font(isLcars ? .lcars(size: 20, weight: .bold) : .system(size: 22, weight: .bold, design: .serif))
                            .foregroundColor(isLcars ? p.textPrimary : .white)
                        Text(isLcars ? PoesisStardate.displayString(from: Date()) : "Poetry, Prose & Journal")
                            .font(isLcars ? .lcarsNumeric(size: 10.5, weight: .semibold) : .system(size: 11.5))
                            .foregroundColor(isLcars ? p.textMuted : .white.opacity(0.55))
                    }

                    Spacer()

                    if globalVeil || store.entries.contains(where: { $0.isVeiled }) {
                        Button {
                            handlePeekToggle()
                        } label: {
                            Image(systemName: isPeeking ? "eye.fill" : "eye.slash.fill")
                                .font(.system(size: 13, weight: .semibold))
                                .foregroundColor(isPeeking ? .green : accent)
                                .frame(width: 32, height: 32)
                                .background(Color.white.opacity(0.08), in: Circle())
                        }
                        .buttonStyle(.plain)
                    }

                    Button {
                        if isLcars { LCARSSoundEngine.shared.play(.confirm) }
                        let entry = store.createNewEntry(kind: selectedKindFilter ?? .poem, collectionId: selectedCollectionId)
                        autoStartMicOnEditor = true
                        editingEntry = entry
                    } label: {
                        Image(systemName: "mic.fill")
                            .font(.system(size: 13, weight: .bold))
                            .foregroundColor(isLcars ? p.textOnPill : .black)
                            .frame(width: 32, height: 32)
                            .background(isLcars ? p.tertiary : accent, in: Circle())
                    }
                    .buttonStyle(.plain)

                    Button {
                        if isLcars { LCARSSoundEngine.shared.play(.confirm) }
                        let entry = store.createNewEntry(kind: selectedKindFilter ?? .poem, collectionId: selectedCollectionId)
                        autoStartMicOnEditor = false
                        editingEntry = entry
                    } label: {
                        Image(systemName: "plus")
                            .font(.system(size: 14, weight: .bold))
                            .foregroundColor(isLcars ? p.textOnPill : .black)
                            .frame(width: 32, height: 32)
                            .background(isLcars ? p.primary : Color.white, in: Circle())
                    }
                    .buttonStyle(.plain)
                }

                if isLcars {
                    LCARSSegmentedRule(palette: p, label: "PERSONAL LOG // FOLIO")
                }

                // Search bar
                HStack(spacing: 6) {
                    Image(systemName: "magnifyingglass")
                        .font(.system(size: 12))
                        .foregroundColor(.white.opacity(0.45))
                    TextField(isLcars ? "SEARCH LOGS..." : "Search poems, prose, tags…", text: $searchText)
                        .font(.system(size: 13))
                        .foregroundColor(.white)
                    if !searchText.isEmpty {
                        Button { searchText = "" } label: {
                            Image(systemName: "xmark.circle.fill")
                                .font(.system(size: 12))
                                .foregroundColor(.white.opacity(0.45))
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

                // Kind & Status Filter Chips
                ScrollView(.horizontal, showsIndicators: false) {
                    HStack(spacing: 6) {
                        filterChip("All", lcarsLabel: "ALL", isActive: selectedKindFilter == nil && !showDraftsOnly && !showFavoritesOnly, isLcars: isLcars, p: p) {
                            selectedKindFilter = nil; showDraftsOnly = false; showFavoritesOnly = false
                        }
                        ForEach(PoesisEntryKind.allCases) { kind in
                            filterChip(kind.displayName, lcarsLabel: kind.lcarsLabel, isActive: selectedKindFilter == kind, isLcars: isLcars, p: p) {
                                selectedKindFilter = (selectedKindFilter == kind) ? nil : kind
                            }
                        }
                        filterChip("Favorites", lcarsLabel: "FAV", isActive: showFavoritesOnly, isLcars: isLcars, p: p) {
                            showFavoritesOnly.toggle()
                        }
                        filterChip("Drafts (\(store.drafts.count))", lcarsLabel: "DRAFTS \(store.drafts.count)", isActive: showDraftsOnly, isLcars: isLcars, p: p) {
                            showDraftsOnly.toggle()
                        }
                        Button {
                            showingNewCollectionAlert = true
                        } label: {
                            Image(systemName: "folder.badge.plus")
                                .font(.system(size: 12))
                                .foregroundColor(accent)
                                .padding(.horizontal, 9)
                                .padding(.vertical, 5)
                                .background(Color.white.opacity(0.06), in: Capsule())
                        }
                        .buttonStyle(.plain)
                    }
                }

                // Collections Strip
                if !store.collections.isEmpty {
                    ScrollView(.horizontal, showsIndicators: false) {
                        HStack(spacing: 6) {
                            ForEach(store.collections) { col in
                                let active = selectedCollectionId == col.id
                                Button {
                                    selectedCollectionId = active ? nil : col.id
                                } label: {
                                    HStack(spacing: 4) {
                                        Circle().fill(Color(hex: col.colorHex)).frame(width: 7, height: 7)
                                        Text(col.title)
                                            .font(.system(size: 11, weight: .semibold))
                                            .foregroundColor(active ? .black : .white.opacity(0.8))
                                    }
                                    .padding(.horizontal, 9)
                                    .padding(.vertical, 4)
                                    .background(active ? Color(hex: col.colorHex) : Color.white.opacity(0.07), in: Capsule())
                                }
                                .buttonStyle(.plain)
                            }
                        }
                    }
                }
            }
            .padding(.horizontal, 16)
            .padding(.top, 12)

            // Entry List
            ScrollView(showsIndicators: false) {
                LazyVStack(spacing: 10) {
                    if filteredEntries.isEmpty {
                        VStack(spacing: 12) {
                            Image(systemName: "text.book.closed")
                                .font(.system(size: 36))
                                .foregroundColor(accent.opacity(0.55))
                            Text(isLcars ? "ARCHIVE EMPTY" : "No entries yet")
                                .font(isLcars ? .lcars(size: 15, weight: .bold) : .system(size: 16, weight: .bold, design: .serif))
                                .foregroundColor(.white)
                            Text("Tap + to write or 🎤 to dictate in Romanian or English.")
                                .font(.system(size: 12))
                                .foregroundColor(.white.opacity(0.55))
                                .multilineTextAlignment(.center)
                        }
                        .padding(.vertical, 50)
                    } else {
                        ForEach(filteredEntries) { entry in
                            entryRow(entry, isLcars: isLcars, p: p, isSelected: isWide && selectedEntryId == entry.id)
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

    @ViewBuilder
    private func entryRow(_ entry: PoesisEntry, isLcars: Bool, p: LCARSPalette, isSelected: Bool) -> some View {
        let veiled = (globalVeil || entry.isVeiled) && !isPeeking
        let accent = isLcars ? p.primary : Color(hex: entry.mood?.accentHex ?? entry.style.paper.accentHex)

        Button {
            if isLcars { LCARSSoundEngine.shared.play(.tap) }
            selectedEntryId = entry.id
        } label: {
            VStack(alignment: .leading, spacing: 6) {
                HStack(spacing: 6) {
                    Text(isLcars ? entry.entryKind.lcarsLabel : entry.entryKind.displayName)
                        .font(isLcars ? .lcars(size: 9.5, weight: .bold) : .system(size: 9.5, weight: .bold))
                        .foregroundColor(isLcars ? p.textOnPill : accent)
                        .padding(.horizontal, 6)
                        .padding(.vertical, 2)
                        .background(isLcars ? p.secondary : accent.opacity(0.18), in: Capsule())

                    if entry.isPinned {
                        Image(systemName: "pin.fill").font(.system(size: 9.5)).foregroundColor(.orange)
                    }
                    if entry.isFavorite {
                        Image(systemName: "heart.fill").font(.system(size: 9.5)).foregroundColor(.pink)
                    }
                    if veiled {
                        Image(systemName: "eye.slash.fill").font(.system(size: 9.5)).foregroundColor(accent)
                    }
                    if entry.isDraft {
                        Text("DRAFT").font(.system(size: 8.5, weight: .black)).foregroundColor(.orange)
                    }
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
        }
        .buttonStyle(.plain)
        .contextMenu {
            Button { store.togglePinned(entry.id) } label: {
                Label(entry.isPinned ? "Unpin" : "Pin", systemImage: entry.isPinned ? "pin.slash" : "pin")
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
            Button(role: .destructive) { store.softDeleteEntry(entry.id) } label: {
                Label("Delete", systemImage: "trash")
            }
        }
    }

    private func filterChip(_ title: String, lcarsLabel: String, isActive: Bool, isLcars: Bool, p: LCARSPalette, action: @escaping () -> Void) -> some View {
        Button {
            if isLcars { LCARSSoundEngine.shared.play(.tab) }
            action()
        } label: {
            Text(isLcars ? lcarsLabel : title)
                .font(isLcars ? .lcars(size: 11, weight: .bold) : .system(size: 11.5, weight: .semibold))
                .foregroundColor(isActive ? (isLcars ? p.textOnPill : .black) : .white.opacity(0.75))
                .padding(.horizontal, 10)
                .padding(.vertical, 5)
                .background(isActive ? (isLcars ? p.primary : Color(hex: "#C4B5FD")) : Color.white.opacity(0.08), in: Capsule())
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
}
