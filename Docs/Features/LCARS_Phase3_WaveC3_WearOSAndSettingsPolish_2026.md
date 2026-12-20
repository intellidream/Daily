# LCARS Phase 3 — Wave C3: Wear OS Full Parity & Settings Polish

**Date:** 2026-12-20  
**Scope:** Wear OS (mandatory Release R8 APK for PW5), iOS, macOS, and Android  
**Egress Impact:** Zero (pure local UI styling, zero new network queries)  
**Scroll Fluidity Guarantee:** Strictly zero heap allocations inside `ScalingLazyColumn` on Wear OS — all shapes/colors/fonts reuse pre-allocated `@Immutable` `LocalWearSkin` tokens (`skin.chipShape`, `skin.cardShape`, `skin.surface`, `skin.titleFont`)

## Summary of Changes

### Wear OS (9 files, Release R8)
- **`TemporalNavHeader.kt`**: Wired `LocalWearSkin` with pre-allocated `skin.chipShape`, `skin.surface`, `skin.primary`, and uppercase `skin.titleFont` date label.
- **`DashboardScreen.kt`**: Wired `LocalWearSkin` across header (`DAYONE // CMD`) and dashboard glance cards (`bubbles`, `tagdos`, `pulse`) using memoized skin tokens.
- **`BubblesScreen.kt`**: LCARS `HYDRATION // BIO` title header with `skin.primary` and `skin.titleFont`.
- **`SmokesScreen.kt`**: LCARS `AIR QUALITY // LOG` title header with `skin.alert` and `skin.titleFont`, preserving `"Smoke-Free Today! 🌟"` parity.
- **`OrbitHubScreen.kt` & `SmartLedgerCard.kt`**: LCARS `ORBIT // TELEMETRY` and `LEDGER // TREASURY` headers, `skin.cardShape`, `skin.surface`, and `skin.primary`/`skin.secondary` accents.
- **`PulseScreen.kt`**: LCARS `BIOMETRICS // PULSE` header, `skin.cardShape`, `skin.surface`, and `skin.primary` border/indicator.
- **`TagdosScreen.kt`**: LCARS `TAGDOS // OPS` header and stream selector pills using `skin.chipShape` and `skin.accent`.
- **`PositronScreen.kt`**: LCARS `ENG // POSITRON` header and voice confirmation card using `skin.cardShape`, `skin.surface`, and `skin.info`.

### Settings Header Chrome (iOS, macOS, Android)
- **`iOS/Daily/Views/Settings/SettingsView.swift`**: Asymmetric `BACK` pill (`.back` cue), `SYSTEMS // CONFIG` title/subtitle, and `LCARSSegmentedRule("SYSTEMS // CONFIG")`.
- **`MacOS/Daily/Views/Settings/SettingsView.swift`**: Asymmetric `BACK` pill (`.back` cue), `SYSTEMS // CONFIG` title/subtitle, and `LCARSSegmentedRule("SYSTEMS // CONFIG")`.
- **`Android/.../SettingsScreen.kt`**: Pure `Color.Black` canvas, asymmetric `BACK` pill (`BACK` sound), `SYSTEMS // CONFIG` title, and `LcarsSegmentedRule("SYSTEMS // CONFIG")`.

## Verification
- **Wear OS (`PW5` — mandatory Release R8):** `./WearOS/gradlew -p WearOS assembleRelease`, installed & launched `app-release.apk` on Pixel Watch 5.
- **macOS (canonical DerivedData):** Built & relaunched single `Daily.app`.
- **iOS (`Schmitz`):** Built & installed cleanly via `xcrun devicectl`.
- **Android (`Trapper` & `RADAR`):** Built with R8 (`assembleDebugOptimized`), installed & launched on both devices.
- **WinUI 3 (`ARM64` Parallels VM):** Verified `0 Error(s)`.
