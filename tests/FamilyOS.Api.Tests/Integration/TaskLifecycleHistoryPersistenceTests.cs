using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace FamilyOS.Api.Tests.Integration;

public sealed partial class TenantIsolationIntegrationTests
{
    /// <summary>
    /// Regression: lifecycle actions append a history row to the tracked task. EF used to
    /// treat that new row as existing and fail with a concurrency conflict (HTTP 409).
    /// </summary>
    [Fact]
    public async Task Cancel_skip_and_reassign_persist_their_history_rows()
    {
        const string ownerIdentity = "task-history-owner";
        const string teenIdentity = "task-history-teen";
        using var owner = _factory.CreateAuthenticatedClient(ownerIdentity);
        using var teen = _factory.CreateAuthenticatedClient(teenIdentity);
        Assert.Equal(HttpStatusCode.OK, (await owner.PostAsJsonAsync("/api/family", new
        {
            name = "Task History Household",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Owner"
        })).StatusCode);
        var teenId = await _factory.CreateFamilyMemberAsync(ownerIdentity, teenIdentity, "task-history-teen@integration.test", "Teen");
        using var me = JsonDocument.Parse(await (await owner.GetAsync("/api/me")).Content.ReadAsStringAsync());
        var ownerMemberId = me.RootElement.GetProperty("memberId").GetGuid();

        async Task<Guid> CreateTaskAsync(string title)
        {
            var response = await owner.PostAsJsonAsync("/api/tasks", new
            {
                title,
                assignToMemberId = teenId,
                priority = "Normal",
                dueDate = DateTime.UtcNow.Date.AddDays(2),
                calendarBacked = false
            });
            Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            return body.RootElement.GetProperty("id").GetGuid();
        }

        async Task AssertOkAsync(HttpResponseMessage response)
            => Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync());

        async Task<List<string>> HistoryAsync(Guid taskId)
        {
            using var history = JsonDocument.Parse(await (await owner.GetAsync($"/api/tasks/{taskId:D}/history")).Content.ReadAsStringAsync());
            return history.RootElement.EnumerateArray().Select(x => x.GetProperty("status").ToString()).ToList();
        }

        var cancelled = await CreateTaskAsync("Cancel me");
        await AssertOkAsync(await owner.PostAsJsonAsync($"/api/tasks/{cancelled:D}/cancel", new { reason = "Not needed" }));
        Assert.Contains("Cancelled", await HistoryAsync(cancelled));

        var skipped = await CreateTaskAsync("Skip me");
        await AssertOkAsync(await teen.PostAsJsonAsync($"/api/tasks/{skipped:D}/skip", new { note = "Away" }));
        Assert.Contains("Skipped", await HistoryAsync(skipped));

        var reassigned = await CreateTaskAsync("Reassign me");
        await AssertOkAsync(await owner.PostAsJsonAsync($"/api/tasks/{reassigned:D}/reassign", new { assignToMemberId = ownerMemberId }));
        Assert.Contains("Reassigned", await HistoryAsync(reassigned));
    }
}
