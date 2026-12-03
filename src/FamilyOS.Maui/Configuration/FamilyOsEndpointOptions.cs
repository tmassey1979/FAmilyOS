using System.Net;

namespace FamilyOS.Maui.Configuration;

/// <summary>Validated service endpoints shared by the MAUI client.</summary>
public sealed record FamilyOsEndpointOptions(Uri ApiBaseUri, string KeycloakAuthority)
{
    public const string DefaultApiBaseUrl = "https://api.18.226.226.118.sslip.io/";
    public const string DefaultKeycloakAuthority = "https://auth.18.226.226.118.sslip.io/realms/familyos";

    public static FamilyOsEndpointOptions Create(
        string? apiBaseUrl,
        string? keycloakAuthority,
        bool isReleaseBuild)
    {
        var api = ValidateEndpoint(
            string.IsNullOrWhiteSpace(apiBaseUrl) ? DefaultApiBaseUrl : apiBaseUrl,
            "FamilyOS:ApiBaseUrl",
            isReleaseBuild,
            requireTrailingSlash: true);

        var authority = ValidateEndpoint(
            string.IsNullOrWhiteSpace(keycloakAuthority) ? DefaultKeycloakAuthority : keycloakAuthority,
            "FamilyOS:KeycloakAuthority",
            isReleaseBuild,
            requireTrailingSlash: false);

        if (authority.AbsolutePath.Trim('/').Length == 0)
            throw new ArgumentException("Keycloak authority must include a realm path.", nameof(keycloakAuthority));

        return new FamilyOsEndpointOptions(api, authority.ToString().TrimEnd('/'));
    }

    private static Uri ValidateEndpoint(
        string value,
        string settingName,
        bool isReleaseBuild,
        bool requireTrailingSlash)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri))
            throw new ArgumentException($"{settingName} must be an absolute URL.");

        if (uri.Scheme is not ("http" or "https"))
            throw new ArgumentException($"{settingName} must use HTTP or HTTPS.");

        if (isReleaseBuild && uri.Scheme != Uri.UriSchemeHttps)
            throw new ArgumentException($"{settingName} must use HTTPS in Release builds.");

        if (!string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
            throw new ArgumentException($"{settingName} cannot contain credentials, query strings, or fragments.");

        if (isReleaseBuild && IsDevelopmentHost(uri.Host))
            throw new ArgumentException($"{settingName} cannot target a local development host in Release builds.");

        var normalized = uri.ToString().TrimEnd('/');
        if (requireTrailingSlash)
            normalized += "/";
        return new Uri(normalized, UriKind.Absolute);
    }

    private static bool IsDevelopmentHost(string host)
    {
        if (host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
            || host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase)
            || host.EndsWith(".local", StringComparison.OrdinalIgnoreCase)
            || host.EndsWith(".internal", StringComparison.OrdinalIgnoreCase)
            || host.EndsWith(".test", StringComparison.OrdinalIgnoreCase))
            return true;

        if (!IPAddress.TryParse(host, out var address))
            return false;

        if (IPAddress.IsLoopback(address) || address.IsIPv6LinkLocal || address.IsIPv6SiteLocal)
            return true;

        var bytes = address.GetAddressBytes();
        if (address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
        {
            return bytes[0] == 10
                || (bytes[0] == 172 && bytes[1] is >= 16 and <= 31)
                || (bytes[0] == 192 && bytes[1] == 168)
                || (bytes[0] == 169 && bytes[1] == 254);
        }

        return address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6
            && (bytes[0] & 0xFE) == 0xFC;
    }
}

public static class FamilyOsEndpointConfiguration
{
    private static FamilyOsEndpointOptions _current = FamilyOsEndpointOptions.Create(null, null, isReleaseBuild: true);

    public static FamilyOsEndpointOptions Current => _current;

    public static void Initialize(FamilyOsEndpointOptions options)
        => _current = options ?? throw new ArgumentNullException(nameof(options));
}
