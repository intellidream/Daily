# Orbit · Positron — Phase 0: `positron-daemon` (Go) & `OAP/1` Implementation Report (2026)

**Date:** December 19, 2026  
**Status:** ✅ Implemented, Race-Tested, Cross-Compiled & Live-Verified on `HAWKEYE` (macOS ARM64)  
**Architecture Blueprint:** [`Positron_Agentic_Coding_Studio_Architecture_2026.md`](file:///Users/mihai/Source/Daily/Docs/Planning/Positron_Agentic_Coding_Studio_Architecture_2026.md)  
**Impact on Existing Apps / Supabase Egress:** **0 bytes** egress, **0** modifications to `iOS/`, `MacOS/`, `Android/`, `WinUI/`, `WatchOS/`, `WearOS/`, or Supabase schema.

---

## 1. Executive Summary

Phase 0 delivers the standalone, pure-Go (`CGO_ENABLED=0`) local engineering runner **`positron-daemon`** (`PositronDaemon/`) implementing **Orbit Agent Protocol v1 (`OAP/1`)** over HTTP/JSON + WebSocket (`127.0.0.1:19850`).

This establishes the decoupled execution plane that preserves **100% macOS App Sandbox compliance** (`com.apple.security.app-sandbox = true`) while enabling Phase 1 native apps (`macOS`, `iOS`, `Apple Watch Ultra 2`) to orchestrate coding agents, monitor real model quotas, inspect isolated `git worktree` diffs, and handle Human-in-the-Loop approvals with zero streaming egress through Supabase.

---

## 2. Implemented Packages (`PositronDaemon/`)

| Package / File | Responsibility |
| :--- | :--- |
| [`cmd/positron-daemon/main.go`](file:///Users/mihai/Source/Daily/PositronDaemon/cmd/positron-daemon/main.go) | CLI entrypoint (`--config`, `--listen`, `--init-config`, `--version`), safe startup log (never prints `auth_token`), graceful `SIGINT`/`SIGTERM` shutdown. |
| [`internal/protocol/types.go`](file:///Users/mihai/Source/Daily/PositronDaemon/internal/protocol/types.go) | Canonical `OAP/1` DTOs: `HealthResponse`, `ProviderInfo`, `QuotaSnapshot`, `ProjectInfo`, `Mission`, `PendingApproval`, `DiffResponse`, and all 10 unified `StreamEvent` types. |
| [`internal/redact/redact.go`](file:///Users/mihai/Source/Daily/PositronDaemon/internal/redact/redact.go) | Secret scrubbing filter (Bearer tokens, `AIza*`, `sk-*`, `ghp_*`, `github_pat_*`, JWTs, PEM blocks, `.env` key/value pairs) + UTF-8-safe `TruncateUTF8` (enforcing `summary_markdown <= 4096` bytes). |
| [`internal/config/config.go`](file:///Users/mihai/Source/Daily/PositronDaemon/internal/config/config.go) | YAML config (`~/.config/orbit-positron/config.yaml`, `0600` perms, auto-generated 32-byte hex `auth_token`), explicit project allowlist, `filepath.EvalSymlinks` traversal guard. |
| [`internal/worktree/manager.go`](file:///Users/mihai/Source/Daily/PositronDaemon/internal/worktree/manager.go) | `GIT_TERMINAL_PROMPT=0` Git worktree manager: `InspectRepo`, `CreateWorktree` (sibling `.positron-worktrees/`, branch `positron/<slug>-<id>`), `Diff` (tracked + untracked, capped at 512 KB), safe `Merge` (refuses dirty primary repo, auto-aborts conflicts), and `Discard`. |
| [`internal/adapters/adapter.go`](file:///Users/mihai/Source/Daily/PositronDaemon/internal/adapters/adapter.go) | Unified `ProviderAdapter` / `Session` interfaces + graceful `DetectorAdapter` entries for Phase 3 providers (`copilot`, `claude`, `codex`, `ollama`). |
| [`internal/adapters/antigravity/quota.go`](file:///Users/mihai/Source/Daily/PositronDaemon/internal/adapters/antigravity/quota.go) | Binary resolver, exact parser for official `agy usage --json` schema (`command.data.groups[].buckets[]`), and ANSI/spinner-stripping parser for `agy models`. |
| [`internal/adapters/antigravity/acp_client.go`](file:///Users/mihai/Source/Daily/PositronDaemon/internal/adapters/antigravity/acp_client.go) | Bidirectional JSON-RPC 2.0 client for `agy acp --stdio --sandbox --disable-telemetry` (4 MB scanner buffer, verified handshake `initialize` → `session/new` → `session/set_mode` → `session/set_model`, streaming updates, non-blocking async `session/request_permission` handling, `session/cancel`). |
| [`internal/adapters/antigravity/adapter.go`](file:///Users/mihai/Source/Daily/PositronDaemon/internal/adapters/antigravity/adapter.go) | Wires Antigravity detection, model catalog, quota telemetry, and ACP session creation. |
| [`internal/quota/aggregator.go`](file:///Users/mihai/Source/Daily/PositronDaemon/internal/quota/aggregator.go) | Thread-safe concurrent quota cache with configurable TTL (`900s` default) and `30s` rate limit on manual `refresh=true`. |
| [`internal/mission/manager.go`](file:///Users/mihai/Source/Daily/PositronDaemon/internal/mission/manager.go) | Mission lifecycle orchestration, atomic `0600` JSON persistence (`missions.json`), 500-event ring buffer, WebSocket fan-out pub/sub, follow-up turns, approvals, cancel, diff, merge, and discard. |
| [`internal/api/server.go`](file:///Users/mihai/Source/Daily/PositronDaemon/internal/api/server.go) | Go 1.23+ `http.ServeMux` `OAP/1` server with constant-time Bearer auth (`subtle.ConstantTimeCompare`) and WebSocket streaming endpoint (`/v1/missions/{id}/stream`). |
| [`scripts/com.intellidream.orbit.positron.plist.template`](file:///Users/mihai/Source/Daily/PositronDaemon/scripts/com.intellidream.orbit.positron.plist.template) | Ready-to-use macOS `launchd` user agent template. |

---

## 3. Verified Antigravity ACP v1.6.1 Wire Protocol

Live probing against `/Users/mihai/.gemini/bin/agy` (`v1.6.0` CLI / `Antigravity ACP Server v1.6.1`) verified:
- Handshake: `initialize` (`protocolVersion: 1`) → `session/new` (`cwd`, `mcpServers: []`) → `session/set_mode` (`plan` | `accept-edits` | `auto` | `default`) → `session/set_model`.
- `session/update` notifications: `agent_thought_chunk`, `agent_message_chunk`, `tool_call`, `tool_call_update`, `usage_update` (with `_meta.antigravity.turnUsage`), `session_info_update`.
- Bidirectional permission gate: `session/request_permission` → `{"outcome":{"outcome":"selected","optionId":"..."}}` or `{"outcome":{"outcome":"cancelled"}}`.
- Official quota telemetry: `agy usage --json` returns real `remaining_fraction` and `reset_time` for both `Gemini Models` (`gemini-weekly`, `gemini-5h`) and `Claude and GPT models` (`3p-weekly`, `3p-5h`).

---

## 4. Verification Results

### 4.1 Toolchain & Cross-Compilation
- Installed Go via Homebrew: **`go version go1.27.5 darwin/arm64`**.
- `make build`: **`bin/positron-daemon` — `11M`** (macOS ARM64).
- `make build-windows-arm64` (`GOOS=windows GOARCH=arm64 CGO_ENABLED=0`): **`bin/positron-daemon-win-arm64.exe` — `10M`** (Windows 11 ARM64).
- `PositronDaemon/bin/` is automatically ignored by root `.gitignore` (`[Bb]in/`).

### 4.2 Unit & Race Detector Suite (`go test -v -race ./...`)
All 10 tests passed with **0 failures** and **0 data races**:
- `internal/adapters/antigravity`: `TestACPSessionStreamingAndPermissionRoundTrip`, `TestParseUsageJSONVerifiedSchema`, `TestParseModelsOutputStripsSpinner` (`PASS`)
- `internal/api`: `TestServerAuthAndEndpoints` (`PASS`)
- `internal/config`: `TestInitAndLoadConfig`, `TestResolveProjectRejectsDisallowedAndTraversal` (`PASS`)
- `internal/redact`: `TestTextRedactsSecrets`, `TestTruncateUTF8PreservesValidRunes` (`PASS`)
- `internal/worktree`: `TestWorktreeIsolationDiffAndDiscard`, `TestWorktreeMergeClean` (`PASS`)

### 4.3 Live End-to-End Smoke Test on `HAWKEYE`
Executed against real `agy v1.6.0` on `127.0.0.1:19850` with temporary allowlisted sandbox repo `/tmp/positron-smoke/smoke-repo` and `/Users/mihai/Source/Daily`:
1. `GET /v1/health` → `200 OK` (`status: ok`, `platform: darwin/arm64`, `daemon_version: 0.1.0-phase0`).
2. Unauthenticated `GET /v1/quotas` → `401 Unauthorized`.
3. `GET /v1/providers` → `antigravity: true`, `ollama: true`, `copilot: false`, `claude: false`, `codex: false`.
4. `GET /v1/quotas` → real `Gemini Models` (`gemini-weekly: 0.7654`, `gemini-5h: 0.9753`), `Claude and GPT models` (`3p-weekly: 1`, `3p-5h: 1`), and `ollama` (`local_unlimited: 1`).
5. `GET /v1/projects` → `daily` (`main`, dirty status read cleanly without modification) & `smoke-repo` (`main`, clean).
6. `POST /v1/missions` (`gemini-4-hydrogen-low`, `mode: plan`, `use_worktree: true`, prompt `"Reply with ONLY the single word PONG."`) → `201 Created`, isolated branch `positron/reply-with-only-the-sing-0b106a6a`, live ACP session completed cleanly:
   - `status`: `completed`
   - `summary_markdown`: `"PONG"`
   - `usage`: `input_tokens: 24931`, `output_tokens: 44`, `thinking_tokens: 41`, `total_tokens: 24975`, `context_size: 1048576`.
7. `POST /v1/missions/{id}/worktree/discard` → `200 OK`; verified sibling worktree directory and branch deleted cleanly.
8. Daemon received `SIGTERM` and shut down gracefully with zero leaked secrets in stdout logs; temp directory removed.

---

## 5. Next Step — Phase 1 (Apple End-to-End MVP)
Ready to begin Phase 1:
1. `DailyCore`: `PositronModels.swift`, `PositronClient.swift` (Loopback/LAN + Lean Supabase fallback), `PositronStore.swift`, unit tests.
2. Supabase migration (`positron_nodes`, `positron_missions`, RLS, truncation guard, `pg_cron`) + `orbit-remote-dispatch` actionable push extensions (`positron_approval_needed`, `positron_mission_done`).
3. `macOS` (`NavigationTab.positron`, `⌘0`, opt-in), `iOS` (Live Activity + actionable push + voice composer), and `watchOS` (`Apple Watch Ultra 2` Dashboard Cockpit card + Voice-to-Positron flow).
