namespace FamilyOS.Domain.Billing;

/// <summary>
/// Server-calculated access grant for one household feature/product.
/// Clients may read entitlement state but must never create or mutate it.
/// </summary>
public sealed class FamilyEntitlement
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid FamilyId { get; set; }
    public string EntitlementKey { get; set; } = string.Empty;
    public string Status { get; set; } = "Inactive";
    public DateTime? ValidFromUtc { get; set; }
    public DateTime? ValidUntilUtc { get; set; }
    public Guid? SourcePurchaseId { get; set; }
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}
