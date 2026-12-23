import SwiftUI
import DailyCore
import LocalAuthentication

public struct PoesisMainView: View {
    public var onNavigateBack: (() -> Void)? = nil

    @ObservedObject private var store = PoesisStore.shared
    @ObservedObject private var settingsService = SettingsService.shared

    @State private var selectedKindFilter: PoesisEntryKind? = nil
    @State private var showDraftsOnly: Bool = false
    @State private var showFavoritesOnly: Bool = false
    @State private var selectedCollectionId: UUID? = nil
    @State private var searchText: String = ""
    @State private var selectedEntryId: UUID? = nil
    @State private var editingEntry: PoesisEntry? = nil
    @State private var autoStartMicOnEditor: Bool = false
    @State private var isPeeking: Bool = false
    @State private var isZenMode: Bool = false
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

        HStack(spacing: 0) {
            if !isZenMode {
                listColumn(isLcars: isLcars, p: p)
                    .frame(width: 320)
                Divider().background(isLcars ? p.primary.opacity(0.4) : Color.white.opacity(0.1))
            }

            if let activeId = selectedEntryId ?? store.entries.first?.id,
               let entry = store.entries.first(where: { $0.id == activeId }) {
                PoesisFolioReaderView(
                    entry: entry,
                    isPeeking: isPeeking,
                    isZenMode: isZenMode,
                    onToggleZen: { withAnimation(.spring(response: 0.3, dampingFraction: 0.85)) { isZenMode.toggle() } },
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
        }
        .background(isLcars ? Color.black : Color(hex: "#070B14"))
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
        .onChange(of: store.pendingOpenEntryId) { _, _ in consumePendingDeepLinks() }
        .onChange(of: store.pendingStartDictation) { _, _ in consumePendingDeepLinks() }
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
    private func listColumn(isLcars: Bool, p: LCARSPalette) -> some View {
        let accent = isLcars ? p.primary : Color(hex: "#C4B5FD")
        VStack(spacing: 10) {
            VStack(alignment: .leading, spacing: 8) {
                HStack(spacing: 8) {
                    VStack(alignment: .leading, spacing: 1) {
                        Text(isLcars ? "PERSONAL LOG" : "Poesis")
                            .font(isLcars ? .lcars(size: 20, weight: .bold) : .system(size: 21, weight: .bold, design: .serif))
                            .foregroundColor(isLcars ? p.textPrimary : .white)
                        Text(isLcars ? PoesisStardate.displayString(from: Date()) : "Poetry, Prose & Journal")
                            .font(isLcars ? .lcarsNumeric(size: 10, weight: .semibold) : .system(size: 11))
                            .foregroundColor(isLcars ? p.textMuted : .white.opacity(0.55))
                    }
                    Spacer()
                    if globalVeil || store.entries.contains(where: { $0.isVeiled }) {
                        Button {
                            handlePeekToggle()
                        } label: {
                            Image(systemName: isPeeking ? "eye.fill" : "eye.slash.fill")
                                .font(.system(size: 12.5))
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
                            .font(.system(size: 12.5))
                            .foregroundColor(.white.opacity(0.7))
                            .frame(width: 28, height: 28)
                            .background(Color.white.opacity(0.08), in: Circle())
                    }
                    .buttonStyle(.plain)

                    Button {
                        let entry = store.createNewEntry(kind: selectedKindFilter ?? .poem, collectionId: selectedCollectionId)
                        autoStartMicOnEditor = true
                        editingEntry = entry
                    } label: {
                        Image(systemName: "mic.fill")
                            .font(.system(size: 12, weight: .bold))
                            .foregroundColor(isLcars ? p.textOnPill : .black)
                            .frame(width: 28, height: 28)
                            .background(isLcars ? p.tertiary : accent, in: Circle())
                    }
                    .buttonStyle(.plain)

                    Button {
                        let entry = store.createNewEntry(kind: selectedKindFilter ?? .poem, collectionId: selectedCollectionId)
                        autoStartMicOnEditor = false
                        editingEntry = entry
                    } label: {
                        Image(systemName: "plus")
                            .font(.system(size: 13, weight: .bold))
                            .foregroundColor(isLcars ? p.textOnPill : .black)
                            .frame(width: 28, height: 28)
                            .background(isLcars ? p.primary : Color.white, in: Circle())
                    }
                    .buttonStyle(.plain)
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
                        filterChip("All", lcarsLabel: "ALL", isActive: selectedKindFilter == nil && !showDraftsOnly && !showFavoritesOnly, isLcars: isLcars, p: p) {
                            selectedKindFilter = nil; showDraftsOnly = false; showFavoritesOnly = false
                        }
                        ForEach(PoesisEntryKind.allCases) { kind in
                            filterChip(kind.displayName, lcarsLabel: kind.lcarsLabel, isActive: selectedKindFilter == kind, isLcars: isLcars, p: p) {
                                selectedKindFilter = (selectedKindFilter == kind) ? nil : kind
                            }
                        }
                        filterChip("Drafts", lcarsLabel: "DRAFTS", isActive: showDraftsOnly, isLcars: isLcars, p: p) {
                            showDraftsOnly.toggle()
                        }
                        Button { showingNewCollectionAlert = true } label: {
                            Image(systemName: "folder.badge.plus").font(.system(size: 11)).foregroundColor(accent)
                                .padding(.horizontal, 8).padding(.vertical, 4).background(Color.white.opacity(0.06), in: Capsule())
                        }
                        .buttonStyle(.plain)
                    }
                }
            }
            .padding(14)

            ScrollView(showsIndicators: false) {
                LazyVStack(spacing: 8) {
                    ForEach(filteredEntries) { entry in
                        let veiled = (globalVeil || entry.isVeiled) && !isPeeking
                        let isSelected = (selectedEntryId ?? store.entries.first?.id) == entry.id
                        Button {
                            selectedEntryId = entry.id
                        } label: {
                            VStack(alignment: .leading, spacing: 5) {
                                HStack {
                                    Text(isLcars ? entry.entryKind.lcarsLabel : entry.entryKind.displayName)
                                        .font(.system(size: 9.5, weight: .bold))
                                        .foregroundColor(isLcars ? p.textOnPill : accent)
                                        .padding(.horizontal, 6).padding(.vertical, 2)
                                        .background(isLcars ? p.secondary : accent.opacity(0.18), in: Capsule())
                                    if entry.isDraft { Text("DRAFT").font(.system(size: 8.5, weight: .black)).foregroundColor(.orange) }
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
                            }
                            .padding(11)
                            .frame(maxWidth: .infinity, alignment: .leading)
                            .background(
                                RoundedRectangle(cornerRadius: isLcars ? 8 : 12)
                                    .fill(isSelected ? (isLcars ? p.surfaceElevated : accent.opacity(0.18)) : (isLcars ? p.surface : Color.white.opacity(0.04)))
                            )
                        }
                        .buttonStyle(.plain)
                    }
                }
                .padding(.horizontal, 12)
                .padding(.bottom, 20)
            }
        }
    }

    private func filterChip(_ title: String, lcarsLabel: String, isActive: Bool, isLcars: Bool, p: LCARSPalette, action: @escaping () -> Void) -> some View {
        Button(action: action) {
            Text(isLcars ? lcarsLabel : title)
                .font(isLcars ? .lcars(size: 10.5, weight: .bold) : .system(size: 11, weight: .semibold))
                .foregroundColor(isActive ? (isLcars ? p.textOnPill : .black) : .white.opacity(0.75))
                .padding(.horizontal, 9).padding(.vertical, 4)
                .background(isActive ? (isLcars ? p.primary : Color(hex: "#C4B5FD")) : Color.white.opacity(0.08), in: Capsule())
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
}
