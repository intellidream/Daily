# Orbit Constellation — Cross-Device Presence, Continuity & Remote Control Architecture (2026)

**Date:** December 14, 2026  
**Status:** Milestones 1–4 Implemented & Verified Across All 6 Core Platforms (`DailyCore`, `macOS`, `iOS`, `Android`, `Windows 11`, `watchOS`, `Wear OS`)  
**Target Platforms (6 Core Native):** `iOS` (+ Foldable `SimulaDuo`), `macOS` (100% App Sandbox / Mac App Store Safe), `Android` (+ Foldable `Galaxy Z Fold 8`), `Windows 11` (`WinUI 3` ARM64/x64), `watchOS` (`Apple Watch Ultra 2`), `Wear OS` (`Google Pixel Watch 5` / `OnePlus Watch 3`)  
**Out of Scope:** `ZeppOS` and `HarmonyOS` are intentionally excluded to concentrate reliability, latency, and security on the 6 core native platforms.

---

## 1. Executive Summary & Market Context

Unlike single-vendor walled gardens (**Apple Continuity**) or single-direction LAN utilities (**KDE Connect**, **Unified Remote**, **Microsoft Phone Link**), **Orbit Constellation** unifies a heterogeneous 6-platform fleet (`iPhone`, `Pixel / Galaxy Z Fold`, `macOS`, `Windows 11`, `Apple Watch Ultra 2`, `Pixel Watch 5 / OnePlus Watch 3`) over one shared **Control Plane** built directly on Orbit's existing **Supabase Realtime**, **Presence**, and **APNs/FCM Push** infrastructure.

### Core Architectural Pillars
1. **Presence 2.0 (`Orbit Constellation`)**: Real-time awareness of every device's activity state (`active`, `idle`, `locked`, `background`, `offline`), battery % and charging state, active Orbit module, active Prism/News handoff context, Loreen Veil posture, and opt-in capabilities.
2. **Orbit Continuity (100% Store-Safe)**: Instant cross-brand **Global Loreen Veil** ("Privacy Panic Switch"), **Prism Beam** ("Send to Screen"), **Orbit Drop** (Clipboard / Link / Note handoff), **Ambient Handoff Banner**, and **Screen Director**.
3. **Wake-Up & Offline Delivery (M2)**: Edge Function `orbit-remote-dispatch` using **APNs HTTP/2 `.p8` (ES256)** for Apple (`iOS`, `watchOS`, `macOS`, plus **Live Activities**) and **FCM HTTP v1** for Android & Wear OS — enabling **Cross-Brand Find My Device** and **Battery Guardian**.
4. **System Remote & Watch Command Deck (M3)**: Native OS controls respecting each platform's security boundary (Windows 11 `runFullTrust` full media/volume/lock/slides; macOS 100% App Sandbox native CoreAudio volume/mute + lock detection + optional Shortcuts; Android opt-in `NotificationListenerService` media; watchOS Digital Crown / Wear OS Rotary Bezel control).

---

## 2. 100% macOS App Sandbox Compliance Matrix

The `macOS` app (`MacOS/Daily/Daily.entitlements`) MUST remain `com.apple.security.app-sandbox = true` and signed with `DEVELOPMENT_TEAM = 7LZ9ZT2Z5B` for full **Mac App Store** compatibility.

| Capability on macOS | Sandbox Status | Implementation Mechanism | Store Review Notes |
| :--- | :---: | :--- | :--- |
| **Master Volume & Mute** | ✅ **Allowed** | Public `CoreAudio` (`AudioObjectSetPropertyData` / `kAudioHardwarePropertyDefaultOutputDevice`) | Fully public API; zero special entitlements required. |
| **Presence State (`active`/`idle`/`locked`/`sleeping`)** | ✅ **Allowed** | `NSWorkspace.screensDidSleepNotification`, `DistributedNotificationCenter` (`com.apple.screenIsLocked`), `CGEventSource.secondsSinceLastEventType` | Read-only state observation; zero input tapping. |
| **Battery & Charging** | ✅ **Allowed** | `IOKit.ps` (`IOPSCopyPowerSourcesInfo`) | Standard power source query. |
| **Find My Mac Alarm** | ✅ **Allowed** | `AVAudioPlayer` + temporary CoreAudio volume boost + `UNUserNotificationCenter` | Public APIs. |
| **Clipboard Read/Write** | ✅ **Allowed** | `NSPasteboard.general` triggered strictly on explicit user action | Zero silent background pasteboard polling. |
| **Prism Beam / Screen Director / Loreen Veil** | ✅ **Allowed** | In-app `OrbitConstellationService` + `GroupDefaults` (`7LZ9ZT2Z5B.group.com.intellidream.daily`) | Zero Keychain prompts. |
| **Global `Now Playing` scraping (`MediaRemote`)** | ❌ **Blocked** | Private framework (`MediaRemote.framework`) | **Never link** — instant Mac App Store rejection. |
| **Synthetic global input (`CGEventPost`)** | ❌ **Avoided** | Requires Accessibility TCC & causes App Store rejections for non-assistive apps | Deferred to Windows `runFullTrust` or user-configured Apple Shortcuts. |
| **Lock Mac / Sleep / DND** | ⚠️ **Optional Opt-In** | Native **App Intents** + user-configured optional `shortcuts://run-shortcut?name=...` | Must be strictly optional (not core-dependent) to pass App Review. |

---

## 3. Platform Target Capabilities Matrix (M1–M4)

| Platform | Target Role | M1 (Continuity & Presence) | M2 (APNs/FCM Push) | M3 (System Remote) |
| :--- | :---: | :--- | :--- | :--- |
| **Windows 11** (`runFullTrust`) | **Full Target** | Presence (`active`/`idle`/`locked` via `SessionSwitch` + `GetLastInputInfo`), Battery (`GetSystemPowerStatus`), Global Loreen Veil, Prism Beam, Orbit Drop, Screen Director | WebSocket / Windows Toast notifications | Global Media (`GSMTC`), Master Volume/Mute (`IAudioEndpointVolume`), `LockWorkStation()`, Sleep, Presentation/Mute (`SendInput`) |
| **macOS** (100% Sandbox) | **App + Audio Target** | Presence (`active`/`idle`/`locked`/`sleeping`), Battery (`IOKit.ps`), Global Loreen Veil, Prism Beam, Orbit Drop, Screen Director | APNs (`macOS` bundle) | Master Volume/Mute (`CoreAudio`), Find My Mac alarm, Optional user Shortcuts (`Lock`/`Sleep`/`Focus`) |
| **Android** (Phone + Foldable) | **App + Opt-In OS Target** | Foreground Presence, Battery (`BatteryManager`), Global Loreen Veil, Prism Beam, Orbit Drop, Screen Director | High-priority FCM HTTP v1 (Find My Phone ring on alarm stream, offline Beam/Drop) | Opt-in `NotificationListenerService` (`MediaSessionManager`), Media/Ringer/DND (`AudioManager`) |
| **iOS** (iPhone + Foldable) | **App Target + Push/LiveActivity** | Foreground Presence, Battery (`UIDevice`), Global Loreen Veil, Prism Beam, Orbit Drop, Screen Director | APNs (interactive notifications, Find iPhone alert, offline Beam/Drop) | **Live Activities** (Dynamic Island for Synced Focus / Breathing) + interactive push actions |
| **watchOS** (`Ultra 2`) & **Wear OS** (`Pixel Watch 5` / `OnePlus Watch 3`) | **Primary Controller + Light Target** | **On-demand Presence/Control ONLY while screen active** (0 background WebSocket), Global Loreen Veil, Screen Director, Quick Note Drop | APNs (`watchOS`) / FCM (`Wear OS`) for Find Watch & urgent nudges | **Digital Crown / Rotary Bezel** volume & slide control, haptic `ack`, Ultra 2 Action Button / Wear OS Tile, Synced Breathing Haptics (M4) |

---

## 4. Canonical Supabase Schema (`supabase/migrations/20261213000001_orbit_constellation_m1.sql`)

### 4.1 `public.orbit_devices`
Durable fleet registry (paired/seen devices per `user_id`, keyed deterministically by `(user_id, device_key)`):
- `id uuid PRIMARY KEY DEFAULT gen_random_uuid()`
- `user_id uuid NOT NULL REFERENCES auth.users(id) ON DELETE CASCADE`
- `device_key text NOT NULL` (`UNIQUE(user_id, device_key)`)
- `display_name text NOT NULL`
- `platform text NOT NULL CHECK (platform IN ('ios', 'android', 'macos', 'windows', 'watchos', 'wearos'))`
- `form_factor text NOT NULL CHECK (form_factor IN ('phone', 'foldable', 'desktop', 'watch'))`
- `push_provider text NOT NULL DEFAULT 'none' CHECK (push_provider IN ('apns', 'fcm', 'none'))`
- `push_token text`
- `push_env text NOT NULL DEFAULT 'production' CHECK (push_env IN ('sandbox', 'production'))`
- `apns_topic text`
- `live_activity_token text`
- `capabilities jsonb NOT NULL DEFAULT '{}'::jsonb`
- `last_battery_pct smallint`
- `last_battery_state text CHECK (last_battery_state IS NULL OR last_battery_state IN ('charging', 'full', 'unplugged', 'unknown'))`
- `last_state text NOT NULL DEFAULT 'offline' CHECK (last_state IN ('active', 'idle', 'locked', 'background', 'offline'))`
- `last_active_module text`
- `last_seen_at timestamptz NOT NULL DEFAULT timezone('utc'::text, now())`
- `is_active boolean NOT NULL DEFAULT true`
- `created_at timestamptz NOT NULL DEFAULT timezone('utc'::text, now())`
- `updated_at timestamptz NOT NULL DEFAULT timezone('utc'::text, now())`

### 4.2 `public.orbit_drops`
Ephemeral 24-hour continuity inbox (only for persistent `prism_beam`, `clipboard_text`, `link`, `quick_note` items when a target is sleeping/offline; **never** used for ephemeral system commands like `lock`, `volume`, `media`, `find_ring`):
- `id uuid PRIMARY KEY DEFAULT gen_random_uuid()`
- `user_id uuid NOT NULL REFERENCES auth.users(id) ON DELETE CASCADE`
- `source_device_key text NOT NULL`
- `source_device_name text NOT NULL`
- `target_device_key text` (`NULL` = broadcast to all user devices)
- `drop_type text NOT NULL CHECK (drop_type IN ('prism_beam', 'clipboard_text', 'link', 'quick_note'))`
- `title text`
- `url text`
- `content_text text`
- `is_consumed boolean NOT NULL DEFAULT false`
- `created_at timestamptz NOT NULL DEFAULT timezone('utc'::text, now())`
- `expires_at timestamptz NOT NULL DEFAULT (timezone('utc'::text, now()) + interval '24 hours')`

### 4.3 Security, Egress & Retention
- Strict RLS on both tables: `FOR ALL TO authenticated` with `(SELECT auth.uid()) = user_id` (`anon` revoked).
- Both tables added to `supabase_realtime` publication for live `orbit_drops` / device registry updates.
- Hourly `pg_cron` job `orbit_drops_prune_expired` deletes `WHERE expires_at < timezone('utc'::text, now())` so table size stays near zero.

---

## 5. Canonical Realtime Wire Contract (`OrbitCommandBus`)

- **Channel**: `orbit_remote:<lowercase_user_id>`
- **Presence Payload (`OrbitPresencePayload`, < 250 bytes, zero sensitive TagDoS/Notes text)**:
  ```json
  {
    "device_key": "macos-7a2b...",
    "display_name": "MacBook Pro",
    "platform": "macos",
    "form_factor": "desktop",
    "state": "active",
    "battery_pct": 84,
    "battery_state": "charging",
    "active_module": "prism",
    "handoff": { "type": "prism_tab", "title": "Article Title", "url": "https://..." },
    "loreen_veil": false,
    "last_interaction_ms": 1765660000000,
    "capabilities": {
      "can_beam": true,
      "can_clipboard": true,
      "can_screen_director": true,
      "can_loreen_veil": true,
      "can_volume": true,
      "can_lock": false,
      "can_find_ring": true
    }
  }
  ```
- **Broadcast Event `"cmd"` (`OrbitRemoteCommand`)**:
  ```json
  {
    "cmd_id": "550e8400-e29b-41d4-a716-446655440000",
    "source_device_key": "watchos-...",
    "source_device_name": "Apple Watch Ultra 2",
    "target_device_key": "all",
    "action": "loreen_veil_set",
    "payload": { "enabled": "true" },
    "issued_at_ms": 1765660000000,
    "ttl_ms": 15000
  }
  ```
- **Broadcast Event `"ack"` (`OrbitCommandAck`)**:
  ```json
  {
    "cmd_id": "550e8400-e29b-41d4-a716-446655440000",
    "device_key": "macos-...",
    "device_name": "MacBook Pro",
    "ok": true,
    "message": "Loreen Veil enabled"
  }
  ```

### Mandatory Safety & Battery Invariants
1. **TTL Guard**: Any command where `now_ms - issued_at_ms > ttl_ms` (5000ms for OS/media/lock, 30000ms for continuity) is discarded silently.
2. **Idempotency / Echo Prevention**: Each client maintains an in-memory ring buffer of the last 100 `cmd_id`s and ignores commands where `source_device_key == localDeviceKey`.
3. **Smartwatch Battery Policy**: `watchOS` and `Wear OS` **MUST NOT** maintain persistent Realtime WebSocket connections in the background. They subscribe **only while the Constellation screen is active on screen**, auto-disconnect after **30 seconds of inactivity**, and immediately unsubscribe on disappear / screen dim.
4. **Loreen Veil Integrity**: Remote `loreen_veil_set` respects the local device's `loreenVeilUnlocked` initiation status.

---

## 6. Roadmap (M1–M4)

- **Milestone 1 (Current — Constellation & Continuity Core)**:
  - `orbit_devices` + `orbit_drops` migration (`pg_cron` 24h cleanup, RLS, Realtime).
  - Presence 2.0 + Fleet Radar across all 6 platforms (`iOS`, `macOS`, `Android`, `Windows 11`, `watchOS`, `Wear OS`).
  - **Global Loreen Veil**, **Prism Beam**, **Orbit Drop**, **Ambient Handoff Banner**, **Screen Director**.
- **Milestone 2 (Push Infrastructure & Cross-Brand Find)**:
  - Supabase Edge Function `orbit-remote-dispatch` (APNs HTTP/2 `.p8` ES256 for `iOS` / `watchOS` / `macOS` + FCM HTTP v1 for `Android` / `Wear OS`).
  - **Cross-Brand Find My Device** (ring iPhone from Pixel Watch 5, ring Pixel/Fold from Apple Watch Ultra 2, ring Mac/PC from any wrist/phone).
  - **Cross-Device Battery Guardian** (low battery & 100% charged nudges routed to the currently *Active Device*).
- **Milestone 3 (System Remote & Watch Command Deck)**:
  - **Windows 11**: `GSMTC` Now Playing + Media, `IAudioEndpointVolume`, `LockWorkStation`, `SendInput` Slides/Mute.
  - **macOS (100% Sandbox)**: `CoreAudio` Volume/Mute + optional user Shortcuts.
  - **Android**: Opt-in `NotificationListenerService` (`MediaSessionManager`), Volume/Ringer/DND.
  - **iOS**: Dynamic Island **Live Activities** for synced Focus/Breathing.
  - **watchOS & Wear OS**: Digital Crown / Rotary Bezel volume & slide controller + haptic `ack` + Ultra 2 Action Button / Wear OS Tile.
- **Milestone 4 (Implemented — Advanced Extensions, Zero Idle Egress)**:
  - **Synced Breathing Haptics** (`synced_breathing` ephemeral Box 4-4-4-4 cadence across `iOS` Live Activity + foreground haptics, `Android` vibration cadence, `Windows 11` visual phase banner, `watchOS` `.directionUp`/`.click`/`.directionDown` wrist haptics, and `Wear OS` `VibrationAttributes.USAGE_ALARM` cadence).
  - **Windows 11 Phi-Silica NPU Remote AI Offload** (`ai_offload_request` / `ai_offload_result` routed to `AIManager` → Qualcomm Phi-Silica NPU → GPU → CPU, invocable from `macOS`, `iOS`, and `Android` with clipboard summarization + response copy card).
  - **Cross-Brand Camera Shutter** (`camera_shutter` `snap` / `3s` timer / `flip` saving directly to `iOS` Photo Library via `AVCaptureSession` and `Android` `Pictures/Orbit` via `Camera2` + `MediaStore`, triggerable from `macOS`, `Windows 11`, `iOS`, `Android`, `watchOS`, and `Wear OS`).
  - **Optional LAN Fast Lane (`_orbit-mesh._tcp.`)** (strictly opt-in, default OFF, SHA-256 same-account token, Bonjour/NsdManager/DNS-SD + 800ms TCP NDJSON first-hop with automatic Realtime fallback; excluded from smartwatches to protect battery).

---

## 7. Milestones 1–4 Implementation & Verification Matrix

> [!IMPORTANT]
> **Cloud Edge Function Deployment (`orbit-remote-dispatch`)**: Created in `supabase/functions/orbit-remote-dispatch/index.ts`. Deploy with `npx -y supabase functions deploy orbit-remote-dispatch --remote=akkfouifxztnfwwiclwg --no-verify-jwt --use-api` (JWT validation is enforced inside the function via `supabase.auth.getUser(token)`). Required secrets: `APNS_TEAM_ID`, `APNS_KEY_ID`, `APNS_PRIVATE_KEY_P8`, `FCM_PROJECT_ID`, `FCM_CLIENT_EMAIL`, `FCM_PRIVATE_KEY`.

| Target | Key Deliverables (M1 + M2 + M3 + M4) | Verification & Result |
| :--- | :--- | :--- |
| **Supabase Backend** | `20261213000001_orbit_constellation_m1.sql`; Edge Function `orbit-remote-dispatch` (APNs HTTP/2 `.p8` ES256 cu auto-fallback `sandbox`↔`production` la `BadDeviceToken` + FCM HTTP v1 OAuth2 RS256, `find_ping`, `battery_guardian`, `wake_drop`, auto-pruning); **0 DB writes** adăugate în M4 | Migration applied; Edge Function deployed în production cu `--use-api --yes` (`orbit-remote-dispatch` pe `akkfouifxztnfwwiclwg`) |
| **`DailyCore` (Swift 6)** | `OrbitConstellationModels.swift` (`canAiOffload`, `canCameraShutter`, `loreen_veil_active`, `volume_pct`, `is_muted`, `OrbitAiOffloadResult`, `OrbitCameraShutterRequest`, `computeLanAuthToken`, `sanitizeAiPrompt`), `OrbitLanFastLaneService.swift` (`_orbit-mesh._tcp` Bonjour + TCP NDJSON), `OrbitConstellationService.swift` (4-min idle DB heartbeat + `loreen_veil_active` + `onReadVolumeState` live sync + clean shutdown `offline` upsert) | `swift test --package-path DailyCore --filter OrbitConstellationTests` — **7/7 passed** |
| **`macOS` (100% Sandbox)** | `com.apple.security.app-sandbox = true` + `network.server`, `NSLocalNetworkUsageDescription` + `NSBonjourServices`, `OrbitMacAudioController` (`readCurrentVolumeAndMute`), **LAN Fast Lane** opt-in toggle, **Remote Shutter** (`Snap`/`3s`/`Flip`), **Ask Win11 AI (NPU)** + `Summarize Clip` card, `loreen_veil_active` + `volume_pct`/`is_muted` + 4-min idle heartbeat | `xcodebuild -project MacOS/Daily.xcodeproj -scheme Daily -configuration Debug -destination 'platform=macOS' -allowProvisioningUpdates build` — **`** BUILD SUCCEEDED **`**, signed `7LZ9ZT2Z5B`, relansat live pe **HAWKEYE** (`PID 81997`) |
| **`iOS` (+ Foldable `SimulaDuo`)** | APNs `DailyAppDelegate`, `OrbitBreathingLiveActivity` + Box 4-4-4-4 foreground haptics, `OrbitRemoteCameraView` (`AVCaptureSession` → Photo Library cu countdown 0s/3s & flip), **LAN Fast Lane** opt-in toggle, **Ask Win11 AI (NPU)**, `loreen_veil_active` + 4-min idle heartbeat | `SimulaDuo` build + launch (`PID 67782`); compilat și instalat pe **`Schmitz`** (`com.intellidream.daily`) |
| **`Android` (`Trapper` & `RADAR`)** | `OrbitLanFastLaneManager` (`NsdManager` + `ServerSocket`), `OrbitRemoteCameraDialog` (`Camera2` + `MediaStore` → `Pictures/Orbit`), `OrbitSystemRemoteController.readCurrentVolumeAndMute`, Box 4-4-4-4 synced breathing haptics, **Breathe Sync**, **Ask Win11 AI (NPU)** & **Shutter** UI, `loreen_veil_active` + `volume_pct`/`is_muted` + 4-min heartbeat | `:core-model:testDebugUnitTest assembleDebug` — **PASS**; instalat live pe **Trapper** și **RADAR** |
| **`Windows 11` (`WinUI 3` ARM64)** | `OrbitLanFastLaneService` (`DnssdServiceInstance` + `StreamSocketListener`), **`AIManager` Remote Offload Handler** (Phi-Silica NPU → GPU → CPU, `SemaphoreSlim(1,1)` guard, `latency_ms`), `synced_breathing` phase banner, **Shutter** controls, `WindowsSystemRemoteController.ReadCurrentVolumeAndMute`, `loreen_veil_active` + `volume_pct`/`is_muted` + 4-min heartbeat | Parallels Windows 11 VM `dotnet build WinUI\Daily.WinUI\Daily.WinUI.csproj -c Debug -p:Platform=ARM64 --no-restore` — **`0 Error(s)`** + launched on VM |
| **`watchOS` (`Ultra 2`)** | Hybrid on-demand **Realtime Presence (`orbit_remote:<userId>`) + WebSocket fast-path broadcast (~20–50ms, timeout 5s + `realtimeV2.disconnect` + 60s cooldown pe BT Proxy) & `.responsiveData` REST fallback**, APNs `WKApplicationDelegate`, **`WatchTargetControlSheet`** live state/Veil/real volume (`volume_pct`/`is_muted`, zero banner thrash/double haptic, `latestMuteCmdId` guard, 8s quiet window) + **`WatchCrownVolumeSheet`** (**240° Ultra Cockpit Arc** 140ms debounce), **Synced Breathing Haptics**, **Camera Shutter** (`Snap`/`3s`) | `SimulaWatch` build + launch (`PID 82263`), `xcodebuild ... -configuration Release ... build` (`** BUILD SUCCEEDED **`), instalat (`--timeout 60`) pe **Apple Watch Ultra 2** (`com.intellidream.daily.watchkitapp`, `seq 1668`) |
| **`Wear OS` (`Pixel Watch 5` & `OnePlus Watch 3`)** | `WearFindRinger` (`USAGE_ALARM`), overlay **`Crown Vol`** sincronizat cu **`volume_pct` / `is_muted`** real al țintei (`lastMuteTapMs` + `volumeOverrides`), dynamic Mute/Unmute, **Synced Breathing Haptics** (`VibrationAttributes.USAGE_ALARM`), **Camera Shutter** (`Snap`/`3s`), `ConstellationTileService`, `loreen_veil_active` payload, 0 LAN sockets | `cd WearOS && ./gradlew assembleRelease` (R8 minified) — **exit 0**; instalat `app-release.apk` live pe **Pixel Watch 5** și **OnePlus Watch 3** |
