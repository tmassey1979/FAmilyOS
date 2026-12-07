using System.Security.Cryptography;
using System.Text;
using FamilyOS.Application.Interfaces;
using Microsoft.AspNetCore.DataProtection;

namespace FamilyOS.Infrastructure.Billing;

/// <summary>
/// Uses ASP.NET Core Data Protection for authenticated encryption. The host must
/// configure a persistent, access-controlled key ring before this service is used
/// for durable purchase records.
/// </summary>
public sealed class DataProtectionGooglePlayPurchaseTokenProtector : IGooglePlayPurchaseTokenProtector
{
    private readonly IDataProtector _protector;

    public DataProtectionGooglePlayPurchaseTokenProtector(IDataProtectionProvider provider)
    {
        ArgumentNullException.ThrowIfNull(provider);
        _protector = provider.CreateProtector("FamilyOS.GooglePlay.PurchaseToken.v1");
    }

    public byte[] Protect(string purchaseToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(purchaseToken);
        return Encoding.UTF8.GetBytes(_protector.Protect(purchaseToken));
    }

    public string Unprotect(byte[] protectedPurchaseToken)
    {
        ArgumentNullException.ThrowIfNull(protectedPurchaseToken);
        if (protectedPurchaseToken.Length == 0)
            throw new ArgumentException("Protected purchase token cannot be empty.", nameof(protectedPurchaseToken));

        var protectedValue = Encoding.UTF8.GetString(protectedPurchaseToken);
        return _protector.Unprotect(protectedValue);
    }

    public string ComputeTokenHash(string purchaseToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(purchaseToken);
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(purchaseToken));
        return Convert.ToHexString(hash);
    }
}
