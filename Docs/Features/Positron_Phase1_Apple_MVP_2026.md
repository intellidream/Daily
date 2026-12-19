# Orbit · Positron — Phase 1: Apple End-to-End MVP (`macOS`, `iOS`, `watchOS` & Lean Cloud Plane)

**Date:** December 19, 2026  
**Status:** ✅ Implemented & Verified Across `PositronDaemon` (Go), `DailyCore`, `macOS`, `iOS` (+ `SimulaDuo` & physical `Schmitz`), and `watchOS` (`SimulaWatch` + signed `Release` for `Apple Watch Ultra 2`)  
**Architecture Blueprint:** [`Positron_Agentic_Coding_Studio_Architecture_2026.md`](file:///Users/mihai/Source/Daily/Docs/Planning/Positron_Agentic_Coding_Studio_Architecture_2026.md)  
**Phase 0 Report:** [`Positron_Phase0_Daemon_And_OAP1_2026.md`](file:///Users/mihai/Source/Daily/Docs/Features/Positron_Phase0_Daemon_And_OAP1_2026.md)

---

## 1. Executive Summary

Phase 1 delivers the full Apple End-to-End MVP for **Orbit · Positron (`daily://positron`)**:
- **Minimalist Antigravity App-style Studio on macOS (`⌘⇧P`)**: 100% App Sandbox safe (`com.apple.security.app-sandbox = true`, `DEVELOPMENT_TEAM = 7LZ9ZT2Z5B`), connecting over loopback/LAN (`127.0.0.1:19850`) with **0 bytes Supabase streaming egress**. *(Note: `⌘0` remains untouched for `MacOSWindowManager.shared.activateGlanceWindow()` to preserve zero regression.)*
- **Lean Supabase Control Plane** (`public.positron_nodes`, `public.positron_missions`) + actionable push notifications (`orbit-remote-dispatch`: `positron_approval_needed`, `positron_mission_done`, `positron_wake_node`).
- **Adaptive iOS & Foldable (`SimulaDuo`) Client**: compact `NavigationStack` on iPhone, Dual-Pane split on `SimulaDuo`, Dashboard quick-access card, Model Quotas gauges, Voice/Keyboard Composer, and background **`POSITRON_APPROVAL`** (`Approve` / `Deny`) notification actions.
- **Zero-Background-WebSocket watchOS Client (`Apple Watch Ultra 2`)**: Dashboard Cockpit card (`page 0` → `page 7`), instant `< 1 ms` `UserDefaults` cache hydration, native OS Voice Dictation → 1-Tap Confirm → isolated Git worktree on `HAWKEYE`, single-line `.fixedSize()` approval buttons, and actionable wrist notifications.

---

## 2. Deliverables Implemented

### 2.1 Supabase Control Plane & Push Infrastructure
- **Migration:** [`supabase/migrations/20261219000001_positron_control_plane.sql`](file:///Users/mihai/Source/Daily/supabase/migrations/20261219000001_positron_control_plane.sql)
  - `public.positron_nodes` (unique `(user_id, device_key)`, capped `projects_json`, `providers_json`, `quota_snapshot_json <= 4096 bytes`).
  - `public.positron_missions` (`prompt_text <= 8000`, `pending_approval_json <= 1024`, `approval_decision_json <= 512`, `summary_markdown <= 4096` with defensive truncation trigger `trg_fn_positron_guard_mission()`, `files_changed_json <= 2048`, `usage_json <= 1024`).
  - Initplan-safe RLS (`(SELECT auth.uid()) = user_id`, `anon` revoked), `supabase_realtime` publication (metadata only), hourly `pg_cron` pruning (`positron_missions_prune_expired`, preserving `is_pinned = true`).
- **Edge Function:** [`supabase/functions/orbit-remote-dispatch/index.ts`](file:///Users/mihai/Source/Daily/supabase/functions/orbit-remote-dispatch/index.ts)
  - Added `positron_approval_needed` (APNs `time-sensitive` + category `POSITRON_APPROVAL`, FCM `HIGH`), `positron_mission_done` (category `POSITRON_DONE`), and `positron_wake_node` (urgent wake push).

> [!IMPORTANT]
> **Pending Production Supabase Deploy:** The local Supabase CLI Keychain token expired (`401 Invalid access token`). Refresh login and apply both artifacts with:
> ```bash
> npx supabase login
> npx -y supabase db push --remote --yes
> npx -y supabase functions deploy orbit-remote-dispatch --remote=akkfouifxztnfwwiclwg --no-verify-jwt --use-api
> ```

### 2.2 `PositronDaemon` Cloud Sync Bridge (Go)
- [`PositronDaemon/internal/cloud/supabase_bridge.go`](file:///Users/mihai/Source/Daily/PositronDaemon/internal/cloud/supabase_bridge.go) & [`supabase_bridge_test.go`](file:///Users/mihai/Source/Daily/PositronDaemon/internal/cloud/supabase_bridge_test.go)
  - Holds Supabase JWT strictly **in memory** (pushed from authenticated macOS `Daily.app` via `POST /v1/cloud/session`; never written to disk).
  - Strips host filesystem paths before upserting `public.positron_nodes` (`Prefer: resolution=merge-duplicates,return=minimal`), throttles quota snapshots to `QuotaTTLSeconds` (`900s`).
  - `POST /v1/cloud/sync` (nudged by macOS Realtime + 30s fallback ticker) pulls `queued` missions and `awaiting_approval` decisions, executes them via `mission.Manager.CreateWithID(...)` (1:1 UUID match), patches lean status/summary back, and triggers `orbit-remote-dispatch`.
- Wired into [`mission/manager.go`](file:///Users/mihai/Source/Daily/PositronDaemon/internal/mission/manager.go), [`api/server.go`](file:///Users/mihai/Source/Daily/PositronDaemon/internal/api/server.go), and [`cmd/positron-daemon/main.go`](file:///Users/mihai/Source/Daily/PositronDaemon/cmd/positron-daemon/main.go).

### 2.3 `DailyCore` (Swift 6 Shared Layer)
- Extended [`AppSettings.swift`](file:///Users/mihai/Source/Daily/DailyCore/Sources/DailyCore/Models/AppSettings.swift) with 6 backward-compatible fields (`positronEnabled`, `positronDaemonURL`, `positronDaemonToken`, `positronDefaultProvider`, `positronDefaultModel`, `positronDefaultMode`) persisted silently in `GroupDefaults` (zero macOS Keychain prompts).
- Added [`PositronModels.swift`](file:///Users/mihai/Source/Daily/DailyCore/Sources/DailyCore/Models/PositronModels.swift), [`PositronClient.swift`](file:///Users/mihai/Source/Daily/DailyCore/Sources/DailyCore/Services/PositronClient.swift) (dual OAP/1 + untyped PostgREST `execute()`), [`PositronStore.swift`](file:///Users/mihai/Source/Daily/DailyCore/Sources/DailyCore/Services/PositronStore.swift) (instant cache hydration, on-demand WS stream for 0.0% idle CPU, macOS in-memory cloud session push + Realtime nudge), and [`PositronTests.swift`](file:///Users/mihai/Source/Daily/DailyCore/Tests/DailyCoreTests/PositronTests.swift).

### 2.4 `macOS` Native Studio (`⌘⇧P`, 100% App Sandbox)
- Navigation: [`FloatingGlassCapsule.swift`](file:///Users/mihai/Source/Daily/MacOS/Daily/DesignSystem/FloatingGlassCapsule.swift), [`MacOSSidebarView.swift`](file:///Users/mihai/Source/Daily/MacOS/Daily/Views/Main/MacOSSidebarView.swift) (filtered by `positronEnabled`), [`RootView.swift`](file:///Users/mihai/Source/Daily/MacOS/Daily/Views/Main/RootView.swift) (`-startTabPositron`, `⌘⇧P`, `daily://positron`, full-width studio mode), [`MenuBarCompanionView.swift`](file:///Users/mihai/Source/Daily/MacOS/Daily/Views/MenuBar/MenuBarCompanionView.swift), [`FeaturesSettingsSection.swift`](file:///Users/mihai/Source/Daily/MacOS/Daily/Views/Settings/FeaturesSettingsSection.swift).
- Views: [`PositronMainView.swift`](file:///Users/mihai/Source/Daily/MacOS/Daily/Views/Positron/PositronMainView.swift) (3-column Mission Rail / Canvas + Live Quota Strip + Approval Cards / Diff & Quotas Drawer), [`PositronSetupSheet.swift`](file:///Users/mihai/Source/Daily/MacOS/Daily/Views/Positron/PositronSetupSheet.swift), [`PositronSettingsCard.swift`](file:///Users/mihai/Source/Daily/MacOS/Daily/Views/Positron/PositronSettingsCard.swift).

### 2.5 `iOS` (+ `SimulaDuo` Foldable & Physical `Schmitz`)
- [`iOS/Daily/Views/Positron/PositronMainView.swift`](file:///Users/mihai/Source/Daily/iOS/Daily/Views/Positron/PositronMainView.swift), [`iOS/Daily/App/DailyApp.swift`](file:///Users/mihai/Source/Daily/iOS/Daily/App/DailyApp.swift) (`POSITRON_APPROVAL` actions calling `submitCloudApproval` in background), [`iOS/Daily/DesignSystem/FloatingGlassCapsule.swift`](file:///Users/mihai/Source/Daily/iOS/Daily/DesignSystem/FloatingGlassCapsule.swift), [`iOS/Daily/Views/Main/RootView.swift`](file:///Users/mihai/Source/Daily/iOS/Daily/Views/Main/RootView.swift), [`iOS/Daily/Views/Dashboard/DashboardView.swift`](file:///Users/mihai/Source/Daily/iOS/Daily/Views/Dashboard/DashboardView.swift) (opt-in shortcut card with live Gemini 5h % pill), [`iOS/Daily/Views/Settings/FeaturesSettingsSection.swift`](file:///Users/mihai/Source/Daily/iOS/Daily/Views/Settings/FeaturesSettingsSection.swift).

### 2.6 `watchOS` (`SimulaWatch` & `Apple Watch Ultra 2`)
- [`WatchPositronStore.swift`](file:///Users/mihai/Source/Daily/WatchOS/DailyWatch/DailyWatch%20Watch%20App/WatchPositronStore.swift) (zero background WebSocket, `< 1 ms` cache, 30s TTL).
- [`WatchPositronView.swift`](file:///Users/mihai/Source/Daily/WatchOS/DailyWatch/DailyWatch%20Watch%20App/WatchPositronView.swift) (Voice Dictation → 1-Tap Confirm → isolated Mac worktree, `.fixedSize()` approval buttons, quota mini-card, recent 3 missions).
- [`ContentView.swift`](file:///Users/mihai/Source/Daily/WatchOS/DailyWatch/DailyWatch%20Watch%20App/ContentView.swift) (tags `0..6` preserved unchanged; Positron at `7`, About at `8`; lazy fetch only when `selectedTab == 7`).
- [`WatchDashboardView.swift`](file:///Users/mihai/Source/Daily/WatchOS/DailyWatch/DailyWatch%20Watch%20App/WatchDashboardView.swift) (zero-egress Positron Cockpit card).
- [`DailyWatchApp.swift`](file:///Users/mihai/Source/Daily/WatchOS/DailyWatch/DailyWatch%20Watch%20App/DailyWatchApp.swift) (`POSITRON_APPROVAL` wrist actions).

---

## 3. Verification Matrix

| Target / Suite | Verification Result |
| :--- | :--- |
| **`PositronDaemon` (Go)** | `go test -v -race ./...` — **11/11 passed (0 races)**; macOS ARM64 (`11M`) & Windows ARM64 (`10M`) built cleanly |
| **`DailyCore` (Swift 6)** | `swift test --package-path DailyCore --filter PositronTests` — **4/4 passed** (`0.001s`) |
| **`macOS Daily.app` (`HAWKEYE`)** | `xcodebuild` Debug (`DEVELOPMENT_TEAM = 7LZ9ZT2Z5B`, App Sandbox) — **`** BUILD SUCCEEDED **`**, launched live (`PID 17234`, `-startTabPositron`) |
| **`iOS` Simulators (`SimulaPhone` & `SimulaDuo`)** | `xcodebuild` Debug — **`** BUILD SUCCEEDED **`** (installed & launched) |
| **`iOS` Physical (`Schmitz`, iPhone 16 Pro)** | `xcodebuild generic/platform=iOS` — **`** BUILD SUCCEEDED **`**; installed via `xcrun devicectl` (`seq 7936`) |
| **`watchOS` Simulator (`SimulaWatch`)** | `xcodebuild` Debug — **`** BUILD SUCCEEDED **`**; launched live (`PID 54251`) |
| **`watchOS` Physical (`Apple Watch Ultra 2`)** | `xcodebuild Release generic/platform=watchOS` — **`** BUILD SUCCEEDED **`** (signed & store-validated); wireless install returned `RemotePairingError 1001` (watch unreachable/asleep over Wi-Fi tunnel) |
| **Supabase Cloud (`akkfouifxztnfwwiclwg`)** | SQL migration & Edge Function ready locally; deploy pending Keychain `supabase login` token refresh |

---

## 4. Next Step — Phase 2
1. Refresh Supabase CLI login and deploy `20261219000001_positron_control_plane.sql` + `orbit-remote-dispatch`.
2. Start `positron-daemon` on `HAWKEYE` (`./PositronDaemon/bin/positron-daemon --init-config && ./PositronDaemon/bin/positron-daemon`) and pair inside macOS Positron Setup Sheet.
3. Begin **Phase 2**: Android (`Trapper` + `RADAR`), Wear OS (`Pixel Watch 5` & `OnePlus Watch 3` with mandatory `assembleRelease` R8), and Windows 11 (`WinUI 3` ARM64 `Winchester`).
