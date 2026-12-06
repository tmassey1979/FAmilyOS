using System.Net;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;

namespace FamilyOS.Api.Security;

/// <summary>
/// Trusts forwarded headers only from explicitly configured reverse proxies or networks.
/// The framework's loopback defaults remain trusted when no proxy configuration is supplied.
/// </summary>
public static class ForwardedHeadersPolicy
{
    public static ForwardedHeadersOptions Create(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var options = new ForwardedHeadersOptions
        {
            ForwardedHeaders = ForwardedHeaders.XForwardedFor
                | ForwardedHeaders.XForwardedProto
                | ForwardedHeaders.XForwardedHost
        };

        var knownProxies = configuration.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>()
            ?? Array.Empty<string>();
        foreach (var value in knownProxies.Where(value => !string.IsNullOrWhiteSpace(value)))
        {
            if (!IPAddress.TryParse(value, out var address))
                throw new InvalidOperationException($"Forwarded header proxy '{value}' is not a valid IP address.");
            options.KnownProxies.Add(address);
        }

        var knownNetworks = configuration.GetSection("ForwardedHeaders:KnownNetworks").Get<string[]>()
            ?? Array.Empty<string>();
        foreach (var value in knownNetworks.Where(value => !string.IsNullOrWhiteSpace(value)))
        {
            var parts = value.Split('/', StringSplitOptions.TrimEntries);
            if (parts.Length != 2
                || !IPAddress.TryParse(parts[0], out var prefix)
                || !int.TryParse(parts[1], out var prefixLength)
                || prefixLength < 0
                || prefixLength > (prefix.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork ? 32 : 128))
            {
                throw new InvalidOperationException(
                    $"Forwarded header network '{value}' must be a valid IPv4/IPv6 CIDR range.");
            }

            options.KnownNetworks.Add(new Microsoft.AspNetCore.HttpOverrides.IPNetwork(prefix, prefixLength));
        }

        return options;
    }
}
