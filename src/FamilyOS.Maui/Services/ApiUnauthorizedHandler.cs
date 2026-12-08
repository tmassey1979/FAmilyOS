using System.Net;

namespace FamilyOS.Maui.Services;

/// <summary>Coalesces concurrent API 401 responses into one session-expiry notification.</summary>
public sealed class ApiSessionExpiredSignal
{
    private int _raised;

    public event Action? SessionExpired;

    public void Notify()
    {
        if (Interlocked.Exchange(ref _raised, 1) == 0)
            SessionExpired?.Invoke();
    }

    public void Reset() => Volatile.Write(ref _raised, 0);
}

/// <summary>Detects rejected FamilyOS API sessions without intercepting Keycloak token requests.</summary>
public sealed class ApiUnauthorizedHandler : DelegatingHandler
{
    private readonly ApiSessionExpiredSignal _signal;
    private readonly Uri _apiBaseUri;

    public ApiUnauthorizedHandler(ApiSessionExpiredSignal signal, Uri apiBaseUri, HttpMessageHandler? innerHandler = null)
    {
        _signal = signal ?? throw new ArgumentNullException(nameof(signal));
        ArgumentNullException.ThrowIfNull(apiBaseUri);
        if (!apiBaseUri.IsAbsoluteUri)
            throw new ArgumentException("The API base URI must be absolute.", nameof(apiBaseUri));

        _apiBaseUri = apiBaseUri.AbsoluteUri.EndsWith("/", StringComparison.Ordinal)
            ? apiBaseUri
            : new Uri(apiBaseUri.AbsoluteUri + "/", UriKind.Absolute);
        InnerHandler = innerHandler ?? new HttpClientHandler();
    }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.Unauthorized
            && request.RequestUri is { IsAbsoluteUri: true } requestUri
            && IsFamilyApiRequest(requestUri))
        {
            _signal.Notify();
        }

        return response;
    }

    private bool IsFamilyApiRequest(Uri uri) =>
        uri.Scheme == _apiBaseUri.Scheme
        && string.Equals(uri.Host, _apiBaseUri.Host, StringComparison.OrdinalIgnoreCase)
        && uri.Port == _apiBaseUri.Port
        && uri.AbsolutePath.StartsWith(_apiBaseUri.AbsolutePath, StringComparison.Ordinal);
}
