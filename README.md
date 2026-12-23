# Marstek Monitor

Desktop monitor for the **Marstek Venus E 3.0** home battery: charge, load, time left, temperature and history. It lives in the macOS menu bar (Windows: tray icon), shows the charge next to the clock and opens a window on click.

> Unofficial. Not affiliated with, endorsed by or supported by Marstek. The app only **reads** from your station and never sends control commands.

## Download

Download the installer for your system:

| System | Download |
|---|---|
| macOS, Apple Silicon (M1 and newer) | [MarstekMonitor-osx-arm64-Setup.pkg](https://github.com/kholodniakruslan/marstek-monitor/releases/latest/download/MarstekMonitor-osx-arm64-Setup.pkg) |
| macOS, Intel | [MarstekMonitor-osx-x64-Setup.pkg](https://github.com/kholodniakruslan/marstek-monitor/releases/latest/download/MarstekMonitor-osx-x64-Setup.pkg) |
| Windows 10 and 11, 64 bit | [MarstekMonitor-win-Setup.exe](https://github.com/kholodniakruslan/marstek-monitor/releases/latest/download/MarstekMonitor-win-Setup.exe) |

The links always point to the newest release. All files and release notes: [Releases](https://github.com/kholodniakruslan/marstek-monitor/releases/latest).

The installers are **not code signed** (no paid Apple or Microsoft certificate), so the system warns you on first launch:

- **macOS:** open the `.pkg` with right click, then **Open**. Or: System Settings, Privacy & Security, scroll down, **Open Anyway**. If macOS says the app is damaged: `xattr -dr com.apple.quarantine "/Applications/Marstek Monitor.app"`.
- **Windows:** SmartScreen shows "Windows protected your PC": click **More info**, then **Run anyway**.

On macOS, allow **Local Network** access when asked (System Settings, Privacy & Security, Local Network). Without it macOS silently blocks the app from reaching the station and it looks like "station not found". After an automatic update macOS may ask again.

## Set up the station

1. In the Marstek app enable the **Open API** (local API) of the station. The station must be on the same Wi-Fi network as your computer.
2. Start Marstek Monitor. It finds the station by itself. If it cannot, enter the IP address in Settings.

## What you get

- Charge ring with colour from red (low) to green (full), load and charging power, time left, temperature.
- Charts for the day, week and month, stored only on your computer.
- Notifications: low charge, lost connection.
- "Station not found" with a cross in the menu bar when the station is switched off.
- English, Ukrainian and Russian (follows the system language).

## Updates

The app checks GitHub for new releases and installs them automatically. Turn this off in Settings, Updates; you can still press **Check for updates**.

## Privacy

No telemetry, no account. The app talks to your station on the local network and to GitHub (to look for updates). History stays in a local database:
macOS `~/Library/Application Support/MarstekMonitor/`, Windows `%LOCALAPPDATA%\MarstekMonitorData\`.

## Status

- Verified on real hardware: macOS Intel with a Venus E 3.0 (firmware 151), discharging.
- Charging was not observed yet; the charging power is an estimate from the energy trend.
- macOS Apple Silicon and Windows builds are produced and smoke tested by GitHub Actions only.

## Build from source

Requires the .NET 10 SDK.

```
dotnet test tests/Marstek.Monitor.Tests
dotnet run --project src/Marstek.Monitor.App
dotnet run --project src/Marstek.Monitor.App -- --console --ip=192.168.1.50 --cycles=5   # terminal read-out
```

Releases are built by `.github/workflows/release.yml` when a tag `vX.Y.Z` is pushed.

## Licence

MIT, see [LICENSE](LICENSE). Third-party packages: [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
