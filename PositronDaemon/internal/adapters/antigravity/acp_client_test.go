package antigravity

import (
	"context"
	"os"
	"path/filepath"
	"strings"
	"testing"
	"time"

	"github.com/intellidream/daily/positron-daemon/internal/adapters"
	"github.com/intellidream/daily/positron-daemon/internal/protocol"
)

func writeMockACPHelper(t *testing.T) string {
	t.Helper()
	script := `#!/usr/bin/env python3
import json, sys

def send(obj):
    sys.stdout.write(json.dumps(obj) + "\n")
    sys.stdout.flush()

for line in sys.stdin:
    line = line.strip()
    if not line:
        continue
    msg = json.loads(line)
    method = msg.get("method")
    rid = msg.get("id")
    if method == "initialize":
        send({"jsonrpc":"2.0","id":rid,"result":{"protocolVersion":1,"agentInfo":{"name":"MockACP","version":"0.1"}}})
    elif method == "session/new":
        send({"jsonrpc":"2.0","id":rid,"result":{"sessionId":"mock-sess-1"}})
    elif method in ("session/set_mode", "session/set_model"):
        send({"jsonrpc":"2.0","id":rid,"result":{}})
    elif method == "session/prompt":
        send({"jsonrpc":"2.0","method":"session/update","params":{"sessionId":"mock-sess-1","update":{"sessionUpdate":"agent_thought_chunk","content":{"type":"text","text":"thinking..."}}}})
        send({"jsonrpc":"2.0","method":"session/update","params":{"sessionId":"mock-sess-1","update":{"sessionUpdate":"tool_call","toolCallId":"t1","title":"Run command","kind":"execute","rawInput":{"cmd":"echo hi"}}}})
        send({"jsonrpc":"2.0","id":99,"method":"session/request_permission","params":{"sessionId":"mock-sess-1","toolCall":{"title":"Run echo","kind":"execute","rawInput":{"cmd":"echo hi"}},"options":[{"optionId":"allow_once","name":"Allow once","kind":"allow_once"},{"optionId":"deny","name":"Deny","kind":"reject_once"}]}})
        perm_resp = json.loads(sys.stdin.readline())
        outcome = perm_resp["result"]["outcome"]["outcome"]
        selected = perm_resp["result"]["outcome"].get("optionId", "")
        send({"jsonrpc":"2.0","method":"session/update","params":{"sessionId":"mock-sess-1","update":{"sessionUpdate":"tool_call_update","toolCallId":"t1","status":"completed","rawOutput":{"stdout":"hi"}}}})
        send({"jsonrpc":"2.0","method":"session/update","params":{"sessionId":"mock-sess-1","update":{"sessionUpdate":"agent_message_chunk","content":{"type":"text","text":f"PONG:{outcome}:{selected}"}}}})
        send({"jsonrpc":"2.0","method":"session/update","params":{"sessionId":"mock-sess-1","update":{"sessionUpdate":"usage_update","used":120,"size":1000,"_meta":{"antigravity":{"turnUsage":{"inputTokens":100,"outputTokens":20,"thoughtTokens":5,"totalTokens":120}}}}}})
        send({"jsonrpc":"2.0","id":rid,"result":{"stopReason":"end_turn","usage":{"inputTokens":100,"outputTokens":20,"thoughtTokens":5,"totalTokens":120}}})
`
	p := filepath.Join(t.TempDir(), "mock_acp.py")
	if err := os.WriteFile(p, []byte(script), 0o755); err != nil {
		t.Fatal(err)
	}
	return p
}

func TestACPSessionStreamingAndPermissionRoundTrip(t *testing.T) {
	helper := writeMockACPHelper(t)
	ctx, cancel := context.WithTimeout(context.Background(), 10*time.Second)
	defer cancel()

	sess, err := StartACPSession(ctx, "python3", []string{helper}, adapters.SessionConfig{
		MissionID: "m-test-1",
		WorkDir:   t.TempDir(),
		Model:     "gemini-4-hydrogen-low",
		Mode:      protocol.ModeSafeWorktree,
	})
	if err != nil {
		t.Fatalf("StartACPSession failed: %v", err)
	}
	defer sess.Close()

	if sess.SessionID() != "mock-sess-1" {
		t.Fatalf("expected mock-sess-1, got %q", sess.SessionID())
	}

	errCh := make(chan error, 1)
	go func() {
		errCh <- sess.Prompt(ctx, "hello")
	}()

	var sawThought, sawToolStart, sawToolEnd, sawPerm, sawUsage, sawComplete bool
	var textBuf strings.Builder

	for !sawComplete {
		select {
		case ev := <-sess.Events():
			switch ev.Type {
			case protocol.EventThoughtDelta:
				sawThought = true
			case protocol.EventToolStart:
				sawToolStart = true
			case protocol.EventToolEnd:
				sawToolEnd = true
			case protocol.EventPermissionReq:
				sawPerm = true
				req := ev.Data.(protocol.PendingApproval)
				if err := sess.Approve(req.RequestID, "allow_once"); err != nil {
					t.Fatalf("Approve failed: %v", err)
				}
			case protocol.EventTextDelta:
				if m, ok := ev.Data.(map[string]any); ok {
					if txt, ok := m["text"].(string); ok {
						textBuf.WriteString(txt)
					}
				}
			case protocol.EventUsageUpdate:
				sawUsage = true
			case protocol.EventTurnComplete:
				sawComplete = true
			}
		case <-ctx.Done():
			t.Fatal("timed out waiting for ACP turn_complete")
		}
	}

	if err := <-errCh; err != nil {
		t.Fatalf("Prompt returned error: %v", err)
	}
	if !sawThought || !sawToolStart || !sawToolEnd || !sawPerm || !sawUsage {
		t.Fatalf("missing expected events: thought=%v toolStart=%v toolEnd=%v perm=%v usage=%v",
			sawThought, sawToolStart, sawToolEnd, sawPerm, sawUsage)
	}
	if textBuf.String() != "PONG:selected:allow_once" {
		t.Fatalf("unexpected response text: %q", textBuf.String())
	}
}
