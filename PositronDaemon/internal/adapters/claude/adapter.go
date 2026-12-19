package claude

import (
	"bufio"
	"context"
	"errors"
	"fmt"
	"os"
	"os/exec"
	"path/filepath"
	"strings"
	"sync"
	"time"

	"github.com/intellidream/daily/positron-daemon/internal/adapters"
	"github.com/intellidream/daily/positron-daemon/internal/protocol"
)

// Adapter implements adapters.ProviderAdapter for Anthropic Claude Code (`claude`).
type Adapter struct {
	BinaryOverride string
}

func NewAdapter(binaryOverride string) *Adapter {
	return &Adapter{BinaryOverride: binaryOverride}
}

func (a *Adapter) ID() string   { return "claude" }
func (a *Adapter) Name() string { return "Claude Code" }

func (a *Adapter) resolveBinary() (string, error) {
	if p := strings.TrimSpace(a.BinaryOverride); p != "" {
		if _, err := os.Stat(p); err == nil {
			return p, nil
		}
		return "", fmt.Errorf("configured claude binary not found: %s", p)
	}
	if p, err := exec.LookPath("claude"); err == nil {
		return p, nil
	}
	home, _ := os.UserHomeDir()
	candidates := []string{
		filepath.Join(home, ".local", "bin", "claude"),
		"/opt/homebrew/bin/claude",
		"/usr/local/bin/claude",
	}
	for _, c := range candidates {
		if c != "" {
			if _, err := os.Stat(c); err == nil {
				return c, nil
			}
		}
	}
	return "", errors.New("claude CLI not installed")
}

func curatedModels() []protocol.ModelInfo {
	return []protocol.ModelInfo{
		{ID: "claude-sonnet-4-5", Name: "Claude Sonnet 4.5", Group: "Claude"},
		{ID: "claude-opus-4-1", Name: "Claude Opus 4.1", Group: "Claude"},
		{ID: "claude-haiku-4-5", Name: "Claude Haiku 4.5", Group: "Claude"},
	}
}

func (a *Adapter) Detect(ctx context.Context) protocol.ProviderInfo {
	info := protocol.ProviderInfo{
		ID:            a.ID(),
		Name:          a.Name(),
		Available:     false,
		SupportsACP:   false,
		SupportsQuota: true,
		Models:        curatedModels(),
		Notes:         "CLI adapter (claude -p --output-format stream-json)",
	}
	bin, err := a.resolveBinary()
	if err != nil {
		info.Notes = err.Error()
		return info
	}
	info.Available = true
	info.BinaryPath = bin
	vCtx, cancel := context.WithTimeout(ctx, 3*time.Second)
	defer cancel()
	if out, vErr := exec.CommandContext(vCtx, bin, "--version").Output(); vErr == nil {
		info.Version = strings.TrimSpace(strings.Split(string(out), "\n")[0])
	}
	return info
}

func (a *Adapter) FetchQuota(ctx context.Context) (*protocol.ProviderQuota, error) {
	if _, err := a.resolveBinary(); err != nil {
		return nil, nil
	}
	return &protocol.ProviderQuota{
		Provider:    a.ID(),
		Source:      "tracked_estimate",
		Description: "Claude Code CLI does not expose a live quota API; track usage via mission metrics.",
	}, nil
}

func (a *Adapter) StartSession(_ context.Context, cfg adapters.SessionConfig) (adapters.Session, error) {
	bin, err := a.resolveBinary()
	if err != nil {
		return nil, err
	}
	return &session{
		binary: bin,
		cfg:    cfg,
		events: make(chan protocol.StreamEvent, 64),
	}, nil
}

type session struct {
	binary    string
	cfg       adapters.SessionConfig
	events    chan protocol.StreamEvent
	mu        sync.Mutex
	sessionID string
	cancel    context.CancelFunc
	closed    bool
}

func (s *session) SessionID() string {
	s.mu.Lock()
	defer s.mu.Unlock()
	return s.sessionID
}

func (s *session) Events() <-chan protocol.StreamEvent { return s.events }
func (s *session) Approve(_, _ string) error           { return nil }

func (s *session) Prompt(ctx context.Context, text string) error {
	s.mu.Lock()
	if s.closed {
		s.mu.Unlock()
		return errors.New("claude session closed")
	}
	resumeID := s.sessionID
	turnCtx, cancel := context.WithCancel(ctx)
	s.cancel = cancel
	s.mu.Unlock()

	args := buildArgs(s.cfg, resumeID, text)
	cmd := exec.CommandContext(turnCtx, s.binary, args...)
	cmd.Dir = s.cfg.WorkDir
	stdout, err := cmd.StdoutPipe()
	if err != nil {
		cancel()
		return err
	}
	var stderrBuf strings.Builder
	cmd.Stderr = &stderrBuf

	if err := cmd.Start(); err != nil {
		cancel()
		return fmt.Errorf("start claude: %w", err)
	}

	go func() {
		defer func() {
			s.mu.Lock()
			s.cancel = nil
			s.mu.Unlock()
		}()
		sawComplete := false
		scanner := bufio.NewScanner(stdout)
		scanner.Buffer(make([]byte, 0, 64*1024), 2*1024*1024)
		for scanner.Scan() {
			line := strings.TrimSpace(scanner.Text())
			if line == "" {
				continue
			}
			sid, evs := ParseStreamLine(s.cfg.MissionID, line)
			if sid != "" {
				s.mu.Lock()
				s.sessionID = sid
				s.mu.Unlock()
			}
			for _, ev := range evs {
				if ev.Type == protocol.EventTurnComplete {
					sawComplete = true
				}
				s.emit(ev)
			}
		}
		waitErr := cmd.Wait()
		if waitErr != nil && turnCtx.Err() == nil {
			msg := strings.TrimSpace(stderrBuf.String())
			if msg == "" {
				msg = waitErr.Error()
			}
			s.emit(protocol.StreamEvent{
				Timestamp: time.Now().UnixMilli(),
				MissionID: s.cfg.MissionID,
				Type:      protocol.EventError,
				Data:      map[string]any{"message": msg},
			})
			return
		}
		if !sawComplete && turnCtx.Err() == nil {
			s.emit(protocol.StreamEvent{
				Timestamp: time.Now().UnixMilli(),
				MissionID: s.cfg.MissionID,
				Type:      protocol.EventTurnComplete,
				Data:      map[string]any{"stop_reason": "end_turn"},
			})
		}
	}()
	return nil
}

func buildArgs(cfg adapters.SessionConfig, resumeID, prompt string) []string {
	args := []string{"-p", prompt, "--output-format", "stream-json", "--verbose"}
	switch cfg.Mode {
	case protocol.ModePlan:
		args = append(args, "--permission-mode", "plan")
	case protocol.ModeAutoSandbox:
		args = append(args, "--permission-mode", "bypassPermissions")
	default:
		args = append(args, "--permission-mode", "acceptEdits")
	}
	if strings.TrimSpace(cfg.Model) != "" {
		args = append(args, "--model", strings.TrimSpace(cfg.Model))
	}
	if resumeID != "" {
		args = append(args, "--resume", resumeID)
	}
	return args
}

func (s *session) Cancel(_ context.Context) error {
	s.mu.Lock()
	cancel := s.cancel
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
	cancel := s.cancel
	s.mu.Unlock()
	if cancel != nil {
		cancel()
	}
	close(s.events)
	return nil
}

func (s *session) emit(ev protocol.StreamEvent) {
	s.mu.Lock()
	closed := s.closed
	s.mu.Unlock()
	if closed {
		return
	}
	select {
	case s.events <- ev:
	default:
	}
}
