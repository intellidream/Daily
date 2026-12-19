package copilot

import (
	"time"

	"github.com/intellidream/daily/positron-daemon/internal/protocol"
)

// ParseOutputLine maps a line of Copilot CLI output to a unified OAP/1 text_delta event.
func ParseOutputLine(missionID, line string) *protocol.StreamEvent {
	if line == "" {
		return nil
	}
	return &protocol.StreamEvent{
		Timestamp: time.Now().UnixMilli(),
		MissionID: missionID,
		Type:      protocol.EventTextDelta,
		Data:      map[string]any{"text": line + "\n"},
	}
}
