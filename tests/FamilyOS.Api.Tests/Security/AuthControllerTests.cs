using System.Net;
using System.Text;
using FamilyOS.Api.Controllers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace FamilyOS.Api.Tests.Security;

public sealed class AuthControllerTests
{
    [Fact]
    public async Task Register_RejectsInvalidEmailBeforeCallingKeycloak()
    {
        var handler = new RecordingHandler((_, _) => throw new InvalidOperationException("Keycloak must not be called."));
        var controller = CreateController(handler, "registration-secret");

        var result = await controller.Register(
            new RegisterAccountRequest("not-an-email", "SecurePassword123"),
            CancellationToken.None);

        Assert.IsType<BadRequestObjectResult>(result);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task Register_RejectsWeakPasswordBeforeCallingKeycloak()
    {
        var handler = new RecordingHandler((_, _) => throw new InvalidOperationException("Keycloak must not be called."));
        var controller = CreateController(handler, "registration-secret");

        var result = await controller.Register(
            new RegisterAccountRequest("terry@example.com", "short"),
            CancellationToken.None);

        Assert.IsType<BadRequestObjectResult>(result);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task Register_FailsClosedWhenServiceAccountSecretIsMissing()
    {
        var handler = new RecordingHandler((_, _) => throw new InvalidOperationException("Keycloak must not be called."));
        var controller = CreateController(handler, null);

        var result = await controller.Register(
            new RegisterAccountRequest("terry@example.com", "SecurePassword123"),
            CancellationToken.None);

        var response = Assert.IsType<ObjectResult>(result);
        Assert.Equal(StatusCodes.Status503ServiceUnavailable, response.StatusCode);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task Register_CreatesUserAndRequestsEmailVerification()
    {
        var userId = Guid.NewGuid().ToString("N");
        var handler = new RecordingHandler(async (request, ct) =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/protocol/openid-connect/token", StringComparison.Ordinal))
            {
                Assert.Equal(HttpMethod.Post, request.Method);
                var form = await request.Content!.ReadAsStringAsync(ct);
                Assert.Contains("grant_type=client_credentials", form);
                Assert.Contains("client_id=familyos-registration", form);
                Assert.Contains("client_secret=registration-secret", form);
                return Json(HttpStatusCode.OK, """{"access_token":"server-access-token"}""");
            }

            if (request.RequestUri.AbsolutePath.EndsWith("/admin/realms/familyos/users", StringComparison.Ordinal))
            {
                Assert.Equal(HttpMethod.Post, request.Method);
                Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
                Assert.Equal("server-access-token", request.Headers.Authorization?.Parameter);
                var body = await request.Content!.ReadAsStringAsync(ct);
                Assert.Contains("\"username\":\"terry@example.com\"", body);
                Assert.Contains("\"email\":\"terry@example.com\"", body);
                Assert.Contains("\"emailVerified\":false", body);
                Assert.Contains("\"VERIFY_EMAIL\"", body);
                Assert.Contains("\"value\":\"SecurePassword123\"", body);
                var created = new HttpResponseMessage(HttpStatusCode.Created);
                created.Headers.Location = new Uri($"https://auth.example.com/admin/realms/familyos/users/{userId}");
                return created;
            }

            if (request.RequestUri.AbsolutePath.EndsWith($"/users/{userId}/execute-actions-email", StringComparison.Ordinal))
            {
                Assert.Equal(HttpMethod.Put, request.Method);
                Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
                var body = await request.Content!.ReadAsStringAsync(ct);
                Assert.Contains("VERIFY_EMAIL", body);
                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }

            throw new InvalidOperationException($"Unexpected Keycloak request: {request.RequestUri}");
        });
        var controller = CreateController(handler, "registration-secret");

        var result = await controller.Register(
            new RegisterAccountRequest("terry@example.com", "SecurePassword123", "Terry"),
            CancellationToken.None);

        Assert.IsType<AcceptedResult>(result);
        Assert.Equal(3, handler.Requests.Count);
    }

    private static AuthController CreateController(RecordingHandler handler, string? secret)
    {
        var settings = new Dictionary<string, string?>
        {
            ["Keycloak:Authority"] = "https://auth.example.com/realms/familyos",
            ["Keycloak:Realm"] = "familyos",
            ["Keycloak:RegistrationClientId"] = "familyos-registration",
            ["Keycloak:RegistrationClientSecret"] = secret
        };
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        return new AuthController(new StubHttpClientFactory(handler), configuration, NullLogger<AuthController>.Instance);
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string body)
        => new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private sealed class StubHttpClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private sealed class RecordingHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> callback) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return await callback(request, cancellationToken);
        }
    }
}
