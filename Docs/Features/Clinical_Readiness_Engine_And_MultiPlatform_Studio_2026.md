# Clinical Readiness Engine & Multi-Platform Readiness Studio (2026)

## 1. Overview
Daily now computes a **device-agnostic Clinical Readiness Score (0–100)** modeled after clinical autonomic recovery frameworks (Oura-style 3-pillar physiology combined with Google Health-style glanceable trend notes) across the entire Daily ecosystem (`supabase/functions/health-engine`, `DailyCore`, `iOS`, `macOS`, `Android`, `Windows 11 WinUI 3 + Daily.WidgetsHost`, `watchOS`, and `Wear OS`).

All six client platforms compute Readiness **identically offline/locally** (1:1 mathematical parity with `health-engine/engine.ts`) using existing telemetry and 28-day / 7-day rolling baselines with **zero extra Supabase Egress** and **no per-device hacks**.

---

## 2. 3-Pillar / 10-Contributor Mathematical Model

### Score Bands & Verdicts
- **85–100 (`Optimal`)**: Peak autonomic balance, restorative sleep architecture, and thermal stability.
- **70–84 (`Good`)**: Solid recovery readiness suitable for full daily cognitive & physical load.
- **55–69 (`Pay Attention`)**: Mild fatigue, elevated resting HR, or sleep fragmentation detected.
- **0–54 (`Rest`)**: Significant recovery deficit or thermal/autonomic strain; prioritize light recovery.
- **Illness / Fever Cap**: Skin temperature elevation $\ge +1.0\,^\circ\text{C}$ above 28-day personal baseline automatically caps composite Readiness at `55` and triggers an explicit thermal warning.

### Pillars & Contributors (Base Weights)
1. **Recovery (40% Base Weight)**
   - **HRV Balance (16%)**: Compares nightly/current HRV (SDNN or RMSSD matched to the device's own metric family) against the user's rolling 28-day median baseline.
   - **Resting Heart Rate (12%)**: Compares today's RHR against the 28-day median RHR (`delta <= -2 bpm` rewarded as peak autonomic recovery; elevated RHR penalized).
   - **Time in Recovery State (12%)**: Uses canonical parasympathetic recovery percentage and sedentary low-strain HR ratio.
2. **Sleep (35% Base Weight)**
   - **Total Sleep (14%)**: Evaluates total asleep duration against target recovery duration (`7h–9h` optimal zone).
   - **Restorative Sleep (8.75%)**: Combined REM + Deep sleep percentage (`35–48%` optimal restorative range).
   - **Time Awake (6.125%)**: Inverse penalty for total nocturnal wakefulness / interruptions.
   - **Sleep Fragmentation (3.125%)**: Wake bouts, WASO continuity, and consolidated stage efficiency.
   - **Recent Sleep Trend (3.0%)**: Current night duration vs. trailing 7-day average sleep duration.
3. **Body Balance (25% Base Weight)**
   - **Body Temperature Deviation (12%)**: Evaluates skin/body temperature delta from the personal rolling baseline (`±0.2°C` optimal, `>= +1.0°C` caps overall score `<= 55`).
   - **Respiratory Rate (7%)**: Compares nocturnal breathing rate against personal baseline & clinical `11–20 br/min` zone.
   - **Nighttime Breathing / SpO₂ (6%)**: Blood oxygen stability (`>= 96%` optimal) and delta vs. baseline.

### Dynamic Proportional Sensor Re-Weighting
When a specific wearable lacks optional hardware sensors (e.g., an Apple Watch without continuous skin temp on an older model, or a ring without daytime sedentary HR buckets), missing contributors are flagged `isAvailable = false` with `effectiveWeight = 0`. All active contributors proportionally re-normalize so every wearable receives a fair, calibrated `0–100` score without phantom defaults.

---

## 3. Zero-Egress Data Flow & Backend Parity
- **Edge Function (`supabase/functions/health-engine/`)**:
  - `types.ts`: Added `ReadinessSummary`, `ReadinessPillarScore`, `ReadinessContributor`, and `readiness` field on `DailyHealthSummaryPayload`.
  - `index.ts`: Extended the existing 28-day `health_daily_vitals` query with `spo2`, `respiratory_rate`, `skin_temp_celsius` and added a single scalar 7-day `sleep_asleep_s` projection (`slim_watch` includes `readiness`).
  - `engine.ts`: Added `computeReadiness`, populated `summary.readiness`, `summary.sleep.guidance.verdict.readiness_score`, and per-device `sources_breakdown[device].readiness_score`.
- **Android Health Connect (`HealthConnectManager.kt`)**:
  - Reads `RespiratoryRateRecord` and `SkinTemperatureRecord` **opportunistically** only when already granted by the user—never added to `requiredPermissions`, guaranteeing existing onboarding flows remain non-blocking.

---

## 4. Multi-Platform UI, OS Widgets & Smartwatch Experience
- **Health Hub (`iOS`, `macOS`, `Android`, `WinUI 3`)**:
  - Added dedicated `Readiness` sub-tab (`Overview | Readiness | Sleep | Stress | Vitals | Trends`) featuring the **Readiness Studio** (0–100 hero ring, verdict card, thermal illness cap alert, 3 pillar progress cards, 10 contributor breakdown cards with 28d/7d deltas).
  - Added **Readiness Overview Preview Card** in `Overview` and **Readiness Score (7-Day)** trend card in `Trends`.
  - Preserved the 4 dashboard columns (`Steps | Heart | Sleep | Stress`) on `HealthDashboardCard` / `HealthWidgetControl`, adding a compact `⚡ XX Readiness` header pill that deep-links to `daily://health/readiness`.
  - Updated `SleepVerdictCard` across platforms to surface the real `readiness.score`.
- **Native OS & Desktop Widgets**:
  - **iOS & macOS (`DailyWidgets`)**: New `ReadinessWidget` (Small, Medium, Large + iOS Lock Screen accessories `accessoryCircular`, `accessoryRectangular`, `accessoryInline`) backed strictly by App Group `WidgetDataCoordinator` snapshots, plus compact `⚡ XX` pill inside `CombinedWidget`.
  - **Android (`Jetpack Glance`)**: New `DailyReadinessGlanceWidget` (`DailyReadinessGlanceReceiver`, `daily_readiness_widget_info.xml`) and compact `⚡ XX` badge inside `DailyCombinedGlanceWidget` reading solely from `HealthDataRepository.readinessAnalysis`.
  - **Windows 11 (`Daily.WinUI` + `Daily.WidgetsHost`)**: New `DesktopWidgetType.Readiness` (`DesktopReadinessWidgetView`) registered across `Daily.WidgetsHost.csproj`, `DesktopWidgetViewFactory`, tray menu, `TaskbarGlanceFlyoutControl`, and `AppearanceSettingsPage`, plus compact `⚡ XX` badge inside `DesktopCombinedWidgetView`.
- **Smartwatches (`watchOS` & `Wear OS`)**:
  - Updated `WatchPulseStore.swift` & `WatchPulseRepository.kt` PostgREST slim projections (`readiness_score`, `readiness_status`, `readiness_headline`, `readiness_rec`, `readiness_slp`, `readiness_body`) with zero extra network calls and strict 10-minute TTL caching.
  - Kept `WatchOrbitHubView.swift` & `OrbitHubScreen.kt` powered by real `readinessScore`.
  - Updated `WatchPulseView.swift` (with `.fixedSize(horizontal: true, vertical: false)`) and `PulseScreen.kt` (100% `remember`-memoized strings/colors, `maxLines = 1`, `softWrap = false`, zero scroll allocations) to show `Readiness XX • Status` plus single-line `Rec · Slp · Body` mini-chips.

---

## 5. Verification Summary
- **DailyCore Swift**: `swift test --package-path DailyCore --filter "ReadinessEngineTests|HealthServiceTests|Stress"` -> 48/48 tests passed (`ReadinessEngineTests`, `HealthServiceTests`, `Stress Engine & Models Tests`).
- **Android Kotlin**: `./Android/gradlew -p Android :core-health:testDebugUnitTest --no-daemon` -> `BUILD SUCCESSFUL`.
- **WinUI C#**: `dotnet test Tests/Daily.Health.Tests/Daily.Health.Tests.csproj` -> 21/21 passed.
