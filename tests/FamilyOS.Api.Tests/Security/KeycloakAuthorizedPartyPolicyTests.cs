using System.Security.Claims;
using FamilyOS.Api.Security;
using Xunit;

namespace FamilyOS.Api.Tests.Security;

public sealed class KeycloakAuthorizedPartyPolicyTests
{
    [Fact]
    public void Accepts_an_authenticated_token_issued_to_the_expected_client()
    {
        var principal = CreatePrincipal("familyos-mobile");

        Assert.True(KeycloakAuthorizedPartyPolicy.IsAllowed(principal, "familyos-mobile"));
    }

    [Theory]
    [InlineData("another-client")]
    [InlineData("")]
    public void Rejects_tokens_issued_to_another_client(string authorizedParty)
    {
        var principal = CreatePrincipal(authorizedParty);

        Assert.False(KeycloakAuthorizedPartyPolicy.IsAllowed(principal, "familyos-mobile"));
    }

    [Fact]
    public void Rejects_tokens_without_an_authorized_party_claim()
    {
        var principal = CreatePrincipal();

        Assert.False(KeycloakAuthorizedPartyPolicy.IsAllowed(principal, "familyos-mobile"));
    }

    [Fact]
    public void Rejects_tokens_with_ambiguous_authorized_party_claims()
    {
        var principal = CreatePrincipal("familyos-mobile", "another-client");

        Assert.False(KeycloakAuthorizedPartyPolicy.IsAllowed(principal, "familyos-mobile"));
    }

    [Fact]
    public void Rejects_unauthenticated_principals_and_missing_expected_client_ids()
    {
        var unauthenticated = new ClaimsPrincipal(new ClaimsIdentity(
            new[] { new Claim("azp", "familyos-mobile") }));
        var authenticated = CreatePrincipal("familyos-mobile");

        Assert.False(KeycloakAuthorizedPartyPolicy.IsAllowed(unauthenticated, "familyos-mobile"));
        Assert.False(KeycloakAuthorizedPartyPolicy.IsAllowed(authenticated, null));
        Assert.False(KeycloakAuthorizedPartyPolicy.IsAllowed(authenticated, " "));
    }

    private static ClaimsPrincipal CreatePrincipal(params string[] authorizedParties)
    {
        var claims = authorizedParties.Select(value => new Claim("azp", value));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "Bearer"));
    }
}
