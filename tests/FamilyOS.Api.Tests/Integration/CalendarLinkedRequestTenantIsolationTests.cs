using System.Net;
using System.Net.Http.Json;
using FamilyOS.Domain.Common;
using FamilyOS.Domain.Requests;
using FamilyOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FamilyOS.Api.Tests.Integration;

public sealed partial class TenantIsolationIntegrationTests
{
    [Fact]
    public async Task Calendar_event_cannot_link_to_a_request_from_another_household()
    {
        using var firstOwner = _factory.CreateAuthenticatedClient("calendar-tenant-owner-one");
        using var secondOwner = _factory.CreateAuthenticatedClient("calendar-tenant-owner-two");

        var firstFamilyResponse = await firstOwner.PostAsJsonAsync("/api/family", new
        {
            name = "Calendar Tenant One",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "First Owner"
        });
        Assert.Equal(HttpStatusCode.OK, firstFamilyResponse.StatusCode);
        using var firstFamilyJson = System.Text.Json.JsonDocument.Parse(
            await firstFamilyResponse.Content.ReadAsStringAsync());
        var firstFamilyId = firstFamilyJson.RootElement.GetProperty("id").GetGuid();

        var secondFamilyResponse = await secondOwner.PostAsJsonAsync("/api/family", new
        {
            name = "Calendar Tenant Two",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Second Owner"
        });
        Assert.Equal(HttpStatusCode.OK, secondFamilyResponse.StatusCode);
        using var secondFamilyJson = System.Text.Json.JsonDocument.Parse(
            await secondFamilyResponse.Content.ReadAsStringAsync());
        var secondFamilyId = secondFamilyJson.RootElement.GetProperty("id").GetGuid();

        Guid foreignRequestId;
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<FamilyOsDbContext>();
            var foreignMemberId = await db.FamilyMembers
                .Where(member => member.FamilyId == secondFamilyId && member.IsActive)
                .Select(member => member.Id)
                .SingleAsync();
            var foreignRequest = Request.Create(
                secondFamilyId,
                foreignMemberId,
                RequestTypeCode.General,
                "Private household request");
            db.Requests.Add(foreignRequest);
            await db.SaveChangesAsync();
            foreignRequestId = foreignRequest.Id;
        }

        Guid localRequestId;
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<FamilyOsDbContext>();
            var localMemberId = await db.FamilyMembers
                .Where(member => member.FamilyId == firstFamilyId && member.IsActive)
                .Select(member => member.Id)
                .SingleAsync();
            var localRequest = Request.Create(
                firstFamilyId,
                localMemberId,
                RequestTypeCode.General,
                "Local household request");
            db.Requests.Add(localRequest);
            await db.SaveChangesAsync();
            localRequestId = localRequest.Id;
        }

        var response = await firstOwner.PostAsJsonAsync("/api/calendar", new
        {
            title = "Cross-household calendar link",
            startUtc = DateTime.UtcNow.AddHours(1),
            endUtc = (DateTime?)null,
            allDay = false,
            location = (string?)null,
            description = (string?)null,
            linkedTaskId = (Guid?)null,
            linkedRequestId = foreignRequestId
        });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);

        var validResponse = await firstOwner.PostAsJsonAsync("/api/calendar", new
        {
            title = "Local household calendar link",
            startUtc = DateTime.UtcNow.AddHours(2),
            endUtc = (DateTime?)null,
            allDay = false,
            location = (string?)null,
            description = (string?)null,
            linkedTaskId = (Guid?)null,
            linkedRequestId = localRequestId
        });
        Assert.Equal(HttpStatusCode.OK, validResponse.StatusCode);
        using var validEvent = System.Text.Json.JsonDocument.Parse(
            await validResponse.Content.ReadAsStringAsync());
        Assert.Equal(localRequestId,
            validEvent.RootElement.GetProperty("linkedRequestId").GetGuid());
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<FamilyOsDbContext>();
            Assert.Empty(await db.CalendarEvents
                .Where(item => item.FamilyId == firstFamilyId
                    && item.LinkedRequestId == foreignRequestId)
                .ToListAsync());
        }
    }
}
