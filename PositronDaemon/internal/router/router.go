package router

import (
	"strings"

	"github.com/intellidream/daily/positron-daemon/internal/protocol"
)

var impulseHints = []string{
	"explain", "summarize", "summary", "commit message", "typo", "rename",
	"what does", "what is", "how does", "describe", "review this message",
	"explica", "rezuma", "mesaj commit",
}

var warpHints = []string{
	"refactor", "implement", "build", "fix", "debug", "migration", "test",
	"architecture", "create", "add feature", "multi-file", "xcode", "gradle",
	"dotnet", "security", "performance", "optimize",
}

// Recommend picks the optimal provider & model using the "Impulse vs. Warp" strategy.
func Recommend(
	prompt string,
	mode protocol.ExecutionMode,
	providers []protocol.ProviderInfo,
	snap protocol.QuotaSnapshot,
) protocol.RouteRecommendation {
	availMap := make(map[string]protocol.ProviderInfo)
	var allAvail []string
	for _, p := range providers {
		if p.Available {
			availMap[p.ID] = p
			allAvail = append(allAvail, p.ID)
		}
	}

	lower := strings.ToLower(strings.TrimSpace(prompt))
	isImpulse := classifyImpulse(lower, mode)

	var chosenID, chosenModel, tier, reason string
	if isImpulse {
		tier = "impulse"
		if ol, ok := availMap["ollama"]; ok && len(ol.Models) > 0 {
			chosenID = "ollama"
			chosenModel = ol.Models[0].ID
			reason = "Lightweight query routed to local Ollama ($0 cost, zero quota usage)."
		} else if agy, ok := availMap["antigravity"]; ok {
			chosenID = "antigravity"
			chosenModel = pickFastModel(agy.Models)
			reason = "Lightweight query routed to fast low-cost Antigravity model."
		}
	}

	if chosenID == "" {
		tier = "warp"
		gemini5h := findBucketFraction(snap, "gemini-5h")
		hasGeminiHeadroom := gemini5h == nil || *gemini5h >= 0.10

		if _, ok := availMap["antigravity"]; ok && hasGeminiHeadroom {
			chosenID = "antigravity"
			chosenModel = pickPrimaryModel(availMap["antigravity"].Models)
			reason = "Deep engineering task routed to primary Antigravity agent."
		} else {
			for _, candidate := range []string{"claude", "copilot", "codex", "ollama", "antigravity"} {
				if info, ok := availMap[candidate]; ok {
					chosenID = candidate
					if len(info.Models) > 0 {
						chosenModel = info.Models[0].ID
					}
					if candidate != "antigravity" && !hasGeminiHeadroom {
						reason = "Gemini 5h quota below 10%; automatically failing over to " + info.Name + "."
					} else {
						reason = "Routed to available provider " + info.Name + "."
					}
					break
				}
			}
		}
	}

	if chosenID == "" {
		return protocol.RouteRecommendation{
			Provider: "antigravity",
			Tier:     tier,
			Reason:   "No coding providers currently detected; defaulting to Antigravity.",
		}
	}

	fallbacks := make([]string, 0, len(allAvail))
	for _, id := range allAvail {
		if id != chosenID {
			fallbacks = append(fallbacks, id)
		}
	}
	return protocol.RouteRecommendation{
		Provider:          chosenID,
		Model:             chosenModel,
		Tier:              tier,
		Reason:            reason,
		FallbackProviders: fallbacks,
	}
}

func classifyImpulse(lower string, mode protocol.ExecutionMode) bool {
	if len(lower) > 220 {
		return false
	}
	for _, w := range warpHints {
		if strings.Contains(lower, w) {
			return false
		}
	}
	for _, h := range impulseHints {
		if strings.Contains(lower, h) {
			return true
		}
	}
	return mode == protocol.ModePlan && len(lower) < 160
}

func findBucketFraction(snap protocol.QuotaSnapshot, bucketID string) *float64 {
	for _, p := range snap.Providers {
		for _, g := range p.Groups {
			for _, b := range g.Buckets {
				if b.ID == bucketID {
					v := b.RemainingFraction
					return &v
				}
			}
		}
	}
	return nil
}

func pickFastModel(models []protocol.ModelInfo) string {
	for _, m := range models {
		lm := strings.ToLower(m.ID + " " + m.Name)
		if strings.Contains(lm, "hydrogen") || strings.Contains(lm, "flash") || strings.Contains(lm, "low") {
			return m.ID
		}
	}
	if len(models) > 0 {
		return models[0].ID
	}
	return ""
}

func pickPrimaryModel(models []protocol.ModelInfo) string {
	for _, m := range models {
		lm := strings.ToLower(m.ID + " " + m.Name)
		if strings.Contains(lm, "neon") && strings.Contains(lm, "high") {
			return m.ID
		}
	}
	if len(models) > 0 {
		return models[0].ID
	}
	return ""
}
