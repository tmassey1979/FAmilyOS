using System.Net;
using System.Net.Http.Json;
using FamilyOS.Domain.Execution;
using FamilyOS.Domain.Requests;
using FamilyOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FamilyOS.Api.Tests.Integration;

public sealed class ExecutionPlanTenantIsolationTests : IClassFixture<FamilyOsWebApplicationFactory>
{
    private readonly FamilyOsWebApplicationFactory _factory;

    public ExecutionPlanTenantIsolationTests(FamilyOsWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task Execution_plan_cannot_commit_against_a_request_from_another_household()
    {
        using var firstOwner = _factory.CreateAuthenticatedClient("execution-plan-owner-one");
        using var secondOwner = _factory.CreateAuthenticatedClient("execution-plan-owner-two");

        var firstFamilyId = await CreateFamilyAsync(firstOwner, "Execution Plan One");
        var secondFamilyId = await CreateFamilyAsync(secondOwner, "Execution Plan Two");

        Guid foreignRequestId;
        Guid planId;
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<FamilyOsDbContext>();
            var foreignMemberId = await db.FamilyMembers
                .Where(member => member.FamilyId == secondFamilyId && member.IsActive)
                .Select(member => member.Id)
                .SingleAsync();
            var foreignRequest = Request.Create(
                secondFamilyId, foreignMemberId, RequestTypeCode.General, "Private foreign request");
            var plan = ExecutionPlan.Create(
                firstFamilyId,
                foreignRequest.Id,
                await db.FamilyMembers.Where(member => member.FamilyId == firstFamilyId && member.IsActive)
                    .Select(member => member.Id).SingleAsync());
            plan.AddItem(ExecutionItemType.CalendarEvent, "Should not be created");
            db.Requests.Add(foreignRequest);
            db.ExecutionPlans.Add(plan);
            await db.SaveChangesAsync();
            foreignRequestId = foreignRequest.Id;
            planId = plan.Id;
        }

        var response = await firstOwner.PostAsJsonAsync(
            $"/api/requests/execution-plans/{planId:D}/commit", new { deselectedItemIds = (Guid[]?)null });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<FamilyOsDbContext>();
            Assert.Empty(await db.CalendarEvents.Where(item => item.FamilyId == firstFamilyId
                && item.LinkedRequestId == foreignRequestId).ToListAsync());
            Assert.Equal("Proposed", await db.ExecutionPlans.Where(plan => plan.Id == planId)
                .Select(plan => plan.Status.ToString()).SingleAsync());
        }
    }

    [Fact]
    public async Task Execution_plan_cannot_assign_a_task_to_a_member_from_another_household()
    {
        using var firstOwner = _factory.CreateAuthenticatedClient("execution-assignee-owner-one");
        using var secondOwner = _factory.CreateAuthenticatedClient("execution-assignee-owner-two");

        var firstFamilyId = await CreateFamilyAsync(firstOwner, "Execution Assignee One");
        var secondFamilyId = await CreateFamilyAsync(secondOwner, "Execution Assignee Two");

        Guid planId;
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<FamilyOsDbContext>();
            var foreignMemberId = await db.FamilyMembers
                .Where(member => member.FamilyId == secondFamilyId && member.IsActive)
                .Select(member => member.Id)
                .SingleAsync();
            var localMemberId = await db.FamilyMembers
                .Where(member => member.FamilyId == firstFamilyId && member.IsActive)
                .Select(member => member.Id)
                .SingleAsync();
            var request = Request.Create(
                firstFamilyId, localMemberId, RequestTypeCode.General, "Local request");
            var plan = ExecutionPlan.Create(firstFamilyId, request.Id, localMemberId);
            plan.AddItem(ExecutionItemType.Task, "Must not cross household", foreignMemberId);
            db.Requests.Add(request);
            db.ExecutionPlans.Add(plan);
            await db.SaveChangesAsync();
            planId = plan.Id;
        }

        var response = await firstOwner.PostAsJsonAsync(
            $"/api/requests/execution-plans/{planId:D}/commit", new { deselectedItemIds = (Guid[]?)null });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<FamilyOsDbContext>();
            Assert.Empty(await db.Tasks.Where(task => task.FamilyId == firstFamilyId
                && task.Title == "Must not cross household").ToListAsync());
        }
    }

    private static async Task<Guid> CreateFamilyAsync(HttpClient client, string name)
    {
        var response = await client.PostAsJsonAsync("/api/family", new
        {
            name,
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Owner"
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("id").GetGuid();
    }
}
