namespace MenuSearch.Core;

public static class SyncOrAsync
{
    /// <summary>
    /// Runs <paramref name="work"/> and waits up to <paramref name="syncWait"/>. If it finishes in time the result is
    /// returned directly (true), so the caller can use it without waiting for a change notification the host may not be
    /// listening for yet. Otherwise returns false and hands the result to <paramref name="onLateResult"/> when done.
    /// Exceptions of work that finishes in time are rethrown; late ones are not delivered.
    /// </summary>
    public static bool TryRun<T>(Func<T> work, TimeSpan syncWait, Action<T> onLateResult, out T? result)
    {
        var task = Task.Run(work);
        bool finished;
        try
        {
            finished = task.Wait(syncWait);
        }
        catch (AggregateException ex) when (ex.InnerException is not null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
            throw;
        }

        if (finished)
        {
            result = task.Result;
            return true;
        }

        result = default;
        _ = task.ContinueWith(t => onLateResult(t.Result), CancellationToken.None, TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Default);
        return false;
    }
}
