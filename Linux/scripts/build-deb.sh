#!/usr/bin/env bash
set -euo pipefail

# Build a native .deb package on Ubuntu / Zorin OS from an extracted daily-spike-linux-<arch> folder.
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
SRC_DIR="${2:-$SCRIPT_DIR/../dist/daily-spike-$RID}"
VERSION="0.1.0-spike"
STAGE="$(mktemp -d)"
OUT_DEB="$SCRIPT_DIR/../dist/daily-linux-spike_${VERSION}_${DEB_ARCH}.deb"

trap 'rm -rf "$STAGE"' EXIT

if [[ ! -f "$SRC_DIR/Daily.Linux" ]]; then
  echo "Error: $SRC_DIR/Daily.Linux not found. Extract the tar.gz or run build-spike.sh first." >&2
  exit 1
fi

mkdir -p "$STAGE/DEBIAN"
mkdir -p "$STAGE/opt/daily-linux-spike"
mkdir -p "$STAGE/usr/local/bin"
mkdir -p "$STAGE/usr/share/applications"
mkdir -p "$STAGE/usr/share/icons/hicolor/256x256/apps"
mkdir -p "$(dirname "$OUT_DEB")"

cp -a "$SRC_DIR/." "$STAGE/opt/daily-linux-spike/"
chmod +x "$STAGE/opt/daily-linux-spike/Daily.Linux" "$STAGE/opt/daily-linux-spike/run.sh"

ln -s "/opt/daily-linux-spike/run.sh" "$STAGE/usr/local/bin/daily-spike"
if [[ -f "$SRC_DIR/daily-icon.png" ]]; then
  cp "$SRC_DIR/daily-icon.png" "$STAGE/usr/share/icons/hicolor/256x256/apps/daily-linux-spike.png"
fi

cat > "$STAGE/usr/share/applications/daily-linux-spike.desktop" <<EOF
[Desktop Entry]
Type=Application
Name=DayOne Daily (Linux Spike)
Comment=Phase 0 Technical Spike — Avalonia 12 + .NET 10
Exec=/opt/daily-linux-spike/run.sh %U
Icon=daily-linux-spike
Terminal=false
Categories=Utility;Productivity;
MimeType=x-scheme-handler/daily;
EOF

cat > "$STAGE/DEBIAN/control" <<EOF
Package: daily-linux-spike
Version: ${VERSION}
Section: utils
Priority: optional
Architecture: ${DEB_ARCH}
Maintainer: Intellidream <dev@intellidream.com>
Depends: libc6, libfontconfig1, libice6, libsm6, libstdc++6, libx11-6, libxi6
Recommends: libwebkit2gtk-4.1-0, libsecret-1-0, libnotify4
Description: DayOne Daily Linux Native Phase 0 Technical Spike (Avalonia 12)
 Diagnostic and rendering proof-of-concept for Zorin OS and Ubuntu ARM64.
EOF

dpkg-deb --build --root-owner-group "$STAGE" "$OUT_DEB"
echo "Built: $OUT_DEB"
echo "Install with: sudo apt install -y \"$OUT_DEB\""
