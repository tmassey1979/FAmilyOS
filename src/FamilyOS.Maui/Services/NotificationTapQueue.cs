namespace FamilyOS.Maui.Services;

/// <summary>
/// Holds a tapped notification until the signed-in household session is ready (#128).
/// Cold-start taps arrive before sign-in is restored, warm-start taps arrive at any time;
/// both wait here. Each notification opens at most once per session, so a tap replayed by
/// Android (activity recreation, duplicate intent) does not navigate twice. Signing out
/// drops anything pending so a tap never opens a record for the next account.
/// </summary>
public sealed class NotificationTapQueue
{
    private readonly object _gate = new();
    private readonly HashSet<Guid> _opened = new();
    private NotificationDeepLinkTarget? _pending;
    private bool _sessionReady;

    public bool IsSessionReady
    {
        get { lock (_gate) return _sessionReady; }
    }

    /// <summary>Records a tap. Returns false when the payload is not ours or was already opened.</summary>
    public bool Capture(IReadOnlyDictionary<string, string>? data)
    {
        var target = NotificationDeepLink.Resolve(data);
        if (target is null)
            return false;

        lock (_gate)
        {
            if (target.NotificationId is { } id && !_opened.Add(id))
                return false;

            // The latest tap wins: it is what the person just asked to see.
            _pending = target;
            return true;
        }
    }

    public void MarkSessionReady()
    {
        lock (_gate) _sessionReady = true;
    }

    /// <summary>App locked or backgrounded: keep the pending tap, but hold it until unlocked.</summary>
    public void LockSession()
    {
        lock (_gate) _sessionReady = false;
    }

    public void EndSession()
    {
        lock (_gate)
        {
            _sessionReady = false;
            _pending = null;
            _opened.Clear();
        }
    }

    /// <summary>Takes the pending target once the session is ready; otherwise leaves it queued.</summary>
    public NotificationDeepLinkTarget? TakeReady()
    {
        lock (_gate)
        {
            if (!_sessionReady || _pending is null)
                return null;

            var target = _pending;
            _pending = null;
            return target;
        }
    }
}
