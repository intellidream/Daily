package worktree

import (
	"bytes"
	"context"
	"errors"
	"fmt"
	"os"
	"os/exec"
	"path/filepath"
	"strconv"
	"strings"

	"github.com/intellidream/daily/positron-daemon/internal/protocol"
)

const (
	// MaxDiffBytes caps the unified diff payload returned to UI clients.
	MaxDiffBytes = 512 * 1024
	// WorktreeContainerDir sits adjacent to repositories so the repo itself stays clean.
	WorktreeContainerDir = ".positron-worktrees"
)

// Info describes a newly created isolated git worktree.
type Info struct {
	Path       string
	Branch     string
	BaseCommit string
}

// RepoStatus summarizes the primary repository state without modifying it.
type RepoStatus struct {
	DefaultBranch   string
	CurrentBranch   string
	IsDirty         bool
	ActiveWorktrees int
}

// Manager performs safe Git worktree isolation, inspection, diffing, merge, and discard.
type Manager struct{}

// NewManager creates a new Git worktree manager.
func NewManager() *Manager {
	return &Manager{}
}

func runGit(ctx context.Context, dir string, args ...string) (string, string, error) {
	cmd := exec.CommandContext(ctx, "git", args...)
	cmd.Dir = dir
	cmd.Env = append(os.Environ(), "GIT_TERMINAL_PROMPT=0")
	var stdout, stderr bytes.Buffer
	cmd.Stdout = &stdout
	cmd.Stderr = &stderr
	err := cmd.Run()
	return stdout.String(), stderr.String(), err
}

// InspectRepo reads branch, dirty status, and active Positron worktree count.
func (m *Manager) InspectRepo(ctx context.Context, repoPath string) (RepoStatus, error) {
	var status RepoStatus
	if out, _, err := runGit(ctx, repoPath, "rev-parse", "--abbrev-ref", "HEAD"); err == nil {
		status.CurrentBranch = strings.TrimSpace(out)
	}
	// Detect default branch via origin/HEAD if available, else fallback to current/main/master.
	if out, _, err := runGit(ctx, repoPath, "symbolic-ref", "--short", "refs/remotes/origin/HEAD"); err == nil {
		status.DefaultBranch = strings.TrimPrefix(strings.TrimSpace(out), "origin/")
	} else if status.CurrentBranch != "" && status.CurrentBranch != "HEAD" {
		status.DefaultBranch = status.CurrentBranch
	} else {
		status.DefaultBranch = "main"
	}
	if out, _, err := runGit(ctx, repoPath, "status", "--porcelain"); err == nil {
		status.IsDirty = strings.TrimSpace(out) != ""
	}
	if out, _, err := runGit(ctx, repoPath, "worktree", "list", "--porcelain"); err == nil {
		for _, line := range strings.Split(out, "\n") {
			if strings.HasPrefix(line, "worktree ") && strings.Contains(line, WorktreeContainerDir) {
				status.ActiveWorktrees++
			}
		}
	}
	return status, nil
}

// CreateWorktree isolates a mission in its own branch and sibling worktree directory,
// never touching uncommitted edits inside repoPath.
func (m *Manager) CreateWorktree(ctx context.Context, repoPath, missionID, slug string) (Info, error) {
	if strings.TrimSpace(missionID) == "" {
		return Info{}, errors.New("missionID is required")
	}
	baseOut, errOut, err := runGit(ctx, repoPath, "rev-parse", "HEAD")
	if err != nil {
		return Info{}, fmt.Errorf("resolve HEAD in %s: %w (%s)", repoPath, err, strings.TrimSpace(errOut))
	}
	baseCommit := strings.TrimSpace(baseOut)

	safeSlug := sanitizeBranchSlug(slug)
	shortID := shortMissionID(missionID)
	branch := fmt.Sprintf("positron/%s-%s", safeSlug, shortID)

	parent := filepath.Dir(repoPath)
	container := filepath.Join(parent, WorktreeContainerDir)
	if err := os.MkdirAll(container, 0o755); err != nil {
		return Info{}, fmt.Errorf("create worktree container: %w", err)
	}
	wtDir := filepath.Join(container, sanitizeBranchSlug(missionID))

	if _, stderr, err := runGit(ctx, repoPath, "worktree", "add", "-b", branch, wtDir, baseCommit); err != nil {
		return Info{}, fmt.Errorf("git worktree add failed: %w (%s)", err, strings.TrimSpace(stderr))
	}
	return Info{
		Path:       wtDir,
		Branch:     branch,
		BaseCommit: baseCommit,
	}, nil
}

// Diff returns changed file metadata and unified diff relative to baseCommit,
// including untracked files created inside worktreePath.
func (m *Manager) Diff(ctx context.Context, worktreePath, baseCommit string) ([]protocol.FileChange, string, bool, error) {
	if strings.TrimSpace(baseCommit) == "" {
		baseCommit = "HEAD"
	}
	changesByPath := make(map[string]protocol.FileChange)
	var order []string
	upsert := func(fc protocol.FileChange) {
		if _, exists := changesByPath[fc.Path]; !exists {
			order = append(order, fc.Path)
		}
		changesByPath[fc.Path] = fc
	}

	// Tracked status letters relative to baseCommit
	if statusOut, _, err := runGit(ctx, worktreePath, "diff", "--name-status", baseCommit); err == nil {
		for _, line := range strings.Split(strings.TrimSpace(statusOut), "\n") {
			if line == "" {
				continue
			}
			parts := strings.Split(line, "\t")
			if len(parts) < 2 {
				continue
			}
			code := parts[0]
			path := parts[len(parts)-1]
			st := "modified"
			switch {
			case strings.HasPrefix(code, "A"):
				st = "added"
			case strings.HasPrefix(code, "D"):
				st = "deleted"
			case strings.HasPrefix(code, "R"):
				st = "renamed"
			}
			upsert(protocol.FileChange{Path: path, Status: st})
		}
	}

	// Line counts from numstat
	if numOut, _, err := runGit(ctx, worktreePath, "diff", "--numstat", baseCommit); err == nil {
		for _, line := range strings.Split(strings.TrimSpace(numOut), "\n") {
			if line == "" {
				continue
			}
			parts := strings.Split(line, "\t")
			if len(parts) < 3 {
				continue
			}
			adds, _ := strconv.Atoi(parts[0])
			dels, _ := strconv.Atoi(parts[1])
			path := parts[2]
			fc, ok := changesByPath[path]
			if !ok {
				fc = protocol.FileChange{Path: path, Status: "modified"}
			}
			fc.Additions = adds
			fc.Deletions = dels
			upsert(fc)
		}
	}

	// Unified diff for tracked changes
	diffOut, stderr, err := runGit(ctx, worktreePath, "diff", baseCommit)
	if err != nil {
		return nil, "", false, fmt.Errorf("git diff failed: %w (%s)", err, strings.TrimSpace(stderr))
	}

	var diffBuf strings.Builder
	diffBuf.WriteString(diffOut)

	// Untracked files
	if porcelain, _, err := runGit(ctx, worktreePath, "status", "--porcelain"); err == nil {
		for _, line := range strings.Split(porcelain, "\n") {
			if !strings.HasPrefix(line, "?? ") {
				continue
			}
			relPath := strings.TrimSpace(strings.TrimPrefix(line, "?? "))
			if relPath == "" {
				continue
			}
			fullPath := filepath.Join(worktreePath, relPath)
			adds := 0
			if raw, readErr := os.ReadFile(fullPath); readErr == nil {
				if len(raw) > 0 {
					adds = bytes.Count(raw, []byte("\n"))
					if !bytes.HasSuffix(raw, []byte("\n")) {
						adds++
					}
				}
				if diffBuf.Len() < MaxDiffBytes {
					diffBuf.WriteString(fmt.Sprintf("\ndiff --git a/%s b/%s\nnew file mode 100644\n--- /dev/null\n+++ b/%s\n", relPath, relPath, relPath))
					preview := string(raw)
					if len(preview) > 16*1024 {
						preview = preview[:16*1024] + "\n... [file preview truncated]"
					}
					for _, pl := range strings.Split(strings.TrimSuffix(preview, "\n"), "\n") {
						diffBuf.WriteString("+" + pl + "\n")
					}
				}
			}
			upsert(protocol.FileChange{
				Path:      relPath,
				Status:    "untracked",
				Additions: adds,
				Deletions: 0,
			})
		}
	}

	files := make([]protocol.FileChange, 0, len(order))
	for _, p := range order {
		files = append(files, changesByPath[p])
	}

	unified := diffBuf.String()
	truncated := false
	if len(unified) > MaxDiffBytes {
		unified = unified[:MaxDiffBytes] + "\n... [diff truncated]"
		truncated = true
	}
	return files, unified, truncated, nil
}

// Merge safely merges a mission worktree branch back into repoPath.
// Refuses to proceed if repoPath has uncommitted changes so local work is never clobbered.
func (m *Manager) Merge(ctx context.Context, repoPath, worktreePath, branch string) error {
	if strings.TrimSpace(branch) == "" {
		return errors.New("branch is required")
	}
	// Safety check: primary repo MUST be clean before merging.
	dirtyOut, _, err := runGit(ctx, repoPath, "status", "--porcelain")
	if err != nil {
		return fmt.Errorf("check primary repo status: %w", err)
	}
	if strings.TrimSpace(dirtyOut) != "" {
		return errors.New("primary repository has uncommitted changes; commit or stash before merging")
	}

	// Commit any pending edits inside the isolated worktree first.
	if worktreePath != "" {
		if _, statErr := os.Stat(worktreePath); statErr == nil {
			wtStatus, _, err := runGit(ctx, worktreePath, "status", "--porcelain")
			if err != nil {
				return fmt.Errorf("check worktree status: %w", err)
			}
			if strings.TrimSpace(wtStatus) != "" {
				if _, stderr, err := runGit(ctx, worktreePath, "add", "-A"); err != nil {
					return fmt.Errorf("stage worktree changes: %w (%s)", err, strings.TrimSpace(stderr))
				}
				msg := fmt.Sprintf("positron: changes from %s", branch)
				if _, stderr, err := runGit(ctx, worktreePath,
					"-c", "user.name=Orbit Positron",
					"-c", "user.email=positron@orbit.local",
					"commit", "-m", msg,
				); err != nil {
					return fmt.Errorf("commit worktree changes: %w (%s)", err, strings.TrimSpace(stderr))
				}
			}
		}
	}

	if _, stderr, err := runGit(ctx, repoPath, "merge", "--no-ff", branch, "-m", "Merge "+branch); err != nil {
		_, _, _ = runGit(ctx, repoPath, "merge", "--abort")
		return fmt.Errorf("merge conflict or failure (aborted cleanly): %w (%s)", err, strings.TrimSpace(stderr))
	}

	// Clean up worktree & branch after successful merge.
	if worktreePath != "" {
		_, _, _ = runGit(ctx, repoPath, "worktree", "remove", "--force", worktreePath)
	}
	_, _, _ = runGit(ctx, repoPath, "branch", "-d", branch)
	return nil
}

// Discard removes an isolated worktree and deletes its branch without touching repoPath.
func (m *Manager) Discard(ctx context.Context, repoPath, worktreePath, branch string) error {
	var errs []string
	if worktreePath != "" {
		if _, statErr := os.Stat(worktreePath); statErr == nil {
			if _, stderr, err := runGit(ctx, repoPath, "worktree", "remove", "--force", worktreePath); err != nil {
				errs = append(errs, fmt.Sprintf("worktree remove: %v (%s)", err, strings.TrimSpace(stderr)))
			}
		}
	}
	if branch != "" {
		if _, stderr, err := runGit(ctx, repoPath, "branch", "-D", branch); err != nil {
			// Ignore if branch was already deleted.
			if !strings.Contains(stderr, "not found") {
				errs = append(errs, fmt.Sprintf("branch delete: %v (%s)", err, strings.TrimSpace(stderr)))
			}
		}
	}
	if len(errs) > 0 {
		return errors.New(strings.Join(errs, "; "))
	}
	return nil
}

func sanitizeBranchSlug(s string) string {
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
		if b.Len() >= 24 {
			break
		}
	}
	out := strings.Trim(b.String(), "-")
	if out == "" {
		return "mission"
	}
	return out
}

func shortMissionID(id string) string {
	clean := sanitizeBranchSlug(id)
	if len(clean) > 8 {
		return clean[len(clean)-8:]
	}
	return clean
}
