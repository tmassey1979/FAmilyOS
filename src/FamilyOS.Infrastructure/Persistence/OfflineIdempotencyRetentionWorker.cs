using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace FamilyOS.Infrastructure.Persistence;

/// <summary>
/// Bounds the offline idempotency ledger. Each record can hold a mutation response of up
/// to 1 MiB, so records are kept only as long as a client may still replay automatically.
/// </summary>
public static class OfflineIdempotencyRetention
{
    /// <summary>The MAUI client stops automatic replay after 7 days (OfflineReplayHorizon).</summary>
    public static readonly TimeSpan ClientReplayHorizon = TimeSpan.FromDays(7);

    /// <summary>
    /// Server retention exceeds the client horizon by a safety margin for clock skew, so a
    /// replay the client still sends is always recognized as a duplicate.
    /// </summary>
    public static readonly TimeSpan RetentionPeriod = ClientReplayHorizon + TimeSpan.FromDays(1);

    public const int DeleteBatchSize = 500;

    /// <summary>Deletes expired records in bounded batches. Returns the number deleted.</summary>
    public static async Task<int> PurgeExpiredAsync(
        FamilyOsDbContext db,
        DateTime utcNow,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(db);
        var cutoffUtc = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc) - RetentionPeriod;
        var total = 0;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            // One short transaction per batch keeps locks and WAL bursts small.
            var deleted = await db.Database.ExecuteSqlInterpolatedAsync(
                $"""
                DELETE FROM familyos."OfflineIdempotencyRecords"
                WHERE "Id" IN (
                    SELECT "Id" FROM familyos."OfflineIdempotencyRecords"
                    WHERE "CreatedAtUtc" < {cutoffUtc}
                    ORDER BY "CreatedAtUtc"
                    LIMIT {DeleteBatchSize});
                """, cancellationToken);
            total += deleted;
            if (deleted < DeleteBatchSize)
                return total;
        }
    }
}

/// <summary>Runs <see cref="OfflineIdempotencyRetention.PurgeExpiredAsync"/> after startup and hourly.</summary>
public sealed class OfflineIdempotencyRetentionWorker : BackgroundService
{
    private static readonly TimeSpan CleanupInterval = TimeSpan.FromHours(1);
    private static readonly TimeSpan FailureRetryDelay = TimeSpan.FromMinutes(5);
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<OfflineIdempotencyRetentionWorker> _logger;

    public OfflineIdempotencyRetentionWorker(
        IServiceScopeFactory scopeFactory,
        ILogger<OfflineIdempotencyRetentionWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!await DelayAsync(TimeSpan.FromSeconds(45), stoppingToken))
            return;

        while (!stoppingToken.IsCancellationRequested)
        {
            var delay = CleanupInterval;
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<FamilyOsDbContext>();
                var deleted = await OfflineIdempotencyRetention.PurgeExpiredAsync(db, DateTime.UtcNow, stoppingToken);
                if (deleted > 0)
                    _logger.LogInformation("Expired offline idempotency records purged. Count={DeletedCount}", deleted);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                // Retry sooner after a failure; the next run resumes where this one stopped.
                _logger.LogError(ex, "Offline idempotency retention cleanup failed");
                delay = FailureRetryDelay;
            }

            if (!await DelayAsync(delay, stoppingToken))
                return;
        }
    }

    private static async Task<bool> DelayAsync(TimeSpan delay, CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(delay, stoppingToken);
            return true;
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            return false;
        }
    }
}
