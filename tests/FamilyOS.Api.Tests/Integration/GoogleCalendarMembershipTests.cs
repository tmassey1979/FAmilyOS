using FamilyOS.Application.Calendar;
using FamilyOS.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace FamilyOS.Api.Tests.Integration;

public sealed class GoogleCalendarMembershipTests : IClassFixture<FamilyOsApiFactory>
{
    private readonly FamilyOsApiFactory _factory;

    public GoogleCalendarMembershipTests(FamilyOsApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Calendar_connection_membership_guard_rejects_deactivated_members()
    {
        const string ownerIdentity = "google-calendar-membership-owner";
        const string memberIdentity = "google-calendar-membership-member";
        using var owner = _factory.CreateAuthenticatedClient(ownerIdentity);

        var createFamily = await owner.PostAsJsonAsync("/api/family", new
        {
            name = "Google Calendar Membership",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Owner"
        });
        Assert.Equal(HttpStatusCode.OK, createFamily.StatusCode);
        using var familyJson = JsonDocument.Parse(await createFamily.Content.ReadAsStringAsync());
        var familyId = familyJson.RootElement.GetProperty("id").GetGuid();

        var memberId = await _factory.CreateFamilyMemberAsync(
            ownerIdentity, memberIdentity, "google-member@integration.test", "Calendar Member");

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<FamilyOsDbContext>();
            Assert.True(await GoogleCalendarSync.HasActiveMembershipAsync(
                db, familyId, memberId, CancellationToken.None));
        }

        var deactivated = await owner.PostAsync(
            $"/api/family/members/{memberId:D}/deactivate", content: null);
        Assert.Equal(HttpStatusCode.OK, deactivated.StatusCode);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<FamilyOsDbContext>();
            Assert.False(await GoogleCalendarSync.HasActiveMembershipAsync(
                db, familyId, memberId, CancellationToken.None));
        }
    }
}
