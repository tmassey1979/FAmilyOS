namespace FamilyOS.Domain.Legal;

/// <summary>
/// Append-only evidence that an authenticated user accepted the required FamilyOS legal documents.
/// Document versions are supplied by the server, never trusted from the client.
/// </summary>
public sealed class LegalAgreementAcceptance
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public Guid? FamilyId { get; set; }
    public string TermsVersion { get; set; } = string.Empty;
    public string PrivacyPolicyVersion { get; set; } = string.Empty;
    public string EndUserLicenseAgreementVersion { get; set; } = string.Empty;
    public string SubscriptionBillingTermsVersion { get; set; } = string.Empty;
    public string AcceptableUsePolicyVersion { get; set; } = string.Empty;
    public DateTime AcceptedAtUtc { get; set; } = DateTime.UtcNow;
    public string AppVersion { get; set; } = "unknown";
    public string AcceptanceMethod { get; set; } = "OnboardingCheckbox";
}
