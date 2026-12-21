using System.Net;
using System.Net.Http.Json;
using FamilyOS.Domain.Common;
using FamilyOS.Domain.Execution;
using FamilyOS.Domain.Requests;
using FamilyOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FamilyOS.Api.Tests.Integration;

public sealed class ExecutionPlanCommitIdempotencyTests : IClassFixture<FamilyOsApiFactory>
{
    private readonly FamilyOsApiFactory _factory;

    public ExecutionPlanCommitIdempotencyTests(FamilyOsApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Retrying_a_commit_returns_the_committed_plan_without_duplicating_tasks()
    {
        using var owner = _factory.CreateAuthenticatedClient("execution-commit-retry-owner");
        var familyId = await CreateFamilyAsync(owner, "Commit Retry");
        var (planId, title) = await SeedPlanAsync(familyId, "retry");

        var first = await CommitAsync(owner, planId);
        var second = await CommitAsync(owner, planId);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal(1, await CountTasksAsync(familyId, title));
    }

    [Fact]
    public async Task Concurrent_commits_create_tasks_exactly_once()
    {
        using var owner = _factory.CreateAuthenticatedClient("execution-commit-race-owner");
        var familyId = await CreateFamilyAsync(owner, "Commit Race");
        var (planId, title) = await SeedPlanAsync(familyId, "race");

        var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => CommitAsync(owner, planId)));

        Assert.Contains(responses, r => r.StatusCode == HttpStatusCode.OK);
        Assert.All(responses, r => Assert.True(
            r.StatusCode is HttpStatusCode.OK or HttpStatusCode.Conflict,
            $"Unexpected status {(int)r.StatusCode}"));
        Assert.Equal(1, await CountTasksAsync(familyId, title));

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FamilyOsDbContext>();
        var plan = await db.ExecutionPlans.Include(p => p.Items).SingleAsync(p => p.Id == planId);
        Assert.Equal(ExecutionPlanStatus.Committed, plan.Status);
    }

    private static Task<HttpResponseMessage> CommitAsync(HttpClient client, Guid planId)
        => client.PostAsJsonAsync(
            $"/api/requests/execution-plans/{planId:D}/commit", new { deselectedItemIds = (Guid[]?)null });

    private async Task<(Guid PlanId, string Title)> SeedPlanAsync(Guid familyId, string suffix)
    {
        var title = $"Commit once {suffix} {Guid.NewGuid():N}";
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FamilyOsDbContext>();
        var memberId = await db.FamilyMembers
            .Where(member => member.FamilyId == familyId && member.IsActive)
            .Select(member => member.Id)
            .SingleAsync();
        var request = Request.Create(familyId, memberId, RequestTypeCode.General, "Idempotent request");
        var plan = ExecutionPlan.Create(familyId, request.Id, memberId);
        plan.AddItem(ExecutionItemType.Task, title, memberId);
        db.Requests.Add(request);
        db.ExecutionPlans.Add(plan);
        await db.SaveChangesAsync();
        return (plan.Id, title);
    }

    private async Task<int> CountTasksAsync(Guid familyId, string title)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FamilyOsDbContext>();
        return await db.Tasks.CountAsync(task => task.FamilyId == familyId && task.Title == title);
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
