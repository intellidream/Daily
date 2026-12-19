package com.intellidream.daily.model

import kotlinx.serialization.SerialName
import kotlinx.serialization.Serializable

@Serializable
enum class PositronExecutionMode(val wireValue: String, val displayName: String, val shortName: String) {
    @SerialName("plan")
    PLAN("plan", "Plan Only", "Plan"),

    @SerialName("safe-worktree")
    SAFE_WORKTREE("safe-worktree", "Safe Worktree", "Worktree"),

    @SerialName("auto-sandbox")
    AUTO_SANDBOX("auto-sandbox", "Auto Sandbox", "Auto");

    companion object {
        fun fromWire(raw: String?): PositronExecutionMode =
            entries.firstOrNull { it.wireValue.equals(raw, ignoreCase = true) } ?: SAFE_WORKTREE
    }
}

@Serializable
enum class PositronMissionStatus(val wireValue: String, val displayName: String) {
    @SerialName("queued")
    QUEUED("queued", "Queued"),

    @SerialName("running")
    RUNNING("running", "Running"),

    @SerialName("awaiting_approval")
    AWAITING_APPROVAL("awaiting_approval", "Needs Approval"),

    @SerialName("completed")
    COMPLETED("completed", "Completed"),

    @SerialName("failed")
    FAILED("failed", "Failed"),

    @SerialName("cancelled")
    CANCELLED("cancelled", "Cancelled");

    val isTerminal: Boolean
        get() = this == COMPLETED || this == FAILED || this == CANCELLED

    val isActive: Boolean
        get() = this == QUEUED || this == RUNNING || this == AWAITING_APPROVAL

    companion object {
        fun fromWire(raw: String?): PositronMissionStatus =
            entries.firstOrNull { it.wireValue.equals(raw, ignoreCase = true) } ?: QUEUED
    }
}

@Serializable
data class PositronHealthResponse(
    val status: String = "ok",
    @SerialName("node_key") val nodeKey: String? = null,
    @SerialName("display_name") val displayName: String? = null,
    val platform: String = "",
    @SerialName("daemon_version") val daemonVersion: String = "",
    @SerialName("uptime_sec") val uptimeSec: Long? = null,
    @SerialName("active_missions") val activeMissions: Int? = null,
    @SerialName("lan_port") val lanPort: Int? = null
)

@Serializable
data class PositronModelInfo(
    val id: String,
    val name: String,
    val group: String? = null,
    val efforts: List<String>? = null
)

@Serializable
data class PositronProviderInfo(
    val id: String,
    val name: String,
    val available: Boolean = false,
    val version: String? = null,
    @SerialName("binary_path") val binaryPath: String? = null,
    val models: List<PositronModelInfo>? = null,
    @SerialName("supports_acp") val supportsAcp: Boolean? = null,
    @SerialName("supports_quota") val supportsQuota: Boolean? = null,
    val notes: String? = null
)

@Serializable
data class PositronQuotaBucket(
    val id: String,
    val name: String = "",
    val description: String? = null,
    val window: String = "",
    @SerialName("remaining_fraction") val remainingFraction: Double = 0.0,
    @SerialName("reset_time") val resetTime: String? = null
) {
    val remainingPercent: Int
        get() = (remainingFraction.coerceIn(0.0, 1.0) * 100.0).toInt()
}

@Serializable
data class PositronQuotaGroup(
    val name: String,
    val description: String? = null,
    val buckets: List<PositronQuotaBucket> = emptyList()
)

@Serializable
data class PositronProviderQuota(
    val provider: String,
    val source: String = "",
    val description: String? = null,
    val groups: List<PositronQuotaGroup>? = null,
    val error: String? = null
)

@Serializable
data class PositronQuotaSnapshot(
    @SerialName("collected_at") val collectedAt: String? = null,
    val providers: List<PositronProviderQuota> = emptyList()
) {
    val geminiFiveHourPct: Int?
        get() = bucket("gemini-5h")?.remainingPercent

    val geminiWeeklyPct: Int?
        get() = bucket("gemini-weekly")?.remainingPercent

    val thirdPartyFiveHourPct: Int?
        get() = bucket("3p-5h")?.remainingPercent

    val thirdPartyWeeklyPct: Int?
        get() = bucket("3p-weekly")?.remainingPercent

    fun bucket(id: String): PositronQuotaBucket? {
        for (p in providers) {
            for (g in p.groups.orEmpty()) {
                val found = g.buckets.firstOrNull { it.id == id }
                if (found != null) return found
            }
        }
        return null
    }
}

@Serializable
data class PositronProjectInfo(
    val slug: String,
    @SerialName("display_name") val displayName: String,
    val path: String? = null,
    @SerialName("default_branch") val defaultBranch: String? = null,
    @SerialName("current_branch") val currentBranch: String? = null,
    @SerialName("is_dirty") val isDirty: Boolean? = null,
    @SerialName("active_worktrees") val activeWorktrees: Int? = null
)

@Serializable
data class PositronFileChange(
    val path: String,
    val status: String = "modified",
    val additions: Int = 0,
    val deletions: Int = 0
)

@Serializable
data class PositronUsageMetrics(
    @SerialName("input_tokens") val inputTokens: Long? = null,
    @SerialName("output_tokens") val outputTokens: Long? = null,
    @SerialName("thinking_tokens") val thinkingTokens: Long? = null,
    @SerialName("cache_read_tokens") val cacheReadTokens: Long? = null,
    @SerialName("total_tokens") val totalTokens: Long? = null,
    @SerialName("estimated_cost_usd") val estimatedCostUsd: Double? = null,
    @SerialName("context_used") val contextUsed: Long? = null,
    @SerialName("context_size") val contextSize: Long? = null
)

@Serializable
data class PositronApprovalOption(
    @SerialName("option_id") val optionId: String,
    val name: String,
    val kind: String = ""
)

@Serializable
data class PositronPendingApproval(
    @SerialName("request_id") val requestId: String,
    val kind: String = "tool",
    val title: String = "Approval required",
    @SerialName("command_preview") val commandPreview: String? = null,
    @SerialName("risk_level") val riskLevel: String? = null,
    val options: List<PositronApprovalOption>? = null,
    @SerialName("expires_at") val expiresAt: String? = null
)

@Serializable
data class PositronApprovalDecision(
    @SerialName("request_id") val requestId: String,
    val decision: String, // allow | allow_session | deny
    @SerialName("option_id") val optionId: String? = null
)

@Serializable
data class PositronTurnRecord(
    val index: Int = 0,
    val prompt: String = "",
    val response: String? = null,
    val thoughts: String? = null,
    @SerialName("stop_reason") val stopReason: String? = null,
    val error: String? = null,
    val usage: PositronUsageMetrics? = null,
    @SerialName("started_at") val startedAt: String? = null,
    @SerialName("ended_at") val endedAt: String? = null
)

@Serializable
data class PositronMission(
    val id: String,
    @SerialName("project_slug") val projectSlug: String = "",
    @SerialName("project_path") val projectPath: String? = null,
    val provider: String = "antigravity",
    @SerialName("session_id") val sessionId: String? = null,
    val model: String? = null,
    val effort: String? = null,
    val mode: PositronExecutionMode = PositronExecutionMode.SAFE_WORKTREE,
    @SerialName("use_worktree") val useWorktree: Boolean? = null,
    @SerialName("worktree_path") val worktreePath: String? = null,
    @SerialName("worktree_branch") val worktreeBranch: String? = null,
    @SerialName("base_commit") val baseCommit: String? = null,
    val title: String? = null,
    @SerialName("prompt_text") val promptText: String = "",
    @SerialName("source_device_key") val sourceDeviceKey: String? = null,
    @SerialName("source_device_name") val sourceDeviceName: String? = null,
    val status: PositronMissionStatus = PositronMissionStatus.QUEUED,
    @SerialName("pending_approval") val pendingApproval: PositronPendingApproval? = null,
    @SerialName("summary_markdown") val summaryMarkdown: String? = null,
    @SerialName("files_changed") val filesChanged: List<PositronFileChange>? = null,
    val usage: PositronUsageMetrics? = null,
    val turns: List<PositronTurnRecord>? = null,
    @SerialName("error_message") val errorMessage: String? = null,
    @SerialName("is_pinned") val isPinned: Boolean? = null,
    @SerialName("created_at") val createdAt: String? = null,
    @SerialName("updated_at") val updatedAt: String? = null
) {
    val displayTitle: String
        get() {
            val t = title?.trim()
            if (!t.isNullOrEmpty()) return t
            val cleaned = promptText.replace("\n", " ").trim()
            return if (cleaned.length > 56) cleaned.take(56) + "…" else cleaned
        }

    val isWaitingApproval: Boolean
        get() = status == PositronMissionStatus.AWAITING_APPROVAL && pendingApproval != null
}

@Serializable
data class PositronDiffResponse(
    @SerialName("mission_id") val missionId: String,
    val branch: String? = null,
    @SerialName("base_commit") val baseCommit: String? = null,
    @SerialName("files_changed") val filesChanged: List<PositronFileChange> = emptyList(),
    @SerialName("unified_diff") val unifiedDiff: String = "",
    val truncated: Boolean = false
)

@Serializable
data class PositronCreateMissionRequest(
    @SerialName("project_slug") val projectSlug: String,
    val provider: String = "antigravity",
    val model: String? = null,
    val effort: String? = null,
    val mode: PositronExecutionMode = PositronExecutionMode.SAFE_WORKTREE,
    @SerialName("use_worktree") val useWorktree: Boolean = true,
    val prompt: String,
    @SerialName("source_device_key") val sourceDeviceKey: String? = null,
    @SerialName("source_device_name") val sourceDeviceName: String? = null
)

@Serializable
data class PositronAddProjectRequest(
    val path: String,
    @SerialName("display_name") val displayName: String? = null,
    val slug: String? = null
)

@Serializable
data class PositronCreateProjectRequest(
    val name: String,
    val slug: String? = null
)

@Serializable
data class PositronCloudNodeRow(
    @SerialName("device_key") val deviceKey: String,
    @SerialName("display_name") val displayName: String,
    val platform: String = "",
    @SerialName("daemon_version") val daemonVersion: String = "",
    val status: String = "offline",
    @SerialName("lan_host") val lanHost: String? = null,
    @SerialName("lan_port") val lanPort: Int? = null,
    @SerialName("projects_json") val projectsJson: List<PositronProjectInfo>? = null,
    @SerialName("providers_json") val providersJson: List<PositronProviderInfo>? = null,
    @SerialName("quota_snapshot_json") val quotaSnapshotJson: PositronQuotaSnapshot? = null,
    @SerialName("quota_updated_at") val quotaUpdatedAt: String? = null,
    @SerialName("last_seen_at") val lastSeenAt: String? = null
) {
    val isOnline: Boolean
        get() = status.equals("online", ignoreCase = true)
}

@Serializable
data class PositronCloudMissionRow(
    val id: String,
    @SerialName("target_node_key") val targetNodeKey: String = "",
    @SerialName("source_device_key") val sourceDeviceKey: String = "",
    @SerialName("source_device_name") val sourceDeviceName: String = "",
    @SerialName("project_slug") val projectSlug: String = "",
    val provider: String = "antigravity",
    val model: String? = null,
    val effort: String? = null,
    @SerialName("execution_mode") val executionMode: PositronExecutionMode = PositronExecutionMode.SAFE_WORKTREE,
    @SerialName("worktree_branch") val worktreeBranch: String? = null,
    val title: String? = null,
    @SerialName("prompt_text") val promptText: String = "",
    val status: PositronMissionStatus = PositronMissionStatus.QUEUED,
    @SerialName("pending_approval_json") val pendingApprovalJson: PositronPendingApproval? = null,
    @SerialName("approval_decision_json") val approvalDecisionJson: PositronApprovalDecision? = null,
    @SerialName("summary_markdown") val summaryMarkdown: String? = null,
    @SerialName("files_changed_json") val filesChangedJson: List<PositronFileChange>? = null,
    @SerialName("pr_url") val prUrl: String? = null,
    @SerialName("usage_json") val usageJson: PositronUsageMetrics? = null,
    @SerialName("is_pinned") val isPinned: Boolean? = null,
    @SerialName("created_at") val createdAt: String? = null,
    @SerialName("updated_at") val updatedAt: String? = null
) {
    fun toMission(): PositronMission = PositronMission(
        id = id,
        projectSlug = projectSlug,
        provider = provider,
        model = model,
        effort = effort,
        mode = executionMode,
        useWorktree = true,
        worktreeBranch = worktreeBranch,
        title = title,
        promptText = promptText,
        sourceDeviceKey = sourceDeviceKey,
        sourceDeviceName = sourceDeviceName,
        status = status,
        pendingApproval = pendingApprovalJson,
        summaryMarkdown = summaryMarkdown,
        filesChanged = filesChangedJson,
        usage = usageJson,
        isPinned = isPinned,
        createdAt = createdAt,
        updatedAt = updatedAt
    )
}

@Serializable
data class PositronCloudMissionInsert(
    val id: String,
    @SerialName("user_id") val userId: String,
    @SerialName("target_node_key") val targetNodeKey: String,
    @SerialName("source_device_key") val sourceDeviceKey: String,
    @SerialName("source_device_name") val sourceDeviceName: String,
    @SerialName("project_slug") val projectSlug: String,
    val provider: String,
    val model: String? = null,
    @SerialName("execution_mode") val executionMode: String,
    val title: String,
    @SerialName("prompt_text") val promptText: String,
    val status: String = "queued"
)

@Serializable
data class PositronCachedSnapshot(
    val nodes: List<PositronCloudNodeRow> = emptyList(),
    val projects: List<PositronProjectInfo> = emptyList(),
    val providers: List<PositronProviderInfo> = emptyList(),
    val quotas: PositronQuotaSnapshot? = null,
    val missions: List<PositronMission> = emptyList(),
    val updatedAtMs: Long = 0L
)

@Serializable
data class PositronRouteRequest(
    val prompt: String,
    val mode: PositronExecutionMode = PositronExecutionMode.SAFE_WORKTREE
)

@Serializable
data class PositronRouteRecommendation(
    val provider: String,
    val model: String? = null,
    val tier: String = "warp",
    val reason: String = "",
    @SerialName("fallback_providers") val fallbackProviders: List<String> = emptyList()
)

@Serializable
data class PositronHandoffRequest(
    @SerialName("target_provider") val targetProvider: String,
    @SerialName("target_model") val targetModel: String? = null,
    val note: String? = null
)
