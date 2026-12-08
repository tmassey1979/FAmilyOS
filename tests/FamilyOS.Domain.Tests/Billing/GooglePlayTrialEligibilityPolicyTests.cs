using FamilyOS.Domain.Billing;
using Xunit;

namespace FamilyOS.Domain.Tests.Billing;

public sealed class GooglePlayTrialEligibilityPolicyTests
{
    private static readonly string[] CoreTrialOffers = ["core-trial", "core-annual-trial"];

    [Fact]
    public void New_user_can_use_configured_core_trial()
    {
        var alreadyUsed = GooglePlayTrialEligibilityPolicy.HasAlreadyUsedCoreTrial(
            "core-trial",
            CoreTrialOffers,
            []);

        Assert.False(alreadyUsed);
    }

    [Fact]
    public void User_cannot_receive_same_core_trial_twice()
    {
        var alreadyUsed = GooglePlayTrialEligibilityPolicy.HasAlreadyUsedCoreTrial(
            "core-trial",
            CoreTrialOffers,
            ["core-trial"]);

        Assert.True(alreadyUsed);
    }

    [Fact]
    public void User_cannot_receive_an_alternate_core_trial_after_using_one()
    {
        var alreadyUsed = GooglePlayTrialEligibilityPolicy.HasAlreadyUsedCoreTrial(
            "core-annual-trial",
            CoreTrialOffers,
            ["core-trial"]);

        Assert.True(alreadyUsed);
    }

    [Fact]
    public void Non_trial_offer_does_not_consume_or_require_trial_eligibility()
    {
        var alreadyUsed = GooglePlayTrialEligibilityPolicy.HasAlreadyUsedCoreTrial(
            "public-discount",
            CoreTrialOffers,
            ["core-trial"]);

        Assert.False(alreadyUsed);
    }

    [Fact]
    public void Unrelated_historical_offer_does_not_consume_core_trial()
    {
        var alreadyUsed = GooglePlayTrialEligibilityPolicy.HasAlreadyUsedCoreTrial(
            "core-trial",
            CoreTrialOffers,
            ["location-intro"]);

        Assert.False(alreadyUsed);
    }
}
