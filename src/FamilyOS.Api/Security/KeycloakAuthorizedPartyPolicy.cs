using System.Security.Claims;

namespace FamilyOS.Api.Security;

/// <summary>Restricts accepted access tokens to the configured FamilyOS OAuth client.</summary>
public static class KeycloakAuthorizedPartyPolicy
{
    public static bool IsAllowed(ClaimsPrincipal? principal, string? expectedClientId)
    {
        if (principal?.Identity?.IsAuthenticated != true || string.IsNullOrWhiteSpace(expectedClientId))
            return false;

        var authorizedParties = principal.FindAll("azp").ToArray();
        return authorizedParties.Length == 1
            && string.Equals(authorizedParties[0].Value, expectedClientId, StringComparison.Ordinal);
    }
}
