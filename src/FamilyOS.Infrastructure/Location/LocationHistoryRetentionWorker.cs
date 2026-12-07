using FamilyOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace FamilyOS.Infrastructure.Location;

/// <summary>
/// Enforces the location-history retention boundary even when a member stops uploading
/// or nobody opens the history screen. Runs immediately at startup and hourly thereafter.
/// </summary>
public sealed class LocationHistoryRetentionWorker : BackgroundService
{
    private static readonly TimeSpan CleanupInterval = TimeSpan.FromHours(1);
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<LocationHistoryRetentionWorker> _logger;

    public LocationHistoryRetentionWorker(
        IServiceScopeFactory scopeFactory,
        ILogger<LocationHistoryRetentionWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<FamilyOsDbContext>();
                var deleted = await PurgeExpiredAsync(db, DateTime.UtcNow, stoppingToken);
                if (deleted > 0)
                    _logger.LogInformation("Expired location history points purged. Count={DeletedCount}", deleted);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Location history retention cleanup failed");
            }

            try
            {
                await Task.Delay(CleanupInterval, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }

    public static Task<int> PurgeExpiredAsync(
        FamilyOsDbContext db,
        DateTime utcNow,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(db);
        var cutoffUtc = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc).AddDays(-30);
        return db.MemberLocationHistory
            .Where(point => point.RecordedAtUtc < cutoffUtc)
            .ExecuteDeleteAsync(cancellationToken);
    }
}
