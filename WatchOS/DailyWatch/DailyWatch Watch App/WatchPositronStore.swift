import Foundation
import Combine
import Supabase
import WatchKit

// MARK: - Compact Cached Models (Zero Network on View Appear)

struct WatchPositronNodeSummary: Codable, Identifiable, Equatable {
    var id: String { deviceKey }
    let deviceKey: String
    let displayName: String
    let status: String
    let geminiFiveHourPct: Int?
    let geminiWeeklyPct: Int?
    let primaryProjectSlug: String?
}

struct WatchPositronApproval: Codable, Equatable {
    let requestId: String
    let title: String
    let commandPreview: String?
    let riskLevel: String?

    enum CodingKeys: String, CodingKey {
        case requestId = "request_id"
        case title
        case commandPreview = "command_preview"
        case riskLevel = "risk_level"
    }
}

struct WatchPositronMissionSummary: Codable, Identifiable, Equatable {
    let id: String
    let projectSlug: String
    let title: String
    let status: String
    let worktreeBranch: String?
    let summaryMarkdown: String?
    let pendingApproval: WatchPositronApproval?
}

struct WatchPositronCachePayload: Codable {
    var nodes: [WatchPositronNodeSummary] = []
    var missions: [WatchPositronMissionSummary] = []
    var updatedAt: Date = Date()
}

/// Zero-background-WebSocket Positron store for watchOS (Apple Watch Ultra 2).
/// Serves instantly (< 1 ms) from `UserDefaults.standard` and queries Supabase ONLY on tab appear / explicit tap.
@MainActor
final class WatchPositronStore: ObservableObject {
    static let shared = WatchPositronStore()

    private static let cacheKey = "watch_positron_snapshot_v1"
    private static let minRefreshTTL: TimeInterval = 30

    @Published private(set) var nodes: [WatchPositronNodeSummary] = []
    @Published private(set) var missions: [WatchPositronMissionSummary] = []
    @Published private(set) var isLoading: Bool = false
    @Published private(set) var isSending: Bool = false
    @Published private(set) var statusMessage: String? = nil

    private var lastFetchAt: Date? = nil

    private init() {
        hydrate()
    }

    var primaryNode: WatchPositronNodeSummary? {
        nodes.first
    }

    var pendingApprovalMission: WatchPositronMissionSummary? {
        missions.first(where: { $0.status == "awaiting_approval" && $0.pendingApproval != nil })
    }

    var activeMissionCount: Int {
        missions.filter { $0.status == "queued" || $0.status == "running" || $0.status == "awaiting_approval" }.count
    }

    func fetchSnapshot(force: Bool = false) async {
        guard !isLoading else { return }
        if !force, let last = lastFetchAt, Date().timeIntervalSince(last) < Self.minRefreshTTL {
            return
        }
        guard let client = WatchSessionManager.shared.supabaseClient else { return }
        isLoading = true
        defer { isLoading = false }

        do {
            struct RawNode: Decodable {
                let device_key: String
                let display_name: String
                let status: String
                let projects_json: [RawProj]?
                let quota_snapshot_json: RawQuota?
                struct RawProj: Decodable { let slug: String }
                struct RawQuota: Decodable {
                    let providers: [RawProvider]?
                    struct RawProvider: Decodable {
                        let groups: [RawGroup]?
                        struct RawGroup: Decodable {
                            let buckets: [RawBucket]
                            struct RawBucket: Decodable {
                                let id: String
                                let remaining_fraction: Double
                            }
                        }
                    }
                    func pct(_ id: String) -> Int? {
                        for p in (providers ?? []) {
                            for g in (p.groups ?? []) {
                                if let b = g.buckets.first(where: { $0.id == id }) {
                                    return Int((min(max(b.remaining_fraction, 0), 1) * 100.0).rounded())
                                }
                            }
                        }
                        return nil
                    }
                }
            }
            struct RawMission: Decodable {
                let id: String
                let project_slug: String
                let title: String?
                let prompt_text: String
                let status: String
                let worktree_branch: String?
                let summary_markdown: String?
                let pending_approval_json: WatchPositronApproval?
            }

            let nodesRes = try await client
                .from("positron_nodes")
                .select("device_key,display_name,status,projects_json,quota_snapshot_json")
                .order("last_seen_at", ascending: false)
                .limit(4)
                .execute()
            let rawNodes = try JSONDecoder().decode([RawNode].self, from: nodesRes.data)
            nodes = rawNodes.map {
                WatchPositronNodeSummary(
                    deviceKey: $0.device_key,
                    displayName: $0.display_name,
                    status: $0.status,
                    geminiFiveHourPct: $0.quota_snapshot_json?.pct("gemini-5h"),
                    geminiWeeklyPct: $0.quota_snapshot_json?.pct("gemini-weekly"),
                    primaryProjectSlug: $0.projects_json?.first?.slug
                )
            }

            let msRes = try await client
                .from("positron_missions")
                .select("id,project_slug,title,prompt_text,status,worktree_branch,summary_markdown,pending_approval_json")
                .order("updated_at", ascending: false)
                .limit(5)
                .execute()
            let rawMs = try JSONDecoder().decode([RawMission].self, from: msRes.data)
            missions = rawMs.map {
                let label = ($0.title?.isEmpty == false ? $0.title! : String($0.prompt_text.prefix(40)))
                return WatchPositronMissionSummary(
                    id: $0.id,
                    projectSlug: $0.project_slug,
                    title: label,
                    status: $0.status,
                    worktreeBranch: $0.worktree_branch,
                    summaryMarkdown: $0.summary_markdown,
                    pendingApproval: $0.pending_approval_json
                )
            }

            lastFetchAt = Date()
            statusMessage = nil
            persist()
        } catch {
            statusMessage = "Offline cache"
        }
    }

    func dispatchVoicePrompt(_ rawText: String, projectSlug: String? = nil, model: String = "gemini-4-neon-high") async -> Bool {
        let prompt = rawText.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !prompt.isEmpty else { return false }
        guard let client = WatchSessionManager.shared.supabaseClient,
              let userId = WatchSessionManager.shared.currentUserId?.uuidString.lowercased() else {
            statusMessage = "Not signed in"
            return false
        }
        guard let node = primaryNode else {
            statusMessage = "No Mac node synced"
            return false
        }

        isSending = true
        defer { isSending = false }
        let missionId = UUID().uuidString.lowercased()
        let slug = projectSlug ?? node.primaryProjectSlug ?? "daily"
        let shortTitle = prompt.count > 48 ? String(prompt.prefix(48)) + "…" : prompt

        struct InsertMission: Encodable {
            let id: String
            let user_id: String
            let target_node_key: String
            let source_device_key: String
            let source_device_name: String
            let project_slug: String
            let provider: String
            let model: String
            let execution_mode: String
            let title: String
            let prompt_text: String
            let status: String
        }

        do {
            try await client
                .from("positron_missions")
                .insert(InsertMission(
                    id: missionId,
                    user_id: userId,
                    target_node_key: node.deviceKey,
                    source_device_key: WatchConstellationStore.shared.localDeviceKey,
                    source_device_name: WKInterfaceDevice.current().name,
                    project_slug: slug,
                    provider: "antigravity",
                    model: model,
                    execution_mode: "safe-worktree",
                    title: shortTitle,
                    prompt_text: prompt,
                    status: "queued"
                ))
                .execute()

            await dispatchWakePush(targetNodeKey: node.deviceKey, projectSlug: slug, missionId: missionId, title: shortTitle)
            WKInterfaceDevice.current().play(.success)
            statusMessage = "Sent to \(node.displayName)"
            await fetchSnapshot(force: true)
            return true
        } catch {
            WKInterfaceDevice.current().play(.failure)
            statusMessage = "Send failed"
            return false
        }
    }

    func submitApproval(missionId: String, requestId: String, decision: String) async {
        guard let client = WatchSessionManager.shared.supabaseClient else { return }
        struct DecisionObj: Encodable {
            let request_id: String
            let decision: String
        }
        struct PatchPayload: Encodable {
            let approval_decision_json: DecisionObj
        }
        do {
            try await client
                .from("positron_missions")
                .update(PatchPayload(approval_decision_json: DecisionObj(request_id: requestId, decision: decision)))
                .eq("id", value: missionId)
                .execute()
            WKInterfaceDevice.current().play(decision == "allow" ? .success : .stop)
            statusMessage = decision == "allow" ? "Approved" : "Denied"
            await fetchSnapshot(force: true)
        } catch {
            WKInterfaceDevice.current().play(.failure)
        }
    }

    private func dispatchWakePush(targetNodeKey: String, projectSlug: String, missionId: String, title: String) async {
        guard let token = WatchSessionManager.shared.activeAccessToken else { return }
        let url = WatchSessionManager.shared.supabaseUrl.appendingPathComponent("functions/v1/orbit-remote-dispatch")
        var req = URLRequest(url: url)
        req.httpMethod = "POST"
        req.setValue("Bearer \(token)", forHTTPHeaderField: "Authorization")
        req.setValue(WatchSessionManager.shared.supabaseAnonKey, forHTTPHeaderField: "apikey")
        req.setValue("application/json", forHTTPHeaderField: "Content-Type")
        let body: [String: Any] = [
            "action": "positron_wake_node",
            "source_device_key": WatchConstellationStore.shared.localDeviceKey,
            "source_device_name": WKInterfaceDevice.current().name,
            "target_device_key": targetNodeKey,
            "title": "Positron · \(projectSlug)",
            "body": title,
            "extra": ["mission_id": missionId, "project_slug": projectSlug]
        ]
        req.httpBody = try? JSONSerialization.data(withJSONObject: body)
        _ = try? await URLSession.shared.data(for: req)
    }

    private func hydrate() {
        guard let raw = UserDefaults.standard.data(forKey: Self.cacheKey),
              let cache = try? JSONDecoder().decode(WatchPositronCachePayload.self, from: raw) else { return }
        nodes = cache.nodes
        missions = cache.missions
    }

    private func persist() {
        let cache = WatchPositronCachePayload(nodes: nodes, missions: missions, updatedAt: Date())
        if let raw = try? JSONEncoder().encode(cache) {
            UserDefaults.standard.set(raw, forKey: Self.cacheKey)
        }
    }
}
