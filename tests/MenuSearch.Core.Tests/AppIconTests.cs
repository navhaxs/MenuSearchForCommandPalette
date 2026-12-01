using Xunit;

namespace MenuSearch.Core.Tests;

public class AppIconTests
{
    [Fact]
    public void GetExecutablePath_returns_the_image_of_the_process_owning_the_window()
    {
        using var window = TestMenuWindow.Create(new MenuSpec("File", Children: [new MenuSpec("Open", 1)]));

        var path = AppIcon.GetExecutablePath(window.Hwnd);

        Assert.Equal(Environment.ProcessPath, path, ignoreCase: true);
    }

    [Fact]
    public void GetExecutablePath_returns_null_for_an_invalid_window()
        => Assert.Null(AppIcon.GetExecutablePath(new IntPtr(1)));

    [Fact]
    public void GetExecutablePath_returns_null_for_zero_handle()
        => Assert.Null(AppIcon.GetExecutablePath(IntPtr.Zero));
}
