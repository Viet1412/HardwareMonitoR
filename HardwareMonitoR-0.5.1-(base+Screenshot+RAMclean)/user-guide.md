# HardwareMonitoR user guide

## Start
1. Unzip the folder where you keep programs, not in a protected place like Program Files.
2. Exit the app if it is running, then double-click Start.cmd.
3. The first run asks (Y/N) to download the .NET build tools into this folder (large, needs internet), then builds the app (a few minutes). While the tools download, one line shows the elapsed time and the MB received.
4. Windows shows one permission prompt (UAC) on the first start and again after each rebuild. Say yes.

## Use
The widget shows charts in sections. Each section has lines for sensors such as download speed, CPU load or GPU temperature. Beside each chart are the current numbers, each with its sensor name.
The five buttons at the bottom right are menu, lock, screenshot, settings and RAM clean (the rocket).
The first start is unlocked, so you can drag the widget into place. Click the lock button when done.

## Tray menu
Right-click or left-click the tray icon. It offers: Move / resize widget, Screenshot, Settings, Hide or Show widget, Opacity, Polling period, Ping source, ICMP target, Keep at bottom when locked, Start with Windows, Write debug log, Remove everything, Exit.

## Settings
Open Settings from the tray menu or the gear button.
- Drag the title bar to move this window, its edges to resize it. Size is remembered, position is not.
- Pick a section on the left; tick sensors in the middle list to add or remove lines. Name the section in its Name box (empty shows Section N).
- On the right set the section height (40 to 400, default 80), the scale (Auto or Fixed), the unit, and each line.
- A Fixed scale is read in the section unit: 160 with Unit GB means 160 GB, with MB or Auto 160 MB. The unit only affects memory lines.
- Click a line's color square to change it. The picker has a color area, a hue bar, a hex box (such as #FF9F43) and quick colors; any color is allowed.
- Untick "Show line" for a number with no chart line; it no longer disturbs the scale.
- GPU lines "GPU N (adapter name)" come from Windows; N follows the alphabetical order of names. "<GPU name> GPU Memory Used", "Free", "Total" and D3D lines need administrator rights. A GPU line in MHz is a clock, not memory.
- Drag a line row to reorder lines; its bin icon removes it.
- Add Section adds a section. Drag a section row to move it; its bin icon deletes it. Up to 10 sections and 8 lines each.
- Presets save and load whole layouts. Export writes one to your Desktop; Import reads a file or zip from there.
- Rescan (bottom row) looks for sensors again, for example after you plug in a device.
- Screenshot... (under Add Section) sets the screenshot hotkey and the quick save folder.

## Move and resize
Choose Move / resize widget (or press Ctrl+Alt+M). Drag to move. Drag the left or right edge to change the width. Drag the dotted line to set the number column (40 to 400); double-click it for automatic width. Press Ctrl+Alt+M or the lock button to finish.

## Screenshot
Press Alt+S, click the camera button, or choose Screenshot in the tray menu. The whole screen freezes at that moment, widget included, and dims.
- Click a window to take it, drag to draw a rectangle, or double-click for the whole monitor. Drag inside the area to move it, its handles to resize it.
- Esc or a right click cancels, at any time.
- The toolbar offers rectangle, ellipse, arrow, pen, highlighter, mosaic (hides details) and text; color; size; undo (Ctrl+Z), redo (Ctrl+Y) and remove all. Click a tool again to put it away.
- Copy (Ctrl+C) fills the clipboard. Quick save writes screenshot_yyyyMMdd_HHmmss.png to your Desktop, never overwriting. Save as (Ctrl+S) opens the Windows Save dialog (PNG only).
- In Screenshot... settings, press the keys in the hotkey box (Delete turns it off). If another program has that hotkey, the tray menu says so.
- Your screenshots are never deleted by Remove everything.

## Clean RAM
Click the rocket at the far right. It trims the memory that other running programs hold but are not using (not this widget, not the window you are using) and, with administrator rights, empties the standby cache. Nothing is closed, saved or changed. The rocket blinks while it works, then a balloon under the widget shows how much memory was freed for 4 seconds. Windows reuses cached memory anyway, so programs may take a moment to reload afterwards.

## Administrator start
Start.cmd creates a Windows start task so the app runs with administrator rights without asking each time; hardware sensors such as temperatures need them. If you decline the prompt, the app starts without them and the tray item "Start with Windows" is greyed out; run Start.cmd again and accept to fix that.
Start with Windows turns automatic start at sign-in on or off.

## PawnIO driver
CPU temperature, power and clock readings need the PawnIO driver (pawnio.eu). If it is missing, Start.cmd asks (Y/N) and installs it with winget (namazso.PawnIO) in the same permission prompt; N asks again next time. If CPU readings stay empty, restart Windows once. Manual install: winget install namazso.PawnIO in an administrator terminal.

## Keep it small
Run Clean.cmd to remove build leftovers and, if you wish, the build tools (downloaded again when needed). It never removes the app or your settings.

## Update
Exit the app, unzip the new version over the old folder, and run Start.cmd. It rebuilds if the source changed.

## Remove everything
Use Remove everything in the tray menu, or run Uninstall.cmd. It lists what will be deleted: the folder, your settings and logs, the start task, driver services that the sensor library added, the PawnIO driver if this app installed it, and the changed folder permission. Tick "Save a copy of my data first" for a backup zip on your Desktop. Nothing outside this list is touched.

## Limits
- Windows 11 on 64-bit PCs only.
- Temperatures, power and fans depend on your hardware and need administrator rights.
- The app does not use the internet, apart from pinging for the network delay.
- Check.cmd runs the self-tests, for people who change the code.
