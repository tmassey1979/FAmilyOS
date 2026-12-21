using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace FamilyOS.Api.Security;

/// <summary>
/// Decides whether the destructive owner-only family reset endpoint exists in this deployment.
/// Production never exposes it. Development enables it by default for local work and tests.
/// Testing and Staging expose it only when the operator sets <c>Family:Reset:Enabled=true</c>.
/// Setting it to false disables the endpoint in every environment.
/// </summary>
public static class FamilyResetPolicy
{
    public const string EnabledSetting = "Family:Reset:Enabled";

    public static bool IsEnabled(string? environmentName, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        if (string.Equals(environmentName, Environments.Production, StringComparison.OrdinalIgnoreCase))
            return false;

        var raw = configuration[EnabledSetting];
        if (string.IsNullOrWhiteSpace(raw))
            return string.Equals(environmentName, Environments.Development, StringComparison.OrdinalIgnoreCase);
        if (bool.TryParse(raw.Trim(), out var enabled))
            return enabled;
        throw new InvalidOperationException($"{EnabledSetting} must be 'true' or 'false'.");
    }
}
