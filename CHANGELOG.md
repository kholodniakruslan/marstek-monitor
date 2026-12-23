# Changelog

## 0.1.2

Fix: a downloaded update was not installed automatically while the app ran in the background (the window state was read from the wrong thread). It was installed at the next start.

New: when macOS blocks access to the local network, the warning has a button that opens the right System Settings page.

## 0.1.1

Small release that verifies the automatic update path end to end.

- The update check is exercised on a real installed copy (macOS Intel).

## 0.1.0

First public release.

- Live charge, load, time left and temperature of a Marstek Venus E 3.0 over the local Open API (read only).
- Menu bar item on macOS, tray icon on Windows; the window opens on click.
- History charts (day, week, month) stored locally.
- Alerts for low charge and lost connection; the station is found automatically and again after an IP change.
- Languages: English, Ukrainian, Russian.
- Installers for macOS (Intel and Apple Silicon) and Windows with automatic updates (can be turned off in Settings).
- Status: macOS Intel verified on a real station. macOS Apple Silicon and Windows are built and smoke tested in CI only.
