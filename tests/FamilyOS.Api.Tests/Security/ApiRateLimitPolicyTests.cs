using System.Security.Claims;
using System.Threading.RateLimiting;
using FamilyOS.Api.Security;
using Microsoft.AspNetCore.Http;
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
