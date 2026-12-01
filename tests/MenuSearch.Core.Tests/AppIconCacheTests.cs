using Xunit;

namespace MenuSearch.Core.Tests;

public sealed class AppIconCacheTests : IDisposable
{
    private static readonly byte[] PngBytes = [0x89, 0x50, 0x4E, 0x47, 1, 2, 3];

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "MenuSearchIconTests_" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    [Fact]
    public void Writes_the_rendered_icon_to_a_file_and_returns_its_path()
    {
        var path = AppIconCache.GetOrCreateFile(@"C:\Apps\One.exe", _dir, () => PngBytes);

        Assert.NotNull(path);
        Assert.StartsWith(_dir, path, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(PngBytes, File.ReadAllBytes(path));
    }

    [Fact]
    public void Reuses_the_cached_file_without_rendering_again()
    {
        var renders = 0;
        byte[]? Render()
        {
            renders++;
            return PngBytes;
        }

        var first = AppIconCache.GetOrCreateFile(@"C:\Apps\One.exe", _dir, Render);
        var second = AppIconCache.GetOrCreateFile(@"C:\Apps\One.exe", _dir, Render);

        Assert.Equal(first, second);
        Assert.Equal(1, renders);
    }

    [Fact]
    public void Returns_null_and_writes_nothing_when_rendering_fails()
    {
        Assert.Null(AppIconCache.GetOrCreateFile(@"C:\Apps\One.exe", _dir, () => null));
        Assert.Null(AppIconCache.GetOrCreateFile(@"C:\Apps\One.exe", _dir, () => []));
        Assert.False(Directory.Exists(_dir) && Directory.GetFiles(_dir).Length > 0);
    }

    [Fact]
    public void Different_executables_get_different_files()
    {
        var one = AppIconCache.GetOrCreateFile(@"C:\Apps\One.exe", _dir, () => PngBytes);
        var two = AppIconCache.GetOrCreateFile(@"C:\Apps\Two.exe", _dir, () => PngBytes);

        Assert.NotEqual(one, two);
    }

    [Fact]
    public void A_changed_executable_gets_a_fresh_icon()
    {
        Directory.CreateDirectory(_dir);
        var exe = Path.Combine(_dir, "App.exe");
        File.WriteAllText(exe, "v1");
        var before = AppIconCache.GetOrCreateFile(exe, _dir, () => PngBytes);

        File.SetLastWriteTimeUtc(exe, DateTime.UtcNow.AddMinutes(5));
        var after = AppIconCache.GetOrCreateFile(exe, _dir, () => [9, 9, 9]);

        Assert.NotEqual(before, after);
        Assert.Equal(new byte[] { 9, 9, 9 }, File.ReadAllBytes(after!));
    }
}
