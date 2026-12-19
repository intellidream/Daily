package router

import (
	"testing"

	"github.com/intellidream/daily/positron-daemon/internal/protocol"
)

func TestRecommendImpulseUsesOllama(t *testing.T) {
	providers := []protocol.ProviderInfo{
		{ID: "antigravity", Name: "AGY", Available: true, Models: []protocol.ModelInfo{{ID: "gemini-4-neon-high", Name: "Neon High"}, {ID: "gemini-4-hydrogen-low", Name: "Hydrogen Low"}}},
		{ID: "ollama", Name: "Ollama", Available: true, Models: []protocol.ModelInfo{{ID: "gemma4:31b", Name: "gemma4:31b"}}},
	}
	rec := Recommend("Explain what this function does", protocol.ModePlan, providers, protocol.QuotaSnapshot{})
	if rec.Tier != "impulse" || rec.Provider != "ollama" || rec.Model != "gemma4:31b" {
		t.Fatalf("expected impulse ollama gemma4:31b, got %+v", rec)
	}
	if len(rec.FallbackProviders) != 1 || rec.FallbackProviders[0] != "antigravity" {
		t.Fatalf("expected fallback antigravity, got %+v", rec.FallbackProviders)
	}
}

func TestRecommendWarpFallsBackWhenGeminiLow(t *testing.T) {
	providers := []protocol.ProviderInfo{
		{ID: "antigravity", Name: "AGY", Available: true, Models: []protocol.ModelInfo{{ID: "gemini-4-neon-high", Name: "Neon High"}}},
		{ID: "claude", Name: "Claude Code", Available: true, Models: []protocol.ModelInfo{{ID: "claude-sonnet-4-5", Name: "Sonnet"}}},
	}
	snap := protocol.QuotaSnapshot{
		Providers: []protocol.ProviderQuota{
			{
				Provider: "antigravity",
				Groups: []protocol.QuotaGroup{
					{Name: "Gemini", Buckets: []protocol.QuotaBucket{{ID: "gemini-5h", RemainingFraction: 0.04}}},
				},
			},
		},
	}
	rec := Recommend("Refactor authentication middleware and add tests", protocol.ModeSafeWorktree, providers, snap)
	if rec.Tier != "warp" || rec.Provider != "claude" {
		t.Fatalf("expected warp failover to claude, got %+v", rec)
	}
}
