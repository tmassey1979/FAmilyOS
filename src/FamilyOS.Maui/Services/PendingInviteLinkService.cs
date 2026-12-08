namespace FamilyOS.Maui.Services;

/// <summary>
/// Holds a validated invite deep link until onboarding is ready to preview and accept it.
/// Invite codes are intentionally kept out of diagnostics and persisted storage.
/// </summary>
public sealed class PendingInviteLinkService
{
    private const string Scheme = "familyos";
    private const string InviteHost = "invite";
    private const string AllowedCodeCharacters = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    public string? PendingInviteCode { get; private set; }

    public bool Capture(Uri? uri)
    {
        if (uri is null
            || !uri.IsAbsoluteUri
            || !string.Equals(uri.Scheme, Scheme, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(uri.Host, InviteHost, StringComparison.OrdinalIgnoreCase)
            || !string.IsNullOrEmpty(uri.UserInfo)
            || !string.IsNullOrEmpty(uri.Query)
            || !string.IsNullOrEmpty(uri.Fragment))
            return false;

        // Require one literal path segment. Do not normalize encoded separators or
        // accept extra slashes; invite codes are generated from this exact alphabet.
        var absolutePath = uri.AbsolutePath;
        if (absolutePath.Length != 17 || absolutePath[0] != '/')
            return false;

        var code = absolutePath[1..];
        if (code.Any(character => !AllowedCodeCharacters.Contains(char.ToUpperInvariant(character))))
            return false;

        PendingInviteCode = code.ToUpperInvariant();
        return true;
    }

    public void Clear() => PendingInviteCode = null;
}
