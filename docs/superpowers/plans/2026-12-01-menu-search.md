# Menu Search Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A PowerToys Command Palette extension that fuzzy-searches the menu items of the app the user was just in and runs the chosen one.

**Architecture:** A class library (`MenuSearch.Core`) holds all logic behind an `IMenuProvider` interface: a Win32 HMENU provider, a UIA provider used when the window has no Win32 menu, a composite that tries them in order, a pure fuzzy matcher, and a z-order target-window resolver. A thin extension project (`MenuSearch`, from the official template) wires these into a Command Palette dynamic list page.

**Tech Stack:** C# / .NET 10, `Microsoft.CommandPalette.Extensions` (+ Toolkit) NuGet, CsWin32 (`Microsoft.Windows.CsWin32`) for Win32 calls, FlaUI.UIA3 for UI Automation, xUnit for tests.

**Spec:** `docs/superpowers/specs/2026-12-01-menu-search-design.md`

## Global Constraints

- Windows 11, Command Palette 0.13 installed; .NET 10 SDK; Developer mode required to sideload.
- Extension runs out of process from Command Palette; Command Palette does not auto-reload a rebuilt extension (use its Reload command after redeploying).
- Menu source order: Win32 HMENU first, UIA fallback only if the Win32 provider returns nothing.
- Skip disabled items, separators, and items that only open a submenu.
- Fuzzy match runs on the full path string `Menu > Submenu > Item`; show shortcut hint (text after `\t`) separately.
- Rescan on every page open; no cache across opens; scan off the UI thread.
- Elevated target apps are skipped (empty state with message).
- Out of scope: curated per-app menus, keystroke simulation, learned cache, menu strip UI, Store/WinGet publishing.
- Never read Command Palette's own menus; never leave menus visibly open in the target app.

## Review Focus

1. Literal ampersand: `Save && Exit` must show as `Save & Exit`, while a single `&` is only a mnemonic marker and is stripped.
2. Owner-draw or bitmap menu items with no text: skipped, no crash, no empty-label result.
3. Very large menu (thousands of items, e.g. history/recent lists): scan finishes quickly and never blocks the palette UI.
4. Target window closed (or menu changed) between scan and pick: user sees a message, no crash, no wrong command run.
5. Window with no readable menu from either provider, or elevated target: clear empty-state message instead of a blank list.

---

## File Structure

```
MenuSearch.sln
src/MenuSearch.Core/               (net10.0-windows, class library)
  MenuCommand.cs                   record + IMenuProvider
  FuzzyMatcher.cs                  pure scoring
  Native/NativeMethods.txt         CsWin32 API list
  Win32MenuProvider.cs
  UiaMenuProvider.cs
  CompositeMenuProvider.cs
  TargetWindowResolver.cs          WindowInfo + Pick (pure) + Resolve (EnumWindows)
  ProcessElevation.cs              IsElevated(pid)
  MenuInvoker.cs                   focus restore + invoke
src/MenuSearch/                    (extension project, generated from the Command Palette template)
  MenuSearchCommandsProvider.cs    CommandProvider, one top-level command
  Pages/MenuSearchPage.cs          DynamicListPage
  Commands/InvokeMenuCommand.cs    InvokableCommand
tests/MenuSearch.Core.Tests/       (net10.0-windows, xUnit, UseWindowsForms)
  TestMenuWindow.cs                helper: real hidden window with HMENU, records messages
  FuzzyMatcherTests.cs  Win32MenuProviderTests.cs  UiaMenuProviderTests.cs
  TargetWindowResolverTests.cs  CompositeMenuProviderTests.cs
```

---

### Task 1: Scaffold solution and prove the extension loads

**Files:**
- Create: `MenuSearch.sln`, `src/MenuSearch/` (from template), `src/MenuSearch.Core/MenuSearch.Core.csproj`, `tests/MenuSearch.Core.Tests/MenuSearch.Core.Tests.csproj`, `.gitignore`

**Interfaces:**
- Produces: empty `MenuSearch.Core` library referenced by `MenuSearch` and the test project; a stub top-level command "Search Menu Items" visible in Command Palette.

- [ ] **Step 1: `git init`, add a standard .NET `.gitignore`.**
- [ ] **Step 2: Generate the extension project with Command Palette's own "Create a new extension" command** (name `MenuSearch`, display name "Menu Search", output `src/`), then move/add it to `MenuSearch.sln`. Record the generated target framework, package versions and how it publishes (AOT or not) in a comment at the top of `src/MenuSearch/MenuSearchCommandsProvider.cs`. Use the generated file's actual API names when later tasks reference `CommandProvider`, `DynamicListPage`, `ListItem`, `InvokableCommand`, `CommandResult`; the signatures in this plan follow the Toolkit's documented shape and must be matched to the template.
- [ ] **Step 3: Create `MenuSearch.Core` (net10.0-windows, nullable on) with CsWin32 and FlaUI.UIA3 packages**, and `MenuSearch.Core.Tests` (xUnit, `UseWindowsForms` true, references Core). If the template publishes AOT/trimmed and FlaUI or CsWin32 breaks the build, keep CsWin32 and replace FlaUI with raw `IUIAutomation` via CsWin32 (decision recorded in the same comment).
- [ ] **Step 4: Add one passing sanity test** `Sanity_Runs` asserting `true`, run `dotnet test`. Expected: 1 passed.
- [ ] **Step 5: Build, deploy the extension per the template's instructions, run Command Palette's Reload command.** Expected: "Search Menu Items" (template stub) appears and opens.
- [ ] **Step 6: Commit** `chore: scaffold solution, core library, tests, extension stub`.

---

### Task 2: MenuCommand model and FuzzyMatcher

**Files:**
- Create: `src/MenuSearch.Core/MenuCommand.cs`, `src/MenuSearch.Core/FuzzyMatcher.cs`
- Test: `tests/MenuSearch.Core.Tests/FuzzyMatcherTests.cs`

**Interfaces:**
- Produces:
  - `public sealed record MenuCommand(IReadOnlyList<string> Path, string? Shortcut, Func<bool> Invoke) { public string DisplayPath => string.Join(" > ", Path); }` where `Invoke` returns `false` if the window or item is gone or the call failed.
  - `public interface IMenuProvider { IReadOnlyList<MenuCommand> GetCommands(IntPtr hwnd, CancellationToken ct); }`
  - `public static class FuzzyMatcher { public static int Score(string query, string text); }` returns `-1` for no match, otherwise a positive score where higher is better.

- [ ] **Step 1: Write failing tests** in `FuzzyMatcherTests`:
  - `Score("fsa", "File > Save As...")` is `> 0`.
  - `Score("xyz", "File > Save As...")` is `-1`.
  - `Score("SAVE", "File > Save")` equals `Score("save", "File > Save")` (case-insensitive).
  - `Score("op", "File > Open") > Score("op", "File > Stop")` (word-start beats mid-word).
  - `Score("save", "File > Save") > Score("save", "File > Save All Open Files")` (tighter/shorter wins).
  - `Score("", "anything")` is `0` (empty query matches everything, neutral score).
- [ ] **Step 2: Run** `dotnet test --filter FuzzyMatcherTests`. Expected: FAIL (type not defined).
- [ ] **Step 3: Implement** `MenuCommand`, `IMenuProvider`, `FuzzyMatcher.Score`: case-insensitive subsequence match; bonuses for matches at word starts (after space, `>`, start) and for consecutive matches; small penalty for text length.
- [ ] **Step 4: Run tests.** Expected: all PASS.
- [ ] **Step 5: Commit** `feat: add menu command model and fuzzy matcher`.

---

### Task 3: Win32MenuProvider

**Files:**
- Create: `src/MenuSearch.Core/Native/NativeMethods.txt` (add: `GetMenu`, `GetMenuItemCount`, `GetMenuItemInfo`, `GetSubMenu`, `SendMessageTimeout`, `PostMessage`, `IsWindow`), `src/MenuSearch.Core/Win32MenuProvider.cs`
- Test: `tests/MenuSearch.Core.Tests/TestMenuWindow.cs`, `tests/MenuSearch.Core.Tests/Win32MenuProviderTests.cs`

**Interfaces:**
- Consumes: `MenuCommand`, `IMenuProvider` (Task 2).
- Produces: `public sealed class Win32MenuProvider : IMenuProvider`. Reads `GetMenu(hwnd)`; returns an empty list if the window has no menu bar.
- Test helper: `TestMenuWindow : IDisposable` built from a nested spec (`TestMenuWindow.Create(params MenuSpec[] top)` where `MenuSpec(string Text, uint Id = 0, bool Disabled = false, MenuSpec[]? Children = null)` and `MenuSpec.Separator`), runs a message pump on its own thread, exposes `IntPtr Hwnd`, `IReadOnlyList<uint> CommandsReceived`, `IReadOnlyList<IntPtr> InitMenuPopupReceived`.

- [ ] **Step 1: Build `TestMenuWindow`** (register window class with a managed WndProc, record `WM_COMMAND` ids and `WM_INITMENUPOPUP` handles, own HMENU built with `CreateMenu`/`AppendMenu`). Test it with one smoke test that the window's `GetMenu` is non-zero.
- [ ] **Step 2: Write failing tests** in `Win32MenuProviderTests`:
  - `Reads_nested_menu_paths`: `File > Open` (id 1), `File > Save As...\tCtrl+Shift+S` (id 2) yield paths `["File","Open"]` and `["File","Save As..."]` with `Shortcut == "Ctrl+Shift+S"`.
  - `Strips_mnemonics`: `&File` -> `File`; `Save && Exit` -> `Save & Exit` (Review Focus 1).
  - `Skips_disabled_separators_and_submenu_only_items`: only enabled leaf items are returned.
  - `Skips_items_without_text`: an owner-draw/bitmap item (`MF_OWNERDRAW`/`MF_BITMAP`, no string) is not returned and does not throw (Review Focus 2).
  - `Invoke_posts_WM_COMMAND`: invoking the `Open` command results in `CommandsReceived` containing id 1 within 1s, and `Invoke()` returns `true`.
  - `Invoke_returns_false_when_window_closed`: dispose the window, then `Invoke()` returns `false` (Review Focus 4).
  - `Window_without_menu_returns_empty`.
  - `Sends_WM_INITMENUPOPUP_before_reading_submenus`: `InitMenuPopupReceived` is non-empty after `GetCommands` (lazy-population support).
  - `Large_menu_scans_quickly`: 5,000 items under one submenu scan in under 2 seconds (Review Focus 3).
- [ ] **Step 2b: Run** `dotnet test --filter Win32MenuProviderTests`. Expected: FAIL.
- [ ] **Step 3: Implement `Win32MenuProvider.GetCommands(IntPtr hwnd, CancellationToken ct)`:** recursive walk with `GetMenuItemInfo` (fetch type, state, id, text, submenu); before reading each submenu, `SendMessageTimeout(hwnd, WM_INITMENUPOPUP, hSub, index, SMTO_ABORTIFHUNG, 200ms)`; split text on first `\t`; replace `&&` with a placeholder, strip single `&`, restore `&`; honor `ct` in the loop. Each `MenuCommand.Invoke` does `PostMessage(hwnd, WM_COMMAND, MAKEWPARAM(id, 0), 0)` and returns `IsWindow(hwnd)`.
- [ ] **Step 4: Run tests.** Expected: all PASS. If `WM_INITMENUPOPUP` causes a visible side effect in a real app during Task 7, gate it behind a constructor flag defaulting to the behaviour that works and note it.
- [ ] **Step 5: Commit** `feat: win32 menu provider`.

---

### Task 4: TargetWindowResolver and elevation check

**Files:**
- Create: `src/MenuSearch.Core/TargetWindowResolver.cs`, `src/MenuSearch.Core/ProcessElevation.cs` (add to `NativeMethods.txt`: `EnumWindows`, `GetWindowThreadProcessId`, `IsWindowVisible`, `GetWindowTextLength`, `GetClassName`, `GetWindowLong`, `DwmGetWindowAttribute`, `OpenProcess`, `OpenProcessToken`, `GetTokenInformation`)
- Test: `tests/MenuSearch.Core.Tests/TargetWindowResolverTests.cs`

**Interfaces:**
- Produces:
  - `public sealed record WindowInfo(IntPtr Hwnd, uint ProcessId, string ClassName, string Title, bool IsVisible, bool IsCloaked, bool IsToolWindow);`
  - `public static class TargetWindowResolver { public static IntPtr Pick(IEnumerable<WindowInfo> zOrderTopFirst, ISet<uint> excludedProcessIds); public static IntPtr Resolve(); }` — `Pick` is pure and returns `IntPtr.Zero` if nothing qualifies; `Resolve` enumerates real top-level windows in z-order, excludes the current process and the `Microsoft.CmdPal.UI` process, then calls `Pick`.
  - `public static class ProcessElevation { public static bool IsElevated(uint processId); public static bool CurrentProcessIsElevated(); }`

- [ ] **Step 1: Write failing tests** for `Pick` using hand-built `WindowInfo` lists:
  - Skips windows in excluded process ids; returns the first remaining normal window.
  - Skips invisible, cloaked, tool-window, empty-title windows.
  - Skips shell windows with class `Shell_TrayWnd`, `Progman`, `WorkerW`.
  - Returns `IntPtr.Zero` for an empty or all-skipped list.
- [ ] **Step 2: Run** `--filter TargetWindowResolverTests`. Expected: FAIL.
- [ ] **Step 3: Implement `Pick`, `Resolve` and `ProcessElevation`.** `Resolve` verifies by name that the Command Palette process is `Microsoft.CmdPal.UI` (check on the installed 0.13; adjust the name if different) and documents the check.
- [ ] **Step 4: Run tests.** Expected: PASS.
- [ ] **Step 5: Manual check:** a throwaway console snippet or test-only `[Fact(Skip=...)]` that, with Notepad open behind another window, prints the picked window's title. Expected: Notepad's window title.
- [ ] **Step 6: Commit** `feat: target window resolver and elevation check`.

---

### Task 5: UiaMenuProvider

**Files:**
- Create: `src/MenuSearch.Core/UiaMenuProvider.cs`
- Test: `tests/MenuSearch.Core.Tests/UiaMenuProviderTests.cs`

**Interfaces:**
- Consumes: `MenuCommand`, `IMenuProvider`.
- Produces: `public sealed class UiaMenuProvider : IMenuProvider`. Finds the window's `MenuBar` element, walks `MenuItem` children recursively, expands items with `ExpandCollapsePattern` to read submenus and collapses them again, skips disabled items and items that only open a submenu, uses `InvokePattern` for leaves. Returns an empty list if no `MenuBar`.

- [ ] **Step 1: Write failing tests** using a WinForms `Form` with a `MenuStrip` (no Win32 HMENU) on an STA thread:
  - `Reads_menustrip_paths`: `File > Open`, `File > Save As...` produce those paths.
  - `Skips_disabled_items`.
  - `Invoke_clicks_item`: invoking `Open` fires its `Click` handler within 1s and returns `true`.
  - `Window_without_menubar_returns_empty`.
  - `Invoke_returns_false_when_window_closed`.
  - `Strips_mnemonic_markers_from_names`: UIA name `&File` style input is cleaned the same way as Win32.
- [ ] **Step 2: Run** `--filter UiaMenuProviderTests`. Expected: FAIL.
- [ ] **Step 3: Implement** `UiaMenuProvider` with FlaUI.UIA3 (`UIA3Automation.FromHandle(hwnd)`); respect `CancellationToken`; apply a per-window timeout (2s) so a stuck app cannot block the scan; share the label-cleaning helper with `Win32MenuProvider` by moving it into an internal static `MenuText.Clean(string raw, out string? shortcut)` (refactor Task 3 to use it; Task 3 tests must stay green).
- [ ] **Step 4: Run all tests.** Expected: PASS.
- [ ] **Step 5: Commit** `feat: uia menu provider`.

---

### Task 6: CompositeMenuProvider and MenuInvoker

**Files:**
- Create: `src/MenuSearch.Core/CompositeMenuProvider.cs`, `src/MenuSearch.Core/MenuInvoker.cs` (add to `NativeMethods.txt`: `SetForegroundWindow`, `ShowWindow`, `IsIconic`)
- Test: `tests/MenuSearch.Core.Tests/CompositeMenuProviderTests.cs`

**Interfaces:**
- Consumes: `IMenuProvider`, `MenuCommand`, `ProcessElevation`.
- Produces:
  - `public sealed class CompositeMenuProvider : IMenuProvider { public CompositeMenuProvider(IMenuProvider primary, IMenuProvider fallback); }` — returns primary's list unless it is empty, then fallback's.
  - `public enum ScanStatus { Ok, NoWindow, Elevated, NoMenus }` and `public sealed record ScanResult(ScanStatus Status, IReadOnlyList<MenuCommand> Commands)`.
  - `public static class MenuScanner { public static ScanResult Scan(IntPtr hwnd, IMenuProvider provider, CancellationToken ct); }` — `NoWindow` for `IntPtr.Zero`, `Elevated` when the target is elevated and the current process is not, `NoMenus` when the provider returns nothing.
  - `public static class MenuInvoker { public static bool Invoke(IntPtr hwnd, MenuCommand command); }` — restores/foregrounds the window (best effort), calls `command.Invoke()`, returns its result.

- [ ] **Step 1: Write failing tests** with fake `IMenuProvider` implementations:
  - Composite uses fallback only when primary is empty; never calls fallback when primary has items.
  - `Scan` returns `NoWindow` for `IntPtr.Zero`, `NoMenus` for empty provider output, `Ok` with commands otherwise (elevation branch is checked by a `[Fact]` using a stubbed elevation delegate injected via an optional parameter).
- [ ] **Step 2: Run** `--filter CompositeMenuProviderTests`. Expected: FAIL.
- [ ] **Step 3: Implement** the types above. `MenuInvoker` must not throw if `SetForegroundWindow` fails.
- [ ] **Step 4: Run all tests.** Expected: PASS.
- [ ] **Step 5: Commit** `feat: composite provider, scanner and invoker`.

---

### Task 7: Wire the extension page, verify in real apps

**Files:**
- Modify: `src/MenuSearch/MenuSearchCommandsProvider.cs`
- Create: `src/MenuSearch/Pages/MenuSearchPage.cs`, `src/MenuSearch/Commands/InvokeMenuCommand.cs`, `README.md`

**Interfaces:**
- Consumes: `TargetWindowResolver.Resolve()`, `CompositeMenuProvider(new Win32MenuProvider(), new UiaMenuProvider())`, `MenuScanner.Scan`, `FuzzyMatcher.Score`, `MenuInvoker.Invoke`.
- Produces:
  - `MenuSearchPage : DynamicListPage` — on first `GetItems()` after being opened it resolves the target window, sets `IsLoading = true`, scans on a background task, then calls `RaiseItemsChanged()`; `UpdateSearchText(string oldSearch, string newSearch)` re-filters the cached scan result by `FuzzyMatcher.Score` (descending, ties keep menu order); empty search lists everything in menu order. Each item is `ListItem` with `Title` = last path segment, `Subtitle` = full `DisplayPath`, and a shortcut tag when present; empty-state items for `NoWindow`, `Elevated`, `NoMenus` with the messages "No app window found", "Target app is running as administrator", "This app doesn't expose menus".
  - `InvokeMenuCommand : InvokableCommand` — `Invoke()` runs `MenuInvoker.Invoke`, returns `CommandResult.Dismiss()` on success and `CommandResult.ShowToast("Menu item no longer available")` (keeping the palette open) on failure (Review Focus 4, 5).
  - Top-level command title "Search Menu Items".

- [ ] **Step 1: Add temporary logging** in `GetItems()` (timestamp + search text) to learn how Command Palette calls it on open versus on typing; use that to decide the "rescan on open" trigger (e.g. scan when `GetItems` is called with empty search and the previous scan is older than a few seconds, or when the template offers an explicit page-open hook). Remove the logging afterwards and record the finding in a short comment on `MenuSearchPage`.
- [ ] **Step 2: Implement** `MenuSearchPage`, `InvokeMenuCommand`, and the provider wiring as specified above.
- [ ] **Step 3: Build, deploy, Reload in Command Palette.** Expected: build succeeds, "Search Menu Items" appears.
- [ ] **Step 4: Manual verification matrix**, one line of result per app, noted in `README.md`:
  - Registry Editor (classic Win32 HMENU): search "find", pick it, Find dialog opens.
  - Notepad: results appear (UIA or Win32), pick "Save As", dialog opens.
  - File Explorer or a WinUI app: result or the "doesn't expose menus" message, never a blank list or a crash.
  - An app run as administrator: "Target app is running as administrator" message.
  - Open palette twice in different apps: second scan shows the second app's menus, not the first's.
  - Close the target app, then pick a stale result: toast "Menu item no longer available".
  - Palette stays responsive while a large menu scans.
- [ ] **Step 5: Write `README.md`**: what it does, build and sideload steps, Reload command, known limits (Risk 2 apps: Office ribbon, Chrome, Firefox, most Electron apps; admin apps), the verification matrix results.
- [ ] **Step 6: Commit** `feat: menu search page wired into command palette`.

---

## Self-Review

- **Spec coverage:** target resolver (T4), Win32 provider with `WM_INITMENUPOPUP` and `WM_COMMAND` (T3), UIA fallback (T5), composite/elevated/empty states (T6), dynamic list page with off-thread scan, fuzzy filter, shortcut hint, subtitle path, rescan on open, toast on stale handle (T7), skip disabled/separators/submenu-only (T3, T5), no cache/curated/keystroke (not built). Spec's fallback watcher is not planned; add only if the z-order resolver proves unreliable in Task 7's matrix.
- **Types:** `MenuCommand`, `IMenuProvider`, `ScanResult`, `ScanStatus`, `WindowInfo`, `MenuText.Clean` names are consistent across tasks.
- **Proportion:** code appears only as signatures and assertions.
