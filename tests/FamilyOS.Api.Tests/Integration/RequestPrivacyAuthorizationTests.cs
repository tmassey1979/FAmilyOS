using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace FamilyOS.Api.Tests.Integration;

public sealed partial class TenantIsolationIntegrationTests
{
    [Fact]
    public async Task Teen_can_only_read_their_own_requests_and_conditions()
    {
        const string ownerIdentity = "request-privacy-owner";
        const string requesterIdentity = "request-privacy-requester";
        const string otherIdentity = "request-privacy-other";
        using var owner = _factory.CreateAuthenticatedClient(ownerIdentity);
        using var requester = _factory.CreateAuthenticatedClient(requesterIdentity);
        using var other = _factory.CreateAuthenticatedClient(otherIdentity);

        var createFamily = await owner.PostAsJsonAsync("/api/family", new
        {
            name = "Request Privacy Household",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Owner"
        });
        Assert.Equal(HttpStatusCode.OK, createFamily.StatusCode);

        await _factory.CreateFamilyMemberAsync(
            ownerIdentity, requesterIdentity, "requester@integration.test", "Requester Teen");
        await _factory.CreateFamilyMemberAsync(
            ownerIdentity, otherIdentity, "other@integration.test", "Other Teen");

        var createRequest = await requester.PostAsJsonAsync("/api/requests", new
        {
            type = "Purchase",
            title = "Private request details",
            answers = new Dictionary<string, object?> { ["item"] = "private item" },
            amount = 35m,
            neededBy = (DateTime?)null
        });
        Assert.Equal(HttpStatusCode.OK, createRequest.StatusCode);
        using var requestJson = JsonDocument.Parse(await createRequest.Content.ReadAsStringAsync());
        var requestId = requestJson.RootElement.GetProperty("id").GetGuid();

        var createCondition = await owner.PostAsJsonAsync("/api/conditions", new
        {
            name = "Private approval condition",
            type = "Approval",
            requestId,
            taskId = (Guid?)null,
            description = "Only requester and adults may view this",
            deadlineUtc = (DateTime?)null,
            logicGroup = "All",
            groupOrder = 0
        });
        Assert.Equal(HttpStatusCode.OK, createCondition.StatusCode);

        Assert.Equal(HttpStatusCode.NotFound,
            (await other.GetAsync($"/api/requests/{requestId:D}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await other.GetAsync($"/api/requests/{requestId:D}/history")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await other.GetAsync($"/api/requests/{requestId:D}/policy")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await other.GetAsync($"/api/conditions/by-request/{requestId:D}")).StatusCode);

        using var hiddenConditions = JsonDocument.Parse(
            await (await other.GetAsync("/api/conditions/pending")).Content.ReadAsStringAsync());
        Assert.Empty(hiddenConditions.RootElement.EnumerateArray());

        Assert.Equal(HttpStatusCode.OK,
            (await requester.GetAsync($"/api/requests/{requestId:D}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await requester.GetAsync($"/api/conditions/by-request/{requestId:D}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await owner.GetAsync($"/api/requests/{requestId:D}")).StatusCode);
    }
}
