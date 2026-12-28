#!/usr/bin/env bash
set -euo pipefail

# Build a native .deb package on Ubuntu / Zorin OS from an extracted daily-linux-<arch> folder.
# Usage: ./build-deb.sh [amd64|arm64] [source_dir]

if ! command -v dpkg-deb >/dev/null 2>&1; then
  echo "Error: dpkg-deb not found. Run this script on Ubuntu or Zorin OS." >&2
  exit 1
fi

ARCH="${1:-$(dpkg --print-architecture)}"
case "$ARCH" in
  amd64|x64) DEB_ARCH="amd64"; RID="linux-x64" ;;
  arm64|aarch64) DEB_ARCH="arm64"; RID="linux-arm64" ;;
  *) echo "Unsupported arch: $ARCH (use amd64 or arm64)" >&2; exit 1 ;;
esac

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
SRC_DIR="${2:-$SCRIPT_DIR/../dist/daily-$RID}"
VERSION="0.4.0-phase4"
STAGE="$(mktemp -d)"
OUT_DEB="$SCRIPT_DIR/../dist/daily-linux_${VERSION}_${DEB_ARCH}.deb"

trap 'rm -rf "$STAGE"' EXIT

if [[ ! -f "$SRC_DIR/Daily.Linux" ]]; then
  echo "Error: $SRC_DIR/Daily.Linux not found. Extract the tar.gz or run build-linux.sh first." >&2
  exit 1
fi

mkdir -p "$STAGE/DEBIAN"
mkdir -p "$STAGE/opt/daily-linux"
mkdir -p "$STAGE/usr/local/bin"
mkdir -p "$STAGE/usr/share/applications"
mkdir -p "$STAGE/usr/share/icons/hicolor/256x256/apps"
mkdir -p "$(dirname "$OUT_DEB")"

cp -a "$SRC_DIR/." "$STAGE/opt/daily-linux/"
chmod +x "$STAGE/opt/daily-linux/Daily.Linux" "$STAGE/opt/daily-linux/run.sh"
if [[ -f "$STAGE/opt/daily-linux/positron-daemon" ]]; then
  chmod +x "$STAGE/opt/daily-linux/positron-daemon"
fi

ln -s "/opt/daily-linux/run.sh" "$STAGE/usr/local/bin/daily"
if [[ -f "$SRC_DIR/daily-icon.png" ]]; then
  cp "$SRC_DIR/daily-icon.png" "$STAGE/usr/share/icons/hicolor/256x256/apps/daily.png"
fi

cat > "$STAGE/usr/share/applications/daily.desktop" <<EOF
[Desktop Entry]
Type=Application
Name=DayOne Daily
Comment=DayOne Daily Personal OS & Life Studio
Exec=/opt/daily-linux/run.sh %U
Icon=/usr/share/icons/hicolor/256x256/apps/daily.png
Terminal=false
Categories=Utility;Productivity;
StartupWMClass=daily
MimeType=x-scheme-handler/com.intellidream.daily.desktop;x-scheme-handler/daily;
EOF

cat > "$STAGE/DEBIAN/control" <<EOF
Package: daily-linux
Version: ${VERSION}
Section: utils
Priority: optional
Architecture: ${DEB_ARCH}
Maintainer: Intellidream <dev@intellidream.com>
Depends: libc6, libfontconfig1, libice6, libsm6, libstdc++6, libx11-6, libxi6
Recommends: libwebkit2gtk-4.1-0, libsecret-tools, libnotify4, pipewire-bin, wl-clipboard, xclip
Suggests: avahi-utils, ffmpeg, v4l2loopback-dkms, playerctl
Description: DayOne Daily Linux Native (Avalonia 12 + .NET 10)
 Native Linux desktop client for Zorin OS and Ubuntu ARM64 with shared C# core,
 SQLite WAL, Supabase sync, Liquid Glass & LCARS skins, Loreen Veil, and D-Bus integration.
EOF

dpkg-deb --build --root-owner-group "$STAGE" "$OUT_DEB"
echo "Built: $OUT_DEB"
echo "Install with: sudo apt install -y \"$OUT_DEB\""
