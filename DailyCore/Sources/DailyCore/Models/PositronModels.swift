import Foundation

// MARK: - Core Enums

public enum PositronExecutionMode: String, Codable, CaseIterable, Identifiable, Sendable {
    case plan = "plan"
    case safeWorktree = "safe-worktree"
    case autoSandbox = "auto-sandbox"

    public var id: String { rawValue }

    public var displayName: String {
        switch self {
        case .plan: return "Plan Only"
        case .safeWorktree: return "Safe Worktree"
        case .autoSandbox: return "Auto Sandbox"
        }
    }

    public var shortName: String {
        switch self {
        case .plan: return "Plan"
        case .safeWorktree: return "Worktree"
        case .autoSandbox: return "Auto"
        }
    }

    public var iconName: String {
        switch self {
        case .plan: return "doc.text.magnifyingglass"
        case .safeWorktree: return "arrow.triangle.branch"
        case .autoSandbox: return "bolt.shield.fill"
        }
    }
}

public enum PositronMissionStatus: String, Codable, CaseIterable, Sendable {
    case queued = "queued"
    case running = "running"
    case awaitingApproval = "awaiting_approval"
    case completed = "completed"
    case failed = "failed"
    case cancelled = "cancelled"

    public var displayName: String {
        switch self {
        case .queued: return "Queued"
        case .running: return "Running"
        case .awaitingApproval: return "Needs Approval"
        case .completed: return "Completed"
        case .failed: return "Failed"
        case .cancelled: return "Cancelled"
        }
    }

    public var iconName: String {
        switch self {
        case .queued: return "clock.fill"
        case .running: return "sparkles"
        case .awaitingApproval: return "hand.raised.fill"
        case .completed: return "checkmark.circle.fill"
        case .failed: return "exclamationmark.triangle.fill"
        case .cancelled: return "xmark.circle.fill"
        }
    }

    public var isTerminal: Bool {
        self == .completed || self == .failed || self == .cancelled
    }
}

// MARK: - OAP/1 DTOs

public struct PositronHealthResponse: Codable, Equatable, Sendable {
    public let status: String
    public let nodeKey: String?
    public let displayName: String?
    public let platform: String
    public let daemonVersion: String
    public let uptimeSec: Int64?
    public let activeMissions: Int?
    public let lanPort: Int?

    enum CodingKeys: String, CodingKey {
        case status
        case nodeKey = "node_key"
        case displayName = "display_name"
        case platform
        case daemonVersion = "daemon_version"
        case uptimeSec = "uptime_sec"
        case activeMissions = "active_missions"
        case lanPort = "lan_port"
    }
}

public struct PositronModelInfo: Codable, Identifiable, Equatable, Hashable, Sendable {
    public let id: String
    public let name: String
    public let group: String?
    public let efforts: [String]?

    public init(id: String, name: String, group: String? = nil, efforts: [String]? = nil) {
        self.id = id
        self.name = name
        self.group = group
        self.efforts = efforts
    }
}

public struct PositronProviderInfo: Codable, Identifiable, Equatable, Sendable {
    public let id: String
    public let name: String
    public let available: Bool
    public let version: String?
    public let binaryPath: String?
    public let models: [PositronModelInfo]?
    public let supportsACP: Bool?
    public let supportsQuota: Bool?
    public let notes: String?

    enum CodingKeys: String, CodingKey {
        case id, name, available, version, models, notes
        case binaryPath = "binary_path"
        case supportsACP = "supports_acp"
        case supportsQuota = "supports_quota"
    }
}

public struct PositronQuotaBucket: Codable, Identifiable, Equatable, Sendable {
    public let id: String
    public let name: String
    public let description: String?
    public let window: String
    public let remainingFraction: Double
    public let resetTime: String?

    enum CodingKeys: String, CodingKey {
        case id, name, description, window
        case remainingFraction = "remaining_fraction"
        case resetTime = "reset_time"
    }

    public var remainingPercent: Int {
        Int((min(max(remainingFraction, 0), 1) * 100.0).rounded())
    }
}

public struct PositronQuotaGroup: Codable, Identifiable, Equatable, Sendable {
    public var id: String { name }
    public let name: String
    public let description: String?
    public let buckets: [PositronQuotaBucket]
}

public struct PositronProviderQuota: Codable, Identifiable, Equatable, Sendable {
    public var id: String { provider }
    public let provider: String
    public let source: String
    public let description: String?
    public let groups: [PositronQuotaGroup]?
    public let error: String?
}

public struct PositronQuotaSnapshot: Codable, Equatable, Sendable {
    public let collectedAt: String?
    public let providers: [PositronProviderQuota]

    enum CodingKeys: String, CodingKey {
        case collectedAt = "collected_at"
        case providers
    }

    public init(collectedAt: String? = nil, providers: [PositronProviderQuota] = []) {
        self.collectedAt = collectedAt
        self.providers = providers
    }

    /// Convenience lookup for primary Gemini 5h & weekly percentages.
    public var geminiFiveHourPct: Int? {
        bucket(id: "gemini-5h")?.remainingPercent
    }

    public var geminiWeeklyPct: Int? {
        bucket(id: "gemini-weekly")?.remainingPercent
    }

    public var thirdPartyFiveHourPct: Int? {
        bucket(id: "3p-5h")?.remainingPercent
    }

    public func bucket(id: String) -> PositronQuotaBucket? {
        for p in providers {
            for g in (p.groups ?? []) {
                if let b = g.buckets.first(where: { $0.id == id }) {
                    return b
                }
            }
        }
        return nil
    }
}

public struct PositronProjectInfo: Codable, Identifiable, Equatable, Hashable, Sendable {
    public var id: String { slug }
    public let slug: String
    public let displayName: String
    public let path: String?
    public let defaultBranch: String?
    public let currentBranch: String?
    public let isDirty: Bool?
    public let activeWorktrees: Int?

    enum CodingKeys: String, CodingKey {
        case slug
        case displayName = "display_name"
        case path
        case defaultBranch = "default_branch"
        case currentBranch = "current_branch"
        case isDirty = "is_dirty"
        case activeWorktrees = "active_worktrees"
    }

    public init(slug: String, displayName: String, path: String? = nil, defaultBranch: String? = nil, currentBranch: String? = nil, isDirty: Bool? = nil, activeWorktrees: Int? = nil) {
        self.slug = slug
        self.displayName = displayName
        self.path = path
        self.defaultBranch = defaultBranch
        self.currentBranch = currentBranch
        self.isDirty = isDirty
        self.activeWorktrees = activeWorktrees
    }
}

public struct PositronFileChange: Codable, Identifiable, Equatable, Sendable {
    public var id: String { path }
    public let path: String
    public let status: String
    public let additions: Int
    public let deletions: Int
}

public struct PositronUsageMetrics: Codable, Equatable, Sendable {
    public let inputTokens: Int64?
    public let outputTokens: Int64?
    public let thinkingTokens: Int64?
    public let cacheReadTokens: Int64?
    public let totalTokens: Int64?
    public let estimatedCostUsd: Double?
    public let contextUsed: Int64?
    public let contextSize: Int64?

    enum CodingKeys: String, CodingKey {
        case inputTokens = "input_tokens"
        case outputTokens = "output_tokens"
        case thinkingTokens = "thinking_tokens"
        case cacheReadTokens = "cache_read_tokens"
        case totalTokens = "total_tokens"
        case estimatedCostUsd = "estimated_cost_usd"
        case contextUsed = "context_used"
        case contextSize = "context_size"
    }

    public init(inputTokens: Int64? = 0, outputTokens: Int64? = 0, thinkingTokens: Int64? = 0, cacheReadTokens: Int64? = 0, totalTokens: Int64? = 0, estimatedCostUsd: Double? = nil, contextUsed: Int64? = nil, contextSize: Int64? = nil) {
        self.inputTokens = inputTokens
        self.outputTokens = outputTokens
        self.thinkingTokens = thinkingTokens
        self.cacheReadTokens = cacheReadTokens
        self.totalTokens = totalTokens
        self.estimatedCostUsd = estimatedCostUsd
        self.contextUsed = contextUsed
        self.contextSize = contextSize
    }
}

public struct PositronApprovalOption: Codable, Identifiable, Equatable, Sendable {
    public var id: String { optionId }
    public let optionId: String
    public let name: String
    public let kind: String

    enum CodingKeys: String, CodingKey {
        case optionId = "option_id"
        case name, kind
    }
}

public struct PositronPendingApproval: Codable, Equatable, Sendable {
    public let requestId: String
    public let kind: String
    public let title: String
    public let commandPreview: String?
    public let riskLevel: String?
    public let options: [PositronApprovalOption]?
    public let expiresAt: String?

    enum CodingKeys: String, CodingKey {
        case requestId = "request_id"
        case kind, title
        case commandPreview = "command_preview"
        case riskLevel = "risk_level"
        case options
        case expiresAt = "expires_at"
    }
}

public struct PositronApprovalDecision: Codable, Equatable, Sendable {
    public let requestId: String
    public let decision: String // allow | allow_session | deny
    public let optionId: String?

    enum CodingKeys: String, CodingKey {
        case requestId = "request_id"
        case decision
        case optionId = "option_id"
    }

    public init(requestId: String, decision: String, optionId: String? = nil) {
        self.requestId = requestId
        self.decision = decision
        self.optionId = optionId
    }
}

public struct PositronTurnRecord: Codable, Identifiable, Equatable, Sendable {
    public var id: Int { index }
    public let index: Int
    public let prompt: String
    public var response: String?
    public var thoughts: String?
    public let stopReason: String?
    public let error: String?
    public let usage: PositronUsageMetrics?
    public let startedAt: String?
    public let endedAt: String?

    enum CodingKeys: String, CodingKey {
        case index, prompt, response, thoughts, error, usage
        case stopReason = "stop_reason"
        case startedAt = "started_at"
        case endedAt = "ended_at"
    }
}

public struct PositronMission: Codable, Identifiable, Equatable, Sendable {
    public let id: String
    public let projectSlug: String
    public let projectPath: String?
    public let provider: String
    public let sessionId: String?
    public let model: String?
    public let effort: String?
    public let mode: PositronExecutionMode
    public let useWorktree: Bool?
    public let worktreePath: String?
    public let worktreeBranch: String?
    public let baseCommit: String?
    public let title: String?
    public let promptText: String
    public let sourceDeviceKey: String?
    public let sourceDeviceName: String?
    public var status: PositronMissionStatus
    public var pendingApproval: PositronPendingApproval?
    public var summaryMarkdown: String?
    public var filesChanged: [PositronFileChange]?
    public var usage: PositronUsageMetrics?
    public var turns: [PositronTurnRecord]?
    public var errorMessage: String?
    public let isPinned: Bool?
    public let createdAt: String?
    public let updatedAt: String?

    enum CodingKeys: String, CodingKey {
        case id, provider, model, effort, mode, title, status, usage, turns
        case projectSlug = "project_slug"
        case projectPath = "project_path"
        case sessionId = "session_id"
        case useWorktree = "use_worktree"
        case worktreePath = "worktree_path"
        case worktreeBranch = "worktree_branch"
        case baseCommit = "base_commit"
        case promptText = "prompt_text"
        case sourceDeviceKey = "source_device_key"
        case sourceDeviceName = "source_device_name"
        case pendingApproval = "pending_approval"
        case summaryMarkdown = "summary_markdown"
        case filesChanged = "files_changed"
        case errorMessage = "error_message"
        case isPinned = "is_pinned"
        case createdAt = "created_at"
        case updatedAt = "updated_at"
    }

    public var displayTitle: String {
        if let t = title?.trimmingCharacters(in: .whitespacesAndNewlines), !t.isEmpty {
            return t
        }
        let cleaned = promptText.replacingOccurrences(of: "\n", with: " ").trimmingCharacters(in: .whitespacesAndNewlines)
        return cleaned.count > 56 ? String(cleaned.prefix(56)) + "…" : cleaned
    }
}

public struct PositronDiffResponse: Codable, Equatable, Sendable {
    public let missionId: String
    public let branch: String?
    public let baseCommit: String?
    public let filesChanged: [PositronFileChange]
    public let unifiedDiff: String
    public let truncated: Bool

    enum CodingKeys: String, CodingKey {
        case branch, truncated
        case missionId = "mission_id"
        case baseCommit = "base_commit"
        case filesChanged = "files_changed"
        case unifiedDiff = "unified_diff"
    }
}

public struct PositronCreateMissionRequest: Encodable, Sendable {
    public let projectSlug: String
    public let provider: String
    public let model: String?
    public let effort: String?
    public let mode: PositronExecutionMode
    public let useWorktree: Bool
    public let prompt: String
    public let sourceDeviceKey: String?
    public let sourceDeviceName: String?

    enum CodingKeys: String, CodingKey {
        case provider, model, effort, mode, prompt
        case projectSlug = "project_slug"
        case useWorktree = "use_worktree"
        case sourceDeviceKey = "source_device_key"
        case sourceDeviceName = "source_device_name"
    }

    public init(
        projectSlug: String,
        provider: String = "antigravity",
        model: String? = nil,
        effort: String? = nil,
        mode: PositronExecutionMode = .safeWorktree,
        useWorktree: Bool = true,
        prompt: String,
        sourceDeviceKey: String? = nil,
        sourceDeviceName: String? = nil
    ) {
        self.projectSlug = projectSlug
        self.provider = provider
        self.model = model
        self.effort = effort
        self.mode = mode
        self.useWorktree = useWorktree
        self.prompt = prompt
        self.sourceDeviceKey = sourceDeviceKey
        self.sourceDeviceName = sourceDeviceName
    }
}

public struct PositronToolActivity: Identifiable, Equatable, Sendable {
    public let id: String
    public let title: String
    public let kind: String?
    public var input: String?
    public var output: String?
    public var status: String // running | completed | failed

    public init(id: String, title: String, kind: String? = nil, input: String? = nil, output: String? = nil, status: String = "running") {
        self.id = id
        self.title = title
        self.kind = kind
        self.input = input
        self.output = output
        self.status = status
    }
}

// MARK: - Lean Supabase Control Plane Rows

public struct PositronCloudNodeRow: Codable, Identifiable, Equatable, Sendable {
    public var id: String { deviceKey }
    public let deviceKey: String
    public let displayName: String
    public let platform: String
    public let daemonVersion: String
    public let status: String
    public let lanHost: String?
    public let lanPort: Int?
    public let projectsJson: [PositronProjectInfo]?
    public let providersJson: [PositronProviderInfo]?
    public let quotaSnapshotJson: PositronQuotaSnapshot?
    public let quotaUpdatedAt: String?
    public let lastSeenAt: String?

    enum CodingKeys: String, CodingKey {
        case platform, status
        case deviceKey = "device_key"
        case displayName = "display_name"
        case daemonVersion = "daemon_version"
        case lanHost = "lan_host"
        case lanPort = "lan_port"
        case projectsJson = "projects_json"
        case providersJson = "providers_json"
        case quotaSnapshotJson = "quota_snapshot_json"
        case quotaUpdatedAt = "quota_updated_at"
        case lastSeenAt = "last_seen_at"
    }
}

public struct PositronCloudMissionRow: Codable, Identifiable, Equatable, Sendable {
    public let id: String
    public let targetNodeKey: String
    public let sourceDeviceKey: String
    public let sourceDeviceName: String
    public let projectSlug: String
    public let provider: String
    public let model: String?
    public let effort: String?
    public let executionMode: PositronExecutionMode
    public let worktreeBranch: String?
    public let title: String?
    public let promptText: String
    public let status: PositronMissionStatus
    public let pendingApprovalJson: PositronPendingApproval?
    public let approvalDecisionJson: PositronApprovalDecision?
    public let summaryMarkdown: String?
    public let filesChangedJson: [PositronFileChange]?
    public let prUrl: String?
    public let usageJson: PositronUsageMetrics?
    public let isPinned: Bool?
    public let createdAt: String?
    public let updatedAt: String?

    enum CodingKeys: String, CodingKey {
        case id, provider, model, effort, title, status
        case targetNodeKey = "target_node_key"
        case sourceDeviceKey = "source_device_key"
        case sourceDeviceName = "source_device_name"
        case projectSlug = "project_slug"
        case executionMode = "execution_mode"
        case worktreeBranch = "worktree_branch"
        case promptText = "prompt_text"
        case pendingApprovalJson = "pending_approval_json"
        case approvalDecisionJson = "approval_decision_json"
        case summaryMarkdown = "summary_markdown"
        case filesChangedJson = "files_changed_json"
        case prUrl = "pr_url"
        case usageJson = "usage_json"
        case isPinned = "is_pinned"
        case createdAt = "created_at"
        case updatedAt = "updated_at"
    }

    public func toMission() -> PositronMission {
        PositronMission(
            id: id,
            projectSlug: projectSlug,
            projectPath: nil,
            provider: provider,
            sessionId: nil,
            model: model,
            effort: effort,
            mode: executionMode,
            useWorktree: true,
            worktreePath: nil,
            worktreeBranch: worktreeBranch,
            baseCommit: nil,
            title: title,
            promptText: promptText,
            sourceDeviceKey: sourceDeviceKey,
            sourceDeviceName: sourceDeviceName,
            status: status,
            pendingApproval: pendingApprovalJson,
            summaryMarkdown: summaryMarkdown,
            filesChanged: filesChangedJson,
            usage: usageJson,
            turns: nil,
            errorMessage: nil,
            isPinned: isPinned,
            createdAt: createdAt,
            updatedAt: updatedAt
        )
    }
}

/// Persisted fast cache snapshot (< 1 ms cold-start hydration across Apple platforms).
public struct PositronCachedSnapshot: Codable, Equatable, Sendable {
    public var nodes: [PositronCloudNodeRow] = []
    public var projects: [PositronProjectInfo] = []
    public var providers: [PositronProviderInfo] = []
    public var quotas: PositronQuotaSnapshot? = nil
    public var missions: [PositronMission] = []
    public var updatedAt: Date = Date()

    public init() {}
}

public struct PositronRouteRecommendation: Codable, Equatable, Sendable {
    public let provider: String
    public let model: String?
    public let tier: String // impulse | warp
    public let reason: String
    public let fallbackProviders: [String]?

    enum CodingKeys: String, CodingKey {
        case provider, model, tier, reason
        case fallbackProviders = "fallback_providers"
    }
}

public struct PositronHandoffRequest: Encodable, Sendable {
    public let targetProvider: String
    public let targetModel: String?
    public let note: String?

    enum CodingKeys: String, CodingKey {
        case targetProvider = "target_provider"
        case targetModel = "target_model"
        case note
    }

    public init(targetProvider: String, targetModel: String? = nil, note: String? = nil) {
        self.targetProvider = targetProvider
        self.targetModel = targetModel
        self.note = note
    }
}
