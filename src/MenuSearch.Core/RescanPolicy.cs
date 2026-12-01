namespace MenuSearch.Core;

/// <summary>
/// Decides when the menu page should scan the app behind Command Palette again. Command Palette gives no
/// "page opened" signal, so the policy works from what it can see: which window is the target, how old the
/// last scan is, and whether the user is typing. A scan finishing is never mistaken for a reopen.
/// </summary>
public sealed class RescanPolicy(Func<long> nowMilliseconds, TimeSpan staleAfter, TimeSpan idleGap)
{
    private readonly object _gate = new();
    private IntPtr? _scannedTarget;
    private bool _scanning;
    private long _completedAt;
    private long? _lastKeystroke;

    public void NoteKeystroke()
    {
        lock (_gate)
        {
            _lastKeystroke = nowMilliseconds();
        }
    }

    public void NoteScanStarted(IntPtr target)
    {
        lock (_gate)
        {
            _scannedTarget = target;
            _scanning = true;
        }
    }

    public void NoteScanCompleted()
    {
        lock (_gate)
        {
            _scanning = false;
            _completedAt = nowMilliseconds();
        }
    }

    /// <summary>
    /// True when a (new) scan should start. <paramref name="resolveTarget"/> is only called when needed
    /// (never while the user is typing, unless nothing was scanned yet).
    /// </summary>
    public bool ShouldRescan(Func<IntPtr> resolveTarget, out IntPtr target)
    {
        bool neverScanned;
        bool typing;
        bool scanning;
        long completedAt;
        IntPtr? scanned;
        lock (_gate)
        {
            var now = nowMilliseconds();
            neverScanned = _scannedTarget is null;
            typing = _lastKeystroke is { } last && now - last <= (long)idleGap.TotalMilliseconds;
            scanning = _scanning;
            completedAt = _completedAt;
            scanned = _scannedTarget;
        }

        target = IntPtr.Zero;
        if (neverScanned)
        {
            target = resolveTarget();
            return true;
        }

        if (typing)
        {
            return false;
        }

        target = resolveTarget();
        if (target != scanned)
        {
            return true;
        }

        return !scanning && nowMilliseconds() - completedAt > (long)staleAfter.TotalMilliseconds;
    }
}
