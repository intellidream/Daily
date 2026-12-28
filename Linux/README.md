# Daily.Linux — Native Linux Client (Avalonia 12 + .NET 10)

Native Linux desktop client for **DayOne / Daily**, sharing the pure `.NET 10` C# core (`Models/`, `Services/`, `SQLite WAL`, `Supabase`) across **Zorin OS 17/18 (`x86_64`)** and **Ubuntu ARM64 (Lenovo Yoga Snapdragon)**.

Full architecture, live telemetry & roadmap: [`Docs/Features/Linux_Native_Avalonia_Architecture_And_Master_Plan_2026.md`](../Docs/Features/Linux_Native_Avalonia_Architecture_And_Master_Plan_2026.md)

## Build Cross-Compiled Bundles (from macOS)

```bash
./Linux/scripts/build-linux.sh all
```

Outputs:
- `Linux/dist/daily-linux-x64.tar.gz` → **Zorin OS 17 (Intel)**, **Zorin OS 18 (AMD)**, **Zorin OS (Meteor Lake + RTX 4070)**
- `Linux/dist/daily-linux-arm64.tar.gz` → **Ubuntu Latest ARM64 (Lenovo Yoga Snapdragon)**

## Run on Linux Machines

```bash
tar -xzf daily-linux-arm64.tar.gz    # or daily-linux-x64.tar.gz
cd daily-linux-arm64
./run.sh
```

> **Note on Wayland vs X11/XWayland:** `./run.sh` (X11/XWayland default) uses Ubuntu/Zorin's preinstalled **WebKitGTK** (`libwebkit2gtk-4.1-0`) and renders crisply at `2.00x` HiDPI (`58.8 FPS` Skia verified on Yoga Snapdragon). Ubuntu 24.04–26.10 dropped `libwpewebkit` from default repos, so `--wayland` is kept strictly opt-in.

### Optional Native `.deb` Package (on Ubuntu / Zorin OS)

Installing as `.deb` registers `daily.desktop`, the `daily://` / `com.intellidream.daily.desktop://` URI handlers, and enables full GNOME Shell notification banners:

```bash
./Linux/scripts/build-deb.sh arm64 ./daily-linux-arm64   # or amd64 ./daily-linux-x64
sudo apt install -y ./Linux/dist/daily-linux_0.2.0-phase1_*.deb
```

### Troubleshooting Flags
- `./run.sh --disable-dmabuf` — Force disable WebKitGTK DMABUF renderer (auto-enabled on NVIDIA + Wayland)
- `./run.sh --software` — Software GL rendering fallback for legacy GPUs
- `./run.sh --data-dir <path> --config-dir <path>` — Isolated test profile

## Phase 1 Features Included
- **Supabase Auth (Zero-Prompt):** Google PKCE (`xdg-open` + Unix IPC callback + manual URL fallback) & Email/Password persisted in `0600` XDG JSON + GNOME Keyring (`secret-tool`) mirror.
- **Persistent D-Bus (`LinuxDBusService`):** Notification banners with `desktop-entry=daily`, `UPower` battery readout, and `login1.PrepareForSleep` / `ScreenSaver.ActiveChanged` anti-egress sync pause.
- **Dual Navigation Shell:** Floating Glass Capsule (bottom dock) & Collapsible Sidebar (`Ctrl+1..0`, `Ctrl+Shift+L`, `Ctrl+Shift+V`, `Ctrl+,`, `Ctrl+R`, `Ctrl+Q`, Close-to-Tray).
- **Skins & Audio:** `Liquid Glass`, `LCARS Classic (TNG)`, `LCARS Modern (Picard)`, skin-synced window/tray/`.desktop` icons, PipeWire LCARS chirps (`pw-play`), and **Loreen Veil**.
- **Live Habits + SQLite WAL:** Real `IHabitsService` hydration (`+250 ml` / `+500 ml` / `+1 Smoke`) synced incrementally with Supabase (`SyncScope.Habits | SyncScope.Preferences`).
- **Diagnostics Suite (`Settings → Linux Diagnostics`):** OS, GPU, WebKitGTK/WPE, D-Bus, UPower, PipeWire, SQLite WAL, and UTF-8 safe clipboard report export.

## Phase 2 Hubs Included
- **Health Studio (`Ctrl+3`):** Consumer-only Supabase telemetry (scalar Trends, 8-day HR cutoff), Skia GPU `ReadinessRing`, `SleepHypnogram`, `IntradayHr`, and `WeeklyTrends`.
- **TagDoS & Notes (`Ctrl+8`):** Live `ITagdosService` Streams + Quick Notes, parsed pills preview, D-Bus reminders, and **Loreen Veil + Hold to Peek**.
- **Finances & SmartLedger (`Ctrl+6`):** Live `SmartLedgerParser` + DSL editor, Markets/Watchlist quotes, Macro indicators, and Global Economic Heatmap.
- **Weather (`Ctrl+5`):** OpenWeatherMap (15-min cache, 0 Supabase egress), city search, auto-location, `°C`/`°F`, and procedural Skia atmospheric banner.

## Phase 3 Life Studio Included
- **Cosmos Observatory (`Ctrl+9`):** Real Skia GPU planetarium powered by `AstronomyService` + `stars_mag70.bin` (15,544+ stars, 88 constellations, 219 DSOs, Sun/Moon/planets, Milky Way, Time Machine, Bortle class, Observatory Deck).
- **Poesis (`Ctrl+Shift+L`):** Live `IPoesisService` folio (poems/prose/journal, paper themes, alignment, Loreen Veil + Hold to Peek, Trash/Restore, Stardate, SkiaSharp PNG Poem Card export to `~/Pictures/PoesisCards/`).
- **News & Media Intelligence (`Ctrl+7`):** Live 3-column RSS reader with `MediaIntelligenceRegistry` bias/factuality enrichment, framing tags, Read Later bookmark, and `Open in Prism →`.
- **Prism Research Studio (`Ctrl+0`):** `65%/35%` split, up to 6 tabs (single active lazy WebKitGTK), Omnibox, Pinned Speed Dial, Vault sync, `→ TagDoS (#prism)`, `→ Poesis`, and Co-Pilot (local Ollama + offline extractive fallback).
- **Calendar (`Ctrl+4`):** Custom Avalonia Month Grid, Selected Day Agenda, and quick event CRUD backed by local SQLite.

## Phase 4 Ecosystem Continuity Included
- **Orbit Constellation & Remote (`Ctrl+Shift+O`):** Live `MPRIS2` media controls, `PipeWire`/`WirePlumber` volume & mute, `UPower` battery, `Lock Screen` & `Find My Linux`, Realtime `orbit_remote:{userId}` fleet commands, 24h **Continuity Inbox** (`orbit_drops`), and **Multi-Cam & OBS** (`127.0.0.1:19847`, Avahi `_orbit-mesh._tcp` scan, optional `v4l2loopback` bridge via `ffmpeg`).
- **Positron OAP/1 (`Ctrl+Shift+P`):** Full mission dispatch, follow-up prompts, live WebSocket output, unified git diffs, worktree Merge/Discard, HITL Approval banner, Supabase cloud fallback, and bundled Go **`positron-daemon`** with 1-click **`systemd --user`** service installation (`~/.config/systemd/user/positron-daemon.service`).
