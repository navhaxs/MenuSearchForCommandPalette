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
