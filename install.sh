#!/bin/sh
# Installs the latest Marstek Monitor on macOS (Intel) without the Gatekeeper warning:
# a file downloaded by curl is not quarantined.
#   curl -fsSL https://raw.githubusercontent.com/kholodniakruslan/marstek-monitor/main/install.sh | sh
set -e
URL="https://github.com/kholodniakruslan/marstek-monitor/releases/latest/download/MarstekMonitor-osx-x64.zip"
DEST="/Applications"
[ -w "$DEST" ] || { DEST="$HOME/Applications"; mkdir -p "$DEST"; }
TMP="$(mktemp -d)"; trap 'rm -rf "$TMP"' EXIT
echo "Завантаження Marstek Monitor..."
curl -fsSL "$URL" -o "$TMP/app.zip"
pkill -x MarstekMonitor 2>/dev/null || true
rm -rf "$DEST/Marstek Monitor.app"
ditto -x -k "$TMP/app.zip" "$DEST"
xattr -dr com.apple.quarantine "$DEST/Marstek Monitor.app" 2>/dev/null || true
echo "Встановлено в $DEST. Запускаю."
open "$DEST/Marstek Monitor.app"
