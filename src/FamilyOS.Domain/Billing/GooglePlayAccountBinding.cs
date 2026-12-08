using System.Security.Cryptography;
using System.Text;

namespace FamilyOS.Domain.Billing;

/// <summary>
/// Creates the stable, one-way Google Play account binding used by both the
/// Android client and the server-side purchase verifier.
/// </summary>
public static class GooglePlayAccountBinding
{
    public static string ComputeObfuscatedAccountId(Guid userId)
    {
        if (userId == Guid.Empty)
            throw new ArgumentException("A valid user ID is required.", nameof(userId));

        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(userId.ToString("N")));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}
