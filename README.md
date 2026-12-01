# Menu Search for PowerToys Command Palette

Open Command Palette, run **Search Menu Items**, type a few letters, and pick a menu command of the app
you were just using ("File > Save As...", "Edit > Find..."). The command runs in that app.

## How it works

1. **Target window:** the first normal window in z-order that is not Command Palette or this extension.
2. **Win32 menu first:** reads the window's classic menu bar directly (fast, nothing opens on screen).
3. **UI Automation, only when you ask:** if the window has no Win32 menu bar (WPF, WinForms `MenuStrip`, Qt apps
   such as DaVinci Resolve, ...), nothing is opened automatically. The list shows one row, "Scan <app> menus".
   Choosing it reads the menus through UI Automation, which opens each menu briefly (Qt apps show real popups, take
   focus, and Command Palette hides itself, so the palette closes), then saves them in
   `%LOCALAPPDATA%\MenuSearch\menus` (one file per app, tied to the executable's last-write time, so an updated app is
   scanned again). Later openings use the saved menus with no flashing, and a "Refresh <app> menus" row at the end of
   the list scans again. Running a saved command opens its menu briefly to click the item.
4. Each result row shows the target app's icon. It is cached as a PNG per app in `%LOCALAPPDATA%\MenuSearch\icons` and every row points at that file (one shared in-memory stream left some rows blank).
5. Fuzzy match on the full path (`Menu > Submenu > Item`); shortcut hints shown as tags; the list shows
   the best 500 matches.

Not supported yet: apps that expose no menu (Office ribbon, Chrome, Firefox, most Electron apps),
administrator-elevated apps (a message is shown), curated per-app menus. Saved UI Automation menus can go out of
date (use "Refresh menus"); only enabled items are saved.

## Build, install, reload

```powershell
dotnet build src/MenuSearch/MenuSearch.csproj -p:Platform=x64
Add-AppxPackage -Register src\MenuSearch\bin\x64\Debug\net10.0-windows10.0.26100.0\win-x64\AppxManifest.xml
```

Requires Windows Developer Mode. The extension build is deliberately untrimmed (FlaUI uses COM interop). Stop `MenuSearch.exe` (the running extension) before rebuilding, since the
build overwrites it, then re-register. After re-registering, fully quit Command Palette (tray icon, Quit) and reopen it: using only **Reload** left duplicate "Menu Search" entries in Settings > Extensions until the palette was restarted.

Tests (Core library): `dotnet test tests/MenuSearch.Core.Tests -p:Platform=x64`

## Diagnostics

Create an empty file `%LOCALAPPDATA%\MenuSearch\trace.enabled` to write `%LOCALAPPDATA%\MenuSearch\trace.log`
(page calls, scan target, scan result). Delete the file to turn it off.

## Verification status

Automated (xUnit, real windows): Win32 menu reading and invoking, UIA menu reading and invoking, resolver
logic, filtering and ranking.

Run by hand against a real app (`RealAppManualTests`, msinfo32): the Win32 provider read 10 commands
(File/Edit, with shortcut hints) in about 15 ms; the UIA provider returned none for it (correct: nothing
readable), and the composite used the Win32 result.

**Verified inside Command Palette by hand:** searching works, the extension icon and the target app's icon show on every row, dialogs a command opens (Studio One's About window) keep focus, the first open after the extension starts shows its items, and Enter runs the command in Studio One (a Win32 app whose menus use `MNS_NOTIFYBYPOS`, so the item is invoked with `WM_MENUCOMMAND` by position instead of `WM_COMMAND` by id).

**Not yet verified inside Command Palette itself** (needs a person at the palette; tick when checked):

- [ ] Reload shows "Search Menu Items", and it opens.
- [ ] Registry Editor or System Information: search "find", pick it, the command runs.
- [ ] Notepad: results appear or the "doesn't expose menus" message shows; never a blank list.
- [ ] An administrator app shows "Target app is running as administrator".
- [ ] Open the palette over app A, then over app B: the second scan shows B's menus.
- [ ] Close the target app, then pick a stale result: toast "Menu item no longer available".
- [ ] The palette stays responsive while a big menu scans.
- [ ] Rescan policy: opening over a different app rescans; reopening over the same app rescans after 5 s; typing never rescans. Use the trace log to check how Command Palette calls the page.
- [ ] UIA path (e.g. a WPF app): the target app is not given focus before invoking; confirm commands still run.

## License

[MIT](LICENSE). The extension scaffolding under `src/MenuSearch` (project files, `Program.cs`, manifest) comes from the
Microsoft PowerToys Command Palette extension template, which is also MIT licensed; its Microsoft copyright headers
are kept on those files.
