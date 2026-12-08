using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using FamilyOS.Api.Billing;
using Microsoft.Extensions.Configuration;

namespace FamilyOS.Api.Tests.Billing;

public sealed class GooglePlayDeveloperApiClientTests
{
    [Fact]
    public async Task Reads_verified_subscription_v2_response_and_uses_server_credentials()
    {
        using var rsa = RSA.Create(2048);
        var requests = new List<(HttpMethod Method, string Uri, string? Authorization)>();
        using var http = new HttpClient(new StubHandler(async (request, ct) =>
        {
            requests.Add((request.Method, request.RequestUri!.ToString(),
                request.Headers.Authorization?.ToString()));
            if (request.RequestUri!.AbsoluteUri == "https://oauth2.googleapis.com/token")
                return Json(new { access_token = "server-access-token", expires_in = 3600, token_type = "Bearer" });

            return Json(new
            {
                subscriptionState = "SUBSCRIPTION_STATE_ACTIVE",
                acknowledgementState = "ACKNOWLEDGEMENT_STATE_ACKNOWLEDGED",
                latestOrderId = "GPA.test-order",
                startTime = "2026-12-01T12:00:00Z",
                externalAccountIdentifiers = new { obfuscatedExternalAccountId = "account-hash" },
                lineItems = new[]
                {
                    new
                    {
                        productId = "familyos.core.monthly",
                        expiryTime = "2027-01-01T12:00:00Z",
                        offerDetails = new { basePlanId = "monthly", offerId = "intro" }
                    }
                }
            });
        }));
        var client = CreateClient(http, rsa);

        var result = await client.GetSubscriptionAsync("purchase-token-secret", CancellationToken.None);

        Assert.True(client.IsConfigured);
        Assert.Equal("SUBSCRIPTION_STATE_ACTIVE", result.SubscriptionState);
        Assert.Equal("ACKNOWLEDGEMENT_STATE_ACKNOWLEDGED", result.AcknowledgementState);
        Assert.Equal("GPA.test-order", result.LatestOrderId);
        Assert.Equal("account-hash", result.ObfuscatedExternalAccountId);
        var line = Assert.Single(result.LineItems);
        Assert.Equal("familyos.core.monthly", line.ProductId);
        Assert.Equal("monthly", line.BasePlanId);
        Assert.Equal("intro", line.OfferId);
        Assert.Equal(DateTimeOffset.Parse("2027-01-01T12:00:00Z"), line.ExpiresAtUtc);
        Assert.Equal(2, requests.Count);
        Assert.Contains("/purchases/subscriptionsv2/tokens/purchase-token-secret", requests[1].Uri);
        Assert.Equal("Bearer server-access-token", requests[1].Authorization);
    }

    [Fact]
    public async Task Acknowledges_purchase_using_the_verified_product_and_token()
    {
        using var rsa = RSA.Create(2048);
        var acknowledgementRequests = new List<string>();
        using var http = new HttpClient(new StubHandler(async (request, ct) =>
        {
            if (request.RequestUri!.AbsoluteUri == "https://oauth2.googleapis.com/token")
                return Json(new { access_token = "server-access-token", expires_in = 3600 });

            acknowledgementRequests.Add($"{request.Method} {request.RequestUri}");
            return new HttpResponseMessage(HttpStatusCode.OK);
        }));
        var client = CreateClient(http, rsa);

        await client.AcknowledgeSubscriptionAsync("familyos.core.monthly", "purchase-token-secret", CancellationToken.None);

        var request = Assert.Single(acknowledgementRequests);
        Assert.StartsWith("POST https://androidpublisher.googleapis.com/androidpublisher/v3/applications/com.familyos.app/purchases/subscriptions/familyos.core.monthly/tokens/purchase-token-secret:acknowledge", request);
    }

    [Fact]
    public void Is_not_configured_without_both_package_and_service_account()
    {
        using var http = new HttpClient(new StubHandler((_, _) => throw new InvalidOperationException()));
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>())
            .Build();
        var client = new GooglePlayDeveloperApiClient(http, configuration);

        Assert.False(client.IsConfigured);
    }

    private static GooglePlayDeveloperApiClient CreateClient(HttpClient http, RSA rsa)
    {
        var credentials = JsonSerializer.Serialize(new
        {
            type = "service_account",
            client_email = "familyos-billing@example.iam.gserviceaccount.com",
            private_key = rsa.ExportPkcs8PrivateKeyPem(),
            token_uri = "https://oauth2.googleapis.com/token"
        });
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Billing:GooglePlay:PackageName"] = "com.familyos.app",
                ["Billing:GooglePlay:ServiceAccountJson"] = credentials
            })
            .Build();
        return new GooglePlayDeveloperApiClient(http, configuration);
    }

    private static HttpResponseMessage Json<T>(T value)
        => new(HttpStatusCode.OK)
        {
            Content = new StringContent(JsonSerializer.Serialize(value), System.Text.Encoding.UTF8, "application/json")
        };

    private sealed class StubHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
            => send(request, cancellationToken);
    }
}
