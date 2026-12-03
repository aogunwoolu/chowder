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
Clamshell mode for Windows laptops, the way a MacBook does it: close the lid at your desk and keep working on your monitor. Unplug, and it sleeps.

**Description:**
Close the lid while a monitor is plugged in and the laptop keeps running on the monitor. Unplug the last monitor, or close the lid with nothing connected, and it goes to sleep a few seconds later.

Windows can only do half of this on its own. Its "When I close the lid" setting is either Sleep, which ends your session when you shut the lid at your desk, or Do nothing, which leaves the laptop running in your bag. Chowder sets it to Do nothing and makes the sleep decision itself, based on whether anything is still connected.

A battery guard sleeps the laptop at the level you pick when the lid is closed on battery, instead of letting it run flat. Keep awake holds it on for 30 minutes, an hour, two hours or until you stop it. You can choose which keyboards and mice wake it from sleep, so a key press on your dock's keyboard wakes it like a Mac in clamshell mode.

Chowder lives in the tray and costs next to nothing while it waits. When you quit it, it puts your own lid setting back.

**Features:**
- Keep working with the lid closed while a monitor is connected
- Sleep a few seconds after the last monitor is unplugged
- Battery guard: sleep at the level you choose instead of running flat
- Keep awake for a set time, even with the lid closed
- Choose which keyboards and mice wake the laptop
- A 3D laptop that opens and closes with your real lid
- Lives in the tray; puts your lid setting back when you quit

**Search terms:** clamshell, lid, laptop, external monitor, sleep, dock, power

**Screenshots:** `4-chowder.png` from the Discord post (2160x1440), plus `docs/readme/window-light.png` and `window-dark.png`.

## Notes for certification

Chowder is a WPF desktop app packaged as MSIX, for laptops.
- **runFullTrust:** it's a desktop app; it reads the lid state and connected displays and changes the "When I close the lid" power setting (it puts the user's setting back when it quits).
- **unvirtualizedResources:** its settings and log stay in the real AppData folder, so "Open full log" can open the log file in the user's text editor.
- Choosing which devices wake the laptop runs powercfg.exe, and Windows asks for administrator permission for that one change. Nothing else needs it.

To try it: on a laptop with an external monitor connected, close the lid. The laptop keeps running on the monitor.
