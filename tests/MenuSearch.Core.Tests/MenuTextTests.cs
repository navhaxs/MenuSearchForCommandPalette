using Xunit;

namespace MenuSearch.Core.Tests;

public class MenuTextTests
{
    [Fact]
    public void Splits_shortcut_after_first_tab()
    {
        var label = MenuText.Clean("Save As...\tCtrl+Shift+S", out var shortcut);

        Assert.Equal("Save As...", label);
        Assert.Equal("Ctrl+Shift+S", shortcut);
    }

    [Fact]
    public void Strips_mnemonics_and_unescapes_double_ampersand()
    {
        var label = MenuText.Clean("&File && E&xit", out var shortcut);

        Assert.Equal("File & Exit", label);
        Assert.Null(shortcut);
    }

    [Fact]
    public void Drops_trailing_lone_ampersand_and_trims()
    {
        Assert.Equal("Open", MenuText.Clean("  Open&  ", out _));
    }
}
