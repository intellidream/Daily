package codex

import (
	"encoding/json"
	"time"

	"github.com/intellidream/daily/positron-daemon/internal/protocol"
)

type rawEvent struct {
	Type     string `json:"type"`
	ThreadID string `json:"thread_id,omitempty"`
	Item     struct {
		ID               string `json:"id,omitempty"`
		Type             string `json:"type,omitempty"`
		Text             string `json:"text,omitempty"`
		Command          string `json:"command,omitempty"`
		AggregatedOutput string `json:"aggregated_output,omitempty"`
		ExitCode         *int   `json:"exit_code,omitempty"`
	} `json:"item"`
	Usage struct {
		InputTokens       int64 `json:"input_tokens"`
		OutputTokens      int64 `json:"output_tokens"`
		CachedInputTokens int64 `json:"cached_input_tokens"`
	} `json:"usage"`
	Message string `json:"message,omitempty"`
}

// ParseStreamLine converts one line of `codex exec --json` into OAP/1 events.
func ParseStreamLine(missionID, line string) (string, []protocol.StreamEvent) {
	var r rawEvent
	if err := json.Unmarshal([]byte(line), &r); err != nil {
		return "", nil
	}
	ts := time.Now().UnixMilli()
	var events []protocol.StreamEvent
	emit := func(typ protocol.StreamEventType, data any) {
		events = append(events, protocol.StreamEvent{
			Timestamp: ts,
			MissionID: missionID,
			Type:      typ,
			Data:      data,
		})
	}

	switch r.Type {
	case "item.started":
		if r.Item.Type == "command_execution" {
			emit(protocol.EventToolStart, map[string]any{
				"id":    r.Item.ID,
				"title": r.Item.Command,
			})
		}
	case "item.completed":
		switch r.Item.Type {
		case "reasoning":
			if r.Item.Text != "" {
				emit(protocol.EventThoughtDelta, map[string]any{"text": r.Item.Text})
			}
		case "agent_message":
			if r.Item.Text != "" {
				emit(protocol.EventTextDelta, map[string]any{"text": r.Item.Text})
			}
		case "command_execution":
			status := "completed"
			if r.Item.ExitCode != nil && *r.Item.ExitCode != 0 {
				status = "failed"
			}
			emit(protocol.EventToolEnd, map[string]any{
				"id":     r.Item.ID,
				"status": status,
				"output": r.Item.AggregatedOutput,
			})
		case "file_change":
			emit(protocol.EventDiffUpdated, map[string]any{"item_id": r.Item.ID})
		}
	case "turn.completed":
		in := r.Usage.InputTokens
		out := r.Usage.OutputTokens
		if in > 0 || out > 0 {
			emit(protocol.EventUsageUpdate, protocol.UsageMetrics{
				InputTokens:     in,
				OutputTokens:    out,
				CacheReadTokens: r.Usage.CachedInputTokens,
				TotalTokens:     in + out,
			})
		}
		emit(protocol.EventTurnComplete, map[string]any{"stop_reason": "completed"})
	case "turn.failed", "error":
		emit(protocol.EventError, map[string]any{"message": r.Message})
	}
	return r.ThreadID, events
}
