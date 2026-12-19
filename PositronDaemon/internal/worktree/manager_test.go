package worktree

import (
	"context"
	"os"
	"os/exec"
	"path/filepath"
	"strings"
	"testing"
)

func initTestRepo(t *testing.T) string {
	t.Helper()
	dir := filepath.Join(t.TempDir(), "repo")
	if err := os.MkdirAll(dir, 0o755); err != nil {
		t.Fatal(err)
	}
	run := func(args ...string) {
		cmd := exec.Command("git", args...)
		cmd.Dir = dir
		cmd.Env = append(os.Environ(), "GIT_TERMINAL_PROMPT=0")
		if out, err := cmd.CombinedOutput(); err != nil {
			t.Fatalf("git %v failed: %v\n%s", args, err, string(out))
		}
	}
	run("init", "-b", "main")
	run("config", "user.name", "Test User")
	run("config", "user.email", "test@orbit.local")
	if err := os.WriteFile(filepath.Join(dir, "README.md"), []byte("hello\n"), 0o644); err != nil {
		t.Fatal(err)
	}
	run("add", "README.md")
	run("commit", "-m", "initial")
	return dir
}

func TestWorktreeIsolationDiffAndDiscard(t *testing.T) {
	ctx := context.Background()
	repo := initTestRepo(t)
	mgr := NewManager()

	// Dirty primary repo — worktree isolation MUST leave this untouched.
	if err := os.WriteFile(filepath.Join(repo, "README.md"), []byte("dirty local edit\n"), 0o644); err != nil {
		t.Fatal(err)
	}

	wt, err := mgr.CreateWorktree(ctx, repo, "m-12345678", "Fix Badge Padding")
	if err != nil {
		t.Fatalf("CreateWorktree failed: %v", err)
	}
	if !strings.HasPrefix(wt.Branch, "positron/") {
		t.Fatalf("expected branch prefix positron/, got %q", wt.Branch)
	}

	// Verify primary dirty edit did not leak into worktree.
	wtReadme, err := os.ReadFile(filepath.Join(wt.Path, "README.md"))
	if err != nil {
		t.Fatal(err)
	}
	if string(wtReadme) != "hello\n" {
		t.Fatalf("expected clean base in worktree, got %q", string(wtReadme))
	}

	// Modify tracked file and add untracked file inside worktree.
	if err := os.WriteFile(filepath.Join(wt.Path, "README.md"), []byte("hello\npositron\n"), 0o644); err != nil {
		t.Fatal(err)
	}
	if err := os.WriteFile(filepath.Join(wt.Path, "newfile.txt"), []byte("line1\nline2\n"), 0o644); err != nil {
		t.Fatal(err)
	}

	files, diff, truncated, err := mgr.Diff(ctx, wt.Path, wt.BaseCommit)
	if err != nil {
		t.Fatalf("Diff failed: %v", err)
	}
	if truncated {
		t.Fatalf("did not expect truncated diff")
	}
	if len(files) != 2 {
		t.Fatalf("expected 2 changed files, got %d (%+v)", len(files), files)
	}
	if !strings.Contains(diff, "+positron") || !strings.Contains(diff, "+line1") {
		t.Fatalf("diff missing expected additions:\n%s", diff)
	}

	// Merge must refuse while primary repo is dirty.
	if err := mgr.Merge(ctx, repo, wt.Path, wt.Branch); err == nil {
		t.Fatalf("expected Merge to refuse dirty primary repo")
	}

	// Discard must clean worktree and branch while leaving primary dirty edit intact.
	if err := mgr.Discard(ctx, repo, wt.Path, wt.Branch); err != nil {
		t.Fatalf("Discard failed: %v", err)
	}
	if _, err := os.Stat(wt.Path); !os.IsNotExist(err) {
		t.Fatalf("expected worktree dir removed, got err=%v", err)
	}
	primaryAfter, _ := os.ReadFile(filepath.Join(repo, "README.md"))
	if string(primaryAfter) != "dirty local edit\n" {
		t.Fatalf("primary dirty edit was modified: %q", string(primaryAfter))
	}
}

func TestWorktreeMergeClean(t *testing.T) {
	ctx := context.Background()
	repo := initTestRepo(t)
	mgr := NewManager()

	wt, err := mgr.CreateWorktree(ctx, repo, "m-abcdef12", "Add Feature")
	if err != nil {
		t.Fatal(err)
	}
	if err := os.WriteFile(filepath.Join(wt.Path, "feature.txt"), []byte("done\n"), 0o644); err != nil {
		t.Fatal(err)
	}
	if err := mgr.Merge(ctx, repo, wt.Path, wt.Branch); err != nil {
		t.Fatalf("Merge failed: %v", err)
	}
	content, err := os.ReadFile(filepath.Join(repo, "feature.txt"))
	if err != nil {
		t.Fatalf("merged file missing: %v", err)
	}
	if string(content) != "done\n" {
		t.Fatalf("unexpected merged file content: %q", string(content))
	}
}
