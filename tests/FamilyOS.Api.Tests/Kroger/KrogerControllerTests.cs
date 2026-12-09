using System.Text.Json;
using FamilyOS.Api.Controllers;
using FamilyOS.Infrastructure.Kroger;
using Microsoft.AspNetCore.Mvc;

namespace FamilyOS.Api.Tests.Kroger;

public sealed class KrogerControllerTests
{
    [Fact]
    public async Task SearchProducts_rejects_blank_terms_without_calling_provider()
    {
        var provider = new FakeKrogerApiClient();
        var controller = new KrogerController(provider);

        var result = await controller.SearchProducts("  ", null, null, null, 20, 0);

        Assert.IsType<BadRequestObjectResult>(result.Result);
        Assert.False(provider.SearchProductsCalled);
    }

    [Fact]
    public async Task SearchProducts_rejects_out_of_range_paging()
    {
        var provider = new FakeKrogerApiClient();
        var controller = new KrogerController(provider);

        var result = await controller.SearchProducts("milk", null, null, null, 100, 0);

        Assert.IsType<BadRequestObjectResult>(result.Result);
        Assert.False(provider.SearchProductsCalled);
    }

    [Fact]
    public async Task SearchProducts_forwards_valid_filters_to_provider()
    {
        var provider = new FakeKrogerApiClient { IsConfiguredValue = true };
        using var expected = JsonDocument.Parse("""{"data":[{"productId":"123"}]}""");
        provider.ProductResult = expected;
        var controller = new KrogerController(provider);

        var result = await controller.SearchProducts(" whole milk ", "store-1", "Kroger", "ais", 15, 5);

        Assert.IsType<OkObjectResult>(result.Result);
        Assert.True(provider.SearchProductsCalled);
        Assert.Equal(new KrogerProductSearch("whole milk", "store-1", 15, 5, "Kroger", "ais"), provider.LastProductSearch);
    }

    [Fact]
    public void Status_reports_whether_server_credentials_are_configured()
    {
        var controller = new KrogerController(new FakeKrogerApiClient { IsConfiguredValue = true });

        var result = Assert.IsType<OkObjectResult>(controller.Status().Result);
        var status = Assert.IsType<KrogerIntegrationStatusDto>(result.Value);

        Assert.True(status.CatalogSearchConfigured);
    }

    private sealed class FakeKrogerApiClient : IKrogerApiClient
    {
        public bool IsConfiguredValue { get; init; }
        public bool IsConfigured => IsConfiguredValue;
        public bool SearchProductsCalled { get; private set; }
        public KrogerProductSearch? LastProductSearch { get; private set; }
        public JsonDocument ProductResult { get; set; } = JsonDocument.Parse("""{"data":[]}""");

        public Task<KrogerTokenResponse> GetApplicationTokenAsync(CancellationToken ct = default)
            => throw new NotSupportedException();
        public string CreateAuthorizationUrl(string state, string codeChallenge, string scope, string? redirectUri = null)
            => throw new NotSupportedException();
        public Task<KrogerTokenResponse> ExchangeAuthorizationCodeAsync(string code, string codeVerifier, CancellationToken ct = default)
            => throw new NotSupportedException();
        public Task<KrogerTokenResponse> RefreshShopperTokenAsync(string refreshToken, CancellationToken ct = default)
            => throw new NotSupportedException();
        public Task<JsonDocument> SearchProductsAsync(KrogerProductSearch search, CancellationToken ct = default)
        {
            SearchProductsCalled = true;
            LastProductSearch = search;
            return Task.FromResult(ProductResult);
        }
        public Task<JsonDocument> GetProductAsync(string productId, string? locationId = null, CancellationToken ct = default)
            => throw new NotSupportedException();
        public Task<JsonDocument> SearchLocationsAsync(KrogerLocationSearch search, CancellationToken ct = default)
            => throw new NotSupportedException();
        public Task<JsonDocument> GetLocationAsync(string locationId, CancellationToken ct = default)
            => throw new NotSupportedException();
        public Task<JsonDocument> GetChainsAsync(CancellationToken ct = default)
            => throw new NotSupportedException();
        public Task<JsonDocument> GetChainAsync(string chainId, CancellationToken ct = default)
            => throw new NotSupportedException();
        public Task<JsonDocument> GetDepartmentsAsync(CancellationToken ct = default)
            => throw new NotSupportedException();
        public Task<JsonDocument> GetDepartmentAsync(string departmentId, CancellationToken ct = default)
            => throw new NotSupportedException();
        public Task<JsonDocument> GetCustomerProfileAsync(string shopperAccessToken, CancellationToken ct = default)
            => throw new NotSupportedException();
        public Task<JsonDocument> AddItemsToCartAsync(string shopperAccessToken, KrogerCartAddRequest request, CancellationToken ct = default)
            => throw new NotSupportedException();
    }
}
