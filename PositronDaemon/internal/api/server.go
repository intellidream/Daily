package api

import (
	"context"
	"crypto/subtle"
	"encoding/json"
	"errors"
	"net/http"
	"os"
	"os/exec"
	"path/filepath"
	"runtime"
	"strconv"
	"strings"
	"time"

	"github.com/gorilla/websocket"
	"github.com/intellidream/daily/positron-daemon/internal/adapters"
	"github.com/intellidream/daily/positron-daemon/internal/cloud"
	"github.com/intellidream/daily/positron-daemon/internal/config"
	"github.com/intellidream/daily/positron-daemon/internal/mission"
	"github.com/intellidream/daily/positron-daemon/internal/protocol"
	"github.com/intellidream/daily/positron-daemon/internal/quota"
	"github.com/intellidream/daily/positron-daemon/internal/router"
	"github.com/intellidream/daily/positron-daemon/internal/worktree"
)

// Server exposes the Orbit Agent Protocol v1 (OAP/1) over HTTP/JSON and WebSocket.
type Server struct {
	cfg       *config.Config
	startedAt time.Time
	adapters  []adapters.ProviderAdapter
	quotas    *quota.Aggregator
	wt        *worktree.Manager
	missions  *mission.Manager
	cloud     *cloud.Bridge
	mux       *http.ServeMux
	upgrader  websocket.Upgrader
}

// NewServer constructs an OAP/1 HTTP/WS server wired to daemon components.
func NewServer(
	cfg *config.Config,
	adapterList []adapters.ProviderAdapter,
	quotas *quota.Aggregator,
	wt *worktree.Manager,
	missions *mission.Manager,
	cloudBridge *cloud.Bridge,
) *Server {
	s := &Server{
		cfg:       cfg,
		startedAt: time.Now(),
		adapters:  adapterList,
		quotas:    quotas,
		wt:        wt,
		missions:  missions,
		cloud:     cloudBridge,
		mux:       http.NewServeMux(),
		upgrader: websocket.Upgrader{
			CheckOrigin: func(r *http.Request) bool {
				// Authenticated via Bearer/query token; allow native apps without Origin
				// and localhost dev origins.
				origin := r.Header.Get("Origin")
				return origin == "" || strings.HasPrefix(origin, "http://127.0.0.1") || strings.HasPrefix(origin, "http://localhost")
			},
		},
	}
	s.registerRoutes()
	return s
}

// Handler returns the root http.Handler.
func (s *Server) Handler() http.Handler {
	return s.mux
}

func (s *Server) registerRoutes() {
	s.mux.HandleFunc("GET /v1/health", s.handleHealth)
	s.mux.HandleFunc("GET /v1/providers", s.requireAuth(s.handleProviders))
	s.mux.HandleFunc("GET /v1/quotas", s.requireAuth(s.handleQuotas))
	s.mux.HandleFunc("POST /v1/router/recommend", s.requireAuth(s.handleRouterRecommend))
	s.mux.HandleFunc("GET /v1/projects", s.requireAuth(s.handleProjects))
	s.mux.HandleFunc("POST /v1/projects", s.requireAuth(s.handleAddProject))
	s.mux.HandleFunc("POST /v1/projects/create", s.requireAuth(s.handleCreateProject))
	s.mux.HandleFunc("DELETE /v1/projects/{slug}", s.requireAuth(s.handleDeleteProject))
	s.mux.HandleFunc("GET /v1/missions", s.requireAuth(s.handleListMissions))
	s.mux.HandleFunc("POST /v1/missions", s.requireAuth(s.handleCreateMission))
	s.mux.HandleFunc("GET /v1/missions/{id}", s.requireAuth(s.handleGetMission))
	s.mux.HandleFunc("GET /v1/missions/{id}/diff", s.requireAuth(s.handleGetDiff))
	s.mux.HandleFunc("POST /v1/missions/{id}/prompt", s.requireAuth(s.handleFollowUpPrompt))
	s.mux.HandleFunc("POST /v1/missions/{id}/handoff", s.requireAuth(s.handleHandoff))
	s.mux.HandleFunc("POST /v1/missions/{id}/approve", s.requireAuth(s.handleApprove))
	s.mux.HandleFunc("POST /v1/missions/{id}/cancel", s.requireAuth(s.handleCancel))
	s.mux.HandleFunc("POST /v1/missions/{id}/worktree/merge", s.requireAuth(s.handleWorktreeMerge))
	s.mux.HandleFunc("POST /v1/missions/{id}/worktree/discard", s.requireAuth(s.handleWorktreeDiscard))
	s.mux.HandleFunc("GET /v1/missions/{id}/stream", s.requireAuth(s.handleStream))
	s.mux.HandleFunc("POST /v1/cloud/session", s.requireAuth(s.handleCloudSession))
	s.mux.HandleFunc("POST /v1/cloud/sync", s.requireAuth(s.handleCloudSync))
}

func (s *Server) handleCloudSession(w http.ResponseWriter, r *http.Request) {
	if s.cloud == nil {
		writeError(w, http.StatusNotImplemented, "cloud_disabled", "cloud bridge is not configured")
		return
	}
	var creds cloud.SessionCredentials
	if err := decodeJSON(r, &creds); err != nil {
		writeError(w, http.StatusBadRequest, "bad_request", err.Error())
		return
	}
	if err := s.cloud.SetSession(r.Context(), creds); err != nil {
		writeError(w, http.StatusBadRequest, "cloud_session_invalid", err.Error())
		return
	}
	writeJSON(w, http.StatusOK, map[string]any{"ok": true, "node_key": s.cfg.NodeKey})
}

func (s *Server) handleCloudSync(w http.ResponseWriter, r *http.Request) {
	if s.cloud == nil {
		writeError(w, http.StatusNotImplemented, "cloud_disabled", "cloud bridge is not configured")
		return
	}
	if err := s.cloud.SyncOnce(r.Context()); err != nil {
		writeError(w, http.StatusBadGateway, "cloud_sync_failed", err.Error())
		return
	}
	writeJSON(w, http.StatusOK, map[string]any{"ok": true})
}

func (s *Server) requireAuth(next http.HandlerFunc) http.HandlerFunc {
	expected := []byte(s.cfg.AuthToken)
	return func(w http.ResponseWriter, r *http.Request) {
		token := extractToken(r)
		if len(token) == 0 || subtle.ConstantTimeCompare([]byte(token), expected) != 1 {
			writeError(w, http.StatusUnauthorized, "unauthorized", "invalid or missing bearer token")
			return
		}
		next(w, r)
	}
}

func extractToken(r *http.Request) string {
	auth := strings.TrimSpace(r.Header.Get("Authorization"))
	if strings.HasPrefix(strings.ToLower(auth), "bearer ") {
		return strings.TrimSpace(auth[7:])
	}
	// Allow query param token for WebSocket clients unable to attach custom headers.
	if q := strings.TrimSpace(r.URL.Query().Get("token")); q != "" && strings.HasSuffix(r.URL.Path, "/stream") {
		return q
	}
	return ""
}

func (s *Server) handleHealth(w http.ResponseWriter, r *http.Request) {
	// Minimal unauthenticated liveness; expose node details only when authenticated.
	resp := protocol.HealthResponse{
		Status:        "ok",
		Platform:      runtime.GOOS + "/" + runtime.GOARCH,
		DaemonVersion: protocol.DaemonVersion,
	}
	token := extractToken(r)
	if len(token) > 0 && subtle.ConstantTimeCompare([]byte(token), []byte(s.cfg.AuthToken)) == 1 {
		resp.NodeKey = s.cfg.NodeKey
		resp.DisplayName = s.cfg.DisplayName
		resp.UptimeSec = int64(time.Since(s.startedAt).Seconds())
		resp.ActiveMissions = s.missions.ActiveCount()
		resp.LanPort = s.cfg.ListenPort()
	}
	writeJSON(w, http.StatusOK, resp)
}

func (s *Server) handleProviders(w http.ResponseWriter, r *http.Request) {
	list := make([]protocol.ProviderInfo, 0, len(s.adapters))
	for _, ad := range s.adapters {
		list = append(list, ad.Detect(r.Context()))
	}
	writeJSON(w, http.StatusOK, map[string]any{"providers": list})
}

func (s *Server) handleQuotas(w http.ResponseWriter, r *http.Request) {
	force := r.URL.Query().Get("refresh") == "true" || r.URL.Query().Get("refresh") == "1"
	snap := s.quotas.Snapshot(r.Context(), force)
	writeJSON(w, http.StatusOK, snap)
}

func (s *Server) handleRouterRecommend(w http.ResponseWriter, r *http.Request) {
	var req protocol.RouteRequest
	if err := decodeJSON(r, &req); err != nil {
		writeError(w, http.StatusBadRequest, "bad_request", err.Error())
		return
	}
	provs := make([]protocol.ProviderInfo, 0, len(s.adapters))
	for _, ad := range s.adapters {
		provs = append(provs, ad.Detect(r.Context()))
	}
	snap := s.quotas.Snapshot(r.Context(), false)
	rec := router.Recommend(req.Prompt, req.Mode, provs, snap)
	writeJSON(w, http.StatusOK, rec)
}

func (s *Server) handleHandoff(w http.ResponseWriter, r *http.Request) {
	id := r.PathValue("id")
	var req protocol.HandoffRequest
	if err := decodeJSON(r, &req); err != nil {
		writeError(w, http.StatusBadRequest, "bad_request", err.Error())
		return
	}
	ms, err := s.missions.Handoff(r.Context(), id, req)
	if err != nil {
		writeError(w, http.StatusBadRequest, "handoff_failed", err.Error())
		return
	}
	writeJSON(w, http.StatusCreated, ms)
}

func (s *Server) handleProjects(w http.ResponseWriter, r *http.Request) {
	projects := s.cfg.ListProjects()
	out := make([]protocol.ProjectInfo, 0, len(projects))
	for _, p := range projects {
		info := protocol.ProjectInfo{
			Slug:        p.Slug,
			DisplayName: p.DisplayName,
			Path:        p.Path,
		}
		if _, resolved, err := s.cfg.ResolveProject(p.Slug); err == nil {
			info.Path = resolved
			if st, stErr := s.wt.InspectRepo(r.Context(), resolved); stErr == nil {
				info.DefaultBranch = st.DefaultBranch
				info.CurrentBranch = st.CurrentBranch
				info.IsDirty = st.IsDirty
				info.ActiveWorktrees = st.ActiveWorktrees
			}
		}
		out = append(out, info)
	}
	writeJSON(w, http.StatusOK, map[string]any{"projects": out})
}

func (s *Server) handleAddProject(w http.ResponseWriter, r *http.Request) {
	var body struct {
		Path        string `json:"path"`
		Slug        string `json:"slug"`
		DisplayName string `json:"display_name"`
	}
	if err := decodeJSON(r, &body); err != nil {
		writeError(w, http.StatusBadRequest, "bad_request", err.Error())
		return
	}
	added, err := s.cfg.AddProject(config.ProjectConfig{
		Slug:        body.Slug,
		DisplayName: body.DisplayName,
		Path:        body.Path,
	})
	if err != nil {
		writeError(w, http.StatusBadRequest, "project_add_failed", err.Error())
		return
	}
	info := protocol.ProjectInfo{
		Slug:        added.Slug,
		DisplayName: added.DisplayName,
		Path:        added.Path,
	}
	if st, stErr := s.wt.InspectRepo(r.Context(), added.Path); stErr == nil {
		info.DefaultBranch = st.DefaultBranch
		info.CurrentBranch = st.CurrentBranch
		info.IsDirty = st.IsDirty
		info.ActiveWorktrees = st.ActiveWorktrees
	}
	if s.cloud != nil {
		go func() {
			ctx, cancel := context.WithTimeout(context.Background(), 15*time.Second)
			defer cancel()
			_ = s.cloud.UpsertNode(ctx, false)
		}()
	}
	writeJSON(w, http.StatusCreated, info)
}

func (s *Server) handleCreateProject(w http.ResponseWriter, r *http.Request) {
	var body struct {
		Name string `json:"name"`
		Slug string `json:"slug"`
	}
	if err := decodeJSON(r, &body); err != nil {
		writeError(w, http.StatusBadRequest, "bad_request", err.Error())
		return
	}
	name := strings.TrimSpace(body.Name)
	if name == "" {
		writeError(w, http.StatusBadRequest, "bad_request", "project name is required")
		return
	}
	slug := strings.TrimSpace(body.Slug)
	if slug == "" {
		slug = config.SanitizeSlug(name)
	}
	if slug == "" || strings.ContainsAny(slug, "/\\") || strings.Contains(slug, "..") {
		writeError(w, http.StatusBadRequest, "invalid_slug", "project slug contains invalid characters")
		return
	}

	root := s.cfg.EffectiveProjectsRoot()
	if err := os.MkdirAll(root, 0o755); err != nil {
		writeError(w, http.StatusInternalServerError, "mkdir_failed", err.Error())
		return
	}
	dirName := slug
	targetDir := filepath.Join(root, dirName)
	if _, err := os.Stat(targetDir); err == nil {
		writeError(w, http.StatusConflict, "already_exists", "directory already exists: "+targetDir)
		return
	}
	if err := os.MkdirAll(targetDir, 0o755); err != nil {
		writeError(w, http.StatusInternalServerError, "mkdir_failed", err.Error())
		return
	}

	runGit := func(args ...string) error {
		cmd := exec.CommandContext(r.Context(), "git", args...)
		cmd.Dir = targetDir
		cmd.Env = append(os.Environ(), "GIT_TERMINAL_PROMPT=0")
		return cmd.Run()
	}
	_ = runGit("init", "-b", "main")
	readme := "# " + name + "\n\nCreated with Orbit Positron.\n"
	_ = os.WriteFile(filepath.Join(targetDir, "README.md"), []byte(readme), 0o644)
	_ = runGit("add", "README.md")
	_ = runGit("-c", "user.name=Orbit Positron", "-c", "user.email=positron@orbit.local", "commit", "-m", "Initial commit")

	added, err := s.cfg.AddProject(config.ProjectConfig{
		Slug:        slug,
		DisplayName: name,
		Path:        targetDir,
	})
	if err != nil {
		writeError(w, http.StatusBadRequest, "project_register_failed", err.Error())
		return
	}
	info := protocol.ProjectInfo{
		Slug:          added.Slug,
		DisplayName:   added.DisplayName,
		Path:          added.Path,
		DefaultBranch: "main",
		CurrentBranch: "main",
	}
	if s.cloud != nil {
		go func() {
			ctx, cancel := context.WithTimeout(context.Background(), 15*time.Second)
			defer cancel()
			_ = s.cloud.UpsertNode(ctx, false)
		}()
	}
	writeJSON(w, http.StatusCreated, info)
}

func (s *Server) handleDeleteProject(w http.ResponseWriter, r *http.Request) {
	slug := r.PathValue("slug")
	if err := s.cfg.RemoveProject(slug); err != nil {
		writeError(w, http.StatusNotFound, "not_found", err.Error())
		return
	}
	if s.cloud != nil {
		go func() {
			ctx, cancel := context.WithTimeout(context.Background(), 15*time.Second)
			defer cancel()
			_ = s.cloud.UpsertNode(ctx, false)
		}()
	}
	writeJSON(w, http.StatusOK, map[string]any{"ok": true})
}

func (s *Server) handleListMissions(w http.ResponseWriter, r *http.Request) {
	statusFilter := r.URL.Query().Get("status")
	projectFilter := r.URL.Query().Get("project_slug")
	limit, _ := strconv.Atoi(r.URL.Query().Get("limit"))
	list := s.missions.List(statusFilter, projectFilter, limit)
	writeJSON(w, http.StatusOK, map[string]any{"missions": list})
}

func (s *Server) handleCreateMission(w http.ResponseWriter, r *http.Request) {
	var req protocol.CreateMissionRequest
	if err := decodeJSON(r, &req); err != nil {
		writeError(w, http.StatusBadRequest, "bad_request", err.Error())
		return
	}
	ms, err := s.missions.Create(r.Context(), req)
	if err != nil {
		writeError(w, http.StatusBadRequest, "mission_create_failed", err.Error())
		return
	}
	writeJSON(w, http.StatusCreated, ms)
}

func (s *Server) handleGetMission(w http.ResponseWriter, r *http.Request) {
	id := r.PathValue("id")
	ms, err := s.missions.Get(id)
	if err != nil {
		writeError(w, http.StatusNotFound, "not_found", err.Error())
		return
	}
	writeJSON(w, http.StatusOK, ms)
}

func (s *Server) handleGetDiff(w http.ResponseWriter, r *http.Request) {
	id := r.PathValue("id")
	diff, err := s.missions.GetDiff(r.Context(), id)
	if err != nil {
		status := http.StatusBadRequest
		if strings.Contains(err.Error(), "not found") {
			status = http.StatusNotFound
		}
		writeError(w, status, "diff_failed", err.Error())
		return
	}
	writeJSON(w, http.StatusOK, diff)
}

func (s *Server) handleFollowUpPrompt(w http.ResponseWriter, r *http.Request) {
	id := r.PathValue("id")
	var req protocol.PromptRequest
	if err := decodeJSON(r, &req); err != nil {
		writeError(w, http.StatusBadRequest, "bad_request", err.Error())
		return
	}
	ms, err := s.missions.FollowUp(r.Context(), id, req.Prompt)
	if err != nil {
		writeError(w, http.StatusBadRequest, "prompt_failed", err.Error())
		return
	}
	writeJSON(w, http.StatusAccepted, ms)
}

func (s *Server) handleApprove(w http.ResponseWriter, r *http.Request) {
	id := r.PathValue("id")
	var req protocol.ApprovalDecisionRequest
	if err := decodeJSON(r, &req); err != nil {
		writeError(w, http.StatusBadRequest, "bad_request", err.Error())
		return
	}
	if err := s.missions.Approve(id, req); err != nil {
		writeError(w, http.StatusBadRequest, "approve_failed", err.Error())
		return
	}
	writeJSON(w, http.StatusOK, map[string]any{"ok": true})
}

func (s *Server) handleCancel(w http.ResponseWriter, r *http.Request) {
	id := r.PathValue("id")
	if err := s.missions.Cancel(r.Context(), id); err != nil {
		writeError(w, http.StatusNotFound, "cancel_failed", err.Error())
		return
	}
	writeJSON(w, http.StatusOK, map[string]any{"ok": true})
}

func (s *Server) handleWorktreeMerge(w http.ResponseWriter, r *http.Request) {
	id := r.PathValue("id")
	if err := s.missions.MergeWorktree(r.Context(), id); err != nil {
		writeError(w, http.StatusConflict, "merge_failed", err.Error())
		return
	}
	writeJSON(w, http.StatusOK, map[string]any{"ok": true})
}

func (s *Server) handleWorktreeDiscard(w http.ResponseWriter, r *http.Request) {
	id := r.PathValue("id")
	if err := s.missions.DiscardWorktree(r.Context(), id); err != nil {
		writeError(w, http.StatusBadRequest, "discard_failed", err.Error())
		return
	}
	writeJSON(w, http.StatusOK, map[string]any{"ok": true})
}

func (s *Server) handleStream(w http.ResponseWriter, r *http.Request) {
	id := r.PathValue("id")
	history, liveCh, unsub, err := s.missions.Subscribe(id)
	if err != nil {
		writeError(w, http.StatusNotFound, "not_found", err.Error())
		return
	}
	defer unsub()

	conn, err := s.upgrader.Upgrade(w, r, nil)
	if err != nil {
		return
	}
	defer conn.Close()

	// Replay buffered events first so late-joining clients see full turn state.
	for _, ev := range history {
		_ = conn.SetWriteDeadline(time.Now().Add(5 * time.Second))
		if err := conn.WriteJSON(ev); err != nil {
			return
		}
	}
	if liveCh == nil {
		return
	}

	// Drain client close/pong frames on a helper goroutine.
	closed := make(chan struct{})
	go func() {
		defer close(closed)
		for {
			if _, _, err := conn.ReadMessage(); err != nil {
				return
			}
		}
	}()

	ticker := time.NewTicker(25 * time.Second)
	defer ticker.Stop()

	for {
		select {
		case ev, ok := <-liveCh:
			if !ok {
				return
			}
			_ = conn.SetWriteDeadline(time.Now().Add(5 * time.Second))
			if err := conn.WriteJSON(ev); err != nil {
				return
			}
		case <-ticker.C:
			_ = conn.SetWriteDeadline(time.Now().Add(5 * time.Second))
			if err := conn.WriteMessage(websocket.PingMessage, nil); err != nil {
				return
			}
		case <-closed:
			return
		case <-r.Context().Done():
			return
		}
	}
}

func decodeJSON(r *http.Request, out any) error {
	r.Body = http.MaxBytesReader(nil, r.Body, 1<<20)
	dec := json.NewDecoder(r.Body)
	if err := dec.Decode(out); err != nil {
		return errors.New("invalid JSON body: " + err.Error())
	}
	return nil
}

func writeJSON(w http.ResponseWriter, status int, payload any) {
	w.Header().Set("Content-Type", "application/json; charset=utf-8")
	w.WriteHeader(status)
	_ = json.NewEncoder(w).Encode(payload)
}

func writeError(w http.ResponseWriter, status int, code, msg string) {
	writeJSON(w, status, protocol.APIError{Error: msg, Code: code})
}
