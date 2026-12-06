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
            || !string.IsNullOrEmpty(uri.Query)
            || !string.IsNullOrEmpty(uri.Fragment))
            return false;

        var path = Uri.UnescapeDataString(uri.AbsolutePath).Trim('/');
        if (path.Length != 8 || path.Any(character => !AllowedCodeCharacters.Contains(char.ToUpperInvariant(character))))
            return false;

        PendingInviteCode = path.ToUpperInvariant();
        return true;
    }

    public void Clear() => PendingInviteCode = null;
}
