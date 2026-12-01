namespace MenuSearch.Core;

/// <summary>
/// Decides when the menu page should scan the app behind Command Palette. One "session" is one opening of the palette:
/// the target app is resolved once, when the session starts, and kept until the palette is hidden. Looking at the
/// window order again mid-session is unreliable, because scanning some apps (UI Automation opening real popups)
/// reshuffles it, and nothing is scanned while the palette is hidden (the host refreshes the page after a command runs).
/// </summary>
public sealed class RescanPolicy(Func<long> nowMilliseconds, TimeSpan staleAfter)
{
    private readonly object _gate = new();
    private bool _inSession;
    private IntPtr? _scannedTarget;
    private bool _scanning;
    private long _completedAt;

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

    /// <summary>Forgets what was scanned, so the next session scans again even if the last scan is recent.</summary>
    public void Invalidate()
    {
        lock (_gate)
        {
            _scannedTarget = null;
        }
    }

    /// <summary>
    /// Call when the palette has been hidden; the next visible call starts a new session. Ignored (returns false)
    /// while a scan is running: scanning some apps takes focus and makes the palette hide itself, which is not the
    /// user closing it. Call again after the scan.
    /// </summary>
    public bool EndSession()
    {
        lock (_gate)
        {
            if (_scanning)
            {
                return false;
            }

            _inSession = false;
            return true;
        }
    }

    /// <summary>
    /// True when a (new) scan should start for <paramref name="target"/>. <paramref name="resolveTarget"/> is only
    /// called at the start of a session, never while the palette is hidden and never mid-session.
    /// </summary>
    public bool ShouldRescan(Func<IntPtr> resolveTarget, bool paletteVisible, out IntPtr target)
    {
        target = IntPtr.Zero;
        lock (_gate)
        {
            if (_inSession || !paletteVisible)
            {
                return false;
            }

            _inSession = true;
        }

        target = resolveTarget();
        lock (_gate)
        {
            if (_scannedTarget is null || target != _scannedTarget)
            {
                return true;
            }

            return !_scanning && nowMilliseconds() - _completedAt > (long)staleAfter.TotalMilliseconds;
        }
    }
}
