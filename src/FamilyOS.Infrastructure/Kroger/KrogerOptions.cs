namespace FamilyOS.Infrastructure.Kroger;

public sealed class KrogerOptions
{
    public const string SectionName = "Kroger";

    public string ClientId { get; set; } = string.Empty;
    public string ClientSecret { get; set; } = string.Empty;
    public string RedirectUri { get; set; } = string.Empty;
    public string ApiBaseUrl { get; set; } = "https://api.kroger.com/v1/";
    public string AuthorizationBaseUrl { get; set; } = "https://api.kroger.com/v1/connect/oauth2/";
    public string ProductScopes { get; set; } = "product.compact product.detail";
    public string LocationScopes { get; set; } = "location.compact location.detail";
    public string IdentityScopes { get; set; } = "profile.compact";
    public string CartScopes { get; set; } = "cart.basic:write";

    public string PublicScopes => string.Join(' ',
        new[] { ProductScopes, LocationScopes }.Where(x => !string.IsNullOrWhiteSpace(x)));

    public string ShopperScopes => string.Join(' ',
        new[] { IdentityScopes, CartScopes }.Where(x => !string.IsNullOrWhiteSpace(x)));
}

public sealed record KrogerTokenResponse(
    string AccessToken,
    string TokenType,
    int ExpiresIn,
    string? Scope,
    string? RefreshToken);

public sealed record KrogerProductSearch(
    string Term,
    string? LocationId = null,
    int? Limit = null,
    int? Start = null,
    string? Brand = null,
    string? Fulfillment = null);

public sealed record KrogerLocationSearch(
    string? ZipCode = null,
    double? Latitude = null,
    double? Longitude = null,
    int? RadiusInMiles = null,
    int? Limit = null,
    int? Start = null,
    string? Chain = null);

public sealed record KrogerCartItem(string Upc, int Quantity);

public sealed record KrogerCartAddRequest(IReadOnlyList<KrogerCartItem> Items);
