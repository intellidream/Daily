package adapters

import (
	"context"
	"errors"
	"fmt"
	"os/exec"
	"strings"

	"github.com/intellidream/daily/positron-daemon/internal/protocol"
)

// ErrNotImplementedYet is returned when invoking a Phase 3 detector adapter.
var ErrNotImplementedYet = errors.New("provider execution adapter is scheduled for Phase 3")

// SessionConfig configures a single agent session inside a repo or worktree.
type SessionConfig struct {
	MissionID string
	WorkDir   string
	Model     string
	Effort    string
	Mode      protocol.ExecutionMode
}

// Session represents an interactive streaming coding session with an agent provider.
type Session interface {
	SessionID() string
	Prompt(ctx context.Context, text string) error
	Approve(requestID, optionID string) error
	Cancel(ctx context.Context) error
	Events() <-chan protocol.StreamEvent
	Close() error
}

// ProviderAdapter abstracts CLI/ACP/SDK agent backends under OAP/1.
type ProviderAdapter interface {
	ID() string
	Name() string
	Detect(ctx context.Context) protocol.ProviderInfo
	FetchQuota(ctx context.Context) (*protocol.ProviderQuota, error)
	StartSession(ctx context.Context, cfg SessionConfig) (Session, error)
}

// DetectorAdapter reports availability and placeholder quota info for Phase 3 providers
// without crashing when binaries are absent.
type DetectorAdapter struct {
	id            string
	name          string
	binaries      []string
	isLocal       bool
	supportsACP   bool
	supportsQuota bool
	notes         string
}

// NewDetectorAdapter constructs a read-only binary detector for a future adapter.
func NewDetectorAdapter(id, name string, binaries []string, isLocal, supportsACP, supportsQuota bool, notes string) *DetectorAdapter {
	return &DetectorAdapter{
		id:            id,
		name:          name,
		binaries:      binaries,
		isLocal:       isLocal,
		supportsACP:   supportsACP,
		supportsQuota: supportsQuota,
		notes:         notes,
	}
}

func (d *DetectorAdapter) ID() string   { return d.id }
func (d *DetectorAdapter) Name() string { return d.name }

func (d *DetectorAdapter) Detect(ctx context.Context) protocol.ProviderInfo {
	info := protocol.ProviderInfo{
		ID:            d.id,
		Name:          d.name,
		Available:     false,
		SupportsACP:   d.supportsACP,
		SupportsQuota: d.supportsQuota,
		Notes:         d.notes,
	}
	for _, bin := range d.binaries {
		if path, err := exec.LookPath(bin); err == nil {
			info.Available = true
			info.BinaryPath = path
			if ver, vErr := probeVersion(ctx, path); vErr == nil {
				info.Version = ver
			}
			break
		}
	}
	return info
}

func (d *DetectorAdapter) FetchQuota(ctx context.Context) (*protocol.ProviderQuota, error) {
	info := d.Detect(ctx)
	if !info.Available {
		return nil, nil
	}
	if d.isLocal {
		return &protocol.ProviderQuota{
			Provider:    d.id,
			Source:      "local_unlimited",
			Description: "Local on-device inference — unlimited quota, $0 cost.",
			Groups: []protocol.QuotaGroup{
				{
					Name: "Local Models",
					Buckets: []protocol.QuotaBucket{
						{
							ID:                d.id + "-local",
							Name:              "Local Compute",
							Window:            "unlimited",
							RemainingFraction: 1.0,
						},
					},
				},
			},
		}, nil
	}
	return nil, nil
}

func (d *DetectorAdapter) StartSession(_ context.Context, _ SessionConfig) (Session, error) {
	return nil, fmt.Errorf("%s: %w", d.name, ErrNotImplementedYet)
}

func probeVersion(ctx context.Context, binary string) (string, error) {
	cmd := exec.CommandContext(ctx, binary, "--version")
	out, err := cmd.Output()
	if err != nil {
		return "", err
	}
	line := strings.TrimSpace(strings.Split(string(out), "\n")[0])
	return line, nil
}
