package ollama

import (
	"context"
	"encoding/json"
	"net/http"
	"net/http/httptest"
	"strings"
	"testing"
	"time"

	"github.com/intellidream/daily/positron-daemon/internal/adapters"
	"github.com/intellidream/daily/positron-daemon/internal/protocol"
)

func TestDetectFiltersEmbeddingModels(t *testing.T) {
	srv := httptest.NewServer(http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		if r.URL.Path != "/api/tags" {
			http.NotFound(w, r)
			return
		}
		_ = json.NewEncoder(w).Encode(map[string]any{
			"models": []map[string]any{
				{
					"name":         "nomic-embed-text:latest",
					"model":        "nomic-embed-text:latest",
					"capabilities": []string{"embedding"},
				},
				{
					"name":         "gemma4:31b",
					"model":        "gemma4:31b",
					"capabilities": []string{"completion", "tools"},
					"details":      map[string]any{"parameter_size": "31.3B"},
				},
			},
		})
	}))
	defer srv.Close()

	ad := NewAdapter(srv.URL)
	info := ad.Detect(context.Background())
	if !info.Available {
		t.Fatalf("expected ollama available=true")
	}
	if len(info.Models) != 1 || info.Models[0].ID != "gemma4:31b" {
		t.Fatalf("expected only gemma4:31b, got %+v", info.Models)
	}
	q, err := ad.FetchQuota(context.Background())
	if err != nil || q == nil || q.Source != "local_unlimited" {
		t.Fatalf("expected local_unlimited quota, got %+v err=%v", q, err)
	}
}

func TestSessionStreamsNDJSON(t *testing.T) {
	srv := httptest.NewServer(http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		if r.URL.Path != "/api/chat" {
			http.NotFound(w, r)
			return
		}
		w.Header().Set("Content-Type", "application/x-ndjson")
		lines := []string{
			`{"message":{"role":"assistant","thinking":"checking"},"done":false}`,
			`{"message":{"role":"assistant","content":"Hello "},"done":false}`,
			`{"message":{"role":"assistant","content":"world!"},"done":true,"done_reason":"stop","prompt_eval_count":12,"eval_count":4}`,
		}
		for _, l := range lines {
			_, _ = w.Write([]byte(l + "\n"))
		}
	}))
	defer srv.Close()

	ad := NewAdapter(srv.URL)
	sess, err := ad.StartSession(context.Background(), adapters.SessionConfig{
		MissionID: "m-test",
		WorkDir:   t.TempDir(),
		Model:     "gemma4:31b",
		Mode:      protocol.ModePlan,
	})
	if err != nil {
		t.Fatal(err)
	}
	defer sess.Close()

	if err := sess.Prompt(context.Background(), "Say hi"); err != nil {
		t.Fatal(err)
	}

	var gotText strings.Builder
	gotThought := false
	gotUsage := false
	gotDone := false
	timeout := time.After(3 * time.Second)
	for !gotDone {
		select {
		case ev := <-sess.Events():
			switch ev.Type {
			case protocol.EventThoughtDelta:
				gotThought = true
			case protocol.EventTextDelta:
				if m, ok := ev.Data.(map[string]any); ok {
					if s, ok := m["text"].(string); ok {
						gotText.WriteString(s)
					}
				}
			case protocol.EventUsageUpdate:
				gotUsage = true
			case protocol.EventTurnComplete:
				gotDone = true
			case protocol.EventError:
				t.Fatalf("unexpected error event: %+v", ev.Data)
			}
		case <-timeout:
			t.Fatal("timed out waiting for stream completion")
		}
	}
	if !gotThought || !gotUsage || gotText.String() != "Hello world!" {
		t.Fatalf("unexpected stream results: thought=%v usage=%v text=%q", gotThought, gotUsage, gotText.String())
	}
}
