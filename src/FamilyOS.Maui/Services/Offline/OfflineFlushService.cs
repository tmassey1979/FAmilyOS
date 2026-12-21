using System.Net.Http.Headers;
using FamilyOS.Maui.Services;
using FamilyOS.Maui.Configuration;

namespace FamilyOS.Maui.Services.Offline;

/// <summary>
/// Replays queued mutations when connectivity returns. Uses current access token on each attempt.
/// </summary>
public sealed class OfflineFlushService
{
    private readonly OfflineStore _store;
    private readonly IAuthSessionService _auth;
    private readonly HttpClient _http;
    private readonly SemaphoreSlim _flushLock = new(1, 1);
    private readonly Func<DateTime> _utcNow;

    public OfflineFlushService(OfflineStore store, IAuthSessionService auth, HttpClient http, Func<DateTime>? utcNow = null)
    {
        _store = store;
        _auth = auth;
        _http = http;
        _utcNow = utcNow ?? (() => DateTime.UtcNow);
        _http.Timeout = TimeSpan.FromSeconds(30);
    }

    public async Task<int> FlushAsync(CancellationToken ct = default)
    {
        if (!_store.HasScope)
            return 0;

        if (!await _flushLock.WaitAsync(0, ct).ConfigureAwait(false))
            return 0;

        try
        {
            var scopeKey = _store.ScopeKey;
            if (scopeKey is null)
                return 0;

            var queue = _store.GetQueue(scopeKey);
            var flushed = 0;
            foreach (var item in queue.ToList())
            {
                ct.ThrowIfCancellationRequested();
                if (!string.Equals(_store.ScopeKey, scopeKey, StringComparison.Ordinal))
                    return flushed;
                // The queue is FIFO: stop at the first blocked item so later mutations
                // cannot overtake a prerequisite that failed or is waiting for retry.
                if (!OfflineReplayResponsePolicy.CanReplay(item.RequiresUserAction))
                    return flushed;
                if (item.NextAttemptAtUtc is { } nextAttempt && nextAttempt > _utcNow())
                    return flushed;
                // Past the replay horizon the server may have purged this key, so an
                // automatic replay could apply as a brand-new operation. Hold it for the
                // member to review or discard instead.
                if (OfflineReplayHorizon.IsExpired(item.EnqueuedAtUtc, _utcNow()))
                {
                    _store.MarkRequiresUserAction(item.Id, OfflineReplayHorizon.ExpiredStatusCode, scopeKey);
                    return flushed;
                }
                try
                {
                    using var req = new HttpRequestMessage(new HttpMethod(item.Method), OfflineMutationUrl.Create(FamilyOsEndpointConfiguration.Current.ApiBaseUri, item.Path));
                    req.Headers.Accept.ParseAdd("application/json");
                    req.Headers.TryAddWithoutValidation(OfflineQueueingHandler.ReplayBypassHeader, "true");
                    req.Headers.TryAddWithoutValidation(OfflineQueueingHandler.IdempotencyHeader, item.Id);
                    var token = await _auth.GetAccessTokenAsync(ct).ConfigureAwait(false);
                    if (string.IsNullOrWhiteSpace(token))
                    {
                        _store.MarkOffline();
                        return flushed;
                    }

                    if (!string.Equals(_store.ScopeKey, scopeKey, StringComparison.Ordinal))
                        return flushed;

                    req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

                    if (!string.IsNullOrEmpty(item.Body))
                        req.Content = new StringContent(item.Body, System.Text.Encoding.UTF8, "application/json");

                    using var res = await _http.SendAsync(req, ct).ConfigureAwait(false);
                    // The account can change while the network request is in flight.
                    // Never apply its result to a different account's queue.
                    if (!string.Equals(_store.ScopeKey, scopeKey, StringComparison.Ordinal))
                        return flushed;

                    var disposition = OfflineReplayResponsePolicy.Resolve(res.StatusCode, item.Method);
                    switch (disposition)
                    {
                        case OfflineReplayDisposition.Remove:
                            _store.RemoveFromQueue(item.Id, scopeKey);
                            flushed++;
                            break;
                        case OfflineReplayDisposition.RequiresUserAction:
                            // Keep the mutation so the user can correct, retry, or discard it explicitly.
                            _store.MarkRequiresUserAction(item.Id, (int)res.StatusCode, scopeKey);
                            return flushed;
                        case OfflineReplayDisposition.RetryLater:
                            _store.BumpAttempt(item.Id, scopeKey);
                            _store.MarkOffline();
                            return flushed;
                        default:
                            throw new ArgumentOutOfRangeException(nameof(disposition), disposition, "Unknown offline replay disposition.");
                    }
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception)
                {
                    if (!string.Equals(_store.ScopeKey, scopeKey, StringComparison.Ordinal))
                        return flushed;

                    _store.BumpAttempt(item.Id, scopeKey);
                    _store.MarkOffline();
                    break;
                }
            }

            if (flushed > 0)
                _store.MarkOnline();
            return flushed;
        }
        finally
        {
            _flushLock.Release();
        }
    }

}
