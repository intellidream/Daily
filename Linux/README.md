# Daily.Linux — Phase 0 Technical Spike

Native Linux proof-of-concept for **DayOne / Daily** built with **`.NET 10` + `Avalonia UI 12` + `SkiaSharp` + `Avalonia.Controls.WebView` (WebKitGTK) + `Tmds.DBus.Protocol`**.

Full architecture & roadmap: [`Docs/Features/Linux_Native_Avalonia_Architecture_And_Master_Plan_2026.md`](../Docs/Features/Linux_Native_Avalonia_Architecture_And_Master_Plan_2026.md)

## Build Cross-Compiled Bundles (from macOS)

```bash
chmod +x Linux/scripts/build-spike.sh Linux/scripts/build-deb.sh
./Linux/scripts/build-spike.sh all
```

Outputs:
- `Linux/dist/daily-spike-linux-x64.tar.gz` → **Zorin OS 17 (Intel)**, **Zorin OS 18 (AMD)**, **Zorin OS (Meteor Lake + RTX 4070)**
- `Linux/dist/daily-spike-linux-arm64.tar.gz` → **Ubuntu Latest ARM64 (Lenovo Yoga Snapdragon)**

## Run on Linux Machines

Copy the matching `.tar.gz` to each machine, extract, and launch:

```bash
tar -xzf daily-spike-linux-x64.tar.gz      # or linux-arm64 on Yoga Snapdragon
cd daily-spike-linux-x64

# 1. Recommended first run (X11/XWayland default + auto NVIDIA DMABUF guard):
./run.sh

# 2. Test native Wayland backend (Avalonia.Wayland):
./run.sh --wayland

# 3. Troubleshooting flags (if WebKitGTK or legacy GPU misbehaves):
./run.sh --disable-dmabuf
./run.sh --software
./run.sh --x11
```

### Optional Runtime Packages for Tab 3 (Prism WebView)

If Tab 3 reports WebKitGTK missing (default `./run.sh` X11/XWayland mode):

```bash
sudo apt update && sudo apt install -y libwebkit2gtk-4.1-0
```

If testing **Native Wayland (`./run.sh --wayland`)**, Avalonia's Wayland WebView requires **WPE WebKit** instead of GTK reparenting:

```bash
sudo apt update && sudo apt install -y libwpewebkit-2.0-1 libwpebackend-fdo-1.0-1
```

*(Zorin 17, Zorin 18, and Ubuntu ARM64 include WebKitGTK 4.1 or offer both packages in default repos.)*

### Optional `.deb` Build (on Ubuntu / Zorin OS)

```bash
./Linux/scripts/build-deb.sh amd64 ./daily-spike-linux-x64
# or on Yoga Snapdragon ARM64:
./Linux/scripts/build-deb.sh arm64 ./daily-spike-linux-arm64
```

## What to Test & Report Back

1. **Tab 1 (`Diagnostics & D-Bus`):** Click **Send Test Notification**, then **Copy Markdown Report** and paste it back.
2. **Tab 2 (`Cosmos Skia GPU`):** Drag the sky dome, switch to `3,000 Stars`, note FPS (especially Zorin 17 Intel vs Zorin 18 AMD vs RTX 4070 vs Yoga Snapdragon).
3. **Tab 3 (`Prism WebKitGTK`):** Click **Mount WebView**, test `Example`, `Medium`, `Substack`, and `GPU / WebGL Check`.
4. **Tab 4 (`Skins, Fonts & Scaling`):** Toggle **Liquid Glass / LCARS TNG / LCARS Picard**, verify Tray icon updates, test **Loreen Veil + Hold to Peek**, and check `RenderScaling` on fractional scaling displays.
