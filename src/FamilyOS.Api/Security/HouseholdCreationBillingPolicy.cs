using Microsoft.Extensions.Hosting;

namespace FamilyOS.Api.Security;

/// <summary>
/// Returns whether paid household features may be accessed without a verified Core
/// entitlement. Development is intentionally permissive for local work and tests;
/// Testing, Staging and Production fail closed.
/// </summary>
public static class HouseholdCreationBillingPolicy
{
    public static bool CanAccessPaidHouseholdWithoutVerifiedEntitlement(string? environmentName)
        => string.Equals(environmentName, Environments.Development, StringComparison.OrdinalIgnoreCase);
}
