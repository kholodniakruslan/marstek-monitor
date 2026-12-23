#!/usr/bin/env bash
# Builds "Marstek Monitor.app" (self-contained, Intel) and signs it.
# Usage: tools/build-mac-app.sh <version> <output-dir> [bundle-id]
# Signing: SIGN_IDENTITY (certificate name or SHA-1, default "-" = ad hoc) and SIGN_KEYCHAIN (optional keychain path).
# A stable certificate keeps the macOS Local Network permission across updates; an ad hoc signature changes with every build.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
VERSION="${1:?version}"; OUT="${2:?output dir}"; BUNDLE_ID="${3:-app.marstekmonitor.desktop}"
RID="${MAC_RID:-osx-x64}"
APP="$OUT/Marstek Monitor.app"
rm -rf "$OUT" && mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"

dotnet publish "$ROOT/src/Marstek.Monitor.App/Marstek.Monitor.App.csproj" -c Release -r "$RID" --self-contained true \
  -o "$OUT/publish" -p:Version="$VERSION" -p:DebugType=None -p:DebugSymbols=false
cp -R "$OUT/publish/." "$APP/Contents/MacOS/"
chmod +x "$APP/Contents/MacOS/MarstekMonitor"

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
<key>CFBundleIdentifier</key><string>$BUNDLE_ID</string>
<key>CFBundleExecutable</key><string>MarstekMonitor</string>
<key>CFBundleIconFile</key><string>AppIcon</string>
<key>CFBundlePackageType</key><string>APPL</string>
<key>CFBundleShortVersionString</key><string>$VERSION</string>
<key>CFBundleVersion</key><string>$VERSION</string>
<key>LSMinimumSystemVersion</key><string>12.0</string>
<key>LSUIElement</key><true/>
<key>NSHighResolutionCapable</key><true/>
<key>NSBonjourServices</key><array><string>_marstek-monitor._tcp</string></array>
<key>NSLocalNetworkUsageDescription</key><string>Marstek Monitor reads the status of your battery station on the local network. It never changes anything on the station.</string>
</dict></plist>
PLIST

SIGN_ARGS=(--force --deep --sign "${SIGN_IDENTITY:--}")
[[ -n "${SIGN_KEYCHAIN:-}" ]] && SIGN_ARGS+=(--keychain "$SIGN_KEYCHAIN")
codesign "${SIGN_ARGS[@]}" "$APP"
codesign -dv "$APP" 2>&1 | grep -E "Identifier|Authority|Signature|TeamIdentifier" || true
echo "Built: $APP"

# DIST_DIR: also make the release files. The zip is what the in-app updater downloads, the dmg is what people install from.
if [[ -n "${DIST_DIR:-}" ]]; then
  mkdir -p "$DIST_DIR"
  ditto -c -k --sequesterRsrc --keepParent "$APP" "$DIST_DIR/MarstekMonitor-osx-x64.zip"
  STAGE="$OUT/dmg"; rm -rf "$STAGE"; mkdir -p "$STAGE"
  ditto "$APP" "$STAGE/Marstek Monitor.app"
  ln -s /Applications "$STAGE/Applications"
  hdiutil create -volname "Marstek Monitor" -srcfolder "$STAGE" -ov -format UDZO "$DIST_DIR/MarstekMonitor-osx-x64.dmg" >/dev/null
  echo "Release files: $DIST_DIR"
fi
