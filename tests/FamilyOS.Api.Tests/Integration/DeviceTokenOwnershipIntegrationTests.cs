using System.Net;
using System.Net.Http.Json;
using FamilyOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FamilyOS.Api.Tests.Integration;

public sealed partial class TenantIsolationIntegrationTests
{
    [Fact]
    public async Task Registering_existing_device_token_reassigns_it_to_the_current_household_member()
    {
        using var firstOwner = _factory.CreateAuthenticatedClient("device-token-owner-one");
        using var secondOwner = _factory.CreateAuthenticatedClient("device-token-owner-two");

        var firstFamily = await firstOwner.PostAsJsonAsync("/api/family", new
        {
            name = "First Device Household",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "First Owner"
        });
        Assert.Equal(HttpStatusCode.OK, firstFamily.StatusCode);

        var secondFamily = await secondOwner.PostAsJsonAsync("/api/family", new
        {
            name = "Second Device Household",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Second Owner"
        });
        Assert.Equal(HttpStatusCode.OK, secondFamily.StatusCode);

        const string token = "shared-installation-fcm-token";
        var firstRegistration = await firstOwner.PutAsJsonAsync("/api/notifications/devices", new
        {
            token,
            platform = "android",
            deviceName = "Shared Android"
        });
        Assert.Equal(HttpStatusCode.NoContent, firstRegistration.StatusCode);

        Guid originalFamilyId;
        Guid originalMemberId;
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<FamilyOsDbContext>();
            var registration = await db.DeviceRegistrations.SingleAsync(item => item.Token == token);
            originalFamilyId = registration.FamilyId;
            originalMemberId = registration.MemberId;
        }

        var reassignment = await secondOwner.PutAsJsonAsync("/api/notifications/devices", new
        {
            token,
            platform = "android",
            deviceName = "Shared Android"
        });
        Assert.Equal(HttpStatusCode.NoContent, reassignment.StatusCode);

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<FamilyOsDbContext>();
            var registrations = await db.DeviceRegistrations
                .AsNoTracking()
                .Where(item => item.Token == token)
                .ToListAsync();

            var current = Assert.Single(registrations);
            Assert.NotEqual(originalFamilyId, current.FamilyId);
            Assert.NotEqual(originalMemberId, current.MemberId);
            Assert.True(current.IsActive);
        }
    }
}
