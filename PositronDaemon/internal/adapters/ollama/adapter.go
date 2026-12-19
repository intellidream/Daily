package ollama

import (
	"context"
	"encoding/json"
	"fmt"
	"net/http"
	"os/exec"
	"strings"
	"time"

	"github.com/intellidream/daily/positron-daemon/internal/adapters"
	"github.com/intellidream/daily/positron-daemon/internal/protocol"
)

const DefaultBaseURL = "http://127.0.0.1:11434"

// Adapter implements adapters.ProviderAdapter against a local Ollama HTTP server.
type Adapter struct {
	BaseURL string
	Client  *http.Client
}

// NewAdapter constructs an Ollama provider adapter targeting baseURL (defaults to localhost).
func NewAdapter(baseURL string) *Adapter {
	u := strings.TrimRight(strings.TrimSpace(baseURL), "/")
	if u == "" {
		u = DefaultBaseURL
	}
	return &Adapter{
		BaseURL: u,
		Client:  &http.Client{},
	}
}

func (a *Adapter) ID() string   { return "ollama" }
func (a *Adapter) Name() string { return "Ollama (Local AI)" }

type tagsResponse struct {
	Models []tagModel `json:"models"`
}

type tagModel struct {
	Name         string   `json:"name"`
	Model        string   `json:"model"`
	Capabilities []string `json:"capabilities"`
	Details      struct {
		ParameterSize string `json:"parameter_size"`
		Family        string `json:"family"`
	} `json:"details"`
}

func isEmbeddingOnly(m tagModel) bool {
	lower := strings.ToLower(m.Name + " " + m.Model)
	hasEmbed := false
	hasGen := false
	for _, c := range m.Capabilities {
		lc := strings.ToLower(c)
		if lc == "embedding" {
			hasEmbed = true
		}
		if lc == "completion" || lc == "tools" || lc == "thinking" {
			hasGen = true
		}
	}
	if hasEmbed && !hasGen {
		return true
	}
	if !hasGen && strings.Contains(lower, "embed") {
		return true
	}
	return false
}

func (a *Adapter) fetchTags(ctx context.Context) ([]tagModel, error) {
	tCtx, cancel := context.WithTimeout(ctx, 2*time.Second)
	defer cancel()
	req, err := http.NewRequestWithContext(tCtx, http.MethodGet, a.BaseURL+"/api/tags", nil)
	if err != nil {
		return nil, err
	}
	resp, err := a.Client.Do(req)
	if err != nil {
		return nil, err
	}
	defer resp.Body.Close()
	if resp.StatusCode >= 300 {
		return nil, fmt.Errorf("ollama /api/tags HTTP %d", resp.StatusCode)
	}
	var out tagsResponse
	if err := json.NewDecoder(resp.Body).Decode(&out); err != nil {
		return nil, err
	}
	return out.Models, nil
}

func (a *Adapter) Detect(ctx context.Context) protocol.ProviderInfo {
	info := protocol.ProviderInfo{
		ID:            a.ID(),
		Name:          a.Name(),
		Available:     false,
		SupportsACP:   false,
		SupportsQuota: true,
		Notes:         "Local on-device inference ($0 cost, unlimited quota)",
	}
	if path, err := exec.LookPath("ollama"); err == nil {
		info.BinaryPath = path
		vCtx, cancel := context.WithTimeout(ctx, 2*time.Second)
		if out, vErr := exec.CommandContext(vCtx, path, "--version").Output(); vErr == nil {
			info.Version = strings.TrimSpace(strings.Split(string(out), "\n")[0])
		}
		cancel()
	}

	models, err := a.fetchTags(ctx)
	if err != nil {
		info.Notes = "Ollama server unreachable at " + a.BaseURL
		return info
	}
	for _, m := range models {
		if isEmbeddingOnly(m) {
			continue
		}
		id := m.Name
		if id == "" {
			id = m.Model
		}
		if id == "" {
			continue
		}
		label := id
		if m.Details.ParameterSize != "" {
			label = fmt.Sprintf("%s (%s)", id, m.Details.ParameterSize)
		}
		info.Models = append(info.Models, protocol.ModelInfo{
			ID:    id,
			Name:  label,
			Group: "Local",
		})
	}
	info.Available = len(info.Models) > 0
	if !info.Available {
		info.Notes = "Ollama running, but no chat/code models installed (embedding-only models skipped)"
	}
	return info
}

func (a *Adapter) FetchQuota(ctx context.Context) (*protocol.ProviderQuota, error) {
	info := a.Detect(ctx)
	if !info.Available {
		return nil, nil
	}
	return &protocol.ProviderQuota{
		Provider:    a.ID(),
		Source:      "local_unlimited",
		Description: "Local Ollama inference — unlimited quota, $0 cost.",
		Groups: []protocol.QuotaGroup{
			{
				Name: "Local Models",
				Buckets: []protocol.QuotaBucket{
					{
						ID:                "ollama-local",
						Name:              "Local Compute",
						Window:            "unlimited",
						RemainingFraction: 1.0,
					},
				},
			},
		},
	}, nil
}

func (a *Adapter) StartSession(ctx context.Context, cfg adapters.SessionConfig) (adapters.Session, error) {
	model := strings.TrimSpace(cfg.Model)
	if model == "" {
		models, err := a.fetchTags(ctx)
		if err != nil {
			return nil, fmt.Errorf("ollama unreachable: %w", err)
		}
		for _, m := range models {
			if !isEmbeddingOnly(m) && m.Name != "" {
				model = m.Name
				break
			}
		}
		if model == "" {
			return nil, fmt.Errorf("no usable Ollama chat/code models installed")
		}
	}
	cfg.Model = model
	return newSession(a.BaseURL, a.Client, cfg), nil
}
