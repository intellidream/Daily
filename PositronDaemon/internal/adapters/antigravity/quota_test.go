package antigravity

import "testing"

func TestParseUsageJSONVerifiedSchema(t *testing.T) {
	fixture := `{
		"conversation_id": "",
		"status": "SUCCESS",
		"response": "Gemini Models\tWeekly Limit Remaining\t77%\t2026-12-21T14:35:48Z\n",
		"duration_seconds": 0,
		"num_turns": 0,
		"usage": {"input_tokens":0,"output_tokens":0,"thinking_tokens":0,"cache_read_tokens":0,"total_tokens":0},
		"command": {
			"name": "usage",
			"data": {
				"description": "Within each group, models share a weekly limit and a 5-hour limit.",
				"groups": [
					{
						"name": "Gemini Models",
						"description": "Gemini Neon, Gemini Carbon, Gemini Hydrogen",
						"buckets": [
							{
								"id": "gemini-weekly",
								"name": "Weekly Limit Remaining",
								"description": "Refreshes soon",
								"window": "weekly",
								"remaining_fraction": 0.768675,
								"reset_time": "2026-12-21T14:35:48Z"
							},
							{
								"id": "gemini-5h",
								"name": "Five Hour Limit Remaining",
								"window": "5h",
								"remaining_fraction": 0.985345,
								"reset_time": "2026-12-19T06:02:08Z"
							}
						]
					},
					{
						"name": "Claude and GPT models",
						"description": "Claude Opus 5.5, Claude Sonnet 5.5",
						"buckets": [
							{"id": "3p-weekly", "name": "Weekly Limit Remaining", "window": "weekly", "remaining_fraction": 1},
							{"id": "3p-5h", "name": "Five Hour Limit Remaining", "window": "5h", "remaining_fraction": 1}
						]
					}
				]
			}
		}
	}`

	pq, err := ParseUsageJSON([]byte(fixture))
	if err != nil {
		t.Fatalf("ParseUsageJSON failed: %v", err)
	}
	if pq.Provider != "antigravity" || pq.Source != "official_cli" {
		t.Fatalf("unexpected provider/source: %+v", pq)
	}
	if len(pq.Groups) != 2 {
		t.Fatalf("expected 2 groups, got %d", len(pq.Groups))
	}
	if len(pq.Groups[0].Buckets) != 2 {
		t.Fatalf("expected 2 buckets in Gemini group, got %d", len(pq.Groups[0].Buckets))
	}
	b0 := pq.Groups[0].Buckets[0]
	if b0.ID != "gemini-weekly" || b0.Window != "weekly" || b0.ResetTime != "2026-12-21T14:35:48Z" {
		t.Fatalf("unexpected bucket: %+v", b0)
	}
	if b0.RemainingFraction < 0.76 || b0.RemainingFraction > 0.77 {
		t.Fatalf("unexpected remaining fraction: %v", b0.RemainingFraction)
	}
}

func TestParseModelsOutputStripsSpinner(t *testing.T) {
	raw := "\r\x1b[2K⠋ Fetching available models...\r⠙ Fetching available models...\rgemini-4-neon-high            Gemini Neon (High)\n" +
		"gemini-4-hydrogen-low        Gemini Hydrogen (Low)\n" +
		"claude-sonnet-5-5-medium     Claude Sonnet 5.5 (Medium)\n"
	models := ParseModelsOutput(raw)
	if len(models) != 3 {
		t.Fatalf("expected 3 models, got %d (%+v)", len(models), models)
	}
	if models[0].ID != "gemini-4-neon-high" || models[0].Name != "Gemini Neon (High)" || models[0].Group != "Gemini" {
		t.Fatalf("unexpected first model: %+v", models[0])
	}
	if models[2].ID != "claude-sonnet-5-5-medium" || models[2].Group != "Claude" {
		t.Fatalf("unexpected third model: %+v", models[2])
	}
}
