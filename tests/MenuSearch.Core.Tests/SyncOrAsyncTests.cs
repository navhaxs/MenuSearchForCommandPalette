using Xunit;

namespace MenuSearch.Core.Tests;

public class SyncOrAsyncTests
{
    [Fact]
    public void Fast_work_returns_its_result_directly_and_never_calls_the_late_callback()
    {
        var late = 0;

        var finished = SyncOrAsync.TryRun(() => 7, TimeSpan.FromSeconds(2), _ => Interlocked.Increment(ref late), out var result);

        Assert.True(finished);
        Assert.Equal(7, result);
        Thread.Sleep(100);
        Assert.Equal(0, late);
    }

    [Fact]
    public void Slow_work_returns_false_and_delivers_the_result_to_the_late_callback_once_done()
    {
        using var release = new ManualResetEventSlim();
        using var delivered = new ManualResetEventSlim();
        var lateValue = 0;

        var finished = SyncOrAsync.TryRun(
            () =>
            {
                release.Wait();
                return 9;
            },
            TimeSpan.FromMilliseconds(50),
            value =>
            {
                lateValue = value;
                delivered.Set();
            },
            out var result);

        Assert.False(finished);
        Assert.Equal(0, result);
        release.Set();
        Assert.True(delivered.Wait(TimeSpan.FromSeconds(2)));
        Assert.Equal(9, lateValue);
    }

    [Fact]
    public void Work_that_throws_surfaces_the_exception_when_it_finishes_in_time()
        => Assert.Throws<InvalidOperationException>(() =>
            SyncOrAsync.TryRun<int>(() => throw new InvalidOperationException("boom"), TimeSpan.FromSeconds(2), _ => { }, out _));
}
