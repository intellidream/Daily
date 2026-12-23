# Positron — Cross-Platform UI Overhaul & Feature Parity Polish (2026)

## Overview
This release addresses UI crowding on macOS, closes the functional and configurability gap on iOS relative to Android/macOS, polishes the Windows 11 (WinUI 3) studio layout, and finishes surgical parity polish on Android — while preserving **both Liquid Glass and LCARS UI skins**, **zero Supabase egress increase (`< 0.25 MB/day`)**, **`0.0%` idle CPU**, and **60/120Hz fluidity**.

---

## Summary of Changes

### 1. `DailyCore` (`Services/PositronStore.swift`)
- Added `@Published public var selectedNodeKey: String` (persisted silently via `GroupDefaults` key `positron_selected_node_key_v1`, preserving `AppSettings` backward compatibility) and `selectNode(_:)` to switch between Positron nodes (switching cached projects, providers, and quotas automatically when on Cloud).
- Added `pendingAutoDictate`, `requestAutoDictate()`, and `consumeAutoDictate()` for 1-tap voice launch from the iOS Dashboard card and `daily://positron?voice=1` deep links.
- Added `clearError()` for dismissible error banners.
- Updated `refreshFromCloud()` and `createMission(...)` to honor `selectedNodeKey` before falling back to the first online node.

### 2. macOS UI Overhaul (`MacOS/Daily/Views/Positron/PositronMainView.swift`)
- **Responsive 3-Pane Framing**: Wrapped the workspace in `GeometryReader` with adaptive rail (`232–252pt`) and drawer (`276–304pt`) widths; automatically collapses the right inspector on narrow windows (`< 1080pt`).
- **Hidden-Titlebar Safe Spacing**: Added top inset clearance in the Mission Rail (`34pt` Glass / `12pt` LCARS) and center quota header (`32pt` Glass / `10pt` LCARS) plus bottom composer clearance (`24pt` Glass / `14pt` LCARS) to avoid colliding with window traffic lights and the retracted Floating Glass Capsule.
- **Spacious 3-Row `promptComposer`**: Replaced the overflowing single-row 9-item `HStack` with:
  1. Horizontally scrollable **Target & Engine** Liquid Glass / LCARS pill `Menu`s (Project + `+`, Provider with availability dot, Model, optional staged context badge).
  2. **Mode & Voice** row (Plan | Worktree | Auto segmented pills, Worktree toggle, Follow-Up badge with `×` reset, `RO/EN` locale toggle, and custom on-device `FeedbackVoiceController` Voice pill).
  3. **Prompt Input** row with multi-line field and `⌘↩` Launch/Send button.
- **Mission Rail & Empty Canvas**: Added Node selector `Menu`, Mission Filters (`All` / `Active` / `Approval` with live badge), compact provider badges per mission row, adaptive `LazyVGrid` quick suggestions, and Detected Engines status grid.
- **Syntax-Tinted Diff & Full LCARS Styling**: Added `Refresh Diff` button and line-level `+` / `-` / `@@` tinting inside horizontal+vertical scroll view; applied LCARS styling consistently across approval cards, transcript bubbles, composer, and drawer tabs.
- **100% App Sandbox & Native Signing**: Kept `DEVELOPMENT_TEAM = 7LZ9ZT2Z5B` and `7LZ9ZT2Z5B.group.com.intellidream.daily` unchanged.

### 3. iOS Full Functional & Configurability Parity (`iOS/Daily/Views/Positron/PositronMainView.swift`, `PositronDashboardCard.swift`, `RootView.swift`)
- **Granular Inline Configurability Strip**: Horizontally scrollable pill menus directly on the studio view (matching Android/macOS) for **Node**, **Project** (+ Add/New Project), **Provider** (`Auto · Smart`, `Antigravity`, `Ollama (Local)`, `Claude Code`, `Codex`, `Copilot` with availability dot), **Model** (dynamic per provider), **Mode**, and **Worktree** toggle.
- **In-Studio Sheets**: Added toolbar **Pairing/Settings** sheet (LAN URL + Bearer Token + Save & Test), **Projects** sheet (Create New Git Repo / Add Existing Folder over LAN), and **Worktree Diff Viewer** sheet (changed files + syntax-tinted unified diff + `Merge` / `Discard`).
- **Full Mission Control**: Added pinned **Approval Hero Card** (`Approve`, `Session`, `Deny`), Mission Filters (`All` / `Active` / `Approval`), **Turns** history rendering, live WebSocket streaming overlay (`Thinking` / `Tools` / streaming text over LAN), **1-Tap `Handoff`** menu, **`Stop`** button, **Detected Engines** strip, and **Loreen Veil** masking with temporary eye-peek toggle.
- **Inline Bottom Composer & Voice**: Added docked bottom composer bar on both Compact iPhone and Foldable `SimulaDuo` with `New Mission` / `Follow-Up` toggle, `RO/EN` custom `FeedbackVoiceController` microphone with live audio level bars, and `stagedDraftPrompt` / `autoDictate` consumption.
- **Dashboard Card & Deep Links**: Updated `PositronDashboardCard.swift` with `Prompt` and `Voice` quick-action pills, `N Engines` badge, and Loreen Veil masking; extended `daily://positron` in `RootView.swift` for `?prompt=`, `?context=`, `?provider=`, and `?voice=1`.

### 4. Windows 11 / WinUI 3 Polish (`Models/PositronModels.cs`, `WinUI/Daily.WinUI/`)
- Added `PositronTurnRecord`, `Turns`, and `UseWorktree` to `PositronMissionRecord`.
- Added `UseWorktree`, `SendFollowUpAsync`, and string-based `SubmitApprovalAsync(mission, decision)` (`allow`, `allow_session`, `deny`) to `IPositronService` / `PositronService`.
- **Responsive Non-Clipping Composer**: Replaced fixed-width horizontal `StackPanel` with a 4-column responsive `Grid` (`*`, `1.25*`, `*`, `Auto`) containing `ProviderComboBox`, `ModelComboBox`, `ModeComboBox`, and `WorktreeCheckBox`, plus a `New Mission` / `Follow-Up` status row.
- **Studio Enhancements**: Added `New Mission` button and Mission Filters (`All` / `Active` / `Approval`) in left rail, Loreen Veil peek eye button, Empty Mission Control quick suggestions, `Allow Session` approval button, `Turns` history rendering, and a tabbed right inspector (`Diff & Git` with changed files list + refresh button, and `Engines` listing detected providers & availability).
- **Dashboard Widget**: Added `N Engines` badge and Loreen Veil masking to `PositronWidgetControl`.
- **LCARS Chrome**: Updated `ApplyLcarsChrome()` to style all new controls cleanly.

### 5. Android Parity Polish (`Android/`)
- Added `sendFollowUp` to `PositronRemoteService.kt` and `PositronRepository.kt`.
- Added `useWorktree` state + toggle pill (when mode != `PLAN`), `Allow Session` (`SESSION`) approval button in `ApprovalCard`, `New Mission` / `Follow-Up` composer toggle chip (over LAN with selected mission), Loreen Veil peek eye icon button, and green/gray provider availability dots in the Provider `DropdownMenu`.

---

## Verification
- **DailyCore**: `swift test --filter PositronTests` — 6/6 passed.
- **macOS**: `xcodebuild` Debug build succeeded with native `Apple Development` signing; launched live on `-startTabPositron`.
- **iOS**: `xcodebuild` Debug device build (`generic/platform=iOS`) succeeded with native signing.
- **Android**: `:core-model:testDebugUnitTest assembleDebug` succeeded.
- **WinUI 3**: Verified natively on Parallels Windows 11 ARM64 VM (built & launched via MSIX).

## Egress & Performance Impact
- **Supabase Egress**: Zero increase (all new controls reuse existing cached snapshots and LAN OAP/1 endpoints).
- **Idle CPU**: `0.0%` (WebSocket stream remains strictly scoped to visible, non-terminal selected mission over LAN).
