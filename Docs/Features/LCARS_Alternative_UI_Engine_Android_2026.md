# LCARS Alternative UI Engine & Chrome Shell — Android (Phase 1B-1)

## Overview
Adds a strictly local, zero-egress alternative **Star Trek LCARS** UI engine and chrome shell to the Android native app (`core-model`, `core-designsystem`, `app`), sharing the same 3-skin architecture as iOS and macOS (Phase 1A):

1. **Liquid Glass** (default, preserved byte-for-byte)
2. **LCARS Classic (TNG)** — Amber `#FF9900`, Peach `#FFCC99`, Lavender `#CC99CC`, Periwinkle `#9999FF`, Ice Blue `#99CCFF`, Alert `#CC4444` on pure OLED `#000000`
3. **LCARS Modern (Picard)** — Cyan `#55CCFF`, Gold `#F5A623`, Cobalt `#4F8BFF`, Slate-Blue `#7CA6D8`, Sky `#88E0FF`, Crimson `#FF3B30` on pure OLED `#000000`

All business logic, ViewModels, Room caches, WorkManager sync, and navigation flows remain 100% unchanged.

## Key Components
- **`core-model`**
  - `AppSettings.kt`: Added `AppUiSkin`, `uiSkin`, `lcarsSoundEffectsEnabled` (default `false`), and `ActiveUiSkinCache`. Persisted exclusively in local Jetpack DataStore (`daily_settings`) — **zero Supabase Egress**.
  - `LcarsSettingsTest.kt`: Unit tests covering serialization defaults and preset mapping (**2/2 passing**).
- **`core-designsystem`**
  - `res/font/antonio.ttf`: Bundled 72 KB SIL OFL variable font (`Antonio[wght].ttf`), configured with `FontVariation.Settings(400/600/700)`.
  - `LcarsTheme.kt`: `@Immutable LcarsPalette`, `LcarsStardate`, `LcarsFontFamily`, `staticCompositionLocalOf` (`LocalDailySkin`, `LocalLcarsPalette`), and `DailyTheme` root wrapper.
  - `LcarsPrimitives.kt`: Zero-allocation `Modifier.drawWithCache` `LcarsElbow` and height-locked `LcarsSegmentedRule`.
  - `LcarsSoundEngine.kt`: Pure-Kotlin 44.1 kHz 16-bit mono PCM synthesizer played off-main-thread via `AudioTrack` (`MODE_STATIC`, `USAGE_MEDIA` + `CONTENT_TYPE_SONIFICATION`, zero audio-focus steal). Disabled by default.
  - `ThemeColors.kt`, `GlassCard.kt`, `GlassButton.kt`, `FloatingGlassCapsule.kt`, `DailyLiquidLoadingIndicator.kt`: Dynamic non-Composable skin getters preserving all existing call sites, 0 blur / 0 shadow in LCARS mode, and 5dp dual-color left accent spines on cards.
- **`app`**
  - `MainActivity.kt`: Wrapped root content in `DailyTheme` and styled the 4dp foldable hinge conduit in LCARS mode.
  - `HeaderGreetingView.kt`: Pixel-aligned LCARS top elbow, continuous left spine, and flush segmented bottom rule.
  - `FoldableDetailHeader.kt`, `QuickFeedbackFloatingOrb.kt`, `LoreenVeilText.kt`, `NewsReaderSheet.kt` (OLED `#000000` reader CSS).
  - `SettingsScreen.kt`: `AppearanceSettingsCard` with 3-preset color swatches, OLED badge, chirp `Switch`, and `TEST CHIRP` button.
  - `compose-stability.conf`: Added `com.intellidream.daily.designsystem.*` to keep Compose skipping stable.
  - `proguard-rules.pro`: Added `-keep class * extends androidx.work.InputMerger { public <init>(); }` to prevent R8 from stripping `OverwritingInputMerger.<init>()` in `debugOptimized` / `release` builds.

## Verification
- **Unit Tests & R8 Build:** `./Android/gradlew -p Android testDebugUnitTest assembleDebugOptimized` -> **BUILD SUCCESSFUL** (52s, zero errors; `app-debugOptimized.apk` R8-minified + resource-shrunk).
- **Android Emulator (`Medium_Phone_API_36.1` / `emulator-5554`):** Installed `app-debugOptimized.apk`, verified clean launch (`Status: ok`, `pid 19865` / `20092`), entered Guest Mode, verified **zero** `AndroidRuntime:E` and **zero** `WM-InputMerger:E` errors (and confirmed Glance widgets render properly).
  - *Note:* An earlier transient `No response to onStartJob` ANR occurred exclusively under extreme cold-boot host CPU pressure (`some avg10=99.80`, `system_server` watchdog 19s stall) while Gradle and Parallels ran concurrently; `data_app_crash` remained completely empty.
- **Physical Devices:**
  - **Google Pixel 9 Pro ("Trapper")** (`adb-48231FDAP0011V-Ma9KPE._adb-tls-connect._tcp`): Installed `app-debugOptimized.apk`, launched cleanly, `MainActivity` resumed (`pid 16055`), zero crashes / zero `WM-InputMerger` errors.
  - **Samsung Galaxy Z Fold 8 ("RADAR")** (`adb-R3GL70B1LGP-HLPtmw._adb-tls-connect._tcp`): Installed `app-debugOptimized.apk`, launched cleanly (`Status: ok`), zero crashes / zero `WM-InputMerger` errors.
