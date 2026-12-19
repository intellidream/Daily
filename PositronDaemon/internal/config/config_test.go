package config

import (
	"os"
	"path/filepath"
	"strings"
	"testing"
)

func TestInitAndLoadConfig(t *testing.T) {
	dir := t.TempDir()
	cfgPath := filepath.Join(dir, "config.yaml")
	repoDir := filepath.Join(dir, "my-repo")
	if err := os.MkdirAll(repoDir, 0o755); err != nil {
		t.Fatal(err)
	}

	written, err := InitDefault(cfgPath, []ProjectConfig{{Slug: "my-repo", DisplayName: "My Repo", Path: repoDir}}, false)
	if err != nil {
		t.Fatalf("InitDefault failed: %v", err)
	}
	if len(written.AuthToken) != 64 {
		t.Fatalf("expected 64-char hex auth token, got %d", len(written.AuthToken))
	}
	info, err := os.Stat(cfgPath)
	if err != nil {
		t.Fatal(err)
	}
	if perm := info.Mode().Perm(); perm != 0o600 {
		t.Fatalf("expected 0600 perms, got %o", perm)
	}

	loaded, err := Load(cfgPath)
	if err != nil {
		t.Fatalf("Load failed: %v", err)
	}
	if loaded.ListenAddr != DefaultListenAddr || loaded.ListenPort() != 19850 {
		t.Fatalf("unexpected listen addr: %q (%d)", loaded.ListenAddr, loaded.ListenPort())
	}
	p, resolved, err := loaded.ResolveProject("my-repo")
	if err != nil {
		t.Fatalf("ResolveProject failed: %v", err)
	}
	if p.DisplayName != "My Repo" || resolved == "" {
		t.Fatalf("unexpected project resolution: %+v %q", p, resolved)
	}
}

func TestResolveProjectRejectsDisallowedAndTraversal(t *testing.T) {
	dir := t.TempDir()
	repoDir := filepath.Join(dir, "allowed")
	outsideDir := filepath.Join(dir, "outside")
	if err := os.MkdirAll(repoDir, 0o755); err != nil {
		t.Fatal(err)
	}
	if err := os.MkdirAll(outsideDir, 0o755); err != nil {
		t.Fatal(err)
	}
	secretFile := filepath.Join(outsideDir, "secret.txt")
	if err := os.WriteFile(secretFile, []byte("nope"), 0o600); err != nil {
		t.Fatal(err)
	}
	escapeLink := filepath.Join(repoDir, "escape")
	if err := os.Symlink(secretFile, escapeLink); err != nil {
		t.Fatal(err)
	}

	cfg := &Config{
		ListenAddr: DefaultListenAddr,
		AuthToken:  strings.Repeat("a", 32),
		Projects:   []ProjectConfig{{Slug: "allowed", Path: repoDir}},
	}
	if err := cfg.ApplyDefaultsAndValidate(); err != nil {
		t.Fatal(err)
	}

	if _, _, err := cfg.ResolveProject("unknown"); err == nil {
		t.Fatal("expected unknown project to be rejected")
	}
	if _, _, err := cfg.ResolveProject("../outside"); err == nil {
		t.Fatal("expected traversal slug to be rejected")
	}
	if _, err := cfg.ResolvePathInsideProject("allowed", "../outside/secret.txt"); err == nil {
		t.Fatal("expected relative traversal to be rejected")
	}
	if _, err := cfg.ResolvePathInsideProject("allowed", "escape"); err == nil {
		t.Fatal("expected symlink escape to be rejected")
	}
}
