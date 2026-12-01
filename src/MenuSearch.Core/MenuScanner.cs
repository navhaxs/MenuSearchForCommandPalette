using Windows.Win32;
using Windows.Win32.Foundation;

namespace MenuSearch.Core;

public enum ScanStatus
{
    Ok,
    NoWindow,
    Elevated,
    NoMenus,

    /// <summary>No classic menu and no saved scan: the menus can only be read by opening them, which the user must ask for.</summary>
    NeedsScan,
}

public enum ScanSource
{
    None,
    Win32,
    Cache,
}

public sealed record ScanResult(ScanStatus Status, IReadOnlyList<MenuCommand> Commands, ScanSource Source = ScanSource.None);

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

    /// <summary>
    /// Reads classic Win32 menus (instant, silent). When the window has none, uses a saved scan of the app if there is
    /// one; otherwise reports <see cref="ScanStatus.NeedsScan"/> without opening anything in the app.
    /// </summary>
    public static ScanResult ScanQuick(
        IntPtr hwnd,
        IMenuProvider win32,
        MenuCache cache,
        Func<IntPtr, string?> executableOf,
        CancellationToken ct,
        Func<IntPtr, bool>? blockedByElevation = null)
    {
        var first = Scan(hwnd, win32, ct, blockedByElevation);
        if (first.Status == ScanStatus.Ok)
        {
            return first with { Source = ScanSource.Win32 };
        }

        if (first.Status != ScanStatus.NoMenus)
        {
            return first;
        }

        var exe = executableOf(hwnd);
        if (exe is null)
        {
            return first;
        }

        var saved = cache.Load(exe);
        if (saved is null)
        {
            return new ScanResult(ScanStatus.NeedsScan, []);
        }

        return saved.Count == 0
            ? new ScanResult(ScanStatus.NoMenus, [], ScanSource.Cache)
            : new ScanResult(
                ScanStatus.Ok,
                [.. saved.Select(c => UiaMenuProvider.CreateCommand(hwnd, c.Path, c.Shortcut))],
                ScanSource.Cache);
    }

    private static bool IsBlockedByElevation(IntPtr hwnd)
    {
        uint processId;
        _ = PInvoke.GetWindowThreadProcessId(new HWND(hwnd), &processId);
        return processId != 0 && ProcessElevation.IsElevated(processId) && !ProcessElevation.CurrentProcessIsElevated();
    }
}
