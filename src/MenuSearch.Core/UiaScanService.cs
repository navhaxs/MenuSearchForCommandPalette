namespace MenuSearch.Core;

public static class UiaScanService
{
    /// <summary>
    /// Reads the app's menus with <paramref name="uia"/> (which opens each menu briefly) and saves them, even when
    /// there are none, so the app is not offered a scan again. Returns the number of commands found.
    /// </summary>
    public static int ScanAndCache(IntPtr hwnd, string exePath, IMenuProvider uia, MenuCache cache, CancellationToken ct)
    {
        var commands = uia.GetCommands(hwnd, ct);
        cache.Save(exePath, [.. commands.Select(c => new CachedCommand([.. c.Path], c.Shortcut))]);
        return commands.Count;
    }
}
