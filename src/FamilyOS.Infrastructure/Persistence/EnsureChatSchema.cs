using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FamilyOS.Infrastructure.Persistence;

/// <summary>
/// Ensures chat tables exist for databases created before chat was added to the
/// initial EF migration. Statements are idempotent so startup is safe to repeat.
/// </summary>
public static class EnsureChatSchema
{
    public static async Task RunAsync(
        FamilyOsDbContext db,
        ILogger logger,
        CancellationToken ct = default)
    {
        await db.Database.ExecuteSqlRawAsync(
            """CREATE SCHEMA IF NOT EXISTS familyos;""", ct);

        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE IF NOT EXISTS familyos."ChatChannels" (
                "Id" uuid NOT NULL,
                "FamilyId" uuid NOT NULL,
                "Name" character varying(120) NOT NULL,
                "Kind" character varying(20) NOT NULL,
                "IsActive" boolean NOT NULL DEFAULT TRUE,
                "CreatedAtUtc" timestamp with time zone NOT NULL,
                "UpdatedAtUtc" timestamp with time zone NULL,
                "IsDeleted" boolean NOT NULL DEFAULT FALSE,
                CONSTRAINT "PK_ChatChannels" PRIMARY KEY ("Id")
            );
            """, ct);

        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE IF NOT EXISTS familyos."ChatMessages" (
                "Id" uuid NOT NULL,
                "FamilyId" uuid NOT NULL,
                "ChannelId" uuid NOT NULL,
                "SenderMemberId" uuid NOT NULL,
                "Body" character varying(4000) NOT NULL,
                "SentAtUtc" timestamp with time zone NOT NULL,
                "CreatedAtUtc" timestamp with time zone NOT NULL,
                "UpdatedAtUtc" timestamp with time zone NULL,
                "IsDeleted" boolean NOT NULL DEFAULT FALSE,
                CONSTRAINT "PK_ChatMessages" PRIMARY KEY ("Id")
            );
            """, ct);

        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE INDEX IF NOT EXISTS "IX_ChatChannels_FamilyId_Kind"
                ON familyos."ChatChannels" ("FamilyId", "Kind");
            CREATE INDEX IF NOT EXISTS "IX_ChatMessages_ChannelId_SentAtUtc"
                ON familyos."ChatMessages" ("ChannelId", "SentAtUtc");
            CREATE INDEX IF NOT EXISTS "IX_ChatMessages_FamilyId"
                ON familyos."ChatMessages" ("FamilyId");
            """, ct);

        // Idempotent sends: a retried POST with the same client id returns the original message.
        await db.Database.ExecuteSqlRawAsync(
            """
            ALTER TABLE familyos."ChatMessages" ADD COLUMN IF NOT EXISTS "ClientMessageId" uuid NULL;
            CREATE UNIQUE INDEX IF NOT EXISTS "UX_ChatMessages_Sender_ClientMessageId"
                ON familyos."ChatMessages" ("SenderMemberId", "ClientMessageId")
                WHERE "ClientMessageId" IS NOT NULL;
            """, ct);

        logger.LogInformation("Chat schema ensured.");
    }
}
