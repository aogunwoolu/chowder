<img src="docs/icon.png" width="72" alt="Chowder icon, a white scallop shell on a black tile">

# Chowder

Clamshell mode for Windows laptops, the way a MacBook does it. (Clamshell, clam chowder.)

Close the lid while a monitor is plugged in and the laptop keeps running on the monitor. Unplug the last monitor, or close the lid with nothing connected, and it goes to sleep a few seconds later.

Windows can only do half of this on its own. Its "When I close the lid" setting is either *Sleep*, which ends your session when you shut the lid at your desk, or *Do nothing*, which leaves the laptop running in your bag. Chowder sets it to *Do nothing* and makes the sleep decision itself, based on whether anything is still connected.

<img src="docs/screenshot.png" width="760" alt="Chowder's window: settings on the left, a black-and-white 3D laptop on a dotted canvas on the right, shown closed">

## What it does

- Keeps the laptop awake with the lid closed while at least one external display is active.
- Sleeps it once the lid is closed and no external display is left, after a short delay (5 s to 1 min, default 10 s). The delay gives you time to close the lid and then plug in the dock.
- Optionally does the same on battery. With **Allow on battery** off, closing the lid on battery sleeps the laptop as usual.
- Shows a 3D laptop that opens and closes with your real lid. Drag to turn it, scroll to zoom, double-click to reset, right-click to switch clamshell mode on or off.
- Lives in the tray. The shell icon is solid when clamshell mode is on and dimmed when it's paused. Clicking it opens a small menu in the same style: a mini laptop, the current state, the on/off switch, and Open and Quit. Double-click opens the full window.
- Keeps a short history of what happened and a full log at `%APPDATA%\Chowder\chowder.log`.

When you quit Chowder it sets the lid action back to *Sleep*, so the laptop never ends up in a state where closing the lid does nothing and nobody is watching.

## Light on resources

The 3D laptop is not a 3D engine. It's 16 corner points and a few dozen lines that are rotated and projected with plain vector maths, then painted back to front. It only redraws while you're dragging it or while the lid is moving; at rest it costs nothing. The dot grid is a single tiled brush.

Measured on a 2019 ultrabook (i7-1065G7):

| | CPU | Memory |
|---|---|---|
| In the tray | about 0.05% of one core | about 23 MB |
| Window open, idle | below measurement (under 15 ms per 20 s) | about 135 MB |

Closing the window releases it entirely; Chowder keeps running in the tray.

## How it works

- **Lid:** registers for `GUID_LIDSWITCH_STATE_CHANGE` power notifications on a hidden window.
- **Displays:** reads the active display paths with `QueryDisplayConfig` and treats anything that isn't the internal panel as external. DisplayLink docks count.
- **Sleep:** calls `SetSuspendState` when the lid has been closed with no external display for the chosen delay.
- **Lid action:** writes the "Lid close action" power setting with `powercfg` (no admin rights needed).
- **Startup:** adds itself to `HKCU\...\Run` when **Start with Windows** is on.

Settings are stored in `%APPDATA%\Chowder\settings.json`.

## Build

Requires the .NET 10 SDK on Windows 10 or 11.

```powershell
dotnet build src/Chowder
dotnet publish src/Chowder -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish
```

The icons are drawn by `tools/make-icons.ps1`.

Debug builds read a few environment variables for checking the UI without touching the hardware: `CHOWDER_PREVIEW_LID` (`open` or `closed`), `CHOWDER_PREVIEW_THEME` (`light` or `dark`), `CHOWDER_PREVIEW_VIEW` (`yaw,pitch` in degrees) and `CHOWDER_PREVIEW_FLYOUT=1` (opens the tray menu on launch).

## Known limits

- If Chowder crashes instead of quitting, the lid action stays on *Do nothing* until it starts again. Windows' normal idle sleep timer still applies.
- Some laptops report the lid state late or not at all. Chowder shows "Checking" in that case and won't sleep the machine on its own.

## Licence

MIT. See [LICENSE](LICENSE).
