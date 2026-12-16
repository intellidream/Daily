# Smartwatch Dashboard Cockpit Architecture 2026

## Executive Summary
To eliminate excessive horizontal swiping when glancing at daily metrics or logging frequent actions from the wrist, we introduced a sleek, zero-egress **Dashboard Cockpit Screen** as **page 0** (the primary landing screen) across both **watchOS** (*Apple Watch Ultra 2*) and **Wear OS** (*Google Pixel Watch 5* / *OnePlus Watch 3*).

All metrics, progress rings, and device shortcuts hydrate directly from local memory/disk caches (`< 1 ms`), adding **zero Supabase network egress**, **zero background WebSocket wakeups**, and maintaining **60/120 Hz zero-allocation scroll fluidity**.

---

## 1. Navigation & Page Index Map (`0..7`)

Inserting the Dashboard at index `0` shifts existing screens by `+1` across both smartwatch platforms:

| Page Index | Screen | watchOS View | Wear OS Composable |
| :---: | :--- | :--- | :--- |
| **`0`** | **Dashboard (Home)** | `WatchDashboardView` | `DashboardScreen` |
| **`1`** | **Bubbles** | `BubblesView` | `BubblesScreen` |
| **`2`** | **Smokes** | `SmokesView` | `SmokesScreen` |
| **`3`** | **TagDoS** | `WatchTagdosView` | `TagdosScreen` |
| **`4`** | **Pulse Studio** | `WatchPulseView` | `PulseScreen` |
| **`5`** | **Orbit Context** | `WatchOrbitHubView` | `OrbitHubScreen` |
| **`6`** | **Constellation / Mesh** | `WatchConstellationView` | `ConstellationScreen` |
| **`7`** | **About / Settings** | `AboutView` | `AboutScreen` |

### Deep-Link & Complication Alignment
- [`WaterComplicationService.kt`](file:///Users/mihai/Source/Daily/WearOS/app/src/main/java/com/intellidream/daily/wearos/presentation/complication/WaterComplicationService.kt): Updated tap intent extra `"page"` from `0` → `1` (opens **Bubbles**).
- [`SmokesComplicationService.kt`](file:///Users/mihai/Source/Daily/WearOS/app/src/main/java/com/intellidream/daily/wearos/presentation/complication/SmokesComplicationService.kt): Updated tap intent extra `"page"` from `1` → `2` (opens **Smokes**).
- Direct non-animated jumps (`selectedTab = dest` on watchOS and `pagerState.scrollToPage(dest)` on Wear OS) ensure navigating from Dashboard (`0`) to Constellation (`6`) or Orbit (`5`) never briefly activates intermediate pages (`1..4`), preventing stray network syncs.

---

## 2. Dashboard Modules & At-a-Glance Ergonomics

1. **Bubbles Card (Hydration + One-Tap Quick Add)**:
   - **Left Interactive Zone** (`onNavigate(1)`): Mini 30dp/30pt dual-arc progress ring (Cyan water + Orange coffee), total `ml` today (`waterTotalToday`), and percentage of `waterGoal`.
   - **Right Isolated Action Button**: One-tap `+150` ml water log (`Small Water`) invoking `logWater(150, "Small Water", dayOffset: 0)` with haptic confirmation, instant local/bucket/complication/widget update, and background `OfflineSyncManager` enqueue.

2. **Smokes Card (Daily Tracking + Dual Quick Add)**:
   - **Top Interactive Zone** (`onNavigate(2)`): Mini 30dp/30pt remaining-allowance ring, total count vs `smokesBaseline`, cig/heat breakdown (`Xc · Yh`), and canonical English craving-free timer (`formattedTimeSinceLastSmoke` / `getFormattedTimeSinceLastSmoke()`).
   - **Bottom Two-Button Row**: Full-width split ergonomic action pills (`maxLines = 1, softWrap = false` / `fixedSize`):
     - **`+1 Cig`** → logs `"Cigarette"`
     - **`+1 Heat`** → logs `"Heated Tobacco"`

3. **Constellation / Mesh Dual Shortcut Card**:
   - **Left Primary Shortcut (Last Controlled Device)**: Displays the persisted last remote device controlled from the watch (platform icon + display name + live/control subtitle). Tapping immediately jumps to Constellation (`page 6`) and auto-opens that device's control sheet/dialog (`pendingAutoOpenDevice`). Falls back cleanly to the first non-local cached device or `"Orbit Mesh"` if none has been controlled yet.
   - **Right Compact Action Pill (`Mesh`)**: Tapping opens the Constellation fleet list screen (`page 6`) without auto-opening a target modal.

4. **TagDoS Card** (`onNavigate(3)`):
   - Shows total active pills count (`activePills.count`) plus the highest-priority driving stream badge (`S1`–`S5`) and driving pill text (or `"All streams clear ✓"`).

5. **Pulse Studio Card** (`onNavigate(4)`):
   - Displays Readiness/Sleep score (with semantic color coding), sleep duration, Autonomic Stress score, and today's steps from cached `WatchPulseStore` / `WatchPulseRepository`.

6. **Orbit Context Card** (`onNavigate(5)`):
   - Shows current diurnal temperature + weather condition and cached Smart Ledger net worth in **Lei** and **EUR**.

---

## 3. Constellation "Last Controlled Device" Architecture (Zero Egress)

To avoid waking the Constellation WebSocket/Presence channel while browsing the Dashboard:
- **watchOS** ([`WatchConstellationStore.swift`](file:///Users/mihai/Source/Daily/WatchOS/DailyWatch/DailyWatch%20Watch%20App/WatchConstellationStore.swift)):
  - Introduced `WatchLastControlledDevice` persisted synchronously under `watch_orbit_last_controlled_device_v1` in `UserDefaults.standard`.
  - Recorded automatically whenever a user opens a remote device sheet in [`WatchConstellationView.swift`](file:///Users/mihai/Source/Daily/WatchOS/DailyWatch/DailyWatch%20Watch%20App/WatchConstellationView.swift) or sends a targeted command in `sendBroadcast(_:)`.
  - `pendingAutoOpenDevice` triggers `WatchTargetControlSheet` as soon as `WatchConstellationView` becomes active on page `6`.
- **Wear OS** ([`WatchConstellationRepository.kt`](file:///Users/mihai/Source/Daily/WearOS/app/src/main/java/com/intellidream/daily/wearos/data/WatchConstellationRepository.kt)):
  - Introduced `WearLastControlledDevice` (`@Immutable @Serializable`) persisted under `wear_orbit_last_controlled_device_v1` in `daily_prefs`.
  - Recorded whenever tapping a remote device card in [`ConstellationScreen.kt`](file:///Users/mihai/Source/Daily/WearOS/app/src/main/java/com/intellidream/daily/wearos/presentation/constellation/ConstellationScreen.kt) or calling `sendBroadcast(cmd)`.
  - `pendingAutoOpenDevice` triggers the control `Dialog` upon arriving on page `6` (`LaunchedEffect(isPageActive, pendingAutoOpen)`), seamlessly upgrading to live Presence data once connected.

---

## 4. Performance, Egress & Release Delivery Verification

| Platform / Watch | Build Configuration | Delivery & Runtime Verification |
| :--- | :--- | :--- |
| **Wear OS (`Google Pixel Watch 5`)** | `cd WearOS && ./gradlew assembleRelease` (R8 minified & shrunk) | **DEPLOYED & VERIFIED LIVE** — Installed `app-release.apk` via wireless ADB (`adb-67301WRDTW62DP-gJvUqS._adb-tls-connect._tcp`), cold-launched `MainActivity` (`TotalTime: 961 ms`, running `PID 27694`, 0 `AndroidRuntime:E` errors). |
| **watchOS (`Apple Watch Ultra 2`)** | `xcodebuild -project WatchOS/DailyWatch/DailyWatch.xcodeproj -scheme "DailyWatch Watch App" -destination generic/platform=watchOS -configuration Release build` | **INSTALLED** (`DailyWatch Watch App.app` installed via `xcrun devicectl` to `00008310-001B192A3698A01E`, bundle `com.intellidream.daily.watchkitapp`). Automatic launch was declined because the watch wrist-locked (`CoreDeviceError 10002`); ready to open manually on the watch. |
| **Wear OS (`OnePlus Watch 3`)** | Same signed R8 Release APK (`WearOS/app/build/outputs/apk/release/app-release.apk`) | **OFFLINE AT DEPLOY TIME** — Not discoverable via `adb devices` or `adb mdns services` during this session; APK ready for immediate `adb install -r` once Wi-Fi ADB is awakened on OPW3. |
