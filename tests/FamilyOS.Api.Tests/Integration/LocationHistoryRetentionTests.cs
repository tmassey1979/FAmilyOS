using FamilyOS.Domain.Location;
using FamilyOS.Infrastructure.Location;
using FamilyOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Net.Http.Json;

namespace FamilyOS.Api.Tests.Integration;

public sealed class LocationHistoryRetentionTests : IClassFixture<FamilyOsApiFactory>
{
    private readonly FamilyOsApiFactory _factory;

    public LocationHistoryRetentionTests(FamilyOsApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Retention_cleanup_deletes_expired_points_in_batches_and_preserves_the_30_day_boundary()
    {
        using var owner = _factory.CreateAuthenticatedClient("location-retention-owner");
        using var createFamily = await owner.PostAsJsonAsync("/api/family", new
        {
            name = "Location Retention Household",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Location Owner"
        });
        Assert.Equal(HttpStatusCode.OK, createFamily.StatusCode);

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FamilyOsDbContext>();
        var retentionIndex = await db.Database.SqlQueryRaw<string>(
                "SELECT indexname AS \"Value\" FROM pg_indexes " +
                "WHERE schemaname = 'familyos' " +
                "AND tablename = 'MemberLocationHistory' " +
                "AND indexname = 'IX_MemberLocationHistory_RecordedAtUtc_Id'")
            .SingleOrDefaultAsync();
        Assert.Equal("IX_MemberLocationHistory_RecordedAtUtc_Id", retentionIndex);

        var user = await db.Users.SingleAsync(x => x.ExternalIdentityId == "location-retention-owner");
        var member = await db.FamilyMembers.SingleAsync(x => x.UserId == user.Id);
        var familyId = user.FamilyId!.Value;
        var now = new DateTime(DateTime.UtcNow.Ticks / 10 * 10, DateTimeKind.Utc);

        db.MemberLocationHistory.AddRange(
            new MemberLocationHistory
            {
                FamilyId = familyId,
                MemberId = member.Id,
                Latitude = 40,
                Longitude = -89,
                AccuracyMeters = 5,
                RecordedAtUtc = now.AddDays(-31)
            },
            new MemberLocationHistory
            {
                FamilyId = familyId,
                MemberId = member.Id,
                Latitude = 40.1,
                Longitude = -89.1,
                AccuracyMeters = 5,
                RecordedAtUtc = now.AddDays(-30).AddSeconds(-1)
            },
            new MemberLocationHistory
            {
                FamilyId = familyId,
                MemberId = member.Id,
                Latitude = 40.2,
                Longitude = -89.2,
                AccuracyMeters = 5,
                RecordedAtUtc = now.AddDays(-30)
            });

        // More than one delete batch proves the worker never issues one unbounded DELETE.
        db.MemberLocationHistory.AddRange(Enumerable.Range(0, 1001).Select(index =>
            new MemberLocationHistory
            {
                FamilyId = familyId,
                MemberId = member.Id,
                Latitude = 40.3,
                Longitude = -89.3,
                AccuracyMeters = 5,
                RecordedAtUtc = now.AddDays(-31).AddSeconds(-index - 1)
            }));

        await db.SaveChangesAsync();

        var deleted = await LocationHistoryRetentionWorker.PurgeExpiredAsync(db, now);
        var remaining = await db.MemberLocationHistory
            .Where(x => x.FamilyId == familyId && x.MemberId == member.Id)
            .ToListAsync();

        Assert.Equal(1003, deleted);
        var retained = Assert.Single(remaining);
        Assert.Equal(now.AddDays(-30), retained.RecordedAtUtc);
    }
}
