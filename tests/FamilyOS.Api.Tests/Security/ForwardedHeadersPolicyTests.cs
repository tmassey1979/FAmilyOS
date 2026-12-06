using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using FamilyOS.Api.Security;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace FamilyOS.Api.Tests.Security;

public sealed class ForwardedHeadersPolicyTests
{
    [Fact]
    public void Default_trust_is_limited_to_loopback_proxies()
    {
        var options = ForwardedHeadersPolicy.Create(CreateConfiguration());

        Assert.Contains(IPAddress.IPv6Loopback, options.KnownProxies);
        Assert.Contains(options.KnownNetworks,
            network => network.Prefix.Equals(IPAddress.Loopback) && network.PrefixLength == 8);
        Assert.DoesNotContain(IPAddress.Parse("10.20.30.40"), options.KnownProxies);
    }

    [Fact]
    public void Empty_optional_proxy_network_keeps_loopback_only_defaults()
    {
        var configuration = CreateConfiguration(("ForwardedHeaders:KnownNetworks:0", ""));

        var options = ForwardedHeadersPolicy.Create(configuration);

        Assert.Contains(IPAddress.IPv6Loopback, options.KnownProxies);
        Assert.Contains(options.KnownNetworks,
            network => network.Prefix.Equals(IPAddress.Loopback) && network.PrefixLength == 8);
        Assert.Single(options.KnownNetworks);
    }

    [Fact]
    public void Explicit_proxy_addresses_and_networks_are_added_without_clearing_defaults()
    {
        var configuration = CreateConfiguration(
            ("ForwardedHeaders:KnownProxies:0", "10.20.30.40"),
            ("ForwardedHeaders:KnownNetworks:0", "10.20.0.0/16"));

        var options = ForwardedHeadersPolicy.Create(configuration);

        Assert.Contains(IPAddress.IPv6Loopback, options.KnownProxies);
        Assert.Contains(IPAddress.Parse("10.20.30.40"), options.KnownProxies);
        Assert.Contains(options.KnownNetworks,
            network => network.Prefix.Equals(IPAddress.Loopback) && network.PrefixLength == 8);
        var configuredNetwork = Assert.Single(options.KnownNetworks.Where(
            network => network.Prefix.Equals(IPAddress.Parse("10.20.0.0"))));
        Assert.Equal(16, configuredNetwork.PrefixLength);
    }

    [Theory]
    [InlineData("not-an-ip")]
    [InlineData("10.20.30.40:8080")]
    public void Invalid_proxy_addresses_fail_configuration(string proxy)
    {
        var configuration = CreateConfiguration(("ForwardedHeaders:KnownProxies:0", proxy));

        Assert.Throws<InvalidOperationException>(() => ForwardedHeadersPolicy.Create(configuration));
    }

    [Theory]
    [InlineData("10.20.0.0")]
    [InlineData("10.20.0.0/33")]
    [InlineData("not-a-network/24")]
    [InlineData("10.20.0.0/nope")]
    public void Invalid_proxy_networks_fail_configuration(string network)
    {
        var configuration = CreateConfiguration(("ForwardedHeaders:KnownNetworks:0", network));

        Assert.Throws<InvalidOperationException>(() => ForwardedHeadersPolicy.Create(configuration));
    }

    [Fact]
    public async Task Forwarded_for_is_accepted_from_an_explicitly_trusted_proxy()
    {
        var resolvedAddress = await ResolveForwardedAddressAsync(
            proxyAddress: "10.20.30.40",
            forwardedAddress: "192.0.2.10");

        Assert.Equal("192.0.2.10", resolvedAddress);
    }

    [Fact]
    public async Task Forwarded_for_is_ignored_from_an_untrusted_proxy()
    {
        var resolvedAddress = await ResolveForwardedAddressAsync(
            proxyAddress: "10.21.30.40",
            forwardedAddress: "192.0.2.11");

        Assert.Equal("10.21.30.40", resolvedAddress);
    }

    private static async Task<string> ResolveForwardedAddressAsync(
        string proxyAddress,
        string forwardedAddress)
    {
        var configuration = CreateConfiguration(
            ("ForwardedHeaders:KnownNetworks:0", "10.20.0.0/16"));
        using var server = new TestServer(new WebHostBuilder().Configure(app =>
        {
            // Simulate the socket peer address assigned by Kestrel before
            // forwarded-header processing.
            app.Use(async (context, next) =>
            {
                context.Connection.RemoteIpAddress = IPAddress.Parse(
                    context.Request.Headers["X-Test-Proxy"].ToString());
                await next();
            });

            app.UseForwardedHeaders(ForwardedHeadersPolicy.Create(configuration));
            app.Run(context => context.Response.WriteAsync(
                context.Connection.RemoteIpAddress?.ToString() ?? string.Empty));
        }));

        using var client = server.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/");
        request.Headers.Add("X-Test-Proxy", proxyAddress);
        request.Headers.Add("X-Forwarded-For", forwardedAddress);

        using var response = await client.SendAsync(request);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync();
    }

    private static IConfiguration CreateConfiguration(params (string Key, string Value)[] values)
        => new ConfigurationBuilder()
            .AddInMemoryCollection(values.Select(value =>
                new KeyValuePair<string, string?>(value.Key, value.Value)))
            .Build();
}
