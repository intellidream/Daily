package cloud

import (
	"bytes"
	"context"
	"encoding/json"
	"errors"
	"fmt"
	"io"
	"log"
	"net/http"
	"net/url"
	"runtime"
	"strings"
	"sync"
	"time"

	"github.com/intellidream/daily/positron-daemon/internal/adapters"
	"github.com/intellidream/daily/positron-daemon/internal/config"
	"github.com/intellidream/daily/positron-daemon/internal/mission"
	"github.com/intellidream/daily/positron-daemon/internal/protocol"
	"github.com/intellidream/daily/positron-daemon/internal/quota"
	"github.com/intellidream/daily/positron-daemon/internal/redact"
	"github.com/intellidream/daily/positron-daemon/internal/worktree"
)

const (
	cloudSyncInterval      = 30 * time.Second
	maxCloudJSONBytes      = 4096
	maxCloudFilesJSONBytes = 2048
	maxCloudSummaryBytes   = 4096
)

// SessionCredentials carries ephemeral Supabase session info pushed from the authenticated
// desktop app (POST /v1/cloud/session). Held strictly in memory — never written to disk.
type SessionCredentials struct {
	SupabaseURL string `json:"supabase_url"`
	AnonKey     string `json:"supabase_anon_key"`
	AccessToken string `json:"access_token"`
	UserID      string `json:"user_id"`
}

type cloudMissionRow struct {
	ID                   string                           `json:"id"`
	TargetNodeKey        string                           `json:"target_node_key"`
	SourceDeviceKey      string                           `json:"source_device_key"`
	SourceDeviceName     string                           `json:"source_device_name"`
	ProjectSlug          string                           `json:"project_slug"`
	Provider             string                           `json:"provider"`
	Model                *string                          `json:"model"`
	Effort               *string                          `json:"effort"`
	ExecutionMode        protocol.ExecutionMode           `json:"execution_mode"`
	Title                *string                          `json:"title"`
	PromptText           string                           `json:"prompt_text"`
	Status               protocol.MissionStatus           `json:"status"`
	ApprovalDecisionJSON *protocol.ApprovalDecisionRequest `json:"approval_decision_json"`
}

// Bridge synchronizes node status, quotas, remote missions, and Human-in-the-Loop approvals
// against the Lean Supabase Control Plane (zero streaming egress).
type Bridge struct {
	cfg      *config.Config
	adapters []adapters.ProviderAdapter
	quotas   *quota.Aggregator
	wt       *worktree.Manager
	missions *mission.Manager
	client   *http.Client

	mu           sync.RWMutex
	creds        *SessionCredentials
	lastQuotaUpd time.Time
	stopCh       chan struct{}
	startOnce    sync.Once
	stopOnce     sync.Once
}

// NewBridge creates a new in-memory Supabase cloud sync bridge.
func NewBridge(
	cfg *config.Config,
	adapterList []adapters.ProviderAdapter,
	quotas *quota.Aggregator,
	wt *worktree.Manager,
	missions *mission.Manager,
) *Bridge {
	return &Bridge{
		cfg:      cfg,
		adapters: adapterList,
		quotas:   quotas,
		wt:       wt,
		missions: missions,
		client:   &http.Client{Timeout: 15 * time.Second},
		stopCh:   make(chan struct{}),
	}
}

// SetSession stores the Supabase session JWT strictly in memory, upserts the node,
// runs an immediate sync, and starts the gentle 30s fallback ticker.
func (b *Bridge) SetSession(ctx context.Context, creds SessionCredentials) error {
	creds.SupabaseURL = strings.TrimRight(strings.TrimSpace(creds.SupabaseURL), "/")
	creds.AnonKey = strings.TrimSpace(creds.AnonKey)
	creds.AccessToken = strings.TrimSpace(creds.AccessToken)
	creds.UserID = strings.ToLower(strings.TrimSpace(creds.UserID))
	if creds.SupabaseURL == "" || creds.AnonKey == "" || creds.AccessToken == "" || creds.UserID == "" {
		return errors.New("supabase_url, supabase_anon_key, access_token, and user_id are required")
	}
	b.mu.Lock()
	b.creds = &creds
	b.mu.Unlock()

	b.startLoop()
	go func() {
		syncCtx, cancel := context.WithTimeout(context.Background(), 25*time.Second)
		defer cancel()
		if err := b.UpsertNode(syncCtx, false); err != nil {
			log.Printf("[cloud] initial UpsertNode warning: %v", err)
		}
		if err := b.SyncOnce(syncCtx); err != nil {
			log.Printf("[cloud] initial SyncOnce warning: %v", err)
		}
	}()
	return nil
}

// Stop terminates the background sync ticker.
func (b *Bridge) Stop() {
	b.stopOnce.Do(func() {
		close(b.stopCh)
	})
}

func (b *Bridge) startLoop() {
	b.startOnce.Do(func() {
		go func() {
			ticker := time.NewTicker(cloudSyncInterval)
			defer ticker.Stop()
			for {
				select {
				case <-ticker.C:
					if b.currentCreds() == nil {
						continue
					}
					ctx, cancel := context.WithTimeout(context.Background(), 25*time.Second)
					if err := b.UpsertNode(ctx, false); err != nil {
						log.Printf("[cloud] UpsertNode warning: %v", err)
					}
					if err := b.SyncOnce(ctx); err != nil {
						log.Printf("[cloud] SyncOnce warning: %v", err)
					}
					cancel()
				case <-b.stopCh:
					return
				}
			}
		}()
	})
}

// OnMissionStateChange mirrors mission state transitions to `public.positron_missions`
// and dispatches urgent APNs/FCM pushes via `orbit-remote-dispatch`.
func (b *Bridge) OnMissionStateChange(ms *protocol.Mission) {
	creds := b.currentCreds()
	if creds == nil || ms == nil {
		return
	}
	// Only sync UUID-formatted cloud missions to avoid 400 errors for local-only `m-...` IDs.
	if !isUUID(ms.ID) {
		return
	}

	ctx, cancel := context.WithTimeout(context.Background(), 15*time.Second)
	defer cancel()

	patch := map[string]any{
		"status": ms.Status,
	}
	if ms.WorktreeBranch != "" {
		patch["worktree_branch"] = ms.WorktreeBranch
	}
	if ms.PendingApproval != nil {
		if raw, err := json.Marshal(ms.PendingApproval); err == nil && len(raw) <= 1024 {
			patch["pending_approval_json"] = json.RawMessage(raw)
		}
	} else {
		patch["pending_approval_json"] = nil
	}
	if ms.SummaryMarkdown != "" {
		summary := redact.TruncateUTF8(redact.Text(ms.SummaryMarkdown), maxCloudSummaryBytes, "\n\n… [truncated]")
		patch["summary_markdown"] = summary
	}
	if len(ms.FilesChanged) > 0 {
		if raw, err := json.Marshal(ms.FilesChanged); err == nil && len(raw) <= maxCloudFilesJSONBytes {
			patch["files_changed_json"] = json.RawMessage(raw)
		}
	}
	if ms.Usage.TotalTokens > 0 {
		if raw, err := json.Marshal(ms.Usage); err == nil && len(raw) <= 1024 {
			patch["usage_json"] = json.RawMessage(raw)
		}
	}

	endpoint := fmt.Sprintf("%s/rest/v1/positron_missions?id=eq.%s", creds.SupabaseURL, url.QueryEscape(ms.ID))
	if err := b.doJSON(ctx, creds, http.MethodPatch, endpoint, patch, "return=minimal", nil); err != nil {
		log.Printf("[cloud] patch mission %s warning: %v", ms.ID, err)
	}

	switch ms.Status {
	case protocol.StatusAwaitingApproval:
		preview := "Approval required"
		reqID := ""
		if ms.PendingApproval != nil {
			reqID = ms.PendingApproval.RequestID
			if ms.PendingApproval.CommandPreview != "" {
				preview = redact.TruncateUTF8(ms.PendingApproval.CommandPreview, 140, "…")
			} else if ms.PendingApproval.Title != "" {
				preview = redact.TruncateUTF8(ms.PendingApproval.Title, 140, "…")
			}
		}
		b.dispatchPush(ctx, creds, "positron_approval_needed", "all",
			fmt.Sprintf("Positron · %s", ms.ProjectSlug),
			preview,
			map[string]string{
				"mission_id":      ms.ID,
				"request_id":      reqID,
				"project_slug":    ms.ProjectSlug,
				"command_preview": preview,
			},
		)
	case protocol.StatusCompleted, protocol.StatusFailed:
		title := fmt.Sprintf("Positron · %s", ms.ProjectSlug)
		body := "Mission completed"
		if ms.Status == protocol.StatusFailed {
			body = "Mission failed"
			if ms.ErrorMessage != "" {
				body = redact.TruncateUTF8(ms.ErrorMessage, 140, "…")
			}
		} else if len(ms.FilesChanged) > 0 {
			body = fmt.Sprintf("Done · %d file(s) changed", len(ms.FilesChanged))
		} else if ms.SummaryMarkdown != "" {
			body = redact.TruncateUTF8(strings.ReplaceAll(ms.SummaryMarkdown, "\n", " "), 120, "…")
		}
		b.dispatchPush(ctx, creds, "positron_mission_done", "all", title, body, map[string]string{
			"mission_id":   ms.ID,
			"project_slug": ms.ProjectSlug,
			"status":       string(ms.Status),
		})
	}
}

// UpsertNode publishes compact node metadata, allowlisted project slugs (no host paths!),
// detected providers, and TTL-throttled quota snapshot to `public.positron_nodes`.
func (b *Bridge) UpsertNode(ctx context.Context, forceQuota bool) error {
	creds := b.currentCreds()
	if creds == nil {
		return nil
	}

	// Sanitized project list — strictly slugs, display names, branches (NO filesystem paths!).
	type cloudProject struct {
		Slug          string `json:"slug"`
		DisplayName   string `json:"display_name"`
		CurrentBranch string `json:"current_branch,omitempty"`
		IsDirty       bool   `json:"is_dirty"`
	}
	projects := make([]cloudProject, 0, len(b.cfg.Projects))
	for _, p := range b.cfg.Projects {
		cp := cloudProject{Slug: p.Slug, DisplayName: p.DisplayName}
		if _, resolved, err := b.cfg.ResolveProject(p.Slug); err == nil {
			if st, stErr := b.wt.InspectRepo(ctx, resolved); stErr == nil {
				cp.CurrentBranch = st.CurrentBranch
				cp.IsDirty = st.IsDirty
			}
		}
		projects = append(projects, cp)
	}

	type cloudProvider struct {
		ID        string `json:"id"`
		Name      string `json:"name"`
		Available bool   `json:"available"`
	}
	providers := make([]cloudProvider, 0, len(b.adapters))
	for _, ad := range b.adapters {
		d := ad.Detect(ctx)
		providers = append(providers, cloudProvider{ID: d.ID, Name: d.Name, Available: d.Available})
	}

	status := "online"
	if b.missions.ActiveCount() > 0 {
		status = "busy"
	}

	platform := "linux"
	if runtime.GOOS == "darwin" {
		platform = "macos"
	} else if runtime.GOOS == "windows" {
		platform = "windows"
	}

	body := map[string]any{
		"user_id":        creds.UserID,
		"device_key":     b.cfg.NodeKey,
		"display_name":   b.cfg.DisplayName,
		"platform":       platform,
		"daemon_version": protocol.DaemonVersion,
		"status":         status,
		"lan_port":       b.cfg.ListenPort(),
		"last_seen_at":   time.Now().UTC().Format(time.RFC3339),
	}
	if raw, err := json.Marshal(projects); err == nil && len(raw) <= maxCloudJSONBytes {
		body["projects_json"] = json.RawMessage(raw)
	}
	if raw, err := json.Marshal(providers); err == nil && len(raw) <= maxCloudJSONBytes {
		body["providers_json"] = json.RawMessage(raw)
	}

	b.mu.RLock()
	needQuota := forceQuota || time.Since(b.lastQuotaUpd) >= time.Duration(b.cfg.QuotaTTLSeconds)*time.Second
	b.mu.RUnlock()
	if needQuota {
		snap := b.quotas.Snapshot(ctx, forceQuota)
		if raw, err := json.Marshal(snap); err == nil && len(raw) <= maxCloudJSONBytes {
			body["quota_snapshot_json"] = json.RawMessage(raw)
			body["quota_updated_at"] = snap.CollectedAt.Format(time.RFC3339)
			b.mu.Lock()
			b.lastQuotaUpd = time.Now()
			b.mu.Unlock()
		}
	}

	endpoint := fmt.Sprintf("%s/rest/v1/positron_nodes?on_conflict=user_id,device_key", creds.SupabaseURL)
	return b.doJSON(ctx, creds, http.MethodPost, endpoint, body, "resolution=merge-duplicates,return=minimal", nil)
}

// SyncOnce pulls queued missions and pending approval decisions targeting this node.
func (b *Bridge) SyncOnce(ctx context.Context) error {
	creds := b.currentCreds()
	if creds == nil {
		return nil
	}
	selectCols := "id,target_node_key,source_device_key,source_device_name,project_slug,provider,model,effort,execution_mode,title,prompt_text,status,approval_decision_json"
	endpoint := fmt.Sprintf(
		"%s/rest/v1/positron_missions?target_node_key=eq.%s&status=in.(queued,awaiting_approval)&select=%s&order=created_at.asc&limit=10",
		creds.SupabaseURL,
		url.QueryEscape(b.cfg.NodeKey),
		selectCols,
	)

	var rows []cloudMissionRow
	if err := b.doJSON(ctx, creds, http.MethodGet, endpoint, nil, "", &rows); err != nil {
		return err
	}

	for _, row := range rows {
		switch row.Status {
		case protocol.StatusQueued:
			useWT := true
			req := protocol.CreateMissionRequest{
				ProjectSlug:      row.ProjectSlug,
				Provider:         row.Provider,
				Mode:             row.ExecutionMode,
				UseWorktree:      &useWT,
				Prompt:           row.PromptText,
				SourceDeviceKey:  row.SourceDeviceKey,
				SourceDeviceName: row.SourceDeviceName,
			}
			if row.Model != nil {
				req.Model = *row.Model
			}
			if row.Effort != nil {
				req.Effort = *row.Effort
			}
			if row.Title != nil {
				req.Title = *row.Title
			}
			ms, err := b.missions.CreateWithID(ctx, row.ID, req)
			patchEndpoint := fmt.Sprintf("%s/rest/v1/positron_missions?id=eq.%s", creds.SupabaseURL, url.QueryEscape(row.ID))
			if err != nil {
				log.Printf("[cloud] failed to start queued mission %s: %v", row.ID, err)
				_ = b.doJSON(ctx, creds, http.MethodPatch, patchEndpoint, map[string]any{
					"status":           protocol.StatusFailed,
					"summary_markdown": redact.TruncateUTF8(redact.Text(err.Error()), maxCloudSummaryBytes, "…"),
				}, "return=minimal", nil)
				continue
			}
			_ = b.doJSON(ctx, creds, http.MethodPatch, patchEndpoint, map[string]any{
				"status":          protocol.StatusRunning,
				"worktree_branch": ms.WorktreeBranch,
			}, "return=minimal", nil)

		case protocol.StatusAwaitingApproval:
			if row.ApprovalDecisionJSON != nil && row.ApprovalDecisionJSON.Decision != "" {
				if err := b.missions.Approve(row.ID, *row.ApprovalDecisionJSON); err != nil {
					log.Printf("[cloud] approval apply warning for %s: %v", row.ID, err)
					continue
				}
				patchEndpoint := fmt.Sprintf("%s/rest/v1/positron_missions?id=eq.%s", creds.SupabaseURL, url.QueryEscape(row.ID))
				_ = b.doJSON(ctx, creds, http.MethodPatch, patchEndpoint, map[string]any{
					"status":                protocol.StatusRunning,
					"pending_approval_json": nil,
				}, "return=minimal", nil)
			}
		}
	}
	return nil
}

func (b *Bridge) dispatchPush(ctx context.Context, creds *SessionCredentials, action, target, title, body string, extra map[string]string) {
	endpoint := fmt.Sprintf("%s/functions/v1/orbit-remote-dispatch", creds.SupabaseURL)
	payload := map[string]any{
		"action":             action,
		"source_device_key":  b.cfg.NodeKey,
		"source_device_name": b.cfg.DisplayName,
		"target_device_key":  target,
		"title":              title,
		"body":               body,
		"extra":              extra,
	}
	if err := b.doJSON(ctx, creds, http.MethodPost, endpoint, payload, "", nil); err != nil {
		log.Printf("[cloud] push dispatch (%s) warning: %v", action, err)
	}
}

func (b *Bridge) currentCreds() *SessionCredentials {
	b.mu.RLock()
	defer b.mu.RUnlock()
	if b.creds == nil {
		return nil
	}
	cp := *b.creds
	return &cp
}

func (b *Bridge) doJSON(ctx context.Context, creds *SessionCredentials, method, endpoint string, body any, prefer string, out any) error {
	var bodyReader io.Reader
	if body != nil {
		raw, err := json.Marshal(body)
		if err != nil {
			return err
		}
		bodyReader = bytes.NewReader(raw)
	}
	req, err := http.NewRequestWithContext(ctx, method, endpoint, bodyReader)
	if err != nil {
		return err
	}
	req.Header.Set("apikey", creds.AnonKey)
	req.Header.Set("Authorization", "Bearer "+creds.AccessToken)
	if body != nil {
		req.Header.Set("Content-Type", "application/json")
	}
	if prefer != "" {
		req.Header.Set("Prefer", prefer)
	}
	resp, err := b.client.Do(req)
	if err != nil {
		return err
	}
	defer resp.Body.Close()
	if resp.StatusCode >= 300 {
		errBytes, _ := io.ReadAll(io.LimitReader(resp.Body, 512))
		return fmt.Errorf("supabase %s %s -> HTTP %d: %s", method, endpoint, resp.StatusCode, strings.TrimSpace(string(errBytes)))
	}
	if out != nil {
		return json.NewDecoder(resp.Body).Decode(out)
	}
	return nil
}

func isUUID(s string) bool {
	if len(s) != 36 {
		return false
	}
	for i, c := range s {
		if i == 8 || i == 13 || i == 18 || i == 23 {
			if c != '-' {
				return false
			}
		} else if !((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F')) {
			return false
		}
	}
	return true
}
