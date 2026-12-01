using Xunit;

namespace MenuSearch.Core.Tests;

public sealed class QuickScanTests : IDisposable
{
    private static readonly IntPtr Window = new(42);

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "MenuSearchQuickScan_" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    private sealed class FakeProvider(params MenuCommand[] commands) : IMenuProvider
    {
        public int Calls { get; private set; }

        public IReadOnlyList<MenuCommand> GetCommands(IntPtr hwnd, CancellationToken ct)
        {
            Calls++;
            return commands;
        }
    }

    private string FakeExe()
    {
        Directory.CreateDirectory(_dir);
        var exe = Path.Combine(_dir, "App.exe");
        File.WriteAllText(exe, "binary");
        return exe;
    }

    private MenuCache Cache() => new(Path.Combine(_dir, "menus"));

    private static MenuCommand Command(string name) => new([name], null, () => true);

    private static ScanResult Quick(IMenuProvider win32, MenuCache cache, string? exe, bool elevated = false, IntPtr? window = null)
        => MenuScanner.ScanQuick(window ?? Window, win32, cache, _ => exe, CancellationToken.None, blockedByElevation: _ => elevated);

    [Fact]
    public void Win32_menus_are_used_directly_and_the_cache_is_not_touched()
    {
        var cache = Cache();
        var exe = FakeExe();

        var result = Quick(new FakeProvider(Command("Open")), cache, exe);

        Assert.Equal(ScanStatus.Ok, result.Status);
        Assert.Equal(ScanSource.Win32, result.Source);
        Assert.Single(result.Commands);
        Assert.Null(cache.Load(exe));
    }

    [Fact]
    public void Without_win32_menus_a_cached_scan_is_used()
    {
        var cache = Cache();
        var exe = FakeExe();
        cache.Save(exe, [new CachedCommand(["File", "Open"], "Ctrl+O"), new CachedCommand(["Edit", "Copy"], null)]);

        var result = Quick(new FakeProvider(), cache, exe);

        Assert.Equal(ScanStatus.Ok, result.Status);
        Assert.Equal(ScanSource.Cache, result.Source);
        Assert.Equal(["File > Open", "Edit > Copy"], result.Commands.Select(c => c.DisplayPath).ToArray());
        Assert.Equal("Ctrl+O", result.Commands[0].Shortcut);
    }

    [Fact]
    public void A_cached_empty_scan_reports_no_menus_but_remembers_the_source()
    {
        var cache = Cache();
        var exe = FakeExe();
        cache.Save(exe, []);

        var result = Quick(new FakeProvider(), cache, exe);

        Assert.Equal(ScanStatus.NoMenus, result.Status);
        Assert.Equal(ScanSource.Cache, result.Source);
    }

    [Fact]
    public void Without_win32_menus_or_a_cache_a_scan_is_needed_and_nothing_is_opened()
    {
        var result = Quick(new FakeProvider(), Cache(), FakeExe());

        Assert.Equal(ScanStatus.NeedsScan, result.Status);
        Assert.Empty(result.Commands);
    }

    [Fact]
    public void An_unknown_executable_cannot_be_cached_so_no_scan_is_offered()
    {
        var result = Quick(new FakeProvider(), Cache(), exe: null);

        Assert.Equal(ScanStatus.NoMenus, result.Status);
    }

    [Fact]
    public void No_window_and_elevated_targets_are_reported_before_anything_else()
    {
        var provider = new FakeProvider(Command("x"));

        Assert.Equal(ScanStatus.NoWindow, Quick(provider, Cache(), FakeExe(), window: IntPtr.Zero).Status);
        Assert.Equal(ScanStatus.Elevated, Quick(provider, Cache(), FakeExe(), elevated: true).Status);
        Assert.Equal(0, provider.Calls);
    }
}
