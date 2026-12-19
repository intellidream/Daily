package mission

import (
	"context"
	"crypto/rand"
	"encoding/hex"
	"encoding/json"
	"errors"
	"fmt"
	"os"
	"path/filepath"
	"sort"
	"strings"
	"sync"
	"time"

	"github.com/intellidream/daily/positron-daemon/internal/adapters"
	"github.com/intellidream/daily/positron-daemon/internal/config"
	"github.com/intellidream/daily/positron-daemon/internal/protocol"
	"github.com/intellidream/daily/positron-daemon/internal/redact"
	"github.com/intellidream/daily/positron-daemon/internal/worktree"
)

const (
	maxSummaryBytes  = 4096
	maxEventHistory  = 500
	missionsFileName = "missions.json"
)

type activeRun struct {
	session    adapters.Session
	cancelTurn context.CancelFunc
	events     []protocol.StreamEvent
	subs       map[chan protocol.StreamEvent]struct{}
	mu         sync.Mutex
}

// StateChangeFunc is invoked whenever a mission transitions to a notable state
// (running, awaiting_approval, completed, failed, cancelled).
type StateChangeFunc func(ms *protocol.Mission)

// RouteFunc resolves provider=="auto" requests using the Smart Quota Router.
type RouteFunc func(ctx context.Context, prompt string, mode protocol.ExecutionMode) protocol.RouteRecommendation

// Manager orchestrates coding missions, git worktrees, event streaming, and persistence.
type Manager struct {
	cfg      *config.Config
	wt       *worktree.Manager
	adapters map[string]adapters.ProviderAdapter

	mu            sync.RWMutex
	store         map[string]*protocol.Mission
	active        map[string]*activeRun
	dbPath        string
	onStateChange StateChangeFunc
	recommender   RouteFunc
}

// SetRecommender injects the Smart Quota Router callback for provider=="auto".
func (m *Manager) SetRecommender(fn RouteFunc) {
	m.mu.Lock()
	m.recommender = fn
	m.mu.Unlock()
}

// SetOnStateChange registers a callback invoked on mission lifecycle transitions.
func (m *Manager) SetOnStateChange(fn StateChangeFunc) {
	m.mu.Lock()
	m.onStateChange = fn
	m.mu.Unlock()
}

func (m *Manager) notifyStateChange(snap *protocol.Mission) {
	m.mu.RLock()
	fn := m.onStateChange
	m.mu.RUnlock()
	if fn != nil && snap != nil {
		go fn(snap)
	}
}

// NewManager creates a mission manager and restores persisted mission metadata.
func NewManager(cfg *config.Config, wt *worktree.Manager, adapterList []adapters.ProviderAdapter) (*Manager, error) {
	adMap := make(map[string]adapters.ProviderAdapter, len(adapterList))
	for _, a := range adapterList {
		adMap[a.ID()] = a
	}
	if err := os.MkdirAll(cfg.DataDir, 0o700); err != nil {
		return nil, fmt.Errorf("create data dir: %w", err)
	}
	m := &Manager{
		cfg:      cfg,
		wt:       wt,
		adapters: adMap,
		store:    make(map[string]*protocol.Mission),
		active:   make(map[string]*activeRun),
		dbPath:   filepath.Join(cfg.DataDir, missionsFileName),
	}
	m.load()
	return m, nil
}

// ActiveCount returns the number of currently running or awaiting-approval missions.
func (m *Manager) ActiveCount() int {
	m.mu.RLock()
	defer m.mu.RUnlock()
	count := 0
	for _, ms := range m.store {
		if ms.Status == protocol.StatusRunning || ms.Status == protocol.StatusAwaitingApproval {
			count++
		}
	}
	return count
}

// Create validates the allowlisted project, creates an isolated worktree if enabled,
// starts the provider session, and dispatches the initial prompt asynchronously.
func (m *Manager) Create(ctx context.Context, req protocol.CreateMissionRequest) (*protocol.Mission, error) {
	return m.CreateWithID(ctx, "", req)
}

// CreateWithID behaves like Create, using explicitID when provided (for 1:1 cloud UUID sync).
func (m *Manager) CreateWithID(ctx context.Context, explicitID string, req protocol.CreateMissionRequest) (*protocol.Mission, error) {
	if strings.TrimSpace(req.Prompt) == "" {
		return nil, errors.New("prompt is required")
	}
	proj, resolvedPath, err := m.cfg.ResolveProject(req.ProjectSlug)
	if err != nil {
		return nil, err
	}
	providerID := strings.TrimSpace(req.Provider)
	if providerID == "" {
		providerID = "antigravity"
	}
	if strings.EqualFold(providerID, "auto") {
		m.mu.RLock()
		recFn := m.recommender
		m.mu.RUnlock()
		if recFn != nil {
			rec := recFn(ctx, req.Prompt, req.Mode)
			if rec.Provider != "" {
				providerID = rec.Provider
			}
			if strings.TrimSpace(req.Model) == "" && rec.Model != "" {
				req.Model = rec.Model
			}
		} else {
			providerID = "antigravity"
		}
	}
	adapter, ok := m.adapters[providerID]
	if !ok {
		return nil, fmt.Errorf("unknown provider %q", providerID)
	}

	mode := req.Mode
	if mode == "" {
		mode = protocol.ModeSafeWorktree
	}
	switch mode {
	case protocol.ModePlan, protocol.ModeSafeWorktree, protocol.ModeAutoSandbox:
	default:
		return nil, fmt.Errorf("invalid execution mode %q", mode)
	}

	useWT := true
	if req.UseWorktree != nil {
		useWT = *req.UseWorktree
	}

	id := strings.TrimSpace(explicitID)
	if id == "" {
		id = newMissionID()
	}
	m.mu.RLock()
	if existing, exists := m.store[id]; exists {
		cp := m.cloneMission(existing)
		m.mu.RUnlock()
		return cp, nil
	}
	m.mu.RUnlock()
	now := time.Now().UTC()
	title := strings.TrimSpace(req.Title)
	if title == "" {
		title = redact.TruncateUTF8(strings.ReplaceAll(strings.TrimSpace(req.Prompt), "\n", " "), 64, "…")
	}

	ms := &protocol.Mission{
		ID:               id,
		ProjectSlug:      proj.Slug,
		ProjectPath:      resolvedPath,
		Provider:         providerID,
		Model:            strings.TrimSpace(req.Model),
		Effort:           strings.TrimSpace(req.Effort),
		Mode:             mode,
		UseWorktree:      useWT,
		Title:            title,
		PromptText:       req.Prompt,
		SourceDeviceKey:  req.SourceDeviceKey,
		SourceDeviceName: req.SourceDeviceName,
		Status:           protocol.StatusQueued,
		CreatedAt:        now,
		UpdatedAt:        now,
	}

	workDir := resolvedPath
	if useWT {
		wtInfo, err := m.wt.CreateWorktree(ctx, resolvedPath, id, title)
		if err != nil {
			return nil, fmt.Errorf("create isolated worktree: %w", err)
		}
		ms.WorktreePath = wtInfo.Path
		ms.WorktreeBranch = wtInfo.Branch
		ms.BaseCommit = wtInfo.BaseCommit
		workDir = wtInfo.Path
	}

	sess, err := adapter.StartSession(ctx, adapters.SessionConfig{
		MissionID: id,
		WorkDir:   workDir,
		Model:     ms.Model,
		Effort:    ms.Effort,
		Mode:      ms.Mode,
	})
	if err != nil {
		if useWT {
			_ = m.wt.Discard(context.Background(), resolvedPath, ms.WorktreePath, ms.WorktreeBranch)
		}
		return nil, fmt.Errorf("start %s session: %w", providerID, err)
	}
	ms.SessionID = sess.SessionID()
	ms.Status = protocol.StatusRunning

	run := &activeRun{
		session: sess,
		subs:    make(map[chan protocol.StreamEvent]struct{}),
	}

	m.mu.Lock()
	m.store[id] = ms
	m.active[id] = run
	m.saveLocked()
	m.mu.Unlock()

	go m.pumpEvents(id, run)
	m.launchTurn(id, run, req.Prompt)

	return m.cloneMission(ms), nil
}

// FollowUp sends an additional prompt turn to an active mission session.
func (m *Manager) FollowUp(_ context.Context, id, prompt string) (*protocol.Mission, error) {
	if strings.TrimSpace(prompt) == "" {
		return nil, errors.New("prompt is required")
	}
	m.mu.Lock()
	ms, ok := m.store[id]
	run, hasRun := m.active[id]
	if !ok {
		m.mu.Unlock()
		return nil, fmt.Errorf("mission %q not found", id)
	}
	if !hasRun || run.session == nil {
		m.mu.Unlock()
		return nil, errors.New("mission session is no longer active")
	}
	if ms.Status == protocol.StatusRunning || ms.Status == protocol.StatusAwaitingApproval {
		m.mu.Unlock()
		return nil, errors.New("mission already has an active turn")
	}
	ms.Status = protocol.StatusRunning
	ms.PendingApproval = nil
	ms.UpdatedAt = time.Now().UTC()
	m.saveLocked()
	snap := m.cloneMission(ms)
	m.mu.Unlock()

	m.launchTurn(id, run, prompt)
	return snap, nil
}

// Approve resolves a pending permission request on an active mission.
func (m *Manager) Approve(id string, req protocol.ApprovalDecisionRequest) error {
	m.mu.Lock()
	ms, ok := m.store[id]
	run, hasRun := m.active[id]
	if !ok {
		m.mu.Unlock()
		return fmt.Errorf("mission %q not found", id)
	}
	if !hasRun || run.session == nil {
		m.mu.Unlock()
		return errors.New("mission session is not active")
	}
	pending := ms.PendingApproval
	m.mu.Unlock()

	if pending == nil || (req.RequestID != "" && pending.RequestID != req.RequestID) {
		return errors.New("no matching pending approval")
	}

	optID := req.OptionID
	if req.Decision == "deny" {
		optID = ""
		for _, o := range pending.Options {
			if strings.Contains(strings.ToLower(o.Kind), "reject") {
				optID = o.OptionID
				break
			}
		}
	} else if optID == "" {
		for _, o := range pending.Options {
			k := strings.ToLower(o.Kind)
			if req.Decision == "allow_session" && strings.Contains(k, "always") {
				optID = o.OptionID
				break
			}
			if strings.Contains(k, "allow") {
				optID = o.OptionID
				if req.Decision != "allow_session" {
					break
				}
			}
		}
	}

	if err := run.session.Approve(pending.RequestID, optID); err != nil {
		return err
	}

	m.mu.Lock()
	ms.PendingApproval = nil
	if ms.Status == protocol.StatusAwaitingApproval {
		ms.Status = protocol.StatusRunning
	}
	ms.UpdatedAt = time.Now().UTC()
	m.saveLocked()
	m.mu.Unlock()
	return nil
}

// Cancel aborts the active turn on a mission.
func (m *Manager) Cancel(ctx context.Context, id string) error {
	m.mu.Lock()
	ms, ok := m.store[id]
	run, hasRun := m.active[id]
	if !ok {
		m.mu.Unlock()
		return fmt.Errorf("mission %q not found", id)
	}
	var cancelFn context.CancelFunc
	if hasRun {
		cancelFn = run.cancelTurn
	}
	ms.Status = protocol.StatusCancelled
	ms.PendingApproval = nil
	ms.UpdatedAt = time.Now().UTC()
	m.saveLocked()
	m.mu.Unlock()

	if hasRun && run.session != nil {
		_ = run.session.Cancel(ctx)
	}
	if cancelFn != nil {
		cancelFn()
	}
	return nil
}

// List returns missions ordered most-recently-updated first, capped at limit.
func (m *Manager) List(statusFilter, projectFilter string, limit int) []protocol.Mission {
	if limit <= 0 || limit > 200 {
		limit = 50
	}
	m.mu.RLock()
	out := make([]protocol.Mission, 0, len(m.store))
	for _, ms := range m.store {
		if statusFilter != "" && string(ms.Status) != statusFilter {
			continue
		}
		if projectFilter != "" && ms.ProjectSlug != projectFilter {
			continue
		}
		out = append(out, *m.cloneMission(ms))
	}
	m.mu.RUnlock()

	sort.Slice(out, func(i, j int) bool {
		return out[i].UpdatedAt.After(out[j].UpdatedAt)
	})
	if len(out) > limit {
		out = out[:limit]
	}
	return out
}

// Get returns a copy of a mission by ID.
func (m *Manager) Get(id string) (*protocol.Mission, error) {
	m.mu.RLock()
	defer m.mu.RUnlock()
	ms, ok := m.store[id]
	if !ok {
		return nil, fmt.Errorf("mission %q not found", id)
	}
	return m.cloneMission(ms), nil
}

// GetDiff returns the live unified diff and changed file manifest for a mission.
func (m *Manager) GetDiff(ctx context.Context, id string) (*protocol.DiffResponse, error) {
	ms, err := m.Get(id)
	if err != nil {
		return nil, err
	}
	dir := ms.WorktreePath
	if dir == "" {
		dir = ms.ProjectPath
	}
	if dir == "" {
		return nil, errors.New("mission has no associated workspace directory")
	}
	files, unified, truncated, err := m.wt.Diff(ctx, dir, ms.BaseCommit)
	if err != nil {
		return nil, err
	}
	return &protocol.DiffResponse{
		MissionID:    id,
		Branch:       ms.WorktreeBranch,
		BaseCommit:   ms.BaseCommit,
		FilesChanged: files,
		UnifiedDiff:  unified,
		Truncated:    truncated,
	}, nil
}

// MergeWorktree safely merges a mission's isolated branch into its primary repo.
func (m *Manager) MergeWorktree(ctx context.Context, id string) error {
	ms, err := m.Get(id)
	if err != nil {
		return err
	}
	if !ms.UseWorktree || ms.WorktreeBranch == "" {
		return errors.New("mission does not have an isolated worktree")
	}
	m.closeActiveSession(id)
	if err := m.wt.Merge(ctx, ms.ProjectPath, ms.WorktreePath, ms.WorktreeBranch); err != nil {
		return err
	}
	m.mu.Lock()
	if cur, ok := m.store[id]; ok {
		cur.WorktreePath = ""
		cur.UpdatedAt = time.Now().UTC()
		m.saveLocked()
	}
	m.mu.Unlock()
	return nil
}

// DiscardWorktree removes a mission's isolated worktree and branch without touching primary repo.
func (m *Manager) DiscardWorktree(ctx context.Context, id string) error {
	ms, err := m.Get(id)
	if err != nil {
		return err
	}
	if !ms.UseWorktree {
		return errors.New("mission does not have an isolated worktree")
	}
	m.closeActiveSession(id)
	if err := m.wt.Discard(ctx, ms.ProjectPath, ms.WorktreePath, ms.WorktreeBranch); err != nil {
		return err
	}
	m.mu.Lock()
	if cur, ok := m.store[id]; ok {
		cur.WorktreePath = ""
		cur.WorktreeBranch = ""
		cur.UpdatedAt = time.Now().UTC()
		m.saveLocked()
	}
	m.mu.Unlock()
	return nil
}

// Subscribe returns buffered history events and a live channel for WS streaming.
func (m *Manager) Subscribe(id string) ([]protocol.StreamEvent, <-chan protocol.StreamEvent, func(), error) {
	m.mu.RLock()
	run, ok := m.active[id]
	_, exists := m.store[id]
	m.mu.RUnlock()
	if !exists {
		return nil, nil, nil, fmt.Errorf("mission %q not found", id)
	}
	if !ok {
		return nil, nil, func() {}, nil
	}
	ch := make(chan protocol.StreamEvent, 128)
	run.mu.Lock()
	history := append([]protocol.StreamEvent(nil), run.events...)
	run.subs[ch] = struct{}{}
	run.mu.Unlock()

	unsub := func() {
		run.mu.Lock()
		if _, present := run.subs[ch]; present {
			delete(run.subs, ch)
			close(ch)
		}
		run.mu.Unlock()
	}
	return history, ch, unsub, nil
}

// Shutdown cancels and closes all active sessions cleanly.
func (m *Manager) Shutdown(_ context.Context) {
	m.mu.Lock()
	ids := make([]string, 0, len(m.active))
	for id := range m.active {
		ids = append(ids, id)
	}
	m.mu.Unlock()
	for _, id := range ids {
		m.closeActiveSession(id)
	}
}

func (m *Manager) closeActiveSession(id string) {
	m.mu.Lock()
	run, ok := m.active[id]
	delete(m.active, id)
	m.mu.Unlock()
	if !ok {
		return
	}
	if run.cancelTurn != nil {
		run.cancelTurn()
	}
	if run.session != nil {
		_ = run.session.Close()
	}
}

func (m *Manager) launchTurn(id string, run *activeRun, prompt string) {
	turnCtx, cancel := context.WithCancel(context.Background())
	m.mu.Lock()
	ms, ok := m.store[id]
	if ok {
		turn := protocol.TurnRecord{
			Index:     len(ms.Turns),
			Prompt:    prompt,
			StartedAt: time.Now().UTC(),
		}
		ms.Turns = append(ms.Turns, turn)
		ms.UpdatedAt = time.Now().UTC()
		m.saveLocked()
	}
	run.cancelTurn = cancel
	m.mu.Unlock()

	go func() {
		defer cancel()
		err := run.session.Prompt(turnCtx, prompt)
		m.finalizeTurn(id, err)
	}()
}

func (m *Manager) pumpEvents(id string, run *activeRun) {
	for ev := range run.session.Events() {
		run.mu.Lock()
		run.events = append(run.events, ev)
		if len(run.events) > maxEventHistory {
			run.events = append([]protocol.StreamEvent(nil), run.events[len(run.events)-maxEventHistory:]...)
		}
		for ch := range run.subs {
			select {
			case ch <- ev:
			default:
			}
		}
		run.mu.Unlock()

		m.applyEventToMission(id, ev)
	}
}

func (m *Manager) applyEventToMission(id string, ev protocol.StreamEvent) {
	m.mu.Lock()
	defer m.mu.Unlock()
	ms, ok := m.store[id]
	if !ok {
		return
	}
	lastIdx := len(ms.Turns) - 1
	switch ev.Type {
	case protocol.EventTextDelta:
		if mp, ok := ev.Data.(map[string]any); ok {
			if txt, ok := mp["text"].(string); ok && lastIdx >= 0 {
				ms.Turns[lastIdx].Response += txt
			}
			if title, ok := mp["session_title"].(string); ok && strings.TrimSpace(title) != "" {
				ms.Title = strings.TrimSpace(title)
			}
		}
	case protocol.EventThoughtDelta:
		if mp, ok := ev.Data.(map[string]any); ok {
			if txt, ok := mp["text"].(string); ok && lastIdx >= 0 {
				ms.Turns[lastIdx].Thoughts += txt
			}
		}
	case protocol.EventPermissionReq:
		if req, ok := ev.Data.(protocol.PendingApproval); ok {
			reqCopy := req
			ms.PendingApproval = &reqCopy
			ms.Status = protocol.StatusAwaitingApproval
			ms.UpdatedAt = time.Now().UTC()
			m.saveLocked()
			snap := m.cloneMission(ms)
			go func() { m.notifyStateChange(snap) }()
		}
	case protocol.EventUsageUpdate:
		if u, ok := ev.Data.(protocol.UsageMetrics); ok {
			if u.TotalTokens > 0 {
				ms.Usage.InputTokens = u.InputTokens
				ms.Usage.OutputTokens = u.OutputTokens
				ms.Usage.ThinkingTokens = u.ThinkingTokens
				ms.Usage.CacheReadTokens = u.CacheReadTokens
				ms.Usage.CacheWriteToken = u.CacheWriteToken
				ms.Usage.TotalTokens = u.TotalTokens
				if lastIdx >= 0 {
					ms.Turns[lastIdx].Usage = u
				}
			}
			if u.ContextSize > 0 {
				ms.Usage.ContextUsed = u.ContextUsed
				ms.Usage.ContextSize = u.ContextSize
			}
		}
	case protocol.EventTurnComplete:
		if mp, ok := ev.Data.(map[string]any); ok {
			if stop, ok := mp["stop_reason"].(string); ok && lastIdx >= 0 {
				ms.Turns[lastIdx].StopReason = stop
			}
			if u, ok := mp["usage"].(protocol.UsageMetrics); ok && u.TotalTokens > 0 {
				ms.Usage.InputTokens = u.InputTokens
				ms.Usage.OutputTokens = u.OutputTokens
				ms.Usage.ThinkingTokens = u.ThinkingTokens
				ms.Usage.CacheReadTokens = u.CacheReadTokens
				ms.Usage.CacheWriteToken = u.CacheWriteToken
				ms.Usage.TotalTokens = u.TotalTokens
				if lastIdx >= 0 {
					ms.Turns[lastIdx].Usage = u
				}
			}
		}
		ms.UpdatedAt = time.Now().UTC()
	case protocol.EventError:
		if mp, ok := ev.Data.(map[string]any); ok {
			if code, _ := mp["code"].(string); code == "set_mode_warning" || code == "set_model_warning" {
				// Non-fatal warnings do not fail the mission.
				return
			}
			if msg, _ := mp["message"].(string); msg != "" {
				ms.ErrorMessage = msg
			}
		}
	}
}

func (m *Manager) finalizeTurn(id string, turnErr error) {
	now := time.Now().UTC()
	m.mu.RLock()
	ms, ok := m.store[id]
	if !ok {
		m.mu.RUnlock()
		return
	}
	dir := ms.WorktreePath
	if dir == "" {
		dir = ms.ProjectPath
	}
	base := ms.BaseCommit
	m.mu.RUnlock()

	var files []protocol.FileChange
	if dir != "" {
		if fc, _, _, err := m.wt.Diff(context.Background(), dir, base); err == nil {
			files = fc
		}
	}

	m.mu.Lock()
	defer m.mu.Unlock()
	ms, ok = m.store[id]
	if !ok {
		return
	}
	ms.PendingApproval = nil
	ms.FilesChanged = files
	if len(ms.Turns) > 0 {
		last := &ms.Turns[len(ms.Turns)-1]
		last.EndedAt = &now
		if turnErr != nil {
			last.Error = redact.Text(turnErr.Error())
		}
		ms.SummaryMarkdown = redact.TruncateUTF8(redact.Text(strings.TrimSpace(last.Response)), maxSummaryBytes, "\n\n… [truncated]")
	}
	if turnErr != nil {
		if errors.Is(turnErr, context.Canceled) || ms.Status == protocol.StatusCancelled {
			ms.Status = protocol.StatusCancelled
		} else {
			ms.Status = protocol.StatusFailed
			ms.ErrorMessage = redact.Text(turnErr.Error())
		}
	} else if ms.Status != protocol.StatusCancelled {
		ms.Status = protocol.StatusCompleted
	}
	ms.UpdatedAt = now
	m.saveLocked()
	snap := m.cloneMission(ms)
	go func() { m.notifyStateChange(snap) }()
}

// Handoff builds a compact, redacted continuation prompt from an existing mission
// and launches a new mission on the requested target provider/model.
func (m *Manager) Handoff(ctx context.Context, missionID string, req protocol.HandoffRequest) (*protocol.Mission, error) {
	target := strings.TrimSpace(req.TargetProvider)
	if target == "" {
		return nil, errors.New("target_provider is required")
	}
	m.mu.RLock()
	orig, ok := m.store[missionID]
	if !ok {
		m.mu.RUnlock()
		return nil, fmt.Errorf("mission %q not found", missionID)
	}
	snap := m.cloneMission(orig)
	m.mu.RUnlock()

	var sb strings.Builder
	sb.WriteString(fmt.Sprintf("Continuing Positron mission %s (previous provider: %s).\n", snap.ID, snap.Provider))
	if snap.PromptText != "" {
		sb.WriteString("Original task: ")
		sb.WriteString(redact.TruncateUTF8(snap.PromptText, 400, "…"))
		sb.WriteString("\n")
	}
	if snap.SummaryMarkdown != "" {
		sb.WriteString("Progress summary:\n")
		sb.WriteString(redact.TruncateUTF8(snap.SummaryMarkdown, 900, "…"))
		sb.WriteString("\n")
	}
	if len(snap.FilesChanged) > 0 {
		sb.WriteString("Files touched so far: ")
		limit := len(snap.FilesChanged)
		if limit > 8 {
			limit = 8
		}
		parts := make([]string, 0, limit)
		for i := 0; i < limit; i++ {
			parts = append(parts, snap.FilesChanged[i].Path)
		}
		sb.WriteString(strings.Join(parts, ", "))
		sb.WriteString("\n")
	}
	if note := strings.TrimSpace(req.Note); note != "" {
		sb.WriteString("Additional instruction: ")
		sb.WriteString(note)
		sb.WriteString("\n")
	}
	sb.WriteString("Please pick up where the previous agent left off.")

	prompt := redact.TruncateUTF8(redact.Text(sb.String()), 2048, "…")
	useWT := snap.UseWorktree
	return m.Create(ctx, protocol.CreateMissionRequest{
		ProjectSlug:      snap.ProjectSlug,
		Provider:         target,
		Model:            strings.TrimSpace(req.TargetModel),
		Mode:             snap.Mode,
		UseWorktree:      &useWT,
		Title:            "↪ " + redact.TruncateUTF8(snap.Title, 52, "…"),
		Prompt:           prompt,
		SourceDeviceKey:  snap.SourceDeviceKey,
		SourceDeviceName: snap.SourceDeviceName,
	})
}

func (m *Manager) cloneMission(src *protocol.Mission) *protocol.Mission {
	cp := *src
	if src.FilesChanged != nil {
		cp.FilesChanged = append([]protocol.FileChange(nil), src.FilesChanged...)
	}
	if src.Turns != nil {
		cp.Turns = append([]protocol.TurnRecord(nil), src.Turns...)
	}
	if src.PendingApproval != nil {
		pa := *src.PendingApproval
		pa.Options = append([]protocol.ApprovalOption(nil), src.PendingApproval.Options...)
		cp.PendingApproval = &pa
	}
	return &cp
}

func (m *Manager) load() {
	raw, err := os.ReadFile(m.dbPath)
	if err != nil {
		return
	}
	var list []*protocol.Mission
	if err := json.Unmarshal(raw, &list); err != nil {
		return
	}
	for _, ms := range list {
		if ms.Status == protocol.StatusRunning || ms.Status == protocol.StatusAwaitingApproval {
			ms.Status = protocol.StatusCancelled
			ms.PendingApproval = nil
		}
		m.store[ms.ID] = ms
	}
}

func (m *Manager) saveLocked() {
	list := make([]*protocol.Mission, 0, len(m.store))
	for _, ms := range m.store {
		list = append(list, ms)
	}
	raw, err := json.MarshalIndent(list, "", "  ")
	if err != nil {
		return
	}
	tmp := m.dbPath + ".tmp"
	if err := os.WriteFile(tmp, raw, 0o600); err != nil {
		return
	}
	_ = os.Rename(tmp, m.dbPath)
}

func newMissionID() string {
	b := make([]byte, 6)
	_, _ = rand.Read(b)
	return fmt.Sprintf("m-%d-%s", time.Now().Unix(), hex.EncodeToString(b))
}
