package antigravity

import (
	"bytes"
	"context"
	"os/exec"
	"strings"
	"time"

	"github.com/intellidream/daily/positron-daemon/internal/adapters"
	"github.com/intellidream/daily/positron-daemon/internal/protocol"
)

// Adapter implements adapters.ProviderAdapter for Google Antigravity (`agy`).
type Adapter struct {
	BinaryOverride string
}

// NewAdapter creates an Antigravity provider adapter.
func NewAdapter(binaryOverride string) *Adapter {
	return &Adapter{BinaryOverride: binaryOverride}
}

func (a *Adapter) ID() string   { return "antigravity" }
func (a *Adapter) Name() string { return "Google Antigravity" }

func (a *Adapter) Detect(ctx context.Context) protocol.ProviderInfo {
	info := protocol.ProviderInfo{
		ID:            a.ID(),
		Name:          a.Name(),
		Available:     false,
		SupportsACP:   true,
		SupportsQuota: true,
	}
	bin, err := ResolveBinary(a.BinaryOverride)
	if err != nil {
		info.Notes = err.Error()
		return info
	}
	info.Available = true
	info.BinaryPath = bin

	vCtx, cancel := context.WithTimeout(ctx, 5*time.Second)
	defer cancel()
	var out bytes.Buffer
	cmd := exec.CommandContext(vCtx, bin, "--version")
	cmd.Stdout = &out
	if err := cmd.Run(); err == nil {
		info.Version = strings.TrimSpace(strings.Split(out.String(), "\n")[0])
	}
	if models, err := FetchModels(ctx, bin); err == nil {
		info.Models = models
	}
	return info
}

func (a *Adapter) FetchQuota(ctx context.Context) (*protocol.ProviderQuota, error) {
	bin, err := ResolveBinary(a.BinaryOverride)
	if err != nil {
		return nil, err
	}
	return FetchQuota(ctx, bin)
}

func (a *Adapter) StartSession(ctx context.Context, cfg adapters.SessionConfig) (adapters.Session, error) {
	bin, err := ResolveBinary(a.BinaryOverride)
	if err != nil {
		return nil, err
	}
	return StartACPSession(ctx, bin, []string{"acp", "--stdio", "--sandbox", "--disable-telemetry"}, cfg)
}
