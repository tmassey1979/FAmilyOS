using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Net.Http.Json;
using Microsoft.Extensions.Options;
using Microsoft.AspNetCore.WebUtilities;

namespace FamilyOS.Infrastructure.Kroger;

public sealed class KrogerApiClient : IKrogerApiClient
{
    private const string TokenPath = "connect/oauth2/token";
    private readonly HttpClient _http;
    private readonly KrogerOptions _options;
    private readonly SemaphoreSlim _applicationTokenLock = new(1, 1);
    private string? _applicationAccessToken;
    private DateTimeOffset _applicationTokenExpiresAt;

    public KrogerApiClient(HttpClient http, IOptions<KrogerOptions> options)
    {
        _http = http;
        _options = options.Value;
        _http.BaseAddress ??= new Uri(EnsureTrailingSlash(_options.ApiBaseUrl), UriKind.Absolute);
    }

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(_options.ClientId) &&
        !string.IsNullOrWhiteSpace(_options.ClientSecret);

    public async Task<KrogerTokenResponse> GetApplicationTokenAsync(CancellationToken ct = default)
    {
        EnsureConfigured();
        await _applicationTokenLock.WaitAsync(ct);
        try
        {
            if (!string.IsNullOrWhiteSpace(_applicationAccessToken) &&
                _applicationTokenExpiresAt > DateTimeOffset.UtcNow.AddMinutes(1))
            {
                return new KrogerTokenResponse(_applicationAccessToken, "Bearer",
                    (int)(_applicationTokenExpiresAt - DateTimeOffset.UtcNow).TotalSeconds,
                    _options.PublicScopes, null);
            }

            var token = await RequestTokenAsync(new Dictionary<string, string>
            {
                ["grant_type"] = "client_credentials",
                ["scope"] = _options.PublicScopes
            }, ct);

            _applicationAccessToken = token.AccessToken;
            _applicationTokenExpiresAt = DateTimeOffset.UtcNow.AddSeconds(token.ExpiresIn);
            return token;
        }
        finally
        {
            _applicationTokenLock.Release();
        }
    }

    public string CreateAuthorizationUrl(string state, string codeChallenge, string scope, string? redirectUri = null)
    {
        EnsureConfigured();
        ArgumentException.ThrowIfNullOrWhiteSpace(state);
        ArgumentException.ThrowIfNullOrWhiteSpace(codeChallenge);
        ArgumentException.ThrowIfNullOrWhiteSpace(scope);

        var baseUrl = EnsureTrailingSlash(_options.AuthorizationBaseUrl);
        var uri = new Uri(new Uri(baseUrl), "authorize");
        var query = new Dictionary<string, string?>
        {
            ["client_id"] = _options.ClientId,
            ["redirect_uri"] = redirectUri ?? _options.RedirectUri,
            ["response_type"] = "code",
            ["scope"] = scope,
            ["state"] = state,
            ["code_challenge"] = codeChallenge,
            ["code_challenge_method"] = "S256"
        };
        return QueryHelpers.AddQueryString(uri.ToString(), query);
    }

    public Task<KrogerTokenResponse> ExchangeAuthorizationCodeAsync(
        string code, string codeVerifier, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentException.ThrowIfNullOrWhiteSpace(codeVerifier);
        return RequestTokenAsync(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["redirect_uri"] = _options.RedirectUri,
            ["code_verifier"] = codeVerifier
        }, ct);
    }

    public Task<KrogerTokenResponse> RefreshShopperTokenAsync(
        string refreshToken, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(refreshToken);
        return RequestTokenAsync(new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["refresh_token"] = refreshToken
        }, ct);
    }

    public Task<JsonDocument> SearchProductsAsync(KrogerProductSearch search, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(search.Term);
        var query = new Dictionary<string, string?>
        {
            ["filter.term"] = search.Term,
            ["filter.locationId"] = search.LocationId,
            ["filter.limit"] = search.Limit?.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["filter.start"] = search.Start?.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["filter.brand"] = search.Brand,
            ["filter.fulfillment"] = search.Fulfillment
        };
        return SendApplicationGetAsync("products", query, ct);
    }

    public Task<JsonDocument> GetProductAsync(string productId, string? locationId = null, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(productId);
        return SendApplicationGetAsync($"products/{Uri.EscapeDataString(productId)}",
            new Dictionary<string, string?> { ["filter.locationId"] = locationId }, ct);
    }

    public Task<JsonDocument> SearchLocationsAsync(KrogerLocationSearch search, CancellationToken ct = default)
    {
        var query = new Dictionary<string, string?>
        {
            ["filter.zipCode.near"] = search.ZipCode,
            ["filter.lat.near"] = search.Latitude?.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["filter.lon.near"] = search.Longitude?.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["filter.radiusInMiles"] = search.RadiusInMiles?.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["filter.limit"] = search.Limit?.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["filter.start"] = search.Start?.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["filter.chain"] = search.Chain
        };
        return SendApplicationGetAsync("locations", query, ct);
    }

    public Task<JsonDocument> GetLocationAsync(string locationId, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(locationId);
        return SendApplicationGetAsync($"locations/{Uri.EscapeDataString(locationId)}", null, ct);
    }

    public Task<JsonDocument> GetChainsAsync(CancellationToken ct = default)
        => SendApplicationGetAsync("chains", null, ct);

    public Task<JsonDocument> GetChainAsync(string chainId, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(chainId);
        return SendApplicationGetAsync($"chains/{Uri.EscapeDataString(chainId)}", null, ct);
    }

    public Task<JsonDocument> GetDepartmentsAsync(CancellationToken ct = default)
        => SendApplicationGetAsync("departments", null, ct);

    public Task<JsonDocument> GetDepartmentAsync(string departmentId, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(departmentId);
        return SendApplicationGetAsync($"departments/{Uri.EscapeDataString(departmentId)}", null, ct);
    }

    public Task<JsonDocument> GetCustomerProfileAsync(string shopperAccessToken, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(shopperAccessToken);
        return SendShopperGetAsync("identity/profile", shopperAccessToken, ct);
    }

    public async Task<JsonDocument> AddItemsToCartAsync(
        string shopperAccessToken, KrogerCartAddRequest request, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(shopperAccessToken);
        ArgumentNullException.ThrowIfNull(request);
        if (request.Items.Count == 0)
            throw new ArgumentException("At least one cart item is required.", nameof(request));
        if (request.Items.Any(item => string.IsNullOrWhiteSpace(item.Upc) || item.Quantity <= 0))
            throw new ArgumentException("Each cart item must have a UPC and a positive quantity.", nameof(request));

        using var message = new HttpRequestMessage(HttpMethod.Put, "cart/add")
        {
            Content = JsonContent.Create(request)
        };
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", shopperAccessToken);
        return await SendJsonAsync(message, ct);
    }

    private async Task<JsonDocument> SendApplicationGetAsync(
        string path, IDictionary<string, string?>? query, CancellationToken ct)
    {
        var token = await GetApplicationTokenAsync(ct);
        var uri = query is null ? path : QueryHelpers.AddQueryString(path, query);
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);
        return await SendJsonAsync(request, ct);
    }

    private async Task<JsonDocument> SendShopperGetAsync(
        string path, string accessToken, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return await SendJsonAsync(request, ct);
    }

    private async Task<KrogerTokenResponse> RequestTokenAsync(
        IDictionary<string, string> form, CancellationToken ct)
    {
        EnsureConfigured();
        using var request = new HttpRequestMessage(HttpMethod.Post, TokenPath)
        {
            Content = new FormUrlEncodedContent(form)
        };
        var credentials = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{_options.ClientId}:{_options.ClientSecret}"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", credentials);
        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        await EnsureSuccessAsync(response, ct);
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
        var root = document.RootElement;
        var accessToken = ReadString(root, "access_token");
        var tokenType = ReadString(root, "token_type") ?? "Bearer";
        var expiresIn = root.TryGetProperty("expires_in", out var expires) && expires.TryGetInt32(out var seconds)
            ? seconds : 0;
        if (string.IsNullOrWhiteSpace(accessToken) || expiresIn <= 0)
            throw new InvalidOperationException("Kroger returned an invalid OAuth token response.");

        return new KrogerTokenResponse(accessToken, tokenType, expiresIn,
            ReadString(root, "scope"), ReadString(root, "refresh_token"));
    }

    private async Task<JsonDocument> SendJsonAsync(HttpRequestMessage request, CancellationToken ct)
    {
        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        await EnsureSuccessAsync(response, ct);
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        return await JsonDocument.ParseAsync(stream, cancellationToken: ct);
    }

    private static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken ct)
    {
        if (response.IsSuccessStatusCode)
            return;

        var status = (int)response.StatusCode;
        var body = await response.Content.ReadAsStringAsync(ct);
        // Do not echo request headers or tokens; retain a bounded provider error body for diagnostics.
        var safeBody = body.Length > 1024 ? body[..1024] : body;
        throw new HttpRequestException(
            $"Kroger API request failed with HTTP {status} ({response.StatusCode}). Response: {safeBody}",
            null, response.StatusCode);
    }

    private void EnsureConfigured()
    {
        if (!IsConfigured)
            throw new InvalidOperationException("Kroger API credentials are not configured. Set Kroger:ClientId and Kroger:ClientSecret on the API host.");
    }

    private static string? ReadString(JsonElement element, string property)
        => element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() : null;

    private static string EnsureTrailingSlash(string value)
        => value.EndsWith("/", StringComparison.Ordinal) ? value : value + "/";
}
