using FamilyOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FamilyOS.Infrastructure.Seed;

/// <summary>
/// Keeps calendar persistence compatible with installations created before
/// external calendar metadata was added to native calendar events.
/// </summary>
public static class EnsureCalendarSchema
{
    public static async Task RunAsync(
        FamilyOsDbContext db,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(logger);

        await db.Database.ExecuteSqlRawAsync(
            """
            ALTER TABLE familyos."CalendarEvents"
                ADD COLUMN IF NOT EXISTS "ExternalCalendarId" character varying(256) NULL;
            """,
            cancellationToken);

        logger.LogInformation("Calendar schema ensured (ExternalCalendarId)");
    }
}
