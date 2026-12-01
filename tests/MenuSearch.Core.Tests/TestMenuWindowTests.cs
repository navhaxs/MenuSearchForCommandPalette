using Windows.Win32;
using Windows.Win32.Foundation;
using Xunit;

namespace MenuSearch.Core.Tests;

public class TestMenuWindowTests
{
    [Fact]
    public void Helper_window_has_a_menu_bar()
    {
        using var window = TestMenuWindow.Create(new MenuSpec("&File", Children: [new MenuSpec("Open", 1)]));

        Assert.NotEqual(IntPtr.Zero, window.Hwnd);
        Assert.False(PInvoke.GetMenu(new HWND(window.Hwnd)).IsNull);
    }
}
