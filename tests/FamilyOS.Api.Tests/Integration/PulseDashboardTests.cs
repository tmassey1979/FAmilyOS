using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FamilyOS.Domain.Procurement;
using FamilyOS.Domain.Tasks;
using FamilyOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FamilyOS.Api.Tests.Integration;

/// <summary>Family Pulse counts come from real data, per role, on the household's own day (#33).</summary>
public sealed class PulseDashboardTests : IClassFixture<FamilyOsApiFactory>
{
    private readonly FamilyOsApiFactory _factory;

    public PulseDashboardTests(FamilyOsApiFactory factory) => _factory = factory;

    private async Task<(Guid FamilyId, Guid OwnerMemberId, Guid TeenId)> CreateHouseholdAsync(string prefix, string timeZone)
    {
        using var owner = _factory.CreateAuthenticatedClient($"{prefix}-owner");
        using var response = await owner.PostAsJsonAsync("/api/family", new
        {
            name = $"{prefix} household",
            timeZone,
            currency = "USD",
            ownerDisplayName = "Owner"
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var teenId = await _factory.CreateFamilyMemberAsync(
            $"{prefix}-owner", $"{prefix}-teen", $"{prefix}-teen@integration.test", "Teen");

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FamilyOsDbContext>();
        var ownerUser = await db.Users.SingleAsync(u => u.ExternalIdentityId == $"{prefix}-owner");
        var ownerMember = await db.FamilyMembers.IgnoreQueryFilters()
            .SingleAsync(m => m.UserId == ownerUser.Id);
        return (ownerMember.FamilyId, ownerMember.Id, teenId);
    }

    private async Task AddAssignedTaskAsync(Guid familyId, Guid ownerId, Guid assigneeId, string title, DateTime dueUtc)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FamilyOsDbContext>();
        var task = TaskItem.Create(familyId, title, ownerId, dueDate: dueUtc);
        task.Assign(assigneeId, ownerId);
        db.Tasks.Add(task);
        await db.SaveChangesAsync();
    }

    private async Task<JsonElement> PulseAsync(string identity)
    {
        using var client = _factory.CreateAuthenticatedClient(identity);
        using var response = await client.GetAsync("/api/pulse");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).Clone();
    }

    private static (DateTime StartUtc, DateTime EndUtc) LocalToday(string zoneId)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(zoneId);
        var localNow = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, zone);
        var midnight = localNow.Date;
        return (TimeZoneInfo.ConvertTimeToUtc(midnight, zone), TimeZoneInfo.ConvertTimeToUtc(midnight.AddDays(1), zone));
    }

    [Theory]
    [InlineData("Pacific/Kiritimati")] // UTC+14: its day mostly differs from the UTC day
    [InlineData("Pacific/Pago_Pago")]  // UTC-11
    public async Task Due_today_counts_the_households_local_day(string zone)
    {
        var prefix = $"pulse-day-{zone.Split('/')[1].ToLowerInvariant()}";
        var (familyId, ownerId, teenId) = await CreateHouseholdAsync(prefix, zone);
        var (start, end) = LocalToday(zone);

        await AddAssignedTaskAsync(familyId, ownerId, teenId, "First thing today", start.AddMinutes(1));
        await AddAssignedTaskAsync(familyId, ownerId, teenId, "Last thing today", end.AddMinutes(-1));
        await AddAssignedTaskAsync(familyId, ownerId, teenId, "Yesterday", start.AddMinutes(-1));
        await AddAssignedTaskAsync(familyId, ownerId, teenId, "Tomorrow", end.AddMinutes(1));

        var pulse = await PulseAsync($"{prefix}-teen");

        Assert.Equal(2, pulse.GetProperty("household").GetProperty("tasksDueToday").GetInt32());
    }

    [Fact]
    public async Task Teen_sees_only_their_own_work_and_no_household_approvals_or_shopping()
    {
        const string prefix = "pulse-roles";
        var (familyId, ownerId, teenId) = await CreateHouseholdAsync(prefix, "America/Chicago");
        var (start, _) = LocalToday("America/Chicago");
        await AddAssignedTaskAsync(familyId, ownerId, teenId, "Teen chore", start.AddHours(12));
        await AddAssignedTaskAsync(familyId, ownerId, ownerId, "Owner errand", start.AddHours(12));
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<FamilyOsDbContext>();
            db.ProcurementItems.Add(ProcurementItem.Create(familyId, "Milk", ownerId, preferredStore: "Costco"));
            await db.SaveChangesAsync();
        }

        var teen = await PulseAsync($"{prefix}-teen");
        var owner = await PulseAsync($"{prefix}-owner");

        Assert.Equal(1, teen.GetProperty("household").GetProperty("tasksDueToday").GetInt32());
        Assert.Equal(1, teen.GetProperty("household").GetProperty("tasksNeedingAcceptance").GetInt32());
        Assert.Equal(0, teen.GetProperty("household").GetProperty("requestsAwaitingApproval").GetInt32());
        Assert.Equal(JsonValueKind.Null, teen.GetProperty("procurement").ValueKind);
        Assert.DoesNotContain(teen.GetProperty("comingUp").EnumerateArray(),
            item => item.GetProperty("title").GetString() == "Owner errand");

        Assert.Equal(2, owner.GetProperty("household").GetProperty("tasksDueToday").GetInt32());
        Assert.Equal("Costco", owner.GetProperty("procurement").GetProperty("primaryStore").GetString());
    }

    [Fact]
    public async Task Primary_store_is_null_when_no_open_item_names_one()
    {
        const string prefix = "pulse-store";
        var (familyId, ownerId, _) = await CreateHouseholdAsync(prefix, "America/Chicago");
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<FamilyOsDbContext>();
            db.ProcurementItems.Add(ProcurementItem.Create(familyId, "Bread", ownerId));
            await db.SaveChangesAsync();
        }

        var owner = await PulseAsync($"{prefix}-owner");

        var procurement = owner.GetProperty("procurement");
        Assert.Equal(1, procurement.GetProperty("approvedItems").GetInt32());
        Assert.Equal(JsonValueKind.Null, procurement.GetProperty("primaryStore").ValueKind);
    }

    [Fact]
    public async Task New_household_pulse_is_empty_not_placeholder()
    {
        const string prefix = "pulse-empty";
        await CreateHouseholdAsync(prefix, "America/Chicago");

        var owner = await PulseAsync($"{prefix}-owner");

        Assert.Equal(JsonValueKind.Null, owner.GetProperty("nextAction").ValueKind);
        Assert.Empty(owner.GetProperty("needsAttention").EnumerateArray());
        Assert.Empty(owner.GetProperty("comingUp").EnumerateArray());
        Assert.Equal(JsonValueKind.Null, owner.GetProperty("procurement").ValueKind);
        var household = owner.GetProperty("household");
        Assert.Equal(0, household.GetProperty("tasksDueToday").GetInt32());
        Assert.Equal(0, household.GetProperty("requestsAwaitingApproval").GetInt32());
    }
}
