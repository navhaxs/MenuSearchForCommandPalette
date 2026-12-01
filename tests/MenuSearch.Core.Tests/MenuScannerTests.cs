using Xunit;

namespace MenuSearch.Core.Tests;

public class MenuScannerTests
{
    private sealed class FakeProvider(params MenuCommand[] commands) : IMenuProvider
    {
        public int Calls { get; private set; }

        public IReadOnlyList<MenuCommand> GetCommands(IntPtr hwnd, CancellationToken ct)
        {
            Calls++;
            return commands;
        }
    }

    private static MenuCommand Command(string name, bool result = true) => new([name], null, () => result);

    private static readonly IntPtr SomeWindow = new(42);

    [Fact]
    public void Scan_reports_NoWindow_for_zero_handle_without_calling_provider()
    {
        var provider = new FakeProvider(Command("x"));

        var result = MenuScanner.Scan(IntPtr.Zero, provider, CancellationToken.None);

        Assert.Equal(ScanStatus.NoWindow, result.Status);
        Assert.Empty(result.Commands);
        Assert.Equal(0, provider.Calls);
    }

    [Fact]
    public void Scan_reports_Elevated_without_calling_provider()
    {
        var provider = new FakeProvider(Command("x"));

        var result = MenuScanner.Scan(SomeWindow, provider, CancellationToken.None, blockedByElevation: _ => true);

        Assert.Equal(ScanStatus.Elevated, result.Status);
        Assert.Empty(result.Commands);
        Assert.Equal(0, provider.Calls);
    }

    [Fact]
    public void Scan_reports_NoMenus_when_provider_returns_nothing()
    {
        var result = MenuScanner.Scan(SomeWindow, new FakeProvider(), CancellationToken.None, blockedByElevation: _ => false);

        Assert.Equal(ScanStatus.NoMenus, result.Status);
        Assert.Empty(result.Commands);
    }

    [Fact]
    public void Scan_reports_Ok_with_commands()
    {
        var result = MenuScanner.Scan(SomeWindow, new FakeProvider(Command("a"), Command("b")), CancellationToken.None, blockedByElevation: _ => false);

        Assert.Equal(ScanStatus.Ok, result.Status);
        Assert.Equal(2, result.Commands.Count);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Invoker_returns_the_command_result_even_when_window_cannot_be_focused(bool commandResult)
    {
        var invalidWindow = new IntPtr(1);

        Assert.Equal(commandResult, MenuInvoker.Invoke(invalidWindow, Command("x", commandResult)));
    }
}
