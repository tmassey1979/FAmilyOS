using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;

namespace FamilyOS.Api.Billing;

public sealed record GooglePlaySubscriptionLineItem(
    string ProductId,
    string? BasePlanId,
    string? OfferId,
    DateTimeOffset? ExpiresAtUtc);

public sealed record GooglePlaySubscriptionSnapshot(
    string SubscriptionState,
    string AcknowledgementState,
    string? LatestOrderId,
    DateTimeOffset? StartTimeUtc,
    string? ObfuscatedExternalAccountId,
    IReadOnlyList<GooglePlaySubscriptionLineItem> LineItems);

public interface IGooglePlayDeveloperApiClient
{
    bool IsConfigured { get; }
    Task<GooglePlaySubscriptionSnapshot> GetSubscriptionAsync(string purchaseToken, CancellationToken ct);
    Task AcknowledgeSubscriptionAsync(string productId, string purchaseToken, CancellationToken ct);
}

/// <summary>
/// Minimal Android Publisher API client. Service-account credentials are read only
/// from deployment configuration; purchase tokens are never logged.
/// </summary>
public sealed class GooglePlayDeveloperApiClient : IGooglePlayDeveloperApiClient
{
    private const string PublisherScope = "https://www.googleapis.com/auth/androidpublisher";
    private const string TokenEndpoint = "https://oauth2.googleapis.com/token";
    private readonly HttpClient _http;
    private readonly IConfiguration _configuration;
    private readonly SemaphoreSlim _tokenLock = new(1, 1);
    private string? _accessToken;
    private DateTimeOffset _accessTokenExpiresAt;

    public GooglePlayDeveloperApiClient(HttpClient http, IConfiguration configuration)
    {
        _http = http;
        _configuration = configuration;
    }

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(_configuration["Billing:GooglePlay:PackageName"])
        && !string.IsNullOrWhiteSpace(_configuration["Billing:GooglePlay:ServiceAccountJson"]);

    public async Task<GooglePlaySubscriptionSnapshot> GetSubscriptionAsync(
        string purchaseToken,
        CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(purchaseToken);
        var packageName = RequiredSetting("Billing:GooglePlay:PackageName");
        var accessToken = await GetAccessTokenAsync(ct);
        var path = $"https://androidpublisher.googleapis.com/androidpublisher/v3/applications/{Uri.EscapeDataString(packageName)}/purchases/subscriptionsv2/tokens/{Uri.EscapeDataString(purchaseToken)}";
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
        var root = document.RootElement;

        var lineItems = new List<GooglePlaySubscriptionLineItem>();
        if (root.TryGetProperty("lineItems", out var items) && items.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in items.EnumerateArray())
            {
                var productId = ReadString(item, "productId");
                if (string.IsNullOrWhiteSpace(productId))
                    continue;
                string? basePlanId = null;
                string? offerId = null;
                if (item.TryGetProperty("offerDetails", out var offer))
                {
                    basePlanId = ReadString(offer, "basePlanId");
                    offerId = ReadString(offer, "offerId");
                }

                DateTimeOffset? expiry = null;
                var expiryText = ReadString(item, "expiryTime");
                if (DateTimeOffset.TryParse(expiryText, out var parsedExpiry))
                    expiry = parsedExpiry.ToUniversalTime();
                lineItems.Add(new GooglePlaySubscriptionLineItem(productId, basePlanId, offerId, expiry));
            }
        }

        var obfuscatedAccountId = root.TryGetProperty("externalAccountIdentifiers", out var identifiers)
            ? ReadString(identifiers, "obfuscatedExternalAccountId")
            : null;
        DateTimeOffset? startTime = null;
        if (DateTimeOffset.TryParse(ReadString(root, "startTime"), out var parsedStart))
            startTime = parsedStart.ToUniversalTime();

        return new GooglePlaySubscriptionSnapshot(
            ReadString(root, "subscriptionState") ?? string.Empty,
            ReadString(root, "acknowledgementState") ?? string.Empty,
            ReadString(root, "latestOrderId"),
            startTime,
            obfuscatedAccountId,
            lineItems);
    }

    public async Task AcknowledgeSubscriptionAsync(
        string productId,
        string purchaseToken,
        CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(productId);
        ArgumentException.ThrowIfNullOrWhiteSpace(purchaseToken);
        var packageName = RequiredSetting("Billing:GooglePlay:PackageName");
        var accessToken = await GetAccessTokenAsync(ct);
        var path = $"https://androidpublisher.googleapis.com/androidpublisher/v3/applications/{Uri.EscapeDataString(packageName)}/purchases/subscriptions/{Uri.EscapeDataString(productId)}/tokens/{Uri.EscapeDataString(purchaseToken)}:acknowledge";
        using var request = new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = new StringContent("{}", Encoding.UTF8, "application/json")
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();
    }

    private async Task<string> GetAccessTokenAsync(CancellationToken ct)
    {
        if (_accessToken is not null && _accessTokenExpiresAt > DateTimeOffset.UtcNow.AddMinutes(1))
            return _accessToken;

        await _tokenLock.WaitAsync(ct);
        try
        {
            if (_accessToken is not null && _accessTokenExpiresAt > DateTimeOffset.UtcNow.AddMinutes(1))
                return _accessToken;

            using var credentials = JsonDocument.Parse(RequiredSetting("Billing:GooglePlay:ServiceAccountJson"));
            var account = credentials.RootElement;
            var email = ReadString(account, "client_email");
            var privateKey = ReadString(account, "private_key");
            var tokenUri = ReadString(account, "token_uri");
            if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(privateKey)
                || !string.Equals(tokenUri, TokenEndpoint, StringComparison.Ordinal))
                throw new InvalidOperationException("Google Play service-account configuration is invalid.");

            var now = DateTimeOffset.UtcNow;
            var header = Base64UrlEncode(JsonSerializer.SerializeToUtf8Bytes(new { alg = "RS256", typ = "JWT" }));
            var claims = Base64UrlEncode(JsonSerializer.SerializeToUtf8Bytes(new
            {
                iss = email,
                scope = PublisherScope,
                aud = TokenEndpoint,
                iat = now.ToUnixTimeSeconds(),
                exp = now.AddMinutes(55).ToUnixTimeSeconds()
            }));
            var unsignedAssertion = $"{header}.{claims}";
            using var rsa = RSA.Create();
            rsa.ImportFromPem(privateKey);
            var signature = rsa.SignData(
                Encoding.ASCII.GetBytes(unsignedAssertion),
                HashAlgorithmName.SHA256,
                RSASignaturePadding.Pkcs1);
            var assertion = $"{unsignedAssertion}.{Base64UrlEncode(signature)}";

            using var tokenRequest = new HttpRequestMessage(HttpMethod.Post, TokenEndpoint)
            {
                Content = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["grant_type"] = "urn:ietf:params:oauth:grant-type:jwt-bearer",
                    ["assertion"] = assertion
                })
            };
            using var tokenResponse = await _http.SendAsync(tokenRequest, ct);
            tokenResponse.EnsureSuccessStatusCode();
            await using var tokenStream = await tokenResponse.Content.ReadAsStreamAsync(ct);
            using var tokenDocument = await JsonDocument.ParseAsync(tokenStream, cancellationToken: ct);
            _accessToken = ReadString(tokenDocument.RootElement, "access_token");
            var expiresIn = tokenDocument.RootElement.TryGetProperty("expires_in", out var expires)
                && expires.TryGetInt32(out var seconds) ? seconds : 0;
            if (string.IsNullOrWhiteSpace(_accessToken) || expiresIn <= 60)
                throw new InvalidOperationException("Google Play access-token response was invalid.");
            _accessTokenExpiresAt = now.AddSeconds(expiresIn);
            return _accessToken;
        }
        finally
        {
            _tokenLock.Release();
        }
    }

    private string RequiredSetting(string key)
        => _configuration[key] is { Length: > 0 } value
            ? value
            : throw new InvalidOperationException($"Required Google Play setting '{key}' is not configured.");

    private static string? ReadString(JsonElement element, string property)
        => element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static string Base64UrlEncode(byte[] value)
        => Convert.ToBase64String(value).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
