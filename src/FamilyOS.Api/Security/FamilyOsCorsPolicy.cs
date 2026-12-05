using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.Extensions.Configuration;

namespace FamilyOS.Api.Security;

/// <summary>
/// Browser-origin policy for the API. Native MAUI clients do not use CORS;
/// production browser access must be explicitly allowlisted.
/// </summary>
public static class FamilyOsCorsPolicy
{
    public static Action<CorsPolicyBuilder> Configure(
        IConfiguration configuration,
        string environmentName)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        if (string.IsNullOrWhiteSpace(environmentName))
            throw new ArgumentException("Environment name is required.", nameof(environmentName));

        var isLocalEnvironment =
            string.Equals(environmentName, "Development", StringComparison.OrdinalIgnoreCase)
            || string.Equals(environmentName, "Testing", StringComparison.OrdinalIgnoreCase);

        if (isLocalEnvironment)
            return policy => policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod();

        var configuredOrigins = configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
            ?? Array.Empty<string>();
        var allowedOrigins = configuredOrigins
            .Select(NormalizeHttpsOrigin)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        return policy =>
        {
            policy.AllowAnyHeader().AllowAnyMethod();
            if (allowedOrigins.Length > 0)
                policy.WithOrigins(allowedOrigins);
        };
    }

    private static string NormalizeHttpsOrigin(string value)
    {
        if (string.IsNullOrWhiteSpace(value)
            || !Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri)
            || !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
            || !string.IsNullOrEmpty(uri.UserInfo)
            || uri.AbsolutePath != "/"
            || !string.IsNullOrEmpty(uri.Query)
            || !string.IsNullOrEmpty(uri.Fragment))
        {
            throw new InvalidOperationException(
                $"CORS allowed origin '{value}' must be an HTTPS origin without credentials, path, query, or fragment.");
        }

        return uri.GetLeftPart(UriPartial.Authority);
    }
}
