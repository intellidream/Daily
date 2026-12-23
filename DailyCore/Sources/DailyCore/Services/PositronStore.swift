import Foundation
import Combine
import Supabase
import Realtime

public enum PositronConnectionMode: String, Sendable {
    case offline
    case localDaemon
    case cloudControlPlane
}

/// Centralized local-first state store for Orbit · Positron (`daily://positron`).
/// - Hydrates instantly (< 1 ms) from `GroupDefaults`.
/// - Maintains 0.0% idle CPU: WebSocket stream opens ONLY for the selected running mission while visible.
/// - On macOS, pushes the active Supabase session JWT to the local `positron-daemon` (in-memory only)
///   so Watch/iPhone missions execute seamlessly with zero background polling.
@MainActor
public final class PositronStore: ObservableObject {
    public static let shared = PositronStore()

    private static let cacheKey = "positron_cached_snapshot_v1"
    private static let selectedNodeKeyDefaultsKey = "positron_selected_node_key_v1"

    @Published public private(set) var connectionMode: PositronConnectionMode = .offline
    @Published public private(set) var health: PositronHealthResponse? = nil
    @Published public private(set) var nodes: [PositronCloudNodeRow] = []
    @Published public private(set) var providers: [PositronProviderInfo] = []
    @Published public private(set) var quotas: PositronQuotaSnapshot? = nil
    @Published public private(set) var projects: [PositronProjectInfo] = []
    @Published public private(set) var missions: [PositronMission] = []
    @Published public var selectedMissionId: String? = nil
    @Published public var selectedNodeKey: String = ""
    @Published public var pendingAutoDictate: Bool = false
    @Published public private(set) var selectedDiff: PositronDiffResponse? = nil
    @Published public private(set) var streamingText: String = ""
    @Published public private(set) var streamingThoughts: String = ""
    @Published public private(set) var streamingTools: [PositronToolActivity] = []
    @Published public private(set) var isRefreshing: Bool = false
    @Published public private(set) var isSending: Bool = false
    @Published public private(set) var lastError: String? = nil
    @Published public var selectedProviderId: String = "antigravity"
    @Published public var stagedDraftPrompt: String? = nil
    @Published public var stagedDraftContextLabel: String? = nil
    @Published public private(set) var lastRouteRecommendation: PositronRouteRecommendation? = nil

    private let client = PositronClient()
    private var streamTask: URLSessionWebSocketTask? = nil
    private var streamLoopTask: Task<Void, Never>? = nil
    private var streamingMissionId: String? = nil
    private var realtimeChannel: RealtimeChannelV2? = nil

    private init() {
        selectedNodeKey = GroupDefaults.shared.userDefaults.string(forKey: Self.selectedNodeKeyDefaultsKey) ?? ""
        hydrateFromCache()
    }

    public func clearError() {
        lastError = nil
    }

    public func requestAutoDictate() {
        pendingAutoDictate = true
    }

    public func consumeAutoDictate() -> Bool {
        let flag = pendingAutoDictate
        pendingAutoDictate = false
        return flag
    }

    public func selectNode(_ nodeKey: String) {
        selectedNodeKey = nodeKey
        GroupDefaults.shared.userDefaults.set(nodeKey, forKey: Self.selectedNodeKeyDefaultsKey)
        if connectionMode != .localDaemon, let node = nodes.first(where: { $0.deviceKey == nodeKey }) {
            if let q = node.quotaSnapshotJson {
                quotas = q
            }
            if let pr = node.projectsJson {
                projects = pr
            }
            if let pv = node.providersJson {
                providers = pv
            }
        }
    }

    public var selectedMission: PositronMission? {
        guard let id = selectedMissionId else { return missions.first }
        return missions.first(where: { $0.id == id })
    }

    public var daemonURL: String {
        SettingsService.shared.settings.positronDaemonURL
    }

    public var daemonToken: String {
        SettingsService.shared.settings.positronDaemonToken
    }

    public var activeModels: [PositronModelInfo] {
        models(for: selectedProviderId)
    }

    public func models(for providerId: String) -> [PositronModelInfo] {
        if providerId == "auto" {
            return [PositronModelInfo(id: "", name: "Smart Router (Auto)", group: "Auto")]
        }
        if let prov = providers.first(where: { $0.id == providerId }), let m = prov.models, !m.isEmpty {
            return m
        }
        switch providerId {
        case "ollama":
            return [PositronModelInfo(id: "gemma4:31b", name: "gemma4:31b", group: "Local")]
        case "claude":
            return [
                PositronModelInfo(id: "claude-sonnet-4-5", name: "Claude Sonnet 4.5", group: "Claude"),
                PositronModelInfo(id: "claude-opus-4-1", name: "Claude Opus 4.1", group: "Claude")
            ]
        case "codex":
            return [
                PositronModelInfo(id: "gpt-5-codex", name: "GPT-5 Codex", group: "OpenAI"),
                PositronModelInfo(id: "o4-mini", name: "o4-mini", group: "OpenAI")
            ]
        case "copilot":
            return [
                PositronModelInfo(id: "gpt-5", name: "GPT-5 (Copilot)", group: "Copilot"),
                PositronModelInfo(id: "claude-sonnet-4.5", name: "Claude Sonnet 4.5", group: "Copilot")
            ]
        default:
            return [
                PositronModelInfo(id: "gemini-4-neon-high", name: "Gemini Neon (High)", group: "Gemini"),
                PositronModelInfo(id: "gemini-4-carbon-high", name: "Gemini Carbon (High)", group: "Gemini"),
                PositronModelInfo(id: "gemini-4-hydrogen-low", name: "Gemini Hydrogen (Low)", group: "Gemini"),
                PositronModelInfo(id: "gemini-pro-orchestrator-neon", name: "Orchestrator (Neon)", group: "Gemini"),
                PositronModelInfo(id: "claude-sonnet-5-5-medium", name: "Claude Sonnet 5.5", group: "Claude")
            ]
        }
    }

    public func stageDraft(prompt: String, contextLabel: String? = nil, preferredProvider: String? = nil) {
        stagedDraftPrompt = prompt
        stagedDraftContextLabel = contextLabel
        if let p = preferredProvider, !p.isEmpty {
            selectedProviderId = p
        }
    }

    public func consumeStagedDraft() -> (prompt: String, contextLabel: String?)? {
        guard let prompt = stagedDraftPrompt, !prompt.isEmpty else { return nil }
        let label = stagedDraftContextLabel
        stagedDraftPrompt = nil
        stagedDraftContextLabel = nil
        return (prompt, label)
    }

    public func recommendRoute(prompt: String, mode: PositronExecutionMode) async -> PositronRouteRecommendation? {
        guard connectionMode == .localDaemon, !daemonToken.isEmpty else { return nil }
        let rec = try? await client.recommendRoute(baseURL: daemonURL, token: daemonToken, prompt: prompt, mode: mode)
        lastRouteRecommendation = rec
        return rec
    }

    public func handoffMission(missionId: String, toProvider: String, model: String? = nil, note: String? = nil) async -> PositronMission? {
        guard connectionMode == .localDaemon, !daemonToken.isEmpty else {
            lastError = "Handoff requires direct connection to the Positron daemon."
            return nil
        }
        do {
            let created = try await client.handoffMission(
                baseURL: daemonURL,
                token: daemonToken,
                id: missionId,
                request: PositronHandoffRequest(targetProvider: toProvider, targetModel: model, note: note)
            )
            missions.insert(created, at: 0)
            selectedMissionId = created.id
            resetStreamingState()
            connectStream(missionId: created.id)
            persistCache()
            return created
        } catch {
            lastError = error.localizedDescription
            return nil
        }
    }

    /// Zero-network Morning Dev Briefing snippet reading cached Positron state only.
    public func devBriefingSummary() -> String? {
        let awaiting = missions.filter { $0.status == .awaitingApproval }.count
        let completed = missions.filter { $0.status == .completed }.count
        let g5 = quotas?.geminiFiveHourPct
        let gw = quotas?.geminiWeeklyPct
        var parts: [String] = []
        if awaiting > 0 { parts.append("\(awaiting) awaiting approval") }
        if completed > 0 { parts.append("\(completed) completed") }
        if let g5 { parts.append("Gemini 5h \(g5)%") }
        if let gw { parts.append("Weekly \(gw)%") }
        guard !parts.isEmpty else { return nil }
        return "Positron: " + parts.joined(separator: " · ")
    }

    // MARK: - Refresh & Cloud Bridge

    public func refresh(forceQuotaRefresh: Bool = false) async {
        guard !isRefreshing else { return }
        isRefreshing = true
        lastError = nil
        defer { isRefreshing = false }

        // 1. Try local/LAN OAP/1 daemon first (0 bytes Supabase egress).
        if !daemonURL.isEmpty {
            do {
                let h = try await client.fetchHealth(baseURL: daemonURL, token: daemonToken.isEmpty ? nil : daemonToken)
                health = h
                if !daemonToken.isEmpty {
                    async let pTask = client.fetchProviders(baseURL: daemonURL, token: daemonToken)
                    async let qTask = client.fetchQuotas(baseURL: daemonURL, token: daemonToken, refresh: forceQuotaRefresh)
                    async let prTask = client.fetchProjects(baseURL: daemonURL, token: daemonToken)
                    async let mTask = client.listMissions(baseURL: daemonURL, token: daemonToken, limit: 50)
                    let (provs, snap, projs, ms) = try await (pTask, qTask, prTask, mTask)
                    providers = provs
                    quotas = snap
                    projects = projs
                    missions = ms
                    connectionMode = .localDaemon
                    if selectedMissionId == nil {
                        selectedMissionId = ms.first?.id
                    }
                    persistCache()

                    #if os(macOS)
                    await syncCloudSessionToDaemonIfAuthenticated()
                    #endif
                    return
                } else {
                    connectionMode = .offline
                    lastError = "Daemon found at \(daemonURL). Paste auth_token in Settings to pair."
                }
            } catch {
                // Daemon unreachable locally — fall back seamlessly to Lean Supabase Control Plane.
                health = nil
            }
        }

        // 2. Fallback to Lean Supabase Control Plane (remote iOS / offline desktop).
        await refreshFromCloud()
    }

    public func refreshFromCloud() async {
        guard SupabaseService.shared.client.auth.currentUser != nil else {
            if connectionMode != .localDaemon {
                connectionMode = .offline
            }
            return
        }
        do {
            async let nodesTask = client.fetchCloudNodes()
            async let missionsTask = client.fetchCloudMissions(limit: 25)
            let (cloudNodes, cloudMissions) = try await (nodesTask, missionsTask)
            nodes = cloudNodes
            let chosen = cloudNodes.first(where: { $0.deviceKey == selectedNodeKey })
                ?? cloudNodes.first(where: { $0.status.lowercased() == "online" })
                ?? cloudNodes.first
            if let primary = chosen {
                if selectedNodeKey.isEmpty {
                    selectedNodeKey = primary.deviceKey
                    GroupDefaults.shared.userDefaults.set(selectedNodeKey, forKey: Self.selectedNodeKeyDefaultsKey)
                }
                if let q = primary.quotaSnapshotJson {
                    quotas = q
                }
                if let pr = primary.projectsJson, !pr.isEmpty {
                    projects = pr
                }
                if let pv = primary.providersJson, !pv.isEmpty {
                    providers = pv
                }
            }
            missions = cloudMissions.map { $0.toMission() }
            if selectedMissionId == nil {
                selectedMissionId = missions.first?.id
            }
            connectionMode = .cloudControlPlane
            persistCache()
        } catch {
            lastError = error.localizedDescription
        }
    }

    #if os(macOS)
    /// Pushes the authenticated Supabase session token strictly in memory to the local Go daemon
    /// so remote Watch/iPhone missions execute automatically on this Mac.
    public func syncCloudSessionToDaemonIfAuthenticated() async {
        guard connectionMode == .localDaemon, !daemonToken.isEmpty else { return }
        guard let session = try? await SupabaseService.shared.client.auth.session else { return }
        try? await client.pushCloudSession(
            baseURL: daemonURL,
            token: daemonToken,
            supabaseURL: SupabaseService.shared.supabaseUrl.absoluteString,
            anonKey: SupabaseService.shared.supabaseAnonKey,
            accessToken: session.accessToken,
            userId: session.user.id.uuidString.lowercased()
        )
        await startMacCloudRealtimeNudgeIfNeeded()
    }

    private func startMacCloudRealtimeNudgeIfNeeded() async {
        guard SettingsService.shared.settings.positronEnabled,
              realtimeChannel == nil,
              let userId = SupabaseService.shared.client.auth.currentUser?.id.uuidString.lowercased() else { return }
        let ch = SupabaseService.shared.client.channel("positron_nudge:\(userId)")
        let changes = ch.postgresChange(AnyAction.self, schema: "public", table: "positron_missions")
        Task { @MainActor [weak self] in
            for await _ in changes {
                guard let self, self.connectionMode == .localDaemon, !self.daemonToken.isEmpty else { continue }
                try? await self.client.triggerCloudSync(baseURL: self.daemonURL, token: self.daemonToken)
            }
        }
        try? await ch.subscribeWithError()
        realtimeChannel = ch
    }
    #endif

    // MARK: - Actions

    public func createMission(
        projectSlug: String,
        provider: String = "antigravity",
        model: String?,
        mode: PositronExecutionMode,
        useWorktree: Bool = true,
        prompt: String,
        targetNodeKey: String? = nil
    ) async -> PositronMission? {
        let trimmed = prompt.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty else { return nil }
        isSending = true
        lastError = nil
        defer { isSending = false }

        let sourceKey = OrbitConstellationService.shared.localDeviceKey
        let sourceName = OrbitConstellationService.shared.localDisplayName

        if connectionMode == .localDaemon && !daemonToken.isEmpty {
            do {
                let req = PositronCreateMissionRequest(
                    projectSlug: projectSlug,
                    provider: provider,
                    model: model,
                    mode: mode,
                    useWorktree: useWorktree,
                    prompt: trimmed,
                    sourceDeviceKey: sourceKey,
                    sourceDeviceName: sourceName
                )
                let created = try await client.createMission(baseURL: daemonURL, token: daemonToken, payload: req)
                missions.insert(created, at: 0)
                selectedMissionId = created.id
                resetStreamingState()
                connectStream(missionId: created.id)
                persistCache()
                return created
            } catch {
                lastError = error.localizedDescription
                return nil
            }
        }

        // Cloud dispatch (iOS / remote)
        let resolvedNodeKey = targetNodeKey
            ?? (!selectedNodeKey.isEmpty ? selectedNodeKey : nil)
            ?? nodes.first(where: { $0.status.lowercased() == "online" })?.deviceKey
            ?? nodes.first?.deviceKey
        guard let nodeKey = resolvedNodeKey else {
            lastError = "No Positron engineering node registered yet. Start Positron on your Mac first."
            return nil
        }
        do {
            let id = try await client.createCloudMission(
                targetNodeKey: nodeKey,
                sourceDeviceKey: sourceKey,
                sourceDeviceName: sourceName,
                projectSlug: projectSlug,
                provider: provider,
                model: model,
                mode: mode,
                prompt: trimmed
            )
            await refreshFromCloud()
            selectedMissionId = id
            return missions.first(where: { $0.id == id })
        } catch {
            lastError = error.localizedDescription
            return nil
        }
    }

    public func sendFollowUp(missionId: String, prompt: String) async {
        guard connectionMode == .localDaemon, !daemonToken.isEmpty else { return }
        let trimmed = prompt.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty else { return }
        isSending = true
        defer { isSending = false }
        do {
            let updated = try await client.sendFollowUp(baseURL: daemonURL, token: daemonToken, id: missionId, prompt: trimmed)
            upsertMission(updated)
            connectStream(missionId: missionId)
        } catch {
            lastError = error.localizedDescription
        }
    }

    public func approve(missionId: String, requestId: String, decision: String, optionId: String? = nil) async {
        if connectionMode == .localDaemon && !daemonToken.isEmpty {
            do {
                try await client.approve(
                    baseURL: daemonURL,
                    token: daemonToken,
                    id: missionId,
                    decision: PositronApprovalDecision(requestId: requestId, decision: decision, optionId: optionId)
                )
                if let updated = try? await client.getMission(baseURL: daemonURL, token: daemonToken, id: missionId) {
                    upsertMission(updated)
                }
            } catch {
                lastError = error.localizedDescription
            }
        } else {
            await submitCloudApproval(missionId: missionId, requestId: requestId, decision: decision)
        }
    }

    public func submitCloudApproval(missionId: String, requestId: String, decision: String) async {
        do {
            try await client.submitCloudApproval(missionId: missionId, requestId: requestId, decision: decision)
            await refreshFromCloud()
        } catch {
            lastError = error.localizedDescription
        }
    }

    public func cancel(missionId: String) async {
        guard connectionMode == .localDaemon, !daemonToken.isEmpty else { return }
        do {
            try await client.cancel(baseURL: daemonURL, token: daemonToken, id: missionId)
            if let updated = try? await client.getMission(baseURL: daemonURL, token: daemonToken, id: missionId) {
                upsertMission(updated)
            }
        } catch {
            lastError = error.localizedDescription
        }
    }

    public func loadDiff(missionId: String) async {
        guard connectionMode == .localDaemon, !daemonToken.isEmpty else {
            selectedDiff = nil
            return
        }
        do {
            selectedDiff = try await client.getDiff(baseURL: daemonURL, token: daemonToken, id: missionId)
        } catch {
            lastError = error.localizedDescription
        }
    }

    public func mergeWorktree(missionId: String) async -> Bool {
        guard connectionMode == .localDaemon, !daemonToken.isEmpty else { return false }
        do {
            try await client.mergeWorktree(baseURL: daemonURL, token: daemonToken, id: missionId)
            if let updated = try? await client.getMission(baseURL: daemonURL, token: daemonToken, id: missionId) {
                upsertMission(updated)
            }
            selectedDiff = nil
            return true
        } catch {
            lastError = error.localizedDescription
            return false
        }
    }

    public func discardWorktree(missionId: String) async -> Bool {
        guard connectionMode == .localDaemon, !daemonToken.isEmpty else { return false }
        do {
            try await client.discardWorktree(baseURL: daemonURL, token: daemonToken, id: missionId)
            if let updated = try? await client.getMission(baseURL: daemonURL, token: daemonToken, id: missionId) {
                upsertMission(updated)
            }
            selectedDiff = nil
            return true
        } catch {
            lastError = error.localizedDescription
            return false
        }
    }

    public func addLocalProject(path: String, displayName: String? = nil) async -> PositronProjectInfo? {
        guard connectionMode == .localDaemon, !daemonToken.isEmpty else {
            lastError = "Connect to your local Positron daemon first."
            return nil
        }
        lastError = nil
        do {
            let proj = try await client.addProject(baseURL: daemonURL, token: daemonToken, path: path, displayName: displayName)
            if !projects.contains(where: { $0.slug == proj.slug }) {
                projects.append(proj)
            }
            persistCache()
            return proj
        } catch {
            lastError = error.localizedDescription
            return nil
        }
    }

    public func createLocalProject(name: String) async -> PositronProjectInfo? {
        guard connectionMode == .localDaemon, !daemonToken.isEmpty else {
            lastError = "Connect to your local Positron daemon first."
            return nil
        }
        lastError = nil
        do {
            let proj = try await client.createProject(baseURL: daemonURL, token: daemonToken, name: name)
            if !projects.contains(where: { $0.slug == proj.slug }) {
                projects.append(proj)
            }
            persistCache()
            return proj
        } catch {
            lastError = error.localizedDescription
            return nil
        }
    }

    // MARK: - Live WebSocket Streaming (Active Only While View Visible)

    public func connectStream(missionId: String) {
        guard connectionMode == .localDaemon, !daemonToken.isEmpty else { return }
        if streamingMissionId == missionId, streamTask != nil { return }
        disconnectStream()
        resetStreamingState()
        streamingMissionId = missionId

        guard let task = try? client.makeStreamWebSocketTask(baseURL: daemonURL, token: daemonToken, missionId: missionId) else {
            return
        }
        streamTask = task
        task.resume()

        streamLoopTask = Task { @MainActor [weak self] in
            while let self, !Task.isCancelled, let activeTask = self.streamTask {
                do {
                    let msg = try await activeTask.receive()
                    switch msg {
                    case .string(let text):
                        if let data = text.data(using: .utf8) {
                            self.handleStreamEventJSON(data, missionId: missionId)
                        }
                    case .data(let data):
                        self.handleStreamEventJSON(data, missionId: missionId)
                    @unknown default:
                        break
                    }
                } catch {
                    break
                }
            }
        }
    }

    public func disconnectStream() {
        streamLoopTask?.cancel()
        streamLoopTask = nil
        streamTask?.cancel(with: .goingAway, reason: nil)
        streamTask = nil
        streamingMissionId = nil
    }

    private func resetStreamingState() {
        streamingText = ""
        streamingThoughts = ""
        streamingTools = []
    }

    private func handleStreamEventJSON(_ data: Data, missionId: String) {
        guard let obj = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
              let type = obj["type"] as? String else { return }
        let payload = obj["data"] as? [String: Any] ?? [:]

        switch type {
        case "text_delta":
            if let t = payload["text"] as? String {
                streamingText += t
            }
        case "thought_delta":
            if let t = payload["text"] as? String {
                streamingThoughts += t
            }
        case "tool_start":
            let tid = (payload["tool_call_id"] as? String) ?? UUID().uuidString
            let title = (payload["title"] as? String) ?? "Tool"
            let kind = payload["kind"] as? String
            let input = payload["input"] as? String
            if !streamingTools.contains(where: { $0.id == tid }) {
                streamingTools.append(PositronToolActivity(id: tid, title: title, kind: kind, input: input, status: "running"))
            }
        case "tool_output":
            if let tid = payload["tool_call_id"] as? String,
               let out = payload["output"] as? String,
               let idx = streamingTools.firstIndex(where: { $0.id == tid }) {
                streamingTools[idx].output = (streamingTools[idx].output ?? "") + out
            }
        case "tool_end":
            if let tid = payload["tool_call_id"] as? String,
               let status = payload["status"] as? String,
               let idx = streamingTools.firstIndex(where: { $0.id == tid }) {
                streamingTools[idx].status = status
            }
        case "permission_request":
            if let pData = try? JSONSerialization.data(withJSONObject: payload),
               let req = try? JSONDecoder().decode(PositronPendingApproval.self, from: pData),
               let idx = missions.firstIndex(where: { $0.id == missionId }) {
                missions[idx].pendingApproval = req
                missions[idx].status = .awaitingApproval
            }
        case "turn_complete":
            Task { @MainActor [weak self] in
                guard let self, self.connectionMode == .localDaemon, !self.daemonToken.isEmpty else { return }
                if let updated = try? await self.client.getMission(baseURL: self.daemonURL, token: self.daemonToken, id: missionId) {
                    self.upsertMission(updated)
                }
                await self.loadDiff(missionId: missionId)
            }
        default:
            break
        }
    }

    private func upsertMission(_ ms: PositronMission) {
        if let idx = missions.firstIndex(where: { $0.id == ms.id }) {
            missions[idx] = ms
        } else {
            missions.insert(ms, at: 0)
        }
        persistCache()
    }

    // MARK: - Local Cache (< 1 ms Cold Start)

    private func hydrateFromCache() {
        guard let raw = GroupDefaults.shared.userDefaults.data(forKey: Self.cacheKey),
              let snap = try? JSONDecoder().decode(PositronCachedSnapshot.self, from: raw) else { return }
        nodes = snap.nodes
        projects = snap.projects
        providers = snap.providers
        quotas = snap.quotas
        missions = snap.missions
        selectedMissionId = snap.missions.first?.id
    }

    private func persistCache() {
        var snap = PositronCachedSnapshot()
        snap.nodes = nodes
        snap.projects = projects
        snap.providers = providers
        snap.quotas = quotas
        snap.missions = Array(missions.prefix(25))
        snap.updatedAt = Date()
        if let raw = try? JSONEncoder().encode(snap) {
            GroupDefaults.shared.userDefaults.set(raw, forKey: Self.cacheKey)
        }
    }
}
