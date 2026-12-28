#!/usr/bin/env bash
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/../.." && pwd)"
PROJECT="$REPO_ROOT/Linux/Daily.Linux/Daily.Linux.csproj"
DIST_ROOT="$REPO_ROOT/Linux/dist"
TARGET="${1:-all}"

mkdir -p "$DIST_ROOT"

publish_arch() {
  local rid="$1"
  local label="$2"
  local out_dir="$DIST_ROOT/daily-$rid"
  local archive="$DIST_ROOT/daily-$rid.tar.gz"

  echo "==> Publishing Daily.Linux (Phase 1) for $label ($rid)..."
  rm -rf "$out_dir" "$archive"

  dotnet publish "$PROJECT" \
    -c Release \
    -r "$rid" \
    --self-contained true \
    -p:PublishSingleFile=false \
    -p:DebugType=none \
    -o "$out_dir"

  cat > "$out_dir/run.sh" <<'EOF'
#!/usr/bin/env bash
set -euo pipefail
DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"

if command -v ldconfig >/dev/null 2>&1; then
  if ! ldconfig -p 2>/dev/null | grep -qiE "libwebkit2gtk-4\.1|libwebkitgtk-6\.0"; then
    echo "[Daily.Linux] Note: WebKitGTK runtime was not found via ldconfig."
    echo "  Prism WebView needs: sudo apt update && sudo apt install -y libwebkit2gtk-4.1-0"
    echo ""
  fi
fi

chmod +x "$DIR/Daily.Linux" 2>/dev/null || true
exec "$DIR/Daily.Linux" "$@"
EOF
  chmod +x "$out_dir/run.sh"

  cp "$REPO_ROOT/WinUI/Daily.WinUI/Assets/OrbitIcon-256.png" "$out_dir/daily-icon.png"

  echo "==> Archiving $archive..."
  tar -czf "$archive" -C "$DIST_ROOT" "daily-$rid"
  ls -lh "$archive"
}

case "$TARGET" in
  x64)   publish_arch "linux-x64" "Zorin OS / Ubuntu x86_64" ;;
  arm64) publish_arch "linux-arm64" "Ubuntu ARM64 (Yoga Snapdragon)" ;;
  all)
    publish_arch "linux-x64" "Zorin OS / Ubuntu x86_64"
    publish_arch "linux-arm64" "Ubuntu ARM64 (Yoga Snapdragon)"
    ;;
  *)
    echo "Usage: $0 [x64|arm64|all]" >&2
    exit 1
    ;;
esac

echo "==> Done! Outputs in $DIST_ROOT"
