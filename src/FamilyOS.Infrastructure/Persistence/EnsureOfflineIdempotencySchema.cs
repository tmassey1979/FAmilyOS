using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FamilyOS.Infrastructure.Persistence;

/// <summary>Creates the durable server-side idempotency ledger used by offline mutation replay.</summary>
public static class EnsureOfflineIdempotencySchema
{
    public static async Task RunAsync(
        FamilyOsDbContext db,
        ILogger logger,
        CancellationToken ct = default)
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE IF NOT EXISTS familyos."OfflineIdempotencyRecords" (
                "Id" uuid NOT NULL,
                "UserId" uuid NOT NULL,
                "FamilyId" uuid NOT NULL,
                "MemberId" uuid NOT NULL,
                "HttpMethod" character varying(10) NOT NULL,
                "RequestPath" character varying(1024) NOT NULL,
                "IdempotencyKey" character varying(128) NOT NULL,
                "RequestHash" bytea NOT NULL,
                "ResponseStatusCode" integer NOT NULL,
                "ResponseContentType" character varying(256) NOT NULL DEFAULT '',
                "ResponseBody" text NOT NULL DEFAULT '',
                "CreatedAtUtc" timestamp with time zone NOT NULL,
                CONSTRAINT "PK_OfflineIdempotencyRecords" PRIMARY KEY ("Id")
            );
            """, ct);

        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_OfflineIdempotencyRecords_Scope_Key"
            ON familyos."OfflineIdempotencyRecords"
                ("UserId", "FamilyId", "MemberId", "HttpMethod", "RequestPath", "IdempotencyKey");
            """, ct);

        // Supports bounded retention purges by age.
        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE INDEX IF NOT EXISTS "IX_OfflineIdempotencyRecords_CreatedAtUtc"
            ON familyos."OfflineIdempotencyRecords" ("CreatedAtUtc");
            """, ct);

        logger.LogInformation("Offline idempotency schema ensured.");
    }
}
