package copilot

import (
	"context"
	"testing"

	"github.com/intellidream/daily/positron-daemon/internal/adapters"
	"github.com/intellidream/daily/positron-daemon/internal/protocol"
)

func TestDetectMissingBinaryGraceful(t *testing.T) {
	ad := NewAdapter("/nonexistent/copilot-binary")
	info := ad.Detect(context.Background())
	if info.Available {
		t.Fatalf("expected unavailable when binary missing")
	}
}

func TestBuildArgsAndParse(t *testing.T) {
	args := buildArgs(false, adapters.SessionConfig{Model: "gpt-5"}, "fix bug")
	if len(args) != 4 || args[0] != "-p" || args[2] != "--model" {
		t.Fatalf("unexpected standalone args: %v", args)
	}
	ghArgs := buildArgs(true, adapters.SessionConfig{Mode: protocol.ModePlan}, "explain git rebase")
	if ghArgs[0] != "copilot" || ghArgs[1] != "explain" {
		t.Fatalf("unexpected gh copilot args: %v", ghArgs)
	}
	ev := ParseOutputLine("m1", "Suggested command: git status")
	if ev == nil || ev.Type != protocol.EventTextDelta {
		t.Fatalf("unexpected parsed event: %+v", ev)
	}
}
