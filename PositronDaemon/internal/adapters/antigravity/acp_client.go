package antigravity

import (
	"bufio"
	"context"
	"encoding/json"
	"errors"
	"fmt"
	"io"
	"os/exec"
	"strings"
	"sync"
	"sync/atomic"
	"time"

	"github.com/intellidream/daily/positron-daemon/internal/adapters"
	"github.com/intellidream/daily/positron-daemon/internal/protocol"
	"github.com/intellidream/daily/positron-daemon/internal/redact"
)

const (
	maxScannerTokenBytes = 4 * 1024 * 1024
	maxToolOutputBytes   = 8 * 1024
	rpcHandshakeTimeout  = 30 * time.Second
)

type rpcEnvelope struct {
	JSONRPC string          `json:"jsonrpc"`
	ID      json.RawMessage `json:"id,omitempty"`
	Method  string          `json:"method,omitempty"`
	Params  json.RawMessage `json:"params,omitempty"`
	Result  json.RawMessage `json:"result,omitempty"`
	Error   *rpcError       `json:"error,omitempty"`
}

type rpcError struct {
	Code    int    `json:"code"`
	Message string `json:"message"`
}

type pendingPerm struct {
	rpcID json.RawMessage
	ch    chan string // selected optionID; "" means cancelled/denied
}

// ACPSession manages a live bidirectional JSON-RPC session with `agy acp --stdio`.
type ACPSession struct {
	missionID string
	sessionID string
	cmd       *exec.Cmd
	stdin     io.WriteCloser
	stdout    io.ReadCloser

	writeMu sync.Mutex

	nextID     atomic.Int64
	rpcMu      sync.Mutex
	pendingRPC map[string]chan rpcEnvelope

	permMu       sync.Mutex
	pendingPerms map[string]*pendingPerm

	eventSeq atomic.Int64
	emitMu   sync.Mutex
	closed   bool
	events   chan protocol.StreamEvent

	done     chan struct{}
	closeOnce sync.Once
	readerWG sync.WaitGroup
}

// ModeToACP maps Positron execution modes to verified Antigravity ACP mode IDs.
func ModeToACP(mode protocol.ExecutionMode) string {
	switch mode {
	case protocol.ModePlan:
		return "plan"
	case protocol.ModeSafeWorktree:
		return "accept-edits"
	case protocol.ModeAutoSandbox:
		return "auto"
	default:
		return "default"
	}
}

// StartACPSession spawns the ACP subprocess, runs initialize + session/new + mode/model setup,
// and returns a streaming adapters.Session.
func StartACPSession(ctx context.Context, binary string, args []string, cfg adapters.SessionConfig) (*ACPSession, error) {
	cmd := exec.Command(binary, args...)
	if cfg.WorkDir != "" {
		cmd.Dir = cfg.WorkDir
	}
	stdin, err := cmd.StdinPipe()
	if err != nil {
		return nil, fmt.Errorf("acp stdin pipe: %w", err)
	}
	stdout, err := cmd.StdoutPipe()
	if err != nil {
		_ = stdin.Close()
		return nil, fmt.Errorf("acp stdout pipe: %w", err)
	}
	// Discard stderr into a bounded buffer to avoid blocking child process if verbose.
	cmd.Stderr = io.Discard

	if err := cmd.Start(); err != nil {
		_ = stdin.Close()
		_ = stdout.Close()
		return nil, fmt.Errorf("start acp process %s: %w", binary, err)
	}

	s := &ACPSession{
		missionID:    cfg.MissionID,
		cmd:          cmd,
		stdin:        stdin,
		stdout:       stdout,
		pendingRPC:   make(map[string]chan rpcEnvelope),
		pendingPerms: make(map[string]*pendingPerm),
		events:       make(chan protocol.StreamEvent, 256),
		done:         make(chan struct{}),
	}

	s.readerWG.Add(1)
	go s.readLoop()

	initCtx, cancel := context.WithTimeout(ctx, rpcHandshakeTimeout)
	defer cancel()

	// 1. initialize
	initParams := map[string]any{
		"protocolVersion": 1,
		"clientCapabilities": map[string]any{
			"fs": map[string]bool{
				"readTextFile":  false,
				"writeTextFile": false,
			},
			"terminal": false,
		},
		"clientInfo": map[string]string{
			"name":    "orbit-positron",
			"version": protocol.DaemonVersion,
		},
	}
	if _, err := s.call(initCtx, "initialize", initParams); err != nil {
		_ = s.Close()
		return nil, fmt.Errorf("acp initialize: %w", err)
	}

	// 2. session/new
	cwd := cfg.WorkDir
	if cwd == "" {
		cwd = "."
	}
	newRes, err := s.call(initCtx, "session/new", map[string]any{
		"cwd":        cwd,
		"mcpServers": []any{},
	})
	if err != nil {
		_ = s.Close()
		return nil, fmt.Errorf("acp session/new: %w", err)
	}
	var newParsed struct {
		SessionID string `json:"sessionId"`
	}
	if err := json.Unmarshal(newRes, &newParsed); err != nil || newParsed.SessionID == "" {
		_ = s.Close()
		return nil, fmt.Errorf("acp session/new returned invalid sessionId: %s", string(newRes))
	}
	s.sessionID = newParsed.SessionID

	// 3. session/set_mode
	acpMode := ModeToACP(cfg.Mode)
	if _, err := s.call(initCtx, "session/set_mode", map[string]any{
		"sessionId": s.sessionID,
		"modeId":    acpMode,
	}); err != nil {
		s.emit(protocol.EventError, map[string]any{
			"code":    "set_mode_warning",
			"message": fmt.Sprintf("could not set ACP mode %q: %v", acpMode, err),
		})
	}

	// 4. session/set_model (optional)
	if strings.TrimSpace(cfg.Model) != "" {
		if _, err := s.call(initCtx, "session/set_model", map[string]any{
			"sessionId": s.sessionID,
			"modelId":   cfg.Model,
		}); err != nil {
			s.emit(protocol.EventError, map[string]any{
				"code":    "set_model_warning",
				"message": fmt.Sprintf("could not set ACP model %q: %v", cfg.Model, err),
			})
		}
	}

	return s, nil
}

func (s *ACPSession) SessionID() string                    { return s.sessionID }
func (s *ACPSession) Events() <-chan protocol.StreamEvent  { return s.events }

// Prompt sends a user turn and blocks until the ACP server returns its stopReason and usage.
func (s *ACPSession) Prompt(ctx context.Context, text string) error {
	params := map[string]any{
		"sessionId": s.sessionID,
		"prompt": []map[string]string{
			{"type": "text", "text": text},
		},
	}
	res, err := s.call(ctx, "session/prompt", params)
	if err != nil {
		if errors.Is(ctx.Err(), context.Canceled) {
			_ = s.Cancel(context.Background())
		}
		s.emit(protocol.EventError, map[string]any{
			"code":    "prompt_error",
			"message": redact.Text(err.Error()),
		})
		return err
	}

	var parsed struct {
		StopReason string `json:"stopReason"`
		Usage      struct {
			InputTokens       int64 `json:"inputTokens"`
			OutputTokens      int64 `json:"outputTokens"`
			CachedReadTokens  int64 `json:"cachedReadTokens"`
			CachedWriteTokens int64 `json:"cachedWriteTokens"`
			ThoughtTokens     int64 `json:"thoughtTokens"`
			TotalTokens       int64 `json:"totalTokens"`
		} `json:"usage"`
	}
	_ = json.Unmarshal(res, &parsed)

	usage := protocol.UsageMetrics{
		InputTokens:     parsed.Usage.InputTokens,
		OutputTokens:    parsed.Usage.OutputTokens,
		ThinkingTokens:  parsed.Usage.ThoughtTokens,
		CacheReadTokens: parsed.Usage.CachedReadTokens,
		CacheWriteToken: parsed.Usage.CachedWriteTokens,
		TotalTokens:     parsed.Usage.TotalTokens,
	}
	status := protocol.StatusCompleted
	if strings.EqualFold(parsed.StopReason, "cancelled") {
		status = protocol.StatusCancelled
	}
	s.emit(protocol.EventTurnComplete, map[string]any{
		"status":      status,
		"stop_reason": parsed.StopReason,
		"usage":       usage,
	})
	return nil
}

// Approve resolves a pending `session/request_permission` prompt.
// Passing an empty optionID cancels/denies the permission request.
func (s *ACPSession) Approve(requestID, optionID string) error {
	s.permMu.Lock()
	perm, ok := s.pendingPerms[requestID]
	if ok {
		delete(s.pendingPerms, requestID)
	}
	s.permMu.Unlock()
	if !ok {
		return fmt.Errorf("permission request %q not found or already resolved", requestID)
	}
	select {
	case perm.ch <- optionID:
	default:
	}
	return nil
}

// Cancel sends `session/cancel` and cancels any pending permission waits.
func (s *ACPSession) Cancel(_ context.Context) error {
	s.cancelPendingPerms()
	return s.sendJSON(map[string]any{
		"jsonrpc": "2.0",
		"method":  "session/cancel",
		"params": map[string]any{
			"sessionId": s.sessionID,
		},
	})
}

// Close shuts down the ACP subprocess and cleans up channels safely.
func (s *ACPSession) Close() error {
	s.closeOnce.Do(func() {
		close(s.done)
		s.cancelPendingPerms()
		s.failPendingRPCs(errors.New("acp session closed"))
		_ = s.stdin.Close()
		_ = s.stdout.Close()
		if s.cmd != nil && s.cmd.Process != nil {
			_ = s.cmd.Process.Kill()
			_, _ = s.cmd.Process.Wait()
		}
		s.readerWG.Wait()
		s.emitMu.Lock()
		s.closed = true
		close(s.events)
		s.emitMu.Unlock()
	})
	return nil
}

func (s *ACPSession) call(ctx context.Context, method string, params any) (json.RawMessage, error) {
	id := s.nextID.Add(1)
	key := fmt.Sprintf("%d", id)
	ch := make(chan rpcEnvelope, 1)

	s.rpcMu.Lock()
	s.pendingRPC[key] = ch
	s.rpcMu.Unlock()

	cleanup := func() {
		s.rpcMu.Lock()
		delete(s.pendingRPC, key)
		s.rpcMu.Unlock()
	}

	req := map[string]any{
		"jsonrpc": "2.0",
		"id":      id,
		"method":  method,
		"params":  params,
	}
	if err := s.sendJSON(req); err != nil {
		cleanup()
		return nil, err
	}

	select {
	case resp := <-ch:
		cleanup()
		if resp.Error != nil {
			return nil, fmt.Errorf("rpc %s error (%d): %s", method, resp.Error.Code, resp.Error.Message)
		}
		return resp.Result, nil
	case <-ctx.Done():
		cleanup()
		return nil, ctx.Err()
	case <-s.done:
		cleanup()
		return nil, errors.New("acp session closed")
	}
}

func (s *ACPSession) sendJSON(v any) error {
	raw, err := json.Marshal(v)
	if err != nil {
		return err
	}
	raw = append(raw, '\n')
	s.writeMu.Lock()
	defer s.writeMu.Unlock()
	_, err = s.stdin.Write(raw)
	return err
}

func (s *ACPSession) readLoop() {
	defer s.readerWG.Done()
	scanner := bufio.NewScanner(s.stdout)
	scanner.Buffer(make([]byte, 64*1024), maxScannerTokenBytes)

	for scanner.Scan() {
		line := strings.TrimSpace(scanner.Text())
		if line == "" {
			continue
		}
		var env rpcEnvelope
		if err := json.Unmarshal([]byte(line), &env); err != nil {
			continue
		}

		// Server-initiated request or notification (has method).
		if env.Method != "" {
			switch env.Method {
			case "session/update":
				s.handleSessionUpdate(env.Params)
			case "session/request_permission":
				if len(env.ID) > 0 {
					s.handlePermissionRequest(env.ID, env.Params)
				}
			}
			continue
		}

		// Response to a client-initiated RPC call.
		if len(env.ID) > 0 {
			key := normalizeID(env.ID)
			s.rpcMu.Lock()
			ch, ok := s.pendingRPC[key]
			s.rpcMu.Unlock()
			if ok {
				select {
				case ch <- env:
				default:
				}
			}
		}
	}

	if err := scanner.Err(); err != nil && !errors.Is(err, io.ErrClosedPipe) {
		s.emit(protocol.EventError, map[string]any{
			"code":    "acp_stream_error",
			"message": redact.Text(err.Error()),
		})
	}
	s.failPendingRPCs(errors.New("acp stdout closed"))
}

func (s *ACPSession) handleSessionUpdate(raw json.RawMessage) {
	var params struct {
		Update map[string]any `json:"update"`
	}
	if err := json.Unmarshal(raw, &params); err != nil || params.Update == nil {
		return
	}
	u := params.Update
	kind, _ := u["sessionUpdate"].(string)

	switch kind {
	case "agent_thought_chunk":
		if text := extractContentText(u["content"]); text != "" {
			s.emit(protocol.EventThoughtDelta, map[string]any{"text": text})
		}
	case "agent_message_chunk":
		if text := extractContentText(u["content"]); text != "" {
			s.emit(protocol.EventTextDelta, map[string]any{"text": text})
		}
	case "tool_call":
		toolCallID, _ := u["toolCallId"].(string)
		title, _ := u["title"].(string)
		tKind, _ := u["kind"].(string)
		preview := ""
		if rawIn, ok := u["rawInput"]; ok && rawIn != nil {
			if b, err := json.Marshal(rawIn); err == nil {
				preview = redact.TruncateUTF8(redact.Text(string(b)), 1024, "…")
			}
		}
		s.emit(protocol.EventToolStart, map[string]any{
			"tool_call_id": toolCallID,
			"title":        redact.Text(title),
			"kind":         tKind,
			"input":        preview,
		})
	case "tool_call_update":
		toolCallID, _ := u["toolCallId"].(string)
		status, _ := u["status"].(string)
		outText := ""
		if rawOut, ok := u["rawOutput"]; ok && rawOut != nil {
			if b, err := json.Marshal(rawOut); err == nil {
				outText = redact.TruncateUTF8(redact.Text(string(b)), maxToolOutputBytes, "\n… [truncated]")
			}
		} else if c := extractContentListText(u["content"]); c != "" {
			outText = redact.TruncateUTF8(redact.Text(c), maxToolOutputBytes, "\n… [truncated]")
		}
		if outText != "" {
			s.emit(protocol.EventToolOutput, map[string]any{
				"tool_call_id": toolCallID,
				"output":       outText,
			})
		}
		if status == "completed" || status == "failed" {
			s.emit(protocol.EventToolEnd, map[string]any{
				"tool_call_id": toolCallID,
				"status":       status,
			})
		}
	case "usage_update":
		metrics := protocol.UsageMetrics{}
		if v, ok := asInt64(u["used"]); ok {
			metrics.ContextUsed = v
		}
		if v, ok := asInt64(u["size"]); ok {
			metrics.ContextSize = v
		}
		if meta, ok := u["_meta"].(map[string]any); ok {
			if agy, ok := meta["antigravity"].(map[string]any); ok {
				if tu, ok := agy["turnUsage"].(map[string]any); ok {
					metrics.InputTokens, _ = asInt64(tu["inputTokens"])
					metrics.OutputTokens, _ = asInt64(tu["outputTokens"])
					metrics.CacheReadTokens, _ = asInt64(tu["cachedReadTokens"])
					metrics.CacheWriteToken, _ = asInt64(tu["cachedWriteTokens"])
					metrics.ThinkingTokens, _ = asInt64(tu["thoughtTokens"])
					metrics.TotalTokens, _ = asInt64(tu["totalTokens"])
				}
			}
		}
		s.emit(protocol.EventUsageUpdate, metrics)
	case "session_info_update":
		if title, ok := u["title"].(string); ok && strings.TrimSpace(title) != "" {
			s.emit(protocol.EventTextDelta, map[string]any{"session_title": strings.TrimSpace(title)})
		}
	}
}

func (s *ACPSession) handlePermissionRequest(rpcID json.RawMessage, raw json.RawMessage) {
	var params struct {
		ToolCall struct {
			Title    string `json:"title"`
			Kind     string `json:"kind"`
			RawInput any    `json:"rawInput"`
		} `json:"toolCall"`
		Options []struct {
			OptionID string `json:"optionId"`
			Name     string `json:"name"`
			Kind     string `json:"kind"`
		} `json:"options"`
	}
	if err := json.Unmarshal(raw, &params); err != nil {
		return
	}

	reqID := "perm-" + normalizeID(rpcID)
	opts := make([]protocol.ApprovalOption, 0, len(params.Options))
	for _, o := range params.Options {
		opts = append(opts, protocol.ApprovalOption{
			OptionID: o.OptionID,
			Name:     o.Name,
			Kind:     o.Kind,
		})
	}
	preview := ""
	if params.ToolCall.RawInput != nil {
		if b, err := json.Marshal(params.ToolCall.RawInput); err == nil {
			preview = redact.TruncateUTF8(redact.Text(string(b)), 512, "…")
		}
	}
	kind := params.ToolCall.Kind
	if kind == "" {
		kind = "shell"
	}
	risk := "medium"
	lp := strings.ToLower(preview + " " + params.ToolCall.Title)
	if strings.Contains(lp, "git push") || strings.Contains(lp, "rm -rf") || strings.Contains(lp, "drop table") {
		risk = "high"
	}

	pending := &pendingPerm{
		rpcID: append(json.RawMessage(nil), rpcID...),
		ch:    make(chan string, 1),
	}
	s.permMu.Lock()
	s.pendingPerms[reqID] = pending
	s.permMu.Unlock()

	req := protocol.PendingApproval{
		RequestID:      reqID,
		Kind:           kind,
		Title:          redact.Text(params.ToolCall.Title),
		CommandPreview: preview,
		RiskLevel:      risk,
		Options:        opts,
		ExpiresAt:      time.Now().Add(15 * time.Minute),
	}
	s.emit(protocol.EventPermissionReq, req)

	// Wait asynchronously so readLoop never deadlocks while waiting for user approval.
	go func() {
		var selected string
		select {
		case selected = <-pending.ch:
		case <-s.done:
			selected = ""
		}
		var outcome map[string]any
		if strings.TrimSpace(selected) == "" {
			outcome = map[string]any{"outcome": "cancelled"}
		} else {
			outcome = map[string]any{"outcome": "selected", "optionId": selected}
		}
		var idVal any
		_ = json.Unmarshal(pending.rpcID, &idVal)
		_ = s.sendJSON(map[string]any{
			"jsonrpc": "2.0",
			"id":      idVal,
			"result":  map[string]any{"outcome": outcome},
		})
	}()
}

func (s *ACPSession) emit(evType protocol.StreamEventType, data any) {
	ev := protocol.StreamEvent{
		Seq:       s.eventSeq.Add(1),
		Timestamp: time.Now().UnixMilli(),
		MissionID: s.missionID,
		Type:      evType,
		Data:      data,
	}
	s.emitMu.Lock()
	defer s.emitMu.Unlock()
	if s.closed {
		return
	}
	select {
	case s.events <- ev:
	default:
		// Drop oldest buffered event under extreme backpressure instead of blocking reader.
		select {
		case <-s.events:
		default:
		}
		select {
		case s.events <- ev:
		default:
		}
	}
}

func (s *ACPSession) failPendingRPCs(err error) {
	s.rpcMu.Lock()
	defer s.rpcMu.Unlock()
	for k, ch := range s.pendingRPC {
		select {
		case ch <- rpcEnvelope{Error: &rpcError{Code: -32000, Message: err.Error()}}:
		default:
		}
		delete(s.pendingRPC, k)
	}
}

func (s *ACPSession) cancelPendingPerms() {
	s.permMu.Lock()
	defer s.permMu.Unlock()
	for k, p := range s.pendingPerms {
		select {
		case p.ch <- "":
		default:
		}
		delete(s.pendingPerms, k)
	}
}

func normalizeID(raw json.RawMessage) string {
	return strings.Trim(strings.TrimSpace(string(raw)), `"`)
}

func extractContentText(c any) string {
	m, ok := c.(map[string]any)
	if !ok {
		return ""
	}
	text, _ := m["text"].(string)
	return text
}

func extractContentListText(c any) string {
	list, ok := c.([]any)
	if !ok {
		return extractContentText(c)
	}
	var b strings.Builder
	for _, item := range list {
		if m, ok := item.(map[string]any); ok {
			if inner, ok := m["content"].(map[string]any); ok {
				if t, ok := inner["text"].(string); ok {
					b.WriteString(t)
				}
			} else if t, ok := m["text"].(string); ok {
				b.WriteString(t)
			}
		}
	}
	return b.String()
}

func asInt64(v any) (int64, bool) {
	switch n := v.(type) {
	case float64:
		return int64(n), true
	case int64:
		return n, true
	case json.Number:
		i, err := n.Int64()
		return i, err == nil
	default:
		return 0, false
	}
}
