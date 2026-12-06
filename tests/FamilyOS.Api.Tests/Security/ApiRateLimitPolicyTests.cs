using System.Security.Claims;
using System.Threading.RateLimiting;
using FamilyOS.Api.Security;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using Microsoft.AspNetCore.RateLimiting;
using Xunit;

namespace FamilyOS.Api.Tests.Security;

public sealed class ApiRateLimitPolicyTests
{
    [Fact]
    public void Rejected_requests_use_http_429()
    {
        var options = new RateLimiterOptions();

        ApiRateLimitPolicy.Configure(options);

        Assert.Equal(StatusCodes.Status429TooManyRequests, options.RejectionStatusCode);
    }

    [Fact]
    public async Task Anonymous_clients_on_different_ips_have_independent_quotas()
    {
        using var limiter = CreateLimiter();
        var firstClient = CreateContext(null, "192.0.2.60", authenticated: false);
        var secondClient = CreateContext(null, "192.0.2.61", authenticated: false);

        for (var request = 0; request < ApiRateLimitPolicy.AnonymousRequestsPerWindow; request++)
            Assert.True((await limiter.AcquireAsync(firstClient)).IsAcquired);

        Assert.True((await limiter.AcquireAsync(secondClient)).IsAcquired);
    }

    [Fact]
    public async Task Authenticated_requests_are_limited_per_subject()
    {
        using var limiter = CreateLimiter();
        var context = CreateContext("user-1", "192.0.2.10");

        for (var request = 0; request < ApiRateLimitPolicy.AuthenticatedRequestsPerWindow; request++)
            Assert.True((await limiter.AcquireAsync(context)).IsAcquired);

        Assert.False((await limiter.AcquireAsync(context)).IsAcquired);
    }

    [Fact]
    public async Task Authenticated_subject_falls_back_to_name_identifier_claim()
    {
        using var limiter = CreateLimiter();
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = System.Net.IPAddress.Parse("192.0.2.11");
        context.User = new ClaimsPrincipal(new ClaimsIdentity(
            new[] { new Claim(ClaimTypes.NameIdentifier, "user-from-name-id") },
            "Test"));

        for (var request = 0; request < ApiRateLimitPolicy.AuthenticatedRequestsPerWindow; request++)
            Assert.True((await limiter.AcquireAsync(context)).IsAcquired);

        Assert.False((await limiter.AcquireAsync(context)).IsAcquired);
    }

    [Fact]
    public async Task Different_authenticated_subjects_have_independent_quotas()
    {
        using var limiter = CreateLimiter();
        var firstUser = CreateContext("user-1", "192.0.2.10");
        var secondUser = CreateContext("user-2", "192.0.2.10");

        for (var request = 0; request < ApiRateLimitPolicy.AuthenticatedRequestsPerWindow; request++)
            Assert.True((await limiter.AcquireAsync(firstUser)).IsAcquired);

        Assert.True((await limiter.AcquireAsync(secondUser)).IsAcquired);
    }

    [Fact]
    public async Task Anonymous_requests_are_limited_per_remote_ip()
    {
        using var limiter = CreateLimiter();
        var context = CreateContext(null, "192.0.2.20", authenticated: false);

        for (var request = 0; request < ApiRateLimitPolicy.AnonymousRequestsPerWindow; request++)
            Assert.True((await limiter.AcquireAsync(context)).IsAcquired);

        Assert.False((await limiter.AcquireAsync(context)).IsAcquired);
    }

    [Fact]
    public async Task Authenticated_requests_without_a_subject_fall_back_to_ip_quota()
    {
        using var limiter = CreateLimiter();
        var context = CreateContext(null, "192.0.2.30", authenticated: true);

        for (var request = 0; request < ApiRateLimitPolicy.AnonymousRequestsPerWindow; request++)
            Assert.True((await limiter.AcquireAsync(context)).IsAcquired);

        Assert.False((await limiter.AcquireAsync(context)).IsAcquired);
    }

    [Theory]
    [InlineData("/health")]
    [InlineData("/health/ready")]
    [InlineData("/metrics")]
    public async Task Operational_probes_are_not_consumed_by_user_quotas(string path)
    {
        using var limiter = CreateLimiter();
        var context = CreateContext(null, "192.0.2.40", authenticated: false);
        context.Request.Path = path;

        for (var request = 0; request < ApiRateLimitPolicy.AnonymousRequestsPerWindow * 2; request++)
            Assert.True((await limiter.AcquireAsync(context)).IsAcquired);
    }

    [Fact]
    public async Task Similar_but_non_operational_paths_are_rate_limited()
    {
        using var limiter = CreateLimiter();
        var context = CreateContext(null, "192.0.2.50", authenticated: false);
        context.Request.Path = "/health-check";

        for (var request = 0; request < ApiRateLimitPolicy.AnonymousRequestsPerWindow; request++)
            Assert.True((await limiter.AcquireAsync(context)).IsAcquired);

        Assert.False((await limiter.AcquireAsync(context)).IsAcquired);
    }

    [Fact]
    public async Task Anonymous_rate_limit_returns_429_through_http_middleware()
    {
        using var server = CreateHttpServer();
        using var client = server.CreateClient();

        for (var request = 0; request < ApiRateLimitPolicy.AnonymousRequestsPerWindow; request++)
        {
            using var response = await client.GetAsync("/");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        using var rejected = await client.GetAsync("/");
        Assert.Equal(HttpStatusCode.TooManyRequests, rejected.StatusCode);
    }

    [Fact]
    public async Task Authenticated_rate_limit_isolated_by_subject_through_http_middleware()
    {
        using var server = CreateHttpServer();
        using var client = server.CreateClient();

        for (var request = 0; request < ApiRateLimitPolicy.AuthenticatedRequestsPerWindow; request++)
        {
            using var response = await SendAsSubjectAsync(client, "user-1");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        using var rejected = await SendAsSubjectAsync(client, "user-1");
        Assert.Equal(HttpStatusCode.TooManyRequests, rejected.StatusCode);

        using var otherUser = await SendAsSubjectAsync(client, "user-2");
        Assert.Equal(HttpStatusCode.OK, otherUser.StatusCode);
    }

    [Fact]
    public async Task Anonymous_rate_limit_isolated_by_remote_ip_through_http_middleware()
    {
        using var server = CreateHttpServer();
        using var client = server.CreateClient();

        for (var request = 0; request < ApiRateLimitPolicy.AnonymousRequestsPerWindow; request++)
        {
            using var response = await SendFromIpAsync(client, "192.0.2.70");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        using var rejected = await SendFromIpAsync(client, "192.0.2.70");
        Assert.Equal(HttpStatusCode.TooManyRequests, rejected.StatusCode);

        using var otherIp = await SendFromIpAsync(client, "192.0.2.71");
        Assert.Equal(HttpStatusCode.OK, otherIp.StatusCode);
    }

    private static TestServer CreateHttpServer()
    {
        var builder = new WebHostBuilder()
            .ConfigureServices(services => services.AddRateLimiter(ApiRateLimitPolicy.Configure))
            .Configure(app =>
            {
                app.Use(async (context, next) =>
                {
                    var subject = context.Request.Headers["X-Test-Subject"].ToString();
                    var identity = string.IsNullOrWhiteSpace(subject)
                        ? new ClaimsIdentity()
                        : new ClaimsIdentity(new[] { new Claim("sub", subject) }, "Test");
                    context.User = new ClaimsPrincipal(identity);

                    var ipAddress = context.Request.Headers["X-Test-IP"].ToString();
                    context.Connection.RemoteIpAddress = IPAddress.Parse(
                        string.IsNullOrWhiteSpace(ipAddress) ? "192.0.2.1" : ipAddress);

                    await next();
                });
                app.UseRateLimiter();
                app.Run(context => context.Response.WriteAsync("ok"));
            });

        return new TestServer(builder);
    }

    private static async Task<HttpResponseMessage> SendAsSubjectAsync(HttpClient client, string subject)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/");
        request.Headers.Add("X-Test-Subject", subject);
        return await client.SendAsync(request);
    }

    private static async Task<HttpResponseMessage> SendFromIpAsync(HttpClient client, string ipAddress)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/");
        request.Headers.Add("X-Test-IP", ipAddress);
        return await client.SendAsync(request);
    }

    private static PartitionedRateLimiter<HttpContext> CreateLimiter()
    {
        var options = new RateLimiterOptions();
        ApiRateLimitPolicy.Configure(options);
        return options.GlobalLimiter
            ?? throw new InvalidOperationException("Global rate limiter was not configured.");
    }

    private static DefaultHttpContext CreateContext(
        string? subject,
        string ipAddress,
        bool authenticated = true)
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = System.Net.IPAddress.Parse(ipAddress);
        var claims = subject is null
            ? Array.Empty<Claim>()
            : new[] { new Claim("sub", subject) };
        context.User = new ClaimsPrincipal(new ClaimsIdentity(
            claims,
            authenticated ? "Test" : null));
        return context;
    }
}
