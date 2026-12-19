package codex

import (
	"context"
	"testing"

	"github.com/intellidream/daily/positron-daemon/internal/protocol"
)

func TestDetectMissingBinaryGraceful(t *testing.T) {
	ad := NewAdapter("/nonexistent/codex-binary")
	info := ad.Detect(context.Background())
	if info.Available {
		t.Fatalf("expected unavailable when binary missing")
	}
}

func TestParseStreamLineFixtures(t *testing.T) {
	tid, _ := ParseStreamLine("m1", `{"type":"thread.started","thread_id":"th-99"}`)
	if tid != "th-99" {
		t.Fatalf("expected th-99, got %q", tid)
	}
	_, evs := ParseStreamLine("m1", `{"type":"item.completed","item":{"id":"i1","type":"agent_message","text":"All green!"}}`)
	if len(evs) != 1 || evs[0].Type != protocol.EventTextDelta {
		t.Fatalf("unexpected message event: %+v", evs)
	}
	_, evs = ParseStreamLine("m1", `{"type":"turn.completed","usage":{"input_tokens":50,"output_tokens":20}}`)
	if len(evs) != 2 || evs[0].Type != protocol.EventUsageUpdate || evs[1].Type != protocol.EventTurnComplete {
		t.Fatalf("unexpected turn.completed events: %+v", evs)
	}
}
