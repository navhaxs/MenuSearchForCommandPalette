using Xunit;

namespace MenuSearch.Core.Tests;

public sealed class UiaScanServiceTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "MenuSearchUiaScan_" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    private sealed class FakeProvider(params MenuCommand[] commands) : IMenuProvider
    {
        public IReadOnlyList<MenuCommand> GetCommands(IntPtr hwnd, CancellationToken ct) => commands;
    }

    private string FakeExe()
    {
        Directory.CreateDirectory(_dir);
        var exe = Path.Combine(_dir, "App.exe");
        File.WriteAllText(exe, "binary");
        return exe;
    }

    [Fact]
    public void Scans_and_saves_every_command_to_the_cache()
    {
        var cache = new MenuCache(Path.Combine(_dir, "menus"));
        var exe = FakeExe();
        var provider = new FakeProvider(
            new MenuCommand(["File", "Open"], "Ctrl+O", () => true),
            new MenuCommand(["Edit", "Copy"], null, () => true));

        var count = UiaScanService.ScanAndCache(new IntPtr(42), exe, provider, cache, CancellationToken.None);

        Assert.Equal(2, count);
        var saved = cache.Load(exe)!;
        Assert.Equal(["File", "Open"], saved[0].Path);
        Assert.Equal("Ctrl+O", saved[0].Shortcut);
        Assert.Equal(["Edit", "Copy"], saved[1].Path);
    }

    [Fact]
    public void A_scan_that_finds_nothing_is_cached_as_empty()
    {
        var cache = new MenuCache(Path.Combine(_dir, "menus"));
        var exe = FakeExe();

        var count = UiaScanService.ScanAndCache(new IntPtr(42), exe, new FakeProvider(), cache, CancellationToken.None);

        Assert.Equal(0, count);
        Assert.NotNull(cache.Load(exe));
        Assert.Empty(cache.Load(exe)!);
    }
}
