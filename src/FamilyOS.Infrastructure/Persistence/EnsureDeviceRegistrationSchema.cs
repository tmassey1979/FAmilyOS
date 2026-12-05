using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FamilyOS.Infrastructure.Persistence;

/// <summary>
/// Adds the device-registration table for databases whose original migration
/// predates push-device registration. Safe to execute on every API startup.
/// </summary>
public static class EnsureDeviceRegistrationSchema
{
    public static async Task RunAsync(
        FamilyOsDbContext db,
        ILogger logger,
        CancellationToken ct = default)
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE IF NOT EXISTS familyos."DeviceRegistrations" (
                "Id" uuid NOT NULL,
                "FamilyId" uuid NOT NULL,
                "MemberId" uuid NOT NULL,
                "Token" character varying(512) NOT NULL,
                "Platform" character varying(40) NOT NULL,
                "DeviceName" character varying(120) NULL,
                "LastSeenAtUtc" timestamp with time zone NOT NULL,
                "IsActive" boolean NOT NULL DEFAULT TRUE,
                "CreatedAtUtc" timestamp with time zone NOT NULL,
                "UpdatedAtUtc" timestamp with time zone NULL,
                "IsDeleted" boolean NOT NULL DEFAULT FALSE,
                CONSTRAINT "PK_DeviceRegistrations" PRIMARY KEY ("Id")
            );
            """, ct);

        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_DeviceRegistrations_Token"
                ON familyos."DeviceRegistrations" ("Token");
            CREATE INDEX IF NOT EXISTS "IX_DeviceRegistrations_MemberId_IsActive"
                ON familyos."DeviceRegistrations" ("MemberId", "IsActive");
            """, ct);

        logger.LogInformation("Device registration schema ensured.");
    }
}
