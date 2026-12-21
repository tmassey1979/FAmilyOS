using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FamilyOS.Domain.Common;
using Xunit;

namespace FamilyOS.Api.Tests.Integration;

public sealed partial class TenantIsolationIntegrationTests
{
    [Fact]
    public async Task Addressed_request_appears_in_sender_outgoing_and_recipient_incoming_only()
    {
        const string ownerIdentity = "recipient-inbox-owner";
        const string senderIdentity = "recipient-inbox-sender";
        const string recipientIdentity = "recipient-inbox-recipient";
        const string bystanderIdentity = "recipient-inbox-bystander";
        const string otherFamilyIdentity = "recipient-inbox-other-family";
        using var owner = _factory.CreateAuthenticatedClient(ownerIdentity);
        using var sender = _factory.CreateAuthenticatedClient(senderIdentity);
        using var recipient = _factory.CreateAuthenticatedClient(recipientIdentity);
        using var bystander = _factory.CreateAuthenticatedClient(bystanderIdentity);
        using var otherFamilyOwner = _factory.CreateAuthenticatedClient(otherFamilyIdentity);

        Assert.Equal(HttpStatusCode.OK, (await owner.PostAsJsonAsync("/api/family", new
        {
            name = "Recipient Inbox Household",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Owner"
        })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await otherFamilyOwner.PostAsJsonAsync("/api/family", new
        {
            name = "Other Inbox Household",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Other Owner"
        })).StatusCode);

        await _factory.CreateFamilyMemberAsync(ownerIdentity, senderIdentity, "sender@integration.test", "Sender Child", FamilyRole.Child);
        var recipientMemberId = await _factory.CreateFamilyMemberAsync(
            ownerIdentity, recipientIdentity, "recipient@integration.test", "Recipient Teen");
        await _factory.CreateFamilyMemberAsync(ownerIdentity, bystanderIdentity, "bystander@integration.test", "Bystander Teen");
        var otherFamilyMemberId = await _factory.CreateFamilyMemberAsync(
            otherFamilyIdentity, "recipient-inbox-other-member", "other-member@integration.test", "Other Member");

        var crossFamily = await sender.PostAsJsonAsync("/api/requests", NewRequest("Cross-family", otherFamilyMemberId));
        Assert.Equal(HttpStatusCode.BadRequest, crossFamily.StatusCode);

        var created = await sender.PostAsJsonAsync("/api/requests", NewRequest("Borrow your headphones", recipientMemberId));
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        using var createdJson = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
        var requestId = createdJson.RootElement.GetProperty("id").GetGuid();
        Assert.Equal(recipientMemberId, createdJson.RootElement.GetProperty("recipientMemberId").GetGuid());
        Assert.Equal("Recipient Teen", createdJson.RootElement.GetProperty("recipientName").GetString());

        // Drafts stay private to the requester.
        Assert.DoesNotContain(requestId, await ListIdsAsync(recipient, "/api/requests/incoming"));

        Assert.Equal(HttpStatusCode.OK, (await sender.PostAsync($"/api/requests/{requestId:D}/submit", null)).StatusCode);

        Assert.Contains(requestId, await ListIdsAsync(sender, "/api/requests/mine"));
        Assert.DoesNotContain(requestId, await ListIdsAsync(sender, "/api/requests/incoming"));
        Assert.Contains(requestId, await ListIdsAsync(recipient, "/api/requests/incoming"));
        Assert.DoesNotContain(requestId, await ListIdsAsync(recipient, "/api/requests/mine"));
        Assert.DoesNotContain(requestId, await ListIdsAsync(bystander, "/api/requests/incoming"));
        Assert.Contains(requestId, await ListIdsAsync(owner, "/api/requests/approval-queue"));
        Assert.Equal(HttpStatusCode.OK, (await recipient.GetAsync($"/api/requests/{requestId:D}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bystander.GetAsync($"/api/requests/{requestId:D}")).StatusCode);

        // An adult's own request never lands in their own review queue.
        var ownerRequest = await owner.PostAsJsonAsync("/api/requests", NewRequest("Owner's own errand", null));
        using var ownerRequestJson = JsonDocument.Parse(await ownerRequest.Content.ReadAsStringAsync());
        var ownerRequestId = ownerRequestJson.RootElement.GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await owner.PostAsync($"/api/requests/{ownerRequestId:D}/submit", null)).StatusCode);
        Assert.DoesNotContain(ownerRequestId, await ListIdsAsync(owner, "/api/requests/approval-queue"));
        Assert.Contains(ownerRequestId, await ListIdsAsync(owner, "/api/requests/mine"));

        // Withdrawing removes it from active views and keeps it in both members' history.
        Assert.Equal(HttpStatusCode.OK, (await sender.PostAsJsonAsync($"/api/requests/{requestId:D}/cancel", new { reason = "Found mine" })).StatusCode);
        Assert.DoesNotContain(requestId, await ListIdsAsync(sender, "/api/requests/mine"));
        Assert.DoesNotContain(requestId, await ListIdsAsync(recipient, "/api/requests/incoming"));
        Assert.Contains(requestId, await ListIdsAsync(sender, "/api/requests/history"));
        Assert.Contains(requestId, await ListIdsAsync(recipient, "/api/requests/history"));
        Assert.DoesNotContain(requestId, await ListIdsAsync(bystander, "/api/requests/history"));
    }

    private static object NewRequest(string title, Guid? recipientMemberId) => new
    {
        type = "General",
        title,
        answers = new Dictionary<string, object?>(),
        amount = (decimal?)null,
        neededBy = (DateTime?)null,
        recipientMemberId
    };

    private static async Task<List<Guid>> ListIdsAsync(HttpClient client, string path)
    {
        var response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.EnumerateArray().Select(x => x.GetProperty("id").GetGuid()).ToList();
    }
}
