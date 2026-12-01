using Xunit;

namespace MenuSearch.Core.Tests;

public class UiaMenuProviderTests
{
    private static IReadOnlyList<MenuCommand> Read(TestMenuStripForm form)
        => new UiaMenuProvider().GetCommands(form.Hwnd, CancellationToken.None);

    [Fact]
    public void Reads_menustrip_paths()
    {
        using var form = TestMenuStripForm.Create(
            new StripSpec("File", Children: [new StripSpec("Open"), new StripSpec("Save As...")]));

        var paths = Read(form).Select(c => c.DisplayPath).ToArray();

        Assert.Equal(["File > Open", "File > Save As..."], paths);
    }

    [Fact]
    public void Skips_disabled_items()
    {
        using var form = TestMenuStripForm.Create(
            new StripSpec("File", Children: [new StripSpec("Open"), new StripSpec("Close", Enabled: false)]));

        var paths = Read(form).Select(c => c.DisplayPath).ToArray();

        Assert.Equal(["File > Open"], paths);
    }

    [Fact]
    public void Invoke_clicks_the_item()
    {
        using var form = TestMenuStripForm.Create(
            new StripSpec("File", Children: [new StripSpec("Open"), new StripSpec("Save")]));
        var open = Read(form).Single(c => c.Path[^1] == "Open");

        var result = open.Invoke();

        Assert.True(result);
        Assert.True(form.WaitForClick("Open", TimeSpan.FromSeconds(2)));
        Assert.DoesNotContain("Save", form.Clicked);
    }

    [Fact]
    public void Window_without_menubar_returns_empty()
    {
        using var form = TestMenuStripForm.Create();

        Assert.Empty(Read(form));
    }

    [Fact]
    public void Invoke_returns_false_when_window_closed()
    {
        var form = TestMenuStripForm.Create(new StripSpec("File", Children: [new StripSpec("Open")]));
        var open = Read(form).Single();

        form.Dispose();

        Assert.False(open.Invoke());
    }

    [Fact]
    public void Strips_mnemonic_markers_from_names()
    {
        using var form = TestMenuStripForm.Create(
            new StripSpec("&File", Children: [new StripSpec("&Open")]));

        var paths = Read(form).Select(c => c.DisplayPath).ToArray();

        Assert.Equal(["File > Open"], paths);
    }

    [Fact]
    public void Failed_invoke_leaves_no_menu_open_in_the_app()
    {
        using var form = TestMenuStripForm.Create(
            new StripSpec("File", Children: [new StripSpec("Open"), new StripSpec("Save")]));
        var open = Read(form).Single(c => c.Path[^1] == "Open");

        form.RemoveItem("File", "Open");

        Assert.False(open.Invoke());
        Assert.True(form.WaitForDropDownClosed("File", TimeSpan.FromSeconds(2)));
    }

    [Fact]
    public void Scan_collapses_the_menus_it_opened()
    {
        using var form = TestMenuStripForm.Create(
            new StripSpec("File", Children: [new StripSpec("Open")]));

        Read(form);

        Assert.True(form.WaitForDropDownClosed("File", TimeSpan.FromSeconds(2)));
    }

    [Fact]
    public void CreateCommand_rebinds_a_remembered_path_to_a_window_and_invokes_it()
    {
        using var form = TestMenuStripForm.Create(
            new StripSpec("File", Children: [new StripSpec("Open"), new StripSpec("Save")]));

        var command = UiaMenuProvider.CreateCommand(form.Hwnd, ["File", "Open"], "Ctrl+O");

        Assert.Equal("File > Open", command.DisplayPath);
        Assert.Equal("Ctrl+O", command.Shortcut);
        Assert.True(command.Invoke());
        Assert.True(form.WaitForClick("Open", TimeSpan.FromSeconds(2)));
    }

    [Fact]
    public void A_scan_budget_limits_how_long_the_menus_are_read()
    {
        using var form = TestMenuStripForm.Create(
            new StripSpec("File", Children: [new StripSpec("Open"), new StripSpec("Save")]));

        var none = new UiaMenuProvider(TimeSpan.Zero).GetCommands(form.Hwnd, CancellationToken.None);
        var all = new UiaMenuProvider(TimeSpan.FromSeconds(30)).GetCommands(form.Hwnd, CancellationToken.None);

        Assert.Empty(none);
        Assert.Equal(2, all.Count);
    }
}
