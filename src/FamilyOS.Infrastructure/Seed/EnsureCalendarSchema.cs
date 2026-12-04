using FamilyOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FamilyOS.Infrastructure.Seed;

/// <summary>
/// Repairs calendar schema drift in installations created before external
/// calendar metadata and Google connection persistence were introduced.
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

            CREATE TABLE IF NOT EXISTS familyos."GoogleCalendarConnections"
            (
                "Id" uuid NOT NULL,
                "FamilyId" uuid NOT NULL,
                "MemberId" uuid NOT NULL,
                "GoogleAccountEmail" character varying(320) NOT NULL,
                "AccessToken" character varying(4000) NOT NULL,
                "RefreshToken" character varying(4000) NOT NULL,
                "AccessTokenExpiresAtUtc" timestamp with time zone NOT NULL,
                "CalendarId" character varying(256) NOT NULL,
                "SyncToken" character varying(1024) NULL,
                "LastSyncAtUtc" timestamp with time zone NULL,
                "IsActive" boolean NOT NULL,
                "CreatedAtUtc" timestamp with time zone NOT NULL,
                "UpdatedAtUtc" timestamp with time zone NULL,
                "IsDeleted" boolean NOT NULL,
                CONSTRAINT "PK_GoogleCalendarConnections" PRIMARY KEY ("Id")
            );
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_GoogleCalendarConnections_MemberId"
                ON familyos."GoogleCalendarConnections" ("MemberId");
            CREATE INDEX IF NOT EXISTS "IX_GoogleCalendarConnections_FamilyId_IsActive"
                ON familyos."GoogleCalendarConnections" ("FamilyId", "IsActive");
            """,
            cancellationToken);

        logger.LogInformation("Calendar schema ensured (event metadata and Google connections)");
    }
}
