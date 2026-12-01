using Xunit;

namespace MenuSearch.Core.Tests;

public class RescanPolicyTests
{
    private static readonly IntPtr AppA = new(100);
    private static readonly IntPtr AppB = new(200);

    private long _now;

    private RescanPolicy Policy() => new(() => _now, staleAfter: TimeSpan.FromSeconds(5), idleGap: TimeSpan.FromMilliseconds(1500));

    private void Advance(double seconds) => _now += (long)(seconds * 1000);

    [Fact]
    public void Rescans_when_nothing_was_scanned_yet()
    {
        Assert.True(Policy().ShouldRescan(() => AppA, out var target));
        Assert.Equal(AppA, target);
    }

    [Fact]
    public void Does_not_rescan_right_after_a_slow_scan_completes()
    {
        var policy = Policy();
        policy.NoteScanStarted(AppA);
        Advance(3); // slow scan, longer than the idle gap
        policy.NoteScanCompleted();

        Assert.False(policy.ShouldRescan(() => AppA, out _));
    }

    [Fact]
    public void Does_not_start_a_second_scan_while_one_is_running_for_the_same_target()
    {
        var policy = Policy();
        policy.NoteScanStarted(AppA);
        Advance(10);

        Assert.False(policy.ShouldRescan(() => AppA, out _));
    }

    [Fact]
    public void Rescans_when_the_target_window_changed()
    {
        var policy = Policy();
        policy.NoteScanStarted(AppA);
        policy.NoteScanCompleted();

        Assert.True(policy.ShouldRescan(() => AppB, out var target));
        Assert.Equal(AppB, target);
    }

    [Fact]
    public void Rescans_when_the_scan_is_stale_and_the_user_is_idle()
    {
        var policy = Policy();
        policy.NoteScanStarted(AppA);
        policy.NoteScanCompleted();
        Advance(6);

        Assert.True(policy.ShouldRescan(() => AppA, out var target));
        Assert.Equal(AppA, target);
    }

    [Fact]
    public void Does_not_rescan_a_fresh_scan_for_the_same_target()
    {
        var policy = Policy();
        policy.NoteScanStarted(AppA);
        policy.NoteScanCompleted();
        Advance(4);

        Assert.False(policy.ShouldRescan(() => AppA, out _));
    }

    [Fact]
    public void Does_not_rescan_or_resolve_while_the_user_is_typing()
    {
        var policy = Policy();
        policy.NoteScanStarted(AppA);
        policy.NoteScanCompleted();
        Advance(6);
        policy.NoteKeystroke();
        var resolved = false;

        var result = policy.ShouldRescan(() => { resolved = true; return AppB; }, out _);

        Assert.False(result);
        Assert.False(resolved);
    }

    [Fact]
    public void Rescans_again_once_typing_stops()
    {
        var policy = Policy();
        policy.NoteScanStarted(AppA);
        policy.NoteScanCompleted();
        Advance(6);
        policy.NoteKeystroke();
        Advance(2);

        Assert.True(policy.ShouldRescan(() => AppA, out _));
    }
}
