# LCARS Alternative UI Engine — watchOS & Wear OS (Phase 1B-3)

## Overview
Adds form-factor-native, strictly local, zero-egress alternative **Star Trek LCARS** UI engines to both wearable apps (`WatchOS/DailyWatch` and `WearOS/app`), supporting the same 3 presets as the phone & desktop apps:

1. **Orbit / Default** (preserved byte-for-byte)
2. **LCARS Classic (TNG)** — Amber `#FF9900`, Peach `#FFCC99`, Lavender `#CC99CC`, Periwinkle `#9999FF`, Ice Blue `#99CCFF`, Alert `#CC4444` on pure OLED `#000000`
3. **LCARS Modern (Picard)** — Cyan `#55CCFF`, Gold `#F5A623`, Cobalt `#4F8BFF`, Slate-Blue `#7CA6D8`, Sky `#88E0FF`, Crimson `#FF3B30` on pure OLED `#000000`

Zero Supabase schema changes, zero new queries, zero Realtime subscriptions, and zero background polling added.

## watchOS (`WatchOS/DailyWatch`) — Micro-LCARS / PADD Strip
Designed for 41–49mm rectangular OLED displays without stealing horizontal width via a full-height left rail:
- **`Antonio-Regular.ttf`** (72 KB SIL OFL variable font) bundled inside `DailyWatch Watch App/` (auto-included by `PBXFileSystemSynchronizedRootGroup`) and registered once at launch via `WatchLCARSFontRegistry.registerIfNeeded()` (`CTFontManagerRegisterFontsForURL`).
- **`WatchTheme.swift`**:
  - `WatchUISkin` (`.orbit`, `.lcarsClassic`, `.lcarsPicard`) and `@MainActor final class WatchThemeManager: ObservableObject` persisted strictly locally in App Group `group.com.intellidream.daily` (`"watch_ui_skin"`, `"watch_lcars_sound_enabled"`, default `false`).
  - `WatchLCARSPalette`, `WatchLCARSStardate`, compact 16pt `WatchLcarsHeaderBar` (pill cap + uppercase title + rule + stardate/metric badge), and `.watchLcarsCard(accent:)` modifier (3.5pt left accent spine on `#0D0D12`/`#080C14` OLED surface).
  - Opt-in `WKInterfaceDevice.current().play(.click)` haptic/sound feedback when LCARS mode & toggle are active.
- **Adopted Views & Complication:** `DailyWatchApp.swift`, `ContentView.swift`, `AboutView.swift` (tab 8: 3-pill `Orbit` / `TNG` / `Picard` selector + `LCARS Haptics` toggle), `WatchDashboardView`, `BubblesView`, `SmokesView`, `WatchTagdosView`, `WatchPulseView`, `WatchOrbitHubView`, `WatchConstellationView`, `WatchPositronView`, and `DailyWatchWidgetExtension.swift` (`.accessoryRectangular` complication reads `"watch_ui_skin"` directly from App Group `UserDefaults`).
- Preserves all `.digitalCrownRotation` bindings, `minHeight: 44`, `.fixedSize()` single-line action chips, and smoke-free parity (`"Smoke-Free Today! 🌟"`).

## Wear OS (`WearOS/app`) — Radial LCARS (Zero-Allocation Scroll + R8 Release)
Designed for circular watch faces (Pixel Watch 5 / OnePlus Watch 3) with zero heap allocations during rotary/finger scrolling:
- **`res/font/antonio.ttf`** (72 KB SIL OFL variable font) configured with `FontVariation.Settings(400/600/700)`.
- **`presentation/theme/WearSkin.kt`**:
  - `WearUiSkin` (`DEFAULT`, `LCARS_CLASSIC`, `LCARS_PICARD`), `@Immutable data class WearSkinTokens`, and top-level pre-allocated singletons (`DefaultWearTokens`, `LcarsClassicWearTokens`, `LcarsPicardWearTokens`, pre-allocated `Color`s, `RoundedCornerShape`s, and `Stroke`).
  - `LocalWearSkin = staticCompositionLocalOf { DefaultWearTokens }` provided in `Theme.kt`.
  - `RadialLcarsBezelOverlay`: static segmented curved bezel collar drawn inside a non-scrolling sibling `Canvas` above `HorizontalPager` in `DailyWearApp.kt` (zero redraws during `ScalingLazyColumn` scrolling).
- **Strictly Local Persistence & Audio:**
  - `WatchSessionManager.kt`: `KEY_UI_SKIN` (`"wear_ui_skin"`) and `KEY_LCARS_SOUND` (`"wear_lcars_sound"`) stored locally in `daily_prefs` `SharedPreferences` and exposed as `StateFlow`s.
  - `SoundAndHapticFeedback.kt`: Added opt-in `playLcarsChirp(...)` respecting ringer mode.
- **Adopted Screens, Chip Rule Fix & Tiles:**
  - `QuickAddChip.kt`: Enforces `maxLines = 1, softWrap = false, overflow = TextOverflow.Ellipsis` on title text and uses pre-allocated asymmetric `LcarsChipShape` (`topStart=20.dp, bottomStart=20.dp, topEnd=6.dp, bottomEnd=6.dp`).
  - `AboutScreen.kt`: Compact 3-pill `Orbit` / `TNG` / `Picard` selector + `Chirp: ON/OFF` toggle (all single-line `maxLines = 1, softWrap = false`).
  - `DailyTileService.kt` & `ConstellationTileService.kt`: Read `KEY_UI_SKIN` from `daily_prefs` to apply LCARS OLED accent colors & headers.

## Verification
- **`watchOS` Simulator (`SimulaWatch`, `231CDD87-5F5E-434C-BEFF-5526C7D3B78C`):** `xcodebuild` (`ONLY_ACTIVE_ARCH=YES`) -> **`BUILD SUCCEEDED`**, installed and launched cleanly (`com.intellidream.daily.watchkitapp`, `pid 29272`), screenshot captured (initial notification prompt displayed cleanly).
- **Physical Apple Watch Ultra 2 (`Mihai’s Apple Watch`, `00008310-001B192A3698A01E`):** Signed `generic/platform=watchOS` build **`BUILD SUCCEEDED`** (`Apple Development: MIHAI IONESCU`); physical watch was not reachable wirelessly during this run (`xcodebuild` destination unavailable), ready to install via `xcrun devicectl` when awake/reachable.
- **`Wear OS` Release Build (`./WearOS/gradlew -p WearOS assembleRelease`):** **`BUILD SUCCESSFUL` in 1m 4s** (`lintVitalRelease` + R8 minification + resource shrinking). Generated `WearOS/app/build/outputs/apk/release/app-release.apk` (**9.8 MB**).
- **Physical Wear OS — Google Pixel Watch 5 (`adb-67301WRDTW62DP-gJvUqS._adb-tls-connect._tcp`, `wisteria_btwifi`):** Installed mandatory Release APK `app-release.apk` (**9.8 MB**, R8 minified + resource shrunk), COLD launched cleanly (`Status: ok`, `TotalTime: 1302ms`, `pid 3925`), **zero** `AndroidRuntime:E` errors.
