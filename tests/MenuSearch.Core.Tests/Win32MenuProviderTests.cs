using System.Diagnostics;
using Xunit;

namespace MenuSearch.Core.Tests;

public class Win32MenuProviderTests
{
    private static IReadOnlyList<MenuCommand> Read(TestMenuWindow window)
        => new Win32MenuProvider().GetCommands(window.Hwnd, CancellationToken.None);

    [Fact]
    public void Reads_nested_menu_paths()
    {
        using var window = TestMenuWindow.Create(
            new MenuSpec("&File", Children: [new MenuSpec("Open", 1), new MenuSpec("Save As...\tCtrl+Shift+S", 2)]));

        var commands = Read(window);

        Assert.Equal(2, commands.Count);
        Assert.Equal(["File", "Open"], commands[0].Path);
        Assert.Null(commands[0].Shortcut);
        Assert.Equal(["File", "Save As..."], commands[1].Path);
        Assert.Equal("Ctrl+Shift+S", commands[1].Shortcut);
    }

    [Fact]
    public void Strips_mnemonics_but_keeps_literal_ampersand()
    {
        using var window = TestMenuWindow.Create(
            new MenuSpec("&File", Children: [new MenuSpec("Save && E&xit", 1)]));

        var commands = Read(window);

        Assert.Equal(["File", "Save & Exit"], Assert.Single(commands).Path);
    }

    [Fact]
    public void Skips_disabled_separators_and_submenu_only_items()
    {
        using var window = TestMenuWindow.Create(
            new MenuSpec("File", Children:
            [
                new MenuSpec("Open", 1),
                new MenuSpec("Disabled", 2, Disabled: true),
                MenuSpec.Separator,
                new MenuSpec("Recent", Children: [new MenuSpec("Doc1", 3)]),
            ]));

        var paths = Read(window).Select(c => c.DisplayPath).ToArray();

        Assert.Equal(["File > Open", "File > Recent > Doc1"], paths);
    }

    [Fact]
    public void Skips_items_without_text()
    {
        using var window = TestMenuWindow.Create(
            new MenuSpec("File", Children: [new MenuSpec("Open", 1), MenuSpec.OwnerDraw(9)]));

        var commands = Read(window);

        Assert.Equal(["File", "Open"], Assert.Single(commands).Path);
    }

    [Fact]
    public void Invoke_posts_WM_COMMAND_with_the_item_id()
    {
        using var window = TestMenuWindow.Create(
            new MenuSpec("File", Children: [new MenuSpec("Open", 1), new MenuSpec("Close", 2)]));
        var open = Read(window).Single(c => c.Path[^1] == "Open");

        var result = open.Invoke();

        Assert.True(result);
        Assert.True(window.WaitForCommand(1, TimeSpan.FromSeconds(1)));
        Assert.DoesNotContain(2u, window.CommandsReceived);
    }

    [Fact]
    public void Invoke_returns_false_when_window_closed()
    {
        var window = TestMenuWindow.Create(new MenuSpec("File", Children: [new MenuSpec("Open", 1)]));
        var open = Read(window).Single();

        window.Dispose();

        Assert.False(open.Invoke());
    }

    [Fact]
    public void Window_without_menu_returns_empty()
    {
        using var window = TestMenuWindow.Create();

        Assert.Empty(Read(window));
    }

    [Fact]
    public void Sends_WM_INITMENUPOPUP_before_reading_submenus()
    {
        using var window = TestMenuWindow.Create(
            new MenuSpec("File", Children: [new MenuSpec("Open", 1)]));

        Read(window);

        Assert.NotEmpty(window.InitMenuPopupReceived);
    }

    [Fact]
    public void Large_menu_scans_quickly()
    {
        // Windows refuses to append more than ~1,168 items to a single popup, so spread 5,000 over 10 submenus.
        var menus = Enumerable.Range(0, 10)
            .Select(group => new MenuSpec(
                $"Menu {group}",
                Children: Enumerable.Range(1, 500).Select(i => new MenuSpec($"Item {(group * 500) + i}", (uint)((group * 500) + i))).ToArray()))
            .ToArray();
        using var window = TestMenuWindow.Create(menus);

        var stopwatch = Stopwatch.StartNew();
        var commands = Read(window);
        stopwatch.Stop();

        Assert.Equal(5000, commands.Count);
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(2), $"scan took {stopwatch.Elapsed}");
    }

    [Fact]
    public void Invoke_returns_false_when_item_was_disabled_after_scan()
    {
        using var window = TestMenuWindow.Create(
            new MenuSpec("File", Children: [new MenuSpec("Open", 1), new MenuSpec("Close", 2)]));
        var open = Read(window).Single(c => c.Path[^1] == "Open");

        window.DisableItem(1);

        Assert.False(open.Invoke());
        Thread.Sleep(150);
        Assert.DoesNotContain(1u, window.CommandsReceived);
    }

    [Fact]
    public void Invoke_returns_false_when_item_text_changed_after_scan()
    {
        using var window = TestMenuWindow.Create(
            new MenuSpec("File", Children: [new MenuSpec("Open", 1)]));
        var open = Read(window).Single();

        window.RenameItem(1, "Delete everything");

        Assert.False(open.Invoke());
        Thread.Sleep(150);
        Assert.DoesNotContain(1u, window.CommandsReceived);
    }

    [Fact]
    public void Sends_WM_UNINITMENUPOPUP_after_each_submenu_is_read()
    {
        using var window = TestMenuWindow.Create(
            new MenuSpec("File", Children: [new MenuSpec("Open", 1)]));

        Read(window);

        Assert.NotEmpty(window.UninitMenuPopupReceived);
        Assert.Equal(window.InitMenuPopupReceived, window.UninitMenuPopupReceived);
    }

    [Fact]
    public void Invoke_sends_WM_MENUCOMMAND_with_position_for_notify_by_position_menus()
    {
        using var window = TestMenuWindow.CreateNotifyByPosition(
            new MenuSpec("File", Children: [new MenuSpec("Open", 1), new MenuSpec("Save", 2)]));
        var save = Read(window).Single(c => c.Path[^1] == "Save");

        var result = save.Invoke();

        Assert.True(result);
        var deadline = DateTime.UtcNow.AddSeconds(1);
        while (window.MenuCommandMessagesReceived.Count == 0 && DateTime.UtcNow < deadline)
        {
            Thread.Sleep(10);
        }

        var message = Assert.Single(window.MenuCommandMessagesReceived);
        Assert.Equal(1u, message.Index); // Save is the second item of its menu
        Assert.Equal(window.ContainingMenuOf(2), message.Menu);
        Assert.Empty(window.CommandsReceived); // no WM_COMMAND for by-position menus
    }

    [Fact]
    public void Notify_by_position_invoke_returns_false_when_item_was_disabled_after_scan()
    {
        using var window = TestMenuWindow.CreateNotifyByPosition(
            new MenuSpec("File", Children: [new MenuSpec("Open", 1), new MenuSpec("Save", 2)]));
        var save = Read(window).Single(c => c.Path[^1] == "Save");

        window.DisableItem(2);

        Assert.False(save.Invoke());
        Thread.Sleep(150);
        Assert.Empty(window.MenuCommandMessagesReceived);
    }
}
