using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace FamilyOS.Api.Tests.Integration;

public sealed partial class TenantIsolationIntegrationTests
{
    [Fact]
    public async Task Condition_cannot_reference_a_task_from_another_household()
    {
        using var ownerA = _factory.CreateAuthenticatedClient("condition-link-owner-a");
        using var ownerB = _factory.CreateAuthenticatedClient("condition-link-owner-b");

        var familyA = await ownerA.PostAsJsonAsync("/api/family", new
        {
            name = "Condition Household A",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Owner A"
        });
        Assert.Equal(HttpStatusCode.OK, familyA.StatusCode);

        var familyB = await ownerB.PostAsJsonAsync("/api/family", new
        {
            name = "Condition Household B",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Owner B"
        });
        Assert.Equal(HttpStatusCode.OK, familyB.StatusCode);

        var task = await ownerB.PostAsJsonAsync("/api/tasks", new
        {
            title = "Private household task",
            description = "Must not be linked by another family",
            assignToMemberId = (Guid?)null,
            priority = "Normal",
            dueDate = (DateTime?)null,
            category = (string?)null,
            calendarBacked = false,
            estimatedDurationMinutes = 30
        });
        Assert.Equal(HttpStatusCode.OK, task.StatusCode);
        using var taskJson = JsonDocument.Parse(await task.Content.ReadAsStringAsync());
        var taskId = taskJson.RootElement.GetProperty("id").GetGuid();

        var condition = await ownerA.PostAsJsonAsync("/api/conditions", new
        {
            name = "Foreign task condition",
            type = "TaskCompletion",
            requestId = (Guid?)null,
            taskId,
            description = "Cross-household task references are rejected",
            deadlineUtc = (DateTime?)null,
            logicGroup = "All",
            groupOrder = 0
        });
        Assert.Equal(HttpStatusCode.NotFound, condition.StatusCode);
    }
}
