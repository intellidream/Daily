# LCARS Phase 2 — Wave B2: Command Deck, Tactile Pickers & PADD Navigation Shell

**Date:** 2026-12-20  
**Scope:** Pillars **5C** (Command Deck & Tactile Pickers) and **5E** (Authentic LCARS Navigation Shell) across `DailyCore`, `iOS`, `macOS`, `Android`, and `WinUI 3`, plus **Wear OS PW5** Release R8 deployment of Wave B1.  
**Egress Impact:** **Zero** (all settings, toggles, and quick-log UI are strictly local-first).  
**Liquid Glass / Orbit Preservation:** Byte-for-byte unchanged when `uiSkin == .liquidGlass` / `AppUiSkin.LiquidGlass`.

## 1. Local-Only Settings Schema & Persistence Fix
- **`DailyCore/Sources/DailyCore/Models/AppSettings.swift`**:
  - Added `lcarsCommandDeckEnabled: Bool = true` and `lcarsDockedRailEnabled: Bool = false` (struct properties, `CodingKeys`, `init(from:)` with backward-compatible defaults).
  - Fixed `encode(to:)` by adding both Wave B2 fields **and** the 5 Wave A audio/panel-code fields that were previously omitted from encoding, ensuring full local persistence across restarts on iOS/macOS.
- **`DailyCore/Tests/DailyCoreTests/LCARSEngineTests.swift`**: Expanded `testAppSettingsBackwardCompatibilityAndRoundTrip` to verify defaults and round-trip encoding of all Wave A + B2 properties.
- **`Android/core-model/.../AppSettings.kt`**: Added `lcarsCommandDeckEnabled = true`, `lcarsDockedRailEnabled = false`, and `ActiveUiSkinCache.commandDeckEnabled` / `dockedRailEnabled`.
- **`Android/core-designsystem/.../LcarsTheme.kt`**: Added reactive `LocalLcarsCommandDeckEnabled` and `LocalLcarsDockedRailEnabled` `CompositionLocal`s provided by `DailyTheme(...)`.
- **`WinUI/Daily.WinUI/Services/SettingsService.cs`**: Added `LcarsCommandDeckEnabled { get; set; } = true`.
- **Settings UI Toggles**: Added `LCARS COMMAND DECK` (all 4 primary apps) and `DOCKED PADD NAV RAIL` (iOS & Android) inside the LCARS-only settings block.

## 2. Pillar 5C — Command Deck & Tactile Pickers
- **iOS (`iOS/Daily/Views/Dashboard/DashboardView.swift`)**: Collapsible `lcarsCommandDeckView` directly beneath `HeaderGreetingView` with solid asymmetric LCARS pills (`+250 ML`, `+1 SMOKE`, `BRIEFING`, `MESH`, `TAGDOS`) reusing local-first `HabitsService` helpers and synthesized sound cues.
- **macOS (`MacOS/Daily/Views/Dashboard/DashboardView.swift`)**: Same `lcarsCommandDeckView` beneath `HeaderGreetingView` (`+250 ML`, `+1 SMOKE`, `BRIEFING`, `MESH` refresh, `TAGDOS`).
- **Android (`Android/app/.../presentation/dashboard/DashboardView.kt`)**: Horizontal scrolling LCARS Command Deck gated by `isLcars && settings.lcarsCommandDeckEnabled`, using `WaterPreset.GLASS`, `SmokePreset.CIGARETTE`, `onBriefingClick`, `onOpenConstellation?.invoke()`, and `onNavigateToTagdos`.
- **WinUI 3 (`WinUI/Daily.WinUI/MainPage.xaml` & `.xaml.cs`)**: Collapsible `LcarsCommandDeckBar` above `WidgetGridView` subscribed to `SkinManager.SkinChanged` and `SettingsService.SettingsChanged`, wired to `IHabitsService.AddLogAsync("water", 250, ...)`, `ShowSmartBriefing(false)`, `NavigateToTab(3)` (TagDoS), and `NavigateToTab(5)` (Habits).
- **Habits Mode Switcher (iOS, macOS, Android `HabitsMainView`)**: Upgraded Bubbles/Smokes picker into asymmetric solid LCARS blocks (`p.primary` / `p.alert` with `p.textOnPill`, uppercase `Antonio`, and `.tab` audio cue).

## 3. Pillar 5E — Authentic LCARS Navigation Shell
- **macOS (`MacOS/Daily/Views/Main/MacOSSidebarView.swift`)**: Prepends 2-digit station codes (`01`..`nn`) in `.lcarsNumeric(size: 11, weight: .bold)` to sidebar rows in LCARS mode.
- **WinUI 3 (`WinUI/Daily.WinUI/Controls/DesktopSidebarView.xaml` & `.xaml.cs`)**: Added `LcarsSidebarTopBar` (3-segment top bar), pure `#000000` background + 2px `palette.Primary` right border, hidden Orbit icon + `DAYONE // <ShortLabel()>` brand header, asymmetric tab corners `(14,3,3,14)`, and 2-digit station code prefixes while saving/restoring original labels cleanly for Liquid Glass.
- **iOS (`iOS/Daily/DesignSystem/FloatingGlassCapsule.swift`)**: Added `dockedPaddRail(p:)` branch when `isLcars && settingsService.settings.lcarsDockedRailEnabled` — flat `#000000` rail with 3pt segmented top rule and equal-width asymmetric blocks featuring station codes, icons, and uppercase labels.
- **Android (`Android/core-designsystem/.../FloatingGlassCapsule.kt`)**: Added `LcarsDockedPaddRail(...)` branch when `isLcars && LocalLcarsDockedRailEnabled.current` with matching geometry, 3dp top segmented rule, and bottom edge accents on inactive segments.

## 4. Verification & Deployment
- **DailyCore Unit Tests**: `swift test --package-path DailyCore --filter LCARSEngineTests` — **6/6 passed** (0.029s).
- **macOS (Canonical DerivedData)**: `xcodebuild -project MacOS/Daily.xcodeproj -scheme Daily -configuration Debug -destination 'platform=macOS' build` — **BUILD SUCCEEDED**; restarted single canonical `Daily.app`.
- **iOS (`Schmitz` — `00008140-000E2C863EFB001C`)**: `xcodebuild` Debug **BUILD SUCCEEDED**; installed & launched `com.intellidream.daily`.
- **Android (`Trapper` & `RADAR`)**: `./Android/gradlew -p Android testDebugUnitTest assembleDebugOptimized` — **BUILD SUCCESSFUL**; installed & cold-launched `com.intellidream.daily.debug/com.intellidream.daily.MainActivity`.
- **Wear OS (`PW5` — mandatory Release R8)**: Installed `/Users/mihai/Source/Daily/WearOS/app/build/outputs/apk/release/app-release.apk` (Wave B1) & cold-launched `com.intellidream.daily.wearos/.presentation.MainActivity` (`Status: ok`, `WaitTime: 3070 ms`).
- **WinUI 3 (`Windows 11` ARM64 VM)**: Built via `dotnet build -c Debug -p:Platform=ARM64 --no-restore` — **`0 Error(s)`** (`1m 40s`).

## 5. Wave B2.1 Refinement — Command Deck & Full LCARS TagDoS Hub
- **Command Deck Preset Alignment (iOS, macOS, Android, WinUI 3)**:
  - Switched hydration quick-log from `250 ml` (`GLASS`) to **`+150 ML`** (`Small Water` / `WaterPreset.SMALL_WATER`, matching the first preset in Bubbles).
  - Removed `BRIEFING` and `MESH` from the Command Deck (already accessible in the header) and replaced them with **`HEALTH`** and **`MONEY`**.
  - Final deck across all 4 primary apps: **`+150 ML`**, **`+1 SMOKE`**, **`HEALTH`**, **`MONEY`**, **`TAGDOS`**.
- **Full LCARS TagDoS Hub (iOS, macOS, Android, WinUI 3)**:
  - **iOS & macOS (`TagdosNotesHubView.swift`, `TagdosActiveMemoView.swift`, `TagdosQuickNotesView.swift`)**: Asymmetric `BACK` pill, `TAGDOS // OPS` title + 3pt `LCARSSegmentedRule`, solid action blocks (`Import`, `Raw/Canvas`), asymmetric stream tabs (`ALL`, `S1..SN`, `+`, `Reorder`, `NOTES`) with `.tab` audio cues, `p.surface` + 5pt left rail overview/canvas/raw cards, `p.surfaceElevated` `SwipeableClusterCard` with LCARS edge hints and `+ TAG` / `ALERT` slots, tactical asymmetric tag pills with solid high-contrast driving tag, LCARS `ACTIVE MEMOS` & `QUICK NOTES` panels (preserving `LoreenVeilText`, drag/drop, gestures, and Positron dispatch unchanged).
  - **Android (`TagdosNotesHubView.kt`, `TagdosActiveMemoView.kt`, `TagdosQuickNotesView.kt`)**: Pure `Color.Black` canvas, matching `TAGDOS // OPS` + 3dp `LcarsSegmentedRule`, asymmetric LCARS tabs & tag pills, `p.surface` / `p.surfaceElevated` cards with left accent rails, and `LcarsSoundEngine` audio cues.
  - **WinUI 3 (`TagdosNotesDetailPage.xaml` & `.xaml.cs`)**: Live `SkinManager.SkinChanged` hook + `ApplyLcarsChrome()` (`LcarsHeaderRule`, `TAGDOS // OPS`, solid action pills, pure `#000000` canvas, `p.Surface`/`p.SurfaceElevated` cards with left rails, asymmetric `(14,3,3,14)` tabs, LCARS tag pills and note cards, clean Liquid Glass restoration).
- **Wave B2.1 Deployment**: Rebuilt and deployed on **macOS** (canonical), **Schmitz**, **Trapper**, **RADAR**, and **WinUI 3 ARM64 VM** (`0 Error(s)`).
