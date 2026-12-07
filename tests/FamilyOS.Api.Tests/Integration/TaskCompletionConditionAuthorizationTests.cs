using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace FamilyOS.Api.Tests.Integration;

public sealed partial class TenantIsolationIntegrationTests
{
    [Fact]
    public async Task Task_completion_condition_requires_completed_linked_task_and_assignee_or_adult()
    {
        const string ownerIdentity = "condition-task-owner";
        const string teenIdentity = "condition-task-teen";
        const string otherIdentity = "condition-task-other";
        using var owner = _factory.CreateAuthenticatedClient(ownerIdentity);
        using var teen = _factory.CreateAuthenticatedClient(teenIdentity);
        using var other = _factory.CreateAuthenticatedClient(otherIdentity);

        var createFamily = await owner.PostAsJsonAsync("/api/family", new
        {
            name = "Task Completion Condition",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Owner"
        });
        Assert.Equal(HttpStatusCode.OK, createFamily.StatusCode);

        var teenMemberId = await _factory.CreateFamilyMemberAsync(
            ownerIdentity, teenIdentity, "condition-task-teen@integration.test", "Assigned Teen");
        await _factory.CreateFamilyMemberAsync(
            ownerIdentity, otherIdentity, "condition-task-other@integration.test", "Other Teen");

        var createTask = await owner.PostAsJsonAsync("/api/tasks", new
        {
            title = "Finish linked task",
            description = "This task gates the condition",
            assignToMemberId = teenMemberId,
            priority = "Normal",
            dueDate = DateTime.UtcNow.Date.AddDays(2),
            category = (string?)null,
            calendarBacked = false,
            estimatedDurationMinutes = 30
        });
        Assert.Equal(HttpStatusCode.OK, createTask.StatusCode);
        using var taskJson = JsonDocument.Parse(await createTask.Content.ReadAsStringAsync());
        var taskId = taskJson.RootElement.GetProperty("id").GetGuid();

        var createCondition = await owner.PostAsJsonAsync("/api/conditions", new
        {
            name = "Task must be completed",
            type = "TaskCompletion",
            requestId = (Guid?)null,
            taskId,
            description = "The assigned task must be completed first",
            deadlineUtc = (DateTime?)null,
            logicGroup = "All",
            groupOrder = 0
        });
        Assert.Equal(HttpStatusCode.OK, createCondition.StatusCode);
        using var conditionJson = JsonDocument.Parse(await createCondition.Content.ReadAsStringAsync());
        var conditionId = conditionJson.RootElement.GetProperty("id").GetGuid();

        var premature = await teen.PostAsync($"/api/conditions/{conditionId:D}/satisfy", content: null);
        Assert.Equal(HttpStatusCode.Forbidden, premature.StatusCode);

        Assert.Equal(HttpStatusCode.OK,
            (await teen.PostAsync($"/api/tasks/{taskId:D}/accept", content: null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await teen.PostAsync($"/api/tasks/{taskId:D}/start", content: null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await teen.PostAsync($"/api/tasks/{taskId:D}/complete", content: null)).StatusCode);

        var wrongAssignee = await other.PostAsync($"/api/conditions/{conditionId:D}/satisfy", content: null);
        Assert.Equal(HttpStatusCode.Forbidden, wrongAssignee.StatusCode);

        var satisfied = await teen.PostAsync($"/api/conditions/{conditionId:D}/satisfy", content: null);
        Assert.Equal(HttpStatusCode.OK, satisfied.StatusCode);
    }
}
