using Xunit;

namespace MenuSearch.Core.Tests;

public sealed class MenuCacheTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "MenuSearchCacheTests_" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    private string FakeExe(string name = "App.exe")
    {
        Directory.CreateDirectory(_dir);
        var exe = Path.Combine(_dir, name);
        File.WriteAllText(exe, "binary");
        return exe;
    }

    [Fact]
    public void Round_trips_paths_and_shortcuts()
    {
        var cache = new MenuCache(Path.Combine(_dir, "menus"));
        var exe = FakeExe();
        cache.Save(exe, [new CachedCommand(["File", "Open"], "Ctrl+O"), new CachedCommand(["Edit", "Find", "Next"], null)]);

        var loaded = cache.Load(exe);

        Assert.NotNull(loaded);
        Assert.Equal(2, loaded.Count);
        Assert.Equal(["File", "Open"], loaded[0].Path);
        Assert.Equal("Ctrl+O", loaded[0].Shortcut);
        Assert.Equal(["Edit", "Find", "Next"], loaded[1].Path);
        Assert.Null(loaded[1].Shortcut);
    }

    [Fact]
    public void Load_returns_null_when_the_app_was_never_cached()
        => Assert.Null(new MenuCache(Path.Combine(_dir, "menus")).Load(FakeExe()));

    [Fact]
    public void An_empty_result_is_remembered_as_empty_not_as_missing()
    {
        var cache = new MenuCache(Path.Combine(_dir, "menus"));
        var exe = FakeExe();
        cache.Save(exe, []);

        var loaded = cache.Load(exe);

        Assert.NotNull(loaded);
        Assert.Empty(loaded);
    }

    [Fact]
    public void A_changed_executable_invalidates_the_cache()
    {
        var cache = new MenuCache(Path.Combine(_dir, "menus"));
        var exe = FakeExe();
        cache.Save(exe, [new CachedCommand(["File", "Open"], null)]);

        File.SetLastWriteTimeUtc(exe, DateTime.UtcNow.AddHours(1));

        Assert.Null(cache.Load(exe));
    }

    [Fact]
    public void Different_apps_have_separate_entries()
    {
        var cache = new MenuCache(Path.Combine(_dir, "menus"));
        var one = FakeExe("One.exe");
        var two = FakeExe("Two.exe");
        cache.Save(one, [new CachedCommand(["A"], null)]);

        Assert.NotNull(cache.Load(one));
        Assert.Null(cache.Load(two));
    }

    [Fact]
    public void A_corrupt_cache_file_counts_as_missing()
    {
        var dir = Path.Combine(_dir, "menus");
        var cache = new MenuCache(dir);
        var exe = FakeExe();
        cache.Save(exe, [new CachedCommand(["A"], null)]);
        foreach (var file in Directory.GetFiles(dir))
        {
            File.WriteAllText(file, "{ not json");
        }

        Assert.Null(cache.Load(exe));
    }
}
