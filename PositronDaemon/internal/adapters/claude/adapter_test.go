package claude

import (
	"context"
	"testing"

	"github.com/intellidream/daily/positron-daemon/internal/protocol"
)

func TestDetectMissingBinaryGraceful(t *testing.T) {
	ad := NewAdapter("/nonexistent/claude-binary")
	info := ad.Detect(context.Background())
	if info.Available {
		t.Fatalf("expected unavailable when binary missing")
	}
}

func TestParseStreamLineFixtures(t *testing.T) {
	sid, evs := ParseStreamLine("m1", `{"type":"system","session_id":"sess-42"}`)
	if sid != "sess-42" || len(evs) != 0 {
		t.Fatalf("unexpected system parse: sid=%q evs=%d", sid, len(evs))
	}
	_, evs = ParseStreamLine("m1", `{"type":"assistant","message":{"content":[{"type":"thinking","thinking":"plan"},{"type":"text","text":"hi"},{"type":"tool_use","id":"t1","name":"Bash","input":{"cmd":"ls"}}]}}`)
	if len(evs) != 3 || evs[0].Type != protocol.EventThoughtDelta || evs[1].Type != protocol.EventTextDelta || evs[2].Type != protocol.EventToolStart {
		t.Fatalf("unexpected assistant events: %+v", evs)
	}
	_, evs = ParseStreamLine("m1", `{"type":"result","subtype":"success","total_cost_usd":0.02,"usage":{"input_tokens":100,"output_tokens":40}}`)
	if len(evs) != 2 || evs[0].Type != protocol.EventUsageUpdate || evs[1].Type != protocol.EventTurnComplete {
		t.Fatalf("unexpected result events: %+v", evs)
	}
}
