# Microsoft Store listing: Chowder

Text for Partner Center. The package comes from `make-msix.ps1`.

## Properties

- **Category:** Utilities & tools
- **Privacy policy:** https://buffet-apps.vercel.app/privacy.html
- **Website:** https://buffet-apps.vercel.app/chowder.html
- **Support:** https://github.com/aogunwoolu/chowder/issues
- **Pricing:** Free

## Store listing (English, United States)

**Product name:** Chowder

**Short description:**
Clamshell mode for Windows laptops: close the lid at your desk and keep working on your monitor. Unplug, and it sleeps.

**Description:**
Chowder needs a laptop with a lid. To work with the lid closed you also need an external monitor.

Close the lid while a monitor is plugged in and the laptop keeps running on the monitor. Unplug the last monitor, or close the lid with nothing connected, and it goes to sleep a few seconds later.

Windows can only do half of this on its own. Its "When I close the lid" setting is either Sleep, which ends your session when you shut the lid at your desk, or Do nothing, which leaves the laptop running in your bag. When you turn clamshell mode on, Chowder sets it to Do nothing and makes the sleep decision itself, based on whether anything is still connected.

A battery guard sleeps the laptop at the level you pick when the lid is closed on battery, instead of letting it run flat. Keep awake holds it on for 30 minutes, an hour, two hours or until you stop it.

Chowder lives in the tray and costs next to nothing while it waits. When you turn clamshell mode off or quit, it puts your own lid setting back.

**Features:**
- Keep working with the lid closed while a monitor is connected
- Sleep a few seconds after the last monitor is unplugged
- Battery guard: sleep at the level you choose instead of running flat
- Keep awake for a set time, even with the lid closed
- A 3D laptop that opens and closes with your real lid
- Lives in the tray; puts your lid setting back when you quit

**Search terms:** clamshell, lid, laptop, external monitor, sleep, dock, power

**Screenshots:** `4-chowder.png` from the Discord post (2160x1440), plus `docs/readme/window-light.png` and `window-dark.png`.

## Notes for certification

Chowder is a WPF desktop app packaged as MSIX, for laptops.
- **runFullTrust:** it's a desktop app; it reads the lid state and connected displays through documented Windows power APIs. It never asks for administrator permission.
- **Windows setting:** clamshell mode is off until the user turns it on. The switch says that it sets "When I close the lid" to Do nothing. Turning it off or quitting puts the user's own setting back. Starting with Windows is also off until the user turns it on.
- **Files:** Settings and the log are kept in the package's own data folder (LocalState), which Windows removes on uninstall. The unvirtualizedResources capability from the first submission has been removed.
- **No lid:** on a desktop or a virtual machine the window says "This PC has no lid" and the clamshell switch is disabled. Keep awake still works there.

To try it on a laptop: open Chowder, turn on Clamshell mode, connect an external monitor and close the lid. The laptop keeps running on the monitor. Closing the window leaves Chowder in the tray; quit from the tray menu.
