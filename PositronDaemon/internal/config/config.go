package config

import (
	"crypto/rand"
	"encoding/hex"
	"errors"
	"fmt"
	"net"
	"os"
	"path/filepath"
	"runtime"
	"strconv"
	"strings"

	"gopkg.in/yaml.v3"
)

const (
	DefaultListenAddr      = "127.0.0.1:19850"
	DefaultQuotaTTLSeconds = 900
)

// ProjectConfig defines an explicitly allowlisted Git repository.
type ProjectConfig struct {
	Slug        string `yaml:"slug" json:"slug"`
	DisplayName string `yaml:"display_name" json:"display_name"`
	Path        string `yaml:"path" json:"path"`
}

// Config is the root YAML configuration for positron-daemon.
type Config struct {
	ListenAddr      string          `yaml:"listen_addr"`
	NodeKey         string          `yaml:"node_key"`
	DisplayName     string          `yaml:"display_name"`
	AuthToken       string          `yaml:"auth_token"`
	DataDir         string          `yaml:"data_dir"`
	QuotaTTLSeconds int             `yaml:"quota_ttl_seconds"`
	AgyBinary       string          `yaml:"agy_binary,omitempty"`
	Projects        []ProjectConfig `yaml:"projects"`
}

// DefaultConfigPath returns ~/.config/orbit-positron/config.yaml.
func DefaultConfigPath() (string, error) {
	home, err := os.UserHomeDir()
	if err != nil {
		return "", fmt.Errorf("resolve home directory: %w", err)
	}
	return filepath.Join(home, ".config", "orbit-positron", "config.yaml"), nil
}

// DefaultDataDir returns ~/.local/share/orbit-positron.
func DefaultDataDir() (string, error) {
	home, err := os.UserHomeDir()
	if err != nil {
		return "", fmt.Errorf("resolve home directory: %w", err)
	}
	return filepath.Join(home, ".local", "share", "orbit-positron"), nil
}

// GenerateAuthToken creates a cryptographically random 32-byte hex token.
func GenerateAuthToken() (string, error) {
	b := make([]byte, 32)
	if _, err := rand.Read(b); err != nil {
		return "", fmt.Errorf("generate auth token: %w", err)
	}
	return hex.EncodeToString(b), nil
}

// DefaultConfig builds a safe initial config with random auth token.
func DefaultConfig(projects []ProjectConfig) (*Config, error) {
	host, err := os.Hostname()
	if err != nil || strings.TrimSpace(host) == "" {
		host = "local"
	}
	shortHost := strings.Split(host, ".")[0]
	nodeKey := sanitizeSlug(runtime.GOOS + "-" + shortHost)
	dataDir, err := DefaultDataDir()
	if err != nil {
		return nil, err
	}
	token, err := GenerateAuthToken()
	if err != nil {
		return nil, err
	}
	return &Config{
		ListenAddr:      DefaultListenAddr,
		NodeKey:         nodeKey,
		DisplayName:     shortHost,
		AuthToken:       token,
		DataDir:         dataDir,
		QuotaTTLSeconds: DefaultQuotaTTLSeconds,
		Projects:        projects,
	}, nil
}

// InitDefault writes a default YAML config file with 0600 permissions.
// If the file already exists, it returns an error unless overwrite is true.
func InitDefault(path string, projects []ProjectConfig, overwrite bool) (*Config, error) {
	if !overwrite {
		if _, err := os.Stat(path); err == nil {
			return nil, fmt.Errorf("config already exists at %s", path)
		}
	}
	cfg, err := DefaultConfig(projects)
	if err != nil {
		return nil, err
	}
	if err := os.MkdirAll(filepath.Dir(path), 0o700); err != nil {
		return nil, fmt.Errorf("create config directory: %w", err)
	}
	raw, err := yaml.Marshal(cfg)
	if err != nil {
		return nil, fmt.Errorf("marshal config: %w", err)
	}
	if err := os.WriteFile(path, raw, 0o600); err != nil {
		return nil, fmt.Errorf("write config file: %w", err)
	}
	return cfg, nil
}

// Load reads and validates a YAML config file from path.
func Load(path string) (*Config, error) {
	raw, err := os.ReadFile(path)
	if err != nil {
		return nil, fmt.Errorf("read config %s: %w", path, err)
	}
	var cfg Config
	if err := yaml.Unmarshal(raw, &cfg); err != nil {
		return nil, fmt.Errorf("parse config %s: %w", path, err)
	}
	if err := cfg.ApplyDefaultsAndValidate(); err != nil {
		return nil, fmt.Errorf("invalid config %s: %w", path, err)
	}
	return &cfg, nil
}

// ApplyDefaultsAndValidate fills missing defaults and validates security invariants.
func (c *Config) ApplyDefaultsAndValidate() error {
	if strings.TrimSpace(c.ListenAddr) == "" {
		c.ListenAddr = DefaultListenAddr
	}
	if _, _, err := net.SplitHostPort(c.ListenAddr); err != nil {
		return fmt.Errorf("listen_addr must be host:port, got %q: %w", c.ListenAddr, err)
	}
	if strings.TrimSpace(c.NodeKey) == "" {
		host, _ := os.Hostname()
		c.NodeKey = sanitizeSlug(runtime.GOOS + "-" + strings.Split(host, ".")[0])
	}
	if strings.TrimSpace(c.DisplayName) == "" {
		host, _ := os.Hostname()
		c.DisplayName = strings.Split(host, ".")[0]
	}
	if len(strings.TrimSpace(c.AuthToken)) < 16 {
		return errors.New("auth_token must be at least 16 characters")
	}
	if strings.TrimSpace(c.DataDir) == "" {
		dd, err := DefaultDataDir()
		if err != nil {
			return err
		}
		c.DataDir = dd
	}
	if c.QuotaTTLSeconds <= 0 {
		c.QuotaTTLSeconds = DefaultQuotaTTLSeconds
	}
	seen := make(map[string]struct{}, len(c.Projects))
	for i := range c.Projects {
		p := &c.Projects[i]
		p.Slug = strings.TrimSpace(p.Slug)
		p.Path = strings.TrimSpace(p.Path)
		if p.Slug == "" || p.Path == "" {
			return fmt.Errorf("projects[%d] requires non-empty slug and path", i)
		}
		if strings.ContainsAny(p.Slug, "/\\..") {
			return fmt.Errorf("projects[%d] slug %q contains forbidden characters", i, p.Slug)
		}
		if _, dup := seen[p.Slug]; dup {
			return fmt.Errorf("duplicate project slug %q", p.Slug)
		}
		seen[p.Slug] = struct{}{}
		if p.DisplayName == "" {
			p.DisplayName = p.Slug
		}
		if !filepath.IsAbs(p.Path) {
			abs, err := filepath.Abs(p.Path)
			if err != nil {
				return fmt.Errorf("resolve project %q path: %w", p.Slug, err)
			}
			p.Path = abs
		}
	}
	return nil
}

// ListenPort returns the numeric port parsed from ListenAddr.
func (c *Config) ListenPort() int {
	_, portStr, err := net.SplitHostPort(c.ListenAddr)
	if err != nil {
		return 0
	}
	port, _ := strconv.Atoi(portStr)
	return port
}

// ResolveProject verifies that slug is explicitly allowlisted, resolves symlinks,
// ensures the directory exists, and guards against traversal/symlink escapes outside
// the configured project root.
func (c *Config) ResolveProject(slug string) (ProjectConfig, string, error) {
	if strings.TrimSpace(slug) == "" || strings.ContainsAny(slug, "/\\") || strings.Contains(slug, "..") {
		return ProjectConfig{}, "", fmt.Errorf("invalid project slug %q", slug)
	}
	for _, p := range c.Projects {
		if p.Slug != slug {
			continue
		}
		cleaned := filepath.Clean(p.Path)
		absRoot, err := filepath.Abs(cleaned)
		if err != nil {
			return ProjectConfig{}, "", fmt.Errorf("resolve project root: %w", err)
		}
		evalRoot, err := filepath.EvalSymlinks(absRoot)
		if err != nil {
			return ProjectConfig{}, "", fmt.Errorf("project %q path unavailable: %w", slug, err)
		}
		info, err := os.Stat(evalRoot)
		if err != nil {
			return ProjectConfig{}, "", fmt.Errorf("stat project %q: %w", slug, err)
		}
		if !info.IsDir() {
			return ProjectConfig{}, "", fmt.Errorf("project %q path is not a directory", slug)
		}
		return p, evalRoot, nil
	}
	return ProjectConfig{}, "", fmt.Errorf("project %q is not in allowlist", slug)
}

// ResolvePathInsideProject safely resolves relPath strictly inside an allowlisted project root.
func (c *Config) ResolvePathInsideProject(slug, relPath string) (string, error) {
	_, root, err := c.ResolveProject(slug)
	if err != nil {
		return "", err
	}
	if filepath.IsAbs(relPath) {
		return "", errors.New("absolute paths are not permitted")
	}
	candidate := filepath.Join(root, filepath.Clean(relPath))
	evalCand, err := filepath.EvalSymlinks(candidate)
	if err != nil {
		return "", fmt.Errorf("resolve target path: %w", err)
	}
	rel, err := filepath.Rel(root, evalCand)
	if err != nil || rel == ".." || strings.HasPrefix(rel, ".."+string(os.PathSeparator)) {
		return "", errors.New("path escapes allowlisted project root")
	}
	return evalCand, nil
}

func sanitizeSlug(s string) string {
	s = strings.ToLower(strings.TrimSpace(s))
	var b strings.Builder
	lastDash := false
	for _, r := range s {
		if (r >= 'a' && r <= 'z') || (r >= '0' && r <= '9') {
			b.WriteRune(r)
			lastDash = false
		} else if !lastDash && b.Len() > 0 {
			b.WriteByte('-')
			lastDash = true
		}
	}
	return strings.Trim(b.String(), "-")
}
