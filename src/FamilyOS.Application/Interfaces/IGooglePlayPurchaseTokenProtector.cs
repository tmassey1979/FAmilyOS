namespace FamilyOS.Application.Interfaces;

/// <summary>
/// Protects Google Play purchase tokens at rest and derives a stable one-way
/// identifier for replay detection. Implementations must never log token values.
/// </summary>
public interface IGooglePlayPurchaseTokenProtector
{
    byte[] Protect(string purchaseToken);
    string Unprotect(byte[] protectedPurchaseToken);
    string ComputeTokenHash(string purchaseToken);
}
