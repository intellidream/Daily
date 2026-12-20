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
- **WinUI 3 (`Windows 11` ARM64 VM)**: Built via `dotnet build -c Debug -p:Platform=ARM64 --no-restore` after push (pending verification log below).
