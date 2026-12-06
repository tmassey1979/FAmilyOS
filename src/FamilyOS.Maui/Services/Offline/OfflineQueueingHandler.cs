namespace FamilyOS.Maui.Services.Offline;

/// <summary>
/// Persists a conservative allowlist of idempotent API mutations when transport fails.
/// Requests outside the configured API origin or allowlist are never queued.
/// </summary>
public sealed class OfflineQueueingHandler : DelegatingHandler
{
    public const string ReplayBypassHeader = "X-FamilyOS-Offline-Replay";
    public const string IdempotencyHeader = "Idempotency-Key";
    private readonly OfflineStore _store;
    private readonly Uri _apiBaseUri;

    public OfflineQueueingHandler(OfflineStore store, Uri apiBaseUri, HttpMessageHandler? innerHandler = null)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _apiBaseUri = NormalizeBaseUri(apiBaseUri);
        InnerHandler = innerHandler ?? new HttpClientHandler();
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request.Headers.Contains(ReplayBypassHeader)
            || request.RequestUri is not { IsAbsoluteUri: true } requestUri
            || !IsApiRequest(requestUri)
            || !OfflineMutationPolicy.CanQueue(request.Method.Method, GetRelativePath(requestUri))
            || !HasSupportedContent(request.Content))
            return await base.SendAsync(request, cancellationToken).ConfigureAwait(false);

        var idempotencyKey = request.Headers.TryGetValues(IdempotencyHeader, out var existingKeys)
            ? existingKeys.FirstOrDefault()
            : null;
        idempotencyKey ??= Guid.NewGuid().ToString("N");
        request.Headers.Remove(IdempotencyHeader);
        request.Headers.TryAddWithoutValidation(IdempotencyHeader, idempotencyKey);

        try
        {
            return await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException ex) when (_store.HasScope)
        {
            await QueueAsync(request, cancellationToken, ex, idempotencyKey).ConfigureAwait(false);
            throw;
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested && _store.HasScope)
        {
            await QueueAsync(request, cancellationToken, ex, idempotencyKey).ConfigureAwait(false);
            throw;
        }
    }

    private async Task QueueAsync(HttpRequestMessage request, CancellationToken cancellationToken, Exception transportException, string idempotencyKey)
    {
        var path = GetRelativePath(request.RequestUri!);
        var body = request.Content is null
            ? null
            : await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        var mutation = _store.Enqueue(path, request.Method.Method, body, idempotencyKey);
        throw new OfflineMutationQueuedException(mutation.Id, transportException);
    }

    private bool IsApiRequest(Uri requestUri) =>
        requestUri.Scheme == _apiBaseUri.Scheme
        && string.Equals(requestUri.Host, _apiBaseUri.Host, StringComparison.OrdinalIgnoreCase)
        && requestUri.Port == _apiBaseUri.Port
        && requestUri.AbsolutePath.StartsWith(_apiBaseUri.AbsolutePath, StringComparison.Ordinal);

    private string GetRelativePath(Uri requestUri)
    {
        var relative = _apiBaseUri.MakeRelativeUri(requestUri);
        return Uri.UnescapeDataString(relative.OriginalString);
    }

    private static bool HasSupportedContent(HttpContent? content)
    {
        if (content is null)
            return true;

        return content.Headers.ContentType?.MediaType?.Equals("application/json", StringComparison.OrdinalIgnoreCase) == true;
    }

    private static Uri NormalizeBaseUri(Uri baseUri)
    {
        ArgumentNullException.ThrowIfNull(baseUri);
        if (!baseUri.IsAbsoluteUri || (baseUri.Scheme != Uri.UriSchemeHttps && baseUri.Scheme != Uri.UriSchemeHttp))
            throw new ArgumentException("The API base URI must be an absolute HTTP(S) URI.", nameof(baseUri));

        return baseUri.AbsoluteUri.EndsWith("/", StringComparison.Ordinal)
            ? baseUri
            : new Uri(baseUri.AbsoluteUri + "/", UriKind.Absolute);
    }
}
