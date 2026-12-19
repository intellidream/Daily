# Orbit · Positron — Phase 2 (Android, Wear OS & Windows 11 WinUI 3)

**Date:** 2026-12-19  
**Branch / Base Commit:** `main` (`625008ca`)  
**Status:** Implemented, Built & Verified (Android `Trapper` & `RADAR`, Wear OS R8 Release APK, Windows 11 ARM64 Native Build)

## Overview

Phase 2 extends **Orbit · Positron** (minimalist Antigravity-style Agentic Coding Studio + Model Quota Cockpit + Voice-to-Code + Human-in-the-Loop Approvals) to **Android** (phone & foldable), **Wear OS**, and **Windows 11 (WinUI 3 ARM64)** with strict wire-contract parity against the live `HAWKEYE` Go Daemon (`OAP/1`) and Lean Supabase Control Plane (`akkfouifxztnfwwiclwg`: `public.positron_nodes`, `public.positron_missions`, `orbit-remote-dispatch`).

### Shared Wire Contract Alignment
Aligned verbatim with `DailyCore/Sources/DailyCore/Models/PositronModels.swift`:
- Mission status wire value: `"awaiting_approval"` (with `pending_approval_json`).
- Approval decision payload: `{ request_id, decision: "allow" | "allow_session" | "deny", option_id? }`.
- Quota refresh endpoint: `GET /v1/quotas?refresh=true` (`providers[].groups[].buckets[]`).
- Worktree lifecycle endpoints: `POST /v1/missions/{id}/worktree/merge` & `/discard`.
- Remote wake dispatch: `POST /functions/v1/orbit-remote-dispatch` with `action: "positron_wake_node"`.

---

## Platform Deliverables

### 1. Android (`Android/`)
- **Models & Settings (`core-model`):**
  - `PositronModels.kt` (`@Serializable` DTOs matching OAP/1 + Supabase Control Plane) + unit tests (`PositronModelsTest.kt`).
  - `AppSettings.kt`: added backward-compatible `positronEnabled`, `positronDaemonUrl`, `positronDaemonToken`, `positronDefaultModel`, `positronDefaultMode`, `positronDefaultNodeKey`.
  - `DashboardWidgetType.Positron` added to `defaultLayout` (auto-backfilled via `ensureCanonicalWidgets()`).
- **Navigation (`core-designsystem`):**
  - Added `NavigationTab.Positron` (`Icons.Filled.Terminal`) to `FloatingGlassCapsule.kt`.
- **Dual-Transport Network (`core-network`):**
  - `PositronRemoteService.kt`: Lean Supabase Control Plane + Direct LAN `OAP/1` HTTP/WebSocket (`openMissionStream` returns a clean close handle `() -> Unit` so `:app` avoids direct `okhttp3` dependency).
- **Repository, Studio UI & Dashboard Card (`app`):**
  - `PositronRepository.kt`: `< 1 ms` `SharedPreferences` instant cache (`positron_cache_v1`), 15s TTL guard, LAN-first with seamless cloud fallback.
  - `PositronMainView.kt`: Adaptive compact phone + unfolded **Galaxy Z Fold 8 (`RADAR`)** dual-pane studio, Quota Cockpit bars (`Gemini 5h`, `Gemini 7d`, `3P 5h`), pending approval hero card, Project Manager & Daemon Pairing dialogs, and **custom RO/EN voice microphone reusing `FeedbackVoiceController.kt`** (0 bytes audio by default).
  - `PositronDashboardCard.kt`: `Small`, `Wide`, `Tall`, `Large` card with online node badge, Gemini 5h/7d gauges, approval indicator, and quick `Prompt` / `Voice` pills.
  - `SettingsScreen.kt`: Positron Coding Studio settings card (enable toggle, LAN URL, token, `Save & Test`, `Open Studio`).
  - `OrbitFirebaseMessagingService.kt` & `AndroidManifest.xml`: actionable high-priority `positron_approval_needed` notifications (`Approve` / `Deny` via `OrbitPositronApprovalReceiver` with `goAsync()`) and `positron_mission_done`.
  - Deep links in `MainActivity.kt`: `daily://positron` (with `?voice=1` auto-dictate) and `daily://positron/pair?host=...&port=...&token=...`.

### 2. Wear OS (`WearOS/`)
- **Zero-Egress Repository (`WatchPositronRepository.kt`):**
  - Zero background WebSockets and zero polling loops; `< 1 ms` `SharedPreferences` cache (`wear_positron_cache_v1`); 30s TTL guard on passive refreshes.
  - Direct PostgREST read (`positron_nodes`, `positron_missions`), voice dispatch insert + `orbit-remote-dispatch` wake push, and approval patch actions.
- **Rotary-Fluid Screen (`PositronScreen.kt`):**
  - `ScalingLazyColumn` with `@Immutable` models and `remember(...)`-memoized derivations.
  - `Voice Prompt` chip (`maxLines = 1, softWrap = false`) launching `RecognizerIntent.ACTION_RECOGNIZE_SPEECH` → 1-tap Confirm card (editable project cycle chip + `Send` / `Cancel`).
  - Pending Approval card (`Approve` / `Deny` single-line chips), Gemini `5h` / `7d` mini-bars, last 3 missions, manual `Refresh`.
- **Pager & Notifications:**
  - `DailyWearApp.kt`: `pageCount = { 9 }` — indices `0..6` preserved untouched (complications `1=Bubbles`, `2=Smokes`, `6=Constellation`); Positron at **`7`**, About at **`8`**.
  - `DashboardScreen.kt`: zero-egress **POSITRON** cockpit card reading cache only and navigating to page `7`.
  - `WearFirebaseMessagingService.kt` + `WearPositronApprovalReceiver` + `proguard-rules.pro` keep rules for R8 Release.

### 3. Windows 11 (`Models/` & `WinUI/Daily.WinUI/`)
- **Shared Models & Settings:**
  - `Models/PositronModels.cs` (auto-linked via `Daily.WinUI.csproj`).
  - `SettingsService.cs`: added `PositronEnabled`, `PositronDaemonUrl`, `PositronDaemonToken`, `PositronDefaultModel`, `PositronDefaultMode`, `PositronDefaultNodeKey`.
- **Dual-Transport Service (`IPositronService` / `PositronService`):**
  - Local disk cache (`%LOCALAPPDATA%\Daily.WinUI\positron_cache.json`).
  - Local/LAN `OAP/1` HTTP + `ClientWebSocket` stream (with automatic in-memory Supabase JWT forward to `/v1/cloud/session`).
  - Lean Supabase PostgREST fallback (`Secrets.SupabaseKey` + `App.SupabaseClient.Auth.CurrentSession.AccessToken`).
  - Optional local daemon launcher (`positron-daemon.exe` / `positron-daemon-win-arm64.exe`).
- **Studio Page, Dashboard Widget & Shell:**
  - `PositronDetailPage.xaml(.cs)`: 3-column Fluent/Mica studio (Node/Project/Missions rail, Quota Strip + Approval Banner + Transcript + Composer with `Ctrl+Enter` and `Win+H` dictation hint, collapsible Worktree Diff drawer with `Merge`/`Discard`).
  - `PositronWidgetControl.xaml(.cs)`: Dashboard card wired through `WidgetTemplateSelector`, `MainPage.xaml(.cs)`, and `WinUIWidgetService` backfill.
  - Navigation Tab **`11`** (`Ctrl+Shift+P` accelerator, preserving `Ctrl+0` for Prism!) in `MainWindow.xaml(.cs)`, `DesktopSidebarView.xaml(.cs)`, `FloatingGlassCapsule.xaml(.cs)`, `App.xaml.cs` (`daily://positron` + `daily://positron/pair`), and `FeaturesPage.xaml(.cs)`.

---

## Verification Matrix

| Target | Command / Method | Result |
| :--- | :--- | :--- |
| **Android Unit Tests & Debug APK** | `./gradlew :core-model:testDebugUnitTest assembleDebug` | **PASS** (55s, `app-debug.apk` `34M`) |
| **Samsung Galaxy Z Fold 8 (`RADAR`)** | `adb -s adb-R3GL70B1LGP-HLPtmw._adb-tls-connect._tcp install -r` + `daily://positron` | **PASS** (`Success`, zero crashes in `logcat`; screen locked during UI dump) |
| **Google Pixel 9 Pro (`Trapper`)** | `adb -s adb-48231FDAP0011V-Ma9KPE._adb-tls-connect._tcp install -r` + `daily://positron` | **PASS** (`Success`, zero crashes in `logcat`) |
| **Wear OS Release (R8 + Resource Shrinking)** | `cd WearOS && ./gradlew assembleRelease` | **PASS** (1m 3s, `lintVitalRelease` clean, `app-release.apk` `9.7M`; ready for physical watch install) |
| **Windows 11 ARM64 (`Winchester` VM)** | `git pull origin main` + `dotnet build -c Debug -p:Platform=ARM64` | **PASS** (`0 Error(s)`, 1m 39s) |
| **Windows 11 Runtime Check** | MSIX launch via `explorer.exe shell:AppsFolder\5E79C9CD-7CAD-4C34-8223-D6A8F1E74763_1z32rh13vfry6!App` | **PASS** (PID `19148`, `SessionId: 1`, zero crashes in Event Log; `InstallLocation` matches fresh ARM64 output) |

---

## Notes & Deferred Items
- **iOS (`Schmitz`):** Re-deploy of Phase 1 commit `a6eeecac` deferred until device rejoins local network per user instruction.
- **Physical Wear OS watches:** No watch connected via `adb` during build; mandatory R8 Release APK (`WearOS/app/build/outputs/apk/release/app-release.apk`) is verified and ready.
- **Next Phase (Phase 3):** Multi-provider adapters (`copilot`, `claude`, `codex`, `ollama`), Orbit deep bridges, and custom desktop/mobile voice UX refinements.
