using System.Net.Http.Headers;

namespace FamilyOS.Maui.Services;

/// <summary>
/// Loads household-private profile photos. The API serves <c>/avatars/*</c> only to signed-in
/// members of the same household, so images are fetched with the bearer token instead of
/// a plain URI image source. The token is only ever sent to the FamilyOS API origin.
/// Photos are cached in memory for this session and cleared on sign-out or account change.
/// </summary>
public sealed class AvatarImageLoader
{
    private const int MaximumCachedImages = 64;
    private const long MaximumImageBytes = 5_000_000;

    private readonly HttpClient _http;
    private readonly Uri _apiBaseUri;
    private readonly Func<CancellationToken, Task<string?>> _getAccessToken;
    private readonly Dictionary<string, byte[]> _cache = new(StringComparer.Ordinal);
    private readonly LinkedList<string> _order = new();
    private readonly object _gate = new();

    public AvatarImageLoader(HttpClient http, Uri apiBaseUri, Func<CancellationToken, Task<string?>> getAccessToken)
    {
        _http = http ?? throw new ArgumentNullException(nameof(http));
        ArgumentNullException.ThrowIfNull(apiBaseUri);
        if (!apiBaseUri.IsAbsoluteUri)
            throw new ArgumentException("The API base URI must be absolute.", nameof(apiBaseUri));
        _apiBaseUri = apiBaseUri.AbsoluteUri.EndsWith('/') ? apiBaseUri : new Uri(apiBaseUri.AbsoluteUri + "/");
        _getAccessToken = getAccessToken ?? throw new ArgumentNullException(nameof(getAccessToken));
    }

    /// <summary>Resolves a stored avatar URL against the API, or returns null when it is not a FamilyOS avatar.</summary>
    public Uri? Resolve(string? avatarUrl)
    {
        if (string.IsNullOrWhiteSpace(avatarUrl))
            return null;

        var uri = Uri.TryCreate(avatarUrl, UriKind.Absolute, out var absolute)
                  && (absolute.Scheme == Uri.UriSchemeHttps || absolute.Scheme == Uri.UriSchemeHttp)
            ? absolute
            : new Uri(_apiBaseUri, avatarUrl.TrimStart('/'));

        return IsApiOrigin(uri) ? uri : null;
    }

    /// <summary>Returns the image bytes, or null when there is no photo or it cannot be loaded.</summary>
    public async Task<byte[]?> GetAsync(string? avatarUrl, CancellationToken cancellationToken = default)
    {
        var uri = Resolve(avatarUrl);
        if (uri is null)
            return null;

        var key = uri.AbsoluteUri;
        lock (_gate)
        {
            if (_cache.TryGetValue(key, out var cached))
                return cached;
        }

        var token = await _getAccessToken(cancellationToken);
        if (string.IsNullOrWhiteSpace(token))
            return null;

        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (!response.IsSuccessStatusCode)
            return null;
        if (response.Content.Headers.ContentLength is > MaximumImageBytes)
            return null;
        var mediaType = response.Content.Headers.ContentType?.MediaType;
        if (mediaType is null || !mediaType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
            return null;

        var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken);
        if (bytes.Length == 0 || bytes.Length > MaximumImageBytes)
            return null;

        lock (_gate)
        {
            if (!_cache.ContainsKey(key))
            {
                _cache[key] = bytes;
                _order.AddLast(key);
                while (_order.Count > MaximumCachedImages)
                {
                    _cache.Remove(_order.First!.Value);
                    _order.RemoveFirst();
                }
            }
        }

        return bytes;
    }

    /// <summary>Forget a photo after it changes, so the next load fetches the new one.</summary>
    public void Invalidate(string? avatarUrl)
    {
        var uri = Resolve(avatarUrl);
        if (uri is null)
            return;
        lock (_gate)
        {
            if (_cache.Remove(uri.AbsoluteUri))
                _order.Remove(uri.AbsoluteUri);
        }
    }

    /// <summary>Drop every cached photo. Call on sign-out, session expiry and household change.</summary>
    public void Clear()
    {
        lock (_gate)
        {
            _cache.Clear();
            _order.Clear();
        }
    }

    private bool IsApiOrigin(Uri uri) =>
        uri.Scheme == _apiBaseUri.Scheme
        && string.Equals(uri.Host, _apiBaseUri.Host, StringComparison.OrdinalIgnoreCase)
        && uri.Port == _apiBaseUri.Port;
}
