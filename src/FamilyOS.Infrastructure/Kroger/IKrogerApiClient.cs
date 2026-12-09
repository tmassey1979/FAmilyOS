using System.Text.Json;

namespace FamilyOS.Infrastructure.Kroger;

/// <summary>
/// Server-side client for Kroger's self-service Public APIs. Shopper operations
/// require an access token obtained through the shopper authorization-code flow.
/// </summary>
public interface IKrogerApiClient
{
    bool IsConfigured { get; }
    Task<KrogerTokenResponse> GetApplicationTokenAsync(CancellationToken ct = default);
    string CreateAuthorizationUrl(string state, string codeChallenge, string scope, string? redirectUri = null);
    Task<KrogerTokenResponse> ExchangeAuthorizationCodeAsync(string code, string codeVerifier, CancellationToken ct = default);
    Task<KrogerTokenResponse> RefreshShopperTokenAsync(string refreshToken, CancellationToken ct = default);

    Task<JsonDocument> SearchProductsAsync(KrogerProductSearch search, CancellationToken ct = default);
    Task<JsonDocument> GetProductAsync(string productId, string? locationId = null, CancellationToken ct = default);
    Task<JsonDocument> SearchLocationsAsync(KrogerLocationSearch search, CancellationToken ct = default);
    Task<JsonDocument> GetLocationAsync(string locationId, CancellationToken ct = default);
    Task<JsonDocument> GetChainsAsync(CancellationToken ct = default);
    Task<JsonDocument> GetChainAsync(string chainId, CancellationToken ct = default);
    Task<JsonDocument> GetDepartmentsAsync(CancellationToken ct = default);
    Task<JsonDocument> GetDepartmentAsync(string departmentId, CancellationToken ct = default);
    Task<JsonDocument> GetCustomerProfileAsync(string shopperAccessToken, CancellationToken ct = default);
    Task<JsonDocument> AddItemsToCartAsync(string shopperAccessToken, KrogerCartAddRequest request, CancellationToken ct = default);
}
