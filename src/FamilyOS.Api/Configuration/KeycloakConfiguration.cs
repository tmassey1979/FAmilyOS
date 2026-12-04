using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace FamilyOS.Api.Configuration;

public static class KeycloakConfiguration
{
    private const string DevelopmentAuthority = "http://localhost:8080/realms/familyos";

    public static string ResolveAuthority(IHostEnvironment environment, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(configuration);

        var configuredAuthority = configuration["Keycloak:Authority"];
        if (string.IsNullOrWhiteSpace(configuredAuthority))
        {
            if (environment.IsDevelopment())
                return DevelopmentAuthority;

            throw new InvalidOperationException(
                "Keycloak:Authority must be explicitly configured outside Development.");
        }

        return ValidateAbsoluteUri(
            configuredAuthority,
            "Keycloak:Authority",
            requireHttps: !environment.IsDevelopment());
    }

    public static string? ResolveMetadataAddress(IHostEnvironment environment, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(configuration);

        var metadataAddress = configuration["Keycloak:MetadataAddress"];
        if (string.IsNullOrWhiteSpace(metadataAddress))
            return null;

        return ValidateAbsoluteUri(
            metadataAddress,
            "Keycloak:MetadataAddress",
            requireHttps: !environment.IsDevelopment());
    }

    public static bool RequiresHttpsMetadata(IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(environment);
        return !environment.IsDevelopment();
    }

    private static string ValidateAbsoluteUri(string value, string settingName, bool requireHttps)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri))
            throw new InvalidOperationException($"{settingName} must be an absolute URL.");

        if (uri.Scheme is not ("http" or "https"))
            throw new InvalidOperationException($"{settingName} must use HTTP or HTTPS.");

        if (requireHttps && uri.Scheme != Uri.UriSchemeHttps)
            throw new InvalidOperationException($"{settingName} must use HTTPS outside Development.");

        return uri.ToString().TrimEnd('/');
    }
}
