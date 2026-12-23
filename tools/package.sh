#!/usr/bin/env bash
# Usage: tools/package.sh macos | windows
# macos   -> build/macos/Marstek Monitor.app   (self-contained, unsigned, ad-hoc signed for local use)
# windows -> build/windows/MarstekMonitor-win-x64.zip (self-contained, unsigned; not yet verified on Windows)
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
APP_PROJECT="$ROOT/src/Marstek.Monitor.App/Marstek.Monitor.App.csproj"
VERSION="0.1.0"
TARGET="${1:-macos}"

case "$TARGET" in
  macos)
    OUT="$ROOT/build/macos"
    APP="$OUT/Marstek Monitor.app"
    rm -rf "$OUT" && mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"
    dotnet publish "$APP_PROJECT" -c Release -r osx-x64 --self-contained true -o "$OUT/publish" -p:DebugType=None -p:DebugSymbols=false
    cp -R "$OUT/publish/." "$APP/Contents/MacOS/"
    python3 -I "$ROOT/tools/make-icon.py" "$OUT/icon-1024.png"
    ICONSET="$OUT/AppIcon.iconset"; mkdir -p "$ICONSET"
    for s in 16 32 128 256 512; do
      sips -z $s $s "$OUT/icon-1024.png" --out "$ICONSET/icon_${s}x${s}.png" >/dev/null
      sips -z $((s*2)) $((s*2)) "$OUT/icon-1024.png" --out "$ICONSET/icon_${s}x${s}@2x.png" >/dev/null
    done
    iconutil -c icns "$ICONSET" -o "$APP/Contents/Resources/AppIcon.icns"
    cat > "$APP/Contents/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
<key>CFBundleName</key><string>Marstek Monitor</string>
<key>CFBundleDisplayName</key><string>Marstek Monitor</string>
<key>CFBundleIdentifier</key><string>local.marstek.monitor</string>
<key>CFBundleExecutable</key><string>MarstekMonitor</string>
<key>CFBundleIconFile</key><string>AppIcon</string>
<key>CFBundlePackageType</key><string>APPL</string>
<key>CFBundleShortVersionString</key><string>$VERSION</string>
<key>CFBundleVersion</key><string>$VERSION</string>
<key>LSMinimumSystemVersion</key><string>12.0</string>
<key>LSUIElement</key><true/>
<key>NSHighResolutionCapable</key><true/>
<key>NSLocalNetworkUsageDescription</key><string>Marstek Monitor reads the status of your battery station on the local network. It never changes anything on the station.</string>
</dict></plist>
PLIST
    chmod +x "$APP/Contents/MacOS/MarstekMonitor"
    codesign --force --deep --sign - "$APP" >/dev/null 2>&1 || echo "ad-hoc signing skipped"
    echo "Built: $APP"
    ;;
  windows)
    OUT="$ROOT/build/windows"
    rm -rf "$OUT" && mkdir -p "$OUT"
    dotnet publish "$APP_PROJECT" -c Release -r win-x64 --self-contained true -o "$OUT/publish" -p:DebugType=None -p:DebugSymbols=false
    (cd "$OUT/publish" && zip -qr "../MarstekMonitor-win-x64.zip" .)
    echo "Built: $OUT/MarstekMonitor-win-x64.zip"
    ;;
  *) echo "usage: $0 macos|windows" >&2; exit 2 ;;
esac
