using FamilyOS.Domain.Legal;

namespace FamilyOS.Domain.Tests.Legal;

public sealed class LegalAgreementAcceptanceTests
{
    [Fact]
    public void Acceptance_captures_all_document_versions_and_user_context()
    {
        var userId = Guid.NewGuid();
        var familyId = Guid.NewGuid();
        var acceptedAt = DateTime.UtcNow;
        var acceptance = new LegalAgreementAcceptance
        {
            UserId = userId,
            FamilyId = familyId,
            TermsVersion = "terms.1",
            PrivacyPolicyVersion = "privacy.1",
            EndUserLicenseAgreementVersion = "eula.1",
            SubscriptionBillingTermsVersion = "billing.1",
            AcceptableUsePolicyVersion = "acceptable-use.1",
            AcceptedAtUtc = acceptedAt,
            AppVersion = "0.1.0",
            AcceptanceMethod = "OnboardingCheckbox"
        };

        Assert.NotEqual(Guid.Empty, acceptance.Id);
        Assert.Equal(userId, acceptance.UserId);
        Assert.Equal(familyId, acceptance.FamilyId);
        Assert.Equal("terms.1", acceptance.TermsVersion);
        Assert.Equal("privacy.1", acceptance.PrivacyPolicyVersion);
        Assert.Equal("eula.1", acceptance.EndUserLicenseAgreementVersion);
        Assert.Equal("billing.1", acceptance.SubscriptionBillingTermsVersion);
        Assert.Equal("acceptable-use.1", acceptance.AcceptableUsePolicyVersion);
        Assert.Equal(acceptedAt, acceptance.AcceptedAtUtc);
        Assert.Equal("0.1.0", acceptance.AppVersion);
        Assert.Equal("OnboardingCheckbox", acceptance.AcceptanceMethod);
    }
}
