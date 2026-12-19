package api

import (
	"context"
	"encoding/json"
	"net/http"
	"net/http/httptest"
	"strings"
	"testing"
	"time"

	"github.com/intellidream/daily/positron-daemon/internal/adapters"
	"github.com/intellidream/daily/positron-daemon/internal/config"
	"github.com/intellidream/daily/positron-daemon/internal/mission"
	"github.com/intellidream/daily/positron-daemon/internal/protocol"
	"github.com/intellidream/daily/positron-daemon/internal/quota"
	"github.com/intellidream/daily/positron-daemon/internal/worktree"
)

type stubAdapter struct{}

func (stubAdapter) ID() string   { return "antigravity" }
func (stubAdapter) Name() string { return "Stub AGY" }
func (stubAdapter) Detect(_ context.Context) protocol.ProviderInfo {
	return protocol.ProviderInfo{ID: "antigravity", Name: "Stub AGY", Available: true, SupportsACP: true, SupportsQuota: true}
}
func (stubAdapter) FetchQuota(_ context.Context) (*protocol.ProviderQuota, error) {
	return &protocol.ProviderQuota{
		Provider: "antigravity",
		Source:   "official_cli",
		Groups: []protocol.QuotaGroup{
			{
				Name:    "Gemini Models",
				Buckets: []protocol.QuotaBucket{{ID: "gemini-5h", Name: "5h", Window: "5h", RemainingFraction: 0.9}},
			},
		},
	}, nil
}
func (stubAdapter) StartSession(_ context.Context, _ adapters.SessionConfig) (adapters.Session, error) {
	return nil, adapters.ErrNotImplementedYet
}

func TestServerAuthAndEndpoints(t *testing.T) {
	dir := t.TempDir()
	cfg := &config.Config{
		ListenAddr:      "127.0.0.1:0",
		NodeKey:         "darwin-test",
		DisplayName:     "TestMac",
		AuthToken:       strings.Repeat("k", 32),
		DataDir:         dir,
		QuotaTTLSeconds: 60,
		Projects:        []config.ProjectConfig{{Slug: "demo", DisplayName: "Demo", Path: dir}},
	}
	adList := []adapters.ProviderAdapter{stubAdapter{}}
	wt := worktree.NewManager()
	ms, err := mission.NewManager(cfg, wt, adList)
	if err != nil {
		t.Fatal(err)
	}
	qa := quota.NewAggregator(adList, time.Minute)
	srv := NewServer(cfg, adList, qa, wt, ms, nil)
	ts := httptest.NewServer(srv.Handler())
	defer ts.Close()

	// 1. /v1/health is public with minimal response.
	res, err := http.Get(ts.URL + "/v1/health")
	if err != nil {
		t.Fatal(err)
	}
	res.Body.Close()
	if res.StatusCode != http.StatusOK {
		t.Fatalf("expected 200 on /v1/health, got %d", res.StatusCode)
	}

	// 2. /v1/quotas without token must return 401.
	res, err = http.Get(ts.URL + "/v1/quotas")
	if err != nil {
		t.Fatal(err)
	}
	res.Body.Close()
	if res.StatusCode != http.StatusUnauthorized {
		t.Fatalf("expected 401 on unauthenticated /v1/quotas, got %d", res.StatusCode)
	}

	// 3. Authenticated /v1/quotas returns normalized snapshot.
	req, _ := http.NewRequest(http.MethodGet, ts.URL+"/v1/quotas", nil)
	req.Header.Set("Authorization", "Bearer "+cfg.AuthToken)
	res, err = http.DefaultClient.Do(req)
	if err != nil {
		t.Fatal(err)
	}
	defer res.Body.Close()
	if res.StatusCode != http.StatusOK {
		t.Fatalf("expected 200 on auth /v1/quotas, got %d", res.StatusCode)
	}
	var snap protocol.QuotaSnapshot
	if err := json.NewDecoder(res.Body).Decode(&snap); err != nil {
		t.Fatal(err)
	}
	if len(snap.Providers) != 1 || snap.Providers[0].Groups[0].Buckets[0].RemainingFraction != 0.9 {
		t.Fatalf("unexpected quota snapshot: %+v", snap)
	}

	// 4. Authenticated /v1/providers works.
	req2, _ := http.NewRequest(http.MethodGet, ts.URL+"/v1/providers", nil)
	req2.Header.Set("Authorization", "Bearer "+cfg.AuthToken)
	res2, err := http.DefaultClient.Do(req2)
	if err != nil {
		t.Fatal(err)
	}
	res2.Body.Close()
	if res2.StatusCode != http.StatusOK {
		t.Fatalf("expected 200 on /v1/providers, got %d", res2.StatusCode)
	}

	// 5. Create new project inside temp ProjectsRoot, reject traversal, then remove from allowlist.
	cfg.ProjectsRoot = t.TempDir()
	req3, _ := http.NewRequest(http.MethodPost, ts.URL+"/v1/projects/create", strings.NewReader(`{"name":"Orbit Lab"}`))
	req3.Header.Set("Authorization", "Bearer "+cfg.AuthToken)
	req3.Header.Set("Content-Type", "application/json")
	res3, err := http.DefaultClient.Do(req3)
	if err != nil {
		t.Fatal(err)
	}
	defer res3.Body.Close()
	if res3.StatusCode != http.StatusCreated {
		t.Fatalf("expected 201 on /v1/projects/create, got %d", res3.StatusCode)
	}
	var created protocol.ProjectInfo
	if err := json.NewDecoder(res3.Body).Decode(&created); err != nil {
		t.Fatal(err)
	}
	if created.Slug != "orbit-lab" || created.CurrentBranch != "main" {
		t.Fatalf("unexpected created project: %+v", created)
	}

	// Reject traversal slug
	reqBad, _ := http.NewRequest(http.MethodPost, ts.URL+"/v1/projects/create", strings.NewReader(`{"name":"Bad","slug":"../escape"}`))
	reqBad.Header.Set("Authorization", "Bearer "+cfg.AuthToken)
	reqBad.Header.Set("Content-Type", "application/json")
	resBad, err := http.DefaultClient.Do(reqBad)
	if err != nil {
		t.Fatal(err)
	}
	resBad.Body.Close()
	if resBad.StatusCode != http.StatusBadRequest {
		t.Fatalf("expected 400 for traversal slug, got %d", resBad.StatusCode)
	}

	// Delete removes from allowlist only
	reqDel, _ := http.NewRequest(http.MethodDelete, ts.URL+"/v1/projects/orbit-lab", nil)
	reqDel.Header.Set("Authorization", "Bearer "+cfg.AuthToken)
	resDel, err := http.DefaultClient.Do(reqDel)
	if err != nil {
		t.Fatal(err)
	}
	resDel.Body.Close()
	if resDel.StatusCode != http.StatusOK {
		t.Fatalf("expected 200 on DELETE /v1/projects/orbit-lab, got %d", resDel.StatusCode)
	}
}

func TestRouterRecommendEndpoint(t *testing.T) {
	dir := t.TempDir()
	cfg := &config.Config{
		ListenAddr:      "127.0.0.1:0",
		NodeKey:         "darwin-test",
		DisplayName:     "TestMac",
		AuthToken:       strings.Repeat("k", 32),
		DataDir:         dir,
		QuotaTTLSeconds: 60,
		Projects:        []config.ProjectConfig{{Slug: "demo", DisplayName: "Demo", Path: dir}},
	}
	adList := []adapters.ProviderAdapter{stubAdapter{}}
	wt := worktree.NewManager()
	ms, err := mission.NewManager(cfg, wt, adList)
	if err != nil {
		t.Fatal(err)
	}
	qa := quota.NewAggregator(adList, time.Minute)
	srv := NewServer(cfg, adList, qa, wt, ms, nil)
	ts := httptest.NewServer(srv.Handler())
	defer ts.Close()

	req, _ := http.NewRequest(http.MethodPost, ts.URL+"/v1/router/recommend", strings.NewReader(`{"prompt":"Explain main.go","mode":"plan"}`))
	req.Header.Set("Authorization", "Bearer "+cfg.AuthToken)
	req.Header.Set("Content-Type", "application/json")
	res, err := http.DefaultClient.Do(req)
	if err != nil {
		t.Fatal(err)
	}
	defer res.Body.Close()
	if res.StatusCode != http.StatusOK {
		t.Fatalf("expected 200 on /v1/router/recommend, got %d", res.StatusCode)
	}
	var rec protocol.RouteRecommendation
	if err := json.NewDecoder(res.Body).Decode(&rec); err != nil {
		t.Fatal(err)
	}
	if rec.Provider != "antigravity" || rec.Tier != "impulse" {
		t.Fatalf("unexpected recommendation: %+v", rec)
	}
}
