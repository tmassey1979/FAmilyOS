using FamilyOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FamilyOS.Api.Tests.Integration;

public sealed partial class TenantIsolationIntegrationTests
{
    [Fact]
    public async Task Idempotency_retention_purges_only_records_past_the_replay_horizon_in_batches()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FamilyOsDbContext>();
        var userId = Guid.NewGuid();
        var now = DateTime.UtcNow;
        var retention = OfflineIdempotencyRetention.RetentionPeriod;

        var expiredCount = OfflineIdempotencyRetention.DeleteBatchSize + 5;
        for (var i = 0; i < expiredCount; i++)
            await InsertRecordAsync(db, userId, $"expired-{i}", now - retention - TimeSpan.FromMinutes(i + 1));
        // Still inside the window: the client can still replay these, so they must stay.
        await InsertRecordAsync(db, userId, "client-horizon-edge", now - OfflineIdempotencyRetention.ClientReplayHorizon - TimeSpan.FromHours(1));
        await InsertRecordAsync(db, userId, "just-inside", now - retention + TimeSpan.FromMinutes(5));
        await InsertRecordAsync(db, userId, "fresh", now);

        var deleted = await OfflineIdempotencyRetention.PurgeExpiredAsync(db, now);

        Assert.True(deleted >= expiredCount);
        var remainingKeys = await db.Database
            .SqlQuery<string>($"""SELECT "IdempotencyKey" AS "Value" FROM familyos."OfflineIdempotencyRecords" WHERE "UserId" = {userId}""")
            .ToListAsync();
        Assert.Equal(["client-horizon-edge", "fresh", "just-inside"], remainingKeys.Order());

        Assert.Equal(0, await OfflineIdempotencyRetention.PurgeExpiredAsync(db, now));
    }

    private static Task InsertRecordAsync(FamilyOsDbContext db, Guid userId, string key, DateTime createdAtUtc)
        => db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO familyos."OfflineIdempotencyRecords"
                ("Id", "UserId", "FamilyId", "MemberId", "HttpMethod", "RequestPath", "IdempotencyKey",
                 "RequestHash", "ResponseStatusCode", "ResponseContentType", "ResponseBody", "CreatedAtUtc")
            VALUES ({Guid.NewGuid()}, {userId}, {Guid.Empty}, {Guid.Empty}, 'PUT', '/api/me/quiet-hours', {key},
                    {new byte[] { 1 }}, 200, 'application/json', {"{}"}, {DateTime.SpecifyKind(createdAtUtc, DateTimeKind.Utc)});
            """);
}
