using System.Net;
using System.Text;
using FamilyOS.Infrastructure.Kroger;
using Microsoft.Extensions.Options;

namespace FamilyOS.Infrastructure.Tests.Kroger;

public sealed class KrogerApiClientTests
{
    [Fact]
    public async Task Application_token_uses_basic_auth_and_client_credentials()
    {
        var handler = new StubHandler((request, _) =>
        {
            Assert.Equal("Basic", request.Headers.Authorization?.Scheme);
            Assert.Equal("grant_type=client_credentials&scope=product.compact+product.detail+location.compact+location.detail",
                request.Content!.ReadAsStringAsync().GetAwaiter().GetResult());
            return Json(HttpStatusCode.OK, """{"access_token":"app-token","token_type":"bearer","expires_in":1800,"scope":"product.compact"}""");
        });
        var client = CreateClient(handler);

        var token = await client.GetApplicationTokenAsync();

        Assert.Equal("app-token", token.AccessToken);
        Assert.Equal("bearer", token.TokenType);
    }

    [Fact]
    public async Task Product_search_uses_cached_application_token_and_encodes_filters()
    {
        var calls = 0;
        var handler = new StubHandler((request, _) =>
        {
            calls++;
            if (request.RequestUri!.AbsolutePath.EndsWith("/connect/oauth2/token", StringComparison.Ordinal))
                return Json(HttpStatusCode.OK, """{"access_token":"app-token","token_type":"bearer","expires_in":1800}""");

            Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
            Assert.Equal("app-token", request.Headers.Authorization?.Parameter);
            Assert.Contains("filter.term=whole%20milk", request.RequestUri.Query, StringComparison.Ordinal);
            Assert.Contains("filter.locationId=123", request.RequestUri.Query, StringComparison.Ordinal);
            return Json(HttpStatusCode.OK, """{"data":[{"productId":"123"}]}""");
        });
        var client = CreateClient(handler);

        using var result = await client.SearchProductsAsync(new KrogerProductSearch("whole milk", "123"));

        Assert.Equal(2, calls);
        Assert.Single(result.RootElement.GetProperty("data").EnumerateArray());
    }

    [Fact]
    public void Authorization_url_includes_state_pkce_and_requested_scopes()
    {
        var client = CreateClient(new StubHandler((_, _) => throw new InvalidOperationException()));

        var url = client.CreateAuthorizationUrl("csrf-state", "pkce-challenge", "profile.compact cart.basic:write");

        Assert.Contains("response_type=code", url, StringComparison.Ordinal);
        Assert.Contains("code_challenge_method=S256", url, StringComparison.Ordinal);
        Assert.Contains("state=csrf-state", url, StringComparison.Ordinal);
        Assert.Contains("scope=profile.compact%20cart.basic%3Awrite", url, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Cart_add_uses_shopper_bearer_token_and_upc_quantities()
    {
        var handler = new StubHandler((request, _) =>
        {
            Assert.Equal(HttpMethod.Put, request.Method);
            Assert.Equal("cart/add", request.RequestUri!.AbsolutePath.TrimStart('/').Replace("v1/", "", StringComparison.Ordinal));
            Assert.Equal("shopper-token", request.Headers.Authorization?.Parameter);
            var body = request.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
            Assert.Contains("0001111041700", body, StringComparison.Ordinal);
            Assert.Contains("\"quantity\":2", body, StringComparison.Ordinal);
            return Json(HttpStatusCode.OK, """{"success":true}""");
        });
        var client = CreateClient(handler);

        using var result = await client.AddItemsToCartAsync("shopper-token",
            new KrogerCartAddRequest([new KrogerCartItem("0001111041700", 2)]));

        Assert.True(result.RootElement.GetProperty("success").GetBoolean());
    }

    private static KrogerApiClient CreateClient(HttpMessageHandler handler)
    {
        var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.kroger.com/v1/") };
        var options = Options.Create(new KrogerOptions
        {
            ClientId = "client-id",
            ClientSecret = "client-secret",
            RedirectUri = "https://familyos.example/api/integrations/kroger/callback"
        });
        return new KrogerApiClient(http, options);
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string content)
        => new(status) { Content = new StringContent(content, Encoding.UTF8, "application/json") };

    private sealed class StubHandler(Func<HttpRequestMessage, CancellationToken, HttpResponseMessage> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(send(request, cancellationToken));
    }
}
