using System.Net;
using System.Net.Http.Json;
using Xunit;

namespace FamilyOS.Api.Tests.Integration;

public sealed partial class TenantIsolationIntegrationTests
{
    [Fact]
    public async Task Role_downgrade_revokes_adult_permissions_on_the_next_request()
    {
        using var owner = _factory.CreateAuthenticatedClient("role-downgrade-owner");
        using var member = _factory.CreateAuthenticatedClient("role-downgrade-member");

        var createFamily = await owner.PostAsJsonAsync("/api/family", new
        {
            name = "Role Downgrade Authorization Household",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Owner"
        });
        Assert.Equal(HttpStatusCode.OK, createFamily.StatusCode);

        var memberId = await _factory.CreateFamilyMemberAsync(
            "role-downgrade-owner",
            "role-downgrade-member",
            "role-downgrade-member@integration.test",
            "Adult Member");

        var promote = await owner.PostAsJsonAsync(
            $"/api/family/members/{memberId:D}/change-role",
            new { role = "Adult" });
        Assert.Equal(HttpStatusCode.OK, promote.StatusCode);

        var adultInvite = await member.PostAsJsonAsync("/api/invites", new { role = "Teen" });
        Assert.Equal(HttpStatusCode.OK, adultInvite.StatusCode);

        var setBirthDate = await owner.PutAsJsonAsync(
            $"/api/family/members/{memberId:D}/date-of-birth",
            new { dateOfBirth = "2010-04-12" });
        Assert.Equal(HttpStatusCode.NoContent, setBirthDate.StatusCode);

        var downgrade = await owner.PostAsJsonAsync(
            $"/api/family/members/{memberId:D}/change-role",
            new { role = "Teen" });
        Assert.Equal(HttpStatusCode.OK, downgrade.StatusCode);

        var deniedInvite = await member.PostAsJsonAsync("/api/invites", new { role = "Teen" });
        Assert.Equal(HttpStatusCode.Forbidden, deniedInvite.StatusCode);

        // A role change must not deactivate or detach the member from the household.
        var familyRead = await member.GetAsync("/api/family");
        Assert.Equal(HttpStatusCode.OK, familyRead.StatusCode);
    }
}
