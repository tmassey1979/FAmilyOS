using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace FamilyOS.Api.Tests.Integration;

public sealed partial class TenantIsolationIntegrationTests
{
    [Fact]
    public async Task Household_settings_update_is_owner_only_and_persists_the_new_values()
    {
        const string ownerIdentity = "household-settings-owner";
        const string adultIdentity = "household-settings-adult";
        using var owner = _factory.CreateAuthenticatedClient(ownerIdentity);
        using var adult = _factory.CreateAuthenticatedClient(adultIdentity);

        var createFamily = await owner.PostAsJsonAsync("/api/family", new
        {
            name = "Original Household",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Owner"
        });
        Assert.Equal(HttpStatusCode.OK, createFamily.StatusCode);

        var adultMemberId = await _factory.CreateFamilyMemberAsync(
            ownerIdentity, adultIdentity, "settings-adult@integration.test", "Adult");
        var promote = await owner.PostAsJsonAsync(
            $"/api/family/members/{adultMemberId:D}/change-role", new { role = "Adult" });
        Assert.Equal(HttpStatusCode.OK, promote.StatusCode);

        var denied = await adult.PutAsJsonAsync("/api/family", new
        {
            name = "Unauthorized Household",
            timeZone = "America/New_York",
            currency = "CAD"
        });
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);

        var updated = await owner.PutAsJsonAsync("/api/family", new
        {
            name = "Updated Household",
            timeZone = "America/Denver",
            currency = "CAD"
        });
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        using var response = JsonDocument.Parse(await updated.Content.ReadAsStringAsync());
        Assert.Equal("Updated Household", response.RootElement.GetProperty("name").GetString());
        Assert.Equal("America/Denver", response.RootElement.GetProperty("timeZone").GetString());
        Assert.Equal("CAD", response.RootElement.GetProperty("currency").GetString());
    }
}
