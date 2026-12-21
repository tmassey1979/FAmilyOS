using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace FamilyOS.Api.Security;

/// <summary>
/// Returns whether paid household features may be accessed without a verified Core
/// entitlement. Development is intentionally permissive for local work and tests.
/// Testing, Staging and Production fail closed unless the deployment operator explicitly
/// sets <c>Billing:SubscriptionBypass:Enabled=true</c> for a private pre-launch deployment.
/// The bypass never fabricates a purchase or entitlement; it only skips the paywall.
/// </summary>
public static class HouseholdCreationBillingPolicy
{
    public const string SubscriptionBypassSetting = "Billing:SubscriptionBypass:Enabled";

    public static bool CanAccessPaidHouseholdWithoutVerifiedEntitlement(string? environmentName)
        => string.Equals(environmentName, Environments.Development, StringComparison.OrdinalIgnoreCase);

    public static bool CanAccessPaidHouseholdWithoutVerifiedEntitlement(string? environmentName, IConfiguration configuration)
        => CanAccessPaidHouseholdWithoutVerifiedEntitlement(environmentName)
            || IsSubscriptionBypassEnabled(configuration);

    /// <summary>
    /// Reads the explicit operator bypass. Missing or blank means disabled (secure default);
    /// any value other than true/false fails startup instead of silently guessing.
    /// </summary>
    public static bool IsSubscriptionBypassEnabled(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var raw = configuration[SubscriptionBypassSetting];
        if (string.IsNullOrWhiteSpace(raw))
            return false;
        if (bool.TryParse(raw.Trim(), out var enabled))
            return enabled;
        throw new InvalidOperationException(
            $"{SubscriptionBypassSetting} must be 'true' or 'false'.");
    }
}
