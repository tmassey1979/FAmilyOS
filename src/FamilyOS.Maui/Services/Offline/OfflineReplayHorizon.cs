namespace FamilyOS.Maui.Services.Offline;

/// <summary>
/// Maximum age at which a queued offline mutation may still be replayed automatically.
/// The server keeps idempotency records for longer than this (see
/// OfflineIdempotencyRetention on the API), so any automatic replay is always recognized
/// as a duplicate rather than applied as a new operation. Older entries are held for the
/// member to review or discard.
/// </summary>
public static class OfflineReplayHorizon
{
    public static readonly TimeSpan MaxReplayAge = TimeSpan.FromDays(7);

    /// <summary>Status recorded on an entry that aged out (HTTP 410 Gone semantics).</summary>
    public const int ExpiredStatusCode = 410;

    public static bool IsExpired(DateTime enqueuedAtUtc, DateTime utcNow)
        => enqueuedAtUtc != default && utcNow - enqueuedAtUtc > MaxReplayAge;
}
