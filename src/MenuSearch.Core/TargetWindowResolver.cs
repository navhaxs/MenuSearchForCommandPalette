using System.Diagnostics;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using Windows.Win32.UI.WindowsAndMessaging;

namespace MenuSearch.Core;

public sealed record WindowInfo(
    IntPtr Hwnd,
    uint ProcessId,
    string ClassName,
    string Title,
    bool IsVisible,
    bool IsCloaked,
    bool IsToolWindow,
    bool IsTopmost = false,
    IntPtr RootOwner = default);

/// <summary>
/// Finds the window the user was in before Command Palette opened: the first qualifying window in
/// z-order, skipping Command Palette's own process and the extension's own process.
/// </summary>
public static unsafe class TargetWindowResolver
{
    private const string CommandPaletteProcessName = "Microsoft.CmdPal.UI";

    private static readonly HashSet<string> ShellClasses = ["Shell_TrayWnd", "Shell_SecondaryTrayWnd", "Progman", "WorkerW"];

    /// <summary>
    /// Pure selection logic: the first normal, visible, titled, non-shell window of a non-excluded process.
    /// Always-on-top windows (picture-in-picture, pinned notes) are only chosen when nothing else qualifies.
    /// An owned dialog resolves to its root owner, because the menu belongs to the main window.
    /// </summary>
    public static IntPtr Pick(IEnumerable<WindowInfo> zOrderTopFirst, ISet<uint> excludedProcessIds)
    {
        var candidates = zOrderTopFirst.Where(window =>
            !excludedProcessIds.Contains(window.ProcessId)
            && window.IsVisible
            && !window.IsCloaked
            && !window.IsToolWindow
            && window.Title.Length > 0
            && !ShellClasses.Contains(window.ClassName)).ToList();

        var chosen = candidates.FirstOrDefault(window => !window.IsTopmost) ?? candidates.FirstOrDefault();
        if (chosen is null)
        {
            return IntPtr.Zero;
        }

        return chosen.RootOwner != IntPtr.Zero ? chosen.RootOwner : chosen.Hwnd;
    }

    /// <summary>Enumerates real top-level windows in z-order and picks the target. Returns <see cref="IntPtr.Zero"/> if none.</summary>
    public static IntPtr Resolve()
    {
        var excluded = new HashSet<uint> { (uint)Environment.ProcessId };
        foreach (var process in Process.GetProcessesByName(CommandPaletteProcessName))
        {
            excluded.Add((uint)process.Id);
            process.Dispose();
        }

        var windows = new List<WindowInfo>();
        PInvoke.EnumWindows(
            (hwnd, _) =>
            {
                windows.Add(Describe(hwnd));
                return true;
            },
            0);

        var picked = Pick(windows, excluded);
        if (Diagnostics.Enabled)
        {
            var foreground = PInvoke.GetForegroundWindow();
            var top = windows
                .Where(w => w.IsVisible && !w.IsCloaked && !w.IsToolWindow && w.Title.Length > 0)
                .Take(6)
                .Select(w => $"{w.Hwnd}:'{(w.Title.Length > 24 ? w.Title[..24] : w.Title)}':pid{w.ProcessId}{(w.IsTopmost ? ":TOPMOST" : string.Empty)}{(excluded.Contains(w.ProcessId) ? ":excluded" : string.Empty)}");
            Diagnostics.Log($"resolve -> {picked}; foreground={(IntPtr)foreground.Value}; z-order: {string.Join(" | ", top)}");
        }

        return picked;
    }

    private static WindowInfo Describe(HWND hwnd)
    {
        uint processId;
        _ = PInvoke.GetWindowThreadProcessId(hwnd, &processId);

        var className = ReadString(hwnd, className: true);
        var title = ReadString(hwnd, className: false);

        uint cloaked = 0;
        PInvoke.DwmGetWindowAttribute(hwnd, DWMWINDOWATTRIBUTE.DWMWA_CLOAKED, &cloaked, sizeof(uint));

        var exStyle = (uint)PInvoke.GetWindowLong(hwnd, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE);
        var isTool = (exStyle & (uint)WINDOW_EX_STYLE.WS_EX_TOOLWINDOW) != 0;
        var isTopmost = (exStyle & (uint)WINDOW_EX_STYLE.WS_EX_TOPMOST) != 0;

        var rootOwner = PInvoke.GetAncestor(hwnd, GET_ANCESTOR_FLAGS.GA_ROOTOWNER);
        var owner = rootOwner == hwnd ? IntPtr.Zero : (IntPtr)rootOwner.Value;

        return new WindowInfo(hwnd, processId, className, title, PInvoke.IsWindowVisible(hwnd), cloaked != 0, isTool, isTopmost, owner);
    }

    private static string ReadString(HWND hwnd, bool className)
    {
        const int Capacity = 256;
        var buffer = stackalloc char[Capacity];
        var length = className
            ? PInvoke.GetClassName(hwnd, buffer, Capacity)
            : PInvoke.GetWindowText(hwnd, buffer, Capacity);
        return length > 0 ? new string(buffer, 0, length) : string.Empty;
    }
}
