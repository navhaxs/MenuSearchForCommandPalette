using System.Diagnostics;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Input.KeyboardAndMouse;

namespace MenuSearch.Core;

/// <summary>
/// Reading menus through UI Automation can activate the target app (for example Qt apps open real popups), which
/// takes keyboard focus away from Command Palette: the user's typing and Enter then go to the app instead.
/// This remembers the palette window before a scan and hands focus back afterwards.
/// </summary>
public static unsafe class FocusGuard
{
    private const string CommandPaletteProcessName = "Microsoft.CmdPal.UI";

    /// <summary>The foreground window if it belongs to Command Palette, otherwise <see cref="IntPtr.Zero"/>.</summary>
    public static IntPtr CapturePaletteWindow()
    {
        var foreground = PInvoke.GetForegroundWindow();
        if (foreground.IsNull)
        {
            return IntPtr.Zero;
        }

        uint processId;
        _ = PInvoke.GetWindowThreadProcessId(foreground, &processId);
        foreach (var process in Process.GetProcessesByName(CommandPaletteProcessName))
        {
            var isPalette = process.Id == processId;
            process.Dispose();
            if (isPalette)
            {
                return (IntPtr)foreground.Value;
            }
        }

        return IntPtr.Zero;
    }

    /// <summary>
    /// True while the Command Palette window is shown (visible and not cloaked). Command Palette hides by cloaking its
    /// window, so this is how a closed palette is told apart from an open one.
    /// </summary>
    public static bool IsPaletteVisible()
    {
        var processIds = new HashSet<uint>();
        foreach (var process in Process.GetProcessesByName(CommandPaletteProcessName))
        {
            processIds.Add((uint)process.Id);
            process.Dispose();
        }

        if (processIds.Count == 0)
        {
            return false;
        }

        var visible = false;
        PInvoke.EnumWindows(
            (hwnd, lParam) =>
            {
                uint processId;
                _ = PInvoke.GetWindowThreadProcessId(hwnd, &processId);
                if (!processIds.Contains(processId) || !PInvoke.IsWindowVisible(hwnd))
                {
                    return true;
                }

                var title = stackalloc char[64];
                var length = PInvoke.GetWindowText(hwnd, title, 64);
                if (new ReadOnlySpan<char>(title, length).SequenceEqual("Command Palette"))
                {
                    uint cloaked = 0;
                    PInvoke.DwmGetWindowAttribute(hwnd, Windows.Win32.Graphics.Dwm.DWMWINDOWATTRIBUTE.DWMWA_CLOAKED, &cloaked, sizeof(uint));
                    visible |= cloaked == 0;
                }

                return true;
            },
            0);
        return visible;
    }

    /// <summary>
    /// Whether to bring <paramref name="app"/> to the front: not when it already is, and not when the front window is
    /// another window of the same app (for example an About dialog the command just opened), which must keep focus.
    /// </summary>
    public static bool ShouldRestore(IntPtr foreground, IntPtr app, Func<IntPtr, uint> processIdOf)
    {
        if (app == IntPtr.Zero || foreground == app)
        {
            return false;
        }

        if (foreground == IntPtr.Zero)
        {
            return true;
        }

        var frontProcess = processIdOf(foreground);
        return frontProcess == 0 || frontProcess != processIdOf(app);
    }

    /// <summary>After a command ran: bring the app back to the front unless it, or a dialog it opened, already is.</summary>
    public static bool RestoreToApp(IntPtr app)
    {
        var foreground = (IntPtr)PInvoke.GetForegroundWindow().Value;
        return !ShouldRestore(foreground, app, ProcessIdOf) || Restore(app);
    }

    private static uint ProcessIdOf(IntPtr window)
    {
        uint processId;
        _ = PInvoke.GetWindowThreadProcessId(new HWND(window), &processId);
        return processId;
    }

    /// <summary>Best effort: makes <paramref name="window"/> the foreground window again. Returns whether it is now.</summary>
    public static bool Restore(IntPtr window)
    {
        if (window == IntPtr.Zero || !PInvoke.IsWindow(new HWND(window)))
        {
            return false;
        }

        var target = new HWND(window);
        if (PInvoke.GetForegroundWindow() == target)
        {
            return true;
        }

        // A background process may not call SetForegroundWindow directly. SwitchToThisWindow is allowed to, and
        // a synthetic Alt key press (which makes Windows treat us as having had input) is the fallback.
        PInvoke.SwitchToThisWindow(target, false);
        if (PInvoke.GetForegroundWindow() == target)
        {
            return true;
        }

        PInvoke.keybd_event((byte)VIRTUAL_KEY.VK_MENU, 0, 0, 0);
        PInvoke.keybd_event((byte)VIRTUAL_KEY.VK_MENU, 0, KEYBD_EVENT_FLAGS.KEYEVENTF_KEYUP, 0);
        PInvoke.SetForegroundWindow(target);
        return PInvoke.GetForegroundWindow() == target;
    }
}
