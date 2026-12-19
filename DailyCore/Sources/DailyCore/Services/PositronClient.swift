import Foundation
import Supabase

public enum PositronClientError: LocalizedError, Sendable {
    case invalidURL(String)
    case httpError(Int, String)
    case notAuthenticated
    case missingToken

    public var errorDescription: String? {
        switch self {
        case .invalidURL(let raw): return "Invalid Positron daemon URL: \(raw)"
        case .httpError(let code, let body): return "Positron HTTP \(code): \(body)"
        case .notAuthenticated: return "Sign in to Orbit Cloud to sync Positron remotely."
        case .missingToken: return "Configure your Positron daemon auth token in Settings."
        }
    }
}

/// Dual-transport client speaking:
/// 1. Local / LAN Orbit Agent Protocol v1 (`OAP/1`) directly to `positron-daemon` (0 Supabase egress).
/// 2. Lean Supabase Control Plane (`positron_nodes`, `positron_missions`, `orbit-remote-dispatch`) for 5G & watches.
public struct PositronClient: Sendable {
    private let session: URLSession
    private let decoder: JSONDecoder
    private let encoder: JSONEncoder

    public init(session: URLSession? = nil) {
        if let session {
            self.session = session
        } else {
            let cfg = URLSessionConfiguration.default
            cfg.timeoutIntervalForRequest = 15
            cfg.timeoutIntervalForResource = 30
            self.session = URLSession(configuration: cfg)
        }
        self.decoder = JSONDecoder()
        self.encoder = JSONEncoder()
    }

    // MARK: - Local / LAN OAP/1

    public func fetchHealth(baseURL: String, token: String?) async throws -> PositronHealthResponse {
        let req = try buildRequest(baseURL: baseURL, path: "/v1/health", method: "GET", token: token)
        return try await execute(req, as: PositronHealthResponse.self)
    }

    public func fetchProviders(baseURL: String, token: String) async throws -> [PositronProviderInfo] {
        struct Wrapper: Decodable { let providers: [PositronProviderInfo] }
        let req = try buildRequest(baseURL: baseURL, path: "/v1/providers", method: "GET", token: token)
        return try await execute(req, as: Wrapper.self).providers
    }

    public func fetchQuotas(baseURL: String, token: String, refresh: Bool = false) async throws -> PositronQuotaSnapshot {
        let path = refresh ? "/v1/quotas?refresh=true" : "/v1/quotas"
        let req = try buildRequest(baseURL: baseURL, path: path, method: "GET", token: token)
        return try await execute(req, as: PositronQuotaSnapshot.self)
    }

    public func fetchProjects(baseURL: String, token: String) async throws -> [PositronProjectInfo] {
        struct Wrapper: Decodable { let projects: [PositronProjectInfo] }
        let req = try buildRequest(baseURL: baseURL, path: "/v1/projects", method: "GET", token: token)
        return try await execute(req, as: Wrapper.self).projects
    }

    public func addProject(baseURL: String, token: String, path: String, displayName: String? = nil, slug: String? = nil) async throws -> PositronProjectInfo {
        struct Body: Encodable {
            let path: String
            let display_name: String?
            let slug: String?
        }
        let req = try buildRequest(baseURL: baseURL, path: "/v1/projects", method: "POST", token: token, body: Body(path: path, display_name: displayName, slug: slug))
        return try await execute(req, as: PositronProjectInfo.self)
    }

    public func createProject(baseURL: String, token: String, name: String, slug: String? = nil) async throws -> PositronProjectInfo {
        struct Body: Encodable {
            let name: String
            let slug: String?
        }
        let req = try buildRequest(baseURL: baseURL, path: "/v1/projects/create", method: "POST", token: token, body: Body(name: name, slug: slug))
        return try await execute(req, as: PositronProjectInfo.self)
    }

    public func listMissions(baseURL: String, token: String, limit: Int = 50) async throws -> [PositronMission] {
        struct Wrapper: Decodable { let missions: [PositronMission] }
        let req = try buildRequest(baseURL: baseURL, path: "/v1/missions?limit=\(limit)", method: "GET", token: token)
        return try await execute(req, as: Wrapper.self).missions
    }

    public func createMission(baseURL: String, token: String, payload: PositronCreateMissionRequest) async throws -> PositronMission {
        let req = try buildRequest(baseURL: baseURL, path: "/v1/missions", method: "POST", token: token, body: payload)
        return try await execute(req, as: PositronMission.self)
    }

    public func getMission(baseURL: String, token: String, id: String) async throws -> PositronMission {
        let req = try buildRequest(baseURL: baseURL, path: "/v1/missions/\(id)", method: "GET", token: token)
        return try await execute(req, as: PositronMission.self)
    }

    public func getDiff(baseURL: String, token: String, id: String) async throws -> PositronDiffResponse {
        let req = try buildRequest(baseURL: baseURL, path: "/v1/missions/\(id)/diff", method: "GET", token: token)
        return try await execute(req, as: PositronDiffResponse.self)
    }

    public func sendFollowUp(baseURL: String, token: String, id: String, prompt: String) async throws -> PositronMission {
        struct Body: Encodable { let prompt: String }
        let req = try buildRequest(baseURL: baseURL, path: "/v1/missions/\(id)/prompt", method: "POST", token: token, body: Body(prompt: prompt))
        return try await execute(req, as: PositronMission.self)
    }

    public func approve(baseURL: String, token: String, id: String, decision: PositronApprovalDecision) async throws {
        let req = try buildRequest(baseURL: baseURL, path: "/v1/missions/\(id)/approve", method: "POST", token: token, body: decision)
        try await executeVoid(req)
    }

    public func cancel(baseURL: String, token: String, id: String) async throws {
        let req = try buildRequest(baseURL: baseURL, path: "/v1/missions/\(id)/cancel", method: "POST", token: token)
        try await executeVoid(req)
    }

    public func mergeWorktree(baseURL: String, token: String, id: String) async throws {
        let req = try buildRequest(baseURL: baseURL, path: "/v1/missions/\(id)/worktree/merge", method: "POST", token: token)
        try await executeVoid(req)
    }

    public func discardWorktree(baseURL: String, token: String, id: String) async throws {
        let req = try buildRequest(baseURL: baseURL, path: "/v1/missions/\(id)/worktree/discard", method: "POST", token: token)
        try await executeVoid(req)
    }

    public func pushCloudSession(
        baseURL: String,
        token: String,
        supabaseURL: String,
        anonKey: String,
        accessToken: String,
        userId: String
    ) async throws {
        struct Body: Encodable {
            let supabase_url: String
            let supabase_anon_key: String
            let access_token: String
            let user_id: String
        }
        let req = try buildRequest(
            baseURL: baseURL,
            path: "/v1/cloud/session",
            method: "POST",
            token: token,
            body: Body(supabase_url: supabaseURL, supabase_anon_key: anonKey, access_token: accessToken, user_id: userId)
        )
        try await executeVoid(req)
    }

    public func triggerCloudSync(baseURL: String, token: String) async throws {
        let req = try buildRequest(baseURL: baseURL, path: "/v1/cloud/sync", method: "POST", token: token)
        try await executeVoid(req)
    }

    public func recommendRoute(baseURL: String, token: String, prompt: String, mode: PositronExecutionMode) async throws -> PositronRouteRecommendation {
        struct Body: Encodable {
            let prompt: String
            let mode: PositronExecutionMode
        }
        let req = try buildRequest(baseURL: baseURL, path: "/v1/router/recommend", method: "POST", token: token, body: Body(prompt: prompt, mode: mode))
        return try await execute(req, as: PositronRouteRecommendation.self)
    }

    public func handoffMission(baseURL: String, token: String, id: String, request: PositronHandoffRequest) async throws -> PositronMission {
        let req = try buildRequest(baseURL: baseURL, path: "/v1/missions/\(id)/handoff", method: "POST", token: token, body: request)
        return try await execute(req, as: PositronMission.self)
    }

    public func makeStreamWebSocketTask(baseURL: String, token: String, missionId: String) throws -> URLSessionWebSocketTask {
        let trimmed = baseURL.trimmingCharacters(in: .whitespacesAndNewlines).trimmingCharacters(in: CharacterSet(charactersIn: "/"))
        let wsBase: String
        if trimmed.hasPrefix("https://") {
            wsBase = "wss://" + trimmed.dropFirst("https://".count)
        } else if trimmed.hasPrefix("http://") {
            wsBase = "ws://" + trimmed.dropFirst("http://".count)
        } else {
            wsBase = "ws://" + trimmed
        }
        guard var comps = URLComponents(string: "\(wsBase)/v1/missions/\(missionId)/stream") else {
            throw PositronClientError.invalidURL(trimmed)
        }
        comps.queryItems = [URLQueryItem(name: "token", value: token)]
        guard let url = comps.url else {
            throw PositronClientError.invalidURL(trimmed)
        }
        return session.webSocketTask(with: url)
    }

    // MARK: - Lean Supabase Control Plane (Untyped execute() -> res.data)

    public func fetchCloudNodes() async throws -> [PositronCloudNodeRow] {
        let res = try await SupabaseService.shared.client
            .from("positron_nodes")
            .select("device_key,display_name,platform,daemon_version,status,lan_host,lan_port,projects_json,providers_json,quota_snapshot_json,quota_updated_at,last_seen_at")
            .order("last_seen_at", ascending: false)
            .execute()
        return try decoder.decode([PositronCloudNodeRow].self, from: res.data)
    }

    public func fetchCloudMissions(limit: Int = 25) async throws -> [PositronCloudMissionRow] {
        let res = try await SupabaseService.shared.client
            .from("positron_missions")
            .select("id,target_node_key,source_device_key,source_device_name,project_slug,provider,model,effort,execution_mode,worktree_branch,title,prompt_text,status,pending_approval_json,approval_decision_json,summary_markdown,files_changed_json,pr_url,usage_json,is_pinned,created_at,updated_at")
            .order("updated_at", ascending: false)
            .limit(limit)
            .execute()
        return try decoder.decode([PositronCloudMissionRow].self, from: res.data)
    }

    public func createCloudMission(
        targetNodeKey: String,
        sourceDeviceKey: String,
        sourceDeviceName: String,
        projectSlug: String,
        provider: String,
        model: String?,
        mode: PositronExecutionMode,
        prompt: String
    ) async throws -> String {
        guard let userId = SupabaseService.shared.client.auth.currentUser?.id.uuidString.lowercased() else {
            throw PositronClientError.notAuthenticated
        }
        let missionId = UUID().uuidString.lowercased()
        struct InsertRow: Encodable {
            let id: String
            let user_id: String
            let target_node_key: String
            let source_device_key: String
            let source_device_name: String
            let project_slug: String
            let provider: String
            let model: String?
            let execution_mode: String
            let title: String
            let prompt_text: String
            let status: String
        }
        let cleanedTitle = prompt.replacingOccurrences(of: "\n", with: " ").trimmingCharacters(in: .whitespacesAndNewlines)
        let shortTitle = cleanedTitle.count > 64 ? String(cleanedTitle.prefix(64)) + "…" : cleanedTitle
        let row = InsertRow(
            id: missionId,
            user_id: userId,
            target_node_key: targetNodeKey,
            source_device_key: sourceDeviceKey,
            source_device_name: sourceDeviceName,
            project_slug: projectSlug,
            provider: provider,
            model: model,
            execution_mode: mode.rawValue,
            title: shortTitle,
            prompt_text: prompt,
            status: "queued"
        )
        try await SupabaseService.shared.client
            .from("positron_missions")
            .insert(row)
            .execute()

        // Wake target node cleanly via existing Edge Function (non-fatal if offline).
        await triggerRemoteDispatch(
            action: "positron_wake_node",
            sourceDeviceKey: sourceDeviceKey,
            sourceDeviceName: sourceDeviceName,
            targetDeviceKey: targetNodeKey,
            title: "Positron · \(projectSlug)",
            body: shortTitle,
            extra: ["mission_id": missionId, "project_slug": projectSlug]
        )
        return missionId
    }

    public func submitCloudApproval(missionId: String, requestId: String, decision: String) async throws {
        struct PatchPayload: Encodable {
            let approval_decision_json: PositronApprovalDecision
        }
        try await SupabaseService.shared.client
            .from("positron_missions")
            .update(PatchPayload(approval_decision_json: PositronApprovalDecision(requestId: requestId, decision: decision)))
            .eq("id", value: missionId)
            .execute()
    }

    private func triggerRemoteDispatch(
        action: String,
        sourceDeviceKey: String,
        sourceDeviceName: String,
        targetDeviceKey: String,
        title: String,
        body: String,
        extra: [String: String]
    ) async {
        guard let session = try? await SupabaseService.shared.client.auth.session else { return }
        let url = SupabaseService.shared.supabaseUrl.appendingPathComponent("functions/v1/orbit-remote-dispatch")
        var req = URLRequest(url: url)
        req.httpMethod = "POST"
        req.setValue("Bearer \(session.accessToken)", forHTTPHeaderField: "Authorization")
        req.setValue(SupabaseService.shared.supabaseAnonKey, forHTTPHeaderField: "apikey")
        req.setValue("application/json", forHTTPHeaderField: "Content-Type")
        struct DispatchBody: Encodable {
            let action: String
            let source_device_key: String
            let source_device_name: String
            let target_device_key: String
            let title: String
            let body: String
            let extra: [String: String]
        }
        req.httpBody = try? encoder.encode(DispatchBody(
            action: action,
            source_device_key: sourceDeviceKey,
            source_device_name: sourceDeviceName,
            target_device_key: targetDeviceKey,
            title: title,
            body: body,
            extra: extra
        ))
        _ = try? await self.session.data(for: req)
    }

    // MARK: - HTTP Helpers

    private func buildRequest(baseURL: String, path: String, method: String, token: String?) throws -> URLRequest {
        let trimmed = baseURL.trimmingCharacters(in: .whitespacesAndNewlines).trimmingCharacters(in: CharacterSet(charactersIn: "/"))
        guard let url = URL(string: trimmed + path) else {
            throw PositronClientError.invalidURL(trimmed + path)
        }
        var req = URLRequest(url: url)
        req.httpMethod = method
        if let token, !token.isEmpty {
            req.setValue("Bearer \(token)", forHTTPHeaderField: "Authorization")
        }
        return req
    }

    private func buildRequest<T: Encodable>(baseURL: String, path: String, method: String, token: String?, body: T) throws -> URLRequest {
        var req = try buildRequest(baseURL: baseURL, path: path, method: method, token: token)
        req.setValue("application/json", forHTTPHeaderField: "Content-Type")
        req.httpBody = try encoder.encode(body)
        return req
    }

    private func execute<T: Decodable>(_ req: URLRequest, as type: T.Type) async throws -> T {
        let (data, response) = try await session.data(for: req)
        if let http = response as? HTTPURLResponse, http.statusCode >= 300 {
            let msg = String(data: data, encoding: .utf8) ?? "Unknown error"
            throw PositronClientError.httpError(http.statusCode, msg)
        }
        return try decoder.decode(type, from: data)
    }

    private func executeVoid(_ req: URLRequest) async throws {
        let (data, response) = try await session.data(for: req)
        if let http = response as? HTTPURLResponse, http.statusCode >= 300 {
            let msg = String(data: data, encoding: .utf8) ?? "Unknown error"
            throw PositronClientError.httpError(http.statusCode, msg)
        }
    }
}
