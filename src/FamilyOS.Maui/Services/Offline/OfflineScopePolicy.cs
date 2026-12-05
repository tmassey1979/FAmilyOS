using System.Security.Cryptography;
using System.Text;

namespace FamilyOS.Maui.Services.Offline;

/// <summary>
/// Creates opaque, stable storage namespaces for a verified account/household pair.
/// No offline data is addressable until both identifiers are present.
/// </summary>
public static class OfflineScopePolicy
{
    public static string CreateKey(Guid? userId, Guid? familyId)
    {
        if (userId is null || userId == Guid.Empty)
            throw new ArgumentException("A verified user ID is required.", nameof(userId));

        if (familyId is null || familyId == Guid.Empty)
            throw new ArgumentException("A verified household ID is required.", nameof(familyId));

        var identity = $"{userId.Value:D}:{familyId.Value:D}";
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(identity));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    public static bool IsValidKey(string? scopeKey) =>
        !string.IsNullOrWhiteSpace(scopeKey)
        && scopeKey.Length == 64
        && scopeKey.All(Uri.IsHexDigit);
}
