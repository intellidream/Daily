# Alternative LCARS UI Skin + Chrome Shell Engine (iOS & macOS — Phase 1A)

> **Date:** December 2026  
> **Scope:** `DailyCore` (shared engine), `iOS` (iPhone + iPhone Duo Foldable), `MacOS` (Desktop App + MenuBarExtra Glance + Secondary AppKit Windows)  
> **Status:** Implemented, Built, Signed & Visually Verified

---

## 1. Overview

Phase 1A introduces a unified, **100% local-only** Star Trek **LCARS**-inspired alternative UI engine and chrome shell alongside the default **Liquid Glass** experience — with **zero business logic / ViewModel / navigation flow changes**, **zero Supabase Egress impact**, **zero view-identity teardown on live skin switches**, and a **net GPU / OLED battery improvement**.

### Supported Interface Skins (Single Engine)
| Preset | Enum Raw Value | Aesthetic & Palette |
| :--- | :--- | :--- |
| **Liquid Glass** *(default)* | `liquidGlass` | Existing translucent acrylic & ambient glass preserved byte-for-byte |
| **LCARS Classic (TNG)** | `lcarsClassic` | Warm amber (`#FF9900`), peach (`#FFCC99`), lavender (`#CC99CC`), periwinkle (`#9999FF`), ice blue (`#99CCFF`), alert (`#CC4444`) on pure OLED `#000000` |
| **LCARS Modern (Picard)** | `lcarsPicard` | High-contrast Starfleet cyan (`#55CCFF`), warm gold (`#F5A623`), cobalt (`#4F8BFF`), tactical slate-blue (`#7CA6D8`), sky (`#88E0FF`), crimson (`#FF3B30`) on pure OLED `#000000` |

---

## 2. Shared `DailyCore` Architecture

- **`DailyCore/Sources/DailyCore/Models/AppSettings.swift`**
  - Added `AppUISkin` (`liquidGlass`, `lcarsClassic`, `lcarsPicard`) with `isLcars`, `displayName`, `subtitle`, `shortTag`.
  - Added `uiSkin: AppUISkin = .liquidGlass` and `lcarsSoundEffectsEnabled: Bool = false` to `AppSettings` with backward-compatible `decodeIfPresent` defaults.
  - Added lock-protected `ActiveUISkinCache` so `ThemeColors` computed properties resolve skin-aware colors safely under Swift 6 strict concurrency.
- **`DailyCore/Sources/DailyCore/Services/SettingsService.swift`**
  - Synchronizes `ActiveUISkinCache.current` synchronously inside `init`, `update(_:)`, and `resetToDefaults()`.
- **`DailyCore/Sources/DailyCore/Models/LCARSPalette.swift`**
  - Single semantic palette struct (`LCARSPalette`) holding both `.classic` (TNG) and `.picard` (Modern) presets, color-cycling helpers (`pillColor(forIndex:)`), and 3-color swatch previews.
  - Added `LCARSStardate` deterministic Starfleet stardate formatter (`SD %.1f`).
- **`DailyCore/Sources/DailyCore/Resources/Fonts/Antonio-Regular.ttf` & `Services/LCARSFontRegistry.swift`**
  - Bundled official SIL OFL **Antonio** variable TrueType font (72 KB) exposing `Antonio-Thin`, `Antonio-Light`, `Antonio-Regular`, `Antonio-SemiBold`, and `Antonio-Bold`.
  - Registered once per process via `CTFontManagerRegisterFontsForURL(..., .process, ...)` inside `DailyCore` `Bundle.module` (mirroring `LoreenFontRegistry` — zero `Info.plist` edits, works seamlessly in iOS, macOS App Sandbox, and WidgetKit).
  - Exposes `Font.lcars(size:weight:)`, `Font.lcarsNumeric(size:weight:)` (tabular digits), and `postScriptName(for:)` for accurate marquee width measurements.
- **`DailyCore/Sources/DailyCore/Services/LCARSSoundEngine.swift`**
  - Pure-Swift synthesized 16-bit mono 44.1 kHz PCM WAV chirp engine (`tap`, `confirm`, `back`, `engage`, `alert`) with 5ms raised-cosine (Hann) fade-in/out ramps to eliminate clicks/pops.
  - Zero external audio assets, zero copyright risk, zero network calls.
  - 3-slot `AVAudioPlayer` pool; on iOS configures `AVAudioSession` with `.ambient` + `.mixWithOthers` so chirps respect the hardware mute switch and never interrupt background music/podcasts.
  - Default **OFF** (`lcarsSoundEffectsEnabled = false`); gated on `uiSkin.isLcars && lcarsSoundEffectsEnabled` unless `forcePreview: true` (used by **TEST CHIRP** in Settings).
- **`DailyCore/Sources/DailyCore/Views/LCARSPrimitives.swift`**
  - `EnvironmentValues.dailyUISkin` & `EnvironmentValues.lcarsPalette`.
  - Pure vector `LCARSElbowShape` (4 corners), `LCARSSegmentedRule` (horizontal blocks with `#000000` gaps), and `LCARSPillButtonStyle`. Zero blurs, zero shadows, zero offscreen rasterization.
- **`DailyCore/Tests/DailyCoreTests/LCARSEngineTests.swift`**
  - 6 unit tests covering `AppSettings` legacy decoding/round-trip, palette distinctness & OLED `#000000`, WAV RIFF/WAVE header & sample synthesis, stardate determinism, `Antonio` CoreText registration, and `ActiveUISkinCache` thread safety.

---

## 3. Platform Implementations (`iOS` & `MacOS`)

### Zero-Regressions & Strict Invariants
1. **Zero Supabase Egress:** `uiSkin` and `lcarsSoundEffectsEnabled` live strictly in local `GroupDefaults` (`dayone_app_settings`). No Supabase table, RPC, Realtime subscription, or sync loop is touched.
2. **Zero View Identity Destruction:** No `if isLcars { LCARSRoot() } else { GlassRoot() }` branching and no `.id(uiSkin)` above `RootView`. Live skin switches preserve Prism `WKWebView` tabs, Cosmos 9DOF sensors, scroll positions, and active `.task`s.
3. **Dashboard `.equatable()` Fix (All 20 Cards):** All 10 `*DashboardCard.swift` views on `iOS` and all 10 on `MacOS` capture `private let uiSkin: AppUISkin = ActiveUISkinCache.current` and compare `lhs.uiSkin == rhs.uiSkin` inside `static func ==` so switching skins updates every card immediately.
4. **Protected Special Modes & Readability:**
   - Condensed `Antonio` typography + uppercase styling is restricted to chrome, headers, pill buttons, navigation, and KPI/telemetry tags — never forced onto long-form reading paragraphs (`News`/`ArticleWebView`, `TagDoS` notes, `SmartLedger`, `Positron` code).
   - `LoreenVeilText` privacy script font and Cosmos Night Vision red mode remain protected.

### `iOS` Surfaces Updated
- `App/DailyApp.swift` (registers `LCARSFontRegistry`, forces `.dark` when LCARS active, injects `dailyUISkin`).
- `DesignSystem/ThemeColors.swift` (skin-aware computed `static var`s; byte-for-byte Liquid Glass preserved when inactive).
- `DesignSystem/LiquidGlassBackground.swift` (pure OLED `#000000` canvas, zero gradients/screen-blend).
- `DesignSystem/GlassCard.swift` (asymmetric `UnevenRoundedRectangle` panel with `5pt` dual-color left LCARS spine, zero blur, zero shadow).
- `DesignSystem/GlassButton.swift` (flat LCARS capsule pills + chirp sound feedback).
- `DesignSystem/FloatingGlassCapsule.swift` (segmented LCARS bottom command bar with end-caps, per-tab color coding, preserved `DragGesture` scrub/flick).
- `Views/Feedback/QuickFeedbackFloatingOrb.swift` (solid LCARS tertiary pill cap).
- `Views/Dashboard/HeaderGreetingView.swift` (sweeping top-left `LCARSElbowShape`, `LCARSSegmentedRule` + `SD ...`, high-contrast color-coded action pills).
- `Views/Main/RootView.swift` & `Views/Foldable/FoldableDragHandle.swift` (`4pt` vertical segmented LCARS hinge conduit on `iPhone Duo` dual-pane, LCARS Cosmos overlay & drag handle).
- `DesignSystem/AutoScrollingText.swift` (optional `fontName` for accurate custom font marquee width).
- `Views/News/ArticleWebView.swift` (OLED `#000000` LCARS Reader HTML CSS preserving readable body copy).
- `Views/Settings/AppearanceSettingsSection.swift` (3-preset **Interface Skin** visual swatch selector, `LCARS OLED BLACK MODE ACTIVE` badge, **LCARS Sound Effects (Chirp)** toggle + **TEST CHIRP** button).

### `MacOS` Surfaces Updated
- Mirrors all `iOS` DesignSystem, `HeaderGreetingView` (preserving Quick Sync button), `AppearanceSettingsSection`, `AutoScrollingText`, `ArticleWebView`, and 10 Dashboard card updates.
- `App/DailyMacOSApp.swift` (injects `dailyUISkin` into `main`, `glance`, `cosmos`, and `MenuBarExtra`).
- `DesignSystem/MacOSWindowAccessor.swift` (sets `window.backgroundColor = .black` when LCARS active).
- `DesignSystem/DailyThemedWindowHost.swift` (new reactive wrapper used by all 4 AppKit secondary window managers: `PrismWindowManager`, `OrbitLensWindowManager`, `ArticleWindowManager`, `OrbitMultiCamWindowController`).
- `Views/Main/MacOSSidebarView.swift` (Starfleet bridge console left rail with top-left sweeping elbow, traffic-light clearance, color-coded left-rail pill blocks, `⌘1–9` monospace badges, LCARS Feedback Hub & footer blocks).
- `Views/Main/RootView.swift` (compact `lcarsTopTelemetryBar` with `248pt` traffic-light/toolbar safe zone when sidebar collapsed, `3pt` dual-pane LCARS vertical conduit, LCARS retracted nav bubble, sound triggers on `switchTab`/`toggleDualPane`).
- `Views/MenuBar/MenuBarCompanionView.swift` (LCARS PADD header strip + `FULL APP` pill inside Glance popover).

---

## 4. Verification Summary

- **`DailyCore` Unit Tests:** `LCARSEngineTests` **6/6 passed** (`0.012s`). Full `swift test`: 90/94 passed (4 pre-existing failures in `DashboardLayoutTests.swift`, which still asserts 7 default widgets prior to `prism`/`positron`).
- **`iOS` Build & Simulators:** `xcodebuild` succeeded (`Daily`, `DailyWidgets`, `DailyShare`). Installed & visually verified via screenshots on:
  - **SimulaPhone** (`Liquid Glass` baseline, `LCARS Modern / Picard` Dashboard & Settings Appearance section).
  - **SimulaDuo** (`LCARS Classic / TNG` unfolded dual-pane with elbow header, segmented command bar, vertical hinge conduit, and asymmetric Dashboard cards).
- **`MacOS` Native Build & Signing:** `xcodebuild` succeeded with native `Apple Development: MIHAI IONESCU (46P99RQF56)` signing (`TeamIdentifier=7LZ9ZT2Z5B`), validated `DailyWidgetsExtension.appex`, launched and verified stably on host Mac with zero regressions to Liquid Glass or Loreen Veil.

---

## 5. Next Phases (Roadmap)
- **Phase 1B (Remaining 4 Platforms):** Port the exact `LCARSPalette` + `Antonio` + shell tokens to **Android** (`core-designsystem` + `drawWithCache` + `compose-stability.conf`), **WinUI 3** (`Themes/LcarsTheme.xaml` + `SkinManager` + `settings.json` local storage), **watchOS** (*Micro-LCARS* top strip + left card spine), and **Wear OS** (*Radial LCARS* concentric bezel collar + memoized `@Immutable` tokens).
- **Phase 2 (Deep Surface Parity):** Migrate remaining inline dark-navy card fills in hubs without `GlassCard` (`TagDoS`, `Prism`, `Constellation`, `DailyFoldableCompanionPane`) plus optional `WidgetKit` / `Glance` / `Daily.WidgetsHost` LCARS styles.

---

## 6. Post-Deployment Polish (Logout Contrast & 7-Cue Sound Engine Across All 6 Apps)
- **Logout / Destructive Button Contrast Fix:**
  - `iOS` & `macOS` (`AccountSettingsSection.swift`): Observe `SettingsService.shared` and render `textOnPill` (`.black`) on the solid LCARS `.alert` capsule (`Sign Out`), preserving original colors in Liquid Glass.
  - `Android` (`GlassButton.kt`, `SettingsScreen.kt`): Added `isDestructive: Boolean = false` parameter filling solid `palette.alert` with `palette.textOnPill` (`.black`) in LCARS mode.
- **Complete 7-Cue Synthesized LCARS Console Audio (`tap`, `tab`, `confirm`, `back`, `engage`, `scan`, `alert`):**
  - Standardized 44.1 kHz 16-bit mono PCM vocabulary (15ms DAC lead-in, 6ms raised-cosine Hann fades, warm sine + 14% 2nd harmonic, **70ms debounce**, polyphonic non-cutting playback):
    - `DailyCore`: 2-voice round-robin `AVAudioPlayer` pool; pre-warmed at launch (`DailyApp`, `DailyMacOSApp`); wired into `HabitsService` (`logWater`/`logSmoke`/`deleteLog`), `TagdosStore` (`togglePillCompletion`/`addPill`/`togglePinQuickNote`/`deleteStream`/`deleteQuickNote`), `FloatingGlassCapsule`, `MacOSSidebarView`, both `RootView`s, and `DataSyncSettingsSection`. `LCARSEngineTests` **6/6 passed**.
    - `Android`: 4-stream `SoundPool` preloaded into `cacheDir/lcars_sfx` (`DailyApp.onCreate`) with `AudioTrack` fallback; wired into `MainActivity`, `FloatingGlassCapsule`, and `SettingsScreen` (7-cue preview bar).
    - `WinUI 3`: 7-cue `LcarsSoundEngine` (`PlaySoundW`) wired into `MainWindow` and `AppearanceSettingsPage` (cue preview bar).
    - `watchOS`: `WatchLCARSSoundEngine` (synthesized WAV `AVAudioPlayer` paired with `WKHapticType`) wired into `ContentView`, `WatchDashboardView`, and `AboutView` (+ `Test Chirp`).
    - `Wear OS`: 6-cue PCM `AudioTrack` (`MODE_STATIC`) wired into `DailyWearApp`, `QuickAddChip`, and `AboutScreen`.
  - All 6 platforms keep audio **opt-in (default `OFF`)** and strictly local (**0 Supabase Egress**).
