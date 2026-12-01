using System.Security.Principal;
using Xunit;

namespace MenuSearch.Core.Tests;

public class TargetWindowResolverTests
{
    private static WindowInfo Window(
        int handle,
        uint pid = 100,
        string className = "Notepad",
        string title = "Untitled - Notepad",
        bool visible = true,
        bool cloaked = false,
        bool toolWindow = false,
        bool topmost = false,
        int rootOwner = 0)
        => new(new IntPtr(handle), pid, className, title, visible, cloaked, toolWindow, topmost, new IntPtr(rootOwner));

    private static readonly HashSet<uint> NoExclusions = [];

    [Fact]
    public void Picks_the_first_qualifying_window_in_z_order()
    {
        var picked = TargetWindowResolver.Pick([Window(1), Window(2)], NoExclusions);

        Assert.Equal(new IntPtr(1), picked);
    }

    [Fact]
    public void Skips_windows_of_excluded_processes()
    {
        var picked = TargetWindowResolver.Pick([Window(1, pid: 7), Window(2, pid: 100)], new HashSet<uint> { 7 });

        Assert.Equal(new IntPtr(2), picked);
    }

    [Fact]
    public void Skips_invisible_cloaked_tool_and_untitled_windows()
    {
        var picked = TargetWindowResolver.Pick(
            [Window(1, visible: false), Window(2, cloaked: true), Window(3, toolWindow: true), Window(4, title: ""), Window(5)],
            NoExclusions);

        Assert.Equal(new IntPtr(5), picked);
    }

    [Theory]
    [InlineData("Shell_TrayWnd")]
    [InlineData("Progman")]
    [InlineData("WorkerW")]
    public void Skips_shell_windows(string className)
    {
        var picked = TargetWindowResolver.Pick([Window(1, className: className), Window(2)], NoExclusions);

        Assert.Equal(new IntPtr(2), picked);
    }

    [Fact]
    public void Skips_always_on_top_windows_when_a_normal_window_exists()
    {
        var picked = TargetWindowResolver.Pick([Window(1, topmost: true), Window(2)], NoExclusions);

        Assert.Equal(new IntPtr(2), picked);
    }

    [Fact]
    public void Falls_back_to_an_always_on_top_window_when_nothing_else_qualifies()
    {
        var picked = TargetWindowResolver.Pick([Window(1, topmost: true)], NoExclusions);

        Assert.Equal(new IntPtr(1), picked);
    }

    [Fact]
    public void Returns_the_root_owner_for_an_owned_dialog()
    {
        var picked = TargetWindowResolver.Pick([Window(1, rootOwner: 9), Window(2)], NoExclusions);

        Assert.Equal(new IntPtr(9), picked);
    }

    [Fact]
    public void Returns_zero_when_nothing_qualifies()
    {
        Assert.Equal(IntPtr.Zero, TargetWindowResolver.Pick([], NoExclusions));
        Assert.Equal(IntPtr.Zero, TargetWindowResolver.Pick([Window(1, visible: false)], NoExclusions));
    }

    [Fact]
    public void CurrentProcessIsElevated_matches_the_administrator_role()
    {
        var expected = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);

        Assert.Equal(expected, ProcessElevation.CurrentProcessIsElevated());
    }

    [Fact]
    public void IsElevated_for_own_pid_matches_CurrentProcessIsElevated()
        => Assert.Equal(ProcessElevation.CurrentProcessIsElevated(), ProcessElevation.IsElevated((uint)Environment.ProcessId));
}
