# LCARS Phase 3 — Wave C1: Core Daily Hubs

**Date:** 2026-12-20  
**Scope:** iOS, macOS, Android, and WinUI 3  
**Hubs Upgraded:** Health (`BIOMETRICS // SICKBAY`), Finances (`TREASURY // LEDGER`), Habits (`LIFE SUPPORT // BIO`), Weather (`METEOROLOGY // ENV`)  
**Egress Impact:** Zero (pure UI chrome, zero new Supabase or REST requests)  
**Regression Guarantee:** Liquid Glass / Orbit presets preserved byte-for-byte across all platforms

## Summary of Changes

### iOS & macOS (14 files)
- **`HealthMainView.swift`**: Added `SettingsService` observer, asymmetric `BACK` pill with `.back` cue, LCARS day navigator bar (`.tap`/`.confirm`), solid `ALL`/`SRC` device selector pill, `LCARSSegmentedRule("BIOMETRICS // SICKBAY")`, and asymmetric sub-tab blocks with `.tab` cue.
- **`VitalMetricTile.swift`**: LCARS `p.surfaceElevated` panel with 4pt left accent bar and `.lcars` / `.lcarsNumeric` typography.
- **`FinancesMainView.swift`**: Asymmetric `BACK` pill, LCARS sub-tab switcher (`WORLD`, `STOCKS`, `MONEY`) removing `.ultraThinMaterial` in LCARS mode, and `LCARSSegmentedRule("TREASURY // LEDGER")`.
- **`HabitsMainView.swift`**: Asymmetric `BACK` pill, LCARS day navigator, solid right `LOG` pill, and `LCARSSegmentedRule("LIFE SUPPORT // BIO")`.
- **`HabitQuickActionGrid.swift`**: LCARS `QUICK INTAKE` / `QUICK LOG` header, `1x/2x/3x/5x` blocks, `CUSTOM` pill, left-rail water/smoke preset blocks with `.confirm` / `.alert` audio cues, and solid `p.alert` 4D Craving Protocol banner.
- **`WeatherDetailView.swift`**: LCARS location bar and `LCARSSegmentedRule("METEOROLOGY // ENV")`.
- **`AtmosphericMetricTile.swift`**: LCARS `p.surfaceElevated` tile with 4pt left rail and `.lcars` / `.lcarsNumeric` typography.

### Android (8 files)
- **`HealthMainView.kt` & `VitalMetricTile.kt`**: Pure `Color.Black` canvas, asymmetric `BACK` pill, LCARS day navigator, `ALL`/`SRC` device selector pill, `LcarsSegmentedRule("BIOMETRICS // SICKBAY")`, asymmetric sub-tab blocks (`TAB` sound), and left-rail `VitalMetricTile`.
- **`FinancesMainView.kt` & `StocksSectionView.kt`**: Pure `Color.Black` canvas, asymmetric `BACK` pill, LCARS sub-tab switcher (`WORLD`/`STOCKS`/`MONEY`), `LcarsSegmentedRule("TREASURY // LEDGER")`, and LCARS market category filter chips.
- **`HabitsMainView.kt` & `HabitQuickActionGrid.kt`**: Pure `Color.Black` canvas, asymmetric `BACK` pill, LCARS day navigator, `LOG` pill, `LcarsSegmentedRule("LIFE SUPPORT // BIO")`, `1X/2X/3X/5X` blocks, left-rail quick intake/log chips (`CONFIRM` sound), and solid `p.alert` 4D Craving Protocol banner (`ALERT` sound).
- **`WeatherDetailView.kt` & `AtmosphericMetricTile.kt`**: Pure `Color.Black` canvas, LCARS location bar with asymmetric `BACK`/`SEARCH`/`COSMOS`/`RESET` pills, `LcarsSegmentedRule("METEOROLOGY // ENV")`, and left-rail `AtmosphericMetricTile`.

### WinUI 3 (9 files)
- **`Services/LcarsHubChromeHelper.cs`** *(new reusable helper for Waves C1/C2/C3)*: Centralizes `TryGetLcarsFont`, `StyleRootGrid`, `StyleHeaderTitle`, `StyleHeaderSubtitle`, `StyleIconBadge`, `StyleBackButton`, `StyleActionButton`, `StyleSurfaceBorder`, and `ApplyRuleToHeaderGrid`.
- **`HealthDetailPage.xaml/.cs`**: `BIOMETRICS // SICKBAY` chrome, `SkinChanged` subscription/unsubscription, Syncfusion charts preserved untouched.
- **`FinancesDetailPage.xaml/.cs`**: `TREASURY // LEDGER` chrome, `SkinChanged` lifecycle wiring, Pivot/charts preserved untouched.
- **`HabitsDetailPage.xaml/.cs`**: `LIFE SUPPORT // BIO` chrome, `SkinChanged` lifecycle wiring, Syncfusion gauges and `LungsControl` preserved untouched.
- **`WeatherDetailPage.xaml/.cs`**: `METEOROLOGY // ENV` chrome, `ASTROMETRICS` button label swap in LCARS, location source badge styling, Syncfusion charts/gauges preserved untouched.

## Verification
- **macOS (canonical DerivedData, no `-derivedDataPath`):** Verified & relaunched single `Daily.app`.
- **iOS (`Schmitz`):** Built & installed cleanly via `xcrun devicectl`.
- **Android (`Trapper` & `RADAR`):** Built with R8 minification (`assembleDebugOptimized`), installed & launched on both devices.
- **WinUI 3 (`ARM64` Parallels VM):** Pulled from `origin/main` and verified `dotnet build -c Debug -p:Platform=ARM64 --no-restore` (`0 Error(s)`).
