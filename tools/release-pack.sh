#!/usr/bin/env bash
# Builds one Velopack release target.
# Usage: tools/release-pack.sh <osx-x64|osx-arm64|win> <version> <output-dir>
# Needs: dotnet SDK, the vpk tool at the same version as the Velopack package (dotnet tool install -g vpk --version 1.2.161).
# macOS targets must run on macOS. The result in <output-dir> is the Velopack release folder of that channel.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
TARGET="${1:?target: osx-x64 | osx-arm64 | win}"
VERSION="${2:?version, for example 0.1.0}"
OUT="${3:?output directory}"
APP_PROJECT="$ROOT/src/Marstek.Monitor.App/Marstek.Monitor.App.csproj"
PUBLISH="$OUT/../publish-$TARGET"
export PATH="$PATH:$HOME/.dotnet/tools"

[[ "$VERSION" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]] || { echo "version must be MAJOR.MINOR.PATCH, got '$VERSION'" >&2; exit 2; }
rm -rf "$PUBLISH" && mkdir -p "$OUT"

case "$TARGET" in
  osx-x64|osx-arm64) RID="$TARGET"; CHANNEL="$TARGET" ;;
  win)               RID="win-x64"; CHANNEL="win" ;;
  *) echo "unknown target $TARGET" >&2; exit 2 ;;
esac

dotnet publish "$APP_PROJECT" -c Release -r "$RID" --self-contained true -o "$PUBLISH" \
  -p:Version="$VERSION" -p:DebugType=None -p:DebugSymbols=false

if [[ "$TARGET" == win ]]; then
  vpk "[win]" pack --packId MarstekMonitor --packTitle "Marstek Monitor" --packVersion "$VERSION" \
    --packDir "$PUBLISH" --mainExe MarstekMonitor.exe --channel "$CHANNEL" --outputDir "$OUT"
  exit 0
fi

# macOS: icon and a custom Info.plist (menu bar only app, Local Network usage text)
ASSETS="$OUT/../assets-$TARGET"; rm -rf "$ASSETS"; mkdir -p "$ASSETS/AppIcon.iconset"
python3 -I "$ROOT/tools/make-icon.py" "$ASSETS/icon-1024.png"
for s in 16 32 128 256 512; do
  sips -z $s $s "$ASSETS/icon-1024.png" --out "$ASSETS/AppIcon.iconset/icon_${s}x${s}.png" >/dev/null
  sips -z $((s*2)) $((s*2)) "$ASSETS/icon-1024.png" --out "$ASSETS/AppIcon.iconset/icon_${s}x${s}@2x.png" >/dev/null
done
iconutil -c icns "$ASSETS/AppIcon.iconset" -o "$ASSETS/AppIcon.icns"
cat > "$ASSETS/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
<key>CFBundleName</key><string>Marstek Monitor</string>
<key>CFBundleDisplayName</key><string>Marstek Monitor</string>
<key>CFBundleIdentifier</key><string>app.marstekmonitor.desktop</string>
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

# Apple Silicon refuses unsigned native code: with no certificate the bundle is signed ad hoc (identity "-").
# A Developer ID certificate in MACOS_SIGN_IDENTITY replaces it (notarization is then a separate step, see the plan).
SIGN_IDENTITY="${MACOS_SIGN_IDENTITY:--}"

vpk "[osx]" pack --packId MarstekMonitor --packTitle "Marstek Monitor" --packVersion "$VERSION" \
  --packDir "$PUBLISH" --mainExe MarstekMonitor --icon "$ASSETS/AppIcon.icns" --plist "$ASSETS/Info.plist" \
  --channel "$CHANNEL" --runtime "$RID" --outputDir "$OUT" --signAppIdentity "$SIGN_IDENTITY"
