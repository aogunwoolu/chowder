<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/readme/banner-dark.png">
  <img src="docs/readme/banner-light.png" alt="Chowder. Clamshell mode for Windows laptops. Beside the name, Chowder's window: settings on the left and a closed 3D laptop on a dotted canvas on the right.">
</picture>

Clamshell mode for Windows laptops, the way a MacBook does it. (Clamshell, clam chowder.)

Close the lid while a monitor is plugged in and the laptop keeps running on the monitor. Unplug the last monitor, or close the lid with nothing connected, and it goes to sleep a few seconds later.

**[Download for Windows](https://github.com/aogunwoolu/chowder/releases/latest)** &emsp; [What it does](#what-it-does) &emsp; [Light on resources](#light-on-resources) &emsp; [How it works](#how-it-works) &emsp; [Known limits](#known-limits)

<br>

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/readme/laptop-dark.gif">
  <img src="docs/readme/laptop-light.gif" alt="Chowder's 3D laptop turning slowly as its lid closes and opens again, drawn in white lines on a dotted canvas.">
</picture>
<sub>The laptop in Chowder's window opens and closes with your real lid. These frames were drawn by Chowder's own code.</sub>

Windows can only do half of this on its own. Its "When I close the lid" setting is either *Sleep*, which ends your session when you shut the lid at your desk, or *Do nothing*, which leaves the laptop running in your bag. Chowder sets it to *Do nothing* and makes the sleep decision itself, based on whether anything is still connected.

## What it does

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/readme/window-dark.png">
  <img src="docs/readme/window-light.png" alt="Chowder's window: clamshell mode switched on, the lid closed and plugged in with two displays, sleep delay, battery and startup settings, and the 3D laptop shown closed.">
</picture>

- Keeps the laptop awake with the lid closed while at least one external display is active.
- Sleeps it once the lid is closed and no external display is left, after a short delay (5 s to 1 min, default 10 s). The delay gives you time to close the lid and then plug in the dock.
- Optionally does the same on battery. With **Allow on battery** off, closing the lid on battery sleeps the laptop as usual.
- **Battery guard:** with the lid closed on battery, it warns you 10 points above the level you pick and then sleeps the laptop at that level (default 10%), instead of letting it run flat. Handy with docks that don't charge the laptop.
- **Keep awake:** stay on for 30 minutes, 1 hour, 2 hours or until you stop it, even with the lid closed and nothing connected. Useful for downloads and calls. The battery guard still applies.
- **Wake from sleep:** lists the keyboards and mice that can wake the laptop and lets you switch each one on or off, so a key press on your dock's keyboard wakes it like a Mac in clamshell mode. Windows asks for administrator permission for each change.
- Shows a 3D laptop that opens and closes with your real lid. Drag to turn it, scroll to zoom, double-click to reset, right-click to switch clamshell mode on or off.
- Lives in the tray. The shell icon is solid when clamshell mode is on and dimmed when it's paused. Clicking it opens a small menu in the same style: a mini laptop, the current state, the on/off switch, and Open and Quit. Double-click opens the full window.
- Keeps a short history of what happened and a full log at `%APPDATA%\Chowder\chowder.log`.

When you quit Chowder it sets the lid action back to *Sleep*, so the laptop never ends up in a state where closing the lid does nothing and nobody is watching.

<br>

## Light on resources

The 3D laptop is not a 3D engine. It's 16 corner points and a few dozen lines that are rotated and projected with plain vector maths, then painted back to front. It only redraws while you're dragging it or while the lid is moving; at rest it costs nothing. The dot grid is a single tiled brush.

Measured on a 2019 ultrabook (i7-1065G7):

| | CPU | Memory |
|---|---|---|
| In the tray | about 0.05% of one core | about 23 MB |
| Window open, idle | below measurement (under 15 ms per 20 s) | about 135 MB |

Closing the window releases it entirely; Chowder keeps running in the tray.

## Install

Download the latest build from [Releases](https://github.com/aogunwoolu/chowder/releases):

- `Chowder-x.y.z.exe` is small and needs the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0).
- `Chowder-x.y.z-standalone.zip` is larger and runs without installing anything else.

Put the exe wherever you like and run it. Turn on **Start with Windows** to have it start at login.

Chowder checks GitHub for a newer release at most once a day and shows a note in the window and tray menu if there is one. That request is the only network traffic it makes, and you can turn it off with **Check for updates**.

## How it works

- **Lid:** registers for `GUID_LIDSWITCH_STATE_CHANGE` power notifications on a hidden window.
- **Displays:** reads the active display paths with `QueryDisplayConfig` and treats anything that isn't the internal panel as external. DisplayLink docks count.
- **Sleep:** calls `SetSuspendState` when the lid has been closed with no external display for the chosen delay. On Modern Standby laptops, which have no S3 sleep, it turns the screens off instead, which sends them into standby.
- **Lid action:** writes the "Lid close action" power setting with `PowerWriteACValueIndex` and `PowerWriteDCValueIndex` (no admin rights needed). The values it replaced are saved per power plan and put back when clamshell mode is off or Chowder quits, so a lid set to Hibernate or Shut down stays that way. Switching power plan moves the setting to the new plan.
- **Settings changed with the lid closed:** Windows only reads the lid action when the lid closes, so if a change means Windows would now sleep the laptop, Chowder counts down and does it itself.
- **Startup:** adds itself to `HKCU\...\Run` when **Start with Windows** is on.
- **Keep awake:** `SetThreadExecutionState(ES_SYSTEM_REQUIRED)` while the timer runs.
- **Wake devices:** `powercfg /devicequery` to list them, `powercfg /deviceenablewake` and `/devicedisablewake` (elevated) to change them.

## Releasing

Push a version tag and GitHub Actions builds both exes and publishes the release:

```powershell
git tag v0.2.0
git push origin v0.2.0
```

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

- If Chowder crashes it puts the lid action back on the way out. If it's ended from Task Manager it can't, and the lid action stays on *Do nothing* until Chowder starts again. Windows' normal idle sleep timer still applies.
- Modern Standby laptops haven't been tested yet.
- Some laptops report the lid state late or not at all. Chowder shows "Checking" in that case and won't sleep the machine on its own.

## The family

Chowder is one of three small Windows apps made the same way. [Brisket](https://github.com/aogunwoolu/brisket) keeps everything you copy. [Toastie](https://github.com/aogunwoolu/toastie) captures and records your screen. They share one look: ink on paper, hairline borders, a dotted canvas and plain words.

## Licence

MIT. See [LICENSE](LICENSE).
