using System.Net;
using Xunit;
using FamilyOS.Maui.Services;

namespace FamilyOS.Maui.Tests.Services;

public sealed class ApiUnauthorizedHandlerTests
{
    [Fact]
    public async Task FamilyApiUnauthorizedResponseRaisesOneSessionExpiredSignal()
    {
        var signal = new ApiSessionExpiredSignal();
        var notifications = 0;
        signal.SessionExpired += () => notifications++;
        using var handler = new ApiUnauthorizedHandler(
            signal,
            new Uri("https://api.familyos.example/"),
            new StubHandler(HttpStatusCode.Unauthorized));
        using var client = new HttpClient(handler);

        using var first = await client.GetAsync("https://api.familyos.example/api/pulse");
        using var second = await client.GetAsync("https://api.familyos.example/api/me");

        Assert.Equal(HttpStatusCode.Unauthorized, first.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, second.StatusCode);
        Assert.Equal(1, notifications);
    }

    [Fact]
    public async Task KeycloakUnauthorizedResponseDoesNotExpireFamilyApiSession()
    {
        var signal = new ApiSessionExpiredSignal();
        var notifications = 0;
        signal.SessionExpired += () => notifications++;
        using var handler = new ApiUnauthorizedHandler(
            signal,
            new Uri("https://api.familyos.example/"),
            new StubHandler(HttpStatusCode.Unauthorized));
        using var client = new HttpClient(handler);

        using var response = await client.PostAsync(
            "https://identity.familyos.example/realms/familyos/protocol/openid-connect/token",
            new StringContent("grant_type=refresh_token"));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(0, notifications);
    }

    [Fact]
    public async Task ForbiddenResponseDoesNotExpireAuthenticationSession()
    {
        var signal = new ApiSessionExpiredSignal();
        var notifications = 0;
        signal.SessionExpired += () => notifications++;
        using var handler = new ApiUnauthorizedHandler(
            signal,
            new Uri("https://api.familyos.example/"),
            new StubHandler(HttpStatusCode.Forbidden));
        using var client = new HttpClient(handler);

        using var response = await client.GetAsync("https://api.familyos.example/api/pulse");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(0, notifications);
    }

    private sealed class StubHandler(HttpStatusCode statusCode) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(statusCode));
    }
}
