package protocol

import "time"

// DaemonVersion is the current semantic version of positron-daemon.
const DaemonVersion = "0.3.0-phase3"

// ExecutionMode maps directly to Antigravity ACP modes and worktree safety policy.
type ExecutionMode string

const (
	ModePlan         ExecutionMode = "plan"
	ModeSafeWorktree ExecutionMode = "safe-worktree"
	ModeAutoSandbox  ExecutionMode = "auto-sandbox"
)

// MissionStatus represents the lifecycle state of a coding mission.
type MissionStatus string

const (
	StatusQueued           MissionStatus = "queued"
	StatusRunning          MissionStatus = "running"
	StatusAwaitingApproval MissionStatus = "awaiting_approval"
	StatusCompleted        MissionStatus = "completed"
	StatusFailed           MissionStatus = "failed"
	StatusCancelled        MissionStatus = "cancelled"
)

// StreamEventType enumerates the 10 canonical OAP/1 streaming event types.
type StreamEventType string

const (
	EventThoughtDelta     StreamEventType = "thought_delta"
	EventTextDelta        StreamEventType = "text_delta"
	EventToolStart        StreamEventType = "tool_start"
	EventToolOutput       StreamEventType = "tool_output"
	EventToolEnd          StreamEventType = "tool_end"
	EventDiffUpdated      StreamEventType = "diff_updated"
	EventPermissionReq    StreamEventType = "permission_request"
	EventUsageUpdate      StreamEventType = "usage_update"
	EventTurnComplete     StreamEventType = "turn_complete"
	EventError            StreamEventType = "error"
)

// HealthResponse is returned by GET /v1/health (unauthenticated minimal liveness).
type HealthResponse struct {
	Status         string `json:"status"`
	NodeKey        string `json:"node_key,omitempty"`
	DisplayName    string `json:"display_name,omitempty"`
	Platform       string `json:"platform"`
	DaemonVersion  string `json:"daemon_version"`
	UptimeSec      int64  `json:"uptime_sec,omitempty"`
	ActiveMissions int    `json:"active_missions,omitempty"`
	LanPort        int    `json:"lan_port,omitempty"`
}

// ModelInfo describes a selectable model exposed by a provider.
type ModelInfo struct {
	ID      string   `json:"id"`
	Name    string   `json:"name"`
	Group   string   `json:"group,omitempty"`
	Efforts []string `json:"efforts,omitempty"`
}

// ProviderInfo describes an installed or absent agent CLI provider.
type ProviderInfo struct {
	ID            string      `json:"id"`
	Name          string      `json:"name"`
	Available     bool        `json:"available"`
	Version       string      `json:"version,omitempty"`
	BinaryPath    string      `json:"binary_path,omitempty"`
	Models        []ModelInfo `json:"models,omitempty"`
	SupportsACP   bool        `json:"supports_acp"`
	SupportsQuota bool        `json:"supports_quota"`
	Notes         string      `json:"notes,omitempty"`
}

// QuotaBucket represents a single time-window quota bucket (e.g., 5h or weekly).
type QuotaBucket struct {
	ID                string  `json:"id"`
	Name              string  `json:"name"`
	Description       string  `json:"description,omitempty"`
	Window            string  `json:"window"`
	RemainingFraction float64 `json:"remaining_fraction"`
	ResetTime         string  `json:"reset_time,omitempty"`
}

// QuotaGroup groups models sharing quota buckets.
type QuotaGroup struct {
	Name        string        `json:"name"`
	Description string        `json:"description,omitempty"`
	Buckets     []QuotaBucket `json:"buckets"`
}

// ProviderQuota holds normalized quota data for one provider.
type ProviderQuota struct {
	Provider    string       `json:"provider"`
	Source      string       `json:"source"` // official_cli | local_unlimited | tracked_estimate
	Description string       `json:"description,omitempty"`
	Groups      []QuotaGroup `json:"groups,omitempty"`
	Error       string       `json:"error,omitempty"`
}

// QuotaSnapshot is returned by GET /v1/quotas.
type QuotaSnapshot struct {
	CollectedAt time.Time       `json:"collected_at"`
	Providers   []ProviderQuota `json:"providers"`
}

// ProjectInfo summarizes an explicitly allowlisted Git repository.
type ProjectInfo struct {
	Slug            string `json:"slug"`
	DisplayName     string `json:"display_name"`
	Path            string `json:"path,omitempty"`
	DefaultBranch   string `json:"default_branch,omitempty"`
	CurrentBranch   string `json:"current_branch,omitempty"`
	IsDirty         bool   `json:"is_dirty"`
	ActiveWorktrees int    `json:"active_worktrees"`
}

// FileChange summarizes a single modified, added, or deleted file in a mission worktree.
type FileChange struct {
	Path      string `json:"path"`
	Status    string `json:"status"` // modified | added | deleted | renamed | untracked
	Additions int    `json:"additions"`
	Deletions int    `json:"deletions"`
}

// UsageMetrics aggregates token and cost usage across turns.
type UsageMetrics struct {
	InputTokens     int64   `json:"input_tokens"`
	OutputTokens    int64   `json:"output_tokens"`
	ThinkingTokens  int64   `json:"thinking_tokens"`
	CacheReadTokens int64   `json:"cache_read_tokens"`
	CacheWriteToken int64   `json:"cache_write_tokens,omitempty"`
	TotalTokens     int64   `json:"total_tokens"`
	EstimatedCostUS float64 `json:"estimated_cost_usd,omitempty"`
	ContextUsed     int64   `json:"context_used,omitempty"`
	ContextSize     int64   `json:"context_size,omitempty"`
}

// ApprovalOption describes a selectable permission decision from an ACP agent.
type ApprovalOption struct {
	OptionID string `json:"option_id"`
	Name     string `json:"name"`
	Kind     string `json:"kind"`
}

// PendingApproval represents an in-flight Human-in-the-Loop permission request.
type PendingApproval struct {
	RequestID      string           `json:"request_id"`
	Kind           string           `json:"kind"` // shell | file_write | git_push | network | other
	Title          string           `json:"title"`
	CommandPreview string           `json:"command_preview,omitempty"`
	RiskLevel      string           `json:"risk_level,omitempty"` // low | medium | high
	Options        []ApprovalOption `json:"options,omitempty"`
	ExpiresAt      time.Time        `json:"expires_at,omitempty"`
}

// TurnRecord captures one prompt/response turn stored in mission history.
type TurnRecord struct {
	Index      int          `json:"index"`
	Prompt     string       `json:"prompt"`
	Response   string       `json:"response,omitempty"`
	Thoughts   string       `json:"thoughts,omitempty"`
	StopReason string       `json:"stop_reason,omitempty"`
	Error      string       `json:"error,omitempty"`
	Usage      UsageMetrics `json:"usage,omitempty"`
	StartedAt  time.Time    `json:"started_at"`
	EndedAt    *time.Time   `json:"ended_at,omitempty"`
}

// Mission is the full local representation of an agentic coding mission.
type Mission struct {
	ID               string           `json:"id"`
	ProjectSlug      string           `json:"project_slug"`
	ProjectPath      string           `json:"project_path,omitempty"`
	Provider         string           `json:"provider"`
	SessionID        string           `json:"session_id,omitempty"`
	Model            string           `json:"model,omitempty"`
	Effort           string           `json:"effort,omitempty"`
	Mode             ExecutionMode    `json:"mode"`
	UseWorktree      bool             `json:"use_worktree"`
	WorktreePath     string           `json:"worktree_path,omitempty"`
	WorktreeBranch   string           `json:"worktree_branch,omitempty"`
	BaseCommit       string           `json:"base_commit,omitempty"`
	Title            string           `json:"title,omitempty"`
	PromptText       string           `json:"prompt_text"`
	SourceDeviceKey  string           `json:"source_device_key,omitempty"`
	SourceDeviceName string           `json:"source_device_name,omitempty"`
	Status           MissionStatus    `json:"status"`
	PendingApproval  *PendingApproval `json:"pending_approval,omitempty"`
	SummaryMarkdown  string           `json:"summary_markdown,omitempty"`
	FilesChanged     []FileChange     `json:"files_changed,omitempty"`
	Usage            UsageMetrics     `json:"usage"`
	Turns            []TurnRecord     `json:"turns,omitempty"`
	ErrorMessage     string           `json:"error_message,omitempty"`
	IsPinned         bool             `json:"is_pinned"`
	CreatedAt        time.Time        `json:"created_at"`
	UpdatedAt        time.Time        `json:"updated_at"`
}

// CreateMissionRequest is the body of POST /v1/missions.
type CreateMissionRequest struct {
	ProjectSlug      string        `json:"project_slug"`
	Provider         string        `json:"provider"`
	Model            string        `json:"model,omitempty"`
	Effort           string        `json:"effort,omitempty"`
	Mode             ExecutionMode `json:"mode,omitempty"`
	UseWorktree      *bool         `json:"use_worktree,omitempty"`
	Title            string        `json:"title,omitempty"`
	Prompt           string        `json:"prompt"`
	SourceDeviceKey  string        `json:"source_device_key,omitempty"`
	SourceDeviceName string        `json:"source_device_name,omitempty"`
}

// PromptRequest is the body of POST /v1/missions/{id}/prompt.
type PromptRequest struct {
	Prompt string `json:"prompt"`
}

// ApprovalDecisionRequest is the body of POST /v1/missions/{id}/approve.
type ApprovalDecisionRequest struct {
	RequestID string `json:"request_id"`
	Decision  string `json:"decision"`            // allow | allow_session | deny
	OptionID  string `json:"option_id,omitempty"` // explicit ACP option ID when known
	Signature string `json:"signature,omitempty"`
}

// DiffResponse is returned by GET /v1/missions/{id}/diff.
type DiffResponse struct {
	MissionID    string       `json:"mission_id"`
	Branch       string       `json:"branch,omitempty"`
	BaseCommit   string       `json:"base_commit,omitempty"`
	FilesChanged []FileChange `json:"files_changed"`
	UnifiedDiff  string       `json:"unified_diff"`
	Truncated    bool         `json:"truncated"`
}

// StreamEvent is emitted over WS /v1/missions/{id}/stream and stored in ring buffer.
type StreamEvent struct {
	Seq       int64           `json:"seq"`
	Timestamp int64           `json:"ts_ms"`
	MissionID string          `json:"mission_id"`
	Type      StreamEventType `json:"type"`
	Data      any             `json:"data"`
}

// APIError is the uniform error response body for OAP/1 HTTP endpoints.
type APIError struct {
	Error string `json:"error"`
	Code  string `json:"code"`
}

// RouteRequest is the body of POST /v1/router/recommend.
type RouteRequest struct {
	Prompt string        `json:"prompt"`
	Mode   ExecutionMode `json:"mode,omitempty"`
}

// RouteRecommendation is returned by the Smart Quota Router ("Impulse vs. Warp").
type RouteRecommendation struct {
	Provider          string   `json:"provider"`
	Model             string   `json:"model,omitempty"`
	Tier              string   `json:"tier"` // impulse | warp
	Reason            string   `json:"reason"`
	FallbackProviders []string `json:"fallback_providers,omitempty"`
}

// HandoffRequest is the body of POST /v1/missions/{id}/handoff.
type HandoffRequest struct {
	TargetProvider string `json:"target_provider"`
	TargetModel    string `json:"target_model,omitempty"`
	Note           string `json:"note,omitempty"`
}
