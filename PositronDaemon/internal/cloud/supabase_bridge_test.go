package cloud

import (
	"context"
	"encoding/json"
	"net/http"
	"net/http/httptest"
	"strings"
	"sync"
	"testing"
	"time"

	"github.com/intellidream/daily/positron-daemon/internal/adapters"
	"github.com/intellidream/daily/positron-daemon/internal/config"
	"github.com/intellidream/daily/positron-daemon/internal/mission"
	"github.com/intellidream/daily/positron-daemon/internal/protocol"
	"github.com/intellidream/daily/positron-daemon/internal/quota"
	"github.com/intellidream/daily/positron-daemon/internal/worktree"
)

type noopAdapter struct{}

func (noopAdapter) ID() string   { return "antigravity" }
func (noopAdapter) Name() string { return "Noop AGY" }
func (noopAdapter) Detect(_ context.Context) protocol.ProviderInfo {
	return protocol.ProviderInfo{ID: "antigravity", Name: "Noop AGY", Available: true}
}
func (noopAdapter) FetchQuota(_ context.Context) (*protocol.ProviderQuota, error) {
	return &protocol.ProviderQuota{
		Provider: "antigravity",
		Source:   "official_cli",
		Groups: []protocol.QuotaGroup{
			{Name: "Gemini Models", Buckets: []protocol.QuotaBucket{{ID: "gemini-5h", Name: "5h", Window: "5h", RemainingFraction: 0.85}}},
		},
	}, nil
}
func (noopAdapter) StartSession(_ context.Context, _ adapters.SessionConfig) (adapters.Session, error) {
	return nil, adapters.ErrNotImplementedYet
}

func TestBridgeUpsertNodeStripsHostPaths(t *testing.T) {
	var mu sync.Mutex
	var capturedBody map[string]any
	var capturedPath string

	ts := httptest.NewServer(http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		mu.Lock()
		defer mu.Unlock()
		capturedPath = r.URL.Path
		_ = json.NewDecoder(r.Body).Decode(&capturedBody)
		w.WriteHeader(http.StatusCreated)
	}))
	defer ts.Close()

	dir := t.TempDir()
	cfg := &config.Config{
		ListenAddr:      "127.0.0.1:19850",
		NodeKey:         "darwin-hawkeye",
		DisplayName:     "HAWKEYE",
		AuthToken:       strings.Repeat("x", 32),
		DataDir:         dir,
		QuotaTTLSeconds: 900,
		Projects:        []config.ProjectConfig{{Slug: "daily", DisplayName: "Daily", Path: "/secret/host/path/Daily"}},
	}
	adList := []adapters.ProviderAdapter{noopAdapter{}}
	wt := worktree.NewManager()
	ms, err := mission.NewManager(cfg, wt, adList)
	if err != nil {
		t.Fatal(err)
	}
	qa := quota.NewAggregator(adList, time.Minute)
	bridge := NewBridge(cfg, adList, qa, wt, ms)
	bridge.mu.Lock()
	bridge.creds = &SessionCredentials{
		SupabaseURL: ts.URL,
		AnonKey:     "anon-key",
		AccessToken: "jwt-token",
		UserID:      "00000000-0000-0000-0000-000000000001",
	}
	bridge.mu.Unlock()

	if err := bridge.UpsertNode(context.Background(), true); err != nil {
		t.Fatalf("UpsertNode failed: %v", err)
	}

	mu.Lock()
	defer mu.Unlock()
	if capturedPath != "/rest/v1/positron_nodes" {
		t.Fatalf("unexpected path: %q", capturedPath)
	}
	raw, _ := json.Marshal(capturedBody)
	if strings.Contains(string(raw), "/secret/host/path") {
		t.Fatalf("host path leaked into cloud payload: %s", string(raw))
	}
	if !strings.Contains(string(raw), "gemini-5h") {
		t.Fatalf("expected quota snapshot in node payload: %s", string(raw))
	}
}
