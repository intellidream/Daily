# Orbit Positron Daemon (`positron-daemon`)

Lightweight, single-binary Go engineering runner for **Orbit · Positron** (`daily://positron`).
Implements **Orbit Agent Protocol v1 (`OAP/1`)** over HTTP/JSON + WebSocket so sandboxed Orbit apps (`macOS` App Sandbox, `iOS`, `Android`, `Windows 11`, `watchOS`, `Wear OS`) can orchestrate agentic coding sessions, inspect isolated `git worktree` diffs, approve Human-in-the-Loop actions, and monitor model quotas with **0 bytes** of Supabase streaming egress.

## Architecture Highlights
- **Pure Go (`CGO_ENABLED=0`)** — cross-compiles cleanly to macOS ARM64, Windows ARM64/x64, and Linux.
- **Explicit Project Allowlist + Symlink Traversal Guard** — refuses paths outside configured repos.
- **Git Worktree Isolation by Default** — runs missions on `positron/<slug>-<id>` branches inside sibling `.positron-worktrees/` directories, never touching uncommitted edits in your main working copy.
- **Secret Redaction Filter** — scrubs Bearer tokens, API keys, JWTs, PEM keys, and `.env` secrets before persisting summaries or emitting previews.
- **Verified Antigravity ACP v1.6.1 Adapter** — bidirectional `agy acp --stdio --sandbox` JSON-RPC (`initialize` → `session/new` → `session/set_mode` → `session/set_model` → `session/prompt`, `session/request_permission`, `session/cancel`) plus official `agy usage --json` quota telemetry.
- **Phase 3 Binary Detectors** — auto-detects `copilot`, `claude`, `codex`, and `ollama` without failing when absent.

## Quick Start

```bash
# Build native macOS binary
make build

# Cross-compile Windows 11 ARM64 binary
make build-windows-arm64

# Run all unit & race tests
make test

# Initialize ~/.config/orbit-positron/config.yaml (0600 perms)
./bin/positron-daemon --init-config

# Run daemon on 127.0.0.1:19850
./bin/positron-daemon
```

## Endpoints (`OAP/1`)
- `GET  /v1/health` *(public minimal liveness; full node info when authenticated)*
- `GET  /v1/providers`
- `GET  /v1/quotas?refresh=false`
- `GET  /v1/projects`
- `GET  /v1/missions`
- `POST /v1/missions`
- `GET  /v1/missions/{id}`
- `GET  /v1/missions/{id}/diff`
- `POST /v1/missions/{id}/prompt`
- `POST /v1/missions/{id}/approve`
- `POST /v1/missions/{id}/cancel`
- `POST /v1/missions/{id}/worktree/merge`
- `POST /v1/missions/{id}/worktree/discard`
- `GET  /v1/missions/{id}/stream` *(WebSocket)*

All endpoints except `/v1/health` require `Authorization: Bearer <auth_token>` (the `/stream` WebSocket also accepts `?token=<auth_token>`).

## macOS `launchd` Agent
Copy `scripts/com.intellidream.orbit.positron.plist.template` to `~/Library/LaunchAgents/com.intellidream.orbit.positron.plist`, replace `__BINARY_PATH__`, `__CONFIG_PATH__`, and `__HOME__`, then load with:

```bash
launchctl bootstrap gui/$(id -u) ~/Library/LaunchAgents/com.intellidream.orbit.positron.plist
```
