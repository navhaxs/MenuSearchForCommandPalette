using System.Diagnostics;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.UIA3;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace MenuSearch.Core;

/// <summary>
/// Fallback for windows with no Win32 menu bar (WPF, WinUI, WinForms MenuStrip, ...): walks the UI Automation
/// MenuBar. Submenus are expanded to be read (this can be visible in the target app) and collapsed afterwards.
/// Invoking re-resolves the item by its path, so a changed menu can never run the wrong command.
/// </summary>
public sealed class UiaMenuProvider(TimeSpan? scanBudget = null) : IMenuProvider
{
    private static readonly TimeSpan DefaultScanBudget = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan ExpandWait = TimeSpan.FromMilliseconds(300);

    public IReadOnlyList<MenuCommand> GetCommands(IntPtr hwnd, CancellationToken ct)
    {
        var results = new List<MenuCommand>();
        try
        {
            using var automation = new UIA3Automation();
            var bar = FindMenuBar(automation.FromHandle(hwnd));
            if (bar is null)
            {
                return results;
            }

            Walk(hwnd, bar, [], results, Stopwatch.StartNew(), scanBudget ?? DefaultScanBudget, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Window vanished or the app does not answer UIA: return what was read so far.
        }

        return results;
    }

    /// <summary>The app's menu bar, not the title bar's system-menu bar.</summary>
    /// <summary>A command for a remembered menu path, bound to <paramref name="hwnd"/>; it is looked up again when run.</summary>
    public static MenuCommand CreateCommand(IntPtr hwnd, IReadOnlyList<string> path, string? shortcut)
    {
        var fullPath = path.ToArray();
        return new MenuCommand(fullPath, shortcut, () => InvokeByPath(hwnd, fullPath));
    }

    private static AutomationElement? FindMenuBar(AutomationElement window)
        => window.FindFirstDescendant(cf => cf.ByControlType(ControlType.MenuBar).And(cf.ByAutomationId("SystemMenuBar").Not()));

    /// <summary>
    /// Menu items directly under <paramref name="parent"/>. An expanded item exposes its sub-items inside an
    /// intermediate Menu element, so look through those too.
    /// </summary>
    private static AutomationElement[] MenuItems(AutomationElement parent)
    {
        var items = new List<AutomationElement>();
        foreach (var child in parent.FindAllChildren())
        {
            var type = child.ControlType;
            if (type == ControlType.MenuItem)
            {
                items.Add(child);
            }
            else if (type == ControlType.Menu)
            {
                items.AddRange(child.FindAllChildren(cf => cf.ByControlType(ControlType.MenuItem)));
            }
        }

        return [.. items];
    }

    private static void Walk(IntPtr hwnd, AutomationElement parent, List<string> path, List<MenuCommand> results, Stopwatch clock, TimeSpan budget, CancellationToken ct)
    {
        foreach (var item in MenuItems(parent))
        {
            ct.ThrowIfCancellationRequested();
            if (clock.Elapsed > budget)
            {
                return;
            }

            if (!item.IsEnabled)
            {
                continue;
            }

            var label = MenuText.Clean(item.Name ?? string.Empty, out var shortcut);
            if (label.Length == 0)
            {
                continue;
            }

            // An item that can expand but exposes no children is a menu we cannot read, not a command.
            var children = Children(item, out var expanded);
            try
            {
                path.Add(label);
                if (children.Length > 0)
                {
                    Walk(hwnd, item, path, results, clock, budget, ct);
                }
                else if (item.Patterns.Invoke.IsSupported && !item.Patterns.ExpandCollapse.IsSupported)
                {
                    var fullPath = path.ToArray();
                    var accelerator = item.Properties.AcceleratorKey.ValueOrDefault;
                    results.Add(new MenuCommand(
                        fullPath,
                        shortcut ?? (string.IsNullOrWhiteSpace(accelerator) ? null : accelerator),
                        () => InvokeByPath(hwnd, fullPath)));
                }

                path.RemoveAt(path.Count - 1);
            }
            finally
            {
                // Never leave a menu open in the target app, even when cancelled or on error.
                if (expanded)
                {
                    Collapse(item);
                }
            }
        }
    }

    private static void Collapse(AutomationElement item)
    {
        try
        {
            item.Patterns.ExpandCollapse.PatternOrDefault?.Collapse();
        }
        catch (Exception)
        {
            // best effort
        }
    }

    /// <summary>Menu items under <paramref name="item"/>, expanding it first if it exposes none yet.</summary>
    private static AutomationElement[] Children(AutomationElement item, out bool expanded)
    {
        expanded = false;
        var children = MenuItems(item);
        var expand = item.Patterns.ExpandCollapse.PatternOrDefault;
        if (children.Length > 0 || expand is null)
        {
            return children;
        }

        expand.Expand();
        expanded = true;
        var clock = Stopwatch.StartNew();
        do
        {
            children = MenuItems(item);
            if (children.Length > 0)
            {
                break;
            }

            Thread.Sleep(30);
        }
        while (clock.Elapsed < ExpandWait);

        return children;
    }

    private static bool InvokeByPath(IntPtr hwnd, string[] path)
    {
        Diagnostics.Log($"uia invoke start path='{string.Join(" > ", path)}'");
        if (!PInvoke.IsWindow(new HWND(hwnd)))
        {
            Diagnostics.Log("uia invoke: window gone");
            return false;
        }

        var expandedItems = new List<AutomationElement>();
        try
        {
            using var automation = new UIA3Automation();
            var current = FindMenuBar(automation.FromHandle(hwnd));
            for (var depth = 0; current is not null && depth < path.Length; depth++)
            {
                var item = MenuItems(current).FirstOrDefault(i => MenuText.Clean(i.Name ?? string.Empty, out _) == path[depth]);
                if (item is null || !item.IsEnabled)
                {
                    Diagnostics.Log($"uia invoke: depth {depth} '{path[depth]}' {(item is null ? "not found" : "disabled")}");
                    return false;
                }

                if (depth == path.Length - 1)
                {
                    var invoke = item.Patterns.Invoke.PatternOrDefault;
                    if (invoke is null)
                    {
                        Diagnostics.Log("uia invoke: leaf has no Invoke pattern");
                        return false;
                    }

                    invoke.Invoke();
                    Diagnostics.Log("uia invoke: Invoke() returned");
                    return true;
                }

                var opened = Children(item, out var expanded);
                Diagnostics.Log($"uia invoke: depth {depth} '{path[depth]}' expanded={expanded} children={opened.Length}");
                if (expanded)
                {
                    expandedItems.Add(item);
                }

                current = item;
            }

            return false;
        }
        catch (Exception ex)
        {
            Diagnostics.Log($"uia invoke failed: {ex.GetType().Name}: {ex.Message}");
            return false;
        }
        finally
        {
            // A menu opened on the way to the item must not stay open when the item is missing or the call fails.
            foreach (var item in Enumerable.Reverse(expandedItems))
            {
                Collapse(item);
            }
        }
    }
}
