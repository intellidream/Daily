# LCARS Phase 4 — OS Home, Desktop, Live Activity & Tile Widgets (2026)

## Overview
Phase 4 brings **LCARS** (both TNG Classic and Picard presets) to **all OS-level Home, Desktop, Live Activity, and Wear OS Tile surfaces** across **iOS**, **macOS**, **Android (Jetpack Glance)**, and **Wear OS**, while strictly maintaining:
- **Zero Supabase Egress** (pure UI presentation from existing local/AppGroup snapshots).
- **Liquid Glass / Orbit preserved byte-for-byte** (every LCARS wrapper yields cleanly to the original background when `uiSkin == .liquidGlass` / `AppUiSkin.LiquidGlass`).
- **Instant Skin Reload** (`WidgetCenter.shared.reloadAllTimelines()` on Apple + `WidgetUpdateHelper.updateAllWidgets(context)` on Android).

## 1. Instant Widget Reload on Skin Change
- **DailyCore (`DailyCore/Sources/DailyCore/Services/SettingsService.swift`)**: Triggers `WidgetCenter.shared.reloadAllTimelines()` whenever `settings.uiSkin` changes in `update(_:)` or `resetToDefaults()`.
- **Android (`Android/.../presentation/SettingsScreen.kt`)**: Calls `WidgetUpdateHelper.updateAllWidgets(widgetContext)` immediately inside `AppearanceSettingsCard` when the user switches skin.

## 2. Apple WidgetKit (9 iOS Widgets + 10 macOS Widgets + Breathing Live Activity)
- Registered `Antonio` variable condensed font in both `iOS/DailyWidgets/DailyWidgetsBundle.swift` and `MacOS/DailyWidgets/DailyWidgetsBundle.swift` via `LCARSFontRegistry.registerIfNeeded()`.
- Added `activeWidgetUISkin()`, `WidgetLcarsFrameModifier`, and `.widgetLcarsFrame(code:family:)` in both `iOS/DailyWidgets/WidgetSharedComponents.swift` and `MacOS/DailyWidgets/WidgetSharedComponents.swift`:
  - Renders a pure `#000000` canvas, top segmented LCARS header bar (`p.primary` + uppercase `Antonio` subsystem code + `p.accentInfo` connecting rule + `p.secondary` rounded end-cap), and a segmented 5pt left vertical structural rail on `.systemSmall`, `.systemMedium`, `.systemLarge`, and `.systemExtraLarge`.
  - Leaves Lock Screen `.accessory*` widgets and Liquid Glass mode untouched.
- Wired across: `CombinedWidget` (`ORBIT // CMD`), `BubblesWidget` (`HYDRATION // BIO`), `SmokesWidget` (`AIR QUALITY // LOG`), `MoneyWidget` (`LEDGER // CREDITS`), `SleepWidget` (`SLEEP // NEURAL`), `TagdosWidget` (`TAGDOS // OPS`), `StressWidget` (`STRESS // HRV`), `ReadinessWidget` (`READINESS // BIO`), `CosmosWidget` (`ASTROMETRICS // SKY`), and macOS `WeatherWidget` (`METEO // ATMO`).
- Skinned `iOS/DailyWidgets/OrbitBreathingLiveActivity.swift` (Lock Screen banner with 4pt leading rail, pure black tint, `Font.lcars`, and Dynamic Island tinting).

## 3. Android Jetpack Glance (All 9 Home Screen Widgets)
- Added cached curved-elbow LCARS frame renderer `WidgetVisualGraphics.createLcarsWidgetFrameBitmap(...)` (`LruCache`-backed, zero per-recomposition bloat) in `Android/.../glance/WidgetVisualGraphics.kt`.
- Created `Android/.../glance/GlanceLcarsHelper.kt` (`readGlanceSkin` + `LcarsGlanceWidgetRoot`).
- Wired all 9 Glance widgets: `DailyCombinedGlanceWidget`, `DailyBubblesGlanceWidget`, `DailySmokesGlanceWidget`, `DailyMoneyGlanceWidget`, `DailySleepGlanceWidget`, `DailyTagdosGlanceWidget`, `DailyStressGlanceWidget`, `DailyReadinessGlanceWidget`, and `DailyCosmosGlanceWidget`.

## 4. Wear OS Tiles (Pixel Watch 5)
- Polished `DailyTileService.kt` (`LCARS // DAYONE`) and `ConstellationTileService.kt` (`LCARS // MESH`) with pure black backgrounds and solid LCARS pill headers in the active skin's primary color (`#FF9900` TNG / `#55CCFF` Picard).

## Verification
- **macOS canonical**: Rebuilt `Daily.app` + `DailyWidgetsExtension.appex` (`BUILD SUCCEEDED`) and relaunched.
- **iOS (`Schmitz`)**: Rebuilt `Daily.app` + `DailyWidgetsExtension.appex` + Live Activity and deployed via `xcrun devicectl`.
- **Android (`Trapper` & `RADAR`)**: Built `assembleDebugOptimized` (R8) and deployed via `adb`.
- **Wear OS (`PW5`)**: Built mandatory Release R8 APK (`assembleRelease`) and deployed via `adb`.
