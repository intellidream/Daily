# LCARS Phase 4 — OS Home, Desktop, Live Activity & Tile Widgets (2026)

## Overview
Phase 4 brings **authentic Star Trek LCARS** (both TNG Classic and Picard presets) to **all OS-level Home, Desktop, Live Activity, and Wear OS Tile surfaces** across **iOS (9 widgets + Live Activity)**, **macOS (10 widgets)**, **Android (9 Jetpack Glance widgets)**, and **Wear OS (2 Tiles)**, while strictly maintaining:
- **Zero Supabase Egress** (pure UI presentation from existing local/AppGroup snapshots).
- **Liquid Glass / Orbit preserved byte-for-byte** (every LCARS branch yields cleanly to the original background and layout when `uiSkin == .liquidGlass` / `AppUiSkin.LiquidGlass`).
- **Loreen Veil strictly preserved** on TagDoS widgets (iOS, macOS, Android).
- **Instant Skin Reload** (`WidgetCenter.shared.reloadAllTimelines()` on Apple + `WidgetUpdateHelper.updateAllWidgets(context)` on Android).

---

## Phase 4B Overhaul — Original Titles & Full LCARS Interior Adaptation

### 1. Eliminated Duplicate Titles & Invented Sci-Fi Subtitles
Replaced all invented `// ...` codes (`ORBIT // CMD`, `HYDRATION // BIO`, `AIR QUALITY // LOG`, `LEDGER // CREDITS`, `SLEEP // NEURAL`, `TAGDOS // OPS`, `STRESS // HRV`, `READINESS // BIO`, `ASTROMETRICS // SKY`, `METEO // ATMO`, `LCARS // DAYONE`, `LCARS // MESH`) with the **exact original DayOne widget titles** displayed once inside the top LCARS elbow header cutout, suppressing duplicate inner headers and glass watermarks in LCARS mode:

| Widget | Original Title | Top Bar Trailing Pill |
| --- | --- | --- |
| Combined | `Morning` / `Morning Brief` / `DayOne` / `Daily Executive` | Temp (`18°`) or Readiness (`R 85`) |
| Bubbles | `Bubbles` | Progress (`62%` / `62% GOAL`) |
| Smokes | `Smokes` | Elapsed (`1h`) or Baseline (`BASE 20`) |
| Money | `Money` | Net Worth EUR (`25.4K €`) |
| Sleep | `Sleep` | Duration (`7h 42m`), Rating, or `NO DATA` |
| TagDoS | `Tagdos` | Reminder (`17:30`) or Active Count |
| Stress | `Stress` | Level (`CALM` / `MODERATE` / `HIGH` / `NO DATA`) |
| Readiness | `Readiness` | Status (`OPTIMAL` / `GOOD` / `SYNCING`) |
| Cosmos | `Cosmos` | Stargazing Verdict (`EXCELLENT` / `FAIR`) |
| Weather (macOS) | City Name (fallback: `Weather`) | Condition (`CLEAR`) |
| Wear OS Daily Tile | `DAYONE` | — |
| Wear OS Mesh Tile | `ORBIT MESH` | — |

### 2. Apple Shared LCARS Widget Kit (`iOS` & `MacOS` `WidgetSharedComponents.swift`)
- **`WidgetLcarsFrameModifier`**: Real curved top-left elbow via `LCARSElbowShape` flowing into a segmented vertical left rail (`p.primary` → `p.secondary` → `p.tertiary` → `p.accentInfo`), title cutout in uppercase `Font.lcars` (`Antonio`), connecting rule, and trailing rounded status pill.
- **`WidgetLcarsSegmentedRing`**: Discrete flat-capped radial arc slices separated by `#000000` gaps on `#181C26` dark tracks.
- **`WidgetLcarsMultiDrinkRing`**: 24-segment radial arc preserving exact Water/Coffee/Tea colors.
- **`WidgetLcarsSegmentedBar` & `WidgetLcarsProportionalBar`**: Discrete rectangular block progress bars for hydration mix, sleep stage hypnogram (REM/Deep/Light/Awake), stress autonomic balance, spend ratio, readiness pillars, and lunar illumination.
- **`WidgetLcarsCommandCapShape` & `WidgetLcarsActionLabel`**: Asymmetrical outer-rounded / inner-flat solid command strip buttons with `#000000` bold `Font.lcars` text, preserving semantic Drink and Smoke-type colors.
- **`WidgetLcarsDataBayModifier` & `WidgetLcarsPill`**: Structured `#0B0E16` dark data bays with 3pt solid vertical accent bars.
- Updated all **9 iOS widgets** (leaving Lock Screen `.accessory*` untouched) and all **10 macOS widgets** (including `WeatherWidget.swift`).

### 3. Android Jetpack Glance LCARS Engine & All 9 Widgets
- **`WidgetVisualGraphics.kt`**: Upgraded `createLcarsWidgetFrameBitmap(...)` using the bundled `Antonio` condensed typeface (`com.intellidream.daily.designsystem.R.font.antonio`) with authentic curved elbow, original title cutout, trailing status pill, segmented left rail, and `LruCache` memoization; added `createLcarsSegmentedRingBitmap`, `createLcarsMultiDrinkRingBitmap`, `createLcarsSegmentedBarBitmap`, and `createLcarsProportionalBarBitmap`.
- **`GlanceLcarsHelper.kt`**: Added `LcarsGlancePalette`, `LcarsGlanceActionButton`, and `LcarsGlanceDataBay`; updated `LcarsGlanceWidgetRoot` to clear content cleanly past the elbow and rail.
- Updated all 9 Glance widgets: `DailyCombinedGlanceWidget`, `DailyBubblesGlanceWidget`, `DailySmokesGlanceWidget`, `DailyMoneyGlanceWidget`, `DailySleepGlanceWidget`, `DailyTagdosGlanceWidget` (Loreen Veil preserved), `DailyStressGlanceWidget`, `DailyReadinessGlanceWidget`, and `DailyCosmosGlanceWidget`.

### 4. Wear OS Tiles (Pixel Watch 5)
- **`DailyTileService.kt`**: Original `DAYONE` LCARS header strip with flanking secondary/info caps, `BUBBLES` & `SMOKES` 10-block segmented progress bars, and solid `OPEN` command pill.
- **`ConstellationTileService.kt`**: Original `ORBIT MESH` LCARS header strip, live device count readout, 6-node segmented status bar, and solid `OPEN DECK` command pill.

## Verification
- **Zero leftover invented codes**: Verified via grep across all iOS, macOS, Android Glance, and Wear OS Tile widget files.
- **macOS canonical**: `** BUILD SUCCEEDED **` (`26s`), `Daily.app` + `DailyWidgetsExtension.appex` relaunched.
- **iOS (`Schmitz`)**: `** BUILD SUCCEEDED **` (`1m 14s`), installed via `xcrun devicectl`.
- **Android (`Trapper` & `RADAR`)**: `assembleDebugOptimized` (R8) `BUILD SUCCESSFUL` (`1m 44s`), installed and launched via `adb`.
- **Wear OS (`PW5`)**: `assembleRelease` (R8) `BUILD SUCCESSFUL` (`1m 19s`), installed and launched via `adb` (`Status: ok`, `COLD`, `1349 ms`).

---

## Phase 4C — Widget Corner Harmonization & Small Full-Width Layout

### Problem Solved
On rounded OS widget containers (iOS, macOS, and Android Glance), the previous full-height straight left vertical rail clashed against the bottom-left rounded widget corner and reduced horizontal width on Small widgets.

### Updated Per-Size Frame Architecture
Only the 4 shared frame files were changed (`iOS/DailyWidgets/WidgetSharedComponents.swift`, `MacOS/DailyWidgets/WidgetSharedComponents.swift`, `Android/.../WidgetVisualGraphics.kt`, `Android/.../GlanceLcarsHelper.kt`):
- **Small widgets (`.systemSmall` on Apple, `size.width < 200.dp` on Android)**:
  - Removed the left elbow and vertical left rail completely.
  - Replaced with a full-width rounded-cap LCARS top header strip (`p.primary` rounded left cap + uppercase original title + `p.accentInfo` connecting rule + trailing rounded status pill/cap).
  - Reclaimed full horizontal content width (`.padding(.leading, 0)` on Apple, `start = 5.dp` on Android).
- **Medium & Large / ExtraLarge widgets**:
  - Replaced the straight-ended left rail with a **slimmer, symmetrically curved LCARS C-bracket** (`topLeft` + `bottomLeft` elbows) concentrating curves harmoniously with both top-left and bottom-left rounded widget corners.
  - Added a subtle segmented footer rule (`4pt` on Apple, `8–11px` on Android) with right-rounded primary end-cap.
  - Slimmed vertical connector rail (`6pt` Medium / `7.5pt` Large on Apple, `10–14px` on Android) spanning strictly between top and bottom elbows.
  - Android `createLcarsWidgetFrameBitmap` cache key bumped to `lcars_v3_...` (including `isSmall`), added `pad = 10f` concentric inset, and updated Glance root `.cornerRadius(22.dp)` to match OS rounded masks.
- **Zero Egress & Orbit Preserved**: Liquid Glass / Orbit branches and Loreen Veil remain untouched byte-for-byte. Note: WinUI 3 has no OS Home widgets (only Windows Taskbar Flyout).

### Phase 4C Verification
- **macOS canonical**: `** BUILD SUCCEEDED **` (`17s`), relaunched single `Daily.app` process.
- **iOS (`Schmitz`)**: `** BUILD SUCCEEDED **` (`17s`), installed via `xcrun devicectl`.
- **Android (`Trapper` & `RADAR`)**: `assembleDebugOptimized` `BUILD SUCCESSFUL` (`1m 10s`), deployed and launched via `adb`.

---

## Phase 4D — Windows 11 Standalone Desktop Widgets (`Daily.WidgetsHost.exe`)

### Scope
Brought full Phase 4B + Phase 4C Star Trek LCARS parity (both TNG Classic and Picard presets) to **all 10 Windows 11 standalone Desktop Widgets** hosted by `Daily.WidgetsHost.exe` across Small (`170×170`), Medium (`360×170`), and Large (`360×360`):
`Combined`, `Bubbles`, `Smokes`, `Money`, `Sleep`, `Stress`, `Readiness`, `Cosmos`, `TagDos`, and `Weather`.

### Key Changes
- **Font, Palette & IPC (`Daily.WidgetsHost` + `SkinManager`)**:
  - Linked `LcarsPalette.cs` and `Antonio-Regular.ttf` in `WinUI/Daily.WidgetsHost/Daily.WidgetsHost.csproj` and declared `x:Key="LcarsFont"` in `WinUI/Daily.WidgetsHost/App.xaml`.
  - Added live cross-process Named Pipe IPC `"skin"` command from `SkinManager.ApplySkin(...)` to `Daily.WidgetsHost.exe` (`DesktopWidgetManager.ApplySkinToAllWidgets()` + `App.xaml.cs`), switching live between Liquid Glass, LCARS Classic, and LCARS Picard with **zero Supabase egress**.
- **Shared Vector Frame & Interior Styler (`DesktopWidgetLcarsStyler.cs` + `DesktopWidgetWindow.xaml/.cs`)**:
  - **Small (`170×170`)**: Rounded-cap top LCARS header bar ONLY (zero left rail) reclaiming full horizontal width inside `CornerRadius="20"`.
  - **Medium (`360×170`) & Large (`360×360`)**: Pure vector `PathGeometry` symmetric curved C-bracket (`topLeft` + `bottomLeft` elbows, `outerR = 13`) + thin `4px` segmented bottom footer rule concentrically inset `10px` inside `CornerRadius="20"`.
  - **Original titles & live trailing status pills**: Duplicate Row-0 inner headers are suppressed in LCARS mode; each view pushes live status badges (e.g. `R 85` / `18°C`, `62%`, `FREE`, `25.4K €`, `7h 42m`, `LOW`, `OPTIMAL`, `84 SKY`, `6 ACTIVE`, city + temp).
  - **Interiors**: `#0B0E16` data bays with `2–3px` semantic left accent bars, `#181C26` gauge tracks, asymmetrical solid LCARS command strip buttons with `#000000` bold `Antonio` labels (preserving Drink/Smoke/Finance colors).
  - **Loreen Veil Safe**: `DesktopWidgetLcarsStyler.IsLoreenFont(...)` strictly preserves `Loreen-Regular.ttf` glyphs on TagDoS widgets.
  - **Liquid Glass untouched**: Strictly no-op when `!skin.IsLcars()`; `TransparentSystemBackdrop` and `CornerRadius="20"` per-pixel DWM alpha preserved.

### Phase 4D Verification (Windows 11 ARM64 VM)
- `Daily.WidgetsHost.csproj` (`Debug | ARM64`): **0 Error(s)**.
- `Daily.WinUI.csproj` (`Debug | ARM64`): **0 Error(s)** (`59.9s`).
