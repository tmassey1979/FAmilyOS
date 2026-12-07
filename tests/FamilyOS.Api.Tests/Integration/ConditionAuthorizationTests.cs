using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace FamilyOS.Api.Tests.Integration;

public sealed partial class TenantIsolationIntegrationTests
{
    [Fact]
    public async Task Only_adults_or_owners_can_satisfy_approval_conditions()
    {
        const string ownerIdentity = "condition-approval-owner";
        const string teenIdentity = "condition-approval-teen";
        using var owner = _factory.CreateAuthenticatedClient(ownerIdentity);
        using var teen = _factory.CreateAuthenticatedClient(teenIdentity);

        var createFamily = await owner.PostAsJsonAsync("/api/family", new
        {
            name = "Approval Condition Authorization",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Owner"
        });
        Assert.Equal(HttpStatusCode.OK, createFamily.StatusCode);
        await _factory.CreateFamilyMemberAsync(
            ownerIdentity, teenIdentity, "condition-teen@integration.test", "Teen");

        var createCondition = await owner.PostAsJsonAsync("/api/conditions", new
        {
            name = "Adult approval required",
            type = "Approval",
            requestId = (Guid?)null,
            taskId = (Guid?)null,
            description = "Only an Adult or Owner may approve this condition",
            deadlineUtc = (DateTime?)null,
            logicGroup = "All",
            groupOrder = 0
        });
        Assert.Equal(HttpStatusCode.OK, createCondition.StatusCode);
        using var conditionJson = JsonDocument.Parse(await createCondition.Content.ReadAsStringAsync());
        var conditionId = conditionJson.RootElement.GetProperty("id").GetGuid();

        var denied = await teen.PostAsync($"/api/conditions/{conditionId:D}/satisfy", content: null);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);

        var approved = await owner.PostAsync($"/api/conditions/{conditionId:D}/satisfy", content: null);
        Assert.Equal(HttpStatusCode.OK, approved.StatusCode);
    }
}
