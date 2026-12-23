import Foundation
import Combine
import Supabase

/// Ultra-lean watchOS Poesis store:
/// - `excerpt`-only list pull (max 15 items, NO `body` downloaded on list sync!)
/// - 15-minute refresh TTL (zero polling!)
/// - On-demand single-entry `body` fetch cached locally
/// - Offline draft queue with `returning: .minimal` upsert replay
@MainActor
final class WatchPoesisStore: ObservableObject {
    static let shared = WatchPoesisStore()

    @Published private(set) var entries: [WatchPoesisEntry] = []
    @Published private(set) var pendingDraftIds: Set<UUID> = []
    @Published private(set) var isSyncing: Bool = false

    private let cacheKey = "watch_poesis_entries_v1"
    private let pendingKey = "watch_poesis_pending_v1"
    private var lastFetchAt: Date? = nil
    private let refreshTTL: TimeInterval = 900 // 15 min

    private var defaults: UserDefaults {
        UserDefaults(suiteName: "group.com.intellidream.daily") ?? .standard
    }

    private init() {
        loadCache()
    }

    private func loadCache() {
        if let data = defaults.data(forKey: cacheKey),
           let decoded = try? JSONDecoder().decode([WatchPoesisEntry].self, from: data) {
            self.entries = decoded
        }
        if let data = defaults.data(forKey: pendingKey),
           let ids = try? JSONDecoder().decode([UUID].self, from: data) {
            self.pendingDraftIds = Set(ids)
        }
    }

    private func persistCache() {
        if let data = try? JSONEncoder().encode(Array(entries.prefix(20))) {
            defaults.set(data, forKey: cacheKey)
        }
        if let data = try? JSONEncoder().encode(Array(pendingDraftIds)) {
            defaults.set(data, forKey: pendingKey)
        }
    }

    func fetchPoesisList(force: Bool = false) async {
        guard !isSyncing else { return }
        if !force, let last = lastFetchAt, Date().timeIntervalSince(last) < refreshTTL {
            return
        }
        guard let client = WatchSessionManager.shared.supabaseClient,
              let userId = WatchSessionManager.shared.currentUserId else { return }

        isSyncing = true
        defer { isSyncing = false; lastFetchAt = Date() }

        await replayPendingDrafts(client: client, userId: userId)

        do {
            struct RemotePreview: Decodable {
                let id: UUID
                let entry_kind: String
                let title: String
                let excerpt: String
                let language: String
                let is_favorite: Bool
                let is_veiled: Bool
                let is_draft: Bool
                let written_at: String
                let updated_at: String
            }
            let res = try await client
                .from("poesis_entries")
                .select("id, entry_kind, title, excerpt, language, is_favorite, is_veiled, is_draft, written_at, updated_at")
                .eq("user_id", value: userId.uuidString)
                .eq("is_deleted", value: false)
                .order("written_at", ascending: false)
                .limit(15)
                .execute()

            let rows = try JSONDecoder().decode([RemotePreview].self, from: res.data)
            let iso = ISO8601DateFormatter()
            iso.formatOptions = [.withInternetDateTime, .withFractionalSeconds]
            let isoPlain = ISO8601DateFormatter()

            let existingBodies = Dictionary(uniqueKeysWithValues: entries.compactMap { e in e.body.map { (e.id, $0) } })
            var merged: [WatchPoesisEntry] = rows.map { r in
                WatchPoesisEntry(
                    id: r.id,
                    entryKind: r.entry_kind,
                    title: r.title,
                    excerpt: r.excerpt,
                    body: existingBodies[r.id],
                    language: r.language,
                    isFavorite: r.is_favorite,
                    isVeiled: r.is_veiled,
                    isDraft: r.is_draft,
                    writtenAt: iso.date(from: r.written_at) ?? isoPlain.date(from: r.written_at) ?? Date(),
                    updatedAt: iso.date(from: r.updated_at) ?? isoPlain.date(from: r.updated_at) ?? Date()
                )
            }
            // Keep unsynced local drafts at the top
            for local in entries where pendingDraftIds.contains(local.id) && !merged.contains(where: { $0.id == local.id }) {
                merged.insert(local, at: 0)
            }
            self.entries = merged
            persistCache()
        } catch {
            // Silent fallback to local cache
        }
    }

    func fetchFullBodyIfNeeded(for id: UUID) async -> String? {
        if let cached = entries.first(where: { $0.id == id })?.body {
            return cached
        }
        guard let client = WatchSessionManager.shared.supabaseClient else { return nil }
        do {
            struct BodyRow: Decodable { let body: String }
            let res = try await client
                .from("poesis_entries")
                .select("body")
                .eq("id", value: id.uuidString)
                .limit(1)
                .execute()
            if let first = try JSONDecoder().decode([BodyRow].self, from: res.data).first,
               let idx = entries.firstIndex(where: { $0.id == id }) {
                entries[idx].body = first.body
                persistCache()
                return first.body
            }
        } catch {}
        return nil
    }

    func saveVoiceDraft(text: String, kind: String = "poem", language: String = "ro") {
        let processed = WatchPoesisVoiceProcessor.process(text)
        guard !processed.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty else { return }
        let now = Date()
        let excerptLines = processed.components(separatedBy: .newlines).filter { !$0.isEmpty }.prefix(3).joined(separator: "\n")
        let entry = WatchPoesisEntry(
            id: UUID(),
            entryKind: kind,
            title: "",
            excerpt: String(excerptLines.prefix(160)),
            body: processed,
            language: language,
            isFavorite: false,
            isVeiled: false,
            isDraft: true,
            writtenAt: now,
            updatedAt: now
        )
        entries.insert(entry, at: 0)
        pendingDraftIds.insert(entry.id)
        persistCache()

        Task {
            guard let client = WatchSessionManager.shared.supabaseClient,
                  let userId = WatchSessionManager.shared.currentUserId else { return }
            await replayPendingDrafts(client: client, userId: userId)
        }
    }

    private func replayPendingDrafts(client: SupabaseClient, userId: UUID) async {
        struct DraftUpsert: Encodable {
            let id: String
            let user_id: String
            let entry_kind: String
            let title: String
            let body: String
            let excerpt: String
            let language: String
            let is_draft: Bool
            let written_at: String
            let updated_at: String
        }
        let iso = ISO8601DateFormatter()
        iso.formatOptions = [.withInternetDateTime, .withFractionalSeconds]

        let ids = Array(pendingDraftIds)
        for id in ids {
            guard let entry = entries.first(where: { $0.id == id }) else {
                pendingDraftIds.remove(id)
                continue
            }
            let payload = DraftUpsert(
                id: entry.id.uuidString,
                user_id: userId.uuidString,
                entry_kind: entry.entryKind,
                title: entry.title,
                body: entry.body ?? entry.excerpt,
                excerpt: entry.excerpt,
                language: entry.language,
                is_draft: true,
                written_at: iso.string(from: entry.writtenAt),
                updated_at: iso.string(from: entry.updatedAt)
            )
            do {
                try await client
                    .from("poesis_entries")
                    .upsert(payload, onConflict: "id", returning: .minimal)
                    .execute()
                pendingDraftIds.remove(id)
            } catch {
                // Keep queued for next online sync
            }
        }
        persistCache()
    }
}
