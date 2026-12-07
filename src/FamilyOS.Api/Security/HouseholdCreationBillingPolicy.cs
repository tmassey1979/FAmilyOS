using Microsoft.Extensions.Hosting;

namespace FamilyOS.Api.Security;

/// <summary>
/// Until verified Google Play entitlements are available, unverified household creation
/// is permitted only in Development. Testing, Staging and Production fail closed.
/// </summary>
public static class HouseholdCreationBillingPolicy
{
    public static bool CanAccessPaidHouseholdWithoutVerifiedEntitlement(string? environmentName)
        => string.Equals(environmentName, Environments.Development, StringComparison.OrdinalIgnoreCase);
}
