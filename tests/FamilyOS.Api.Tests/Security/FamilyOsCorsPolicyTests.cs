using FamilyOS.Api.Security;
using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace FamilyOS.Api.Tests.Security;

public sealed class FamilyOsCorsPolicyTests
{
    [Fact]
    public void Development_allows_local_browser_origins()
    {
        var policy = CreatePolicy("Development");

        Assert.True(policy.AllowAnyOrigin);
        Assert.False(policy.SupportsCredentials);
    }

    [Fact]
    public void Production_without_configured_origins_denies_cross_origin_access()
    {
        var policy = CreatePolicy("Production");

        Assert.False(policy.AllowAnyOrigin);
        Assert.Empty(policy.Origins);
        Assert.False(policy.SupportsCredentials);
    }

    [Fact]
    public void Production_allows_only_explicit_https_origins()
    {
        var policy = CreatePolicy("Production",
            "https://app.familyos.example",
            "https://admin.familyos.example");

        Assert.False(policy.AllowAnyOrigin);
        Assert.Contains("https://app.familyos.example", policy.Origins);
        Assert.Contains("https://admin.familyos.example", policy.Origins);
        Assert.Equal(2, policy.Origins.Count);
        Assert.False(policy.SupportsCredentials);
    }

    [Fact]
    public void Production_normalizes_and_deduplicates_configured_origins()
    {
        var policy = CreatePolicy("Production",
            "https://app.familyos.example/",
            "https://app.familyos.example");

        Assert.Single(policy.Origins);
        Assert.Contains("https://app.familyos.example", policy.Origins);
    }

    [Theory]
    [InlineData("http://app.familyos.example")]
    [InlineData("https://app.familyos.example/path")]
    [InlineData("https://user:password@app.familyos.example")]
    [InlineData("https://app.familyos.example?redirect=other")]
    [InlineData("https://app.familyos.example#fragment")]
    public void Production_rejects_non_origin_or_non_https_entries(string origin)
    {
        var configuration = CreateConfiguration(origin);

        Assert.Throws<InvalidOperationException>(() =>
            FamilyOsCorsPolicy.Configure(configuration, "Production"));
    }

    private static CorsPolicy CreatePolicy(string environmentName, params string[] origins)
    {
        var builder = new CorsPolicyBuilder();
        FamilyOsCorsPolicy.Configure(CreateConfiguration(origins), environmentName)(builder);
        return builder.Build();
    }

    private static IConfiguration CreateConfiguration(params string[] origins)
    {
        var values = origins.Select((origin, index) =>
            new KeyValuePair<string, string?>($"Cors:AllowedOrigins:{index}", origin));
        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }
}
