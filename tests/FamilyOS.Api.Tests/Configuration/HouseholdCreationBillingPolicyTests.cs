using Microsoft.Extensions.Configuration;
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

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("false", false)]
    [InlineData("False", false)]
    [InlineData("true", true)]
    [InlineData(" TRUE ", true)]
    public void Subscription_bypass_is_off_unless_explicitly_true(string? value, bool expected)
    {
        var configuration = Config(value);

        Assert.Equal(expected, HouseholdCreationBillingPolicy.IsSubscriptionBypassEnabled(configuration));
        Assert.Equal(expected, HouseholdCreationBillingPolicy.CanAccessPaidHouseholdWithoutVerifiedEntitlement("Production", configuration));
    }

    [Theory]
    [InlineData("yes")]
    [InlineData("1")]
    [InlineData("enabled")]
    public void Ambiguous_bypass_values_fail_instead_of_guessing(string value)
    {
        Assert.Throws<InvalidOperationException>(
            () => HouseholdCreationBillingPolicy.IsSubscriptionBypassEnabled(Config(value)));
    }

    private static Microsoft.Extensions.Configuration.IConfiguration Config(string? value)
        => new Microsoft.Extensions.Configuration.ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [HouseholdCreationBillingPolicy.SubscriptionBypassSetting] = value })
            .Build();
}
