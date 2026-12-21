using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FamilyOS.Domain.Common;
using FamilyOS.Domain.Procurement;
using FamilyOS.Domain.Requests;
using FamilyOS.Domain.Tasks;
using FamilyOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FamilyOS.Api.Tests.Integration;

/// <summary>
/// Outcome metrics count events by when they happened (completion, decision, purchase), not by
/// the row's last edit, stay inside the caller's household and are visible to adults only.
/// </summary>
public sealed class OutcomesMetricsTests : IClassFixture<FamilyOsApiFactory>
{
    private readonly FamilyOsApiFactory _factory;

    public OutcomesMetricsTests(FamilyOsApiFactory factory) => _factory = factory;

    private async Task CreateFamilyAsync(string ownerIdentity, string name)
    {
        using var owner = _factory.CreateAuthenticatedClient(ownerIdentity);
        using var response = await owner.PostAsJsonAsync("/api/family", new
        {
            name,
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Owner"
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Metrics_use_event_times_and_count_approved_requests_that_moved_on()
    {
        const string ownerIdentity = "outcomes-owner";
        const string teenIdentity = "outcomes-teen";
        await CreateFamilyAsync(ownerIdentity, "Outcomes household");
        var teenId = await _factory.CreateFamilyMemberAsync(ownerIdentity, teenIdentity, "outcomes-teen@integration.test", "Teen");

        const string otherOwner = "outcomes-other-owner";
        await CreateFamilyAsync(otherOwner, "Other outcomes household");
        var otherTeenId = await _factory.CreateFamilyMemberAsync(otherOwner, "outcomes-other-teen", "outcomes-other-teen@integration.test", "Other Teen");

        var now = DateTime.UtcNow;
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<FamilyOsDbContext>();
            var owner = await MemberAsync(db, ownerIdentity);
            var familyId = owner.FamilyId;

            // Completed just now: belongs in "last 7 days" and the newest weekly bucket.
            var fresh = CompletedTask(familyId, owner.Id, teenId, "Fresh chore");
            // Completed 40 days ago but edited today: must not count as recent.
            var old = CompletedTask(familyId, owner.Id, teenId, "Old chore");
            db.Tasks.AddRange(fresh, old);

            // Approved, then moved on to execution: still an approval.
            var approved = Request.Create(familyId, teenId, RequestTypeCode.General, "Movie night");
            approved.Submit(teenId);
            approved.Approve(owner.Id);
            approved.MarkExecutable();
            var denied = Request.Create(familyId, teenId, RequestTypeCode.General, "Late curfew");
            denied.Submit(teenId);
            denied.Deny(owner.Id, "School night");
            var waiting = Request.Create(familyId, teenId, RequestTypeCode.General, "New shoes");
            waiting.Submit(teenId);
            db.Requests.AddRange(approved, denied, waiting);

            // Bought 10 days ago, touched today: second-newest bucket, not "last 7 days".
            var bought = ProcurementItem.Create(familyId, "Milk", owner.Id);
            bought.MarkPurchased(3.50m);
            var queued = ProcurementItem.Create(familyId, "Eggs", owner.Id);
            db.ProcurementItems.AddRange(bought, queued);

            // Another household's completion must never show up.
            var otherOwnerMember = await MemberAsync(db, otherOwner);
            db.Tasks.Add(CompletedTask(otherOwnerMember.FamilyId, otherOwnerMember.Id, otherTeenId, "Other chore"));
            await db.SaveChangesAsync();

            db.Entry(old).Property(t => t.CompletedAtUtc).CurrentValue = now.AddDays(-40);
            old.UpdateDetails(title: "Old chore (renamed)");
            db.Entry(bought).Property(i => i.PurchasedAtUtc).CurrentValue = now.AddDays(-10);
            bought.SetPlannedAmount("1 gallon");
            await db.SaveChangesAsync();
        }

        using var client = _factory.CreateAuthenticatedClient(ownerIdentity);
        using var response = await client.GetAsync("/api/outcomes");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = json.RootElement;

        Assert.Equal(1, root.GetProperty("tasksCompletedLast7Days").GetInt32());
        Assert.Equal(1, root.GetProperty("tasksCompletedLast30Days").GetInt32());
        Assert.Equal(1, root.GetProperty("requestsApprovedLast7Days").GetInt32());
        Assert.Equal(1, root.GetProperty("requestsDeniedLast7Days").GetInt32());
        Assert.Equal(50.0, root.GetProperty("approvalRateLast7Days").GetDouble());
        Assert.Equal(1, root.GetProperty("pendingRequests").GetInt32());
        Assert.Equal(0, root.GetProperty("shoppingItemsPurchasedLast7Days").GetInt32());
        Assert.Equal(1, root.GetProperty("queuedShoppingItems").GetInt32());

        var weeklyTasks = root.GetProperty("weeklyTasksCompleted").EnumerateArray().Select(x => x.GetInt32()).ToArray();
        // The task completed 40 days ago sits in the week 35–42 days back.
        Assert.Equal(new[] { 0, 0, 1, 0, 0, 0, 0, 1 }, weeklyTasks);
        var weeklyShop = root.GetProperty("weeklyShoppingPurchased").EnumerateArray().Select(x => x.GetInt32()).ToArray();
        Assert.Equal(new[] { 0, 0, 0, 0, 0, 0, 1, 0 }, weeklyShop);
        var weekStarts = root.GetProperty("weekStartsUtc").EnumerateArray().Select(x => x.GetDateTime()).ToArray();
        Assert.Equal(8, weekStarts.Length);
        Assert.InRange(weekStarts[^1], now.AddDays(-7).AddMinutes(-5), now.AddDays(-7).AddMinutes(5));
    }

    [Fact]
    public async Task Teens_cannot_read_household_outcomes()
    {
        const string ownerIdentity = "outcomes-auth-owner";
        const string teenIdentity = "outcomes-auth-teen";
        await CreateFamilyAsync(ownerIdentity, "Outcomes auth household");
        await _factory.CreateFamilyMemberAsync(ownerIdentity, teenIdentity, "outcomes-auth-teen@integration.test", "Teen");

        using var teen = _factory.CreateAuthenticatedClient(teenIdentity);
        using var response = await teen.GetAsync("/api/outcomes");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    private static async Task<FamilyOS.Domain.Family.FamilyMember> MemberAsync(FamilyOsDbContext db, string identity)
    {
        var user = await db.Users.SingleAsync(u => u.ExternalIdentityId == identity);
        return await db.FamilyMembers.IgnoreQueryFilters().SingleAsync(m => m.UserId == user.Id);
    }

    private static TaskItem CompletedTask(Guid familyId, Guid ownerId, Guid assigneeId, string title)
    {
        var task = TaskItem.Create(familyId, title, ownerId);
        task.Assign(assigneeId, ownerId);
        task.Accept(assigneeId);
        task.Complete(assigneeId);
        return task;
    }
}
