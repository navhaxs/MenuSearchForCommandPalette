using System.Runtime.InteropServices;
using Xunit;

namespace MenuSearch.Core.Tests;

public class FocusGuardManualTests
{
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();

    // Steals the desktop's foreground window, so it is manual: remove Skip to run it.
    [Fact(Skip = "manual: moves the foreground window around (steals focus)")]
    public void Restore_brings_a_window_of_another_process_group_to_the_foreground()
    {
        using var first = TestMenuStripForm.Create(new StripSpec("File", Children: [new StripSpec("Open")]));
        using var second = TestMenuStripForm.Create(new StripSpec("File", Children: [new StripSpec("Open")]));

        Assert.True(FocusGuard.Restore(first.Hwnd));
        Assert.Equal(first.Hwnd, GetForegroundWindow());
        Assert.True(FocusGuard.Restore(second.Hwnd));
        Assert.Equal(second.Hwnd, GetForegroundWindow());
    }

    [Fact]
    public void Restore_returns_false_for_zero_or_invalid_window()
    {
        Assert.False(FocusGuard.Restore(IntPtr.Zero));
        Assert.False(FocusGuard.Restore(new IntPtr(1)));
    }

    [Fact]
    public void CapturePaletteWindow_returns_zero_when_the_foreground_is_not_the_palette()
        => Assert.Equal(IntPtr.Zero, FocusGuard.CapturePaletteWindow());
}
