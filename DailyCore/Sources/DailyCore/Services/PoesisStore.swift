import Foundation
import Combine
import Supabase
#if canImport(WidgetKit)
import WidgetKit
#endif

/// Local-first, Lean-Egress store for **Poesis (`PERSONAL LOG // FOLIO`)**.
///
/// Egress & Performance Invariants:
/// - ZERO `supabase_realtime` subscriptions.
/// - ZERO startup network calls (delta sync runs strictly on-demand when opening Poesis or pulling to refresh).
/// - Watermark delta pull (`updated_at > lastWatermark`) with 3-minute cooldown.
/// - All writes use `returning: .minimal` with 1.5s debounce during typing.
/// - Full poem archive lives in `poesis_cache_v1.json` inside the App Group container (never bloating `UserDefaults`).
/// - Only `<3 KB` `PoesisWidgetSnapshot` is written to `GroupDefaults` for Dashboard Cards & WidgetKit.
@MainActor
public final class PoesisStore: ObservableObject {
    public static let shared = PoesisStore()
    public static let widgetKind = "com.intellidream.daily.PoesisWidget"

    // MARK: - Published State
    @Published public private(set) var allCollections: [PoesisCollection] = []
    @Published public private(set) var allEntries: [PoesisEntry] = []
    @Published public private(set) var isSyncing: Bool = false
    @Published public private(set) var lastSyncError: String? = nil
    @Published public var pendingOpenEntryId: UUID? = nil
    @Published public var pendingStartDictation: Bool = false
    @Published public var pendingDictationKind: PoesisEntryKind = .poem

    // MARK: - Active Computed Collections
    public var collections: [PoesisCollection] {
        allCollections
            .filter { !$0.isDeleted }
            .sorted {
                if $0.sortOrder != $1.sortOrder { return $0.sortOrder < $1.sortOrder }
                return $0.title.localizedCaseInsensitiveCompare($1.title) == .orderedAscending
            }
    }

    public var entries: [PoesisEntry] {
        allEntries
            .filter { !$0.isDeleted }
            .sorted { a, b in
                if a.isPinned != b.isPinned { return a.isPinned && !b.isPinned }
                switch (a.sortOrder, b.sortOrder) {
                case let (sa?, sb?):
                    if sa != sb { return sa < sb }
                case (_?, nil):
                    return true
                case (nil, _?):
                    return false
                case (nil, nil):
                    break
                }
                return a.writtenAt > b.writtenAt
            }
    }

    public var drafts: [PoesisEntry] {
        entries.filter { $0.isDraft }
    }

    public var favorites: [PoesisEntry] {
        entries.filter { $0.isFavorite }
    }

    public var trashedEntries: [PoesisEntry] {
        allEntries
            .filter { $0.isDeleted }
            .sorted { $0.updatedAt > $1.updatedAt }
    }

    // MARK: - Persistence & Sync Tracking
    private struct CacheEnvelope: Codable {
        var collections: [PoesisCollection]
        var entries: [PoesisEntry]
        var dirtyCollectionIds: Set<UUID>
        var dirtyEntryIds: Set<UUID>
        var pendingHardDeleteEntryIds: Set<UUID>?
        var collectionsWatermark: Date?
        var entriesWatermark: Date?
    }

    private var dirtyCollectionIds: Set<UUID> = []
    private var dirtyEntryIds: Set<UUID> = []
    private var pendingHardDeleteEntryIds: Set<UUID> = []
    private var collectionsWatermark: Date? = nil
    private var entriesWatermark: Date? = nil
    private var lastSyncAttemptAt: Date = .distantPast
    private let syncCooldownSeconds: TimeInterval = 180.0
    private var pushDebounceTask: Task<Void, Never>? = nil

    private var cacheFileURL: URL {
        let fm = FileManager.default
        if let container = fm.containerURL(forSecurityApplicationGroupIdentifier: GroupDefaults.suiteName) {
            let dir = container.appendingPathComponent("Poesis", isDirectory: true)
            try? fm.createDirectory(at: dir, withIntermediateDirectories: true)
            return dir.appendingPathComponent("poesis_cache_v1.json")
        }
        let appSupport = fm.urls(for: .applicationSupportDirectory, in: .userDomainMask).first
            ?? fm.temporaryDirectory
        let dir = appSupport.appendingPathComponent("DailyPoesis", isDirectory: true)
        try? fm.createDirectory(at: dir, withIntermediateDirectories: true)
        return dir.appendingPathComponent("poesis_cache_v1.json")
    }

    private init() {
        loadFromDisk()
        publishWidgetSnapshot()
    }

    // MARK: - Local Disk Persistence (Never bloating UserDefaults)

    private func loadFromDisk() {
        let url = cacheFileURL
        guard FileManager.default.fileExists(atPath: url.path),
              let data = try? Data(contentsOf: url),
              let env = try? Self.makeDecoder().decode(CacheEnvelope.self, from: data) else {
            return
        }
        self.allCollections = env.collections
        self.allEntries = env.entries
        self.dirtyCollectionIds = env.dirtyCollectionIds
        self.dirtyEntryIds = env.dirtyEntryIds
        self.pendingHardDeleteEntryIds = env.pendingHardDeleteEntryIds ?? []
        self.collectionsWatermark = env.collectionsWatermark
        self.entriesWatermark = env.entriesWatermark
    }

    private func persistToDisk(reloadWidgets: Bool = true) {
        let env = CacheEnvelope(
            collections: allCollections,
            entries: allEntries,
            dirtyCollectionIds: dirtyCollectionIds,
            dirtyEntryIds: dirtyEntryIds,
            pendingHardDeleteEntryIds: pendingHardDeleteEntryIds,
            collectionsWatermark: collectionsWatermark,
            entriesWatermark: entriesWatermark
        )
        if let data = try? Self.makeEncoder().encode(env) {
            try? data.write(to: cacheFileURL, options: [.atomic])
        }
        if reloadWidgets {
            publishWidgetSnapshot()
        }
    }

    private func publishWidgetSnapshot() {
        let active = entries
        let snapshot = PoesisWidgetSnapshot(
            totalEntries: active.count,
            draftCount: active.filter { $0.isDraft }.count,
            latestEntries: active.prefix(4).map { PoesisWidgetEntryPreview(from: $0) },
            updatedAt: Date()
        )
        snapshot.save()
        #if canImport(WidgetKit)
        WidgetCenter.shared.reloadTimelines(ofKind: Self.widgetKind)
        #endif
    }

    private var currentUserUUID: UUID? {
        AuthService.shared.currentUser.flatMap { UUID(uuidString: $0.id) }
    }

    // MARK: - CRUD Operations (Local-First + 1.5s Debounced Push)

    @discardableResult
    public func createCollection(
        title: String,
        description: String = "",
        icon: String = "book.closed",
        colorHex: String = "#A78BFA"
    ) -> PoesisCollection {
        let now = Date()
        let col = PoesisCollection(
            userId: currentUserUUID,
            title: title.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty ? "New Folio" : title.trimmingCharacters(in: .whitespacesAndNewlines),
            description: description,
            icon: icon,
            colorHex: colorHex,
            sortOrder: (collections.map(\.sortOrder).max() ?? -1) + 1,
            createdAt: now,
            updatedAt: now
        )
        allCollections.append(col)
        dirtyCollectionIds.insert(col.id)
        persistToDisk(reloadWidgets: false)
        schedulePush()
        return col
    }

    public func deleteCollection(_ id: UUID) {
        guard let idx = allCollections.firstIndex(where: { $0.id == id }) else { return }
        allCollections[idx].isDeleted = true
        allCollections[idx].updatedAt = Date()
        dirtyCollectionIds.insert(id)
        for i in allEntries.indices where allEntries[i].collectionId == id {
            allEntries[i].collectionId = nil
            allEntries[i].updatedAt = Date()
            dirtyEntryIds.insert(allEntries[i].id)
        }
        persistToDisk(reloadWidgets: false)
        schedulePush()
    }

    @discardableResult
    public func upsertEntry(_ entry: PoesisEntry, immediatePush: Bool = false) -> PoesisEntry {
        var normalized = entry
        normalized.userId = normalized.userId ?? currentUserUUID
        normalized.updatedAt = Date()
        normalized.recomputeDerivedFields()

        if let idx = allEntries.firstIndex(where: { $0.id == normalized.id }) {
            if normalized.sortOrder == nil {
                normalized.sortOrder = allEntries[idx].sortOrder
            }
            allEntries[idx] = normalized
        } else {
            if normalized.sortOrder == nil {
                let minOrder = allEntries.filter { !$0.isDeleted }.compactMap(\.sortOrder).min()
                if let minOrder {
                    normalized.sortOrder = minOrder - 1000.0
                }
            }
            allEntries.append(normalized)
        }
        dirtyEntryIds.insert(normalized.id)
        persistToDisk(reloadWidgets: true)
        schedulePush(delaySeconds: immediatePush ? 0.15 : 1.5)
        return normalized
    }

    /// Creates a fresh in-memory entry WITHOUT inserting into `allEntries`, disk, or Supabase.
    public func makeUnsavedEntry(
        kind: PoesisEntryKind = .poem,
        collectionId: UUID? = nil,
        language: PoesisLanguage? = nil,
        includeContextStamp: Bool = true
    ) -> PoesisEntry {
        let now = Date()
        let lang = language ?? (Locale.preferredLanguages.first?.lowercased().hasPrefix("ro") == true ? .ro : .en)
        return PoesisEntry(
            userId: currentUserUUID,
            collectionId: collectionId,
            entryKind: kind,
            language: lang,
            style: PoesisStyle.defaultFor(kind: kind),
            contextMeta: includeContextStamp ? captureLocalContextStamp(at: now) : nil,
            isDraft: false,
            writtenAt: now,
            createdAt: now,
            updatedAt: now
        )
    }

    /// Persistent cross-device fractional reordering. Rebalances only if adjacent gap collapses.
    public func reorderEntry(visibleIds: [UUID], movedId: UUID, toIndex: Int) {
        let currentActive = entries
        guard !currentActive.isEmpty else { return }

        // Seed sortOrder once if any active entry lacks it
        if currentActive.contains(where: { $0.sortOrder == nil }) {
            for (rankIdx, item) in currentActive.enumerated() {
                if let idx = allEntries.firstIndex(where: { $0.id == item.id }) {
                    allEntries[idx].sortOrder = Double((rankIdx + 1) * 1000)
                    allEntries[idx].updatedAt = Date()
                    dirtyEntryIds.insert(item.id)
                }
            }
        }

        var remaining = visibleIds.filter { $0 != movedId }
        let clampedIndex = max(0, min(toIndex, remaining.count))
        let prevOrder = clampedIndex > 0
            ? allEntries.first(where: { $0.id == remaining[clampedIndex - 1] })?.sortOrder
            : nil
        let nextOrder = clampedIndex < remaining.count
            ? allEntries.first(where: { $0.id == remaining[clampedIndex] })?.sortOrder
            : nil

        let needsRebalance: Bool = {
            if let p = prevOrder, let n = nextOrder { return (n - p) <= 0.0001 }
            return false
        }()

        if needsRebalance {
            remaining.insert(movedId, at: clampedIndex)
            let base = (remaining.compactMap { id in allEntries.first(where: { $0.id == id })?.sortOrder }.min()) ?? 1000.0
            for (offset, id) in remaining.enumerated() {
                if let idx = allEntries.firstIndex(where: { $0.id == id }) {
                    allEntries[idx].sortOrder = base + Double(offset) * 1000.0
                    allEntries[idx].updatedAt = Date()
                    dirtyEntryIds.insert(id)
                }
            }
        } else {
            let newOrder: Double
            switch (prevOrder, nextOrder) {
            case let (p?, n?): newOrder = (p + n) / 2.0
            case (nil, let n?): newOrder = n - 1000.0
            case (let p?, nil): newOrder = p + 1000.0
            case (nil, nil): newOrder = 1000.0
            }
            if let idx = allEntries.firstIndex(where: { $0.id == movedId }) {
                allEntries[idx].sortOrder = newOrder
                allEntries[idx].updatedAt = Date()
                dirtyEntryIds.insert(movedId)
            }
        }

        persistToDisk(reloadWidgets: true)
        schedulePush(delaySeconds: 0.4)
    }

    @discardableResult
    public func createNewEntry(
        kind: PoesisEntryKind = .poem,
        collectionId: UUID? = nil,
        language: PoesisLanguage? = nil,
        includeContextStamp: Bool = true
    ) -> PoesisEntry {
        let now = Date()
        let lang = language ?? (Locale.preferredLanguages.first?.lowercased().hasPrefix("ro") == true ? .ro : .en)
        let entry = PoesisEntry(
            userId: currentUserUUID,
            collectionId: collectionId,
            entryKind: kind,
            language: lang,
            style: PoesisStyle.defaultFor(kind: kind),
            contextMeta: includeContextStamp ? captureLocalContextStamp(at: now) : nil,
            isDraft: false,
            writtenAt: now,
            createdAt: now,
            updatedAt: now
        )
        return upsertEntry(entry, immediatePush: false)
    }

    public func toggleFavorite(_ id: UUID) {
        guard let idx = allEntries.firstIndex(where: { $0.id == id }) else { return }
        allEntries[idx].isFavorite.toggle()
        allEntries[idx].updatedAt = Date()
        dirtyEntryIds.insert(id)
        persistToDisk()
        schedulePush()
    }

    public func togglePinned(_ id: UUID) {
        guard let idx = allEntries.firstIndex(where: { $0.id == id }) else { return }
        allEntries[idx].isPinned.toggle()
        allEntries[idx].updatedAt = Date()
        dirtyEntryIds.insert(id)
        persistToDisk()
        schedulePush()
    }

    public func toggleVeiled(_ id: UUID) {
        guard let idx = allEntries.firstIndex(where: { $0.id == id }) else { return }
        allEntries[idx].isVeiled.toggle()
        allEntries[idx].updatedAt = Date()
        dirtyEntryIds.insert(id)
        persistToDisk()
        schedulePush()
    }

    public func softDeleteEntry(_ id: UUID) {
        guard let idx = allEntries.firstIndex(where: { $0.id == id }) else { return }
        allEntries[idx].isDeleted = true
        allEntries[idx].isPinned = false
        allEntries[idx].updatedAt = Date()
        dirtyEntryIds.insert(id)
        persistToDisk()
        schedulePush(delaySeconds: 0.4)
    }

    public func restoreEntry(_ id: UUID) {
        guard let idx = allEntries.firstIndex(where: { $0.id == id }) else { return }
        allEntries[idx].isDeleted = false
        allEntries[idx].updatedAt = Date()
        dirtyEntryIds.insert(id)
        persistToDisk()
        schedulePush(delaySeconds: 0.4)
    }

    public func permanentlyDeleteEntry(_ id: UUID) {
        allEntries.removeAll { $0.id == id }
        dirtyEntryIds.remove(id)
        pendingHardDeleteEntryIds.insert(id)
        persistToDisk()
        Task { [weak self] in
            await self?.flushHardDeletes()
        }
    }

    public func emptyTrash() {
        let trashedIds = allEntries.filter { $0.isDeleted }.map(\.id)
        guard !trashedIds.isEmpty else { return }
        allEntries.removeAll { $0.isDeleted }
        for id in trashedIds {
            dirtyEntryIds.remove(id)
            pendingHardDeleteEntryIds.insert(id)
        }
        persistToDisk()
        Task { [weak self] in
            await self?.flushHardDeletes(preferBulkTrashDelete: true)
        }
    }

    private func flushHardDeletes(preferBulkTrashDelete: Bool = false) async {
        guard SettingsService.shared.settings.cloudSyncEnabled else { return }
        guard let userId = currentUserUUID else { return }
        let client = SupabaseService.shared.client

        if preferBulkTrashDelete {
            do {
                try await client
                    .from("poesis_entries")
                    .delete(returning: .minimal)
                    .eq("user_id", value: userId.uuidString)
                    .eq("is_deleted", value: true)
                    .execute()
            } catch {
                lastSyncError = error.localizedDescription
            }
        }

        let ids = Array(pendingHardDeleteEntryIds)
        for id in ids {
            do {
                try await client
                    .from("poesis_entries")
                    .delete(returning: .minimal)
                    .eq("id", value: id.uuidString)
                    .eq("user_id", value: userId.uuidString)
                    .execute()
                pendingHardDeleteEntryIds.remove(id)
            } catch {
                lastSyncError = error.localizedDescription
            }
        }
        persistToDisk(reloadWidgets: false)
    }

    // MARK: - Local Context Stamp (Zero Network Requests)

    public func captureLocalContextStamp(at date: Date = Date()) -> PoesisContextMeta {
        let weatherService = WeatherService.shared
        let locationName = weatherService.currentLocationName
        let loc = (locationName.isEmpty || locationName == "Detecting...") ? nil : locationName
        let weatherDesc = weatherService.currentWeather?.weather.first?.description.capitalized
        let tempC = weatherService.currentWeather?.main.temp

        let moon = AstronomyService.shared.moonPhase(at: date).quarter.displayName

        let health = HealthDataService.shared
        let stressLabel: String? = health.currentStressScore > 0
            ? health.currentStressLevel.rawValue
            : nil

        return PoesisContextMeta(
            location: loc,
            weather: weatherDesc,
            temperatureC: tempC,
            moonPhase: moon,
            stressLabel: stressLabel,
            stardate: PoesisStardate.format(from: date)
        )
    }

    // MARK: - Cross-Module Bridges (TagDoS & Prism)

    @discardableResult
    public func promoteTagdosNote(_ note: TagDoQuickNote, kind: PoesisEntryKind = .journal) -> PoesisEntry {
        let now = Date()
        let entry = PoesisEntry(
            userId: currentUserUUID,
            entryKind: kind,
            title: note.title,
            body: note.content,
            tags: note.tags,
            style: PoesisStyle.defaultFor(kind: kind),
            contextMeta: captureLocalContextStamp(at: now),
            sourceTagdosNoteId: note.id,
            writtenAt: now,
            createdAt: now,
            updatedAt: now
        )
        return upsertEntry(entry, immediatePush: true)
    }

    @discardableResult
    public func createFromPrismQuote(_ clip: PrismClip) -> PoesisEntry {
        let now = Date()
        let quoteText = clip.contentText.trimmingCharacters(in: .whitespacesAndNewlines)
        let epigraph = quoteText.isEmpty ? clip.title : "“\(quoteText)” — \(clip.domain)"
        let entry = PoesisEntry(
            userId: currentUserUUID,
            entryKind: .journal,
            title: clip.title.isEmpty ? "Reflection on \(clip.domain)" : clip.title,
            subtitle: epigraph,
            body: clip.userNote,
            tags: Array(Set(clip.tags + ["prism"])),
            style: PoesisStyle.defaultFor(kind: .journal),
            contextMeta: captureLocalContextStamp(at: now),
            sourcePrismClipId: clip.id,
            writtenAt: now,
            createdAt: now,
            updatedAt: now
        )
        return upsertEntry(entry, immediatePush: true)
    }

    public func sendToTagdosQuickNote(_ entry: PoesisEntry) {
        let content = entry.subtitle.isEmpty
            ? entry.body
            : "\(entry.subtitle)\n\n\(entry.body)"
        let tags = Array(Set(entry.tags + ["poesis"]))
        _ = TagdosStore.shared.createQuickNote(
            title: entry.displayTitle,
            content: content,
            tags: tags
        )
    }

    public func sendLineToTagdosStream(_ text: String, streamIndex: Int = 0) {
        let trimmed = text.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty else { return }
        let tagdos = TagdosStore.shared
        guard let stream = tagdos.streams.indices.contains(streamIndex) ? tagdos.streams[streamIndex] : tagdos.streams.first else {
            return
        }
        let targetCluster = max(0, stream.clusters.count - 1)
        let label = trimmed.count > 24 ? String(trimmed.prefix(24)) : trimmed
        tagdos.addPill(streamId: stream.id, clusterIndex: targetCluster, text: label)
    }

    // MARK: - On-Demand Delta Sync (`updated_at > watermark`, `returning: .minimal`)

    public func flushPendingPushes() async {
        pushDebounceTask?.cancel()
        pushDebounceTask = nil
        await pushDirtyRecords()
    }

    private func schedulePush(delaySeconds: TimeInterval = 1.5) {
        pushDebounceTask?.cancel()
        pushDebounceTask = Task { [weak self] in
            try? await Task.sleep(nanoseconds: UInt64(delaySeconds * 1_000_000_000))
            guard !Task.isCancelled else { return }
            await self?.pushDirtyRecords()
        }
    }

    public func syncWithSupabase(force: Bool = false) async {
        guard !isSyncing else { return }
        guard SettingsService.shared.settings.cloudSyncEnabled else { return }
        guard let userId = currentUserUUID else { return }
        if !force && Date().timeIntervalSince(lastSyncAttemptAt) < syncCooldownSeconds {
            return
        }

        isSyncing = true
        lastSyncError = nil
        lastSyncAttemptAt = Date()
        defer { isSyncing = false }

        // Push local dirty records first (`returning: .minimal`)
        await pushDirtyRecords()
        await flushHardDeletes()

        let client = SupabaseService.shared.client
        let decoder = Self.makeDecoder()
        let iso = Self.makeISOFormatter()

        // 1. Delta pull collections
        do {
            var q = client
                .from("poesis_collections")
                .select()
                .eq("user_id", value: userId.uuidString)
            if let wm = collectionsWatermark, !force {
                q = q.gt("updated_at", value: iso.string(from: wm))
            }
            let resp = try await q.order("updated_at", ascending: true).execute()
            let remoteCols = try decoder.decode([PoesisCollection].self, from: resp.data)
            if !remoteCols.isEmpty {
                var maxDate = collectionsWatermark ?? .distantPast
                for rc in remoteCols {
                    if rc.updatedAt > maxDate { maxDate = rc.updatedAt }
                    if dirtyCollectionIds.contains(rc.id) { continue }
                    if let idx = allCollections.firstIndex(where: { $0.id == rc.id }) {
                        allCollections[idx] = rc
                    } else {
                        allCollections.append(rc)
                    }
                }
                collectionsWatermark = maxDate
            }
        } catch {
            lastSyncError = error.localizedDescription
        }

        // 2. Delta pull entries
        do {
            var q = client
                .from("poesis_entries")
                .select()
                .eq("user_id", value: userId.uuidString)
            if let wm = entriesWatermark, !force {
                q = q.gt("updated_at", value: iso.string(from: wm))
            }
            let resp = try await q.order("updated_at", ascending: true).execute()
            let remoteEntries = try decoder.decode([PoesisEntry].self, from: resp.data)
            if !remoteEntries.isEmpty {
                var maxDate = entriesWatermark ?? .distantPast
                for re in remoteEntries {
                    if re.updatedAt > maxDate { maxDate = re.updatedAt }
                    if dirtyEntryIds.contains(re.id) || pendingHardDeleteEntryIds.contains(re.id) { continue }
                    if let idx = allEntries.firstIndex(where: { $0.id == re.id }) {
                        allEntries[idx] = re
                    } else {
                        allEntries.append(re)
                    }
                }
                entriesWatermark = maxDate
            }
        } catch {
            lastSyncError = error.localizedDescription
        }

        persistToDisk(reloadWidgets: true)
    }

    private func pushDirtyRecords() async {
        guard SettingsService.shared.settings.cloudSyncEnabled else { return }
        guard let userId = currentUserUUID else { return }
        guard !dirtyCollectionIds.isEmpty || !dirtyEntryIds.isEmpty else { return }

        let client = SupabaseService.shared.client

        // Push collections first (FK target for entries)
        let colIdsToPush = Array(dirtyCollectionIds)
        for colId in colIdsToPush {
            guard let col = allCollections.first(where: { $0.id == colId }) else {
                dirtyCollectionIds.remove(colId)
                continue
            }
            var payload = col
            payload.userId = userId
            do {
                try await client
                    .from("poesis_collections")
                    .upsert(payload, onConflict: "id", returning: .minimal)
                    .execute()
                dirtyCollectionIds.remove(colId)
            } catch {
                lastSyncError = error.localizedDescription
            }
        }

        // Push entries
        let entryIdsToPush = Array(dirtyEntryIds)
        for entryId in entryIdsToPush {
            guard let entry = allEntries.first(where: { $0.id == entryId }) else {
                dirtyEntryIds.remove(entryId)
                continue
            }
            var payload = entry
            payload.userId = userId
            do {
                try await client
                    .from("poesis_entries")
                    .upsert(payload, onConflict: "id", returning: .minimal)
                    .execute()
                dirtyEntryIds.remove(entryId)
            } catch {
                lastSyncError = error.localizedDescription
            }
        }

        persistToDisk(reloadWidgets: false)
    }

    // MARK: - Fractional-Second Tolerant ISO-8601 Coders

    public nonisolated static func makeISOFormatter() -> ISO8601DateFormatter {
        let f = ISO8601DateFormatter()
        f.formatOptions = [.withInternetDateTime, .withFractionalSeconds]
        return f
    }

    public static func makeDecoder() -> JSONDecoder {
        let decoder = JSONDecoder()
        decoder.dateDecodingStrategy = .custom { dec in
            let container = try dec.singleValueContainer()
            if let str = try? container.decode(String.self) {
                let fFrac = ISO8601DateFormatter()
                fFrac.formatOptions = [.withInternetDateTime, .withFractionalSeconds]
                if let d = fFrac.date(from: str) { return d }
                let fPlain = ISO8601DateFormatter()
                fPlain.formatOptions = [.withInternetDateTime]
                if let d = fPlain.date(from: str) { return d }
                throw DecodingError.dataCorruptedError(in: container, debugDescription: "Invalid ISO8601 date: \(str)")
            }
            let ts = try container.decode(Double.self)
            return Date(timeIntervalSince1970: ts)
        }
        return decoder
    }

    public static func makeEncoder() -> JSONEncoder {
        let encoder = JSONEncoder()
        encoder.dateEncodingStrategy = .custom { date, enc in
            var container = enc.singleValueContainer()
            try container.encode(makeISOFormatter().string(from: date))
        }
        return encoder
    }
}
