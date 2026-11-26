# Changes

## 0.5.1
- Fixed: the largest value of each chart's scale (for example "100%" or "16000 MB", top right of the chart) disappeared when the widget was narrower than 400 DIP. It is now always shown, at any width.
- The number column can now be made as narrow as 40 DIP (it was 80): drag the dotted line in move / resize mode. A column narrower than 60 DIP gives the whole width to the number, which shrinks to fit, and the sensor names are hidden. The automatic width is unchanged. A saved "columnWidth" between 40 and 80 is now kept instead of being raised to 80.
- With a narrower column the charts get more room (at the smallest widget, 192 DIP instead of 152).
- The version is 0.5.1.

## 0.5.0
- New: quick RAM clean. A rocket button at the far right of the button row (after the gear) frees memory in one click. It trims the working set of the other running programs, apart from this widget and the program in front, and, when the app runs as administrator, empties the standby cache. Nothing is closed and nothing is saved or changed. Without administrator rights only the first part runs and the balloon says so.
- The rocket blinks in the accent color while the clean runs (at least 1.2 seconds, so a fast clean is still seen). When it ends, a balloon right under the widget, right-aligned and pointing at the rocket, shows how much memory was freed (the same number the Memory used line charts) for 4 seconds. If there is no room under the widget it appears above it. It never takes focus or clicks.
- Fixed: Start.cmd showed nothing while it downloaded the .NET build tools, so it looked frozen. It now shows one updating line with the elapsed time and the MB received so far. The download code moved from setup.cmd to the new scripts\download-sdk.ps1; the installer output goes to a log in tmp and the last lines are shown if it fails. The 30 minute limit and TLS 1.2 are unchanged.
- The widget has one more button, so at its smallest width there is room for fewer time labels.
- The user guide word limit in the self-tests went from 1000 to 1100.
- The version is 0.5.0.

## 0.4.0
- New: screenshot. Press Alt+S, click the new camera button next to the settings button, or choose Screenshot in the tray menu. The whole screen freezes at that moment, exactly as it is (the widget is in the picture too) and dims. Click a window to take it, drag a rectangle, or double-click for the whole monitor; move or resize the area with its handles. Esc or a right click cancels at any time.
- Marks: rectangle, ellipse, arrow, pen, highlighter, mosaic (hides details) and text, in any color (the usual color picker) and three sizes. Undo (Ctrl+Z), redo (Ctrl+Y) and remove all.
- Output: Copy (Ctrl+C) to the clipboard; Quick save writes screenshot_yyyyMMdd_HHmmss.png to the Desktop (a name that exists gets _2, _3 and so on, nothing is overwritten); Save as (Ctrl+S) opens the Windows Save dialog, PNG only, and remembers the folder.
- New Screenshot... button in Settings (under Add Section): the hotkey (press the keys in the box; Delete turns it off) and the quick save folder (empty = Desktop). If another program already has the hotkey, the tray menu item says so.
- The settings button now shows a gear instead of a ring with spokes that looked like a sun.
- New settings.json keys: screenshotHotkey, screenshotFolder, screenshotLastFolder. Older files load unchanged.
- The Windows Save dialog is the one native dialog of the app; everything else is still drawn by the app. Screenshots are only written where you choose and Remove everything never deletes them.
- The widget has one more button, so at its smallest width there is room for fewer time labels.
- The user guide word limit in the self-tests went from 800 to 1000.
- The version is 0.4.0.

## 0.3.1
- Fixed: the widget did not stay on top while unlocked (Move / resize mode). It was put on top once when you unlocked it, and nothing kept it there, so it could end up behind other windows (for example after dragging it, after Hide and Show, or when another window that is itself always on top came up). While unlocked it is now raised again four times a second. Your own tray menu, color picker and dialogs stay above it. Locked behaviour is unchanged (bottom of the stack while Keep at bottom is on).
- The version is 0.3.1.

## 0.3.0
- Removed the hint line at the bottom of the widget ("Drag to move. Edges: width. Dotted line: number column. Ctrl+Alt+M or the lock button to finish.") that showed while moving or resizing. Moving, resizing, the dotted number-column line and Ctrl+Alt+M work as before; the steps are in the user guide.
- The largest value of each chart's scale (for example "100%" or "16000 MB") now sits at the top right of the chart instead of the top left, so it no longer covers the start of the lines on the left. It still follows the same rules for when it is shown.
- The version is 0.3.0.

## 0.2.9
- Fixed: "GPU 0", "GPU 1", "GPU 2" (the GPU lines that come from Windows) could point to a different graphics adapter after a restart, because they were numbered by an internal Windows adapter number that is new at every start, so a saved chart line could silently show another GPU. They are now numbered by adapter name (alphabetical), and the name is shown in the line: "GPU 2 (NVIDIA GeForce GTX 1050) usage", "GPU 2 (NVIDIA GeForce GTX 1050) dedicated memory". The numbers stay the same from one start to the next as long as the same adapters are present.
- One time only: the numbers may change on the first start of this version, so check the GPU lines of your sections; the name in the line tells you which adapter it is. Adding or removing a graphics adapter can still change the numbers of the others. Two identical cards cannot be told apart, so their numbers may swap after a restart.
- If Windows does not give the adapter names, the lines keep the old numbering and show no name.
- The version is 0.2.9.

## 0.2.8
- Added GPU memory readings from the sensor library (they were never listed before). Under GPU in the sensor list you now find, for each GPU, "<GPU name> GPU Memory Used", "GPU Memory Free", "GPU Memory Total", "D3D Dedicated Memory Used" and "D3D Shared Memory Used" (the last two are the same numbers as Dedicated and Shared GPU memory in Windows Task Manager). Which ones appear depends on the GPU and driver. They need administrator rights, like the other library sensors.
- The line that ended in MHz, for example "NVIDIA GeForce GTX 1050 GPU Memory 3504 MHz", is the memory clock speed, not the memory used. It was always that; GPU clock lines now end in "clock" ("GPU Memory clock"), so they cannot be mistaken for memory sizes.
- "GPU 0 memory", "GPU 1 memory" and so on (from Windows, no administrator rights needed) are now called "GPU 0 dedicated memory" and so on. They read the dedicated memory in use, as Task Manager does. The number in the name is the order of the display adapters in Windows, not the GPU name.
- The version is 0.2.8.

## 0.2.7
- Fixed: a narrow white bar above the title bar of the settings window (it appeared in 0.2.6 when the window became resizable). The title bar now sits at the very top of the window. Resizing by the edges and corners works as before; the sizing edges are now a 6 DIP strip inside the window.
- The version is 0.2.7.

## 0.2.6
- The empty band under the settings window title bar is gone. The line that shows sensor notices and messages (for example "Saved preset") now takes room only while it has text.
- The settings window can be resized: drag its edges or corners (smallest size 760 x 420). The size is remembered the next time it opens, and it is kept within your screen. The position is still not remembered; the window opens in the middle.
- The version is 0.2.6.

## 0.2.5
- The settings window title bar no longer shows the hint "(drag this bar to move the window)". The bar still moves the window.
- Internal clean-up, no change in behavior: an empty row in the settings window layout, three members nothing used (WidgetWindow.PathsRoot and its paths field, ThemedButton.SetText, Collector.Hub) and an unused using line were removed.
- The version is 0.2.5.

## 0.2.4
- Removed the Units (bytes or bits) selection from the top of the settings window, and the Units item from the tray menu. Network and disk speeds are always shown in bytes per second. If you had chosen bits, they now show in bytes. Older settings files that contain the choice still load; it is ignored and not saved again.
- In the settings window, Rescan moved to the bottom row, to the left of Close, and Close is at the right end. The top row is gone, so the panels are a little taller.
- The version is 0.2.4.

## 0.2.3
- Fixed: CPU temperature, CPU package power and core clocks showed no reading and no chart line. The sensor library (LibreHardwareMonitorLib 0.9.6) reads them only through the PawnIO driver and does not ship it, so without PawnIO those sensors stay empty even with administrator rights.
- Start.cmd now checks for PawnIO. If it is missing, it explains why and asks (Y/N). Y installs it with winget (package namazso.PawnIO) in the same permission prompt as the start task, so there is still one prompt. N skips it and you are asked again the next time you run Start.cmd. The app starts after the install. If CPU readings are still empty, restart Windows once.
- Remove everything and Uninstall.cmd remove PawnIO, but only when HardwareMonitoR installed it. It is listed before anything is deleted. A PawnIO that was already on the PC is never recorded and never removed. Other programs that use PawnIO would stop working after it is removed.
- Uninstall now stops HardwareMonitoR before it undoes the recorded changes, so a driver that is in use can be removed.
- The version is 0.2.3.

## 0.2.2
- The settings window can be moved: drag its title bar. It is not remembered; the window opens in the middle of the screen every time.
- Sections can be named: type a name (up to 30 characters) in the Name box of the section. The name shows in the section list and above the section settings. Empty goes back to "Section N". Names are saved in settings and presets, and older files still load.
- The number column can be made wider or narrower: in move / resize mode drag the dotted line between the charts and the numbers (80 to 400 DIP, less on a narrow widget so the charts keep room). Double-click the line to go back to the automatic width. The width is saved as "columnWidth".

## 0.2.1
- Fixed: a fixed scale is now read in the unit chosen for the section. With Unit set to GB, a scale of 160 means 160 GB (before, it was drawn as 160 MB and the label showed 0.2 GB). With MB or Auto it is read as MB, as before.
- The unit only changes the scale of memory lines; other sensors (percent, speed, temperature) are not affected.

## 0.2.0
- Color picker with a hex box; any color can be chosen, nothing is refused or warned about.
- First start shows the widget unlocked.
- Removed "Show extra details" and everything behind it.
- Lines can be number-only (untick "Show line"): no chart line, and the number no longer affects the section scale.
- Each section has its own fixed height (40 to 400, default 80). Older settings and presets are converted.
- The name of each sensor is shown to the right of its number; the number column widens to fit.
- The three buttons are twice as large and sit at the bottom right, in the row of the time labels.
- Sections are reordered by drag and drop, deleted with a bin icon; the button is now "Add Section". Lines can be dragged too.
- Fixed: line color changes, reordering and removing lines now show in the settings panel at once.
- Fixed: build warning WFO0003 (DPI is now set in code) and the dark-color message.
- The start script no longer fails when the start task does not exist yet.
