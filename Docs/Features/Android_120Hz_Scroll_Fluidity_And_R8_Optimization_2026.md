# Android 120Hz Scroll Fluidity, R8 Minification & RenderThread Optimization (Dec 2026)

## Overview
Comprehensive four-wave performance engineering pass on the Android (`Android/`) codebase to achieve consistent 120Hz scrolling fluidity (`< 8.33ms` UI/GPU frame budget on Pixel 9 Pro & Galaxy Z Fold 8), dramatically reduce APK footprint via R8 minification and resource shrinking, eliminate Compose recomposition storms and RenderThread stalls, and preserve 100% functional parity, zero Supabase Egress impact, and zero changes to other platforms (`iOS/`, `MacOS/`, `WinUI/`, `WatchOS/`, `WearOS/`, `DailyCore/`).

---

## Root-Cause Diagnosis

1. **Unminified Debug ART Execution (`run-from-apk`, 30M–35M APK, Compose BOM `2024.05.00`):**
   - Running `app-debug.apk` with `isDebuggable = true`, `isMinifyEnabled = false`, and uncompiled JIT/interpreter ART execution (`[status=run-from-apk]`) inflated per-frame Kotlin/Compose overhead and caused p99 frame spikes up to `101ms–500ms`.
   - `compose-stability.conf` was not configured for repository/domain classes, leaving `appSettings`, `habitsRepository`, and `java.time.*` models unstable or unskippable during scroll.
2. **Pull-to-Refresh & Nested Scroll Allocations:**
   - All 7 major screens used Material3 `1.2` `PullToRefreshContainer` with `.nestedScroll(...)` and `verticalOffset > 0.5f` composition reads on every scroll pixel.
3. **Dashboard & Foldable Recomposition Storms:**
   - `DashboardView` subscribed to unused `habitsRepository` `StateFlow`s at the top level, recomputed widget rows un-memoized, used `LazyColumn` over only ~7 heterogeneous dashboard rows (triggering view-node churn during fast flings), and always composed `DropdownMenu` per widget card even when closed.
   - `DailyFoldableCompanionPane` used a single `LazyColumn` collecting 15+ repository flows at pane scope instead of isolated collector sections.
   - `CosmosDashboardCard` ran `AstronomyService` stereographic star/planet math inside `Canvas.onDraw` on every frame.
   - `MonkeyMascotView` read `breatheScale.value` and `earWiggle` directly in composition instead of inside `Modifier.graphicsLayer {}`.
   - `MainActivity.onResume()` launched widget updates and sync work on `Dispatchers.Main`.
4. **GPU / RenderThread & Offscreen Layer Pressure:**
   - `GlassCard` / `Modifier.liquidGlass` drew `.shadow(8.dp)` on dark glass cards (expensive blur/ambient shadow geometry per card), clipped twice (`GlassCard` + `liquidGlass`), and allocated `Brush.linearGradient` + `Color` lists on recomposition.
   - `TagdosNotesDashboardCard` used `CompositingStrategy.Offscreen` + `BlendMode.DstIn` per visible row, `.fillMaxSize()` (unsafe inside `verticalScroll`), and per-call `SimpleDateFormat` allocation.
   - `WeatherDetailView` applied `Modifier.blur(18.dp)` (`RenderEffect` pass) behind the ambient icon.
   - `DailyAsyncImage` re-wrapped `bitmap.asImageBitmap()` in composition and loaded news favicons/thumbnails and dashboard avatar without bounded `targetWidth`/`targetHeight`.
5. **Secondary Hubs & Background Contention:**
   - `HealthDataRepository` ran state rebuilds on `Dispatchers.Main` (`withContext(Dispatchers.Main)`) alongside a non-thread-safe `isoDateFormatter`.
   - `HealthMainView` (27 top-level `collectAsState()` calls) and `FinancesMainView` collected inactive tab flows at screen root, recomposing inactive tabs.
   - `NewsFeedView` lacked `contentType` hints and scanned `readLater`/`favorite` lists linearly per card.

---

## Implemented Changes (Waves 1–4)

### Wave 1 — Build Optimization, Compose BOM `2025.05.00`, Stability & `PullToRefreshBox`
- **`Android/app/build.gradle.kts` & `Android/core-designsystem/build.gradle.kts`**:
  - Added `debugOptimized` buildType (`initWith(release)`, `applicationIdSuffix = ".debug"`, debug keystore signing so Trapper/RADAR retain local Room DB & auth session without data loss, `isMinifyEnabled = true`, `isShrinkResources = true`, `isDebuggable = false`, R8 optimization).
  - Enabled `isMinifyEnabled = true` and `isShrinkResources = true` on `release`.
  - Wired `composeCompiler { stabilityConfigurationFiles.add(...) }` pointing to `Android/compose-stability.conf`.
- **`Android/app/proguard-rules.pro`**:
  - Added R8 keep rules for `kotlinx.serialization`, `model`/`database.entity`/`network` classes, Room `_Impl`, Glance widgets & `ActionCallback`s, `HealthSyncWorker` / `tagdos`, `@JavascriptInterface`, Supabase/Ktor, and Android Health Connect.
- **`Android/compose-stability.conf`**:
  - Marked `com.intellidream.daily.model.*`, repositories/services, `java.time.*`, `SimpleDateFormat`, and `DecimalFormat` as stable/skippable for the Compose compiler.
- **`Android/gradle/libs.versions.toml`**:
  - Upgraded `composeBom` from `2024.05.00` to `2025.05.00` (bringing Compose Compiler strong skipping, slot/modifier optimizations, and Material3 `1.3.x` `PullToRefreshBox`).
- **Pull-to-Refresh Migration (7 Screens)**:
  - Migrated `DashboardView.kt`, `HealthMainView.kt`, `HabitsMainView.kt`, `NewsFeedView.kt`, `TagdosNotesHubView.kt`, `WeatherDetailView.kt`, and `FinancesMainView.kt` from `PullToRefreshContainer` + `.nestedScroll(...)` to Material3 `1.3` `PullToRefreshBox` + `PullToRefreshDefaults.Indicator`.

### Wave 2 — Dashboard, Foldable Companion & Main-Thread Relief
- **`DashboardView.kt`**: Removed 4 unused `habitsRepository` collectors, adopted `collectAsStateWithLifecycle()`, memoized `visibleWidgets`/`rows`/`leftRows`/`rightRows`, switched the short widget grid from `LazyColumn` to `Column + verticalScroll(rememberScrollState())` with explicit `key(row.id)`, and guarded `DropdownMenu` composition behind `if (isExpanded)`.
- **`CosmosDashboardCard.kt`**: Moved stereographic projection calculations (`AstronomyService`) out of `Canvas` into `remember(latitude, longitude, minuteBucket)` (`ProjectedSkyDot`) and memoized `qualityColor`.
- **`MonkeyMascotView.kt`**: Deferred `breatheScale.value` and `earWiggle` animation reads into `Modifier.graphicsLayer { ... }`.
- **`MainActivity.kt`**: Switched collectors to `collectAsStateWithLifecycle()` and offloaded `onResume()` widget refresh (`WidgetUpdateHelper.updateAllWidgets`), `newsRepository.refreshIfStale()`, and `smartLedgerRepository.syncWithCloud()` onto `Dispatchers.IO`.
- **`DailyFoldableCompanionPane.kt`**: Switched to `Column + verticalScroll(rememberScrollState())` and split the pane into isolated collector sections (`CompanionHeaderSection`, `CompanionRingsHeroSection`, `CompanionCoPilotSection`, `CompanionSpotlightSection`) using `collectAsStateWithLifecycle()`.

### Wave 3 — GPU / RenderThread & Image Pipeline
- **`GlassCard.kt` (`core-designsystem`)**:
  - Pre-allocated top-level `Brush.linearGradient` and base color instances (`glassGradientBrush`), removed dark-mode `.shadow(8.dp)` while keeping the `1.dp` specular border and gradient, and consolidated clipping via `liquidGlassSurface` to eliminate double `.clip(shape)`.
- **`TagdosNotesDashboardCard.kt`**:
  - Replaced `.fillMaxSize()` with explicit `cardHeight` (`.fillMaxWidth().height(cardHeight)` matching Small `155.dp`, Wide `160.dp`, Tall/Large `324.dp`) for clean measurement inside `verticalScroll`.
  - Switched collectors to `collectAsStateWithLifecycle()`.
  - Converted `formatReminderTime` to `ThreadLocal<SimpleDateFormat>`.
  - Replaced `CompositingStrategy.Offscreen` + `BlendMode.DstIn` offscreen render-target pass with a lightweight static gradient scrim (`TagdosActionFadeBrush`) behind `DashboardQuickActions`.
- **`WeatherDetailView.kt`**: Replaced `.blur(18.dp)` with a single-pass `Brush.radialGradient` glow inside `CircleShape`.
- **`DailyAsyncImage.kt`, `NewsArticleCard.kt`, `HeaderGreetingView.kt`**: Memoized `bitmap?.asImageBitmap()` in `remember(bitmap)` and bounded decode targets (`64x64` favicons, `280x280` news thumbnails, `144x144` header avatar).

### Wave 4 — Secondary Screens, Lifecycle Collection & Threading
- **`HealthDataRepository.kt`**: Converted `isoDateFormatter` to `ThreadLocal<SimpleDateFormat>` and moved 5 `withContext(Dispatchers.Main)` blocks (`fetchRemoteSummarySilentlyForSelectedDate`, `moveDevicePriority`, `saveDevicePriorityOrder`, `resetDevicePriorityOrder`) onto `Dispatchers.Default`.
- **`HealthMainView.kt`**: Scoped 20+ health telemetry `StateFlow`s out of the root screen into active sub-tab wrappers (`HealthOverviewTabContent`, `HealthReadinessTabContent`, `HealthSleepTabContent`, `HealthStressTabContent`, `HealthVitalsTabContent`, `HealthTrendsTabContent`) plus `HealthLoadingOverlay`, all using `collectAsStateWithLifecycle()`.
- **`FinancesMainView.kt`**: Scoped `macroIndicators`, `heatmapData`, `watchlistQuotes`, `parsedLedger`, and `rawText` collectors into their active sub-tab / editor sheet using `collectAsStateWithLifecycle()`.
- **`NewsFeedView.kt`**: Adopted `collectAsStateWithLifecycle()`, added `contentType` (`"story_cluster"`, `"news_article"`) on `LazyColumn.items`, and memoized `readLaterLinks` / `favoriteLinks` as `HashSet<String>` for `O(1)` membership lookup.
- **Dashboard Cards & `HourlyForecastCarousel.kt`**: Switched `HealthDashboardCard`, `HabitsDashboardCard`, `NewsDashboardCard`, `FinancesDashboardCard`, `StressDashboardCard`, and `PrismDashboardCard` to `collectAsStateWithLifecycle()`; memoized `SimpleDateFormat("h a")` in `HourlyForecastCarousel.kt`.

---

## BEFORE vs AFTER Benchmarks (Physical Devices)

### Google Pixel 9 Pro ("Trapper") — `dumpsys gfxinfo com.intellidream.daily.debug`

| Metric | BEFORE (`app-debug.apk`) | AFTER (`app-debugOptimized.apk`) | Delta / Improvement |
| --- | --- | --- | --- |
| **APK Size** | `30M` (pre-upgrade) / `35M` (post-BOM debug) | **`6.9M`** | **-80.3%** vs `35M` (-77.0% vs `30M`) |
| **Package Flags** | `DEBUGGABLE HAS_CODE ...` | `HAS_CODE ...` (non-debuggable) | Production R8 + JIT elimination |
| **ART Dexopt State** | `run-from-apk` | **`arm64: [status=speed]`** | Full native AOT compilation |
| **Total Frames Measured** | `1460` | `329` (10-swipe active scroll) | Smooth 120Hz stress test |
| **Janky Frames** | `105 (7.19%)` | **`2 (0.61%)`** | **-91.5% jank rate** |
| **Janky Frames (legacy)** | `351 (24.04%)` | **`8 (2.43%)`** | **-89.9% legacy jank** |
| **50th Percentile Frame Time** | `7ms` | `8ms` | Well within 120Hz (`8.33ms`) budget |
| **90th Percentile Frame Time** | `20ms` | **`10ms`** | **2.0x faster** |
| **95th Percentile Frame Time** | `28ms` | **`11ms`** | **2.55x faster** |
| **99th Percentile Frame Time** | `101ms` (outliers to `500ms`) | **`17ms`** (0 outliers `> 34ms`) | **5.94x faster** |
| **Missed Vsync** | `51` | **`0`** | **100% eliminated** |
| **Slow UI Thread** | `98` | **`0`** | **100% eliminated** |
| **Slow Issue Draw Commands** | `73` | **`2`** | **-97.3%** |
| **GPU 50th / 90th / 95th / 99th** | `5ms / 7ms / 7ms / 10ms` | **`4ms / 7ms / 7ms / 8ms`** | Sub-8.33ms through p99 |

*(Warm-up + launch session before explicit reset on Trapper across `535` frames also measured `2 (0.37%)` janky frames and `p99 = 15ms`.)*

### Verification Summary
- **Unit Tests:** `./Android/gradlew -p Android testDebugUnitTest` -> `BUILD SUCCESSFUL`.
- **Debug Build:** `./Android/gradlew -p Android assembleDebug` -> `BUILD SUCCESSFUL` (`35M`).
- **R8 Optimized Build:** `./Android/gradlew -p Android assembleDebugOptimized` -> `BUILD SUCCESSFUL` (`6.9M`).
- **Pixel 9 Pro ("Trapper"):** Installed `app-debugOptimized.apk`, ART-compiled (`status=speed`), verified Dashboard + Tagdos + Prism UI hierarchy via `uiautomator dump` (zero card collapse), captured `dumpsys gfxinfo`, and confirmed zero crashes/R8/serialization errors in `logcat`.
- **Samsung Galaxy Z Fold 8 ("RADAR"):** Installed `app-debugOptimized.apk`, ART-compiled (`status=speed`), cold-launched (`LaunchState: COLD`, `TotalTime: 113 ms`), and confirmed zero crashes/R8/serialization errors in `logcat`.
- **Supabase Egress & Cross-Platform Isolation:** Zero query cadence, TTL, Realtime, or non-Android files were modified.
