using FamilyOS.Maui.Configuration;
using FamilyOS.Maui.Services.Api;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace FamilyOS.Maui.Services;

/// <summary>Authenticated FamilyOS proxy client for Kroger catalog and store discovery.</summary>
public sealed class KrogerApiClient
{
    private static readonly Uri ApiBaseUri = FamilyOsEndpointConfiguration.Current.ApiBaseUri;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly HttpClient _http;
    private readonly IAuthSessionService _auth;

    public KrogerApiClient(HttpClient http, IAuthSessionService auth)
    {
        _http = http;
        _auth = auth;
    }

    public Task<KrogerStatusDto> GetStatusAsync(CancellationToken ct = default)
        => SendAsync<KrogerStatusDto>(HttpMethod.Get, "api/kroger/status", null, ct);

    public Task<JsonDocument> SearchProductsAsync(
        string term, string? locationId = null, int limit = 20, CancellationToken ct = default)
    {
        var query = new Dictionary<string, string?>
        {
            ["term"] = term,
            ["locationId"] = locationId,
            ["limit"] = limit.ToString(System.Globalization.CultureInfo.InvariantCulture)
        };
        return SendAsync<JsonDocument>(HttpMethod.Get, "api/kroger/products?" +
            BuildQuery(query), null, ct);
    }

    public Task<JsonDocument> SearchLocationsAsync(
        string? zipCode = null, double? latitude = null, double? longitude = null,
        int radiusInMiles = 20, CancellationToken ct = default)
    {
        var query = new Dictionary<string, string?>
        {
            ["zipCode"] = zipCode,
            ["latitude"] = latitude?.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["longitude"] = longitude?.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["radiusInMiles"] = radiusInMiles.ToString(System.Globalization.CultureInfo.InvariantCulture)
        };
        return SendAsync<JsonDocument>(HttpMethod.Get, "api/kroger/locations?" +
            BuildQuery(query), null, ct);
    }

    private static string BuildQuery(IReadOnlyDictionary<string, string?> values)
        => string.Join("&", values.Where(pair => pair.Value is not null)
            .Select(pair => $"{Uri.EscapeDataString(pair.Key)}={Uri.EscapeDataString(pair.Value!)}"));

    private async Task<T> SendAsync<T>(HttpMethod method, string path, HttpContent? content, CancellationToken ct)
    {
        var token = await _auth.GetAccessTokenAsync(ct);
        if (string.IsNullOrWhiteSpace(token))
            throw new FamilyApiException(HttpStatusCode.Unauthorized, "Sign in to search Kroger.");

        using var request = new HttpRequestMessage(method, new Uri(ApiBaseUri, path)) { Content = content };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Accept.ParseAdd("application/json");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(timeout.Token);
            var message = FamilyApiErrorParser.GetMessage(
                response.StatusCode, body, "FamilyOS could not complete the Kroger request.");
            throw new FamilyApiException(response.StatusCode, message);
        }

        await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
        return await JsonSerializer.DeserializeAsync<T>(stream, JsonOptions, timeout.Token)
            ?? throw new InvalidOperationException("The Kroger API returned an empty response.");
    }
}

public sealed record KrogerStatusDto(bool CatalogSearchConfigured);
