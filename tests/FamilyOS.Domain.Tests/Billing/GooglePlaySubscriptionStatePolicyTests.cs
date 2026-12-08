using FamilyOS.Domain.Billing;
using Xunit;

namespace FamilyOS.Domain.Tests.Billing;

public sealed class GooglePlaySubscriptionStatePolicyTests
{
    [Theory]
    [InlineData("SUBSCRIPTION_STATE_ACTIVE")]
    [InlineData("SUBSCRIPTION_STATE_IN_GRACE_PERIOD")]
    [InlineData("SUBSCRIPTION_STATE_CANCELED")]
    public void Paid_subscription_states_grant_access_until_expiry(string state)
    {
        var now = DateTimeOffset.UtcNow;

        Assert.True(GooglePlaySubscriptionStatePolicy.GrantsAccess(state, now.AddDays(1), now));
    }

    [Theory]
    [InlineData("SUBSCRIPTION_STATE_ON_HOLD")]
    [InlineData("SUBSCRIPTION_STATE_PAUSED")]
    [InlineData("SUBSCRIPTION_STATE_EXPIRED")]
    [InlineData("SUBSCRIPTION_STATE_PENDING")]
    [InlineData("UNKNOWN")]
    public void Non_entitled_states_never_grant_access(string state)
    {
        var now = DateTimeOffset.UtcNow;

        Assert.False(GooglePlaySubscriptionStatePolicy.GrantsAccess(state, now.AddDays(1), now));
    }

    [Fact]
    public void Expired_canceled_subscription_does_not_grant_access()
    {
        var now = DateTimeOffset.UtcNow;

        Assert.False(GooglePlaySubscriptionStatePolicy.GrantsAccess(
            "SUBSCRIPTION_STATE_CANCELED", now, now));
    }

    [Fact]
    public void Missing_expiry_does_not_grant_access()
    {
        Assert.False(GooglePlaySubscriptionStatePolicy.GrantsAccess(
            "SUBSCRIPTION_STATE_ACTIVE", null, DateTimeOffset.UtcNow));
    }
}
