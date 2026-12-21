using System.Net;
using System.Net.Http.Json;
using FamilyOS.Domain.Common;
using Xunit;

namespace FamilyOS.Api.Tests.Integration;

public sealed partial class TenantIsolationIntegrationTests
{
    [Fact]
    public async Task Only_household_owner_can_run_email_delivery_test()
    {
        const string ownerIdentity = "email-diagnostics-owner";
        const string adultIdentity = "email-diagnostics-adult";
        using var owner = _factory.CreateAuthenticatedClient(ownerIdentity);
        using var adult = _factory.CreateAuthenticatedClient(adultIdentity);

        Assert.Equal(HttpStatusCode.OK, (await owner.PostAsJsonAsync("/api/family", new
        {
            name = "Email Diagnostics Household",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Owner"
        })).StatusCode);
        await _factory.CreateFamilyMemberAsync(ownerIdentity, adultIdentity, "adult@integration.test", "Adult", FamilyRole.Adult);

        Assert.Equal(HttpStatusCode.Forbidden, (await adult.PostAsync("/api/email-diagnostics/test", null)).StatusCode);

        var ownerResult = await owner.PostAsync("/api/email-diagnostics/test", null);
        Assert.Equal(HttpStatusCode.OK, ownerResult.StatusCode);
        var body = await ownerResult.Content.ReadAsStringAsync();
        Assert.DoesNotContain("@integration.test", body);
    }
}
