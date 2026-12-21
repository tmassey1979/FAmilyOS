using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FamilyOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FamilyOS.Api.Tests.Integration;

public sealed partial class TenantIsolationIntegrationTests
{
    [Fact]
    public async Task Recurring_routine_can_be_edited_paused_and_resumed_by_adults_only()
    {
        const string ownerIdentity = "recurrence-lifecycle-owner";
        const string teenIdentity = "recurrence-lifecycle-teen";
        const string outsiderIdentity = "recurrence-lifecycle-outsider";
        using var owner = _factory.CreateAuthenticatedClient(ownerIdentity);
        using var teen = _factory.CreateAuthenticatedClient(teenIdentity);
        using var outsider = _factory.CreateAuthenticatedClient(outsiderIdentity);
        foreach (var (client, name) in new[] { (owner, "Lifecycle Household"), (outsider, "Outsider Household") })
        {
            Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/family", new
            {
                name,
                timeZone = "America/Chicago",
                currency = "USD",
                ownerDisplayName = "Owner"
            })).StatusCode);
        }
        var teenId = await _factory.CreateFamilyMemberAsync(ownerIdentity, teenIdentity, "lifecycle-teen@integration.test", "Teen");

        var created = await owner.PostAsJsonAsync("/api/tasks/recurrences", new
        {
            title = "Take out recycling",
            frequency = "Weekly",
            interval = 1,
            dayOfWeek = "Monday",
            generateFirstInstance = true
        });
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var recurrenceId = (await ReadJsonAsync(created)).GetProperty("id").GetGuid();

        // Edit schedule, name, time and assignee.
        var updated = await owner.PutAsJsonAsync($"/api/tasks/recurrences/{recurrenceId:D}", new
        {
            title = "Recycling night",
            frequency = "Monthly",
            dayOfMonth = 31,
            preferredTime = "19:30",
            defaultAssigneeMemberId = teenId
        });
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        var dto = await ReadJsonAsync(updated);
        Assert.Equal("Recycling night", dto.GetProperty("title").GetString());
        Assert.Equal(31, dto.GetProperty("dayOfMonth").GetInt32());
        Assert.Equal(JsonValueKind.Null, dto.GetProperty("dayOfWeek").ValueKind);
        Assert.Equal(teenId, dto.GetProperty("defaultAssigneeMemberId").GetGuid());
        var next = dto.GetProperty("nextOccurrenceUtc").GetDateTime();
        Assert.True(next.Date >= DateTime.UtcNow.Date);
        Assert.Equal(DateTime.DaysInMonth(next.Year, next.Month), next.Day);

        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PutAsJsonAsync($"/api/tasks/recurrences/{recurrenceId:D}", new { dayOfMonth = 40 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PutAsJsonAsync($"/api/tasks/recurrences/{recurrenceId:D}", new { title = " " })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.PutAsJsonAsync($"/api/tasks/recurrences/{recurrenceId:D}", new { defaultAssigneeMemberId = Guid.NewGuid() })).StatusCode);

        // Only adults/owners of the same household can change the series.
        Assert.Equal(HttpStatusCode.Forbidden, (await teen.PutAsJsonAsync($"/api/tasks/recurrences/{recurrenceId:D}", new { title = "Mine now" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await teen.PostAsync($"/api/tasks/recurrences/{recurrenceId:D}/resume", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.PutAsJsonAsync($"/api/tasks/recurrences/{recurrenceId:D}", new { title = "Hijack" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.PostAsync($"/api/tasks/recurrences/{recurrenceId:D}/resume", null)).StatusCode);

        // Pause, finish the open occurrence while paused: no new occurrence is created.
        Assert.Equal(HttpStatusCode.OK, (await owner.PostAsync($"/api/tasks/recurrences/{recurrenceId:D}/deactivate", null)).StatusCode);
        var openTaskId = await SingleOpenOccurrenceAsync(recurrenceId);
        var cancelled = await owner.PostAsync($"/api/tasks/{openTaskId:D}/cancel", null);
        Assert.True(cancelled.StatusCode == HttpStatusCode.OK, await cancelled.Content.ReadAsStringAsync());
        Assert.Null(await FindOpenOccurrenceAsync(recurrenceId));

        // Resume creates the next occurrence so the routine does not stay idle.
        var resumed = await owner.PostAsync($"/api/tasks/recurrences/{recurrenceId:D}/resume", null);
        Assert.Equal(HttpStatusCode.OK, resumed.StatusCode);
        Assert.True((await ReadJsonAsync(resumed)).GetProperty("isActive").GetBoolean());
        var resumedTaskId = await SingleOpenOccurrenceAsync(recurrenceId);
        Assert.NotEqual(openTaskId, resumedTaskId);

        // Resuming again is a no-op and does not duplicate the open occurrence.
        Assert.Equal(HttpStatusCode.OK, (await owner.PostAsync($"/api/tasks/recurrences/{recurrenceId:D}/resume", null)).StatusCode);
        Assert.Equal(resumedTaskId, await SingleOpenOccurrenceAsync(recurrenceId));

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FamilyOsDbContext>();
        var resumedTask = await db.Tasks.SingleAsync(t => t.Id == resumedTaskId);
        Assert.Equal("Recycling night", resumedTask.Title);
        Assert.Equal(teenId, resumedTask.AssigneeMemberId);
        Assert.Equal(new TimeSpan(19, 30, 0), resumedTask.DueDate!.Value.TimeOfDay);
    }

    private static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }

    private async Task<Guid?> FindOpenOccurrenceAsync(Guid recurrenceId)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FamilyOsDbContext>();
        var open = await db.Tasks
            .Where(t => t.RecurrenceDefinitionId == recurrenceId
                && t.Status != FamilyOS.Domain.Common.FamilyTaskStatus.Completed
                && t.Status != FamilyOS.Domain.Common.FamilyTaskStatus.Cancelled
                && t.Status != FamilyOS.Domain.Common.FamilyTaskStatus.Skipped)
            .Select(t => t.Id)
            .ToListAsync();
        Assert.True(open.Count <= 1, $"Expected at most one open occurrence, found {open.Count}.");
        return open.Count == 0 ? null : open[0];
    }

    private async Task<Guid> SingleOpenOccurrenceAsync(Guid recurrenceId)
        => await FindOpenOccurrenceAsync(recurrenceId) ?? throw new Xunit.Sdk.XunitException("No open occurrence.");
}
