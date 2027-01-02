# Linux Native (`Daily.Linux`) — Avalonia 12 + .NET 10 Architecture & Master Plan (2026)

**Date:** December 27, 2026  
**Status:** Architecture Finalized · **Phase 4 Implemented & Cross-Compiled (`linux-x64` & `linux-arm64`, incl. bundled `positron-daemon`)**  
**Target Distributions:** Zorin OS 17 (`x86_64`), Zorin OS 18 (`x86_64`), Zorin OS Meteor Lake + NVIDIA RTX 4070 (`x86_64`), Ubuntu Latest (`arm64`, Lenovo Yoga Snapdragon) — plus general Linux desktop compatibility (KDE Plasma, wlroots, COSMIC, Fedora, Arch).  
**Primary Stack:** `.NET 10` · `Avalonia UI 12.x` (`Avalonia.Desktop`, `Avalonia.Wayland`, `Avalonia.Controls.WebView` MIT/WebKitGTK, `SkiaSharp` GPU) · `Tmds.DBus.Protocol` · `sqlite-net-base` + `SQLitePCLRaw.bundle_e_sqlite3`

---

## 1. Executive Decision

Daily / DayOne expands to native Linux desktop using **`.NET 10` + `Avalonia UI 12.x`**, sharing the proven pure C# business core (`Models/`, `Services/`, `AstronomyEngine`, `SGP4Propagator`, `OrbitLocalObsMjpegServer`, `PositronService`, `SmartBriefingService`, `LLamaUniversalEngine`, `WeatherClient`, `NewsPerspectiveService`) without rewriting a fourth separate backend or bundling Chromium/Electron bloat.

### Why Avalonia 12 + .NET 10 Wins
| Criterion | Avalonia 12 + .NET 10 (Chosen) | GirCore (GTK4 + Libadwaita) | Rust + Relm4 / GTK4 | Compose Desktop (KMP) |
| :--- | :--- | :--- | :--- | :--- |
| **Core Code Reuse** | ~75–80% shared C# | ~75–80% shared C# | 0% (full rewrite) | ~35–45% (Android Room/APIs) |
| **Liquid Glass & LCARS Parity** | Excellent (Skia GPU, `#000000` OLED, `Antonio`, `Loreen`) | High CSS friction vs Libadwaita HIG | High effort + 4th core | Good Skia, weak Linux integration |
| **WebView (Prism & News)** | MIT Open-Source `Avalonia.Controls.WebView` (WebKitGTK) | Native `GirCore.WebKit-6.0` | Native `webkit6-rs` | Heavy JCEF/Chromium (~250 MB+) |
| **Wayland & ARM64** | Native `linux-x64` / `linux-arm64`; opt-in `Avalonia.Wayland` + X11/XWayland default | Gold standard Wayland/GNOME | Gold standard Wayland | AWT/Swing XWayland scaling quirks |
| **RAM Footprint** | ~80–140 MB | ~45–75 MB | ~20–35 MB | ~150–250 MB |

---

## 2. MAUI vs WinUI Shared-Core Verification & Zero-Regression Contract

A forensic audit of `Models/` and `Services/` confirms **0% legacy MAUI code is compiled into `WinUI/Daily.WinUI`**.

`WinUI/Daily.WinUI/Daily.WinUI.csproj` defines `WINUI_NATIVE`, isolating all legacy MAUI references strictly inside `#else` branches across exactly **6 shared files**:

1. [`Models/Health/DeviceColorPalette.cs`](../../Models/Health/DeviceColorPalette.cs) (`#if WINUI_NATIVE` line 60) — wraps `Windows.UI.Color ParseColor(string hex)`.
2. [`Services/DatabaseService.cs`](../../Services/DatabaseService.cs) (`#if WINUI_NATIVE` lines 33, 88, 283) — app data path override (`appDataPathOverride` already supported), SQLite WAL pragma, and preference cleanup.
3. [`Services/SyncService.cs`](../../Services/SyncService.cs) (`#if WINUI_NATIVE` lines 1684, 1697, 1709) — `GetPreference`, `SetPreference`, `GetCacheDirectory` file-backed storage.
4. [`Services/Auth/SupabaseSessionGuardian.cs`](../../Services/Auth/SupabaseSessionGuardian.cs) (`#if WINUI_NATIVE` lines 86, 433, 477, 496) — delegates `AllowDestroySession`, `LoadSession`, `SaveSession`, `DestroySession` to `WinUISessionPersistence`.
5. [`Services/HabitsService.cs`](../../Services/HabitsService.cs) (`#if WINUI_NATIVE` line 103) — guards `AuthState.SignedOut` against premature wipe using `WinUISessionPersistence.AllowDestroySession`.
6. [`Services/IRenderedHtmlService.cs`](../../Services/IRenderedHtmlService.cs) (`#if WINUI_NATIVE` line 1) — aliases `WebView2` vs legacy `Microsoft.Maui.Controls.WebView`.

### Phase 0 & Phase 1+ Zero-Regression Rules
- **Phase 0 Spike:** Zero edits to `WinUI/`, `Models/`, `Services/`, `iOS/`, `MacOS/`, `Android/`, `WatchOS/`, `WearOS/`, or `supabase/`.
- **Phase 1+ Shared Core Integration:** Define `LINUX_NATIVE` in `Linux/Daily.Linux/Daily.Linux.csproj` and introduce clean additive `#if WINUI_NATIVE || LINUX_NATIVE` / `#elif LINUX_NATIVE` branches (or small injected `IPlatformSessionStore` / `IPlatformPreferences` interfaces keeping `WINUI_NATIVE` behavior byte-for-byte identical). Existing Windows, iOS, macOS, Android, and wearable targets remain 100% unaffected.

---

## 3. 4-Machine Hardware & Distribution Compatibility Matrix

Our concrete validation fleet covers every major Linux desktop GPU, architecture, and glibc generation:

| Target Machine | OS Base & `glibc` | CPU / GPU Stack | Wayland & Graphics Strategy | Local AI & Special Considerations |
| :--- | :--- | :--- | :--- | :--- |
| **1. Zorin OS 17 (`x86_64`)** | Ubuntu 22.04 LTS · **`glibc 2.35`** (packaging floor!) | Older Intel integrated GPU (Mesa `i965`/`iris`) | Test X11/XWayland default & `--wayland`. Provide `--software` fallback if legacy GL context drops frames. | CPU fallback (`Ollama` / `LLamaSharp.Backend.Cpu`). **Critical:** Never ship native binaries requiring `glibc > 2.35` so Zorin 17 runs cleanly. |
| **2. Zorin OS 18 (`x86_64`)** | Ubuntu 24.04 LTS · `glibc 2.39` | Modern AMD Ryzen AI (~350) integrated Radeon GPU (Mesa `radeonsi` / `RADV`) | Wayland default, Zorin Tiling Shell + rounded floating taskbar. Strong EGL/DMABUF & Vulkan performance. | `Vulkan` backend (`LLamaSharp.Backend.Vulkan` / `Ollama` ROCm/Vulkan) + smooth 120Hz Cosmos Skia rendering. |
| **3. Zorin OS (`x86_64`) Hybrid** | Ubuntu 22.04/24.04 LTS | Intel Meteor Lake iGPU + **NVIDIA RTX 4070** (Optimus) | **Auto-GPU Guard:** When Wayland + NVIDIA (`/proc/driver/nvidia/version` or `/sys/module/nvidia`) is detected, auto-set `WEBKIT_DISABLE_DMABUF_RENDERER=1` unless user overrides. Test explicit sync & hybrid GPU offload. | **CUDA 12** powerhouse: `Ollama` CUDA, `LLamaSharp.Backend.Cuda12`, and `whisper.cpp` CUDA for instant local RO/EN dictation & SmartBriefing. |
| **4. Ubuntu Latest (`arm64`)** | Ubuntu 24.04/26.04 LTS ARM64 | **Lenovo Yoga Snapdragon** (Qualcomm Adreno / Freedreno / Turnip) | Native `linux-arm64` build (zero x86 emulation). Validate **fractional scaling** (125%–200%), touchscreen/trackpad gestures, WebKitGTK DMABUF on Freedreno, and `UPower` + `login1` lid/suspend hooks. | `Ollama` ARM64 / `LLamaSharp.Backend.Cpu` (or Vulkan/Turnip where stable) + strict sleep-aware battery protection. |

---

## 4. Linux Systems Integration Architecture

### 4.1 XDG Base Directory Layout (Zero Split-Brain)
All runtime processes (main app, CLI, widgets host, GNOME extension) share deterministic XDG paths mirroring `DailyStoragePaths.cs`:
- **Data & SQLite DB:** `${XDG_DATA_HOME:-~/.local/share}/Daily/Daily.db3` (WAL mode + `PRAGMA quick_check(1)` auto-recovery)
- **Settings:** `${XDG_CONFIG_HOME:-~/.config}/Daily/settings.json` (atomic temp-write + rename + file lock)
- **Cache (Cosmos, thumbnails, WebKitGTK):** `${XDG_CACHE_HOME:-~/.cache}/Daily/`
- **Widget Snapshot:** `${XDG_DATA_HOME:-~/.local/share}/Daily/widget_snapshot.json`
- **Local IPC Socket:** `${XDG_RUNTIME_DIR:-/run/user/$UID}/daily-widgets.sock`

### 4.2 Display Server Strategy (Wayland Native + Safe Fallbacks)
- **Default Phase 0 Launch:** Avalonia's proven X11/XWayland backend (widest stability across legacy Intel, Optimus NVIDIA, and WebKitGTK).
- **Opt-In Native Wayland (`--wayland`):** Explicitly enables `.UseWayland()` (`Avalonia.Wayland`, EGL/DMABUF) for side-by-side comparison across Zorin 17, Zorin 18, RTX 4070, and Yoga Snapdragon.
- **Diagnostic CLI Flags:**
  - `--wayland` — Force native Wayland backend (`Avalonia.Wayland`)
  - `--x11` — Force X11/XWayland backend
  - `--software` — Software rendering fallback for GPU triage
  - `--disable-dmabuf` — Set `WEBKIT_DISABLE_DMABUF_RENDERER=1` before GTK/WebKitGTK initialization
  - `--no-gpu-guard` — Disable automatic NVIDIA + Wayland DMABUF workaround

### 4.3 Zero-Prompt Authentication & URI Handling
- **Secrets Storage:** `org.freedesktop.secrets` (`libsecret` / **GNOME Keyring**, auto-unlocked at login on both Zorin OS and Ubuntu) providing zero-prompt credential persistence — matching macOS `GroupDefaults` and Windows DPAPI. Includes a `0600`-permission encrypted file fallback if no keyring daemon is available.
- **OAuth & Deep Links:** Register `daily://` via `/usr/share/applications/daily.desktop` (`MimeType=x-scheme-handler/daily;`) + loopback `127.0.0.1` callback via `xdg-open`.

### 4.4 Orbit Constellation & System Remote (D-Bus)
Using pure managed **`Tmds.DBus.Protocol`** (zero extra native bindings required):
- **Global Media (`MPRIS2`):** Live `org.mpris.MediaPlayer2.*` metadata, artwork, Play/Pause/Next/Prev across Spotify, Chrome, Firefox, VLC (even richer than sandboxed macOS!).
- **Audio (`PipeWire` / `WirePlumber`):** Master sink volume/mute via `wpctl` (with `pactl` fallback).
- **Power & Battery (`UPower` + `/sys/class/power_supply`):** Charge %, charging state, wattage drain (`power_now`) — vital for the Yoga Snapdragon & laptops.
- **Presence & Lifecycle (`Mutter.IdleMonitor`, `ScreenSaver`, `org.freedesktop.login1`):** Detect `active`/`idle`/`locked`/`sleeping`, expose Lock/Suspend controls, and trigger **anti-egress hibernation** (`0 bytes/h`, `0.0% CPU`) on `PrepareForSleep` or lock.
- **Notifications (`org.freedesktop.Notifications`):** Interactive notification banners with action buttons and `notify-send` fallback.
- **System Tray (`org.kde.StatusNotifierItem` + `DBusMenu`):** Native tray icon + dynamic skin-synced Orbit icon on Zorin Taskbar & Ubuntu AppIndicator. Global HUD summon shortcut (`Super+Shift+D`) via XDG Desktop Portal `GlobalShortcuts` when Wayland compositor supports it.

### 4.5 Orbit Multi-Cam, OBS & Positron
- **Multi-Cam LAN Fast Lane:** Avahi mDNS (`_orbit-mesh._tcp`) + reused `OrbitLocalObsMjpegServer.cs` (`127.0.0.1:19847`).
- **Linux-Exclusive Bonus (`v4l2loopback`):** Optional direct virtual webcam output (`/dev/video*`) so paired phone cameras appear directly in Zoom/Meet/Discord without keeping OBS open.
- **Orbit Positron:** Existing pure Go `positron-daemon` (`CGO_ENABLED=0`, already implements `platform := "linux"`) managed as a `systemd --user` service (`positron-daemon.service`).

### 4.6 Local AI, SmartBriefing & Poesis Dictation
- **3-Tier Local AI Waterfall:**
  1. `Gemini 2.5 Flash` (cloud when enabled)
  2. `Ollama` daemon (`http://127.0.0.1:11434`, zero duplicate RAM if already running)
  3. `LLamaSharp` (`CUDA 12` on RTX 4070, `Vulkan` on AMD Ryzen AI 350 / Adreno, `CPU` fallback on older Intel)
  4. Deterministic offline extractive fallback
- **Poesis Offline RO/EN Dictation:** Optional `whisper.cpp` sidecar supporting Romanian & English (`strofă nouă` / `vers nou` / `new stanza` / `new line`) with **0 bytes** audio egress.

### 4.7 Dual Desktop Widgets Architecture (Zero Egress)
Because **GNOME Shell / Mutter (Zorin OS & Ubuntu Wayland) intentionally refuses `wlr-layer-shell`**, standalone Wayland processes cannot pin themselves beneath normal windows on GNOME. We solve this cleanly with one shared local snapshot contract (`widget_snapshot.json` + `/run/user/$UID/daily-widgets.sock`):
1. **Zorin OS & Ubuntu (GNOME Wayland):** Lightweight GNOME Shell extension (`daily-widgets@intellidream.com`, pure JS/GJS presentation reading the local snapshot/socket — mirroring `WidgetKit` reading `GroupDefaults` on macOS).
2. **KDE Plasma / Hyprland / Sway / COSMIC:** Native `daily --widgets-host` mode using `wlr-layer-shell` (mirroring `Daily.WinUI.exe --widgets-host`).

### 4.8 High-Value Linux-Specific Extras
- **GNOME Search Provider:** Search local SQLite `TagDoS`, `Poesis`, and `Prism Vault` directly from the Zorin/Ubuntu `Super` overview (0 egress).
- **CLI Subcommands:** `daily status`, `daily water +250`, `daily note "..."`, `daily veil toggle` (scriptable via shortcuts/tmux).
- **Native System Monitor:** `/sys/class/thermal`, `UPower` wattage, `nvidia-smi` (RTX 4070), `systemd --user` status for `positron-daemon` & `ollama`.

---

## 5. Supabase Egress & Cross-Platform Safety Contract

### 5.1 Safe Rollout Order for `platform = 'linux'` ✅ COMPLETED (2027-01-01)
- `public.positron_nodes` (`20261219000001_positron_control_plane.sql`) already allowed `'linux'`.
- `public.orbit_devices` (`20261213000001_orbit_constellation_m1.sql`) originally enforced:
  `CHECK (platform IN ('ios', 'android', 'macos', 'windows', 'watchos', 'wearos'))`.
- **Completed Safe Sequence:**
  1. Added `linux` / `LINUX` / `Linux` + defensive unknown-value fallback decoding (`.windows` / `WINDOWS`) to `DailyCore` (`OrbitConstellationModels.swift`), `WatchOS` (`WatchConstellationStore.swift`, `WatchConstellationView.swift`), `Android` (`OrbitConstellationModels.kt`, `ConstellationSheet.kt`), and `WearOS` (`ConstellationScreen.kt`) — with unit tests passing on both Swift and Kotlin. Deployed to **Schmitz** (iPhone 16 Pro), **Mihai’s Apple Watch** (Ultra 2), **macOS** (`HAWKEYE`), **Trapper** (Pixel 9 Pro), **RADAR** (SM-F971B), **Pixel Watch 5** (Release R8), and built **WinUI ARM64** on the Windows 11 VM.
  2. Applied additive migration `supabase/migrations/20270101000001_orbit_devices_add_linux_platform.sql` (`orbit_devices_platform_check` now allows `'linux'`), verified zero new `get_advisors(security)` warnings on `orbit_devices`.
  3. Activated live `platform = 'linux'` upserts (with deterministic UUID v4 derived from `user_id:device_key` to avoid PostgREST `23502` null `id` violations, `ReturnType.Minimal`, 240s throttle), Realtime Presence (`Track`/`Untrack`), and 5-minute heartbeat in `LinuxOrbitConstellationService.cs`, respecting `App.IsPausedForPower`. Live-verified `HUNNICUT` (`linux-hunnicut-f5f041`) appearing in `public.orbit_devices` with live module transitions (`dashboard` → `orbit`).
- All other tables (`health_*`, `habits_*`, `tagdos_*`, `smart_ledgers`, `rss_*`, `prism_*`, `poesis_*`, `cosmos_*`) are already OS-agnostic.

### 5.2 Egress Budget
Inherits every Pillar 3 optimization from [`Supabase_Egress_And_Wearable_Retention_Optimization.md`](Supabase_Egress_And_Wearable_Retention_Optimization.md):
- **Consumer-only Health** (0 uploads, scalar projections, 30m Trends cache, 8-day HR cutoff).
- **`ReturnType.Minimal` / `Prefer: return=minimal`** on writes.
- **Incremental `updated_at` watermarks** + local SQLite WAL.
- **0 Realtime on Poesis**, 5s debounce + 15m fallback elsewhere, **0 bytes video/agent egress** (Multi-Cam LAN & Positron OAP/1).
- **Sleep/Lock Hibernation** via `org.freedesktop.login1` + `ScreenSaver`.
- **Projected Run-Rate:** **~3–8 MB/day** per active Linux desktop (well within Supabase Free Tier 5 GB/month even across the full fleet).

---

## 6. Packaging & Distribution Strategy

- **Primary (Zorin OS & Ubuntu):** Native **`.deb`** packages (`daily_amd64.deb` & `daily_arm64.deb`) installing binary, `.desktop` (`daily://` scheme), icons, optional `systemd --user` unit for `positron-daemon`, and optional GNOME extension bundle. Keeps full direct access to `git`/CLI for Positron, `Ollama`, `Avahi`, and `v4l2loopback` (no Flatpak sandbox friction).
- **Testing & Portable:** Self-contained `.tar.gz` bundles (built directly from macOS via `dotnet publish -r linux-x64` / `linux-arm64`) + `run.sh` launcher + `Linux/scripts/build-deb.sh` (runs on Ubuntu/Zorin to emit `.deb`).
- **Secondary (Future):** AppImage and optional Flatpak (XDG Portals) for Fedora/Arch/SteamOS users.
- **`glibc` Rule:** Verify `ldd --version` compatibility on **Zorin OS 17 (`glibc 2.35`)** for every release artifact.

---

## 7. Phased Delivery Roadmap

| Phase | Scope | Exit / Verification Criteria |
| :--- | :--- | :--- |
| **Phase 0 (Current)** | `Linux/Daily.Linux` Technical Spike: Diagnostics + D-Bus + SQLite WAL + Tray + Skia GPU Cosmos mini-dome + Lazy WebKitGTK WebView + Liquid Glass / LCARS / Loreen / DPI Scaling | Runs cleanly on **all 4 machines** (Zorin 17 Intel, Zorin 18 AMD, Zorin RTX 4070, Ubuntu Yoga Snapdragon ARM64); decide X11/XWayland vs native `--wayland` default + verify WebKitGTK DMABUF guard & FPS. |
| **Phase 1** | Shared `LINUX_NATIVE` Core Wiring + XDG Storage + `libsecret` Auth + `daily://` OAuth + Navigation Shell (`FloatingGlassCapsule` + Collapsible Sidebar + `Ctrl+1..0`) + Skin Engine (Liquid Glass / LCARS Classic / Picard + PipeWire chirps) + Loreen Veil | Zero regressions on `WinUI` build; live Supabase sign-in & SQLite WAL hydration on Zorin + Ubuntu ARM64. |
| **Phase 2** | Core Daily Hubs: Dashboard, Habits (`Water`/`Smokes`/`Breathe`), Health Studio (consumer-only Skia charts + Hypnogram), TagDoS + D-Bus Notifications, Weather (GeoClue2), Finances & SmartLedger | Visual & sync parity verified against macOS/WinUI; egress <= 8 MB/day measured. |
| **Phase 3** | Content & Studios: News / Media Intelligence / Medium & Substack, **Prism** (WebKitGTK + shared cookies + Prism Shield `WebKitUserContentFilterStore` + Region Crop + Vault), **Poesis** (`whisper.cpp` optional RO/EN dictation), **Cosmos** (Skia GPU port of `CosmosDetailPage`), Custom Calendar (Avalonia + optional EDS/CalDAV) | Full 60fps Cosmos pan/zoom, Medium/Substack persistent login, Poesis export PNG & offline dictation verified. |
| **Phase 4** | Ecosystem Continuity: Update `OrbitDevicePlatform` enums across Swift/Kotlin/C# + Supabase `orbit_devices` migration; implement D-Bus `MPRIS2`, `PipeWire`, `UPower`, `login1` sleep pause, Avahi Multi-Cam + `OrbitLocalObsMjpegServer` (+ optional `v4l2loopback`), `positron-daemon` `systemd --user` integration | Seamless cross-device Presence, Loreen Veil, Prism Beam, Find My Linux, Multi-Cam Director & Positron OAP/1. |
| **Phase 5** | Local AI & SmartBriefing: `Ollama` auto-detect + `LLamaSharp` (`CUDA 12` RTX 4070 / `Vulkan` AMD & Adreno / `CPU` fallback) + offline extractive fallback | Verified on RTX 4070 (CUDA) and AMD 350 / Snapdragon. |
| **Phase 6** | Desktop Widgets & Polish: `daily-widgets@intellidream.com` GNOME Shell extension (Zorin/Ubuntu Wayland) + `daily --widgets-host` (`wlr-layer-shell` for KDE/Hyprland/COSMIC), GNOME Search Provider, CLI commands, `.deb` CI builds (`amd64` + `arm64`) | Automated `.deb` installation & zero-egress widget updates verified across all 4 targets. |

---

## 8. Phase 0 Live Hardware Telemetry Log

### 8.1 Lenovo Yoga Snapdragon X Elite — Ubuntu 26.10 (`arm64`) · Dec 28, 2026
- **OS / Kernel / `glibc`:** Ubuntu 26.10 (`ubuntu` 26.10) · `7.3.0-38-qcom-x1e` (`Arm64`) · `glibc 2.44`
- **Display & Scaling:** `wayland` (`ubuntu:GNOME`, `wayland-0` / `:0`), `1120×760` DIP · **`2240×1520` px (`2.00x`)** HiDPI scaling crisp under both X11/XWayland and `--wayland`.
- **GPU & Cosmos Skia:** `card1: driver=msm_dpu`, `11` Vulkan ICDs · **`62.5 FPS` (`16.01 ms/frame`)** smooth Skia rendering.
- **SQLite WAL:** `wal`, `quick_check=ok`, cold round-trip `69.74 ms`.
- **D-Bus & Hardware Services:** Session (`Notifications`, `Secrets`, `ScreenSaver`, `MutterIdle`, `Tray`) = **`YES`**; System (`UPower`, `login1`, `Avahi`) = **`YES`**; Audio = `PipeWire (Volume: 0.81)`.
- **Key Architectural Findings Verified Live:**
  1. **WebView Backend Split (Wayland vs X11/XWayland):** `Avalonia.Controls.WebView` (`12.1.2`) uses `GtkWebViewAdapter` (**WebKitGTK**, preinstalled on Ubuntu/Zorin) under X11/XWayland (`./run.sh` works out of the box), whereas under Native Wayland (`--wayland`), Wayland prohibits GTK window reparenting and Avalonia requires **WPE WebKit** (`libwpewebkit-2.0-1` + `libwpebackend-fdo-1.0-1`). **Decision implication:** keep X11/XWayland as default unless WPE WebKit passes full Prism parity testing (cookies, Medium/Substack OAuth, DMABUF, content filters).
  2. **Qualcomm `qcom-battmgr` Battery Readout:** The `qcom-x1e` kernel leaves sysfs `capacity` empty (`?%`). **`org.freedesktop.UPower` (`DisplayDevice`)** over the System D-Bus is mandatory as the primary battery telemetry source (with sysfs `energy_now/energy_full` & `charge_now/charge_full` ratio fallback).
  3. **D-Bus Notification Diagnostics:** Spike v0.2 adds explicit `urgency` + `transient` hints via `VariantValue`, preserves D-Bus error messages (no silent `catch {}`), and reads `gsettings get org.gnome.desktop.notifications show-banners` to detect GNOME Do Not Disturb.
  4. **Phase 0 v0.2 Re-Test (X11/XWayland default, `2026-12-28T20:39Z`):** Confirmed `Loaded OK (https://get.webgl.org/)`, `58.8 FPS` Skia, `2.00x` scaling (`2240×1520` px), `SQLite WAL` (`36.87 ms`), **`Battery: UPower: 43% [Discharging] (6.9 W)`**, and `GNOME show-banners=true`. Identified GNOME Shell notification suppression root cause (ephemeral sender connection closed immediately + missing `.desktop` entry) and XWayland Latin-1 clipboard issue (`·` → `?`). Both are resolved in **Phase 1** (`LinuxDBusService` persistent connection + `daily.desktop` + `LinuxClipboardHelper` UTF-8).

---

## 9. Phase 1 Implementation Summary (Dec 28, 2026)

**Scope:** Native foundation with shared `.NET 10` C# core, zero WinUI/mobile/Supabase regressions.

### 9.1 Shared Core Guards (5 Files — Strictly Additive)
- [`Services/DatabaseService.cs`](../../Services/DatabaseService.cs): `#if WINUI_NATIVE || LINUX_NATIVE` for path override, `PRAGMA journal_mode=WAL; busy_timeout=5000`, and watermark cleanup.
- [`Services/SyncService.cs`](../../Services/SyncService.cs): `#elif LINUX_NATIVE` routing preferences/cache to `LinuxStoragePaths`.
- [`Services/Auth/SupabaseSessionGuardian.cs`](../../Services/Auth/SupabaseSessionGuardian.cs): `#elif LINUX_NATIVE` delegating session guard/load/save/destroy to `LinuxSessionPersistence`.
- [`Services/HabitsService.cs`](../../Services/HabitsService.cs): `#elif LINUX_NATIVE` guarding `AuthState.SignedOut` with `LinuxSessionPersistence.AllowDestroySession`.
- [`Services/IRenderedHtmlService.cs`](../../Services/IRenderedHtmlService.cs): `#elif LINUX_NATIVE` aliasing `WebView = Avalonia.Controls.NativeWebView`.

### 9.2 Linux Native Services (`Linux/Daily.Linux/Services/`)
- **`LinuxStoragePaths.cs`**: Canonical XDG Base Directory paths (`~/.local/share/Daily/Daily.db3`, `~/.config/Daily/settings.json`, `~/.cache/Daily/`, `/run/user/$UID/daily-linux-<user>-ipc.sock`) with `0700`/`0600` permissions.
- **`LinuxDesktopIntegrationService.cs`**: Auto-installs `~/.local/share/applications/daily.desktop` (`daily://` + `com.intellidream.daily.desktop://`), Orbit icon sync, and single-instance Unix domain socket IPC forwarding (instant OAuth PKCE callback handoff & window activation).
- **`LinuxDBusService.cs`**: Persistent singleton Session & System D-Bus connections (fixing GNOME Shell sender-disconnect notification cancellation), `desktop-entry="daily"` hint, and live `login1.PrepareForSleep` + `ScreenSaver.ActiveChanged` watchers that pause sync & `SupabaseSessionGuardian` when asleep/locked (**0 idle egress**).
- **`LinuxClipboardHelper.cs`**: UTF-8 safe clipboard (`wl-copy` / `xclip -target UTF8_STRING` / `xsel` + Avalonia fallback) fixing XWayland `·` / Romanian diacritic corruption.
- **`LinuxSessionPersistence.cs` & `LinuxAuthService.cs`**: Zero-prompt `0600` JSON + GNOME Keyring (`secret-tool`) mirror; Google PKCE OAuth using **RFC 8252 loopback HTTP (`http://127.0.0.1:19855/login-callback`)** as primary (immune to browser/Snap/Flatpak custom-scheme quirks) with `com.intellidream.daily.desktop://login-callback` + manual URL fallback, plus Email/Password sign-in.
- **`LinuxSettingsService.cs`, `LcarsPalette.cs`, `LinuxSkinManager.cs`, `LinuxLcarsSoundEngine.cs`**: Full 3-skin engine (`Liquid Glass`, `LCARS Classic TNG`, `LCARS Modern Picard`), stardate strip, skin-synced window/tray/`.desktop` icon, and 7-cue synthesized PCM WAV audio played via PipeWire (`pw-play`, with `paplay`/`aplay` fallback).

### 9.3 Shell, Views & Live Data
- **`Views/LoginView.axaml(.cs)`**: Google PKCE, Email/Password, manual callback fallback, offline diagnostics entry.
- **`Views/SettingsView.axaml(.cs)`**: 4 tabs (`Account & Sync`, `Appearance & LCARS`, `Loreen Veil`, `Linux Diagnostics`).
- **`MainWindow.axaml(.cs)`**: Dual navigation (**Floating Glass Capsule** + **Collapsible Left Sidebar**), `Ctrl+1..0`, `Ctrl+Shift+L`, `Ctrl+Shift+V`, `Ctrl+,`, `Ctrl+R`, `Ctrl+Q`, Close-to-Tray, live **Habits Card & Hub** wired directly to `IHabitsService` + SQLite WAL + incremental `SyncScope.Habits | SyncScope.Preferences`, plus embedded `MiniCosmosCanvas` (Skia GPU) and lazy `NativeWebView` (WebKitGTK).
- **Packaging:** `Linux/scripts/build-linux.sh` (`daily-linux-x64.tar.gz` & `daily-linux-arm64.tar.gz`) and updated `Linux/scripts/build-deb.sh` (`v0.2.0-phase1`).

---

## 10. Phase 2 Implementation Summary (Dec 28, 2026)

**Scope:** Core Daily Hubs (`Health Studio`, `TagDoS & Notes`, `Finances & SmartLedger`, `Weather`) + `daily.desktop` UTF-8 BOM fix + isolated GTK3 UTF-8 clipboard fallback. **ZERO modifications to shared `Services/`, `Models/`, `WinUI/`, `iOS/`, `MacOS/`, `Android/`, `WatchOS/`, `WearOS/`, or `supabase/`.**

### 10.1 Phase 1 Polish Fixes
- **Deep-Link UTF-8 BOM Fix (`LinuxDesktopIntegrationService.cs`):** Replaced `Encoding.UTF8` (which emits `\uFEFF` breaking GLib `GKeyFile`) with `new UTF8Encoding(false)` when writing `daily.desktop` — resolves `gio: Failed to load info for handler "daily.desktop"`.
- **UTF-8 Clipboard Fallback (`LinuxClipboardHelper.cs`):** Added isolated `python3` GTK3 `Gdk.SELECTION_CLIPBOARD` fallback so `·` and Romanian diacritics (`ăâîșț`) copy cleanly on stock Ubuntu/Zorin without `wl-clipboard`/`xclip`.

### 10.2 Shared Core Linked Directly (`Daily.Linux.csproj`)
- Added NuGet: `Microsoft.Extensions.Http` (`10.0.13`), `YahooFinanceApi` (`2.3.3`), `AngleSharp` (`1.5.2`).
- Linked directly (100% pure .NET): `TagdosParser`, `TagdosService`, `ReadinessEngine`, `IFinancesService`, `FinancesService`, `SmartLedgerParser`, `IMacroService`, `MacroService`, `IHeatmapService`, `HeatmapService`, `FinnhubService`, `YahooFinanceService`.

### 10.3 New Services, Skia GPU Charts & Hub Views
- **`LinuxHealthService.cs` + `HealthView.axaml(.cs)` + `Controls/HealthChartsCanvas.cs`:** 100% consumer-only (0 uploads), Pillar 3 scalar `Trends` projection (30-min cache), 8-day intraday HR cutoff preserving 90-day archived curves, disk cache, and 4 GPU Skia charts (`ReadinessRingCanvas`, `SleepHypnogramCanvas`, `IntradayHrCanvas`, `WeeklyTrendsCanvas`).
- **`TagdosView.axaml(.cs)`:** Live `ITagdosService` dual-pane Streams & Quick Notes editor, parsed pills preview, Memos, D-Bus reminder test notification, and **Loreen Veil + Hold to Peek**.
- **`FinancesView.axaml(.cs)`:** Live `IFinancesService` **Smart Ledger** (DSL editor + `SmartLedgerParser` summary + transactions), **Markets & Watchlist** (`YahooFinanceApi` / `Finnhub`), and **Macro & Global Heatmap**.
- **`LinuxWeatherService.cs` + `WeatherView.axaml(.cs)` + `Controls/WeatherBannerCanvas.cs`:** OpenWeatherMap with 15-min memory+disk cache, `ipwho.is` auto-detection, city search, `°C`/`°F` toggle, and procedural Skia atmospheric banner.
- **`MainWindow.axaml(.cs)`:** Live Phase 2 hub wiring, Dashboard tile updates, `SyncScope.Habits | SyncScope.Preferences | SyncScope.Finances | SyncScope.Tagdos`, and `daily://` deep links for `health`, `tagdos`, `finances`, `weather`.

---

## 11. Phase 3 Life Studio & Bug Fixes (Implemented & Verified on Yoga ARM64)

- **Scope discipline:** ZERO edits outside `Linux/` and this architecture doc. All 11 shared Phase 3 services/engines compile unmodified via `<Compile Include>` links.
- **Process / Dock Icon Fix:** Always configure `new X11PlatformOptions { WmClass = "daily" }` in `Program.cs` and write `StartupWMClass=daily` + absolute `Icon={InstalledIconPath}` in `daily.desktop`.
- **Clipboard Copy Fix:** Removed the short-lived `python3` GTK3 subprocess (which exited immediately without holding X11 selection ownership); now cleanly prefers `wl-copy` → `xclip -selection clipboard -target UTF8_STRING` → `xsel` → Avalonia persistent `TopLevel.Clipboard.SetTextAsync`.
- **Shared Core Linked (`Daily.Linux.csproj`):** `SmartReader 0.11.1`, `IPoesisService` / `PoesisService`, `IRssArticleService` / `RssArticleService`, `RssFeedService`, `MediaIntelligenceRegistry` (embedded `media_intelligence_seed.json`), `StoryClusterEngine`, `AstronomyEngine`, `AstronomyService`, `SGP4Propagator`, `CosmosCatalogRepository`, and full `Assets/Cosmos/` catalog (`stars_mag70.bin`, `bortle_world_grid.bin`, constellations, DSOs, Milky Way isophotes).
- **Cosmos Observatory (`Controls/CosmosObservatoryCanvas.cs`, `Views/CosmosView.axaml(.cs)`):** Real Skia GPU planetarium with 15,544+ stars (Ballesteros B-V colors), 88 IAU constellations, 219 Messier/Caldwell DSOs, Milky Way isophotes, Sun/Moon/planets, 3D Horizon & 360° Zenith modes, drag/scroll-zoom, object hit-testing, Time Machine (`-24h/-1h/-10m/Play/LIVE/+10m/+1h/+24h`), Bortle class lookup, and right Observatory Deck.
- **Poesis (`Views/PoesisView.axaml(.cs)`):** Live `IPoesisService` (zero startup egress), filters (`All/Poems/Prose/Journal/Favorites/Trash`), Read/Edit toggle, Paper Themes, alignment, per-entry & global Loreen Veil + Hold to Peek, Trash/Restore/Empty Trash, Stardate stamp, and on-device **SkiaSharp PNG Poem Card export** (`~/Pictures/PoesisCards/`).
- **News & Media Intelligence (`Views/NewsView.axaml(.cs)`):** Live 3-column studio (`Feeds` / `Articles` with framing & bias tags / `Reader`), offline `MediaIntelligenceRegistry`, `Bookmark`, `Open in Prism →`, and `Open in Browser`.
- **Prism Research Studio (`Services/LinuxPrismService.cs`, `Views/PrismView.axaml(.cs)`):** `65%/35%` split, up to 6 tabs (single active lazy `NativeWebView`), Omnibox (`PrismSearchEngineHelper.ResolveOmniboxInput`), Pinned Speed Dial, local SQLite + lean-egress Supabase sync (`prism_clips`, `prism_pinned_sites`), `→ TagDoS (#prism)`, `→ Poesis`, and Co-Pilot (local **Ollama** `127.0.0.1:11434` with instant offline extractive fallback).
- **Calendar (`Services/LinuxCalendarService.cs`, `Views/CalendarView.axaml(.cs)`):** Local SQLite month grid, selected day agenda, quick add event form, and account badges (Evolution Data Server / CalDAV sync planned for Phase 4).
- **Cross-Compiled Verification:** `dotnet build -c Release --no-restore` (`0 errors`) and `./Linux/scripts/build-linux.sh all` produced `daily-linux-arm64.tar.gz` (`46 MB`) and `daily-linux-x64.tar.gz` (`48 MB`), both confirmed containing `Assets/Cosmos/stars_mag70.bin`.
- **Upcoming Polish Pass:** After hardware validation across **Zorin OS 17 (Intel)**, **Zorin OS 18 (AMD)**, **Zorin OS (Meteor Lake + RTX 4070)**, and **Ubuntu ARM64 (Yoga Snapdragon)**, Phase 4 (`Orbit Constellation`, `MPRIS2`, `Multi-Cam`, `Positron`) will be paired with a dedicated **Visual & Feature Craftsmanship Polish Pass** to bring Linux UI depth closer to iOS/macOS/Android/WinUI.

### 11.1 Live Verification on Yoga Snapdragon (`MUBUNTU`, Ubuntu 26.10 ARM64) — Dec 28, 2026 (`23:29Z`)
- **Verified Working:** Copy report to clipboard (`OK`), `daily://` deep linking (`OK`), persistent D-Bus notifications (`GNOME show-banners=true`), `UPower` battery (`74% [Discharging] (5.7 W)`), PipeWire (`0.81`), SQLite WAL (`ok`, `69.38 ms`), `2.00x` HiDPI (`2440×1568` px), WebKitGTK 4.1 (`YES`).
- **Minor fix carried into Phase 4:** Replaced `·` separators with `|` in `LinuxDiagnosticsService.FormatReport` so stock XWayland clipboard without `wl-clipboard`/`xclip` never degrades `·` to `?`.

---

## 12. Phase 4 Implementation Summary — Ecosystem Continuity (Dec 29, 2026)

**Scope:** `Orbit Constellation`, `MPRIS2` / `PipeWire` / `UPower` local system remote, `Multi-Cam` + `OrbitLocalObsMjpegServer` + optional `v4l2loopback`, and `Positron (OAP/1)` with cross-compiled `positron-daemon` + `systemd --user` support. Zero edits to `iOS/`, `MacOS/`, `Android/`, `WatchOS/`, `WearOS/`, `DailyCore/`, `WinUI/`, `Services/`, or `supabase/`.

- **Additive Enum Guard (`Models/OrbitConstellationModels.cs`):** Added `OrbitDevicePlatform.Linux` (`"linux"`, glyph `\uE756`). Per Section 5.1 safety contract, `LinuxOrbitConstellationService` reads `orbit_devices`, reads/writes `orbit_drops`, and broadcasts on `orbit_remote:{userId}` — **never** upserting `platform = 'linux'` into `orbit_devices` until strict Swift/Kotlin enums ship.
- **`LinuxSystemControlService.cs`:** Pure managed D-Bus `MPRIS2` (`org.mpris.MediaPlayer2.*` metadata + Play/Pause/Next/Prev, `playerctl` fallback), `PipeWire` / `WirePlumber` (`wpctl`, `pactl` fallback), `UPower DisplayDevice` battery + wattage, `loginctl`/`ScreenSaver` lock, `login1` suspend, and 3-chime + critical D-Bus **Find My Linux** ping.
- **`LinuxOrbitConstellationService.cs`:** Persistent `orbit_device_key`, Realtime channel `orbit_remote:{userId}` (event `"cmd"`, matching ecosystem wire format), rolling `cmd_id` dedup + TTL check, full remote action dispatch (`media_control`, `volume_set`, `lock_screen`, `find_ping`, `loreen_veil`, `screen_director`, `prism_beam`, `clipboard`, `nudge`, `orbit_drop`), and automatic pause/resume on `PowerPauseChanged`.
- **`LinuxMultiCamService.cs`:** Links shared pure-.NET `OrbitLocalObsMjpegServer.cs` (`127.0.0.1:19847`), Avahi mDNS discovery (`avahi-browse -t -r -p _orbit-mesh._tcp`), direct MJPEG ingest + ~15fps live preview, and Linux-exclusive `v4l2loopback` virtual webcam bridge via `ffmpeg`.
- **`LinuxPositronService.cs`:** Full `OAP/1` client auto-reading `~/.config/orbit-positron/config.yaml`, LAN/localhost HTTP + WebSocket mission streaming (0 bytes Supabase streaming egress), Supabase REST fallback (`positron_nodes`, `positron_missions`), `--init-config` launcher, and `systemd --user` unit installer (`~/.config/systemd/user/positron-daemon.service`).
- **Views (`OrbitView.axaml(.cs)`, `PositronView.axaml(.cs)`):** 3-tab Orbit hub (`Constellation & Remote`, `Continuity Inbox`, `Multi-Cam & OBS`) and full Positron mission/diff/approval studio wired into `MainWindow` (`Ctrl+Shift+O`, `Ctrl+Shift+P`, deep links `daily://orbit`, `daily://constellation`, `daily://multicam`, `daily://positron`).
- **Packaging (`build-linux.sh`, `build-deb.sh`):** Automatically cross-compiles pure Go `positron-daemon` (`CGO_ENABLED=0`) for `linux/amd64` and `linux/arm64` into both release bundles; bumped `.deb` version to `0.4.0-phase4` with `StartupWMClass=daily` and `Suggests: avahi-utils, ffmpeg, v4l2loopback-dkms, playerctl`.
- **Verified Cross-Compiled Artifacts:** `daily-linux-arm64.tar.gz` (**52 MB**) and `daily-linux-x64.tar.gz` (**55 MB**), both confirmed containing `Daily.Linux`, `positron-daemon`, and `Assets/Cosmos/stars_mag70.bin`.

---

## 13. macOS-Parity Visual & Feature Craftsmanship Polish Plan

**Decision (Dec 29, 2026):** Pause Phase 5 (Local AI) and Phase 6 (Desktop Widgets) to bring **every hub & chrome element** on Linux to exact **macOS (`MacOS/Daily/`)** visual and interaction parity — even when that diverges from `WinUI` layout sharing.

### 13.1 Polish Sprint 1 — Design System, Dual-Pane Co-Pilot Shell & Living Modular Dashboard (Implemented)
- **Design System (`App.axaml`, `LiquidGlassBackdrop.cs`, `LiquidGlassCard.cs`, `CircularProgressRing.cs`, `VectorIcons.cs`):**
  - Exact macOS `ThemeColors.swift` tokens (`#00E5FF` cyan, `#4A9EFF` blue, `#FF2D55` pink, `#AF52DE` purple, `#00E676` green, `#FF9500` orange).
  - Exact Skia GPU `LiquidGlassBackground.swift` 4-stop deep navy vertical gradient (`#030609 → #050F1A → #0D1A35 → #132B4A`) + top-center screen-blend radial ambient glow (or pure `#000000` OLED in LCARS).
  - Exact `GlassCard.swift` acrylic `#BF080F1E` fill, 4-stop diagonal specular border, soft drop shadow; asymmetric `CornerRadius(18,4,4,18)` + 5px left bar in LCARS.
  - Custom Skia GPU **`CircularProgressRing`** with linear gradient arc & subtle glow.
  - **`VectorIcons.cs`**: 38 crisp 24×24 SVG vector paths replacing raw emojis across chrome, sidebar, capsule, and dashboard cards.
- **Living Modular `DashboardView` (`Views/DashboardView.axaml(.cs)`):**
  - Aurora **`HeaderGreetingView`** (`CornerRadius=24`, gradient-ringed avatar + green sync dot, cyan date micro-pill, 3 circular glass action buttons) + authentic **LCARS Hero & Command Deck** (`+150 ML`, `+1 SMOKE`, `HEALTH`, `MONEY`, `TAGDOS`).
  - Live glance cards pulling real data: **Weather (`01-MET`)**, **Habits & Cravings (`06-HAB`)** with dual Skia progress rings & macOS quick chips (`100`, `150`, `300`, `Cig`, `Heat`), **Health (`04-BIO`)**, **Money (`07-FIN`)**, **TagDoS (`08-OPS`, Loreen Veil aware)**, **Cosmos (`09-COS`)**, **News (`05-NEW`)**, **Poesis (`11-POE`)**, **Prism (`10-PRI`)**, and **Orbit & Linux Telemetry (`13-SYS`)**.
- **Dual-Pane Co-Pilot Shell (`MainWindow.axaml(.cs)`, `CompanionPaneView.axaml(.cs)`):**
  - Slim transparent Top Chrome Bar (`Sidebar Ctrl+S`, `Dual-Pane Ctrl+D`, `Orbit live pill`, LCARS top segmented bar, `Veil`, `Sync`, `Settings`).
  - Authentic 220px **macOS Collapsible Sidebar** with vector icons, active gradient pills, monospace shortcuts (`^1..^0`, `^⇧L`, `^⇧O`, `^⇧P`, `^,`), and bottom User Profile card.
  - Single-instance `DashboardView` in left Master column (`450px`) + `1px` glass crease (or `3px` 4-segment LCARS conduit) + Detail Pane (`CompanionPaneView` on Dashboard, or active Studio view). Auto-collapses cleanly below `960px`.
  - Upgraded **Floating Glass Capsule** (exact 5 primary tabs: `Dashboard`, `Money`, `TagDoS`, `Health`, `Habits`; inactive icon-only, active glowing cyan→blue gradient pill; LCARS pure-black bar with end-caps).
- **Verified Bundles:** `daily-linux-arm64.tar.gz` (**52 MB**) & `daily-linux-x64.tar.gz` (**55 MB**), 0 build errors.

### 13.2 Polish Sprint 2 — Habits Studio (Implemented)
- **Skia GPU Hero Gauges (`Controls/HabitsGaugesCanvas.cs`):**
  - **`WaterProgressWaveCanvas`** (port of `WaterProgressWaveView.swift`): Ambient radial glow, frosted glass vessel, multi-liquid stratified dual out-of-phase sine waves (Water bottom `#00E5FF`/`#4A9EFF`, Tea middle `#84CC16`/`#3F6212`, Coffee top `#F59E0B`/`#92400E`), 2.5s surge animation settling cleanly to 0% idle CPU, segmented outer progress ring, central readout, and beverage breakdown strip.
  - **`SmokesLungsGaugeCanvas`** (port of `SmokesLungsGaugeView.swift`): Anatomical Vector Lungs + bronchial airway tree `SKPath` interpolating smoothly from pink `#FF6B8B` → dusty rose → ashen gray `#78716C` → dark slate `#4B5563` → charcoal `#27272A` with subtle breath-pulse animation, 252° segmented outer arc by smoke type, and strict today-only craving badge.
- **Habits Studio (`Views/HabitsView.axaml(.cs)`):**
  - Matches `HabitsMainView.swift`, `HabitQuickActionGrid.swift`, `HabitHistoryAndHeatmapView.swift`, and `HabitGuidanceSheet.swift`.
  - Pinned top Day Navigator (`◀`, calendar date pill, `Today` jump, `▶`, Back button, Guidance sparkles trigger) + `Bubbles` / `Smokes` segmented pill switcher (authentic LCARS pills in LCARS skin).
  - Hero Skia gauges with 10s craving-badge refresh timer (strictly paused when hidden or not on Today/Smokes).
  - Quick Logging Grid with **`1x|2x|3x|5x` multiplier bar**, inline **Custom** water form, exact 6 Bubbles presets (`{"drink":"..."}` metadata), 4 Smokes presets (`{"type":"..."}` metadata), and glowing **`Craving Emergency Protocol (4D)`** banner.
  - Collapsible Daily Logs Timeline with delete wired to `IHabitsService.DeleteLogAsync`, **7-Day Performance** rounded gradient bar chart, **Smokes Financial & Recovery Savings** card (`GetSmokesFinancialsAsync` — Money Saved RON, Cigs Avoided, Life Regained), **16-Week (112-day) Consistency Heatmap** (`GetConsistencyAsync` with interactive tooltip & legend), and **Today's Beverage Breakdown**.
  - Integrated **Scientific Guidance & 4D Craving Recovery Overlay** (Circadian Hydration 5 slots, 4-level Armstrong Urine Scale, Drink Hydration Index, interactive 5-Min Delay Countdown Timer, 4D steps, Recovery Milestones).
- **Wiring & Cross-Platform Metadata Parity:**
  - Replaced legacy inline `HabitsPage` in `MainWindow.axaml(.cs)` with `<views:HabitsView x:Name="HabitsPanel" />` (`NavigateBackRequested`, `ApplySkin`, `EnsureLoadedAsync`).
  - Updated `DashboardView.axaml.cs` quick chips to emit exact metadata JSON (`{"drink":"Coffee"}`, `{"drink":"Small Water"}`, `{"drink":"Large Water"}`, `{"type":"Cigarette"}`, `{"type":"Heated Tobacco"}`) so stratified wave layers and smoke breakdown stay synchronized with macOS.
- **Verified Bundles:** `daily-linux-arm64.tar.gz` (**52 MB**) & `daily-linux-x64.tar.gz` (**55 MB**), 0 build errors.

### 13.3 Polish Sprint 3 — Health Studio (Implemented)
- **Skia GPU Biometric Canvases (`Controls/HealthChartsCanvas.cs`):**
  - **`DualActivityRingsCanvas`** (`HealthMainView.activityHeroCard`): Concentric cyan Steps (`/ 10,000`) & coral-orange Active Calories (`/ 550`) rings with centered pink heart glyph.
  - **`ReadinessRingCanvas`** (`ReadinessStudioView`): Linear-gradient status arc (`ReadinessStatusHelper.GetColorHex`) with compact mode for overview preview cards.
  - **`SleepScoreRingCanvas`** (`SleepStudioView`): 80×80 radial sweep gradient (cyan → blue → purple) with score & quality rating.
  - **`HourlyStepsHistogramCanvas`** (`HourlyStepsHistogramView.swift`): 24-hour cadence bars (`>=1000` cyan, `>=250` blue, `<250` translucent white) with peak activity callout.
  - **`SleepHypnogramCanvas`** (`SleepHypnogramView.swift`) + **`StageProportionBarCanvas`**: 4-level clinical hypnogram (`Awake`, `REM`, `Light`, `Deep`) with dashed vertical hour grid lines, live hover stage inspection readout (`StageInspected` event), bedtime/asleep/wake ticks, and proportional fallback bar.
  - **`IntradayHrCanvas`** (`HeartRateCurveView.swift`) + **`HrZonesBarCanvas`**: Gradient area HR curve with dashed RHR reference line and multi-segment 4-zone intensity bar.
  - **`IntradayStressCanvas`** (`StressStudioView.swift`): Rounded capsule vertical timeline bars colored by autonomic load (`#00E5FF` / `#00FFB2` / `#FFA726` / `#FF5252`).
  - **`WeeklyTrendsCanvas`** (`HealthTrendsView.swift`): Multi-metric rounded capsule bars supporting Readiness, Stress, fluctuating (normalized min–max), and cumulative modes with partial-day opacity.
  - **`MonkeyMascotCanvas`** (`MonkeyMascotView.swift`): Expressive procedural vector mascot (caramel coat, peach mask, ear wiggle, mood-driven eyes/mouth, zen cyan leaf / busy bubble / overheated ice pack) with self-settling 4-cycle breath halo (0% idle CPU).
- **Full 6-Tab Health Studio (`Views/HealthView.axaml(.cs)`):**
  - Pinned header bar (circular Back button, centered Day Navigator pill with `Today` jump, Refresh, Source Device filter dropdown colored via `DeviceColorPalette`) + crisp stroked vector icons (`VectorIcons.ChevronLeft`, `Refresh`, `Watch` added).
  - Exact 6 sub-tabs: **`Overview`**, **`Readiness`** (3 pillars + weighted contributors + baselines + `DeviceOriginBadge`), **`Sleep`** (split-night segment chips, score ring, `SleepVerdictCard`, `SleepAdviceCard`, interactive hypnogram, 2×2 architecture grid, daytime naps), **`Stress`** (animated Monkey mascot dial, Autonomic Tone Balance dual bar, 2×2 physiological drivers, intraday stress rhythm, **Interactive Guided Autonomic Breathwork Studio** with 4 protocols & automatic pause on tab exit, Monkey's Golden Rules), **`Vitals`** (HR curve, 4 zones, sensor vitals grid), **`Trends`** (7-day evolution cards with AVG/HIGH/LOW/TOTAL|LATEST stats).
  - Strictly consumer-only (0 Supabase uploads; scalar-only Trends; 8-day HR cutoff).
- **Wiring:** `MainWindow.axaml.cs` now wires `HealthPanel.NavigateBackRequested` and calls `HealthPanel.StopTransientAnimations()` when navigating away from Health.

### 13.4 Polish Sprint 4 — Weather & Cosmos Studios (Implemented)
- **Weather Studio (`Services/LinuxWeatherService.cs`, `Controls/WeatherBannerCanvas.cs`, `Views/WeatherView.axaml(.cs)`):**
  - Enriched `LinuxWeatherSnapshot` with `TempMin`, `TempMax`, `WindDeg`, `VisibilityMeters`, `LocationSource`, `WindCardinalDirection`, and `PopMax` on `LinuxDailyForecastItem` (0 extra network calls; backward-compatible disk cache).
  - Added Skia GPU **`WeatherGlyphCanvas`** (glowing multicolored Sun/Moon/Clouds/Rain/Thunder/Snow/Mist keyed off OpenWeatherMap icon codes) and **`TempRangeTrackCanvas`** (`#4A9EFF → #00E5FF → #FFD166` temperature range bar).
  - Rebuilt `WeatherView` to match `WeatherDetailView.swift`, `HourlyForecastCarousel.swift`, `DailyForecastCard.swift`, `AtmosphericMetricTile.swift`, and `CitySearchSheet.swift`: pinned Location Bar (Back, location + source pill, Auto-Location, Cosmos shortcut, `°C/°F`, Refresh, Search), Hero card, 24h carousel, 5-day range rows, 2×3 atmospheric grid, and 300ms-debounced City Search modal with 6 popular cities.
- **Cosmos Observatory (`Controls/CosmosObservatoryCanvas.cs`, `Controls/CosmosInspectorCanvases.cs`, `Views/CosmosView.axaml(.cs)`):**
  - Upgraded `CosmosObservatoryCanvas` with **Red Night-Vision mode**, **`ShowAtmosphere` toggle**, `SelectedTitle` targeting reticle, `CameraChanged` event, `FocusOn(az, alt, fov)` helper, `StopTimer()`, and modern `SKFont` text rendering (eliminating obsolete `DrawText` warnings).
  - Added **`MoonPhaseInspectorCanvas`** (exact lit/shadow terminator + lunar maria) and **`JupiterMoonsInspectorCanvas`** (live Io/Europa/Ganymede/Callisto eyepiece positions via `GetJupiterMoons` + Saturn ring tilt readout).
  - Rebuilt `CosmosView` to match `CosmosDetailView.swift`: responsive split Sky Dome + collapsible 364px Observatory Deck, floating Top HUD (Back, Weather shortcut, live heading readout, Night-Vision, Layers popover, Split/Full-Bleed, Catalog Search), Zoom Presets strip (`85°/45°/22°/12°` + `Atmosphere` + `Planisphere`), floating Target Inspector card, Time Machine console (`1×/15×/60×/600×`), clickable Solar System centering rows, and Circadian Skyglow card.
- **Icons & Wiring (`Controls/VectorIcons.cs`, `MainWindow.axaml.cs`):** Added 11 crisp stroked icons (`Search`, `MapPin`, `Layers`, `Crosshair`, `Eye`, `Maximize`, `Close`, `Wind`, `Cloud`, `Thermometer`, `Sunrise`), wired Back/cross-hub Weather ↔ Cosmos navigation, and called `CosmosPanel.PauseWhenHidden()` when leaving Cosmos.

### 13.5 Polish Sprint 5 — Finances & TagDoS Studios (Implemented)
- **Finances Studio (`Views/FinancesView.axaml(.cs)`):**
  - Pinned header bar (circular Back button, **`Money | Stocks | World`** green-gradient switcher matching `FinancesMainView.swift`, LCARS `TREASURY // LEDGER` rule, Refresh).
  - **`Money` tab**: Net Worth Hero Card (`36px` total, green EUR estimate, `Edit Ledger` pill, `DEPOZITE` / `SOLD` / `INCOMING` / `DENTIST` badges), dynamic section cards (`+ Adaugă` pill, section totals + raw units), inline `[-]`/`[+]` steppers (`SmartLedgerParser.AdjustItemAmount` + Supabase save), percentage-of-section progress bars, clickable note chips, and **3 modal overlays**: **Quick Adjust** (1-tap scaled/unscaled delta chips, exact raw DSL input with live Lei preview, notes edit, delete), **Add Ledger Category**, and **Raw DSL Editor** (`Recalculate Totals` + save).
  - **`Stocks` tab**: Market filter pills (`All | Equity | Crypto | Forex`), ticker lookup + Watchlist loader, rich quote cards with `% change` pill, `DAY RANGE`, and compact `VOLUME` (`K/M/B`).
  - **`World` tab**: **Global Pulse (6 Core Pillars)** cards with tinted `Insight` strips + **Global Real Rates (`Rate − Inflation`)** heatmap with pink→orange→green scale legend and real-rate pills.
- **TagDoS & Notes Hub (`Views/TagdosView.axaml(.cs)`):**
  - Pinned header bar (Back, title, Hold-to-Peek **Loreen Veil**, `Import`, `+ New`, `Sync`) + horizontal selector bar (**`All` | `S1..SN` | `Quick Notes`**) with active counts matching `TagdosNotesHubView.swift`.
  - **`All` overview**: Stream glass cards with semantic colored pill chips + pinned Quick Notes preview strip.
  - **Individual Stream**: Editable title (Rename/Delete modal), active tags/groups count, in-place **`Raw DSL` toggle**, D-Bus reminder trigger, cluster cards with semantic pill chips (`Urgent` `#FF2D55`, `Financial` `#00E676`, `TemporalOrMetric` `#FF9500`, `Standard` `#00E5FF`, `Completed` strikethrough + green check, leading star badge), per-cluster `+ Tag`, and collapsible **`Active Memos`** editor card.
  - **`Quick Notes` tab**: Pinned-first glass list + editor pane (Title, Pin toggle, Content, Save/Delete), fully Loreen Veil aware.
  - **4 modal overlays**: **Pill Actions** (`Complete`, `Move to Front`, `Recycle to Back`, `Delete`, `Save Text`), **Add Tag**, **Rename/Delete Stream**, and **Import External Tasks** (`Append` / `New Stream` / `Replace` via `TagdosParser.PrepareImportItem`).
- **Icons & Wiring (`Controls/VectorIcons.cs`, `MainWindow.axaml.cs`):** Added 11 crisp stroked icons (`Plus`, `Minus`, `Edit`, `Trash`, `Sliders`, `Download`, `Pin`, `Globe`, `TrendingUp`, `Wallet`, `Star`) and wired Back navigation for both hubs.

### 13.6 Polish Sprint 6 (v2) — True macOS Parity Rebuild: News Studio & Prism Research Studio (Implemented)
- **AngleSharp W3C HTML5 DOM Article Extractor & Liquid Glass HTML Reader (`Services/LinuxArticleReaderService.cs`, `Services/LinuxSettingsService.cs`):**
  - Full port of `DailyCore/Sources/DailyCore/Services/ArticleExtractor.swift` + `MacOS/Daily/Views/News/ArticleWebView.swift` using **AngleSharp 1.5.2** DOM parsing instead of regex:
    - Google News RSS redirect / canonical URL resolution before extraction.
    - **4-layer pipeline**: (0) Full-text RSS fast path (Medium/Substack teaser detection + noise stripping) → (1) Shared `SmartReader` (menu-artifact guard) → (2) **JSON-LD `articleBody`** → (3) **AngleSharp DOM multi-candidate readability scoring** (semantic class bonuses, link-density penalty, boilerplate removal).
    - **Rich HTML sanitizer (`SanitizeRichHtmlAndBlocks`)**: preserves semantic formatting (`h1..h4`, `p`, `strong/b`, `em/i`, `a`, `blockquote`, `ul/ol/li`, `pre/code`, `table`, `figure/img/figcaption`, `hr`, Substack `.pullquote`/`.callout-block`/`.substack-subtitle`/`.footnote`), promotes `data-src`/`srcset`, upgrades Substack `w_1200` / Medium `v2/resize:fit:1000`, strips tracking pixels, and deduplicates the hero image.
    - **Exact macOS `ArticleWebView.swift` HTML/CSS template (`GenerateReaderHtml`)**: Dark (`#1A1423`), Sepia (`#EDE5D9`), and LCARS (`#000000`) reader themes, `800px` centered `.article-wrap`, reading time + extraction badge, paywall card with Prism handoff link. Also emits structured `ArticleBlock`s for `--wayland` fallback without WebKitGTK.
    - **Monthly Personal Media Diet tracker** (`media_diet_YYYY-MM.json`, zero egress): deduplicated read counts across Left/Center/Right/Independent, High Factuality %, Independent Ownership %, and Blindspot stories read.
    - **Orbit Lens cross-spectrum discovery (`ExpandSpectrumForQueryAsync`)** via Google News RSS + deterministic **Instant Spectrum Synthesis (`SynthesizeCluster`)** (Shared Facts + How Framing Differs).
- **News Studio (`Views/NewsView.axaml(.cs)`):**
  - Rebuilt from a cramped 3-column layout to the exact macOS **Single-Column Feed Hub** (`MaxWidth=860`) + **Full-Area In-Place Reader Overlay**:
    - Pinned header with Back button, expanding Search capsule, **Media Diet balance bar button (`Spectrum`)**, Manage Feeds modal, Refresh, and Category selector.
    - 4-tab switcher (`Live Feed` | `Orbit Lens` w/ cluster count badge | `Read Later` | `Favorites`), Source picker (`All News (Consolidated)` + individual feeds), Orbit Lens `Multi-Source`/`Blindspots` sub-lens + **`Expand Spectrum`**.
    - Rich `NewsArticleCard`s (`92×92` async thumbnails, clickable publisher + `OutletMicroBadge`, framing pill, `BiasSpectrumBar`, Read Later, Favorite, Open in Prism).
    - **In-Place Reader Overlay** (`← Stories` preserves scroll): renders via **`NativeWebView.NavigateToString`** (intercepting link clicks via `NavigationStarted` to open in Prism!), Dark/Sepia theme toggle, `A-`/`A+` font scaling (persisted), **floating Related Stories bar**, and collapsible **`PerspectivesComparisonPane`** (`370px`) with Blindspot alert, Instant Spectrum Synthesis, bias filter pills, and clickable cross-outlet cards.
    - Modals: `MediaDietModal`, `SourceTransparencyModal`, `ManageFeedsModal`.
- **Prism Research Studio (`Services/LinuxPrismService.cs`, `Views/PrismView.axaml(.cs)`, `MainWindow.axaml.cs`, `Services/LinuxClipboardHelper.cs`):**
  - Extended `LinuxPrismService` with **Vault Folders** (`prism_folders` SQLite + Supabase delta sync, 8-color palette), **Tags**, **30-day Vault Trash** (`Restore` / `Delete` / `Empty Trash` + auto-purge), **Local Browsing History** (`prism_history`, zero egress), **Omnibox Autocomplete** (Pins + Vault + History), clip metadata editing, and smarter **Ollama + offline extractive Co-Pilot** (5000-char real page text + highlighted selection).
  - Rebuilt `PrismView` to match `PrismMainView.swift` & `PrismSideStudioPane.swift`:
    - Wide live canvas by default + **Side Studio (`Co-Pilot | Vault`)** that toggles between **Docked** and **Floating Overlay**.
    - **Horizontal Tab Strip OR Vertical Tabs Sidebar** (persisted), **Private Ephemeral Tabs** (`Ctrl+Shift+N`), **Tab Sleep/Hibernate**, Duplicate/Close Others, **Reopen Closed Tab (`Ctrl+Shift+T`)**, `Ctrl+L / Ctrl+T / Ctrl+W / Ctrl+D / Ctrl+Y`.
    - Unified glass Omnibox with lock/private/reader badge, clickable search engine badge (`G`/`DDG`/`BRV`/`AI`), live autocomplete dropdown, zoom controls (`-`/`100%`/`+`), **Reader Mode toggle** (reuses `LinuxArticleReaderService.GenerateReaderHtml`), saved-bookmark indicator, History modal, and **Full-Research Focus Mode** wired to `MainWindow` (`FullResearchModeChanged`) to collapse `MasterPane`.
    - **Live Page Context Extraction** via `NativeWebView.InvokeScript(...)` (`document.title`, `window.getSelection()`, `document.body.innerText`) + `NewWindowRequested` opening links in new tabs.
    - Aurora Start Page with **UTF-8 Clipboard URL Quick-Open banner** (`LinuxClipboardHelper.GetTextUtf8Async`), search bar + engine chips, Speed Dial with real async favicons + unpin + `+ Pin Site` modal, Recent History strip, and floating Toast notifications.
- **Icons (`Controls/VectorIcons.cs`):** Added `History`, `Folder`, `Shield`, `Copy`, `Send`, `Undo`, `PanelRight`, `LayoutList`, `AlertTriangle`, `Scale`, `Tag`.

### 13.7 Polish Sprint 7 — Poesis Literary Folio Studio & Calendar Multi-View Studio (Implemented)
- **Poesis Literary Folio Studio (`Views/PoesisView.axaml(.cs)`, `MainWindow.axaml.cs`):**
  - Full port of `PoesisMainView.swift`, `PoesisFolioReaderView.swift`, `PoesisEditorSheet.swift`, and `PoesisPoemCardRenderer.swift`:
    - **Exact 5 macOS Paper Themes**: `Midnight` (`#0B1020→#131C33`), `Parchment` (`#F5EFE1→#EAE0CB`), `Obsidian` (`#0D0B09→#191510`), `Aurora` (`#0F172A→#18243D`), `Velvet` (`#1E1218→#2D1924`) with vertical gradients, matching ink/muted/accent tokens, and inline 5-swatch picker.
    - **Left Folio Column (`320px`, collapsible in Zen Mode)**: Back button, `PERSONAL LOG` LCARS rule, Full-Studio expand toggle wired to `MainWindow` (`FullStudioModeChanged`), **Reorder Mode** (`↑`/`↓`), Loreen Peek toggle, Sync, `+ New`, search capsule, filters (`All`, `Poem`, `Prose`, `Journal`, `Drafts`, `★`, `Trash (N)` w/ 30-day banner & `Empty Trash`), and **Folio Collections** strip + `NewCollectionModal`.
    - **Right Literary Folio Reader**: `LoreenFont` cipher rendering when veiled (matching macOS — no crude black cover box!), 3-button verse alignment (`L`/`C`/`R`), **`✦` stanza dividers** for poems, **Drop Cap** for prose/journal, tags & mood pills, footer stamp (`verses · stanzas · SD {stardate}` + `ContextMeta`), `→ TagDoS` quick-note export, Trash, and `Edit`.
    - **In-Place Rich Editor Overlay**: Kind selector, Title, multi-line Epigraph/Subtitle, full-height Body, bottom bar with Paper swatches, Font (`serif`/`sans`/`mono`), Size (`small`/`medium`/`large`), Align, `Drop Cap`, `✦ Divider`, `Loreen Veil`, Collection picker, Tags, and Mood chips.
    - **Interactive Poem Card Export Preview Modal**: live preview with Paper swatches, Align, Aspect (`Auto`/`4:5`/`1:1`), `LCARS`, `Stardate`, and `Context` toggles; **`Save PNG`** renders high-DPI SkiaSharp PNG to `~/Pictures/PoesisCards/`.
- **Calendar Multi-View Studio (`Services/LinuxCalendarService.cs`, `Views/CalendarView.axaml(.cs)`):**
  - Expanded `LinuxCalendarService` with **Accounts CRUD** (`AddLocalCalendarAsync`, `ToggleAccountActiveAsync`, `DeleteAccountAsync`), range/search queries, **`LocalCalendarTodo` Tasks** CRUD, and **RFC 5545 `.ics` export** (`~/Documents/DailyCalendar_*.ics`).
  - Rebuilt `CalendarView` with pinned header (`Month | Week | Day | Agenda` switcher, live search, `‹ Today ›`, `.ics` export, `+ Event`), collapsible left sidebar (**Mini Month Navigator**, **My Calendars** filter + `+ Add` modal, **Tasks** checklist), **Week & Day hourly timelines** (`06:00–23:00`) with live red current-time indicator line, **Agenda** 30-day grouped feed, rich **`EventEditorModal`** (Create/Edit/Delete, duration pills `30m/1h/2h`, date shift, 8 color swatches), **`NewCalendarModal`**, and floating Toast notifications.
- **Icons (`Controls/VectorIcons.cs`):** Added `AlignLeft`, `AlignCenter`, `AlignRight`, `ArrowUp`, `ArrowDown`, `ImageIcon`, `Clock`, `ListView`, `ExportCard`.

### 13.8 Polish Sprint 8 — Orbit Constellation, Positron Command Center, Settings Studio & Login Welcome (Implemented — All Polish Sprints 1–8 Complete!)
- **Orbit Constellation & Multi-Cam Director (`Views/OrbitView.axaml(.cs)`):**
  - Pinned header with Back button, live connection status dot (`Realtime Live` / `Offline`), segmented switcher (`Constellation | Continuity Inbox (badge) | Multi-Cam Director`), and Refresh.
  - Local remote deck: circular stroked MPRIS2 media buttons, PipeWire volume slider & mute pill, Linux device card with live UPower battery progress bar, `Find My Linux`, and `Lock Screen`.
  - Rich **Fleet Device** cards with online dot, visual battery progress bars, remote controls, and **`Drop →`** shortcut pre-targeting Continuity Inbox.
  - **Continuity Inbox** with **`Paste Clipboard`** button (`LinuxClipboardHelper.GetTextUtf8Async`) + 24h incoming drops cards.
  - **Multi-Cam Director**: dark Program Monitor with **`ON AIR` / `STANDBY`** live badge, OBS status pill, Avahi `_orbit-mesh._tcp` scan, direct MJPEG stream, and `v4l2loopback` virtual webcam controls + floating Toast notifications.
- **Positron Command Center (`Views/PositronView.axaml(.cs)`):**
  - Pinned header with Back button, OAP/1 connection dot, Refresh, and **`Setup & Daemon`** modal (`Init & Start Local Daemon`, `Install systemd --user`, Endpoint URL & Bearer token).
  - **4 Visual Quota Bars** (`Gemini 5h`, `Gemini Wk`, `3P 5h`, `3P Wk`) with color thresholds (`<65%` cyan, `65–85%` amber, `>=85%` red).
  - Mission rail filter pills (`All | Active | Approval | Done`), amber Pending Approval banner (`Approve`/`Deny`), and **`Stream | Diff`** toggle with **syntax-colored unified git diff viewer** (`+` green, `-` red, `@@` cyan, headers bold white).
- **Settings Studio (`Views/SettingsView.axaml(.cs)`):**
  - Pinned macOS `Settings` / `SYSTEMS // CONFIG` header with Back button, LCARS segmented rule, and **5-pill section switcher** (`Account & Sync | Appearance | Loreen Veil | Workspace | Diagnostics`).
  - Centered `MaxWidth=900` grouped glass cards: Profile avatar header, **3 Visual Skin Preview Cards** with mini color swatches, **Navigation Shell Cards** (`Floating Glass Capsule` vs `Collapsible Left Sidebar`), **LCARS Audio SFX**, **Loreen Veil** cipher preview, **Workspace Preferences** (Dual-Pane toggle wired live to `MainWindow`, News Reader theme, Prism search engine + About DayOne Linux card), and all **6 Phase 0 Diagnostics cards** + UTF-8 Markdown export.
- **Login Aurora Welcome (`Views/LoginView.axaml(.cs)`):**
  - Radial cyan/blue aurora halo behind Orbit emblem, optional LCARS `DAYONE // ACCESS · STARDATE` rule, sleek `Width=420` Liquid Glass auth card with high-contrast **`Sign in with Google`**, Email/Password inputs, manual OAuth callback fallback expander, and `"Continue without signing in →"`.
- **MainWindow Wiring (`MainWindow.axaml.cs`):** Wired `NavigateBackRequested` for `Orbit`, `Positron`, and `Settings`, plus live `DualPaneChanged` from `Settings`.

> **Polish Milestone Reached:** Sprints 1–8 are now complete across every single module in `Daily.Linux`.

---

## 14. Phase 5 — Local AI Engine & Smart Periodic Briefing (Implemented)

- **Local AI Service (`Linux/Daily.Linux/Services/LinuxLocalAiService.cs`):**
  - Probes local Ollama daemon (`http://127.0.0.1:11434/api/tags`, 2.5s timeout) and discovers installed models.
  - Streams `/api/pull` downloads with live `%` progress callbacks for recommended local models (`llama3.2:3b`, `qwen2.5:3b`, `gemma3:4b`).
  - Optional Gemini 2.5 Flash enrichment fallback (`4.2s` strict timeout) when Ollama is offline and a user-supplied key is configured.
  - Deterministic zero-egress on-device synthesis guaranteed whenever both Ollama and Gemini are unavailable.
- **Smart Periodic Briefing Engine (`Linux/Daily.Linux/Services/LinuxSmartBriefingService.cs`):**
  - 4 diurnal slots: `Morning` (`05:00–11:59`), `Midday` (`12:00–16:59`), `Evening` (`17:00–21:59`), `Night` (`22:00–04:59`).
  - Aggregates local cached snapshots across **Weather**, **Habits**, **Health**, **Calendar & Tasks**, **TagDoS**, **Finances**, and **News** with **zero extra Supabase egress**.
  - 45-minute disk cache at `~/.cache/Daily/briefing_YYYY-MM-DD_<slot>.json`.
  - Auto-present morning check (`ShouldAutoPresentMorningBriefing` / `MarkMorningBriefingPresented`) plus optional D-Bus notification (`SendBriefingNotificationIfEnabledAsync`).
- **Smart Briefing Overlay (`Linux/Daily.Linux/Views/SmartBriefingOverlayView.axaml(.cs)`):**
  - Full-area Aurora (Liquid Glass) / OLED (LCARS) overlay mounted in `MainWindow` (`Ctrl+Shift+B`, top-bar Sparkles button, Dashboard diurnal strip, or `daily://briefing` deep link).
  - Sequential card reveal with word-by-word typewriter animation, luminous active border, click/tap to reveal instantly, `Copy Brief`, `→ Poesis`, `→ TagDoS`, and diurnal CTA (`Let's Start the Day` / `Continue Day` / `Wind Down` / `Rest Well`).

---

## 15. Phase 6 — DayOne Glance, Desktop Widgets, User Profile Photo, 7-Section Settings & HUNNICUT Live Verification (Implemented)

- **User Profile Photo (`Linux/Daily.Linux/Services/LinuxUserAvatarService.cs`):**
  - Downloads and caches the Supabase user avatar locally at `~/.cache/Daily/user_avatar.img` (+ `.url` metadata) for instant zero-latency rendering on cold start.
  - Displayed across **Top Chrome (`28×28`)**, **Sidebar Footer (`28×28`)**, **Dashboard Hero Ring (`48×48`)**, **DayOne Glance (`28×28`)**, and **Settings Account Card (`54×54`)** with glowing gradient ring, provider dot, `Refresh Photo`, and automatic clear on sign-out.
- **DayOne Glance Companion Popover (`Linux/Daily.Linux/Views/GlanceWindow.axaml(.cs)`):**
  - Frameless translucent `368×612` companion popover matching `MacOS/Daily/Views/MenuBar/MenuBarCompanionView.swift` (`WindowDecorations="None"`, draggable header, LCARS & Liquid Glass themes).
  - Live Weather & Vitals tiles, Cosmos Moon phase, Orbit Mesh + MPRIS2/PipeWire controls, Hydration (`+150ml`/`+250ml`/`+500ml`), Smokes (`+1 Cig`/`Breathe`), TagDoS Quick Entry (`Note | TagDo`), 4×2 quick-jump grid, `Toggle Widgets`, and `Exit DayOne`.
  - Accessible via tray left-click (configurable), tray menu, top-bar icon, `Ctrl+Shift+G`, or `daily://glance`.
- **Desktop Widgets & GNOME Companion (`Views/DesktopWidgetWindow.axaml(.cs)`, `Services/LinuxWidgetHostService.cs`):**
  - 4 frameless translucent draggable desktop widget kinds: **`glance`** (`330×178`), **`habits`** (`316×158` w/ live `+250ml` & `+1`), **`weather_cosmos`** (`326×170`), and **`tagdos`** (`326×196`).
  - Saves `(X, Y)` coordinates when unlocked; supports `Always on Top`, `Lock Positions`, `Reset Positions`, and live skin sync.
  - Exports local snapshot JSON at `~/.cache/Daily/widget_snapshot.json` (zero extra network egress).
  - One-click installer for GNOME Shell **45–50** ESM top-bar companion extension at `~/.local/share/gnome-shell/extensions/daily-widgets@intellidream.com/` (`metadata.json` + `extension.js`).
- **7-Section Settings Studio (`Linux/Daily.Linux/Views/SettingsView.axaml(.cs)`):**
  - Expanded from 5 to **7 macOS-style pill sections**: **`Account | Appearance | Features | Smart AI | Widgets | Loreen Veil | Diagnostics`**.
  - Added full **Features** controls (Weather auto-location & units, Habits water target & smokes baseline, News theme & font scale, Prism search engine & vertical tabs, 8 Dashboard card visibility toggles), **Smart AI** (Briefing toggles, Ollama probe/pull/model picker, optional Gemini key, preview), **Widgets & Glance** (tray behavior, 4 widget switches, topmost/lock/reset, GNOME extension installer), and live **LCARS panel code / command deck** toggles.
- **Dashboard Visibility & Diurnal Strip (`Views/DashboardView.axaml(.cs)`):**
  - Added Smart Briefing diurnal strip below the Hero banner, circular Hero avatar photo rendering, and `ApplyDashboardVisibility()` honoring user preferences.
- **Build & Packaging Verification:**
  - `dotnet build Linux/Daily.Linux/Daily.Linux.csproj -c Release --nologo` → **`0 Error(s)`** and **0** new Avalonia/C# warnings (`WindowDecorations="None"`, parameterless `DesktopWidgetWindow` ctor, renamed `WidgetPositionChanged` event).
  - `./Linux/scripts/build-linux.sh all` → packaged `Linux/dist/daily-linux-arm64.tar.gz` (`53 MB`) and `Linux/dist/daily-linux-x64.tar.gz` (`55 MB`).
- **Live Verification on Parallels VM `HUNNICUT` (`Ubuntu 26.04 ARM64`):**
  - Deployed and launched `daily-linux-arm64.tar.gz` inside `parallels`'s graphical session (`PID 23852`).
  - Zero crashes / zero unhandled exceptions in `/tmp/daily_hunnicut.log`.
  - Authenticated session restored and synced cleanly (`19` RSS subscriptions pulled).
  - Unix socket IPC verified directly: `daily://glance -> OK` and `daily://briefing -> OK`.
  - Local caches confirmed populated in `~/.cache/Daily/`: `user_avatar.img` (`4.1 KB`), `widget_snapshot.json` (`502 B`, live Bucharest `3°C`, `fog`, `78 steps`, `Waning Gibbous 59%`, `Smoke-Free Today!`, `51` active TagDoS), `briefing_2026-12-30_night.json` (`1.6 KB`, `"Quiet night, Mihai"`, 5 cards via `On-Device Engine`).
  - Note: `prlctl capture` returned a blank frame because the VM display was idle-blanked/locked; no destructive unlock attempts were made.

> **All Phases 0–6 & Polish Sprints 1–8 Complete** on `Daily.Linux` (`x86_64` & `arm64`).

---

## 16. Post-Audit Stabilization — Wave 1 (Main Window CSD, Glance, Widgets, Auth/Sync/Anti-Egress)

Following the full line-level macOS vs. Linux parity audit and live `HUNNICUT` log review, Wave 1 resolves all shell/lifecycle P0 bugs strictly inside `Linux/Daily.Linux/` (zero edits to `MacOS/`, `Services/`, or `WinUI/`). Observed macOS notes were logged separately in conversation `defc159c-de86-4153-9450-7d93eab62b83`.

- **Main Window & Unified CSD Titlebar (`MainWindow.axaml(.cs)`, `Services/LinuxSettingsService.cs`, `Controls/LiquidGlassBackdrop.cs`):**
  - Unified macOS-style CSD titlebar via Avalonia 12 `ExtendClientAreaToDecorationsHint="True"` + `ExtendClientAreaTitleBarHeightHint="44"` + `WindowDecorations="BorderOnly"`, drag/double-click maximize on `HeaderBar`, and custom `Minimize`/`Maximize`/`Close` buttons.
  - Added full window bounds persistence (`WindowWidth`, `WindowHeight`, `WindowX`, `WindowY`, `WindowMaximized`) with 500ms debounce and screen-bounds safety check.
  - Fixed `Escape` to dismiss `SmartBriefingOverlayView` before navigating, blocked global shortcuts (`Ctrl+1..0`, etc., except `Ctrl+Q`) and hid app chrome while `LoginOverlay` is active, and resolved `Ctrl+D` collision when inside `Prism`.
  - Added `RetractedNavBubbleBtn` for full-bleed studios (`Cosmos`, `Positron`, Full `Prism`, Full `Poesis`), auto-expand window width when enabling Dual-Pane, and query/sub-tab deep-link parsing (`daily://summary`, `daily://prism?url=`, `daily://habits/water`, `daily://finances/stocks`, etc.).
  - Fixed unmanaged Skia `SKPaint` leak in `LiquidGlassBackdrop.cs` LCARS path and implemented `BackdropDrawOp.Equals`.
  - Added 3s cooldown + `Interlocked` guard to `TriggerManualSync()` (now also refreshes desktop widgets), disconnected Supabase Realtime on `PowerPause`, and fixed 3 shortcut labels + LCARS tile styling in `CompanionPaneView`.
- **DayOne Glance Popover (`Views/GlanceWindow.axaml(.cs)`, `App.axaml.cs`):**
  - Added `Closing` → `Hide()` (prevents permanent breakage after `Alt+F4`), `Escape` dismiss, `Deactivated` auto-hide (350ms grace window), and `WorkingArea` height clamp on the anchor window's monitor.
  - Wrapped all `async void` handlers in `try/catch`, added `+100 Coffee` and `+1 Heat` presets, aligned smoke/water units & metadata (`unit`, `Cigarette`/`Heated Tobacco`/`Water`), fixed `TagDo` fallback to Quick Note when Stream 1 is absent, reused a single feedback timer, added live `OnHabitsUpdated`/`Orbit.StateChanged` subscriptions, gated `VeilToggleBtn` on `LoreenVeilUnlocked`, and styled inner cards for LCARS Classic/Picard.
- **Desktop Widgets (`Views/DesktopWidgetWindow.axaml(.cs)`, `Services/LinuxWidgetHostService.cs`):**
  - Switched drag position persistence to debounced `base.PositionChanged` (fixes `BeginMoveDrag` swallowing `PointerReleased`).
  - Added `win.Closed` dictionary cleanup, `LastEnabledWidgets` restore in `ToggleAnyWidget()`, live event subscriptions (`OnHabitsUpdated`, `DataChanged`, `Orbit.StateChanged` debounced) + 5-min timer (skipped on `PowerPause`), `try/catch` + `"Water"` metadata on quick-log, live intraday BPM in Glance widget, **Loreen Veil** shielding on TagDoS widget pills, and LCARS body re-rendering.
- **Auth, Login, Smart Briefing & Settings (`Views/LoginView.axaml(.cs)`, `Services/LinuxAuthService.cs`, `Views/SmartBriefingOverlayView.axaml.cs`, `Views/SettingsView.axaml.cs`):**
  - Persisted `GuestModeDismissedLogin`, added `ScrollViewer`, indeterminate busy bar + **Cancel** button wired to `CancellationToken` for Google OAuth, cleared `PasswordBox` after sign-in, and fixed Sign Out to cleanly stop `_sessionGuardian` + `_orbitService`, reset `_coreInitialized`, hide Glance, and return to `LoginView`.
  - Added 2-click inline Sign Out confirmation in `SettingsView`.
  - Added `BriefingOverlay.Dismiss()`, reset `HintText.Text` on `PresentAsync`, and wrapped `async void` handlers in `try/catch`.
- **Infrastructure & Seeder (`Services/LinuxSeederService.cs`, `Services/LinuxClipboardHelper.cs`, `Services/LinuxSystemControlService.cs`, `Services/LinuxOrbitConstellationService.cs`, `Services/LinuxStoragePaths.cs`, `Services/LinuxDesktopIntegrationService.cs`, `App.axaml.cs`):**
  - Created `LinuxSeederService` (`SemaphoreSlim` guard, `Filter("user_id", ...)` avoiding PostgREST `Guid.Parse` expression bug, `ReturnType.Minimal` upsert, transactional `InsertOrReplace`) — eliminates `[Seeder] SeedRssFeedsAsync Error`.
  - Fixed `LinuxClipboardHelper` stdout/stderr FD deadlock for `xclip`/`wl-copy` and marshaled Avalonia `TopLevel.Clipboard` fallback onto `Dispatcher.UIThread`.
  - Fixed silent `Find My Linux` & Orbit `nudge` in Liquid Glass (`forcePreview: true`), isolated IPC socket path for `--data-dir`/`--config-dir`, skipped overwriting `daily.desktop` `Exec=` under `dotnet` host, made `App.IsPausedForPower` `volatile`, and disposed `LinuxMultiCamService` on shutdown.
- **Verification:**
  - `dotnet build Linux/Daily.Linux/Daily.Linux.csproj -c Release --nologo` → **`0 Error(s)`**, `0` new warnings in `Linux/Daily.Linux/`.
  - `./Linux/scripts/build-linux.sh all` → `daily-linux-arm64.tar.gz` (`53 MB`) and `daily-linux-x64.tar.gz`.
  - Live `HUNNICUT` (`Ubuntu 26.04 ARM64`, PID `185164`): **`SEEDER_ERRORS=NONE`**, zero exceptions, `daily://glance -> OK`, `daily://briefing -> OK`, `daily://habits/water -> OK`, `daily://finances/stocks -> OK`, `briefing_2026-12-30_evening.json` (`1.8 KB`), and live `widget_snapshot.json` (`7°C`, `moderate rain`, `1.75/2 L`, `14` smokes, `2,271 steps`, **`114 bpm`**, `Third Quarter 52%`, `51` active tags). *(Remaining shared `HabitsService` startup double-sync originates inside linked `Services/HabitsService.cs`; noted for later cross-platform review.)*

---

## 17. Post-Audit Stabilization — Wave 2 (Dashboard, Settings, Finances, Habits, Health & TagDoS)

Strictly scoped inside `Linux/Daily.Linux/` (zero edits to `MacOS/`, `Services/`, or `WinUI/`):

- **Settings, Weather & Autostart (`Services/LinuxSettingsService.cs`, `Services/LinuxDesktopIntegrationService.cs`, `Services/LinuxWeatherService.cs`, `Views/SettingsView.axaml(.cs)`, `MainWindow.axaml.cs`):**
  - **Hydration & Smokes sliders wired to `IHabitsService.UpdateGoalAsync`** (450ms debounce) so goals apply everywhere and sync to Supabase.
  - Added **XDG Autostart (`Launch at Login`)** writing/removing `~/.config/autostart/daily.desktop`, **Smokes Economics** (`Pack Cost`, `Cigarettes/Pack`, `Currency`), **LCARS SFX category toggles** (`NAV`, `ACTIONS`, `ALERTS`) + volume `%` label, scroll-to-top on section switch, live `TrayIcon` refresh on `SyncIconChanged`, and **`PreferencesChanged`** live UI propagation across Dashboard/Widgets/Habits/Weather.
  - Guarded **Ollama model pulls** against duplicate concurrent downloads with a **`Cancel Pull`** button (`CancellationTokenSource`), wrapped all `async void` handlers in `try/catch`, and adjusted `SettingsPanel.Margin` when Sidebar is open.
  - Fixed `LinuxWeatherService` to honor `WeatherAlwaysAutoLocation` on refresh, track `LastLocationIsAuto` accurately (`IP` vs `Manual`), and guard optional `wind` JSON property.
- **Dashboard (`Views/DashboardView.axaml(.cs)`):**
  - **P0 Fix:** Eliminated the **1000× Water multiplication bug** by summing per-log converting only logs stored in `"L"`.
  - Fixed Smokes to use cloud `GetGoalAsync("smokes")` and `Sum(Value)`, fixed `ReadinessPill` to display real `Summary.Readiness.Score` (falling back to labeled `S {sleepScore}`), made `StepsProgressFill` proportional to track width, enabled Weather IP auto-detect when coordinates are unset + `H: / L:` daily highs/lows, and wired **`LcarsCommandDeckStrip`** + **all 10 LCARS panel codes** (`01-MET`..`13-SYS`) live.
- **Finances (`Views/FinancesView.axaml.cs`):**
  - **P0 Fix:** Subscribed to `_finances.OnQuotesUpdated` (with 2s anti-loop guard) so background Yahoo/Finnhub fetches update the Stocks tab automatically instead of staying stuck at `$0.00`.
  - Added `~Lei` equivalent display under EUR SmartLedger items and inside Quick Adjust live preview, plus 2-click `"Confirm Delete?"` protection on ledger deletion.
- **Habits (`Views/HabitsView.axaml(.cs)`):**
  - Read cloud Smokes goal + `Sum(Value)` in gauge and badge, wired configurable Smokes Economics (`SmokesPackCost`/`SmokesPerPack`/`SmokesCurrency`), preserved custom drink strata (`Juice`, `Electrolyte`, `Sparkling`, etc.), and auto-scrolled the 16-week Heatmap to the latest week.
- **Health (`Views/HealthView.axaml.cs`, `Controls/HealthChartsCanvas.cs`):**
  - Added smooth **`TransformOperationsTransition`** (`SineEaseInOut`) on the guided Breathwork orb synchronized to inhale/hold/exhale durations.
  - Rendered **Blood Pressure `systolic/diastolic mmHg`**, added **7-day Readiness Evolution** as the first Trends card, enforced strict `_selectedDeviceFilter` filtering with a dismissible active-filter banner, and added timestamp-positioned X-axis plotting + `00:00..24:00` tick labels to `IntradayHrCanvas`.
- **TagDoS (`Views/TagdosView.axaml(.cs)`):**
  - Fixed Loreen Veil **`PeekBtn`** using `RoutingStrategies.Tunnel` + `PointerCaptureLost`/`PointerExited` reset (gated on `IsLoreenVeilActive`).
  - Added **`ReminderScrim`** time-picker modal (`09:00`/`13:00`/`18:00`/`21:00` presets, Clear/Save) persisting real Stream & Cluster reminders via `ITagdosService` with `HH:mm` badges on tabs/headers.
  - Added **`← Move Left` / `Move Right →`** stream reordering + 2-click safe delete confirmation (disabled for last stream), **Quick Notes live search** + **`→ Poesis`** promotion, and inline **`✓`/`↻`** quick actions on each stream's driving pill + up to 5 recent unpinned notes in `"All"`.
- **Verification:**
  - `dotnet build Linux/Daily.Linux/Daily.Linux.csproj -c Release --nologo` → **`0 Error(s)`**, `0` new warnings in `Linux/Daily.Linux/`.
  - `./Linux/scripts/build-linux.sh all` → `daily-linux-arm64.tar.gz` (`53 MB`) and `daily-linux-x64.tar.gz`.
  - Live `HUNNICUT` (`Ubuntu 26.04 ARM64`, PID `187106`): **`SEEDER_ERRORS=NONE`**, zero exceptions, `daily://dashboard`, `daily://habits`, `daily://health`, `daily://finances`, `daily://tagdos`, `daily://settings` all **`OK`**, live `widget_snapshot.json` refreshed (`17:24`).

### 18.3 Wave 3 — News, Prism (+ Airspace), Poesis, Weather & Calendar (ICS/CalDAV Sync)
- **News (`Views/NewsView.axaml(.cs)`, `MainWindow.axaml.cs`):**
  - Initialized `IRssArticleService.InitializeAsync()` at app startup and in `NewsView.EnsureLoadedAsync()`, subscribed to `_articles.OnItemsChanged` so Read Later & Favorites hydrate and refresh live.
  - Fixed X11 `NativeWebView` airspace by moving `RelatedStoriesBar` to its own dedicated bottom row (`RowDefinitions="*,Auto"`), hiding `ReaderWebViewHost` during `ReaderLoadingOverlay` / modals / fallback / close / `OpenInPrism`, and exposing `SetExternalOverlayActive(bool)` wired from `MainWindow` (`BriefingOverlay` / `LoginOverlay`).
  - Removed the `.Take(18)` feed cap in favor of `SemaphoreSlim(4)` throttled loading across all feeds.
  - Upgraded Wayland/fallback `RenderFallbackBlocks` with async `HeroImageUrl`, `ArticleBlockKind.Image` + captions, and `"Open in Prism"` / `"Open Original in Browser"` action buttons.
  - Added **Discover Feeds** search inside `ManageFeedsModal` via `IRssFeedService.DiscoverFeedsAsync` with one-click `+ Subscribe`, and hid `ExpandSpectrumBtn` on the initial `Live Feed` tab.
- **Prism (`Views/PrismView.axaml(.cs)`, `Services/LinuxPrismService.cs`, `MainWindow.axaml.cs`):**
  - Replaced the single shared `_webView` with a per-tab `Dictionary<string, NativeWebView>` pool with LRU eviction (`PrismTabState.DefaultMaxLiveWebViews = 8`), real WebView detach/release on Tab Sleep, Private tab `localStorage`/`sessionStorage` cleanup on close, and zero reload when switching tabs.
  - Fixed X11 airspace for `SuggestionsPopup`, modals, `FloatingStudioHost` (re-mounting on navigation from Start Page), `MainWindow` overlays (`SetExternalOverlayActive`), and moved `ToastBanner` into the top chrome row outside the WebView canvas.
  - Added native `ScrollViewer` block renderer fallback for **Reader Mode** on Wayland when WebKitGTK/WPE is unavailable.
  - `LinuxPrismService`: added `PushPinnedSiteBestEffortAsync` (dirty pins push with `ReturnType.Minimal`), `RemoteDeleteClipBestEffortAsync` on permanent Trash deletion / `EmptyTrashAsync`, and throttled Vault auto-sync on `EnsureLoadedAsync()` + `Ctrl+R`.
- **Poesis (`Views/PoesisView.axaml(.cs)`, `MainWindow.axaml.cs`):**
  - Implemented live `ApplyLiveEditorStyle()` updating paper gradient, font (`serif`/`sans`/`mono`), size, alignment, and Loreen Veil/Peek in real time inside the editor overlay.
  - Rewrote SkiaSharp PNG export with pixel-accurate `WrapSkiaParagraph` (zero 52-char truncation), selected `SKTypeface`, subtitle, `✦` stanza dividers, optional context summary stamp, and dynamic `Auto` height (`920..3200px`).
  - Added 2-click confirmations on dirty Cancel (`Discard?`), `Delete Forever` (`Confirm?`), and `Empty Trash` (`Confirm Empty?`), throttled auto-sync on open + `Ctrl+R`, and inline Markdown (`**bold**`, `*italic*`, `` `code` ``) rendering via `TextBlock.Inlines` in the folio reader.
- **Weather (`Views/WeatherView.axaml(.cs)`):**
  - Added `CancellationTokenSource` + `try/catch` to `ExecuteCitySearchAsync`, set `LastLocationIsAuto = false` on manual city pick, showed `AutoLocBtn` only when viewing a non-IP manual location, deferred `_loaded = true` until fetch succeeds, and added an inline `Try Again` button on offline/error state.
- **Calendar (`Services/LinuxCalendarService.cs`, `Views/CalendarView.axaml(.cs)`, `MainWindow.axaml.cs`):**
  - Added Linux-only SQLite metadata table `linux_calendar_event_meta` (zero edits to shared `Models/`) for **Recurrence (`DAILY`/`WEEKLY`/`MONTHLY`/`YEARLY`)**, **Reminder minutes (`0`/`5`/`15`/`30`/`60`)** with live **60s D-Bus notification scheduler** (`CheckAndFireDueRemindersAsync`), and external UID tracking.
  - Added **RFC 5545 `.ics` Parser & Importer** (file picker via `StorageProvider.OpenFilePickerAsync`), plus **External Calendar Sync** (ICS subscription URL + CalDAV HTTP `REPORT` with `GET` fallback) stored in `0600` `calendar_subscriptions.json`, with 3-mode `Add Calendar` modal (`Local` | `ICS URL` | `CalDAV`), account type badges, and `Sync` header button (+ `Ctrl+R`).
  - Rebuilt `BuildDayTimelineCanvas` as a clipped, responsive 24-hour (`00:00–23:00`, auto-scrolled to `07:00`) grid with **side-by-side column packing** for overlapping events, **multi-day timed event clamping**, live 60s current-time line timer, **Agenda following `_selectedDay`**, active-account filtering in `SearchEventsAsync`, and 2-click Delete Event confirmation.
- **Verification:**
  - `dotnet build Linux/Daily.Linux/Daily.Linux.csproj -c Release --nologo` → **`0 Error(s)`**, `0` new warnings in `Linux/Daily.Linux/`.
  - `./Linux/scripts/build-linux.sh all` → `daily-linux-arm64.tar.gz` (`53 MB`) and `daily-linux-x64.tar.gz`.
  - Live `HUNNICUT` (`Ubuntu 26.04 ARM64`, PID `188885`): **`SEEDER_ERRORS=NONE`**, zero exceptions, `daily://news`, `daily://prism`, `daily://poesis`, `daily://weather`, `daily://calendar`, `daily://dashboard` all **`OK`**.

### 18.4 Wave 4 — Orbit Constellation (+ Multi-Cam), Positron OAP/1 & Smart Briefing
- **Orbit Constellation & Multi-Cam (`Services/LinuxOrbitConstellationService.cs`, `Services/LinuxMultiCamService.cs`, `Views/OrbitView.axaml.cs`, `MainWindow.axaml.cs`):**
  - **Root-cause fix for `[LinuxOrbit] Refresh warning` NRE:** Changed bare Postgrest booleans (`d.IsActive`, `!d.IsConsumed`) to explicit `d.IsActive == true` / `d.IsConsumed == false`, switched to typed `.Order(d => d.LastSeenAt/CreatedAt, ...)`, and null-guarded every wire field.
  - Hardened Realtime lifecycle with `SemaphoreSlim _startLock`, explicit `_supabase.Realtime.Remove(_channel)` on stop/reconnect, and read-only **Realtime Presence** observation (`LinuxOrbitRealtimePresence : BasePresence`, zero `orbit_devices` upserts).
  - Updated outgoing & incoming commands to **canonical wire actions** (`haptic_nudge`, `find_ping`, `loreen_veil_set` with explicit `enabled` bool via `LoreenVeilSetRequested`, `media_toggle` + `play_pause`, `lock_device`, `volume_set`, `screen_director`, `camera_share`), added nested `payload` unwrapping and bidirectional `"ack"` broadcast handling.
  - **Multi-Cam:** Added **Orbit LAN Fast-Lane raw TCP `cam_subscribe` protocol** (`StartOrbitTcpIngest`, `OrbitConstellationEngine.ComputeLanAuthToken`), drained `ffmpeg` stderr asynchronously (no 64KB pipe deadlock, using `ReadLineAsync()` without `CA2024`), and disposed previous `Bitmap` frames at 15 FPS + on standby/unload.
- **Positron OAP/1 (`Services/LinuxPositronService.cs`, `Views/PositronView.axaml(.cs)`):**
  - Normalized `listen_addr` (`:19850` / `0.0.0.0:19850` → `http://127.0.0.1:19850`), unwrapped OAP/1 JSON envelopes (`providers` / `projects` / `missions`), changed `POST /v1/missions` payload key to `"prompt"`, and fixed `ModeCombo` to valid `ExecutionMode` values (`safe-worktree`, `plan`, `auto-sandbox`).
  - Added full-message WebSocket framing (`EndOfMessage` loop) + structured OAP/1 stream event parser (`text_delta` via `StreamDeltaReceived`, `thought_delta`, `tool_start`/`output`/`end`, live `permission_request` surfacing `ApprovalBanner`, `diff_updated`, `turn_complete`/`error` auto-refresh).
  - **Inverted Quota Bar fix:** Colored `RemainingPercent` correctly (`<=15%` red, `<=35%` amber, `>35%` green) with `"% left"` readout.
  - Added **Cloud Fallback** when daemon is offline (`POST /rest/v1/positron_missions` dispatch, `PATCH` approval/cancel).
- **Smart Briefing (`Services/LinuxSmartBriefingService.cs`, `Views/SmartBriefingOverlayView.axaml.cs`, `Services/LinuxSettingsService.cs`, `MainWindow.axaml.cs`):**
  - Split deterministic instant render (`BuildDeterministicBriefingAsync`, zero LLM stall) from background AI upgrade (`TryEnrichBriefingAsync` updating Executive Pulse live in place).
  - Added **Stress & Mind Balance** (`stressAvg`, `hrvSdnn`, `rhr`) and **Mindful Focus & Intention** cards (7 cards total).
  - Added per-slot **diurnal notification scheduler** (`LastNotifiedBriefingKey`, checked on startup & 15-min timer).
  - Applied **full LCARS card styling** (`Black` surface, chamfered `16,4,4,16` corners, `4,1,1,1` left bar, `LcarsFont`) and **zero-jitter reserved-height typewriter** using an invisible layout-sizer `TextBlock`.
- **Verification:**
  - `dotnet build Linux/Daily.Linux/Daily.Linux.csproj -c Release --nologo` → **`0 Error(s)`**, `0` new warnings in `Linux/Daily.Linux/`.
  - `./Linux/scripts/build-linux.sh all` → `daily-linux-arm64.tar.gz` (`53 MB`) and `daily-linux-x64.tar.gz`.
  - Live `HUNNICUT` (`Ubuntu 26.04 ARM64`, PID `191251`): **`ERRORS CHECK` completely empty** (`[LinuxOrbit] Refresh warning` **eliminated**, `SEEDER_ERRORS=NONE`, zero exceptions), `daily://orbit`, `daily://positron`, `daily://briefing`, `daily://dashboard` all **`OK`**.

### 18.5 Wave 5 — Global Dark Glass Polish, Cosmos Live Telemetry, Companion Co-Pilot, Dashboard Cards & 7 Desktop Widgets
- **Global Dark Glass Design System (`App.axaml`, `Views/OrbitView.axaml.cs`, `Views/PositronView.axaml.cs`, `Views/CalendarView.axaml.cs`, `Views/SettingsView.axaml.cs`):**
  - Added dark glass styles for `ComboBoxItem`, `PopupBorder`, `TextBox:pointerover` / `:focus`, `CheckBox`, `Slider`, `ScrollBar`, `:pressed`, and `:focus-visible`.
  - Preserved specular `GlassCardBorder` gradients via `ClearValue(Border.BorderBrushProperty)` instead of clobbering border brushes in LiquidGlass mode.
- **Cosmos Live Telemetry & Observatory (`Services/LinuxCosmosTelemetryService.cs`, `App.axaml.cs`, `Controls/CosmosObservatoryCanvas.cs`, `Views/CosmosView.axaml(.cs)`):**
  - Added **`LinuxCosmosTelemetryService`** (registered via `AddHttpClient`): **CelesTrak ISS OMM + linked `SGP4Propagator`** (6h disk cache), **NOAA SWPC Kp/Aurora** (30m cache), **Open-Meteo** clouds/visibility/wind/seeing (15m cache), and **NASA APOD** `DEMO_KEY` (12h disk cache + bitmap fetch).
  - Lowered zoom floor to `0.5°` (proportional scroll wheel), extended `SelectedSkyObject` with `Azimuth`/`Altitude`, un-nested star hit-tests (`mag <= 2.5`) from `showLabels`, and extended full red **Night-Vision** across all canvas layers and the Side Deck.
  - Fixed canvas-click `_selectedCoords`, throttled `UpdateDeck()` (800 ms) during Time Machine playback, added `"★ Log #sky"` → `ITagdosService.CreateQuickNoteAsync`, plus **`DeckSpaceWxCard`** (feeding live `cloudCoverTotal` into `EvaluateStargazingConditions`), **`DeckIssCard`** (`Focus ISS`), and **`DeckApodCard`**.
- **Companion Pane (`Views/CompanionPaneView.axaml(.cs)`):**
  - Added **`RecoveryCard`** (3 `CircularProgressRing`s: Readiness, Sleep, Hydration) and conversational **`CoPilotCard`** (`Daily Focus`, `Recovery Check`, `Evening Wind-Down` chips, `CoPilotInputBox` + `Ask`, routed to Ollama/Gemini via `LinuxLocalAiService` with deterministic offline fallback).
- **Dashboard & Settings (`Services/LinuxSettingsService.cs`, `Views/SettingsView.axaml(.cs)`, `Views/DashboardView.axaml(.cs)`):**
  - Added `ShowDashboardStress`, `ShowDashboardPositron`, `WidgetMoneyCheck`, `WidgetSleepCheck`, and `WidgetStressCheck`.
  - Added **`PairRowStressPositron`** (`StressCard` `05-STR`, `PositronCard` `12-POS`) wired to visibility toggles, LCARS codes, skinning, `RefreshHealthCardAsync`, `RefreshPositronCard`, and `_positron.StateChanged`.
- **Desktop Widgets (`Services/LinuxWidgetHostService.cs`, `Views/DesktopWidgetWindow.axaml.cs`):**
  - Expanded `AllWidgetKinds` from 4 to **7** (`glance`, `habits`, `weather_cosmos`, `tagdos`, **`money`**, **`sleep`**, **`stress`**) with `IFinancesService` injection.
  - Extended `LinuxWidgetSnapshot` with `NetWorthRonLabel`, `NetWorthEurLabel`, `SleepDurationLabel`, `SleepScoreLabel`, `ReadinessLabel`, `StressLabel`, `StressBand`, and `HrvLabel`, and implemented `BuildMoneyBody`, `BuildSleepBody`, and `BuildStressBody`.
- **Verification:**
  - `dotnet build Linux/Daily.Linux/Daily.Linux.csproj -c Release --nologo` → **`0 Error(s)`**, `172` pre-existing shared-core warnings (`0` new).
  - `./Linux/scripts/build-linux.sh all` → `daily-linux-arm64.tar.gz` (`53 MB`) and `daily-linux-x64.tar.gz` (`56 MB`).
  - Live `HUNNICUT` (`Ubuntu 26.04 ARM64`, PID `196457`): `daily://dashboard`, `daily://cosmos`, `daily://health`, `daily://finances`, `daily://positron`, `daily://settings` all **`OK`**, **0 exceptions / 0 Avalonia selector/style errors / 0 Orbit warnings / `SEEDER_ERRORS=NONE`** (only benign SQLite `[DatabaseService] WAL/busy_timeout setup warning: not an error`).
  - Verified live `widget_snapshot.json`: `NetWorthRonLabel='241,390 RON'`, `NetWorthEurLabel='48,278 EUR'`, `SleepDurationLabel='6h 27m'`, `SleepScoreLabel='76'`, `ReadinessLabel='87'`, `StressLabel='35 / 100'`, `StressBand='Calm'`, `HrvLabel='-- ms'`.
- **Post-Audit Visual Polish (`HUNNICUT` 16-view visual inspection):**
  - **`Views/CalendarView.axaml`:** Reorganized the overcrowded single-row header into a clean 2-row header (Row 0: Back/Sidebar/Title + `‹ Today ›`/`Sync`/`+ Event`; Row 1: `Month|Week|Day|Agenda` switcher + `SearchBox`/`Import`/`Export .ics`) so no controls overlap at `1200×800`.
  - **`Views/GlanceWindow.axaml(.cs)`:** Increased height from `612` to `692` DIP (default & `PositionNearTopRight` cap) so the bottom `4×2` Quick Jump grid is fully visible without clipping, and wired `RefreshHabitsAsync()` to fetch the cloud `smokes` goal (`GetGoalAsync("smokes")`) before falling back to local `HabitsSmokesBaseline`.
  - **`Views/CosmosView.axaml(.cs)`:** Wrapped the center heading/ephemeris readout in a translucent dark glass pill (`#CC070D19`) for clean legibility over stars, and decoupled the 4 live telemetry loaders (`LoadSeeingAsync`, `LoadSpaceWeatherAsync`, `LoadIssAsync`, `LoadApodAsync`) so Open-Meteo seeing updates the Sky Score immediately without waiting on CelesTrak or NASA APOD.
  - **`Views/SmartBriefingOverlayView.axaml.cs`:** Removed forced `BriefingScroll.ScrollToEnd()` during typewriter playback so `Executive Pulse` and `Weather & Atmosphere` stay visible at the top.
  - **Verification:** `dotnet build -c Release` (`0 Error(s)`, `0` new warnings in `Linux/Daily.Linux/`), `./Linux/scripts/build-linux.sh all` (`53 MB` ARM64, x64 archived), live `HUNNICUT` (PID `210255`): `uri:daily://calendar`, `uri:daily://cosmos`, `uri:daily://briefing`, `uri:daily://glance`, `uri:daily://dashboard` all `OK` with zero exceptions/Avalonia/Orbit/Seeder errors.
  - **Follow-up Visual Fixes (`HUNNICUT` live screenshot verification, PID `218914`):**
    - **`MainWindow.axaml.cs`:** Auto-dismiss `BriefingOverlay` inside `NavigateTo(...)` so deep links, Glance quick-jumps, and shortcuts never leave Smart Briefing covering destination views.
    - **`Views/CalendarView.axaml(.cs)`:** Converted Row 1 header to a wrapping `<WrapPanel>` (`SearchBox` `135px`) and added auto-collapse sidebar below `680 DIP` (`_userToggledSidebar` preserves manual toggle) so the 7-day Month Grid fits cleanly in narrow split panes (`975×989px`).
    - **Visual Confirmation:** All 4 earlier fixes + **Calendar, Habits, Finances, News** verified unobstructed via screenshots on `HUNNICUT` (`0` exceptions, `0` Avalonia/Orbit/Seeder errors; benign SQLite `WAL/busy_timeout` note only). *(`News` header shows minor title/search overlap only at narrow `975px` width; noted for optional future tweak.)*

---

## 19. Single-Click Top-Bar Glance (GNOME 45–50) & Desktop Widgets v2 (11 Widgets, Resizable, Interactive, LCARS Vector Frame)

Strictly scoped inside `Linux/Daily.Linux/` (zero edits to `MacOS/`, `Services/`, `Models/`, `WinUI/`, `iOS/`, `Android/`, or `PositronDaemon/`):

### 19.1 Single-Click Top-Bar Glance (`App.axaml.cs`, `Services/LinuxWidgetHostService.cs`)
- **Root Cause (Ubuntu `ubuntu-appindicators@ubuntu.com`):** On Ubuntu GNOME, `indicatorStatusIcon.js` hardcodes **single left-click** to `this.menu.toggle()` when a menu is attached, requiring a **double-click** to invoke D-Bus `Activate`.
- **Solution — GNOME Shell 45–50 Native Top-Bar Extension v2 (`daily-widgets@intellidream.com`):**
  - Renders the active DayOne icon (`~/.local/share/icons/hicolor/256x256/apps/daily.png`, refreshed every 30s to mirror skin changes).
  - **Single Left-Click (`Clutter.BUTTON_PRIMARY`)**: bypasses any menu and sends `uri:daily://glance\n` directly over the Unix domain IPC socket (`/run/user/<uid>/daily-linux-<user>-ipc.sock`) for instant `< 10ms` macOS `MenuBarExtra`-style Glance toggle (`ToggleGlanceWindow`). Falls back to `gio open daily://glance` if the app isn't running.
  - **Right-Click (`Clutter.BUTTON_SECONDARY`)**: opens a clean 4-item menu (`Open Full DayOne`, `Smart Briefing`, `Toggle Desktop Widgets`, separator, `Quit DayOne` → `daily://quit`).
  - `App.RefreshTrayVisibility()` hides the redundant Avalonia `TrayIcon` automatically whenever `daily-widgets@intellidream.com` is enabled so only one DayOne icon appears in the top bar.
  - Fallback `NativeMenu` (when extension isn't active / non-GNOME desktops) trimmed to 5 crisp items (`Open DayOne Glance`, `Open Full DayOne`, `Smart Briefing`, `Toggle Desktop Widgets`, `Quit DayOne`).
  - `InstallGnomeCompanionExtensionAsync()` zips `metadata.json` + `extension.js`, invokes `gnome-extensions install --force` + `enable`, and notes the one-time Wayland logout/login required for GNOME Shell to discover a newly installed UUID.

### 19.2 Desktop Widgets v2 (`11` Widgets — macOS WidgetKit & WinUI 3 Parity)
- **Settings Model (`Services/LinuxSettingsService.cs`):** Extended `WidgetPlacement` with `Size` (`Small`/`Medium`/`Large`), `CustomWidth`, `CustomHeight`, `Opacity`, `IsLocked`, and `AlwaysOnTop`, plus `NormalizeKind()` migration (`glance`→`combined`, `habits`→`bubbles`, `weather_cosmos`→`weather`).
- **Authentic Starfleet LCARS Vector Frame (`Controls/LinuxWidgetLcarsChrome.cs`):** Avalonia port of WinUI `DesktopWidgetLcarsStyler` with curved top-left & bottom-left L-elbows (`PathGeometry` + `QuadraticBezierSegment`), segmented vertical left rail, top title bar + dynamic status badge pill, and bottom segmented footer rule (zero-op in Liquid Glass mode).
- **11-Widget Host & Local-Cache Snapshot (`Services/LinuxWidgetHostService.cs`):** Injected `IPoesisService`; expanded `AllWidgetKinds` to `combined`, `bubbles`, `smokes`, `tagdos`, `weather`, `cosmos`, `money`, `readiness`, `sleep`, `stress`, `poesis`; enriched `LinuxWidgetSnapshot` strictly from local SQLite / in-memory caches (**zero extra Supabase egress**); added per-widget size/bounds/opacity/lock/topmost persistence and live mutations (`QuickDrink`, `QuickSmokeType`, `CompleteTagdo`).
- **Resizable Window & 11 Adaptive Views (`Views/DesktopWidgetWindow.axaml(.cs)`, `Views/DesktopWidgetViewBuilder.cs`):**
  - Frameless translucent card (`CornerRadius="20"`, no persistent header bar), **hover-only** top drag handle + **bottom-right resize grip** (`BeginResizeDrag(WindowEdge.SouthEast)`), **16px magnetic grid snap**, and full **right-click `ContextMenu`** (`Size`: S/M/L, `Opacity`: 100/90/70/45%, `Lock Position & Size`, `Always on Top`, `Open in DayOne ↗`, `Remove Widget`).
  - Reuses live GPU Skia controls: **`WaterProgressWaveCanvas`** (`bubbles` + 7-day bar chart), **`SmokesLungsGaugeCanvas`** (`smokes` + Cig/Heat/Breathe), **`MoonPhaseInspectorCanvas`** (`cosmos` + `combined` Large), and **`CircularProgressRing`** (`readiness`, `sleep`, `stress`).
  - Honors **Loreen Veil** fonts on `tagdos` and `poesis`, and routes clicks straight to matching hub subtabs (`health/readiness`, `health/sleep`, `health/stress`, `poesis`, `habits`, `finances`, `weather`, `cosmos`, `tagdos`, `dashboard`).
- **Settings 11-Widget Gallery (`Views/SettingsView.axaml(.cs)`):** Replaced flat checkboxes with a card-based **11-Widget Gallery** (icon, title, subtitle, **S / M / L** pills, active toggle) and an **Ubuntu / GNOME Single-Click Top-Bar Glance** card with live status badge and 1-click installer.

### 19.3 Verification
- `dotnet build Linux/Daily.Linux/Daily.Linux.csproj -c Release --nologo` → **`0 Error(s)`**, `0` new warnings in `Linux/Daily.Linux/`.
- `./Linux/scripts/build-linux.sh all` → `daily-linux-arm64.tar.gz` (`53 MB`) and `daily-linux-x64.tar.gz`.
- GNOME `extension.js` passed `node --check` (`NODE_SYNTAX_OK`, `6,098` bytes) and installed cleanly into `~/.local/share/gnome-shell/extensions/daily-widgets@intellidream.com` on `HUNNICUT` (GNOME Shell `50.1`).
- **Live `HUNNICUT` (`Ubuntu 26.04 ARM64`, 9 widgets enabled simultaneously in both `LiquidGlass` and `LcarsClassic`):** **0 exceptions / 0 Avalonia errors / 0 Orbit or Seeder warnings** (only benign SQLite `WAL/busy_timeout setup warning: not an error`). Live snapshot verified: `TempLabel='3°C'`, `WaterMl=1500`, `CoffeeMl=200`, `SmokesCount=22`, `SmokesGoal=40`, `ReadinessLabel='85'`, `SleepDurationLabel='6h 27m'`, `StressLabel='37 / 100'`, `SkyScoreLabel='89'`, `NetWorthRonLabel='241,390 RON'`, `LatestPoesisTitle='IUBITA MEA'`, `ActiveTagCount=340`. Original `settings.json` restored and relaunched cleanly (`PID 254479`). *(VM was on lock screen during screenshot capture; visual spot-check ready once unlocked.)*
- **Follow-up Fixes (`DefaultPlacement` & GNOME `vfunc_event` v3):**
  - **`Services/LinuxWidgetHostService.cs` + `Views/SettingsView.axaml(.cs)`:** Changed all `DefaultPlacement` entries from `Enabled = true` to `Enabled = false` so unconfigured widgets no longer show as falsely checked in the 11-Widget Gallery; read state via `_widgets.IsWidgetEnabled(...)`; deferred gallery rebuilds via `Dispatcher.UIThread.Post(BuildWidgetGallery)`; added `DisableAllWidgets()` + `"Hide All"` button.
  - **`Services/LinuxWidgetHostService.cs` (GNOME extension v3):** Subclassed `PanelMenu.Button` via `GObject.registerClass` overriding **`vfunc_event()`** so single left-click toggles `daily://glance` directly without opening a menu (right-click toggles the 4-item menu); added legacy **GNOME 42–44 GJS support (Zorin OS 17)** alongside **GNOME 45–50 ESM (Ubuntu / Zorin OS 18)**; auto-registered `daily-widgets@intellidream.com` in `org.gnome.shell enabled-extensions` via `ProcessStartInfo.ArgumentList` so Wayland activates it automatically on next Log Out / Log In.
  - **Verification:** `node --check` passed on both `modern` (`6,037B`) and `legacy` (`5,695B`) scripts; `dotnet build -c Release` (`0 Error(s)`, `0` new warnings); `build-linux.sh all` (`53 MB` ARM64, `56 MB` x64); live `HUNNICUT` (`PID 259338`): `gsettings` enabled list confirmed `'daily-widgets@intellidream.com'`, `FRESH_ENABLED_WIDGETS: {}`, `0` exceptions/warnings.
- **Streamlined 4-Item Top-Bar Menu & Widgets Persistence Across Main Window Close:**
  - **`App.axaml.cs` + `MainWindow.axaml.cs`:** Set `ShutdownMode.OnExplicitShutdown` and updated `OnWindowClosing` so closing `MainWindow` hides it instead of exiting whenever `CloseToTray` is enabled **or** any desktop widget is visible (`HasAnyVisibleWidget`).
  - **`App.axaml.cs` + `Services/LinuxWidgetHostService.cs`:** Standardized both the Avalonia `TrayIcon` menu (`MenuItemToggleType.CheckBox`) and GNOME extension right-click menus (45–50 ESM & 42–44 legacy `ByteArray`) to the exact 4-item layout: **`Glance`**, **`Orbit`**, separator, **`Widgets`** (live checkmark from `WidgetsVisibilityChanged` / `HasVisibleWidgets` in `widget_snapshot.json`), separator, **`Exit`**. Fixed stale `HasVisibleWidgets` race by reading `_windows.Count > 0` right before `WriteSnapshotJson(snap)` at the end of `RefreshAllWidgetsAsync()`.
  - **Verification:** `node --check` passed (`modern` `7,278B`, `legacy` `6,930B`); `dotnet build -c Release` (`0 Error(s)`, `0` new warnings); `build-linux.sh all` (`53 MB` ARM64, `56 MB` x64); live `HUNNICUT` (`PID 1579964`): `INIT=False → TOGGLE ON=True → TOGGLE OFF=False`, `0` exceptions/warnings.
- **Responsive `HabitsView` & Desktop Widget Tap-to-Open Sub-Routes:**
  - **`Views/HabitsView.axaml(.cs)`:** Widened container (`MaxWidth="980"`, `HorizontalAlignment="Stretch"`, `HorizontalScrollBarVisibility="Disabled"`) to match `FinancesView`/`HealthView` across wide/resized right panes, and added `SelectHabitAsync(habit)`.
  - **`Views/HealthView.axaml.cs` + `MainWindow.axaml.cs`:** Added `SelectSubTab(subTab)` and updated `NavigateTo` / `HandleDeepLink` to split `root/sub` routes (`habits/water`, `habits/smokes`, `health/readiness`, `health/sleep`, `health/stress`).
  - **`Views/DesktopWidgetWindow.axaml(.cs)` + `Views/DesktopWidgetViewBuilder.cs`:** Replaced immediate `BeginMoveDrag` with pointer-captured screen-delta dragging (`6px` tap-vs-drag threshold) so tapping any unlocked or locked widget opens its exact hub/subtab (`habits/water`, `habits/smokes`, `health/readiness`, `health/sleep`, `health/stress`, etc.).
  - **Verification:** `dotnet build -c Release` (`0 Error(s)`, `0` new warnings); `build-linux.sh all` (`53 MB` ARM64, `56 MB` x64); live `HUNNICUT` (`PID 1592263`): all 5 sub-routes returned `OK` with `0` exceptions/warnings.

- **macOS-Parity `MainWindow` Split/Chrome Deduplication & Modular Dashboard Resizing/Reordering:**
  - **`Services/LinuxDashboardLayout.cs` + `Services/LinuxSettingsService.cs`:** Added `DashboardCardSize` (`Small 1×1`, `Wide 2×1`, `Tall 1×2`, `Large 2×2`), `DashboardWidgetItemConfig`, `DashboardWidgetCatalog` matching **macOS `DashboardWidgetConfig.defaultLayout`** (all `2x1` Wide by default: `weather`, `cosmos`, `news`, `health`, `stress`, `habits`, `finances`, `tagdos_notes`, `poesis`, `prism`, `positron`, plus Linux `system_orbit`), automatic migration of legacy `ShowDashboard*` booleans, and `LinuxDashboardRowBuilder` (1:1 port of macOS `DashboardRowBuilder.swift`). Updated default window size to `1120×780` (`Min 440×650`) and added persisted `MasterPaneWidth = 440` (`[420, 500]`).
  - **`MainWindow.axaml(.cs)`:** Removed duplicated `TopSyncBtn`, `TopVeilBtn`, `TopSettingsBtn`, and `TopAvatarBtn` from `HeaderBar` so TitleBar holds only navigation chrome (`Sidebar`, `Dual-Pane`, `Orbit` live pill), `SyncBadge` status indicator, `Glance`, `Briefing`, and CSD window buttons. Added a resizable `GridSplitter` (`WorkspaceSplitter`) matching macOS proportions (`420..500` left, `440..*` right, dual-pane threshold `860 DIP`) with `ApplyDualPaneWindowSizing` (`1120` expanded / `480` compact) and mounted `CustomizeDashboardOverlayView`.
  - **`Views/DashboardView.axaml(.cs)`:** Added Hero Banner `Customize` sliders button (`HeroCustomizeBtn` / LCARS `LAYOUT`), clickable Hero Greeting → Smart Briefing, and gated `HeroVeilBtn` / `LcarsVeilBtn` behind `LoreenVeilUnlocked`. Replaced static card rows with dynamic `ModularCardsHost` + hidden `CardStagingHost` pool (all 12 cards), size adaptation (`Small` compact layout vs `Wide`/`Tall`/`Large`), right-click `ContextMenu` (`Small 1×1`, `Wide 2×1`, `Tall 1×2`, `Large 2×2`, `Move Up`, `Move Down`, `Arrange Inline...`, `Customize Dashboard...`, `Hide Widget`), and inline Arrange Mode floating pill bar (`↑`/`↓`/size-cycle/`×`).
  - **`Views/CustomizeDashboardOverlayView.axaml(.cs)` + `Views/SettingsView.axaml.cs`:** Added full macOS `CustomizeDashboardSheet` parity overlay (visibility checkbox, icon, title, `↑`/`↓` reorder, 4-size segmented picker, `Arrange Inline`, `Reset to Default Layout`, Liquid Glass + LCARS styling) and synchronized `SettingsView` checkboxes with `DashboardWidgets`.
  - **Verification:** `dotnet build` (`0 Error(s)`); `build-linux.sh all` (`53 MB` ARM64, x64 archived); live `HUNNICUT` (`PID 1596975`): `settings.json` confirmed `Master=440` and all 12 cards migrated in exact macOS default order (`2x1`), IPC routes (`daily://dashboard`, `daily://habits/water`, `daily://health/stress`) all returned **`OK`**, zero exceptions or layout errors. *(VM lock screen prevented visual screenshot capture.)*

- **Habits Card Tap-to-Open, Health Sleep Score Scroll-to-Details & Full macOS-Parity 9-Section Settings:**
  - **`Views/DashboardView.axaml(.cs)`:** Added `Cursor="Hand"` and `PointerReleased` handlers to `HabitsCard` (tapping outside quick intake chips opens `habits/water`, `habits/smokes`, or `habits` depending on ring block) and `SystemOrbitCard` (`orbit`). Desktop widget `IsInteractiveControl` confirmed to pass non-button taps cleanly through to `OpenRouteRequested`.
  - **`Views/HealthView.axaml.cs`:** Wrapped the Sleep tab's `SleepScoreRingCanvas` in a clickable `Button` that smoothly animates `MainScroll.Offset` (320ms cubic ease-out `DispatcherTimer`) down to the `SLEEP HYPNOGRAM` / `STAGE PROPORTIONS` details card.
  - **`Services/LinuxSettingsService.cs`, `Controls/LiquidGlassBackdrop.cs`, `Services/LinuxCosmosTelemetryService.cs`, `Services/LinuxOrbitWatchService.cs`:** Added macOS-parity settings properties (`GlassIntensity`, `HealthSleepTargetHours`, `HealthDevicePriorityOrder`, `HabitsRemindersEnabled`, `NewsAutoRefreshOnStartup`, `NewsShowImages`, `NewsMedium*`, `NewsSubstackUsername`, `CosmosNotify*`, `NasaApiKey`, `CosmosWeather*`, `OrbitWatchSyncFrequency`, `TopBarDisplayMode`, `LoreenVeilApplyToWidgets`, `CloudSyncEnabled`, `LastSyncUtc`) plus `ResetToDefaults()`, wired live `GlassIntensity` glow scaling into `LiquidGlassBackdrop`, wired custom `NasaApiKey` into `GetApodAsync`, and implemented `LinuxOrbitWatchService` (`paired_watches` / `watch_pairing_codes` + `generate_watch_token` RPC — never touches `orbit_devices`).
  - **`Views/SettingsView.axaml(.cs)` + `MainWindow.axaml.cs`:** Upgraded Settings to a **9-section macOS-parity studio** (`Account` + `About DayOne` with skin-synced logo; `Appearance` with `Liquid Glass Intensity`, LCARS OLED banner, all 7 LCARS sound cue previews, `Linux Desktop Integration` + full keyboard shortcuts cheatsheet; `Features` with Sleep target, Health Device Priority Order `↑`/`↓`, 1–100 Smokes baseline, Medium/Substack config, Positron config + `Save & Test`, 12-card visibility + `Customize Layout & Sizes...`; `Cosmos` Observatory alerts & NASA/forecast keys; `Orbit` paired smartwatches + 6-digit PIN pairing; `Smart AI` with Gemini active badge; `Widgets` with Top-Bar display mode; `Loreen Veil` with Widgets shield, Re-lock & inline A–Z + diacritics Codex; `Data & Diag` with Cloud Sync toggle, Last Sync timestamp, Clear Local Cache & 2-step Reset All Settings).
  - **Verification:** `dotnet build` (`0 Error(s)`, `0` new warnings); `build-linux.sh all` (`53 MB` ARM64, x64 archived); live `HUNNICUT` (`PID 1601808`): all 6 IPC routes (`dashboard`, `habits/water`, `habits/smokes`, `health/sleep`, `settings`, `dashboard`) returned **`OK`**, zero exceptions/errors.

- **Responsive Narrow-Pane Layout Overhaul (Right Split Pane & Compact Windows):**
  - **`Views/OrbitView.axaml(.cs)`:** Converted header to 2 rows with scrollable `ModeTabsPanel`; wrapped `FleetTabPanel`, `InboxTabPanel`, and `CamTabPanel` in outer `ScrollViewer`s that collapse from 2-column (`340,*`) to single-column vertical flow below `820 DIP` (surfacing `FleetCard` and `PreviewCard` first).
  - **`Views/PoesisView.axaml(.cs)`:** Added narrow-pane master-detail collapse below `780 DIP` (`ListColumn` ↔ `ReaderSurface` with `← Folio` back button), wrapping `ReaderTopBar` actions (`WrapPanel`), responsive editor metadata row, and `MaxWidth` modals.
  - **`Views/NewsView.axaml(.cs)`:** Split header & reader toolbar into 2 clean wrapping rows, made sub-tabs horizontally scrollable, converted context sub-bar to `WrapPanel`, expanded `PerspectivesPane` full-width below `820 DIP`, and converted modals to `MaxWidth`.
  - **`Views/PositronView.axaml(.cs)`:** Wrapped workspace in `PositronOuterScroll` stacking `PositronLeftRail` + `PositronRightRail` vertically below `820 DIP`, converted detail action buttons to `WrapPanel`, and changed `SetupModal` to `MaxWidth`.
  - **`Views/PrismView.axaml(.cs)`, `WeatherView.axaml`, `FinancesView.axaml`, `TagdosView.axaml`, `SettingsView.axaml`:** Auto-hid Prism zoom controls `<700 DIP` and clamped Side Studio width (`280..360`), lowered `FinancesView` tab bar `MinWidth` to `210`, disabled horizontal scrollbar on `SettingsView` (`HorizontalAlignment="Stretch"`), and converted all fixed-width modals across views to `MaxWidth` + `Margin`.
  - **Verification:** `dotnet build` (`0 Error(s)`, `0` new warnings); `build-linux.sh all` (`53 MB` ARM64, x64 archived); live `HUNNICUT` (`PID 1603581`): all 10 IPC routes (`orbit`, `poesis`, `news`, `positron`, `prism`, `weather`, `finances`, `tagdos`, `settings`, `dashboard`) returned **`OK`**, zero exceptions/errors.

- **First-Class `platform = 'linux'` Orbit Constellation Rollout Across the Full Ecosystem (2027-01-01):**
  - **Defensive Clients & Native `linux` Platform Support (`e8f705d4`):**
    - **`DailyCore` / `iOS` / `macOS`:** Added `OrbitDevicePlatform.linux` (`"Linux"`, SF Symbol `"desktopcomputer"`) + defensive `init(from:)` fallback (`.windows`), updated `maxIncomingCameraSlots` (`.macos, .windows, .linux` → `3`), verified `10/10` `OrbitConstellationTests`.
    - **`WatchOS`:** Added `"linux"` SF Symbol (`"desktopcomputer"`) and Lock PC action parity.
    - **`Android` / `WearOS`:** Added `OrbitDevicePlatform.LINUX` + defensive `OrbitDevicePlatformSerializer` fallback (`WINDOWS`), added `Icons.Rounded.Computer` in `ConstellationSheet.kt`, Lock + `Icons.Filled.Devices` in Wear OS `ConstellationScreen.kt`, verified `:core-model:testDebugUnitTest`.
    - **`WinUI` / `Models`:** Confirmed `OrbitDevicePlatform.Linux` (`"linux"`, Fluent glyph `"\uE756"`) already present; patched `WinUI/Daily.WinUI/Services/OrbitConstellationService.cs` (`ff47e0e9`) to set deterministic SHA-256 UUID v4 `Id` on `OrbitDeviceRecord` upsert and log warnings (fixing the silent PostgREST `23502` null `id` violation), rebuilt `Daily.WinUI` ARM64 (`0 Error(s)`), and launched cleanly on the Windows 11 VM *(currently waiting on Google Sign-In screen to run live upsert)*.
  - **Supabase Migration (`20270101000001_orbit_devices_add_linux_platform.sql`):** Extended `orbit_devices_platform_check` to include `'linux'`. Verified via SQL and `get_advisors(security)` (zero new warnings on `orbit_devices`).
  - **Live Linux Activation (`LinuxOrbitConstellationService.cs`, `MainWindow.axaml.cs`, `OrbitView.axaml`):**
    - Upgraded `LinuxOrbitRealtimePresence` with full payload (`device_key`, `display_name`, `platform`, `form_factor`, `state`, `battery_pct`, `battery_state`, `active_module`, `loreen_veil`, `last_interaction_ms`, `capabilities`).
    - Implemented throttled `UpsertLocalDeviceAsync` (deterministic SHA-256 UUID v4 `id` derived from `user_id:device_key`, `ReturnType.Minimal`, 240s throttle, `OnConflict = "user_id,device_key"`, respects `App.IsPausedForPower`), Realtime `presence.Track` / `Untrack`, and 5-minute heartbeat.
    - Wired `SetActiveModule` and `SetLoreenVeilState` in `MainWindow.axaml.cs` and updated `OrbitView.axaml` status text to live green status.
  - **End-to-End Verification:** Packaged `build-linux.sh all` (`53 MB` ARM64 + x64); deployed to unlocked `HUNNICUT` (`PID 1853754`). Confirmed `public.orbit_devices` row `linux-hunnicut-f5f041` (`platform='linux'`, `last_state='active'`, `last_battery_pct=80`, `vol=40`, `can_lock=true`, `last_active_module` updated live from `'dashboard'` → `'orbit'`). Zero errors/exceptions in `HUNNICUT` logs, `macOS`, `Trapper`, and `RADAR` logcat.
  - **Linux Realtime Presence Merge, Local Device Card & Reconnect Fix:**
    - **`Services/LinuxOrbitConstellationService.cs`:** Replaced `_presentDeviceKeys` with WinUI-parity `_dbRecords` + `_livePresences` merged through shared `OrbitConstellationEngine.MergeFleet(...)` (no longer filters out `LocalDeviceKey`, so `HUNNICUT` / `MUBUNTU` appears first with `IsLocalDevice = true`). `SyncPresence()` now overlays live `State`, `BatteryPct`, `ActiveModule`, and `Capabilities` immediately, removes departed keys, and triggers a throttled `RefreshFleetAndDropsAsync()` when an unknown peer joins. `StartHeartbeatTimer()` (5-min) now retries `StartAsync()` when disconnected and refreshes `orbit_devices` + drops when connected; logs when `EnsureRealtimeConnectedAsync()` returns `false`.
    - **`Views/OrbitView.axaml.cs`:** `EnsureLoadedAsync()` and `RefreshAllAsync()` now retry `StartAsync()` whenever `!_orbit.IsConnected`; `RenderOrbitState()` deduplicates repeated toasts, displays `X devices · Y online`, highlights the local machine with a cyan **`THIS DEVICE`** badge (omitting self remote-action chips), and excludes self from `DropTargetCombo` while preserving the selected target.
    - **Verification:** Rebuilt `build-linux.sh all` (`53 MB` ARM64 + x64); live `HUNNICUT` (`PID 1858378`) screenshot confirmed **`Realtime Live`** · **`12 devices · 6 online`** (`HUNNICUT THIS DEVICE`, `MUBUNTU`, `Google Pixel 9 Pro`, `Samsung SM-F971B`, `WINCHESTER`, `HAWKEYE`) with zero `LinuxOrbit` errors.
  - **Linux Broadcast Receive, Socket Lifecycle & Refresh Crash Hardening:**
    - **`Services/LinuxOrbitConstellationService.cs`:** Updated `HandleIncomingBroadcastAsync(sender, msg)` to unwrap `sender.Current().Payload` / `Event` (WinUI parity), serialize via `JsonConvert.SerializeObject`, log `RX broadcast` events concisely, and show `LastToast` for incoming `haptic_nudge` / `find_ping`. Aligned `SendAckAsync` with canonical `OrbitCommandAck` (`device_key`, `device_name`). Strengthened `IsConnected` to check `Realtime.Socket?.IsConnected == true`, extracted `SyncPresenceFromCurrentState()` (snapshots safely, logs peer changes & warnings), called it after `Subscribe()`, `PublishPresenceNowAsync()`, and inside `RefreshFleetAndDropsAsync()`. Added `Realtime.AddStateChangedHandler` + `Auth.AddStateChangedListener` (`SignedIn`, `SignedOut`, `TokenRefreshed`), `ForceResyncPresenceAsync()`, and switched heartbeat to 45s (240s DB upsert throttle preserved, DB fleet refresh every ~5 min).
    - **`Views/OrbitView.axaml.cs`:** Added `_isRefreshing` re-entry guard and wrapped `EnsureLoadedAsync`, `RefreshAllAsync`, `RefreshLocalHardwareAsync`, `RenderOrbitState`, and all `async void` button/slider handlers in `try/catch` blocks.
    - **`Program.cs`:** Added `AppDomain.CurrentDomain.UnhandledException` + `TaskScheduler.UnobservedTaskException` logging to `~/.cache/Daily/crash.log` (marks unobserved task faults observed).
    - **Verification:** Rebuilt `build-linux.sh all` (`53 MB` ARM64 + x64); deployed to `HUNNICUT` (`PID 1860641`), double-triggered `daily://orbit`: logs confirmed `Subscribed to orbit_remote:... (socketConnected=True)` → `Presence sync: 5 live [Google Pixel 9 Pro, HAWKEYE, HUNNICUT, Samsung SM-F971B, WINCHESTER]`, `NO_CRASH_LOG`, and screenshot confirmed **`Realtime Live` · `12 devices · 5 online`**.

- **Wave 1 Visual & Data Bug Fixes (2027-01-01):**
  - **`:0.1` → `:0.0` C# Custom Numeric Format Fix:** Replaced every erroneous `:0.1` specifier (which prints a literal `'1'` digit in .NET!) with `:0.0` in `FinancesView.axaml.cs` (`1001%` → `100.0%`, `401%` → `40.0%`, `601%` → `60.0%`, plus `B`/`M`/`K` compact volumes), `WeatherView.axaml.cs` (`41 m/s` → `4.5 m/s`), `CosmosView.axaml.cs` (`NELM 3.6`, `Age 24.1d`, `mag -26.8`), `LinuxWidgetHostService.cs` (`Age`), and `HealthView.axaml.cs` (`Weight`).
  - **Dashboard Uniform Arrow Cursor (`DashboardView.axaml`):** Removed `Cursor="Hand"` from `HabitsCard`, `SystemOrbitCard`, and the hero greeting border to match macOS.
  - **Glance Window Positioning (`GlanceWindow.axaml.cs`):** Clamped `PositionNearTopRight()` against `Math.Min(WorkingArea, Bounds)` edges with margin and re-applied position on `Opened`, keeping the entire popover (`Full App ↗`, `+500ml`, `Save`, `Exit DayOne`) cleanly on-screen under GNOME/XWayland.
  - **Cosmos HUD & Jupiter/Saturn Overlaps (`CosmosView.axaml`, `CosmosInspectorCanvases.cs`):** Split top floating HUD into 3 non-overlapping rows (`Back/Weather + actions`, isolated centered heading pill, wrapping zoom presets); moved `SaturnTiltText` beneath `JUPITER & GALILEAN MOONS` above a clipped `74px` eyepiece canvas with clamped moon label `Y` coordinates.
  - **Settings Tab Bar (`SettingsView.axaml(.cs)`):** Replaced clipped horizontal `ScrollViewer` with a centered `WrapPanel` so all 9 section tabs display cleanly across 2 balanced rows with zero truncation.
  - **News Progressive Loading & Timeout (`NewsView.axaml.cs`):** Added 8s per-feed timeout (`WaitAsync`), bumped concurrency to 6, and enabled progressive debounced rendering so stories appear immediately without stalling on slow feeds.
  - **Poesis Favorites Chip (`PoesisView.axaml.cs`):** Replaced ambiguous Unicode `"★"` with a crisp `VectorIcons.Star` + `"Fav"` pill distinct from `"+ Folio"`.
  - **Verification:** Rebuilt `build-linux.sh all` (`53 MB` ARM64 + x64); live `HUNNICUT` (`PID 1893212`, `NO_CRASH_LOG`) visual contact sheets confirmed all 8 fixes cleanly.

- **Wave 2 — macOS-Standard Edge-to-Edge Shell & Dashboard Cards Polish (2027-01-01):**
  - **Edge-to-Edge Shell (`MainWindow.axaml(.cs)`):** Removed the permanent bottom debug status bar (`FooterStatusText` / `FooterScalingText`, outer Grid changed from `Auto,*,Auto` to `Auto,*`); added non-interactive `CapsuleBottomScrim` bottom gradient fade behind `FloatingCapsule` (skin-synced for Liquid Glass & LCARS) and a transient auto-fading `ActionToastPill` (`2.8s` `DispatcherTimer`, user-actionable feedback only while silencing routine startup/sync messages).
  - **Dashboard Cards macOS Parity (`DashboardView.axaml(.cs)`, `Controls/VectorIcons.cs`):**
    - Increased `ScrollViewer` bottom clearance (`Margin="16,12,16,114"`) and added `Activity`, `Smile`, `Meh`, and `Frown` vector icons.
    - **WeatherCard:** `46pt` thin temperature, colored weather condition icon, inline `Drop` (humidity) and `Wind` metric icons, plus live cloud-cover wiring (`_lastCloudCoverPct = snap.Clouds`) pushing updates directly to `CosmosCard`.
    - **CosmosCard:** Embedded Skia `MoonPhaseInspectorCanvas` inside a `58×58` circular orbital disc, live Stargazing Score pill (`cloudCoverTotal` + Bortle aware), illumination % + age (`:0.0`), and visible planets count via `AstronomyService.Shared.GetAllVisibleBodies`.
    - **NewsCard:** Live top story headline, `Explore ›` CTA, publication pill badge, relative timestamp + feed count (cache-first with a single 5s non-blocking preload).
    - **HealthCard:** `Bolt`/`Moon` iconized Readiness pill (`77 Readiness`), `Activity` icon beside `STEPS`, `6px` rounded gradient progress bar, and `Moon`/`Flame` footer icons.
    - **StressCard:** Circular colored mood emblem (`Smile`/`Meh`/`Frown`), `STRESS LEVEL`, green→amber→red spectrum gauge bar (`StressGaugeFill`), and `HRV`/`RHR` footer.
    - Extended `ApplyCardSizeAdaptation` for `Cosmos`, `Health`, `Stress`, and `News` across `1×1`/`2×1`/`1×2`/`2×2`.
  - **Verification:** Rebuilt `build-linux.sh all` (`0 Error(s)`, `53 MB` `linux-arm64` + `linux-x64`); live `HUNNICUT` (`PID 1897154`, `NO_CRASH_LOG`, `3 live` Orbit peers `[HAWKEYE, HUNNICUT, WINCHESTER]`, synced `22:03:04`). Visual screenshot confirmed clean edge-to-edge Liquid Glass window with zero debug footer, smooth bottom fade behind `FloatingCapsule`, live `Republica` headline on `News`, cloud-aware `Cosmos` score shifting **`89 Excellent` → `76 Good`** during light rain in Bucharest, crisp `Weather`/`Health`/`Stress` cards. *(Synthetic XTest scroll triggers GNOME Wayland's Remote Desktop permission dialog, so scrolled bottom cards rely on confirmed `Margin="16,12,16,114"` + top-edge fade.)*

- **Wave 3 — Hybrid Co-Pilot Companion Pane, Live StressCard Monkey Mascot & Glance Parity (2027-01-01):**
  - **Hybrid Co-Pilot Companion Pane (`Views/CompanionPaneView.axaml(.cs)`, `MainWindow.axaml.cs`):** Upgraded the dual-pane right workspace to 1:1 parity with macOS `DailyFoldableCompanionPane.swift`:
    - **Diurnal Intelligence Header** (`MORNING`/`MIDDAY`/`EVENING`/`NIGHT PULSE`, greeting wish, LCARS console rule) + clickable live **`BPM`** pill → `health`.
    - **Concentric 3-Ring Recovery Hero** (`Steps` orange, `Sleep` purple, `Hydration` cyan) centered around live **`MonkeyMascotCanvas`** + mood label and interactive 3-column legend (`STEPS`, `SLEEP`, `WATER`).
    - **Monkey Co-Pilot Studio:** `↺ Overview` reset, `Full Briefing` wired to `OpenSmartBriefing(false)`, live Cross-Domain Pulse card, inline conversational turns with highlights + Hub portal CTA, **6 colored prefabricated insight chips** (`Sleep & Readiness`, `Circadian Hydration`, `Tonight's Sky`, `Urgent Focus`, `Stress & Breathing`, `Cashflow Pulse`), and free-form AI query bar (`LinuxLocalAiService` + structured fallback).
    - **Unified 4-Band Daily Spotlight & Hub Portals:** TagDoS focus pills (Loreen Veil aware), live Circadian Bio-Guidance slot + quick jumps, Cashflow Momentum proportional split bar, and Editorial Radar top News headline + live weather advice pill; followed by compact studios strip, Today's Agenda, and MPRIS2 media remote.
  - **Dashboard StressCard Live Mascot (`Views/DashboardView.axaml(.cs)`):** Replaced the static mood stroke icon inside `StressMoodBadge` with live `MonkeyMascotCanvas` (`animate: false` for 0% idle CPU, resized cleanly in `1×1` Small cards).
  - **Glance Popover macOS Parity (`Views/GlanceWindow.axaml(.cs)`):** Switched Weather & Vitals tiles to horizontal icon + metric layout, embedded live Skia `MoonPhaseInspectorCanvas` + cloud-aware Stargazing Score pill (`76 Good`) in Cosmos, added expandable **Orbit Constellation Quick Mesh** (top 5 peers, `Veil All` broadcast, `Drop Clipboard` via `LinuxClipboardHelper.GetTextUtf8Async` + `SendDropAsync`), gradient Hydration bar in `ml` (`1,300 / 2,000 ml`), and footer hairline divider.
  - **Verification:** Rebuilt `build-linux.sh all` (`0 Error(s)`, `53 MB` `linux-arm64` + `linux-x64`); deployed to unlocked `HUNNICUT` (`PID 1899439`, `NO_CRASH_LOG`, `3 live` Orbit peers, synced `22:12:19`). Live screenshots (`wave3_companion_main.png` + `wave3_glance.png`) confirmed pixel-clean dual-pane Hybrid Co-Pilot (`92 BPM`, 3 concentric rings + Monkey mascot, 6 chips, 4-band Spotlight), live Monkey mascot in `StressCard`, and complete on-screen `DayOne Glance` with Skia Moon disc, cloud-aware score, expandable Constellation strip, and gradient Hydration bar.

- **Wave 4 — News Complete Reconstruction (macOS Parity) & Shared `MediaIntelligenceRegistry` Fix (Linux + WinUI, 2027-01-01):**
  - **Shared `Services/MediaIntelligenceRegistry.cs` Fix (Linux & WinUI):** Fixed `LoadEmbeddedSeedCatalog()` to parse `Models/Resources/media_intelligence_seed.json`'s `{ "schemaVersion": 1, "outlets": [...] }` wrapper object (instead of failing silently trying to deserialize as a JSON array!), mapping `name`, `aliases`, `ownerLabel`, `editorialNote`, `additionalDomains`, plus inferred `biasScore`/`factualityScore` defaults. Hydrated catalog jumped from **0 → 241 domains / 392 names**!
  - **Article Extraction & Parsing (`Linux/Daily.Linux/Services/LinuxArticleReaderService.cs`):**
    - Promoted direct HTML fetch (7s timeout, charset-aware UTF-8/Latin1 decoding) + JSON-LD + AngleSharp Readability (with BBC `[data-component='text-block']` fast path & Romanian portal selectors) ahead of `SmartReader` (6s fallback).
    - Added Romanian boilerplate filtering, duplicate-title stripping, `CleanHeadlineOrSummary` (double-encoded entity decoding), `NoiseSelectors` cleanup for breadcrumbs/post-meta/tags/social lists, short-link leading `ul/ol` breadcrumb stripping, and `CleanAuthor()` rejection of Romanian/English update/publish timestamps.
  - **News Feed Hub & Reader Reconstruction (`Views/NewsView.axaml(.cs)`, `MainWindow.axaml.cs`):**
    - Rebuilt header into a compact macOS 3-band layout (unified Row 1 with Back + integrated Search + Diet/Feeds/Category/Refresh; full-width 4-tab switcher with colored badges; contextual sub-bar hidden on `Read Later` and `Favorites`).
    - Separated `_consolidatedItems` from `_activeSourceItems` so picking a single feed never wipes the 41-feed cluster cache; added category-scoped `SourceCombo`, `Substack Inbox` option, and `Load More Stories` (+60) pagination.
    - Upgraded `BuildArticleCard` to macOS `NewsArticleCard.swift` parity: circular publication favicon, real Bias+Factuality badge (`• C`, etc., hiding unrated noise), category pill, no gray placeholder box when images are absent/fail, clickable `BiasSpectrumBar` opening Orbit Lens Perspectives directly, removed `Cursor="Hand"`, full LCARS card styling.
    - Added **Full-Width Reader Mode** (`FullReaderModeChanged` wired into `MainWindow.UpdateWorkspaceLayout()`), single-row Reader toolbar with **`Native / Web`** toggle, and collapsible **`✦ Related Stories`** floating bubble.
  - **Verification:** Rebuilt `build-linux.sh all` (`0 Error(s)`, `53 MB` `linux-arm64` + `linux-x64`); live `HUNNICUT` (`PID 1905758`, `NO_CRASH_LOG`) logged `[MediaIntelligenceRegistry] Loaded 241 domains / 392 names from seed catalog.` Visual screenshots confirmed compact macOS Feed Hub (`1,259` stories, **`79` multi-source clusters** up from `32`, real BBC/Digi24 favicons & `• C` badges, real `L 0% · C 100% · R 0%` bars, live Diet bar) and clean full-width distraction-free Reader on BBC News (`3 min read · Readability DOM`, real prose, zero breadcrumbs/junk meta, collapsed Related Stories bubble). *(WinUI ARM64 build verified separately on Windows 11 VM right after push.)*

- **Wave 4.5 — News Parity Finish (Read Later/Favorites Sync, Dual-Pane Editorial Reader & Floating Related Bubble, 2027-01-01):**
  - **Shared `Services/RssArticleService.cs` (Linux & WinUI):** Replaced the permanent `_initialized = true` lockout with `_syncSubscribed` + `_loadedUserId` so calling `InitializeAsync()` before auth restore no longer permanently empties saved lists; switched `UserId` and `ArticleType` filtering to case-insensitive comparisons and added `[RssArticleService] Loaded {rl} ReadLater, {fav} Favorite for {userId}` diagnostic logging.
  - **`Linux/Daily.Linux/MainWindow.axaml.cs`:** Moved `IRssArticleService.InitializeAsync()` inside `InitializeAuthenticatedSyncAsync()` (after auth session hydration) and added `daily://news/readlater` and `daily://news/favorites` deep links (plus `lens`/`feed` sub-tab routing).
  - **`Linux/Daily.Linux/Services/LinuxArticleReaderService.cs`:** Hardened `GenerateReaderHtml` CSS with `overflow-x: hidden; max-width: 100%;` on `html, body`, `max-width: 720px` + `overflow-wrap: anywhere; word-break: break-word;` on `.article-wrap`, and `max-width: 100% !important` on media/tables/pre/iframes to eliminate horizontal right-shift in WebView mode.
  - **`Linux/Daily.Linux/Views/NewsView.axaml(.cs)`:**
    - Defaulted to **dual-pane** Reader (`_isFullWidthReader = false`) with an explicit **`Expand`** toolbar toggle for optional full-width mode (shifting `RelatedStoriesOverlay` right margin `18` ↔ `72` to clear `RetractedNavBubbleBtn`).
    - Defaulted to dead-center Pure-Avalonia Editorial **Native Reader** (`_useNativeReader = true`, `MaxWidth="680"` centered panel, clean metadata/divider/badge header) while preserving the `Native / Web` toggle.
    - Tightened Reader toolbar (`Padding="10,7"`, `Spacing="3"`, `26×26` icon circles, `MaxWidth="150"` outlet pill) so **every control including `ReaderExternalBtn` (`↗`)** fits cleanly inside the `~660px` dual-pane column.
    - Redesigned bottom **Related Stories** to a macOS-parity floating glass bubble (`RelatedBubbleWrap` / `RelatedBubbleBtn`) + expandable horizontal carousel (`RelatedExpandedCard`) and WebView-only `RelatedStoriesWebDock` slot.
  - **Verification:** Rebuilt `build-linux.sh all` (`0 Error(s)`, `53 MB` `linux-arm64` + `56 MB` `linux-x64`); live `HUNNICUT` (`PID 1911554`, `NO_CRASH_LOG`) logged `[MediaIntelligenceRegistry] Loaded 241 domains / 392 names from seed catalog.` and `[RssArticleService] Loaded 60 ReadLater, 90 Favorite for 32b8b75f-a0b0-4686-8519-f790f0b3822a`. Screenshots (`wave45_reader_toolbar_ok.png` and feed view) confirmed `Live Feed | Orbit Lens 74 | Read Later 60 | Favorites 90`, `Showing 60 of 1259`, dual-pane default with dead-center CNBC Editorial Reader, **all toolbar controls including `↗` fully visible**, and floating `✨ 3 Related` bubble with zero overlap. *(WinUI ARM64 build verified separately on Windows 11 VM right after push.)*
  - **Touch/Swipe Scroll-Safe Tap Fix (`Controls/ScrollSafeTapHelper.cs`, 2027-01-01):** Replaced immediate `PointerPressed` handlers (which opened items on touch-down while trying to swipe-scroll) with a shared `ScrollSafeTapHelper.Attach(...)` guard that leaves `PointerPressed` unhandled for Avalonia's `ScrollGestureRecognizer`, triggers only on `PointerReleased`, and cancels if pointer movement exceeds `10 DIP`, scroll offset shifts `> 3 DIP`, release leaves bounds (`8 DIP` slop), or interaction starts on a descendant control (`Button`, `ToggleButton`, `TextBox`, `ComboBox`, `CheckBox`, `Slider`, `ScrollBar`). Wired into `NewsView` (article cards + bias spectrum row, plus `IsScrollInertiaEnabled="True"` on `FeedScrollViewer`), `PoesisView`, `TagdosView`, `HealthView` overview cards, and `DashboardView` (`HeroGreetingBorder`, `HabitsWaterBlock`, `HabitsSmokesBlock`, `HabitsCard`, `SystemOrbitCard`). Rebuilt `build-linux.sh all` (`0 Error(s)`, `53 MB` ARM64 + x64) and verified live on `HUNNICUT` (`PID 1916240`, all routes `news`, `news/read`, `poesis`, `health`, `dashboard` → `OK`, `NO_CRASH_LOG`).

- **Wave 5 — Weather H/L Parity, Prism Dual-Pane & Monograms, and Full LCARS Skinning Pass (2027-01-01):**
  - **Weather `H/L` Parity & Metric Polish (`Services/LinuxWeatherService.cs`, `Views/WeatherView.axaml(.cs)`):**
    - Computed true daily `TempMin`/`TempMax` by merging current temp + `/weather` instant bounds with today's `/forecast` slots (or next 24h `Hourly` slots late in the evening), eliminating collapsed `H: 7° L: 7°` / flat Today range bars (`→ ↓ 3° ↑ 11°`).
    - Prepended live `"Now"` entry when the first 3-hour forecast slot is `> 75 min` ahead so `"Now"` matches Hero temperature exactly (`6°C`).
    - Fixed `BuildDailyForecast` `isToday` check (`d.Date.Date == DateTime.Today`, removing `i == 0 ||` so `Sat Jan 2` isn't mislabeled `Today` after 23:00), and formatted Visibility cleanly (`10 km` vs `4.0 km`).
    - Full LCARS parity on Weather (`LcarsHeaderBar`, asymmetric LCARS header pills, `NOW` active amber card, `LcarsFont` headings, `AtmosphericMetricTile.swift` left-rail accent tiles, LCARS `SearchModal`).
  - **Prism Narrow Dual-Pane Omnibox, Speed Dial Monograms & LCARS (`Views/PrismView.axaml(.cs)`):**
    - Added `UpdateCompactChrome()` (`< 780 DIP` dual-pane): compacts `SideStudioBtn` to icon-only pill, hides `TabLayoutBtn`, tightens nav spacing/button sizes, and hides page-only `ReaderModeBtn`/`SaveBookmarkBtn` on Start Page so `OmniboxBox` (`MinWidth="110"`) stays spacious and readable.
    - Added `ResolveBrandBadge(title, domain)` crisp monogram fallback (`GH`, `HN`, `SS`, `Me`, `Px`, `W` + deterministic palette hash) and rejected low-res `< 24px` favicons with high-quality interpolation inside `24×24` clipped frames.
    - Full LCARS skinning across Start Page, Omnibox, Engine chips, Tabs, Speed Dial cards, Side Studio hosts/tabs.
  - **Full LCARS Pass Across Waves 2–4 (`MainWindow.axaml.cs`, `DashboardView.axaml.cs`, `CompanionPaneView.axaml.cs`, `GlanceWindow.axaml.cs`, `NewsView.axaml(.cs)`):**
    - Skinned `ActionToastPill`, `BriefingStripBorder`, `CosmosMoonVisualWrap`/`CosmosScorePill`, `NewsExploreHint`/`NewsSourcePill`, `ReadinessPill`/`StepsProgressFill`, `StressBandPill`/`StressMoodBadge`/`StressGaugeFill`.
    - Skinned `CompanionPaneView` (`LiveBpmText` black-on-secondary, concentric LCARS rings, `CoPilotBriefingBtn`/`Ask`, `DefaultPulseCard`, inline turns, Spotlight buttons, LCARS prefab chips).
    - Skinned `GlanceWindow` (`GlanceSkyScorePill`, `OrbitStatusText`/`Expand`/`VeilAll`, `WaterBarFill`), and `NewsView` (`SearchCapsule`, `MediaDietBtn`, `ManageFeedsBtn`, `RefreshBtn`, `SubTabsShell`, `ContextSubBar`, `LoadMoreBtn`, `ReaderOverlay`, `ReaderToolbar`, `ReaderBackBtn`/`Text`, `PerspectivesToggleBtn`/`Pane`, `RelatedBubbleBtn`/`ExpandedCard`, live `RenderFeedStream()` + `RenderRelatedStories()` re-render on skin switch).
    - Added non-persisting `daily://skin?id=<skin>` preview deep link in `MainWindow.axaml.cs`.
  - **Verification:** Rebuilt `build-linux.sh all` (`0 Error(s)`, `53 MB` `linux-arm64` + `linux-x64`). Live visual verification on `HUNNICUT` (`PID 1918477`, `NO_CRASH_LOG`):
    - `wave5_weather_glass.png`: `6° moderate rain` · **`H: 11° L: 3°`**, Hero **`↓ 3° ↑ 11°`**, **`Now 6°C`**, **`Sat Jan 2`**.
    - `wave5_prism_glass.png`: spacious dual-pane Omnibox (`G  Search or enter URL (Ctrl+L)...`), crisp **`HN`** monogram badge + high-res Speed Dial icons.
    - `wave5_lcars_dash.png`, `wave5_lcars_weather.png`, `wave5_lcars_news.png`, `wave5_lcars_prism.png`: cohesive pure-black Starfleet LCARS TNG across Dashboard, Hybrid Co-Pilot, Weather, News, and Prism with high contrast and zero leftover cyan pills. Restored cleanly to Liquid Glass Dashboard (`NO_CRASH_LOG`).

- **Wave 5.1 — Single-Source `LinuxNewsStore`, Feed/Widget Sync & Publication Sanitizer (2027-01-02):**
  - **Root Causes Fixed:**
    1. *Fiddly loading*: `NewsView` fetched feeds with `SemaphoreSlim(6)` / `8s` timeout and re-rendered the entire `ArticlesStackPanel` every `600ms` with `StoryClusterEngine.ClusterArticles` running on the UI thread, with no consolidated disk cache or startup preload.
    2. *Dashboard widget ↔ News list desync*: `DashboardView` only fetched `_rss.Feeds.FirstOrDefault()` (`Republica`), `CompanionPaneView` and `LinuxSmartBriefingService` read `_rss.Items`, while `NewsView` held its own private `_consolidatedItems`.
    3. *`"RSS"` publication label*: The user's `rss_subscriptions` table contains `('RSS', 'https://news.ycombinator.com/rss', 'Custom')` (plus duplicate `http`/`https` entries like `Recorder`).
  - **Fix (`Services/LinuxNewsStore.cs`, `App.axaml.cs`, `MainWindow.axaml.cs`, `DashboardView.axaml.cs`, `CompanionPaneView.axaml.cs`, `LinuxSmartBriefingService.cs`, `NewsView.axaml.cs`):**
    - Created singleton `LinuxNewsStore` (Linux parity with macOS `NewsService.shared`): instant disk cache (`~/.cache/Daily/news_consolidated_cache.json`, top 250 items), coalesced single in-flight refresh (`SemaphoreSlim(14)`, `5.5s` timeout, top 12/feed), off-thread `StoryClusterEngine` clustering, single atomic `StateChanged` commit (no 600ms UI thrash), `DeduplicateFeeds(...)` by normalized URL, and `SanitizePublicationName(...)` rejecting generic names (`RSS`, `Feed`, `Atom`, `XML`, `Source`, `Custom`) with clean host mapping (`news.ycombinator.com` → `Hacker News`, `mobilissimo` → `Mobilissimo`, etc.) + fallback favicon resolution.
    - Wired `LinuxNewsStore` into startup preload (`MainWindow`), `DashboardView`, `CompanionPaneView`, `LinuxSmartBriefingService`, and `NewsView` (with render-signature deduplication so identical background refreshes never flicker or reset scroll).
  - **Verification:** `build-linux.sh all` (`0 Error(s)`, `53 MB` ARM64 + x64); live `HUNNICUT` (`PID 1944105`, `NO_CRASH_LOG`) verified `news_consolidated_cache.json` (`250` cached / `425` consolidated items across `40` deduplicated feeds, **`BAD_RSS_COUNT = 0`**, **`HN_COUNT = 11` labeled `"Hacker News"`**). Screenshot `wave5_news_sync_check.png` confirmed **1:1 sync** between Dashboard `News` card and `NewsView` story #1 (`The Papers: 'Nigel weds in secret' and 'Power struggle over oil'` · `BBC News` · `8m ago · 40 feeds`).

- **Wave 5.2 — macOS-Parity Dashboard Cards & Co-Pilot Cleanup (2027-01-02):**
  - **Canonical 10-Card In-App Catalog (`Services/LinuxDashboardLayout.cs`, `Views/SettingsView.axaml(.cs)`):** Removed `Stress` (now integrated into `Health`, matching macOS; OS desktop widget `stress` remains intact) and `Orbit & Linux Telemetry` (Constellation lives in the title-bar pill). `EnsureInitialized(...)` automatically migrates existing `settings.json` to the 10 canonical cards (`weather`, `cosmos`, `news`, `health`, `habits`, `finances`, `tagdos_notes`, `poesis`, `prism`, `positron`).
  - **Hero Header Briefing Integration (`Views/DashboardView.axaml(.cs)`):** Removed the standalone `SmartBriefingStripBtn` below the Hero; added macOS-parity **Briefing Sparkle icon** next to the Date pill (`HeroBriefingSparkleBtn`) and LCARS **`BRIEF`** capsule pill (`LcarsBriefingPillBtn`).
  - **Upgraded In-App Cards to macOS Parity (`Views/DashboardView.axaml(.cs)`, `MainWindow.axaml.cs`):**
    - **`Health & Vitals`:** Full 4-column split (`STEPS` + kcal | `HEART` + RHR | `SLEEP` + efficiency | `STRESS` with live `MonkeyMascotCanvas` + level dot), Readiness header pill, plus compact `1×1` mode.
    - **`Finances & Money`:** Full 3-column split (`NET WORTH` lei/EUR | `MONTHLY FLOW` In/Out | `DEPOSITS & LIQUID` Card/Cash parsed from `Incoming`), plus compact `1×1` mode.
    - **`TagDoS & Notes`:** Multi-stream pill pipeline (up to 2 streams × 6 color-coded pills on `2×1`, 3 streams on Tall/Large, 1 driving stream on Small) with Loreen Veil font parity.
    - **`Poesis & Journal`:** Kind pill badge (`Poem`/`Journal`/etc.), draft/veil indicators, written date, serif title, 2–4 line excerpt, total entries + drafts footer, and LCARS `PERSONAL LOG` + `SD` subtitle.
    - **`Prism & Web Studio`:** Horizontal clickable Speed Dial pinned-site pills (wired to `MainWindow` → `OpenUrlInPrismRequested`) + latest Vault capture row (type pill, quote/title, domain).
    - **`Positron Studio`:** `^⇧P` keycap, live engine count badge, LAN/Cloud/Setup status pill, quota pills (`G-5h`, `G-wk`, `3P-5h`), mission status badge, and latest mission row (Loreen Veil aware).
  - **Cleaned Right-Side `CompanionPaneView` (`Views/CompanionPaneView.axaml(.cs)`):** Removed the redundant Quick Studios shortcut strip, `Today's Agenda` card, and `Linux Media & Remote` card so the pane matches the 4-section macOS Hybrid Co-Pilot cleanly.
  - **Verification:** `build-linux.sh all` (`0 Error(s)`, `53 MB` ARM64 + x64); live `HUNNICUT` (`PID 1950745`, `NO_CRASH_LOG`) verified `settings.json` auto-migrated to **`10` IDs** (`stress` & `system_orbit` removed). Live screenshots (`wave52_dash_top_glass.png`, `wave52_dash_lcars.png`) confirmed crisp Hero sparkle/`BRIEF` pill, 4-column Health, 3-column Money, multi-stream TagDoS, and clean Co-Pilot pane across both Liquid Glass and LCARS TNG.

- **Wave 5.3 / Pas 0 — Orbit Constellation Long-Idle Refresh/Threading Fix & CompanionPane/NewsView Width Alignment (2027-01-02):**
  - **Orbit Constellation Stability (`Services/LinuxOrbitConstellationService.cs`, `MainWindow.axaml.cs`, `Views/OrbitView.axaml.cs`):**
    - Updated `IsConnected` to verify `_channel.IsJoined` (not just raw socket state) so dead/unsubscribed channels after idle/token refresh are immediately detected instead of sticking in local-only mode.
    - Serialized presence tracking (`_presenceTrackLock`), fleet/drops refreshes (`_refreshLock`), and heartbeat ticks (`Interlocked _heartbeatRunning`), with bounded `WaitAsync` timeouts on `_startLock`, `Subscribe`, `Track`, and Postgrest calls; added `InvalidOperationException` snapshot retry in `SyncPresenceFromCurrentState()` so concurrent WebSocket receive-thread mutations never clear peers.
    - Added `OnSystemWakeDetected` + `AuthState.TokenRefreshed` + `SocketState.Open` self-healing reconnects (`StartAsync(forceRecreate: true)` with single transport recycle fallback), wrapped `UpsertLocalDeviceAsync` / `RefreshFleetAndDropsAsync` in `ExecuteWithAuthRetryAsync`, unsubscribed listeners in `DisposeAsync()`, and removed the unlocked raw `Realtime.ConnectAsync()` call on power resume in `MainWindow.axaml.cs`.
    - Marshaled `RenderOrbitState()`, `RenderMultiCamState()`, `ShowToast()`, and `RefreshLocalHardwareAsync()` onto `Dispatcher.UIThread`, eliminated double `ForceResyncPresenceAsync` in `EnsureLoadedAsync()`, and wired manual Refresh to `forceReconnect: true` with disabled/busy feedback and synced-count toast.
  - **Width & Margin Alignment (`Views/CompanionPaneView.axaml`, `Views/NewsView.axaml`):**
    - Removed cramped `MaxWidth="740"` (outer stack) and `MaxWidth="460"` (`STEPS | SLEEP | WATER` legend) from `CompanionPaneView` so the right pane fills widescreen/maximized layouts cleanly at `20px` padding (matching macOS `DailyFoldableCompanionPane.swift`).
    - Removed cramped `MaxWidth="860"` from `NewsView`'s `FeedScrollViewer` and standardized horizontal padding/margins across header, `SubTabsShell`, `ContextSubBar`, and feed stream to `20px` (matching macOS `NewsFeedView.swift`; prose reader keeps centered `MaxWidth="680"`).
  - **Verification:** `build-linux.sh all` (`0 Error(s)`, `53 MB` ARM64 + x64); live `HUNNICUT` (`PID 1953446`, `NO_CRASH_LOG`) verified `Subscribed to orbit_remote:... (socketConnected=True, channelJoined=True)`, `12 devices · 2 online` (`HUNNICUT`, `HAWKEYE`) with zero threading/WebSocket/refresh errors, and maximized screenshots (`pas0_news_max.png`, `pas0_companion_max2.png`) confirmed crisp edge-to-edge `20px` alignment on both `NewsView` and `CompanionPaneView`.

- **Wave 5.4 — Calendar v2 (Multi-Provider Cloud Sync, Liquid Glass/LCARS Studio & Full Ecosystem Integration, 2027-01-02):**
  - **Multi-Provider Cloud Sync & CRUD (`Services/LinuxCalendarService.cs`, `App.axaml.cs`, `MainWindow.axaml.cs`):**
    - Reuses synced encrypted `calendar_accounts` from Supabase (shared `EncryptionHelper` & `Secrets`, zero extra Supabase egress for events/tasks; local SQLite cache with 15-min TTL + manual Refresh).
    - Direct sync for **Google Calendar API v3**, **Microsoft Graph** (Outlook Calendar + **bidirectional Microsoft To Do** `PATCH` completion), and **Yahoo CalDAV** (`PROPFIND` + `REPORT`, App Password & OAuth), plus existing **Local**, **ICS URL**, **generic CalDAV**, and RFC 5545 `.ics` import/export.
    - Best-effort cloud event CRUD (create/update/delete on Google & Microsoft Graph) with graceful `401`/`403` read-only token notice prompting one-click Reconnect; built-in Linux account linking (Google loopback OAuth, Microsoft PKCE deep-link via `TryCompleteOAuthCallback`, Yahoo App Password).
    - Supabase hygiene: non-cloud accounts (`Local`, `ICS`, `CalDAV`, `cosmos-observatory`) keep `SyncedAt = UtcNow` so `SyncService` never pushes local-only rows; cloud accounts propagate rename, color, order, active toggle, and disconnect via deterministic GUIDs.
    - Added `GetUpcomingAgendaItemsAsync(...)` (unified Events + open To-Dos, `ExtractMeetingUrl` for Teams/Meet/Zoom/Webex, countdown labels), `ScheduleObservationEventAsync(...)`, and default 15-min D-Bus reminders for cloud events.
    - *Local build prerequisite:* synced missing gitignored OAuth constants (`MicrosoftClientId`, `YahooClientId`, `YahooClientSecret`, `YahooRedirectUri`) into Mac's local `Configuration/Secrets.cs` from Windows 11 VM without printing/committing any values.
  - **Redesigned `CalendarView` (`Views/CalendarView.axaml(.cs)`):**
    - Clean 20px-aligned header with optional LCARS console rule (`CHRONO // CALENDAR & TASKS`), 5 modes (`Day | Work | Week | Month | Agenda`), `Sync` / `+ Event` (centered), `⋯` menu (`Import`/`Export .ics`), and `SearchBox`.
    - Upgraded Connected Accounts & Tasks sidebar (provider badges, inline rename, 6 color swatches, `↑`/`↓` reorder, `↻` reconnect, 2-click disconnect, pluralized live sync status, Mini Month event dots, Microsoft To Do checkoff with overdue/today/high-priority badges).
    - WinUI-style Month Today glow & circular badge, To-Do due badges, `+N more`, double-click cell / click empty timeline slot to create event, full-width Agenda (removed `MaxWidth="820"`), **Event Inspector Modal** (copyable location + `Join Meeting ↗` routed to Prism), 4-mode Cloud+Local Add Calendar modal, and full LCARS skinning.
  - **Ecosystem Integration:**
    - **Dashboard (`calendar`, 11th card):** Added adaptive `CalendarCardBtn` / `CalendarCard` (`12-CAL`) in `LinuxDashboardLayout.cs`, `LinuxSettingsService.cs`, `DashboardView.axaml(.cs)`, and `SettingsView.axaml(.cs)`.
    - **Desktop Widget (`calendar`, 12th widget):** Added `"calendar"` in `LinuxWidgetHostService.cs`, `DesktopWidgetWindow.axaml.cs`, `DesktopWidgetViewBuilder.cs`, and `SettingsView.axaml` with `Small`/`Medium`/`Large` layouts and 1-click To-Do checkoff.
    - **CompanionPane (`Daily Spotlight` Band 0):** Re-integrated **Today's Agenda** above `Focus & Mental Stream` with up to 3 upcoming items, countdown label, and inline To-Do completion.
    - **Glance (`Next Up · Calendar`):** Added tile right under Cosmos; bumped `GlanceWindow` height `692 → 754` (clamped to `WorkingArea`) so all 8 Quick Jump buttons remain unclipped, and fixed Liquid Glass color restoration on skin switch.
    - **Cosmos Observatory:** Added `Schedule` button in `TargetInspectorCard` and `Schedule Tonight's Session` in `DeckScoreCard`.
  - **Verification:** `build-linux.sh all` (`0 Error(s)` both `x64` and `arm64`, `53 MB`); live `HUNNICUT` (`PID 1958378`, `NO_CRASH_LOG`) verified **`SyncAll done: accounts=6/6, events=17, todos=18, errors=0`** (`MICHAEL`: 15 ev + 17 tasks, `SOCIAL`: 1 task, `GOOGLE`: 1 ev, `YAHOO`: 1 ev), Orbit healthy (`2 live [HAWKEYE, HUNNICUT]`), `DASHBOARD_CARDS: 11` (incl. `calendar`), live `widget_snapshot.json` populated (`OpenTodoCount: 18`), and visual screenshots verified across Dashboard + `Today's Agenda`, Calendar (Glass + LCARS + sidebar), Cosmos (`Schedule Tonight's Session`), and `754px` Glance (all 8 Quick Jump buttons unclipped).

- **Wave 5.4.1 — Calendar v2.1 Responsive Polish, Floating Drawer & Full-Window Mode (2027-01-02):**
  - **Full-Window Toggle (`MainWindow.axaml.cs`, `Views/CalendarView.axaml(.cs)`):** Added `_calendarFullStudioMode`, `CalendarPanel.FullWindowModeChanged`, and `FullWindowBtn` (matching `Cosmos`, `Positron`, `Prism`, `Poesis`, and `News` Reader) wired directly into `isFullBleed` so Calendar can expand across the entire window with `RetractedNavBubbleBtn` intact.
  - **Unpinned / Floating Sidebar & Auto-Docking (`Views/CalendarView.axaml(.cs)`):** Replaced the static sidebar column with single-instance `SidebarScroll` dynamically reparented between `DockedSidebarHost` (`>= 980 DIP`) and `FloatingDrawerOverlay` / `FloatingDrawerCard` (`< 980 DIP`, dismissible scrim), adding an `ACCOUNTS & TASKS` bar with **`Pin` / `Unpin`** and **`×`** buttons and full LCARS styling.
  - **Alignment & Full-Height Extension:** Removed `ColumnSpacing="14"` from the body split `Grid` and `DayViewHost` (moving spacing onto `DockedSidebarHost` and `DaySideCard` margins) so collapsing the sidebar aligns `MainViewCard` flush at `20px` left with the header. Changed body bottom margin from `76px` to **`16px`** (and `ToastBanner` to `26px`) so Calendar fills down to the bottom edge.
  - **Responsive Auto-`Agenda` Rule:** When the sidebar is **pinned** inside a narrow pane (`calendarW < 560 DIP`), Calendar automatically switches to **`Agenda`** (remembering and restoring the prior view once widened/unpinned); clicking `Day`/`Work`/`Week`/`Month` while pinned narrow automatically unpins & closes the sidebar so the requested grid fits cleanly. `DaySideCard` auto-hides below `640 DIP`, and `SearchCapsule` / mode tabs adapt cleanly on narrow panes.
  - **Verification:** `build-linux.sh all` (`0 Error(s)` both `x64` and `arm64`, `53 MB`, zero warnings in modified files); deployed to `HUNNICUT` (`PID 1989794`, `NO_CRASH_LOG`, `ZERO_UI_WARNINGS`, `SyncAll done: accounts=6/6, events=17, todos=18, errors=0`, Orbit `3 live [HAWKEYE, HUNNICUT, MUBUNTU]`). Visual screenshots verified: Dual-Pane non-maximized (`calv21_dualpane.png`: unpinned/hidden sidebar, flush `20px` left edge, full bottom `16px` height, `FullWindowBtn` visible), maximized Liquid Glass (`calv21_max.png`: auto-docked `Unpin`/`×` sidebar, spacious full-height Month grid), and maximized LCARS Classic (`calv21_lcars_max.png`).
  - **Follow-up Polish (`Tasks & To Do` overflow + wider `SearchBox`):**
    - Wrapped `TodosListPanel` inside a nested `TodosScroll` (`MaxHeight="260"`, `HorizontalScrollBarVisibility="Disabled"`), disabled horizontal scrolling on `SidebarScroll`, added `ClipToBounds="True"` on `TodosCard`/`AccountsCard`/item cards, replaced `.Take(14)` with `.Take(100)`, and replaced the horizontal `StackPanel` title row in `RenderTodosSidebar()` with a constrained `Grid` (`Auto,*`) plus `TextWrapping.Wrap` + `CharacterEllipsis` + `MaxLines = 2` + `ToolTip` so long titles/URLs wrap cleanly without pushing `×` off-screen.
    - Switched Row 1 `Grid` to `ColumnDefinitions="Auto,*"` and widened `SearchCapsule` dynamically (`Stretch` in `< 940 DIP` Dual-Pane; `360–560px` right-aligned in `>= 940 DIP` Maximized/Full-Window).
    - **Verification:** `build-linux.sh all` (`0 Error(s)` both `x64` and `arm64`, `53 MB`, zero warnings in `CalendarView`); live `HUNNICUT` (`PID 1992858`, `NO_CRASH_LOG`, `ZERO_UI_WARNINGS`, `SyncAll done: accounts=6/6, events=17, todos=18, errors=0`); screenshots `calv21b_dualpane.png` and `calv21b_max.png` confirmed wide `Search` field and cleanly wrapped/scrollable `Tasks & To Do` items with visible `×` buttons.

---

## 20. Deferred Backlog (Calup Ulterior — Prioritized)

Items explicitly deferred for dedicated discussion and follow-up:

1. ~~**Calendar Refinement & Daily Spotlight Agenda Integration**~~ — **Completed in Wave 5.4 (`2027-01-02`).**
2. ~~**Linux Media & Remote (`MPRIS2` / `PipeWire`):**~~ — **Superseded & Implemented Cross-Platform as Orbit Now Playing & Universal Remote (Phase 1: Linux, macOS, Windows — `Docs/Features/Orbit_Now_Playing_And_Universal_Remote_2027.md`, 2027-01-02).** Phase 2 (Android, iOS, watchOS, Wear OS) next.
3. **Remaining Phase 5 & Phase 6 Roadmap Items:**
   - **Phase 5 (extended local AI):** Optional in-process **`LLamaSharp`** backend (`CUDA 12` RTX 4070 / `Vulkan` AMD 350 & Adreno / CPU fallback) alongside `Ollama`.
   - **Phase 6 (packaging & desktop integration):** Automated **`.deb`** (`amd64` + `arm64`) / AppImage / Flatpak CI builds, **`wlr-layer-shell`** widget host (KDE/Hyprland/COSMIC), **GNOME Search Provider**, **CLI commands** (`daily ...`).
   - **Multi-Hardware Linux Verification:** Live testing on **Zorin OS 17** (older Intel GPU), **Zorin OS 18** (AMD 350 integrated GPU), and **Zorin OS 18 MeteorLake + NVIDIA RTX 4070**.
   - *(Minor visual note spotted during Wave 5.2 LCARS capture: hide `WeatherCodeText` `01-MET` when `Weather` card is resized to `1×1` Small so it doesn't crowd the title.)*

