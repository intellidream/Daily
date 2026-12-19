package ollama

import (
	"bufio"
	"bytes"
	"context"
	"encoding/json"
	"fmt"
	"net/http"
	"strings"
	"sync"
	"time"

	"github.com/intellidream/daily/positron-daemon/internal/adapters"
	"github.com/intellidream/daily/positron-daemon/internal/protocol"
)

type chatMessage struct {
	Role     string `json:"role"`
	Content  string `json:"content"`
	Thinking string `json:"thinking,omitempty"`
}

type chatRequest struct {
	Model    string        `json:"model"`
	Messages []chatMessage `json:"messages"`
	Stream   bool          `json:"stream"`
}

type chatChunk struct {
	Message         chatMessage `json:"message"`
	Done            bool        `json:"done"`
	DoneReason      string      `json:"done_reason,omitempty"`
	PromptEvalCount int64       `json:"prompt_eval_count,omitempty"`
	EvalCount       int64       `json:"eval_count,omitempty"`
	Error           string      `json:"error,omitempty"`
}

type session struct {
	baseURL   string
	client    *http.Client
	cfg       adapters.SessionConfig
	sessionID string
	events    chan protocol.StreamEvent

	mu         sync.Mutex
	history    []chatMessage
	cancelTurn context.CancelFunc
	closed     bool
}

func newSession(baseURL string, client *http.Client, cfg adapters.SessionConfig) *session {
	sysPrompt := fmt.Sprintf(
		"You are Orbit Positron's local coding assistant. Project directory: %s. Execution mode: %s. "+
			"Be concise, accurate, and provide concrete code snippets or step-by-step plans. Note: you do not execute shell commands directly in local Ollama mode.",
		cfg.WorkDir, cfg.Mode,
	)
	return &session{
		baseURL:   baseURL,
		client:    client,
		cfg:       cfg,
		sessionID: fmt.Sprintf("ollama-%s", cfg.MissionID),
		events:    make(chan protocol.StreamEvent, 64),
		history:   []chatMessage{{Role: "system", Content: sysPrompt}},
	}
}

func (s *session) SessionID() string                       { return s.sessionID }
func (s *session) Events() <-chan protocol.StreamEvent     { return s.events }
func (s *session) Approve(_, _ string) error               { return nil }

func (s *session) Prompt(ctx context.Context, text string) error {
	s.mu.Lock()
	if s.closed {
		s.mu.Unlock()
		return fmt.Errorf("ollama session closed")
	}
	s.history = append(s.history, chatMessage{Role: "user", Content: text})
	msgs := append([]chatMessage(nil), s.history...)
	turnCtx, cancel := context.WithCancel(ctx)
	s.cancelTurn = cancel
	s.mu.Unlock()

	go s.runStream(turnCtx, msgs)
	return nil
}

func (s *session) runStream(ctx context.Context, msgs []chatMessage) {
	defer func() {
		s.mu.Lock()
		s.cancelTurn = nil
		s.mu.Unlock()
	}()

	payload, err := json.Marshal(chatRequest{
		Model:    s.cfg.Model,
		Messages: msgs,
		Stream:   true,
	})
	if err != nil {
		s.emit(protocol.EventError, map[string]any{"message": err.Error()})
		return
	}

	req, err := http.NewRequestWithContext(ctx, http.MethodPost, s.baseURL+"/api/chat", bytes.NewReader(payload))
	if err != nil {
		s.emit(protocol.EventError, map[string]any{"message": err.Error()})
		return
	}
	req.Header.Set("Content-Type", "application/json")

	resp, err := s.client.Do(req)
	if err != nil {
		if ctx.Err() == nil {
			s.emit(protocol.EventError, map[string]any{"message": err.Error()})
		}
		return
	}
	defer resp.Body.Close()

	if resp.StatusCode >= 300 {
		s.emit(protocol.EventError, map[string]any{"message": fmt.Sprintf("ollama /api/chat HTTP %d", resp.StatusCode)})
		return
	}

	var assistantText strings.Builder
	var lastIn, lastOut int64
	stopReason := "stop"

	scanner := bufio.NewScanner(resp.Body)
	scanner.Buffer(make([]byte, 0, 64*1024), 1024*1024)
	for scanner.Scan() {
		line := strings.TrimSpace(scanner.Text())
		if line == "" {
			continue
		}
		var chunk chatChunk
		if err := json.Unmarshal([]byte(line), &chunk); err != nil {
			continue
		}
		if chunk.Error != "" {
			s.emit(protocol.EventError, map[string]any{"message": chunk.Error})
			return
		}
		if chunk.Message.Thinking != "" {
			s.emit(protocol.EventThoughtDelta, map[string]any{"text": chunk.Message.Thinking})
		}
		if chunk.Message.Content != "" {
			assistantText.WriteString(chunk.Message.Content)
			s.emit(protocol.EventTextDelta, map[string]any{"text": chunk.Message.Content})
		}
		if chunk.Done {
			lastIn = chunk.PromptEvalCount
			lastOut = chunk.EvalCount
			if chunk.DoneReason != "" {
				stopReason = chunk.DoneReason
			}
		}
	}
	if err := scanner.Err(); err != nil && ctx.Err() == nil {
		s.emit(protocol.EventError, map[string]any{"message": err.Error()})
		return
	}

	s.mu.Lock()
	if assistantText.Len() > 0 {
		s.history = append(s.history, chatMessage{Role: "assistant", Content: assistantText.String()})
	}
	s.mu.Unlock()

	if lastIn > 0 || lastOut > 0 {
		s.emit(protocol.EventUsageUpdate, protocol.UsageMetrics{
			InputTokens:  lastIn,
			OutputTokens: lastOut,
			TotalTokens:  lastIn + lastOut,
		})
	}
	s.emit(protocol.EventTurnComplete, map[string]any{"stop_reason": stopReason})
}

func (s *session) Cancel(_ context.Context) error {
	s.mu.Lock()
	cancel := s.cancelTurn
	s.mu.Unlock()
	if cancel != nil {
		cancel()
	}
	return nil
}

func (s *session) Close() error {
	s.mu.Lock()
	if s.closed {
		s.mu.Unlock()
		return nil
	}
	s.closed = true
	cancel := s.cancelTurn
	s.mu.Unlock()
	if cancel != nil {
		cancel()
	}
	close(s.events)
	return nil
}

func (s *session) emit(typ protocol.StreamEventType, data any) {
	s.mu.Lock()
	closed := s.closed
	s.mu.Unlock()
	if closed {
		return
	}
	select {
	case s.events <- protocol.StreamEvent{
		Timestamp: time.Now().UnixMilli(),
		MissionID: s.cfg.MissionID,
		Type:      typ,
		Data:      data,
	}:
	default:
	}
}
