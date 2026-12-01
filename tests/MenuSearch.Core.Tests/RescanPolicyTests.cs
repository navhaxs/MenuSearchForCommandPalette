using Xunit;

namespace MenuSearch.Core.Tests;

public class RescanPolicyTests
{
    private static readonly IntPtr AppA = new(100);
    private static readonly IntPtr AppB = new(200);

    private long _now;

    private RescanPolicy Policy() => new(() => _now, staleAfter: TimeSpan.FromSeconds(5));

    private void Advance(double seconds) => _now += (long)(seconds * 1000);

    [Fact]
    public void Rescans_when_the_palette_opens_and_nothing_was_scanned_yet()
    {
        Assert.True(Policy().ShouldRescan(() => AppA, paletteVisible: true, out var target));
        Assert.Equal(AppA, target);
    }

    [Fact]
    public void Never_rescans_or_resolves_while_the_palette_is_hidden()
    {
        var policy = Policy();
        var resolved = false;

        var result = policy.ShouldRescan(() => { resolved = true; return AppA; }, paletteVisible: false, out _);

        Assert.False(result);
        Assert.False(resolved);
    }

    [Fact]
    public void Keeps_the_same_target_for_the_whole_open_session_even_if_the_window_order_changes()
    {
        var policy = Policy();
        Assert.True(policy.ShouldRescan(() => AppA, paletteVisible: true, out _));
        policy.NoteScanStarted(AppA);
        Advance(3);
        policy.NoteScanCompleted();
        var resolved = false;

        // The scan itself reshuffles windows, so a later look at the window order may name another app.
        var again = policy.ShouldRescan(() => { resolved = true; return AppB; }, paletteVisible: true, out _);

        Assert.False(again);
        Assert.False(resolved);
    }

    [Fact]
    public void A_hidden_refresh_after_the_session_ended_does_not_scan()
    {
        var policy = Policy();
        policy.ShouldRescan(() => AppA, paletteVisible: true, out _);
        policy.NoteScanStarted(AppA);
        policy.NoteScanCompleted();
        Assert.True(policy.EndSession());
        Advance(60);

        Assert.False(policy.ShouldRescan(() => AppA, paletteVisible: false, out _));
    }

    [Fact]
    public void A_new_session_rescans_when_the_target_changed()
    {
        var policy = Policy();
        policy.ShouldRescan(() => AppA, paletteVisible: true, out _);
        policy.NoteScanStarted(AppA);
        policy.NoteScanCompleted();
        policy.EndSession();

        Assert.True(policy.ShouldRescan(() => AppB, paletteVisible: true, out var target));
        Assert.Equal(AppB, target);
    }

    [Fact]
    public void A_new_session_for_the_same_fresh_target_reuses_the_scan()
    {
        var policy = Policy();
        policy.ShouldRescan(() => AppA, paletteVisible: true, out _);
        policy.NoteScanStarted(AppA);
        policy.NoteScanCompleted();
        policy.EndSession();
        Advance(4);

        Assert.False(policy.ShouldRescan(() => AppA, paletteVisible: true, out _));
    }

    [Fact]
    public void A_new_session_for_the_same_stale_target_rescans()
    {
        var policy = Policy();
        policy.ShouldRescan(() => AppA, paletteVisible: true, out _);
        policy.NoteScanStarted(AppA);
        policy.NoteScanCompleted();
        policy.EndSession();
        Advance(6);

        Assert.True(policy.ShouldRescan(() => AppA, paletteVisible: true, out var target));
        Assert.Equal(AppA, target);
    }

    [Fact]
    public void Ending_the_session_is_ignored_while_a_scan_runs_because_the_scan_itself_hides_the_palette()
    {
        var policy = Policy();
        policy.ShouldRescan(() => AppA, paletteVisible: true, out _);
        policy.NoteScanStarted(AppA);

        Assert.False(policy.EndSession());

        // Still the same session: the target is not looked up again, even though the palette "reappears".
        var resolved = false;
        Assert.False(policy.ShouldRescan(() => { resolved = true; return AppB; }, paletteVisible: true, out _));
        Assert.False(resolved);
    }

    [Fact]
    public void The_session_can_end_once_the_scan_is_complete()
    {
        var policy = Policy();
        policy.ShouldRescan(() => AppA, paletteVisible: true, out _);
        policy.NoteScanStarted(AppA);
        policy.NoteScanCompleted();

        Assert.True(policy.EndSession());
        Assert.True(policy.ShouldRescan(() => AppB, paletteVisible: true, out var target));
        Assert.Equal(AppB, target);
    }

    [Fact]
    public void Invalidate_forgets_the_scan_so_the_next_session_rescans_even_a_fresh_one()
    {
        var policy = Policy();
        policy.ShouldRescan(() => AppA, paletteVisible: true, out _);
        policy.NoteScanStarted(AppA);
        policy.NoteScanCompleted();
        policy.EndSession();
        Advance(1);

        policy.Invalidate();

        Assert.True(policy.ShouldRescan(() => AppA, paletteVisible: true, out _));
    }
}
