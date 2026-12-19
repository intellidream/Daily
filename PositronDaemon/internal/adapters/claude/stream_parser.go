package claude

import (
	"encoding/json"
	"time"

	"github.com/intellidream/daily/positron-daemon/internal/protocol"
)

type rawLine struct {
	Type      string `json:"type"`
	Subtype   string `json:"subtype,omitempty"`
	SessionID string `json:"session_id,omitempty"`
	Message   struct {
		Content []struct {
			Type      string          `json:"type"`
			Text      string          `json:"text,omitempty"`
			Thinking  string          `json:"thinking,omitempty"`
			ID        string          `json:"id,omitempty"`
			Name      string          `json:"name,omitempty"`
			Input     json.RawMessage `json:"input,omitempty"`
			ToolUseID string          `json:"tool_use_id,omitempty"`
			Content   json.RawMessage `json:"content,omitempty"`
			IsError   bool            `json:"is_error,omitempty"`
		} `json:"content"`
	} `json:"message"`
	TotalCostUSD float64 `json:"total_cost_usd,omitempty"`
	IsError      bool    `json:"is_error,omitempty"`
	Result       string  `json:"result,omitempty"`
	Usage        struct {
		InputTokens              int64 `json:"input_tokens"`
		OutputTokens             int64 `json:"output_tokens"`
		CacheReadInputTokens     int64 `json:"cache_read_input_tokens"`
		CacheCreationInputTokens int64 `json:"cache_creation_input_tokens"`
	} `json:"usage"`
}

// ParseStreamLine converts one line of `claude --output-format stream-json` into OAP/1 events.
func ParseStreamLine(missionID, line string) (string, []protocol.StreamEvent) {
	var r rawLine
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
	case "assistant":
		for _, c := range r.Message.Content {
			switch c.Type {
			case "thinking":
				if c.Thinking != "" {
					emit(protocol.EventThoughtDelta, map[string]any{"text": c.Thinking})
				}
			case "text":
				if c.Text != "" {
					emit(protocol.EventTextDelta, map[string]any{"text": c.Text})
				}
			case "tool_use":
				emit(protocol.EventToolStart, map[string]any{
					"id":    c.ID,
					"title": c.Name,
					"input": string(c.Input),
				})
			}
		}
	case "user":
		for _, c := range r.Message.Content {
			if c.Type == "tool_result" {
				status := "completed"
				if c.IsError {
					status = "failed"
				}
				emit(protocol.EventToolEnd, map[string]any{
					"id":     c.ToolUseID,
					"status": status,
					"output": string(c.Content),
				})
			}
		}
	case "result":
		in := r.Usage.InputTokens
		out := r.Usage.OutputTokens
		if in > 0 || out > 0 || r.TotalCostUSD > 0 {
			emit(protocol.EventUsageUpdate, protocol.UsageMetrics{
				InputTokens:     in,
				OutputTokens:    out,
				CacheReadTokens: r.Usage.CacheReadInputTokens,
				CacheWriteToken: r.Usage.CacheCreationInputTokens,
				TotalTokens:     in + out,
				EstimatedCostUS: r.TotalCostUSD,
			})
		}
		if r.IsError {
			emit(protocol.EventError, map[string]any{"message": r.Result})
		} else {
			emit(protocol.EventTurnComplete, map[string]any{"stop_reason": r.Subtype})
		}
	}
	return r.SessionID, events
}
