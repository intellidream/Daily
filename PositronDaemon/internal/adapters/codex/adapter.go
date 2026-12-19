package codex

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

// Adapter implements adapters.ProviderAdapter for OpenAI Codex CLI (`codex`).
type Adapter struct {
	BinaryOverride string
}

func NewAdapter(binaryOverride string) *Adapter {
	return &Adapter{BinaryOverride: binaryOverride}
}

func (a *Adapter) ID() string   { return "codex" }
func (a *Adapter) Name() string { return "OpenAI Codex" }

func (a *Adapter) resolveBinary() (string, error) {
	if p := strings.TrimSpace(a.BinaryOverride); p != "" {
		if _, err := os.Stat(p); err == nil {
			return p, nil
		}
		return "", fmt.Errorf("configured codex binary not found: %s", p)
	}
	if p, err := exec.LookPath("codex"); err == nil {
		return p, nil
	}
	home, _ := os.UserHomeDir()
	candidates := []string{
		filepath.Join(home, ".local", "bin", "codex"),
		"/opt/homebrew/bin/codex",
		"/usr/local/bin/codex",
	}
	for _, c := range candidates {
		if c != "" {
			if _, err := os.Stat(c); err == nil {
				return c, nil
			}
		}
	}
	return "", errors.New("codex CLI not installed")
}

func curatedModels() []protocol.ModelInfo {
	return []protocol.ModelInfo{
		{ID: "gpt-5-codex", Name: "GPT-5 Codex", Group: "OpenAI"},
		{ID: "o4-mini", Name: "o4-mini", Group: "OpenAI"},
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
		Notes:         "CLI adapter (codex exec --json)",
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

func (a *Adapter) FetchQuota(_ context.Context) (*protocol.ProviderQuota, error) {
	if _, err := a.resolveBinary(); err != nil {
		return nil, nil
	}
	return &protocol.ProviderQuota{
		Provider:    a.ID(),
		Source:      "tracked_estimate",
		Description: "Codex CLI does not expose a live quota API; track usage via mission metrics.",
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
	binary   string
	cfg      adapters.SessionConfig
	events   chan protocol.StreamEvent
	mu       sync.Mutex
	threadID string
	cancel   context.CancelFunc
	closed   bool
}

func (s *session) SessionID() string {
	s.mu.Lock()
	defer s.mu.Unlock()
	return s.threadID
}

func (s *session) Events() <-chan protocol.StreamEvent { return s.events }
func (s *session) Approve(_, _ string) error           { return nil }

func (s *session) Prompt(ctx context.Context, text string) error {
	s.mu.Lock()
	if s.closed {
		s.mu.Unlock()
		return errors.New("codex session closed")
	}
	turnCtx, cancel := context.WithCancel(ctx)
	s.cancel = cancel
	s.mu.Unlock()

	args := buildArgs(s.cfg, text)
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
		return fmt.Errorf("start codex: %w", err)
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
			tid, evs := ParseStreamLine(s.cfg.MissionID, line)
			if tid != "" {
				s.mu.Lock()
				s.threadID = tid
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
				Data:      map[string]any{"stop_reason": "completed"},
			})
		}
	}()
	return nil
}

func buildArgs(cfg adapters.SessionConfig, prompt string) []string {
	args := []string{"exec", "--json", "--cd", cfg.WorkDir}
	switch cfg.Mode {
	case protocol.ModePlan:
		args = append(args, "--sandbox", "read-only")
	case protocol.ModeAutoSandbox:
		args = append(args, "--full-auto")
	default:
		args = append(args, "--sandbox", "workspace-write")
	}
	if strings.TrimSpace(cfg.Model) != "" {
		args = append(args, "-m", strings.TrimSpace(cfg.Model))
	}
	args = append(args, prompt)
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
