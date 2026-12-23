using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;

namespace Daily.Models
{
    public sealed class PositronHealthResponse
    {
        [JsonProperty("status")] public string Status { get; set; } = "ok";
        [JsonProperty("node_key")] public string? NodeKey { get; set; }
        [JsonProperty("display_name")] public string? DisplayName { get; set; }
        [JsonProperty("platform")] public string Platform { get; set; } = string.Empty;
        [JsonProperty("daemon_version")] public string DaemonVersion { get; set; } = string.Empty;
        [JsonProperty("uptime_sec")] public long? UptimeSec { get; set; }
        [JsonProperty("active_missions")] public int? ActiveMissions { get; set; }
        [JsonProperty("lan_port")] public int? LanPort { get; set; }
    }

    public sealed class PositronModelInfo
    {
        [JsonProperty("id")] public string Id { get; set; } = string.Empty;
        [JsonProperty("name")] public string Name { get; set; } = string.Empty;
        [JsonProperty("group")] public string? Group { get; set; }
        [JsonProperty("efforts")] public List<string>? Efforts { get; set; }
    }

    public sealed class PositronProviderInfo
    {
        [JsonProperty("id")] public string Id { get; set; } = string.Empty;
        [JsonProperty("name")] public string Name { get; set; } = string.Empty;
        [JsonProperty("available")] public bool Available { get; set; }
        [JsonProperty("version")] public string? Version { get; set; }
        [JsonProperty("binary_path")] public string? BinaryPath { get; set; }
        [JsonProperty("models")] public List<PositronModelInfo>? Models { get; set; }
        [JsonProperty("notes")] public string? Notes { get; set; }
    }

    public sealed class PositronQuotaBucket
    {
        [JsonProperty("id")] public string Id { get; set; } = string.Empty;
        [JsonProperty("name")] public string Name { get; set; } = string.Empty;
        [JsonProperty("description")] public string? Description { get; set; }
        [JsonProperty("window")] public string Window { get; set; } = string.Empty;
        [JsonProperty("remaining_fraction")] public double RemainingFraction { get; set; }
        [JsonProperty("reset_time")] public string? ResetTime { get; set; }

        [JsonIgnore]
        public int RemainingPercent => (int)Math.Round(Math.Clamp(RemainingFraction, 0.0, 1.0) * 100.0);
    }

    public sealed class PositronQuotaGroup
    {
        [JsonProperty("name")] public string Name { get; set; } = string.Empty;
        [JsonProperty("description")] public string? Description { get; set; }
        [JsonProperty("buckets")] public List<PositronQuotaBucket> Buckets { get; set; } = new();
    }

    public sealed class PositronProviderQuota
    {
        [JsonProperty("provider")] public string Provider { get; set; } = string.Empty;
        [JsonProperty("source")] public string Source { get; set; } = string.Empty;
        [JsonProperty("groups")] public List<PositronQuotaGroup>? Groups { get; set; }
        [JsonProperty("error")] public string? Error { get; set; }
    }

    public sealed class PositronQuotaSnapshot
    {
        [JsonProperty("collected_at")] public string? CollectedAt { get; set; }
        [JsonProperty("providers")] public List<PositronProviderQuota> Providers { get; set; } = new();

        public PositronQuotaBucket? FindBucket(string bucketId)
        {
            foreach (var p in Providers)
            {
                if (p.Groups == null) continue;
                foreach (var g in p.Groups)
                {
                    var found = g.Buckets.FirstOrDefault(b => string.Equals(b.Id, bucketId, StringComparison.OrdinalIgnoreCase));
                    if (found != null) return found;
                }
            }
            return null;
        }

        [JsonIgnore] public int? GeminiFiveHourPct => FindBucket("gemini-5h")?.RemainingPercent;
        [JsonIgnore] public int? GeminiWeeklyPct => FindBucket("gemini-weekly")?.RemainingPercent;
        [JsonIgnore] public int? ThirdPartyFiveHourPct => FindBucket("3p-5h")?.RemainingPercent;
        [JsonIgnore] public int? ThirdPartyWeeklyPct => FindBucket("3p-weekly")?.RemainingPercent;
    }

    public sealed class PositronProjectInfo
    {
        [JsonProperty("slug")] public string Slug { get; set; } = string.Empty;
        [JsonProperty("display_name")] public string DisplayName { get; set; } = string.Empty;
        [JsonProperty("path")] public string? Path { get; set; }
        [JsonProperty("default_branch")] public string? DefaultBranch { get; set; }
        [JsonProperty("current_branch")] public string? CurrentBranch { get; set; }
        [JsonProperty("is_dirty")] public bool? IsDirty { get; set; }
        [JsonProperty("active_worktrees")] public int? ActiveWorktrees { get; set; }

        [JsonIgnore] public string Label => string.IsNullOrWhiteSpace(DisplayName) ? Slug : DisplayName;
    }

    public sealed class PositronFileChange
    {
        [JsonProperty("path")] public string Path { get; set; } = string.Empty;
        [JsonProperty("status")] public string Status { get; set; } = "modified";
        [JsonProperty("additions")] public int Additions { get; set; }
        [JsonProperty("deletions")] public int Deletions { get; set; }
    }

    public sealed class PositronUsageMetrics
    {
        [JsonProperty("input_tokens")] public long? InputTokens { get; set; }
        [JsonProperty("output_tokens")] public long? OutputTokens { get; set; }
        [JsonProperty("total_tokens")] public long? TotalTokens { get; set; }
        [JsonProperty("estimated_cost_usd")] public double? EstimatedCostUsd { get; set; }
    }

    public sealed class PositronPendingApproval
    {
        [JsonProperty("request_id")] public string RequestId { get; set; } = string.Empty;
        [JsonProperty("kind")] public string Kind { get; set; } = "tool";
        [JsonProperty("title")] public string Title { get; set; } = "Approval required";
        [JsonProperty("command_preview")] public string? CommandPreview { get; set; }
        [JsonProperty("risk_level")] public string? RiskLevel { get; set; }
        [JsonProperty("expires_at")] public string? ExpiresAt { get; set; }
    }

    public sealed class PositronApprovalDecision
    {
        [JsonProperty("request_id")] public string RequestId { get; set; } = string.Empty;
        [JsonProperty("decision")] public string Decision { get; set; } = "allow";
        [JsonProperty("option_id")] public string? OptionId { get; set; }
    }

    public sealed class PositronTurnRecord
    {
        [JsonProperty("id")] public string Id { get; set; } = string.Empty;
        [JsonProperty("prompt")] public string Prompt { get; set; } = string.Empty;
        [JsonProperty("response")] public string? Response { get; set; }
        [JsonProperty("error")] public string? Error { get; set; }
        [JsonProperty("created_at")] public string? CreatedAt { get; set; }
    }

    public sealed class PositronMissionRecord
    {
        [JsonProperty("id")] public string Id { get; set; } = string.Empty;
        [JsonProperty("project_slug")] public string ProjectSlug { get; set; } = string.Empty;
        [JsonProperty("provider")] public string Provider { get; set; } = "antigravity";
        [JsonProperty("model")] public string? Model { get; set; }
        [JsonProperty("effort")] public string? Effort { get; set; }
        [JsonProperty("mode")] public string Mode { get; set; } = "safe-worktree";
        [JsonProperty("use_worktree")] public bool? UseWorktree { get; set; }
        [JsonProperty("worktree_branch")] public string? WorktreeBranch { get; set; }
        [JsonProperty("title")] public string? Title { get; set; }
        [JsonProperty("prompt_text")] public string PromptText { get; set; } = string.Empty;
        [JsonProperty("source_device_key")] public string? SourceDeviceKey { get; set; }
        [JsonProperty("source_device_name")] public string? SourceDeviceName { get; set; }
        [JsonProperty("status")] public string Status { get; set; } = "queued";
        [JsonProperty("pending_approval")] public PositronPendingApproval? PendingApproval { get; set; }
        [JsonProperty("summary_markdown")] public string? SummaryMarkdown { get; set; }
        [JsonProperty("turns")] public List<PositronTurnRecord>? Turns { get; set; }
        [JsonProperty("files_changed")] public List<PositronFileChange>? FilesChanged { get; set; }
        [JsonProperty("usage")] public PositronUsageMetrics? Usage { get; set; }
        [JsonProperty("error_message")] public string? ErrorMessage { get; set; }
        [JsonProperty("created_at")] public string? CreatedAt { get; set; }
        [JsonProperty("updated_at")] public string? UpdatedAt { get; set; }

        [JsonIgnore]
        public bool IsWaitingApproval =>
            string.Equals(Status, "awaiting_approval", StringComparison.OrdinalIgnoreCase) && PendingApproval != null;

        [JsonIgnore]
        public bool IsActive =>
            Status is "queued" or "running" or "awaiting_approval";

        [JsonIgnore]
        public string DisplayTitle
        {
            get
            {
                if (!string.IsNullOrWhiteSpace(Title)) return Title.Trim();
                var cleaned = (PromptText ?? string.Empty).Replace("\n", " ").Trim();
                return cleaned.Length > 56 ? cleaned.Substring(0, 56) + "…" : cleaned;
            }
        }
    }

    public sealed class PositronDiffResponse
    {
        [JsonProperty("mission_id")] public string MissionId { get; set; } = string.Empty;
        [JsonProperty("branch")] public string? Branch { get; set; }
        [JsonProperty("files_changed")] public List<PositronFileChange> FilesChanged { get; set; } = new();
        [JsonProperty("unified_diff")] public string UnifiedDiff { get; set; } = string.Empty;
        [JsonProperty("truncated")] public bool Truncated { get; set; }
    }

    public sealed class PositronNodeRecord
    {
        [JsonProperty("device_key")] public string DeviceKey { get; set; } = string.Empty;
        [JsonProperty("display_name")] public string DisplayName { get; set; } = "Host";
        [JsonProperty("platform")] public string Platform { get; set; } = string.Empty;
        [JsonProperty("daemon_version")] public string DaemonVersion { get; set; } = string.Empty;
        [JsonProperty("status")] public string Status { get; set; } = "offline";
        [JsonProperty("lan_host")] public string? LanHost { get; set; }
        [JsonProperty("lan_port")] public int? LanPort { get; set; }
        [JsonProperty("projects_json")] public List<PositronProjectInfo>? ProjectsJson { get; set; }
        [JsonProperty("providers_json")] public List<PositronProviderInfo>? ProvidersJson { get; set; }
        [JsonProperty("quota_snapshot_json")] public PositronQuotaSnapshot? QuotaSnapshotJson { get; set; }
        [JsonProperty("quota_updated_at")] public string? QuotaUpdatedAt { get; set; }
        [JsonProperty("last_seen_at")] public string? LastSeenAt { get; set; }

        [JsonIgnore] public bool IsOnline => string.Equals(Status, "online", StringComparison.OrdinalIgnoreCase);
    }

    public sealed class PositronCloudMissionRow
    {
        [JsonProperty("id")] public string Id { get; set; } = string.Empty;
        [JsonProperty("target_node_key")] public string TargetNodeKey { get; set; } = string.Empty;
        [JsonProperty("source_device_key")] public string SourceDeviceKey { get; set; } = string.Empty;
        [JsonProperty("source_device_name")] public string SourceDeviceName { get; set; } = string.Empty;
        [JsonProperty("project_slug")] public string ProjectSlug { get; set; } = string.Empty;
        [JsonProperty("provider")] public string Provider { get; set; } = "antigravity";
        [JsonProperty("model")] public string? Model { get; set; }
        [JsonProperty("effort")] public string? Effort { get; set; }
        [JsonProperty("execution_mode")] public string ExecutionMode { get; set; } = "safe-worktree";
        [JsonProperty("worktree_branch")] public string? WorktreeBranch { get; set; }
        [JsonProperty("title")] public string? Title { get; set; }
        [JsonProperty("prompt_text")] public string PromptText { get; set; } = string.Empty;
        [JsonProperty("status")] public string Status { get; set; } = "queued";
        [JsonProperty("pending_approval_json")] public PositronPendingApproval? PendingApprovalJson { get; set; }
        [JsonProperty("summary_markdown")] public string? SummaryMarkdown { get; set; }
        [JsonProperty("files_changed_json")] public List<PositronFileChange>? FilesChangedJson { get; set; }
        [JsonProperty("usage_json")] public PositronUsageMetrics? UsageJson { get; set; }
        [JsonProperty("created_at")] public string? CreatedAt { get; set; }
        [JsonProperty("updated_at")] public string? UpdatedAt { get; set; }

        public PositronMissionRecord ToMission() => new()
        {
            Id = Id,
            ProjectSlug = ProjectSlug,
            Provider = Provider,
            Model = Model,
            Effort = Effort,
            Mode = ExecutionMode,
            WorktreeBranch = WorktreeBranch,
            Title = Title,
            PromptText = PromptText,
            SourceDeviceKey = SourceDeviceKey,
            SourceDeviceName = SourceDeviceName,
            Status = Status,
            PendingApproval = PendingApprovalJson,
            SummaryMarkdown = SummaryMarkdown,
            FilesChanged = FilesChangedJson,
            Usage = UsageJson,
            CreatedAt = CreatedAt,
            UpdatedAt = UpdatedAt
        };
    }

    public sealed class PositronCachedSnapshot
    {
        public List<PositronNodeRecord> Nodes { get; set; } = new();
        public List<PositronProjectInfo> Projects { get; set; } = new();
        public List<PositronProviderInfo> Providers { get; set; } = new();
        public PositronQuotaSnapshot? Quotas { get; set; }
        public List<PositronMissionRecord> Missions { get; set; } = new();
        public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
    }

    public sealed class PositronRouteRecommendation
    {
        [JsonProperty("provider")] public string Provider { get; set; } = "antigravity";
        [JsonProperty("model")] public string? Model { get; set; }
        [JsonProperty("tier")] public string Tier { get; set; } = "warp";
        [JsonProperty("reason")] public string Reason { get; set; } = string.Empty;
        [JsonProperty("fallback_providers")] public List<string>? FallbackProviders { get; set; }
    }

    public sealed class PositronHandoffRequest
    {
        [JsonProperty("target_provider")] public string TargetProvider { get; set; } = "antigravity";
        [JsonProperty("target_model")] public string? TargetModel { get; set; }
        [JsonProperty("note")] public string? Note { get; set; }
    }
}
