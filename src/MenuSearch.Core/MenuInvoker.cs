using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace MenuSearch.Core;

public static class MenuInvoker
{
    /// <summary>Best-effort restore and focus of the target window, then run the command. Never throws for focus failures.</summary>
    public static bool Invoke(IntPtr hwnd, MenuCommand command)
    {
        var window = new HWND(hwnd);
        if (PInvoke.IsIconic(window))
        {
            PInvoke.ShowWindow(window, SHOW_WINDOW_CMD.SW_RESTORE);
        }

        PInvoke.SetForegroundWindow(window);
        return command.Invoke();
    }
}
