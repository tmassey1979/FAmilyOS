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
                ADD COLUMN IF NOT EXISTS "ExternalProvider" character varying(40) NULL;
            ALTER TABLE familyos."CalendarEvents"
                ADD COLUMN IF NOT EXISTS "ExternalEventId" character varying(256) NULL;
            ALTER TABLE familyos."CalendarEvents"
                ADD COLUMN IF NOT EXISTS "ExternalCalendarId" character varying(256) NULL;
            CREATE INDEX IF NOT EXISTS "IX_CalendarEvents_FamilyId_ExternalProvider_ExternalEventId"
                ON familyos."CalendarEvents" ("FamilyId", "ExternalProvider", "ExternalEventId");
            """,
            cancellationToken);

        logger.LogInformation("Calendar schema ensured (external provider metadata)");
    }
}
