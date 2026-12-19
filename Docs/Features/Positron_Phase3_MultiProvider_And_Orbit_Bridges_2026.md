# Orbit · Positron — Phase 3 (Multi-Provider Engine, Smart Quota Router & Orbit Ecosystem Bridges)

**Date:** 2026-12-19  
**Branch / Commit:** `main` (`09450703`)  
**Status:** Implemented, Live on `HAWKEYE` (`0.3.0-phase3`), Built & Verified Across Go Daemon, `DailyCore`, `macOS`, `Android`, and `Windows 11 ARM64`

## Overview

Phase 3 turns **Orbit · Positron** from a single-provider (`antigravity`) agent into a **multi-provider agentic coding engine** with automatic **Impulse vs. Warp** quota routing, **1-tap provider handoff**, and deep **Orbit Ecosystem Bridges** (`TagDoS #dev`, `Prism`, `Loreen Veil`, `Morning Dev Briefing`).

---

## 1. Go Daemon (`PositronDaemon/` → `0.3.0-phase3`)

### Real Provider Adapters (All Implementing `adapters.ProviderAdapter` & `adapters.Session`)
1. **Google Antigravity (`internal/adapters/antigravity/`):** primary ACP stdio sandboxed agent + official `agy usage --json` & `agy models`.
2. **Ollama Local AI (`internal/adapters/ollama/`):**
   - Queries `GET <ollama_url>/api/tags` (default `http://127.0.0.1:11434`), **filtering out embedding-only models** (e.g., `nomic-embed-text:latest`).
   - On `HAWKEYE`, automatically exposes **`gemma4:31b`** and **`qwen3-coder-next:latest`** with `source: "local_unlimited"` (`100%`, `$0` cost).
   - Streams `POST /api/chat` NDJSON chunks into unified OAP/1 `thought_delta`, `text_delta`, `usage_update`, and `turn_complete`.
3. **Claude Code (`internal/adapters/claude/`):**
   - Graceful `available: false` when absent; runs `claude -p <prompt> --output-format stream-json --verbose` with mode mapping (`plan`, `acceptEdits`, `bypassPermissions`) and `--resume <sessionID>`.
   - Full NDJSON parser (`system`, `assistant` thinking/text/tool_use, `user` tool_result, `result` usage/cost) tested with fixtures.
4. **OpenAI Codex (`internal/adapters/codex/`):**
   - Graceful `available: false` when absent; runs `codex exec --json --cd <workDir>` with `--sandbox read-only` / `workspace-write` / `--full-auto`.
   - Full JSONL parser (`thread.started`, `item.started`/`completed`, `turn.completed`) tested with fixtures.
5. **GitHub Copilot (`internal/adapters/copilot/`):**
   - Graceful `available: false` when absent; supports standalone `copilot -p` and `gh copilot explain/suggest` fallback (checks `gh extension list`).

### Smart Quota Router ("Impulse vs. Warp") & 1-Tap Handoff
- **`internal/router/router.go`:**
  - **Impulse tier** (short/lightweight explanations, summaries, commit messages, typos, Romanian/English hints): prefers **local Ollama** (`$0` cost, 0 premium quota) → otherwise fast low-cost Antigravity model (`hydrogen` / `flash`).
  - **Warp tier** (refactor, build, fix, debug, tests, architecture): prefers **Antigravity** unless `gemini-5h < 10%`, in which case automatically fails over to `claude` → `copilot` → `codex` → `ollama`.
- **New `OAP/1` Routes (`internal/api/server.go`):**
  - `POST /v1/router/recommend` — returns `{ provider, model, tier, reason, fallback_providers }`.
  - `POST /v1/missions/{id}/handoff` — creates a compact, secret-redacted (`redact.Text`, `<= 2048 B`) continuation mission on another provider/model in the same project.
  - `POST /v1/missions` with `provider: "auto"` invokes the injected router automatically.
- **Backward-Compatible Config (`internal/config/config.go`):** optional `copilot_binary`, `claude_binary`, `codex_binary`, `ollama_url`. Existing `config.yaml` and `auth_token` on `HAWKEYE` preserved untouched by `install-macos-agent.sh`.

---

## 2. Orbit Ecosystem Bridges & Client Parity

| Feature | `DailyCore` + `macOS` | `Android` | `Windows 11` (`WinUI 3`) |
| :--- | :--- | :--- | :--- |
| **Provider Picker (`Auto · Smart` + 5 engines)** | `PositronMainView.swift` (dynamic models from `/v1/providers`) | `PositronMainView.kt` (dynamic models) | `PositronDetailPage.xaml(.cs)` (`ProviderComboBox` + dynamic models) |
| **1-Tap Provider Handoff** | Header `Handoff` menu (`Continue on…`) | `Handoff` dropdown in mission detail | `HandoffButton` `MenuFlyout` |
| **TagDoS `#dev` → Positron** | Inline CPU button on `#dev`/`#bug`/`#code`/`#fix`/`#positron` driving pills in `TagdosNotesHubView.swift` | Deep-link `daily://positron?prompt=...` | Deep-link `daily://positron?prompt=...` |
| **Prism Clip → Positron** | Inline CPU button on clips in `PrismSideStudioPane.swift` (stages title + URL + excerpt) | Deep-link `daily://positron?prompt=...` | Deep-link `daily://positron?prompt=...` |
| **Loreen Veil Privacy Masking** | Masks mission titles & repo slugs on Dashboard card & Studio (+ temporary peek eye icon) | Masks mission titles & repo slugs when `isLoreenVeilActiveForNotes` | Masks mission titles & repo slugs when `IsLoreenVeilActiveForNotes` |
| **Morning Dev Briefing Snippet** | Cache-only `PositronStore.shared.devBriefingSummary()` | — | — |
| **Engine Count Badge** | `N Engines` pill on `PositronDashboardCard` when `> 1` provider available | — | — |

---

## 3. Verification Matrix

| Target | Verification | Result |
| :--- | :--- | :--- |
| **Go Daemon Tests (`-race`)** | `go test -race ./...` (incl. `ollama`, `claude`, `codex`, `copilot`, `router`, `api`, `worktree`, `cloud`, `redact`, `config`) | **PASS** (100% green) |
| **Live `HAWKEYE` Daemon (`0.3.0-phase3`)** | `GET /v1/health`, `GET /v1/providers`, `POST /v1/router/recommend` | **PASS** — `antigravity` (`true`) + `ollama` (`true`: `gemma4:31b`, `qwen3-coder-next:latest`; `nomic-embed-text` filtered); `copilot`/`claude`/`codex` (`false` gracefully); Impulse → `ollama/gemma4:31b`, Warp → `antigravity/gemini-4-neon-high` |
| **`DailyCore` Unit Tests** | `swift test --filter PositronTests` | **PASS** (6/6 tests, 0.043s) |
| **`macOS` Native Build & Launch** | `xcodebuild -scheme Daily -configuration Debug -destination 'platform=macOS' build` + launch | **PASS** (`** BUILD SUCCEEDED **`, App Sandbox + `7LZ9ZT2Z5B` signed, PID `63181` running live) |
| **Android Unit Tests & Debug APK** | `./gradlew :core-model:testDebugUnitTest assembleDebug` | **PASS** (22s) |
| **Android Live Devices (`RADAR` & `Trapper`)** | `adb install -r` + `daily://positron` + `logcat` | **PASS** (both `Success`, 0 crashes) |
| **Windows 11 ARM64 (`Winchester` VM)** | `git pull origin main` + `dotnet build -c Debug -p:Platform=ARM64 --no-restore` + MSIX launch | **PASS** (`0 Error(s)`, `10.80s`; `Daily.WinUI` PID `1664`, `SessionId: 1` running cleanly) |

---

## Notes & Deferred Items
- **iOS (`Schmitz`) & Wear OS watches:** Deferred until brought back onto the local network per user confirmation.
- **Next Phase (Phase 4):** Optional Tailscale/WireGuard direct tunnel (`remote_direct_url`) and scheduled `plan`-only **Night Shift** missions with morning briefing.
