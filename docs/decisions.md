# Decisions and evidence (Phase 0 onwards)

Dates are 23.12.2026 unless stated.

## Avalonia 12.2.2
Chosen by the owner. ScottPlot.Avalonia 5.1.59 needs Avalonia 12. The macOS tray bug reported for 12.0.3 and 12.1.3 did not appear on 12.2.2: a tray icon shows when it is attached with `TrayIcon.SetIcons(app, ...)`. Created in `OnFrameworkInitializationCompleted` without `SetIcons`, the icon did not show on this machine.

## Menu bar text: native NSStatusItem (option B)
Option A (text rendered into the tray icon image) failed AC12. On macOS Avalonia's `TrayIcon` squeezes any image into a square slot and clips it, at render scales 1, 2 and 3 (screenshots of the menu bar, 23.12.2026). Option B: `src/Marstek.Monitor.App/Platform/MacStatusItem.cs` creates its own `NSStatusItem` through the Objective-C runtime. It gives native text, an SF Symbol battery glyph that follows light and dark menu bars, and a menu. A primary click raises an event (opens the window), a secondary click or control-click pops the menu up. On Windows the Avalonia `TrayIcon` is used (percent in the icon, details in the tooltip), not yet run on Windows.

## No widget, no mini window
A floating mini window was built, then removed on the owner's request. The menu bar item and tray icon are the always-visible part. At start the window stays hidden once a station is configured.

## Data source
Local Open API, JSON-RPC over UDP, port 30000. Units from the community mirror of the spec: W, Wh, degrees C. The spec does not define signs, so charging is detected from the trend of remaining energy, not from a power sign (Calibration C2 pending). The Venus E 3.0 does not return `bat_power`.

## Time left
Exponential moving average of the load over 5 minutes, usable energy = remaining energy minus the reserve (default 0%). Shown in the main window, the menu bar text and the menu. Hidden at 5 W load or less ("No load").

## Language
English, Ukrainian, Russian. Default follows the system language when supported, otherwise English (`Loc.Resolve`, tested).

## Not verified
- Windows: build only.
- Notifications: written, never fired in a real alert.
- Charging: never observed.
- Week and month charts: only minutes of history so far.

## No history chart (24.12.2026)
The chart was removed on the owner's request: the app stays small and light. ScottPlot is no longer a dependency. The sample store still records history in SQLite; nothing displays it.

## Signed power values (24.12.2026)
The station reported `offgrid_power` 65526 while charging: a signed 16-bit -10 sent as unsigned. `SnapshotParser.Power` reads values above 32767 back as negative; the load tile never shows a negative number. Charging is still detected from the energy trend; once it says charging, a clearly negative grid power (below -5 W) is shown as the charge power. ASSUMPTION: this sign is not yet confirmed on a real charge; check the `ES.GetStatus` fields during the next charge.
