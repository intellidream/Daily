# LCARS Phase 3 — Wave C5: Bubbles Liquid Colors & Full Wear OS (PW5) Parity (2026)

## Overview
Wave C5 restores accurate per-liquid colors on Bubbles quick-add chips across **iOS**, **macOS**, and **Wear OS**, and brings **every Wear OS screen, inline card, subview, and dialog** to full **LCARS parity** (zero-allocation rotary scrolling, mandatory Release R8 APK delivery to **Pixel Watch 5**, zero Supabase Egress, and Orbit/Liquid Glass preserved byte-for-byte).

## 1. Bubbles Liquid Color Fix
- **iOS (`iOS/Daily/Views/Habits/HabitQuickActionGrid.swift:131`)** & **macOS (`MacOS/Daily/Views/Habits/HabitQuickActionGrid.swift:131`)**: Changed `let railColor = isLcars ? p.pillColor(forIndex: idx) : Color(hex: preset.colorHex)` → `let railColor = Color(hex: preset.colorHex)` so Water, Coffee, Tea, Bottle, etc. display their real liquid colors instead of cycling LCARS palette indices.
- **Wear OS (`WearOS/.../presentation/components/QuickAddChip.kt`)**: Preserved `accentColor` and `iconTint` in LCARS mode (`1.5.dp` accent border + `tokens.chipShape` + `tokens.surface` + `tokens.titleFont` + `LcarsCue.TAP` chirp) so Water (`WaterCyan`), Coffee (`CoffeeOrange`), Cigarette (`SmokeRed`), and Heated (`HeatIndigo`) keep their exact semantic colors.
- **Android (`HabitQuickActionGrid.kt`)**: Verified all 5 liquid preset buttons already preserve their true colors (`#F59E0B`, `#38BDF8`, `accentCyan`, `#06B6D4`, `#84CC16`).

## 2. Shared Zero-Allocation Wear OS LCARS Helpers (`WearSkin.kt`)
- Added top-level pre-allocated shape singletons `LcarsPillShape` and `LcarsPillRightShape` (zero heap allocations inside `ScalingLazyColumn`).
- Added reusable `WearLcarsHeaderPill(title, accent, code?)` compact header bar used uniformly across all Wear OS screens.

## 3. All 7 Primary Wear OS Screens — Full Inner Card & Header Adaptation
- `DashboardScreen.kt`: `WearLcarsHeaderPill("DAYONE // CMD", skin.primary, code = timeOfDay)`
- `BubblesScreen.kt`: `WearLcarsHeaderPill("HYDRATION // BIO", skin.primary, code = "${todayTotal}ML")`
- `SmokesScreen.kt`: `WearLcarsHeaderPill("AIR QUALITY // LOG", skin.alert, code = "$todayTotal/$dailyGoal")`
- `OrbitHubScreen.kt`: `WearLcarsHeaderPill("ORBIT // TELEMETRY", skin.primary)` + all 5 inner cards skinned (`DIURNAL BRIEFING`, `WEATHER & ATMOSPHERE`, `COSMOS & CIRCADIAN RHYTHM`, `MACRO PILLARS`, `MARKETS & ASSETS`)
- `PulseScreen.kt`: `WearLcarsHeaderPill("BIOMETRICS // PULSE", skin.primary, code = score)` + `SLEEP & RECOVERY`, `AUTONOMIC STRESS`, `BREATHE` chip (`maxLines = 1, softWrap = false`), `GUIDED BREATHING`, and all 4 breathing protocol cards
- `TagdosScreen.kt`: `WearLcarsHeaderPill("TAGDOS // OPS", skin.accent, code = count)` + empty queue card, task pill rows (`LcarsPillShape`), and `TASK` action pill
- `PositronScreen.kt`: `WearLcarsHeaderPill("ENG // POSITRON", posAccent, code = "ON"/"OFF")` + `VOICE PROMPT` button, Quota bars card, `REFRESH` pill, `WearApprovalCard` (`APPROVE`/`DENY`), `WearActionChip`, and `WearMissionRow`

## 4. All 12 Inline Cards, Subviews & Dialogs
- `Bubbles7DaysInlineCard.kt` & `Bubbles7DaysScreen.kt` (`HYDRATION // 7D`)
- `Smokes7DaysInlineCard.kt` & `Smokes7DaysScreen.kt` (`SMOKES // 7D`)
- `CravingPacingCard.kt` (preserves `maxLines = 2` on status text & `maxLines = 1, softWrap = false` on `BREATHE` chip)
- `HabitLogsScreen.kt` (`HYDRATION // LOGS` / `SMOKES // LOGS`, asymmetric back pill)
- `BreathingStudioDialog.kt` & `PhysiologicalSighDialog.kt` (LCARS font + `STOP`/`COMPLETE`/`CLOSE` asymmetric pills)
- `CustomWaterDialog.kt` & `CustomSmokeDialog.kt` (`CUSTOM HYDRATION` / `CUSTOM SMOKE`, preserving real preset colors)
- `GoalEditDialog.kt` (`WATER TARGET` / `SMOKE BASELINE`)
- `PairingScreen.kt` (`DAYONE // LINK`, `PAIRING PIN`, `RETRY`)

## Verification
- **macOS canonical**: Rebuilt (`BUILD SUCCEEDED`) and relaunched.
- **iOS (`Schmitz`)**: Rebuilt (`BUILD SUCCEEDED`) and installed via `xcrun devicectl`.
- **Wear OS (`PW5`)**: Built Release R8 APK (`./WearOS/gradlew -p WearOS assembleRelease`), deployed via `adb`, and verified launch (`Status: ok`).
