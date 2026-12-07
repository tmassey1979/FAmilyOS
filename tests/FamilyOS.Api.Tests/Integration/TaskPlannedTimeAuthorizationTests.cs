using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace FamilyOS.Api.Tests.Integration;

public sealed partial class TenantIsolationIntegrationTests
{
    [Fact]
    public async Task Only_adults_or_the_assignee_can_change_planned_task_times()
    {
        const string ownerIdentity = "planned-time-owner";
        const string assignedIdentity = "planned-time-assignee";
        const string otherIdentity = "planned-time-other";

        using var owner = _factory.CreateAuthenticatedClient(ownerIdentity);
        using var assignedMember = _factory.CreateAuthenticatedClient(assignedIdentity);
        using var otherMember = _factory.CreateAuthenticatedClient(otherIdentity);

        var createFamily = await owner.PostAsJsonAsync("/api/family", new
        {
            name = "Planned Time Authorization",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Owner"
        });
        Assert.Equal(HttpStatusCode.OK, createFamily.StatusCode);

        var assignedMemberId = await _factory.CreateFamilyMemberAsync(
            ownerIdentity, assignedIdentity, "planned-assignee@integration.test", "Assigned Teen");
        await _factory.CreateFamilyMemberAsync(
            ownerIdentity, otherIdentity, "planned-other@integration.test", "Other Teen");

        var unauthorizedAssignment = await otherMember.PostAsJsonAsync("/api/tasks", new
        {
            title = "Unauthorized assignment",
            description = "A teen cannot assign work to another member",
            assignToMemberId = assignedMemberId,
            priority = "Normal",
            dueDate = DateTime.UtcNow.Date.AddDays(2),
            category = (string?)null,
            calendarBacked = false,
            estimatedDurationMinutes = 30
        });
        Assert.Equal(HttpStatusCode.Forbidden, unauthorizedAssignment.StatusCode);

        var unauthorizedRecurrence = await otherMember.PostAsJsonAsync("/api/tasks", new
        {
            title = "Unauthorized recurring task",
            description = "A teen cannot bypass recurrence role checks through task creation",
            assignToMemberId = (Guid?)null,
            priority = "Normal",
            dueDate = DateTime.UtcNow.Date.AddDays(2),
            category = (string?)null,
            calendarBacked = false,
            estimatedDurationMinutes = 30,
            frequency = "Daily",
            interval = 1
        });
        Assert.Equal(HttpStatusCode.Forbidden, unauthorizedRecurrence.StatusCode);

        var createTask = await owner.PostAsJsonAsync("/api/tasks", new
        {
            title = "Assigned task",
            description = "Only its assignee or an adult may schedule it",
            assignToMemberId = assignedMemberId,
            priority = "Normal",
            dueDate = DateTime.UtcNow.Date.AddDays(2),
            category = (string?)null,
            calendarBacked = false,
            estimatedDurationMinutes = 30
        });
        Assert.Equal(HttpStatusCode.OK, createTask.StatusCode);

        using var taskJson = JsonDocument.Parse(await createTask.Content.ReadAsStringAsync());
        var taskId = taskJson.RootElement.GetProperty("id").GetGuid();

        var unauthorized = await otherMember.PutAsJsonAsync(
            $"/api/tasks/{taskId:D}/planned-times",
            new { plannedStartTime = "09:00", plannedEndTime = "09:30", estimatedDurationMinutes = 30 });
        Assert.Equal(HttpStatusCode.Forbidden, unauthorized.StatusCode);

        var authorized = await assignedMember.PutAsJsonAsync(
            $"/api/tasks/{taskId:D}/planned-times",
            new { plannedStartTime = "10:00", plannedEndTime = "10:30", estimatedDurationMinutes = 30 });
        Assert.Equal(HttpStatusCode.OK, authorized.StatusCode);
    }
}
