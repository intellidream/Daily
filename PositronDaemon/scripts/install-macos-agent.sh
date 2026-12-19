#!/usr/bin/env bash
set -euo pipefail

# Installs and starts `positron-daemon` as a persistent macOS LaunchAgent
# (RunAtLoad + KeepAlive) under the current user session.
# Usage:
#   ./PositronDaemon/scripts/install-macos-agent.sh           # Install & start daemon
#   ./PositronDaemon/scripts/install-macos-agent.sh --pair    # Also open daily://positron/pair?... in Orbit

PAIR=false
if [[ "${1:-}" == "--pair" ]]; then
  PAIR=true
fi

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
DAEMON_DIR="$(cd "$SCRIPT_DIR/.." && pwd)"
REPO_ROOT="$(cd "$DAEMON_DIR/.." && pwd)"

INSTALL_DIR="$HOME/Library/Application Support/OrbitPositron"
DATA_DIR="$HOME/.local/share/orbit-positron"
CONFIG_DIR="$HOME/.config/orbit-positron"
CONFIG_PATH="$CONFIG_DIR/config.yaml"
BIN_SRC="$DAEMON_DIR/bin/positron-daemon"
BIN_DST="$INSTALL_DIR/positron-daemon"
TEMPLATE="$SCRIPT_DIR/com.intellidream.orbit.positron.plist.template"
PLIST_PATH="$HOME/Library/LaunchAgents/com.intellidream.orbit.positron.plist"
LABEL="com.intellidream.orbit.positron"
UID_NUM="$(id -u)"

mkdir -p "$INSTALL_DIR" "$DATA_DIR" "$CONFIG_DIR" "$HOME/Library/LaunchAgents"

# Build binary if missing
if [[ ! -x "$BIN_SRC" ]]; then
  echo "[Positron] Building positron-daemon..."
  export PATH="/opt/homebrew/bin:/usr/local/bin:$PATH"
  (cd "$DAEMON_DIR" && make build)
fi

# Install binary atomically
cp "$BIN_SRC" "$BIN_DST.tmp"
chmod 755 "$BIN_DST.tmp"
mv "$BIN_DST.tmp" "$BIN_DST"
echo "[Positron] Installed binary -> $BIN_DST"

# Initialize config once (cwd = REPO_ROOT so `daily` is allowlisted automatically)
if [[ ! -f "$CONFIG_PATH" ]]; then
  echo "[Positron] Initializing config at $CONFIG_PATH (allowlisting $REPO_ROOT)..."
  (cd "$REPO_ROOT" && "$BIN_DST" --init-config --config "$CONFIG_PATH")
else
  echo "[Positron] Keeping existing config at $CONFIG_PATH"
fi

# Render LaunchAgent plist from template
python3 - "$TEMPLATE" "$PLIST_PATH" "$BIN_DST" "$CONFIG_PATH" "$HOME" <<'PY'
import sys
tpl_path, out_path, bin_dst, cfg_path, home = sys.argv[1:]
with open(tpl_path, "r", encoding="utf-8") as f:
    text = f.read()
text = (
    text.replace("__BINARY_PATH__", bin_dst)
        .replace("__CONFIG_PATH__", cfg_path)
        .replace("__HOME__", home)
)
with open(out_path, "w", encoding="utf-8") as f:
    f.write(text)
PY
chmod 644 "$PLIST_PATH"
echo "[Positron] Wrote LaunchAgent -> $PLIST_PATH"

# Reload & start cleanly under launchd (handles async bootout gracefully)
if launchctl print "gui/$UID_NUM/$LABEL" >/dev/null 2>&1; then
  launchctl bootout "gui/$UID_NUM/$LABEL" >/dev/null 2>&1 || true
  for _ in $(seq 1 20); do
    if ! launchctl print "gui/$UID_NUM/$LABEL" >/dev/null 2>&1; then
      break
    fi
    sleep 0.1
  done
fi
launchctl bootstrap "gui/$UID_NUM" "$PLIST_PATH"
launchctl kickstart -k "gui/$UID_NUM/$LABEL"

# Wait for health check
HEALTHY=false
for _ in $(seq 1 25); do
  if curl -fsS "http://127.0.0.1:19850/v1/health" >/dev/null 2>&1; then
    HEALTHY=true
    break
  fi
  sleep 0.2
done

if [[ "$HEALTHY" != "true" ]]; then
  echo "[Positron] ERROR: Daemon did not respond on http://127.0.0.1:19850/v1/health" >&2
  echo "[Positron] Check log: $DATA_DIR/daemon.err.log" >&2
  exit 1
fi

echo "[Positron] Daemon healthy on http://127.0.0.1:19850"

# Optionally trigger zero-copy deep-link pairing into macOS Daily.app WITHOUT printing auth_token!
if [[ "$PAIR" == "true" ]]; then
  python3 - "$CONFIG_PATH" <<'PY'
import re, subprocess, sys, urllib.parse
cfg_path = sys.argv[1]
token = ""
listen = "127.0.0.1:19850"
with open(cfg_path, "r", encoding="utf-8") as f:
    for line in f:
        m = re.match(r'^\s*auth_token:\s*["\']?([^"\'\s]+)["\']?\s*$', line)
        if m:
            token = m.group(1)
        m2 = re.match(r'^\s*listen_addr:\s*["\']?([^"\'\s]+)["\']?\s*$', line)
        if m2:
            listen = m2.group(1)
if not token:
    print("[Positron] Could not find auth_token in config.yaml", file=sys.stderr)
    sys.exit(1)
base_url = f"http://{listen}"
pair_uri = "daily://positron/pair?" + urllib.parse.urlencode({"url": base_url, "token": token})
subprocess.run(["open", pair_uri], check=True)
print("[Positron] Dispatched daily://positron/pair deep-link to Orbit Daily (token redacted).")
PY
fi
