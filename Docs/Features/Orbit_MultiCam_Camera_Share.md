# Orbit Multi-Cam Live Camera Share, Synced Recording & OBS Feed

## Overview
Cross-device live camera sharing across **iOS**, **macOS**, **Android**, and **Windows 11** (`Schmitz`, `Trapper`, `RADAR`, `HAWKEYE`, `Winchester`) with:
- **Zero Supabase DB tables & 0 bytes Supabase video egress**: Ephemeral invites/controls use Orbit Realtime Broadcast + wake push (`orbit-remote-dispatch`), while video streams strictly over the local `_orbit-mesh._tcp` LAN Fast Lane.
- **Auto-LAN Fast Lane**: Automatically activates LAN Fast Lane on the sender upon starting a share and on the receiver upon Accept, restoring each device's prior persisted LAN preference once all streams close.
- **Multi-Cam Director (up to 3 simultaneous phones on macOS & Windows 11; 1 compact / 2 foldable on phones)** with live remote `Flip`, `Zoom (0.5x / 1x / 2x)`, `Torch`, and **Record All / Stop All** synchronized local 1080p+audio recording.
- **100% App Store Sandbox-Safe Localhost OBS Feed** (`http://127.0.0.1:<port>/cam/active.mjpeg`, `/cam/<slug>.mjpeg`, and HTML Browser Source wrappers) on macOS & Windows 11.

---

## Architecture & Wire Protocol

### 1. Ephemeral Signaling (`camera_share`)
All session signaling runs on the existing `OrbitRemoteAction.cameraShare` (`"camera_share"`) command bus without database persistence:
- `op = "invite"`: Sender → target (`session_id`, `camera_token`, `facing`, `platform`). Also triggers urgent APNs (`time-sensitive` + default sound) / FCM (`HIGH` priority) via `orbit-remote-dispatch` with `exclude_watches = "true"`.
- `op = "accept" | "decline"`: Receiver → sender. On Accept, receiver ensures LAN Fast Lane is started (`lanAutoEnabledForCameraShare`), opens the Multi-Cam Director / Mobile Viewer, discovers the sender over mDNS/NSD/DNS-SD, and connects to the binary LAN stream.
- `op = "control"`: Receiver → sender (`cmd`: `flip`, `zoom`, `torch`, `rec_start`, `rec_stop`, `snap`; optional `value` & `sync_ts_ms` timestamp for synchronized multi-angle starts).
- `op = "status"`: Sender → receiver (`facing`, `zoom`, `torch_on`, `is_recording`, `rec_started_at_ms`).
- `op = "stop"`: Either side closes a session cleanly and restores Auto-LAN state if no active shares/streams remain.

### 2. Binary LAN MJPEG Streaming (`_orbit-mesh._tcp`)
Implemented across:
- [OrbitLanFastLaneService.swift](file:///Users/mihai/Source/Daily/DailyCore/Sources/DailyCore/Services/OrbitLanFastLaneService.swift) (Apple `NWListener` / `NWConnection`, `TCP noDelay = true`)
- [OrbitLanFastLaneManager.kt](file:///Users/mihai/Source/Daily/Android/core-network/src/main/java/com/intellidream/daily/network/OrbitLanFastLaneManager.kt) (Android NSD + `Socket`, `tcpNoDelay = true`)
- [OrbitLanFastLaneService.cs](file:///Users/mihai/Source/Daily/WinUI/Daily.WinUI/Services/OrbitLanFastLaneService.cs) (Windows DNS-SD + `TcpClient`, `NoDelay = true`)

Handshake & Frame Wire Format:
1. Subscriber opens TCP socket to peer and sends newline-terminated JSON:
   `{"auth":"<authToken>","event":"cam_subscribe","payload":{"camera_token":"<token>"}}\n`
2. Sender verifies `authToken` and active registered `camera_token`, replying `{"ok":true,"codec":"mjpeg"}\n` (or `{"ok":false,"error":"not_found"}\n`).
3. Sender pushes frames as `[4-byte big-endian UInt32 length][JPEG bytes]` (`<= 2_000_000` bytes).
4. **Zero-Lag Drop Policy**: Each subscriber holds an atomic `isWriting` guard; frames arriving while the socket write is in flight are dropped immediately rather than queued, keeping end-to-end Wi-Fi latency under ~100 ms with zero memory buildup.

---

## Camera Senders & Local 1080p Synced Recording

### iOS ([OrbitRemoteCameraView.swift](file:///Users/mihai/Source/Daily/iOS/Daily/Views/Constellation/OrbitRemoteCameraView.swift))
- Runs `AVCaptureSession` (`.hd1920x1080`) with `AVCapturePhotoOutput` (Shutter), `AVCaptureVideoDataOutput` (throttled ~22 fps, max long edge `1280px`, `CIContext` hardware JPEG quality `0.68`), and `AVCaptureMovieFileOutput` (1080p + AAC audio when microphone permission is granted).
- Supports ultra-wide `0.5x` on `.builtInTripleCamera` / `.builtInDualWideCamera` via `virtualDeviceSwitchOverVideoZoomFactors`, `1x`, `2x`, Torch toggle, Flip, idle-timer prevention while streaming/recording, and Photos saving via `PHPhotoLibrary`.

### Android ([OrbitRemoteCameraDialog.kt](file:///Users/mihai/Source/Daily/Android/app/src/main/java/com/intellidream/daily/presentation/constellation/OrbitRemoteCameraDialog.kt))
- `Camera2StudioController` caps active surfaces at `<= 3` (`TextureView` preview, `YUV_420_888` `960x720` `ImageReader` with stride-safe `yuv420888ToNv21` + orientation rotation for ~22 fps LAN streaming, and JPEG reader when idle OR `MediaRecorder` 1080p H.264 + AAC saving directly to `Movies/Orbit` via `MediaStore.Video.Media` when recording).
- Supports `CONTROL_ZOOM_RATIO` (`0.5x / 1x / 2x` when lens supports ultra-wide), `FLASH_MODE_TORCH`, Flip, `FLAG_KEEP_SCREEN_ON`, and non-restarting JPEG snaps during active streams/recordings.

---

## Multi-Cam Director & Localhost OBS Studio Integration

- **macOS**: [OrbitMultiCamDirectorView.swift](file:///Users/mihai/Source/Daily/MacOS/Daily/Views/Constellation/OrbitMultiCamDirectorView.swift), [OrbitMultiCamWindowController.swift](file:///Users/mihai/Source/Daily/MacOS/Daily/Views/Constellation/OrbitMultiCamWindowController.swift), and [OrbitLocalObsMjpegServer.swift](file:///Users/mihai/Source/Daily/MacOS/Daily/Views/Constellation/OrbitLocalObsMjpegServer.swift).
- **Windows 11**: [OrbitMultiCamWindow.xaml](file:///Users/mihai/Source/Daily/WinUI/Daily.WinUI/OrbitMultiCamWindow.xaml), [OrbitMultiCamWindow.xaml.cs](file:///Users/mihai/Source/Daily/WinUI/Daily.WinUI/OrbitMultiCamWindow.xaml.cs), and [OrbitLocalObsMjpegServer.cs](file:///Users/mihai/Source/Daily/WinUI/Daily.WinUI/Services/OrbitLocalObsMjpegServer.cs).
- **Phone Receivers**: [OrbitCameraShareViewerView.swift](file:///Users/mihai/Source/Daily/iOS/Daily/Views/Constellation/OrbitCameraShareViewerView.swift) (iOS / foldable `SimulaDuo`) and [OrbitCameraShareViewerDialog.kt](file:///Users/mihai/Source/Daily/Android/app/src/main/java/com/intellidream/daily/presentation/constellation/OrbitCameraShareViewerDialog.kt) (Android / foldable `RADAR`).

### OBS Studio → Zoom / Google Meet / Teams Setup
1. Binds strictly to loopback `127.0.0.1:19847` (ephemeral fallback if busy), requiring zero firewall prompts on Windows and remaining 100% App Store Sandbox-safe on macOS (`com.apple.security.network.server`).
2. Endpoints:
   - `http://127.0.0.1:<port>/cam/active.mjpeg` — follows whichever tile is clicked/focused in the Multi-Cam Director window.
   - `http://127.0.0.1:<port>/cam/<slug>.mjpeg` — dedicated feed per phone (e.g., `schmitz`, `trapper`, `radar`).
   - `http://127.0.0.1:<port>/cam/active` or `/cam/<slug>` — minimal black HTML `<img>` wrapper for OBS Browser Source.
3. In OBS Studio, add a **Media Source** (uncheck *Local File*, Input = `.mjpeg` URL) or **Browser Source** (HTML URL), then click **Start Virtual Camera** to use it in Zoom, Google Meet, or Microsoft Teams.

---

## Stability, Lens-Capabilities & Fast Re-Invite Architecture

1. **Dual-Path Signaling & Clean `End All` Teardown**:
   - Session lifecycle commands (`invite`, `accept`, `decline`, `stop`, `status`, `control`) use `sendSignalingCommand` / `SendSignalingAsync`, dispatching over **both** active LAN sockets (when available) and Supabase Realtime Broadcast (`cmdId`-deduplicated on all receivers).
   - `disconnectIncomingCamera` / `stopAllIncomingCameras` send `op = "stop"` **before** scheduling the Auto-LAN release timer, and phone senders stop streaming, stop active 1080p recording cleanly, and auto-dismiss when launched from direct Peer-Card `Share Cam` (`initialShareTargetKey`), passing `notifyPeers: false` when stopping in response to a remote `"stop"`.
2. **Dynamic Per-Lens Zoom Capabilities (`zoom_options`)**:
   - Senders probe hardware camera capabilities per active facing lens (real `CONTROL_ZOOM_RATIO_RANGE` / `AVCaptureDevice` zoom bounds on front cameras such as `0.7x`/`1x`/`1.5x`/`2x` without fake `0.5x`, and optical presets such as `0.5x`, `1x`, `2x`, or optical tele ratios on rear cameras) and propagate `zoom_options` via `invite` and `status` events (`OrbitConstellationEngine.parseZoomOptions` / `formatZoomLabel`).
   - Both sender camera controls (`iOS`/`Android`) and receiver controls (`macOS` / `WinUI` / `iOS` / `Android` viewers) render zoom pills strictly from the active lens's `availableZooms` (hiding the zoom strip whenever `<= 1` lens exists).
3. **Serialized Android Camera2 Flip (`OrbitRemoteCameraDialog.kt`)**:
   - `Camera2StudioController.openCamera` serializes camera teardown + reopen onto `bgHandler` guarded by `openGeneration` (`AtomicInteger`), resetting `lastFrameEmitMs = 0` without mutating `liveSharing` inside `closeCameraOnly()`, keeping live LAN MJPEG streaming unbroken across rapid Back ↔ Front flips and syncing fresh capabilities to connected Directors.
4. **Auto-LAN Lifecycle Protection, Invite Pre-Warming & 45s Cooldown**:
   - Non-offline Realtime restarts (`stop(markOffline: false)` / `StopAsync(clearCameraAndLan: false)`) preserve active Auto-LAN sockets and registered camera tokens, and `startCameraShare` / `acceptCameraShare` wait for Realtime startup before starting Auto-LAN.
   - Receiving a `camera_share` invite immediately pre-warms Auto-LAN discovery on macOS, iOS, Android, and Windows 11 so mDNS resolves before the user taps `Accept`; incoming stream loops also trigger `refreshDiscovery()` if peer discovery lags and retry up to 2x (600 ms backoff) on quick disconnects.
   - `releaseLanFastLaneIfAutoEnabled` keeps auto-enabled mDNS/TCP listeners warm for **45 seconds** after the last stream closes so back-to-back sessions connect instantly without mDNS cold discovery.
5. **Interactive OS Notifications on macOS & iOS (`ORBIT_CAMERA_INVITE`)**:
   - `OrbitPresenceMonitor` (macOS) and `IOSPresenceMonitor` (iOS) post a local `UNNotificationRequest` with `.timeSensitive` interruption level and `Accept` / `Decline` actions whenever an invite arrives via Realtime (ensuring banners fire even when macOS Daily is minimized or Realtime beats APNs), and automatically clear delivered invite notifications on accept/decline/stop.
