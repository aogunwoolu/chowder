<img src="docs/icon.png" width="72" alt="Chowder icon, a bowl">

# Chowder

Clamshell mode for Windows laptops, the way a MacBook does it.

Close the lid while a monitor is plugged in and the laptop keeps running on the monitor. Unplug the last monitor (or close the lid with nothing connected) and it goes to sleep a few seconds later.

Windows can only do half of this on its own. Its "When I close the lid" setting is either *Sleep*, which kills the session when you shut the lid at your desk, or *Do nothing*, which leaves the laptop running in your bag. Chowder sets it to *Do nothing* and makes the sleep decision itself, based on whether anything is still connected.

<img src="docs/screenshot.png" width="420" alt="Chowder's window showing the lid closed with two monitors connected">

## What it does

- Keeps the laptop awake with the lid closed while at least one external display is active.
- Sleeps it once the lid is closed and no external display is left, after a short delay (5 s to 1 min, default 10 s). The delay gives you time to close the lid and then plug in the dock.
- Optionally does the same on battery. With **Allow on battery** off, closing the lid on battery sleeps the laptop as usual.
- Lives in the tray. The icon is a filled bowl when clamshell mode is on and an outline when it's paused.
- Keeps a short history of what happened (lid closed, display unplugged, went to sleep) and a full log at `%APPDATA%\Chowder\chowder.log`.

When you quit Chowder it sets the lid action back to *Sleep*, so the laptop never ends up in a state where closing the lid does nothing and nobody is watching.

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

The UI uses WPF's built-in Windows 11 theme, so it follows your light/dark mode and accent colour. The icons are drawn by `tools/make-icons.ps1`.

## Known limits

- If Chowder crashes instead of quitting, the lid action stays on *Do nothing* until it starts again. Windows' normal idle sleep timer still applies.
- Some laptops report the lid state late or not at all. Chowder shows "Checking" in that case and won't sleep the machine on its own.
