using FamilyOS.Api.Security;

namespace FamilyOS.Api.Tests.Configuration;

public sealed class HouseholdCreationBillingPolicyTests
{
    [Theory]
    [InlineData("Development", true)]
    [InlineData("development", true)]
    [InlineData("Testing", false)]
    [InlineData("Staging", false)]
    [InlineData("Production", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Paid_household_access_without_verified_entitlement_is_allowed_only_in_development(
        string? environmentName,
        bool expected)
    {
        Assert.Equal(
            expected,
            HouseholdCreationBillingPolicy.CanAccessPaidHouseholdWithoutVerifiedEntitlement(environmentName));
    }
}
