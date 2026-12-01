# Menu Search: Command Palette extension for searching any app's menu items

Date: 2026-12-01. Status: draft, awaiting approval.

## Intent and why

The user wants to open PowerToys Command Palette, type a few letters, and
fuzzy-search every menu item of the app they were just using (for example
"File > Save As...", "Edit > Find..."). Picking a result runs that command.
This saves hunting through menus or remembering Alt-key chords, in any app,
not just one. The user did not name a specific target app; they want a
general tool and accepted the coverage limits below.

Prior art: Lintel (paid Microsoft Store app, https://odynea.net/lintel) does
the same with three layers: the app's own Win32 menu resource, the
accessibility tree, then hand-written menus for apps that expose nothing,
with keystroke simulation as a last resort. We are building only the first
two layers.

## Goals

- Command Palette page that lists the previously focused app's menu commands,
  filtered as the user types (fuzzy match on the full path, e.g. "file save as").
- Selecting a result invokes the command in the target app.
- Show the menu path as subtitle/context and the keyboard shortcut hint when
  the menu text carries one.
- Skip disabled items, separators and items that only open a submenu.
- Fast: results appear without visibly opening menus in the target app for the
  Win32 path.

## Non-goals

- Curated or hand-written per-app menus, and keystroke simulation. Deferred
  to a future version ("Risk 2": apps with no readable menu such as Office
  ribbons, Chrome, Firefox, most Electron apps).
- A persistent or learned menu cache across sessions.
- Elevated (admin) target apps. Skipped silently; may show a one-line notice.
- A top-of-screen menu strip like Lintel's.
- Publishing to the Microsoft Store or WinGet. Local install only for now.

## Anti-goals (failures even if it "works")

- Reading Command Palette's own menus instead of the app the user was in.
- Visibly flashing or leaving menus open in the target app while scanning.
- Invoking the wrong command because a menu changed between scan and invoke.
- Freezing Command Palette's UI while scanning a large menu tree.

## Constraints

- Windows 11, Command Palette 0.13 (installed). Extensions are C# packages built
  on the Microsoft.CommandPalette.Extensions SDK (NuGet) and run out of
  process from Command Palette. Docs:
  https://learn.microsoft.com/windows/powertoys/command-palette/creating-an-extension
- .NET 10 SDK is installed (also 8 and 11 preview); Visual Studio workloads for
  the template are the builder's to confirm. Developer mode is required to
  sideload the package.
- Command Palette becomes the foreground window when opened, so the target
  window must be identified separately (see the design).
- Command Palette does not auto-reload a rebuilt extension; use its Reload
  command after redeploying.

## Approaches considered

- **A. UIA only.** One code path. Simple, but UIA must expand every submenu to
  read it (slow, visible flicker) and owner-drawn Win32 menus often read empty.
- **B. Win32 menu first, UIA fallback. (Chosen by the user.)** Read the Win32
  HMENU tree instantly and silently for classic apps; use UIA for windows that
  have no Win32 menu bar (WPF, WinUI, Electron with accessibility on). Cost:
  two code paths behind one interface.
- **C. B plus a learned per-app cache.** Faster repeat results and a base for
  curated menus, but adds stale-cache and storage work. Deferred.

## Design (approach B)

### Components

1. **Target window resolver.** Finds the window the user was in before the
   palette opened. Call: when the page loads, enumerate top-level windows in
   z-order, skipping Command Palette's own window, invisible/cloaked windows,
   tool windows and shell windows (taskbar, desktop), and take the first
   remaining one. This avoids needing a long-lived watcher. Fallback if that
   proves unreliable: a `SetWinEventHook(EVENT_SYSTEM_FOREGROUND)` tracker that
   remembers the last non-palette foreground window.
2. **Menu provider interface.** `GetCommands(hwnd) -> list of MenuCommand`
   where `MenuCommand` holds: display path (list of labels), shortcut hint,
   enabled flag, and an opaque invoke handle. Two implementations:
   - **Win32 provider.** `GetMenu(hwnd)` then recursive `GetMenuItemInfo`.
     Strip `&` mnemonics, split the text after `\t` as the shortcut hint, skip
     disabled/grayed items and separators. Invoke with `PostMessage(hwnd,
     WM_COMMAND, id, 0)`. Submenus may be populated lazily; the builder should
     test sending `WM_INITMENUPOPUP` before reading a submenu to force
     population.
   - **UIA provider.** Find the window's MenuBar element, walk MenuItem
     children, use ExpandCollapsePattern to open submenus when needed and
     InvokePattern on leaves; collapse after reading. Used only when the Win32
     provider returns nothing.
3. **Command Palette extension.** A `CommandProvider` exposing one top-level
   command ("Search Menu Items"). Its page is a dynamic list page: on open it
   resolves the target window and loads commands on a background task (list
   shows a loading state), on each keystroke it filters/ranks with fuzzy match
   on the path string. Each list item's primary action invokes the command via
   the provider that produced it.
4. **Invoker.** Brings the target window back to the foreground (the palette
   dismisses itself on action), then invokes via the provider. Verifies the
   window handle is still valid; if not, shows a toast-style message.

### Data flow

palette opens -> resolve target hwnd -> (Win32 provider, else UIA provider)
build command list off the UI thread -> user types -> fuzzy filter -> user
picks -> restore target window focus -> invoke -> done.

### Errors and edge cases

- No target window found, or elevated target: empty state with an explanatory
  message.
- Both providers return nothing: empty state saying the app does not expose
  menus (mention future curated support).
- Stale handle on invoke (item gone or window closed): message, no crash.
- Menu rescanned on every open; no cache in v1.

## Decided by the user

- Approach B.
- Scope limited to Win32 + UIA; the Risk 2 fallback is left for the future.

## My calls (the user can override)

- C# on .NET 10, using the official extension template.
- Z-order target resolver as primary instead of the foreground-event watcher
  mentioned earlier in discussion, because the extension process may not be
  running continuously while the user works in other apps. The watcher stays
  as the fallback.
- Elevated apps skipped.
- Fuzzy match on the full "Menu > Submenu > Item" string.
- No git repo yet in this workspace; builder may `git init`.

## Left to the builder

- Fuzzy-matching algorithm and ranking details.
- UIA access library (raw COM via CsWin32, FlaUI, or similar) and AOT/trimming
  compatibility with the template.
- Exact project layout, test strategy (provider interface allows testing the
  Win32 provider against Notepad and a fake provider with unit tests), and
  packaging/install steps for sideloading.
- Whether to show icons, and how to label which provider produced a result.
- Verifying the lazy-submenu (`WM_INITMENUPOPUP`) behaviour on real apps.
