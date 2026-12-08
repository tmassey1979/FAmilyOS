namespace FamilyOS.Domain.Billing;

/// <summary>
/// Server-owned evidence of a Google Play purchase. The purchase token is stored only
/// as an application-encrypted payload; its SHA-256 hash is used for uniqueness/replay checks.
/// </summary>
public sealed class GooglePlayPurchaseRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid FamilyId { get; set; }
    public Guid UserId { get; set; }
    public string PurchaseTokenHash { get; set; } = string.Empty;
    public byte[] EncryptedPurchaseToken { get; set; } = [];
    public string ProductId { get; set; } = string.Empty;
    public string? BasePlanId { get; set; }
    public string? OfferId { get; set; }
    public string? OrderId { get; set; }
    public string PurchaseState { get; set; } = "PendingVerification";
    public DateTime? PurchasedAtUtc { get; set; }
    public DateTime? ExpiresAtUtc { get; set; }
    public DateTime? LastVerifiedAtUtc { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}
