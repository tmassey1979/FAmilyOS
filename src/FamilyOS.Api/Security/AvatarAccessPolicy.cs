namespace FamilyOS.Api.Security;

/// <summary>
/// Profile photos are household data (children's included): they are served only to
/// signed-in members of the same household. Stored file names are
/// <c>{memberId:N}.{jpg|png|webp|gif}</c>; anything else is rejected before touching disk.
/// </summary>
public static class AvatarAccessPolicy
{
    private static readonly Dictionary<string, string> ContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".jpg"] = "image/jpeg",
        [".png"] = "image/png",
        [".webp"] = "image/webp",
        [".gif"] = "image/gif",
    };

    public static bool TryParse(string? fileName, out Guid memberId, out string contentType)
    {
        memberId = Guid.Empty;
        contentType = string.Empty;
        if (string.IsNullOrWhiteSpace(fileName) || fileName.Length > 40)
            return false;

        var dot = fileName.IndexOf('.');
        if (dot != 32 || fileName.IndexOf('.', dot + 1) >= 0)
            return false;

        if (!ContentTypes.TryGetValue(fileName[dot..], out var type))
            return false;

        if (!Guid.TryParseExact(fileName[..dot], "N", out memberId) || memberId == Guid.Empty)
            return false;

        contentType = type;
        return true;
    }
}
