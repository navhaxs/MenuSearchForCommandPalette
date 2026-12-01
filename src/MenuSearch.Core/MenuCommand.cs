namespace MenuSearch.Core;

/// <summary>
/// One runnable menu item of a target app. <see cref="Invoke"/> returns false when the
/// window or item is gone or the call failed.
/// </summary>
public sealed record MenuCommand(IReadOnlyList<string> Path, string? Shortcut, Func<bool> Invoke)
{
    public string DisplayPath => string.Join(" > ", Path);
}

public interface IMenuProvider
{
    IReadOnlyList<MenuCommand> GetCommands(IntPtr hwnd, CancellationToken ct);
}
