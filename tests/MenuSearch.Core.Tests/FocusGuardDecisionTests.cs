using Xunit;

namespace MenuSearch.Core.Tests;

public class FocusGuardDecisionTests
{
    private static readonly IntPtr App = new(100);
    private static readonly IntPtr AppDialog = new(101);
    private static readonly IntPtr Palette = new(200);

    private static uint ProcessOf(IntPtr window) => window.ToInt64() switch
    {
        100 or 101 => 1,
        200 => 2,
        _ => 0,
    };

    [Fact]
    public void Does_not_restore_when_the_app_window_is_already_in_front()
        => Assert.False(FocusGuard.ShouldRestore(App, App, ProcessOf));

    [Fact]
    public void Does_not_steal_focus_from_a_dialog_the_command_opened_in_the_same_app()
        => Assert.False(FocusGuard.ShouldRestore(AppDialog, App, ProcessOf));

    [Fact]
    public void Restores_when_another_app_such_as_the_palette_is_in_front()
        => Assert.True(FocusGuard.ShouldRestore(Palette, App, ProcessOf));

    [Fact]
    public void Restores_when_nothing_has_focus()
        => Assert.True(FocusGuard.ShouldRestore(IntPtr.Zero, App, ProcessOf));

    [Fact]
    public void Never_restores_to_no_window()
        => Assert.False(FocusGuard.ShouldRestore(Palette, IntPtr.Zero, ProcessOf));

    [Fact]
    public void Restores_when_the_front_window_belongs_to_an_unknown_process()
        => Assert.True(FocusGuard.ShouldRestore(new IntPtr(999), App, ProcessOf));
}
