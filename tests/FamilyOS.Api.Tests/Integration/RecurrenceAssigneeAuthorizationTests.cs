using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FamilyOS.Domain.Common;
using FamilyOS.Domain.Tasks;
using FamilyOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FamilyOS.Api.Tests.Integration;

public sealed partial class TenantIsolationIntegrationTests
{
    [Fact]
    public async Task Recurring_task_does_not_reassign_future_occurrences_to_a_deactivated_member()
    {
        using var owner = _factory.CreateAuthenticatedClient("recurrence-assignee-owner");
        var createFamily = await owner.PostAsJsonAsync("/api/family", new
        {
            name = "Recurrence Assignee Household",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Owner"
        });
        Assert.Equal(HttpStatusCode.OK, createFamily.StatusCode);

        using var me = JsonDocument.Parse(await (await owner.GetAsync("/api/me")).Content.ReadAsStringAsync());
        var familyId = me.RootElement.GetProperty("familyId").GetGuid();
        var ownerMemberId = me.RootElement.GetProperty("memberId").GetGuid();

        var assigneeId = await _factory.CreateFamilyMemberAsync(
            "recurrence-assignee-owner",
            "recurrence-assignee-teen",
            "recurrence-assignee-teen@integration.test",
            "Teen");

        Guid recurrenceId;
        Guid firstTaskId;
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<FamilyOsDbContext>();
            var recurrence = RecurrenceDefinition.Create(
                familyId,
                "Daily household task",
                RecurrenceFrequency.Daily,
                interval: 1,
                defaultAssignee: assigneeId);
            var firstTask = TaskItem.Create(
                familyId,
                recurrence.Title,
                ownerMemberId,
                dueDate: recurrence.NextOccurrenceUtc,
                recurrenceDefinitionId: recurrence.Id);
            firstTask.Assign(ownerMemberId, ownerMemberId);
            firstTask.Accept(ownerMemberId);
            db.RecurrenceDefinitions.Add(recurrence);
            db.Tasks.Add(firstTask);
            await db.SaveChangesAsync();
            recurrenceId = recurrence.Id;
            firstTaskId = firstTask.Id;
        }

        var deactivate = await owner.PostAsync($"/api/family/members/{assigneeId:D}/deactivate", content: null);
        Assert.Equal(HttpStatusCode.OK, deactivate.StatusCode);

        var complete = await owner.PostAsync($"/api/tasks/{firstTaskId:D}/complete", content: null);
        Assert.Equal(HttpStatusCode.OK, complete.StatusCode);

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<FamilyOsDbContext>();
            var recurrence = await db.RecurrenceDefinitions.SingleAsync(item => item.Id == recurrenceId);
            Assert.Null(recurrence.DefaultAssigneeMemberId);

            var occurrences = await db.Tasks
                .Where(task => task.RecurrenceDefinitionId == recurrenceId)
                .ToListAsync();
            Assert.Equal(2, occurrences.Count);
            Assert.Equal(ownerMemberId,
                occurrences.Single(task => task.Id == firstTaskId).AssigneeMemberId);
            Assert.Null(occurrences.Single(task => task.Id != firstTaskId).AssigneeMemberId);
        }
    }
}
