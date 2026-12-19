package main

import (
	"context"
	"errors"
	"flag"
	"fmt"
	"log"
	"net/http"
	"os"
	"os/signal"
	"strings"
	"syscall"
	"time"

	"github.com/intellidream/daily/positron-daemon/internal/adapters"
	"github.com/intellidream/daily/positron-daemon/internal/adapters/antigravity"
	"github.com/intellidream/daily/positron-daemon/internal/adapters/claude"
	"github.com/intellidream/daily/positron-daemon/internal/adapters/codex"
	"github.com/intellidream/daily/positron-daemon/internal/adapters/copilot"
	"github.com/intellidream/daily/positron-daemon/internal/adapters/ollama"
	"github.com/intellidream/daily/positron-daemon/internal/api"
	"github.com/intellidream/daily/positron-daemon/internal/cloud"
	"github.com/intellidream/daily/positron-daemon/internal/config"
	"github.com/intellidream/daily/positron-daemon/internal/mission"
	"github.com/intellidream/daily/positron-daemon/internal/protocol"
	"github.com/intellidream/daily/positron-daemon/internal/quota"
	"github.com/intellidream/daily/positron-daemon/internal/router"
	"github.com/intellidream/daily/positron-daemon/internal/worktree"
)

func main() {
	var (
		configPath  = flag.String("config", "", "Path to YAML config file (default: ~/.config/orbit-positron/config.yaml)")
		listenAddr  = flag.String("listen", "", "Override listen address (e.g. 127.0.0.1:19850)")
		initConfig  = flag.Bool("init-config", false, "Write default config file with random auth token and exit")
		showVersion = flag.Bool("version", false, "Print daemon version and exit")
	)
	flag.Parse()

	if *showVersion {
		fmt.Printf("positron-daemon %s\n", protocol.DaemonVersion)
		return
	}

	cfgPath := *configPath
	if cfgPath == "" {
		var err error
		cfgPath, err = config.DefaultConfigPath()
		if err != nil {
			log.Fatalf("resolve default config path: %v", err)
		}
	}

	if *initConfig {
		cwd, _ := os.Getwd()
		defaults := []config.ProjectConfig{}
		if cwd != "" {
			defaults = append(defaults, config.ProjectConfig{
				Slug:        "daily",
				DisplayName: "Daily / Orbit",
				Path:        cwd,
			})
		}
		if _, err := config.InitDefault(cfgPath, defaults, false); err != nil {
			log.Fatalf("init config failed: %v", err)
		}
		fmt.Printf("Initialized config at %s (0600 permissions).\n", cfgPath)
		fmt.Println("Edit allowlisted projects and keep auth_token private.")
		return
	}

	cfg, err := config.Load(cfgPath)
	if err != nil {
		log.Fatalf("load config: %v (run with --init-config to generate one)", err)
	}
	if strings.TrimSpace(*listenAddr) != "" {
		cfg.ListenAddr = strings.TrimSpace(*listenAddr)
		if err := cfg.ApplyDefaultsAndValidate(); err != nil {
			log.Fatalf("invalid --listen address: %v", err)
		}
	}

	adapterList := []adapters.ProviderAdapter{
		antigravity.NewAdapter(cfg.AgyBinary),
		copilot.NewAdapter(cfg.CopilotBinary),
		claude.NewAdapter(cfg.ClaudeBinary),
		codex.NewAdapter(cfg.CodexBinary),
		ollama.NewAdapter(cfg.OllamaURL),
	}

	wt := worktree.NewManager()
	missions, err := mission.NewManager(cfg, wt, adapterList)
	if err != nil {
		log.Fatalf("init mission manager: %v", err)
	}
	quotas := quota.NewAggregator(adapterList, time.Duration(cfg.QuotaTTLSeconds)*time.Second)
	missions.SetRecommender(func(ctx context.Context, prompt string, mode protocol.ExecutionMode) protocol.RouteRecommendation {
		provs := make([]protocol.ProviderInfo, 0, len(adapterList))
		for _, ad := range adapterList {
			provs = append(provs, ad.Detect(ctx))
		}
		return router.Recommend(prompt, mode, provs, quotas.Snapshot(ctx, false))
	})
	cloudBridge := cloud.NewBridge(cfg, adapterList, quotas, wt, missions)
	missions.SetOnStateChange(cloudBridge.OnMissionStateChange)
	apiSrv := api.NewServer(cfg, adapterList, quotas, wt, missions, cloudBridge)

	httpSrv := &http.Server{
		Addr:              cfg.ListenAddr,
		Handler:           apiSrv.Handler(),
		ReadHeaderTimeout: 10 * time.Second,
	}

	// Safe startup summary (NEVER print auth_token!).
	probeCtx, cancelProbe := context.WithTimeout(context.Background(), 5*time.Second)
	var avail []string
	for _, ad := range adapterList {
		info := ad.Detect(probeCtx)
		if info.Available {
			avail = append(avail, info.ID)
		}
	}
	cancelProbe()

	log.Printf("Orbit Positron Daemon %s starting", protocol.DaemonVersion)
	log.Printf("  node_key:   %s (%s)", cfg.NodeKey, cfg.DisplayName)
	log.Printf("  listen:     http://%s", cfg.ListenAddr)
	log.Printf("  config:     %s", cfgPath)
	log.Printf("  projects:   %d allowlisted", len(cfg.Projects))
	log.Printf("  providers:  [%s]", strings.Join(avail, ", "))

	sigCh := make(chan os.Signal, 1)
	signal.Notify(sigCh, syscall.SIGINT, syscall.SIGTERM)

	go func() {
		sig := <-sigCh
		log.Printf("Received %s, shutting down gracefully...", sig)
		shutCtx, cancel := context.WithTimeout(context.Background(), 5*time.Second)
		defer cancel()
		cloudBridge.Stop()
		missions.Shutdown(shutCtx)
		_ = httpSrv.Shutdown(shutCtx)
	}()

	if err := httpSrv.ListenAndServe(); err != nil && !errors.Is(err, http.ErrServerClosed) {
		log.Fatalf("server error: %v", err)
	}
	log.Printf("Positron Daemon stopped cleanly.")
}
