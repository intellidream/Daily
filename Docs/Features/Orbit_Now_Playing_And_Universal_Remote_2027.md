# Orbit Now Playing & Universal Remote (2027)

## Overview
**Orbit Now Playing & Universal Remote** unifies media playback visibility and remote control across the entire DayOne ecosystem through the existing **Orbit Constellation** Realtime Presence + Broadcast bus (`orbit_remote:<user_id>`).

- **Zero DB migrations / zero Postgres egress:** `now_playing` travels strictly inside ephemeral Realtime Presence payloads (never written to `public.orbit_devices`).
- **Omitted when idle:** `now_playing` is `null` / omitted whenever nothing is playing or paused, adding 0 extra bytes in idle state.
- **100% backwards compatible:** Legacy clients ignore or safely decode missing `now_playing` as `null`.
- **Clean App Sandbox posture:** macOS and iOS require zero extra permissions or private APIs (`MediaRemote` is intentionally unused).

---

## Wire Contract (`OrbitNowPlaying`)

Added to `OrbitPresencePayload` and `OrbitConstellationDevice` in both:
- `Models/OrbitConstellationModels.cs`
- `DailyCore/Sources/DailyCore/Models/OrbitConstellationModels.swift`

```json
"now_playing": {
  "title": "Bohemian Rhapsody",
  "artist": "Queen",
  "app": "Spotify",
  "status": "playing",
  "updated_at_ms": 1767326400000
}
```

### Priority Selection (`SelectActiveMediaDevice` / `selectActiveMediaDevice`)
1. Only considers online devices (`IsOnline == true`) with non-empty `NowPlaying.Title`.
2. Respects `preferredDeviceKey` if still online and active.
3. Prefers `"playing"` over `"paused"`.
4. Breaks ties by `updated_at_ms` descending, then local device.

### Existing Commands Reused
- `media_toggle` (`op`: `"previous"` | `"play_pause"` | `"next"` | `"play"` | `"pause"`)
- `volume_set` (`level` / `delta` / `muted: "toggle"`)
- `lock_device`, `slide_step`, `find_ping`, `haptic_nudge`, `loreen_veil_set`

---

## Phase 1 — Implemented & Verified (Desktops: Linux, macOS, Windows)

### Linux (`Daily.Linux`)
- **`Services/LinuxOrbitConstellationService.cs`:** Reads active `Playing`/`Paused` MPRIS2 player (`Spotify`, `Chrome`, `Brave`, `Firefox`, `VLC`, `mpv`, etc.) into `OrbitNowPlaying` on Presence publish; pushes updated Presence ~350ms after local or remote media/volume commands via `NotifyLocalMediaChangedAsync()`.
- **`Views/OrbitView.axaml(.cs)`:** Added auto-active **`FleetNowPlayingBanner`** (hidden when idle, with `Switch ›` when >1 device has active media), per-device `♪ Title — Artist · App` line, and capability-gated remote chips (`CanMedia` → `⏮ ⏯ ⏭`, `CanVolume` → `Vol - / Mute / Vol +`, `CanLock` → `Lock`).
- **`Views/GlanceWindow.axaml(.cs)`:** Removed static `"No MPRIS2 player"` placeholder and always-visible buttons; replaced with dynamic auto-hide **`GlanceNowPlayingRow`** (shows local MPRIS2 or remote Orbit peer media with `⏮ ⏯ ⏭` + `Mute`).

### macOS (`DailyCore` + `MacOS/Daily`, pure App Sandbox)
- **`Views/Constellation/ConstellationPopoverView.swift`:** Added auto-active `nowPlayingBanner` (liquid glass + LCARS, device cycling, 1-tap `⏮ ⏯ ⏭` + volume chips when `canVolume`) and compact per-device `music.note` line.
- **`Views/MenuBar/MenuBarCompanionView.swift`:** Added dynamic auto-hide Now Playing strip inside `constellationQuickRow` (zero dead space when idle; routes commands cleanly over Orbit).
- No entitlements or Xcode project changes required.

### Windows (`WinUI/Daily.WinUI`)
- **`Services/WindowsSystemRemoteController.cs`:** Added `ReadCurrentNowPlayingAsync()` via `GlobalSystemMediaTransportControlsSessionManager` (prefers playing session, prettifies `Spotify`/`Brave`/`Edge`/`Chrome`/`Firefox`/`VLC`/`Media Player`/`Apple Music`).
- **`Services/OrbitConstellationService.cs`:** Added GSMTC event watchers (`CurrentSessionChanged`, `MediaPropertiesChanged`, `PlaybackInfoChanged`) with 1.5s debounce, cached `_cachedNowPlaying`, Presence publish on heartbeat + ~350ms after `media_toggle`.
- **`Controls/ConstellationPanelControl.xaml(.cs)`:** Added auto-active `NowPlayingBanner` (`Switch ›`, `⏮ ⏯ ⏭`, `Vol − / 🔇 / +`, LCARS styled) and per-device `♪` line.
- **`Controls/TaskbarGlanceFlyoutControl.xaml(.cs)`:** Added dynamic auto-hide `GlanceNowPlayingRow` inside the Constellation quick glance tile.

---

## Verification (Phase 1)
- **DailyCore:** `swift test --package-path DailyCore --filter OrbitConstellationTests` — **`11/11` passed** (including `testNowPlayingWireRoundTripAndActiveDeviceSelection`).
- **macOS:** `xcodebuild -project MacOS/Daily.xcodeproj -scheme Daily -configuration Debug -destination 'platform=macOS' build` — **`BUILD SUCCEEDED`** (native `Apple Development` signature + `DailyWidgetsExtension.appex` validated).
- **Linux:** `./Linux/scripts/build-linux.sh all` (`0 Error(s)`, `0` warnings in modified files, `53M` ARM64 + x64); deployed to `HUNNICUT` (`PID 1998147`, `NO_CRASH_LOG`, `ZERO_UI_WARNINGS`); verified live `orbit_np_linux.png` (capability-gated chips: Linux full, macOS volume-only, iOS clean) and `glance_np_linux.png` (clean idle `Orbit Mesh · 2 online`, zero `"No MPRIS2 player"`).
- **Windows:** Pulled & built ARM64 on `Windows 11` VM after push (see commit log / reply).

---

## Roadmap — Phase 2 (Mobile & Watches)
1. **Android (`core-model` + `core-network` + `OrbitSystemRemoteController.kt` + `ConstellationSheet.kt`):** Wire `now_playing` in Kotlin wire contract, read `MediaMetadata` from active `MediaSessionManager` controller (opt-in `OrbitMediaListenerService`), and add the auto-active Now Playing banner.
2. **iOS (`ConstellationSheetView.swift`):** Render the auto-active Now Playing banner & per-device line controlling Spotify/YouTube Music/MPRIS/GSMTC peers (pure sandbox controller — zero private APIs).
3. **watchOS & Wear OS:** Add compact wrist Now Playing strip & 1-tap `⏯ / ⏭ / Vol` controls for active fleet devices.
