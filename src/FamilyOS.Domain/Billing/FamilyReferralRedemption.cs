namespace FamilyOS.Domain.Billing;

/// <summary>
/// Audit record for a household-level promotional redemption. The submitted code itself is never stored.
/// </summary>
public sealed class FamilyReferralRedemption
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid FamilyId { get; set; }
    public Guid UserId { get; set; }
    public string CodeHash { get; set; } = string.Empty;
    public string CodeName { get; set; } = string.Empty;
    public DateTime RedeemedAtUtc { get; set; } = DateTime.UtcNow;
}
