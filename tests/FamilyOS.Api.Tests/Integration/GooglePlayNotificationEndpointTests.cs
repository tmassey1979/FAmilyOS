using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using FamilyOS.Api.Billing;
using FamilyOS.Api.Tests.Billing;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace FamilyOS.Api.Tests.Integration;

/// <summary>
/// The RTDN push endpoint accepts only Google-issued Pub/Sub OIDC tokens for the configured
/// audience and push service account. A local signing key stands in for Google's JWKS.
/// </summary>
public sealed class GooglePlayNotificationEndpointTests : IClassFixture<FamilyOsApiFactory>, IDisposable
{
    private const string Audience = "https://api.familyos.test/api/billing/google-play/notifications";
    private const string PushAccount = "play-rtdn@familyos-test.iam.gserviceaccount.com";
    private static readonly SymmetricSecurityKey SigningKey = new(Encoding.UTF8.GetBytes("integration-test-google-signing-key-0123456789"));

    private readonly WebApplicationFactory<Program> _factory;
    private readonly WebApplicationFactory<Program> _unconfigured;

    public GooglePlayNotificationEndpointTests(FamilyOsApiFactory factory)
    {
        _unconfigured = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
                services.PostConfigure<JwtBearerOptions>(GooglePlayNotificationAuthentication.SchemeName, options =>
                {
                    var configuration = new OpenIdConnectConfiguration { Issuer = "https://accounts.google.com" };
                    configuration.SigningKeys.Add(SigningKey);
                    options.Configuration = configuration;
                    options.TokenValidationParameters.IssuerSigningKey = SigningKey;
                })));
        _factory = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting(GooglePlayNotificationAuthentication.AudienceSetting, Audience);
            builder.UseSetting(GooglePlayNotificationAuthentication.ServiceAccountEmailSetting, PushAccount);
            builder.UseSetting("Billing:GooglePlay:PackageName", "com.familyos.app");
            builder.ConfigureTestServices(services =>
                services.PostConfigure<JwtBearerOptions>(GooglePlayNotificationAuthentication.SchemeName, options =>
                {
                    var configuration = new OpenIdConnectConfiguration { Issuer = "https://accounts.google.com" };
                    configuration.SigningKeys.Add(SigningKey);
                    options.Configuration = configuration;
                    options.TokenValidationParameters.IssuerSigningKey = SigningKey;
                }));
        });
    }

    // Stop this test's hosts now rather than at class cleanup, where several MassTransit buses
    // stopping together intermittently throw inside ReceiveEndpoint.Stop.
    public void Dispose()
    {
        _factory.Dispose();
        _unconfigured.Dispose();
    }

    private static string TestNotification => GooglePlayNotificationParserTests.Envelope(new
    {
        packageName = "com.familyos.app",
        testNotification = new { version = "1.0" }
    });

    private static string Token(
        string audience = Audience,
        string email = PushAccount,
        string emailVerified = "true",
        string issuer = "https://accounts.google.com",
        SecurityKey? key = null)
    {
        var token = new JwtSecurityToken(
            issuer,
            audience,
            [new Claim("email", email), new Claim("email_verified", emailVerified), new Claim("sub", "1234567890")],
            DateTime.UtcNow.AddMinutes(-1),
            DateTime.UtcNow.AddMinutes(10),
            new SigningCredentials(key ?? SigningKey, SecurityAlgorithms.HmacSha256));
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private async Task<HttpStatusCode> PostAsync(string? bearer, string body)
    {
        using var client = _factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/billing/google-play/notifications")
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };
        if (bearer is not null)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        using var response = await client.SendAsync(request);
        return response.StatusCode;
    }

    [Fact]
    public async Task Valid_pubsub_token_is_acknowledged()
    {
        Assert.Equal(HttpStatusCode.NoContent, await PostAsync(Token(), TestNotification));
    }

    [Fact]
    public async Task Malformed_message_with_valid_token_is_acknowledged_so_it_is_not_redelivered()
    {
        Assert.Equal(HttpStatusCode.NoContent, await PostAsync(Token(), "{\"message\":{}}"));
    }

    [Fact]
    public async Task Endpoint_rejects_everything_until_audience_and_push_account_are_configured()
    {
        using var client = _unconfigured.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/billing/google-play/notifications")
        {
            Content = new StringContent(TestNotification, Encoding.UTF8, "application/json")
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token());
        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Missing_token_is_rejected()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, await PostAsync(null, TestNotification));
    }

    [Fact]
    public async Task Household_session_headers_do_not_authorize_notifications()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add(TestAuthenticationHandler.IdentityHeader, "rtdn-household-user");
        using var response = await client.PostAsync("/api/billing/google-play/notifications",
            new StringContent(TestNotification, Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Wrong_audience_is_rejected()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, await PostAsync(Token(audience: "https://elsewhere.example/push"), TestNotification));
    }

    [Fact]
    public async Task Wrong_issuer_is_rejected()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, await PostAsync(Token(issuer: "https://identity.test/realms/familyos"), TestNotification));
    }

    [Fact]
    public async Task Token_signed_by_another_key_is_rejected()
    {
        var otherKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes("some-other-signing-key-0123456789-abcdef"));

        Assert.Equal(HttpStatusCode.Unauthorized, await PostAsync(Token(key: otherKey), TestNotification));
    }

    [Theory]
    [InlineData("someone-else@familyos-test.iam.gserviceaccount.com", "true")]
    [InlineData(PushAccount, "false")]
    public async Task Other_service_accounts_or_unverified_email_are_forbidden(string email, string verified)
    {
        Assert.Equal(HttpStatusCode.Forbidden, await PostAsync(Token(email: email, emailVerified: verified), TestNotification));
    }
}
