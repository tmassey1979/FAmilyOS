using System.Net;
using System.Net.Http.Json;
using Xunit;

namespace FamilyOS.Api.Tests.Integration;

public sealed class OfflineIdempotencyIntegrationTests : IClassFixture<FamilyOsApiFactory>
{
    private readonly FamilyOsApiFactory _factory;

    public OfflineIdempotencyIntegrationTests(FamilyOsApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Replaying_same_mutation_returns_original_response_and_different_payload_conflicts()
    {
        using var client = _factory.CreateAuthenticatedClient("offline-idempotency-owner");
        var createFamily = await client.PostAsJsonAsync("/api/family", new
        {
            name = "Idempotency Test Household",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Idempotency Owner"
        });
        Assert.Equal(HttpStatusCode.OK, createFamily.StatusCode);

        const string key = "offline-replay-stable-key-001";
        var original = new { enabled = true, startMinutes = 60, endMinutes = 120 };

        using var firstRequest = new HttpRequestMessage(HttpMethod.Put, "/api/me/quiet-hours")
        {
            Content = JsonContent.Create(original)
        };
        firstRequest.Headers.Add("Idempotency-Key", key);
        using var firstResponse = await client.SendAsync(firstRequest);
        Assert.Equal(HttpStatusCode.OK, firstResponse.StatusCode);
        var originalBody = await firstResponse.Content.ReadAsStringAsync();

        using var replayRequest = new HttpRequestMessage(HttpMethod.Put, "/api/me/quiet-hours")
        {
            Content = JsonContent.Create(original)
        };
        replayRequest.Headers.Add("Idempotency-Key", key);
        using var replayResponse = await client.SendAsync(replayRequest);

        Assert.Equal(HttpStatusCode.OK, replayResponse.StatusCode);
        Assert.Equal("true", replayResponse.Headers.GetValues("Idempotency-Replayed").Single());
        Assert.Equal(originalBody, await replayResponse.Content.ReadAsStringAsync());

        using var conflictingRequest = new HttpRequestMessage(HttpMethod.Put, "/api/me/quiet-hours")
        {
            Content = JsonContent.Create(new { enabled = false, startMinutes = 60, endMinutes = 120 })
        };
        conflictingRequest.Headers.Add("Idempotency-Key", key);
        using var conflictingResponse = await client.SendAsync(conflictingRequest);
        Assert.Equal(HttpStatusCode.Conflict, conflictingResponse.StatusCode);
    }

    [Fact]
    public async Task Idempotency_keys_are_scoped_to_the_authenticated_user()
    {
        using var firstUser = _factory.CreateAuthenticatedClient("offline-idempotency-user-a");
        using var secondUser = _factory.CreateAuthenticatedClient("offline-idempotency-user-b");

        var firstFamily = await firstUser.PostAsJsonAsync("/api/family", new
        {
            name = "Idempotency Household A",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Owner A"
        });
        var secondFamily = await secondUser.PostAsJsonAsync("/api/family", new
        {
            name = "Idempotency Household B",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Owner B"
        });
        Assert.Equal(HttpStatusCode.OK, firstFamily.StatusCode);
        Assert.Equal(HttpStatusCode.OK, secondFamily.StatusCode);

        const string key = "same-key-different-user";
        using var firstRequest = new HttpRequestMessage(HttpMethod.Put, "/api/me/quiet-hours")
        {
            Content = JsonContent.Create(new { enabled = true, startMinutes = 90, endMinutes = 180 })
        };
        firstRequest.Headers.Add("Idempotency-Key", key);
        using var firstResponse = await firstUser.SendAsync(firstRequest);
        Assert.Equal(HttpStatusCode.OK, firstResponse.StatusCode);

        using var secondRequest = new HttpRequestMessage(HttpMethod.Put, "/api/me/quiet-hours")
        {
            Content = JsonContent.Create(new { enabled = true, startMinutes = 90, endMinutes = 180 })
        };
        secondRequest.Headers.Add("Idempotency-Key", key);
        using var secondResponse = await secondUser.SendAsync(secondRequest);

        Assert.Equal(HttpStatusCode.OK, secondResponse.StatusCode);
        Assert.False(secondResponse.Headers.Contains("Idempotency-Replayed"));
    }
    [Fact]
    public async Task Concurrent_requests_with_the_same_key_apply_once_and_return_a_consistent_response()
    {
        using var client = _factory.CreateAuthenticatedClient("offline-idempotency-concurrent-owner");
        var createFamily = await client.PostAsJsonAsync("/api/family", new
        {
            name = "Concurrent Idempotency Household",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Concurrent Owner"
        });
        Assert.Equal(HttpStatusCode.OK, createFamily.StatusCode);

        const string key = "concurrent-replay-key-001";
        var payload = new { enabled = true, startMinutes = 180, endMinutes = 240 };

        async Task<HttpResponseMessage> SendAsync()
        {
            var request = new HttpRequestMessage(HttpMethod.Put, "/api/me/quiet-hours")
            {
                Content = JsonContent.Create(payload)
            };
            request.Headers.Add("Idempotency-Key", key);
            return await client.SendAsync(request);
        }

        var responses = await Task.WhenAll(SendAsync(), SendAsync());
        using var first = responses[0];
        using var second = responses[1];

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal(
            await first.Content.ReadAsStringAsync(),
            await second.Content.ReadAsStringAsync());
        Assert.Single(responses.Where(response => response.Headers.Contains("Idempotency-Replayed")));
    }

}
