package copilot

import (
	"bufio"
	"context"
	"errors"
	"fmt"
	"os"
	"os/exec"
	"strings"
	"sync"
	"time"

	"github.com/intellidream/daily/positron-daemon/internal/adapters"
	"github.com/intellidream/daily/positron-daemon/internal/protocol"
)

// Adapter implements adapters.ProviderAdapter for GitHub Copilot CLI (`copilot` or `gh copilot`).
type Adapter struct {
	BinaryOverride string
}

func NewAdapter(binaryOverride string) *Adapter {
	return &Adapter{BinaryOverride: binaryOverride}
}

func (a *Adapter) ID() string   { return "copilot" }
func (a *Adapter) Name() string { return "GitHub Copilot" }

func (a *Adapter) resolveBinary() (bin string, useGh bool, err error) {
	if p := strings.TrimSpace(a.BinaryOverride); p != "" {
		if _, statErr := os.Stat(p); statErr == nil {
			return p, strings.HasSuffix(p, "/gh") || p == "gh", nil
		}
		return "", false, fmt.Errorf("configured copilot binary not found: %s", p)
	}
	if p, lookErr := exec.LookPath("copilot"); lookErr == nil {
		return p, false, nil
	}
	if p, lookErr := exec.LookPath("gh"); lookErr == nil {
		return p, true, nil
	}
	return "", false, errors.New("copilot or gh CLI not installed")
}

func curatedModels() []protocol.ModelInfo {
	return []protocol.ModelInfo{
		{ID: "gpt-5", Name: "GPT-5 (Copilot)", Group: "Copilot"},
		{ID: "claude-sonnet-4.5", Name: "Claude Sonnet 4.5 (Copilot)", Group: "Copilot"},
		{ID: "o4-mini", Name: "o4-mini (Copilot)", Group: "Copilot"},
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
		Notes:         "CLI adapter (copilot -p / gh copilot)",
	}
	bin, useGh, err := a.resolveBinary()
	if err != nil {
		info.Notes = err.Error()
		return info
	}
	info.BinaryPath = bin
	if useGh {
		// Ensure the gh copilot extension is actually installed.
		eCtx, cancel := context.WithTimeout(ctx, 3*time.Second)
		out, extErr := exec.CommandContext(eCtx, bin, "extension", "list").Output()
		cancel()
		if extErr != nil || !strings.Contains(strings.ToLower(string(out)), "copilot") {
			info.Notes = "gh CLI found, but gh-copilot extension is not installed"
			return info
		}
	}
	info.Available = true
	vCtx, cancel := context.WithTimeout(ctx, 3*time.Second)
	defer cancel()
	if out, vErr := exec.CommandContext(vCtx, bin, "--version").Output(); vErr == nil {
		info.Version = strings.TrimSpace(strings.Split(string(out), "\n")[0])
	}
	return info
}

func (a *Adapter) FetchQuota(_ context.Context) (*protocol.ProviderQuota, error) {
	if _, _, err := a.resolveBinary(); err != nil {
		return nil, nil
	}
	return &protocol.ProviderQuota{
		Provider:    a.ID(),
		Source:      "tracked_estimate",
		Description: "Copilot CLI does not expose a live quota API; track usage via mission metrics.",
	}, nil
}

func (a *Adapter) StartSession(_ context.Context, cfg adapters.SessionConfig) (adapters.Session, error) {
	bin, useGh, err := a.resolveBinary()
	if err != nil {
		return nil, err
	}
	return &session{
		binary: bin,
		useGh:  useGh,
		cfg:    cfg,
		events: make(chan protocol.StreamEvent, 64),
	}, nil
}

type session struct {
	binary string
	useGh  bool
	cfg    adapters.SessionConfig
	events chan protocol.StreamEvent
	mu     sync.Mutex
	cancel context.CancelFunc
	closed bool
}

func (s *session) SessionID() string                   { return "copilot-" + s.cfg.MissionID }
func (s *session) Events() <-chan protocol.StreamEvent { return s.events }
func (s *session) Approve(_, _ string) error           { return nil }

func (s *session) Prompt(ctx context.Context, text string) error {
	s.mu.Lock()
	if s.closed {
		s.mu.Unlock()
		return errors.New("copilot session closed")
	}
	turnCtx, cancel := context.WithCancel(ctx)
	s.cancel = cancel
	s.mu.Unlock()

	args := buildArgs(s.useGh, s.cfg, text)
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
		return fmt.Errorf("start copilot: %w", err)
	}

	go func() {
		defer func() {
			s.mu.Lock()
			s.cancel = nil
			s.mu.Unlock()
		}()
		scanner := bufio.NewScanner(stdout)
		scanner.Buffer(make([]byte, 0, 64*1024), 1024*1024)
		for scanner.Scan() {
			ev := ParseOutputLine(s.cfg.MissionID, scanner.Text())
			if ev != nil {
				s.emit(*ev)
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
		if turnCtx.Err() == nil {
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

func buildArgs(useGh bool, cfg adapters.SessionConfig, prompt string) []string {
	if useGh {
		if cfg.Mode == protocol.ModePlan {
			return []string{"copilot", "explain", prompt}
		}
		return []string{"copilot", "suggest", "-t", "shell", prompt}
	}
	args := []string{"-p", prompt}
	if strings.TrimSpace(cfg.Model) != "" {
		args = append(args, "--model", strings.TrimSpace(cfg.Model))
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
