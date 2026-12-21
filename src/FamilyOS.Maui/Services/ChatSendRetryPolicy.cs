namespace FamilyOS.Maui.Services;

/// <summary>
/// Keeps one client message id per composed message until the server confirms it. If a send
/// times out after the server stored it, tapping Send again reuses the id and the server returns
/// the original message instead of posting a duplicate. Editing the text starts a new message.
/// </summary>
public sealed class ChatSendRetryPolicy
{
    private readonly Func<Guid> _newId;
    private string? _pendingBody;
    private Guid _pendingId;

    public ChatSendRetryPolicy(Func<Guid>? newId = null) => _newId = newId ?? Guid.NewGuid;

    /// <summary>The id to send for <paramref name="body"/>: the pending id when retrying the same text.</summary>
    public Guid IdFor(string body)
    {
        var normalized = body.Trim();
        if (_pendingBody is not null && string.Equals(_pendingBody, normalized, StringComparison.Ordinal))
            return _pendingId;
        _pendingBody = normalized;
        _pendingId = _newId();
        return _pendingId;
    }

    /// <summary>Call after the server confirmed the message so the next send gets a fresh id.</summary>
    public void Confirmed(Guid clientMessageId)
    {
        if (_pendingBody is not null && _pendingId == clientMessageId)
            _pendingBody = null;
    }

    public bool HasPending => _pendingBody is not null;
}
