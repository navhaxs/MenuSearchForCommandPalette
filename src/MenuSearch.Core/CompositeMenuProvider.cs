namespace MenuSearch.Core;

/// <summary>Uses the primary provider's commands, or the fallback's only when the primary finds none.</summary>
public sealed class CompositeMenuProvider(IMenuProvider primary, IMenuProvider fallback) : IMenuProvider
{
    public IReadOnlyList<MenuCommand> GetCommands(IntPtr hwnd, CancellationToken ct)
    {
        var commands = primary.GetCommands(hwnd, ct);
        return commands.Count > 0 ? commands : fallback.GetCommands(hwnd, ct);
    }
}
