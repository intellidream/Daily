package antigravity

import (
	"bytes"
	"context"
	"encoding/json"
	"fmt"
	"os"
	"os/exec"
	"path/filepath"
	"regexp"
	"strings"
	"time"

	"github.com/intellidream/daily/positron-daemon/internal/protocol"
)

var reANSI = regexp.MustCompile(`\x1b\[[0-9;]*[a-zA-Z]`)

// ResolveBinary locates the agy CLI binary using explicit override, standard user path, then PATH.
func ResolveBinary(override string) (string, error) {
	if strings.TrimSpace(override) != "" {
		if _, err := os.Stat(override); err == nil {
			return override, nil
		}
		return "", fmt.Errorf("configured agy_binary not found: %s", override)
	}
	if home, err := os.UserHomeDir(); err == nil {
		candidates := []string{
			filepath.Join(home, ".gemini", "bin", "agy"),
			filepath.Join(home, ".local", "bin", "agy"),
			"/opt/homebrew/bin/agy",
			"/usr/local/bin/agy",
		}
		for _, c := range candidates {
			if info, err := os.Stat(c); err == nil && !info.IsDir() {
				return c, nil
			}
		}
	}
	if p, err := exec.LookPath("agy"); err == nil {
		return p, nil
	}
	return "", fmt.Errorf("agy CLI binary not found")
}

// agyUsageEnvelope mirrors the verified `agy usage --json` schema (v1.6.0).
type agyUsageEnvelope struct {
	Status  string `json:"status"`
	Command struct {
		Name string `json:"name"`
		Data struct {
			Description string `json:"description"`
			Groups      []struct {
				Name        string `json:"name"`
				Description string `json:"description"`
				Buckets     []struct {
					ID                string  `json:"id"`
					Name              string  `json:"name"`
					Description       string  `json:"description"`
					Window            string  `json:"window"`
					RemainingFraction float64 `json:"remaining_fraction"`
					ResetTime         string  `json:"reset_time"`
				} `json:"buckets"`
			} `json:"groups"`
		} `json:"data"`
	} `json:"command"`
}

// ParseUsageJSON parses the exact JSON output of `agy usage --json`.
func ParseUsageJSON(raw []byte) (*protocol.ProviderQuota, error) {
	trimmed := bytes.TrimSpace(raw)
	if len(trimmed) == 0 {
		return nil, fmt.Errorf("empty agy usage output")
	}
	var env agyUsageEnvelope
	if err := json.Unmarshal(trimmed, &env); err != nil {
		return nil, fmt.Errorf("decode agy usage json: %w", err)
	}
	if env.Status != "" && !strings.EqualFold(env.Status, "SUCCESS") {
		return nil, fmt.Errorf("agy usage returned status %q", env.Status)
	}
	pq := &protocol.ProviderQuota{
		Provider:    "antigravity",
		Source:      "official_cli",
		Description: env.Command.Data.Description,
		Groups:      make([]protocol.QuotaGroup, 0, len(env.Command.Data.Groups)),
	}
	for _, g := range env.Command.Data.Groups {
		qg := protocol.QuotaGroup{
			Name:        g.Name,
			Description: g.Description,
			Buckets:     make([]protocol.QuotaBucket, 0, len(g.Buckets)),
		}
		for _, b := range g.Buckets {
			qg.Buckets = append(qg.Buckets, protocol.QuotaBucket{
				ID:                b.ID,
				Name:              b.Name,
				Description:       b.Description,
				Window:            b.Window,
				RemainingFraction: b.RemainingFraction,
				ResetTime:         b.ResetTime,
			})
		}
		pq.Groups = append(pq.Groups, qg)
	}
	return pq, nil
}

// FetchQuota executes `<binary> usage --json` with a 20s timeout.
func FetchQuota(ctx context.Context, binary string) (*protocol.ProviderQuota, error) {
	qCtx, cancel := context.WithTimeout(ctx, 20*time.Second)
	defer cancel()
	cmd := exec.CommandContext(qCtx, binary, "usage", "--json")
	var stdout, stderr bytes.Buffer
	cmd.Stdout = &stdout
	cmd.Stderr = &stderr
	if err := cmd.Run(); err != nil {
		return nil, fmt.Errorf("agy usage --json failed: %w (%s)", err, strings.TrimSpace(stderr.String()))
	}
	return ParseUsageJSON(stdout.Bytes())
}

// ParseModelsOutput strips ANSI/carriage-return spinner sequences and extracts `<id> <display name>`.
func ParseModelsOutput(raw string) []protocol.ModelInfo {
	cleaned := reANSI.ReplaceAllString(raw, "")
	var models []protocol.ModelInfo
	seen := make(map[string]struct{})
	for _, line := range strings.Split(cleaned, "\n") {
		// Keep only the final frame after any spinner carriage returns.
		if idx := strings.LastIndex(line, "\r"); idx >= 0 {
			line = line[idx+1:]
		}
		line = strings.TrimSpace(line)
		if line == "" || strings.HasPrefix(line, "Fetching") {
			continue
		}
		// Expected format: "<model-id>   <Human Name>"
		fields := strings.Fields(line)
		if len(fields) < 2 {
			continue
		}
		id := fields[0]
		if !strings.Contains(id, "-") {
			continue
		}
		if _, dup := seen[id]; dup {
			continue
		}
		seen[id] = struct{}{}
		name := strings.TrimSpace(strings.TrimPrefix(line, id))
		group := "Gemini"
		if strings.HasPrefix(id, "claude-") {
			group = "Claude"
		} else if strings.HasPrefix(id, "gpt-") {
			group = "GPT"
		}
		models = append(models, protocol.ModelInfo{
			ID:    id,
			Name:  name,
			Group: group,
		})
	}
	return models
}

// FetchModels runs `<binary> models` with a 20s timeout.
func FetchModels(ctx context.Context, binary string) ([]protocol.ModelInfo, error) {
	mCtx, cancel := context.WithTimeout(ctx, 20*time.Second)
	defer cancel()
	cmd := exec.CommandContext(mCtx, binary, "models")
	var stdout bytes.Buffer
	cmd.Stdout = &stdout
	if err := cmd.Run(); err != nil {
		return nil, fmt.Errorf("agy models failed: %w", err)
	}
	return ParseModelsOutput(stdout.String()), nil
}
