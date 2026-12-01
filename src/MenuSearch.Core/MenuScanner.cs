using Windows.Win32;
using Windows.Win32.Foundation;

namespace MenuSearch.Core;

public enum ScanStatus
{
    Ok,
    NoWindow,
    Elevated,
    NoMenus,
}

public sealed record ScanResult(ScanStatus Status, IReadOnlyList<MenuCommand> Commands);

public static unsafe class MenuScanner
{
    /// <param name="blockedByElevation">
    /// Overrides the default check (target process elevated while we are not). Mainly for tests.
    /// </param>
    public static ScanResult Scan(
        IntPtr hwnd,
        IMenuProvider provider,
        CancellationToken ct,
        Func<IntPtr, bool>? blockedByElevation = null)
    {
        if (hwnd == IntPtr.Zero)
        {
            return new ScanResult(ScanStatus.NoWindow, []);
        }

        if ((blockedByElevation ?? IsBlockedByElevation)(hwnd))
        {
            return new ScanResult(ScanStatus.Elevated, []);
        }

        var commands = provider.GetCommands(hwnd, ct);
        return commands.Count == 0
            ? new ScanResult(ScanStatus.NoMenus, [])
            : new ScanResult(ScanStatus.Ok, commands);
    }

    private static bool IsBlockedByElevation(IntPtr hwnd)
    {
        uint processId;
        _ = PInvoke.GetWindowThreadProcessId(new HWND(hwnd), &processId);
        return processId != 0 && ProcessElevation.IsElevated(processId) && !ProcessElevation.CurrentProcessIsElevated();
    }
}
