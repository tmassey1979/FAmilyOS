using FamilyOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FamilyOS.Infrastructure.Seed;

public static class EnsureFinanceSchema
{
    public static async Task RunAsync(FamilyOsDbContext db, ILogger logger)
    {
        try
        {
            await db.Database.ExecuteSqlRawAsync(
                """
                CREATE TABLE IF NOT EXISTS familyos."BudgetEnvelopes" (
                    "Id" uuid NOT NULL PRIMARY KEY,
                    "FamilyId" uuid NOT NULL,
                    "Name" character varying(200) NOT NULL,
                    "Category" character varying(100) NULL,
                    "Notes" character varying(1000) NULL,
                    "BalanceMinor" bigint NOT NULL DEFAULT 0,
                    "Currency" character varying(10) NOT NULL DEFAULT 'Usd',
                    "Status" character varying(20) NOT NULL DEFAULT 'Active',
                    "OwnerMemberId" uuid NULL,
                    "CreatedByMemberId" uuid NOT NULL,
                    "CreatedAtUtc" timestamp with time zone NOT NULL,
                    "UpdatedAtUtc" timestamp with time zone NULL,
                    "IsDeleted" boolean NOT NULL DEFAULT false
                );
                CREATE INDEX IF NOT EXISTS "IX_BudgetEnvelopes_FamilyId"
                    ON familyos."BudgetEnvelopes" ("FamilyId");
                CREATE INDEX IF NOT EXISTS "IX_BudgetEnvelopes_FamilyId_Name"
                    ON familyos."BudgetEnvelopes" ("FamilyId", "Name");

                CREATE TABLE IF NOT EXISTS familyos."EnvelopeLedgerEntries" (
                    "Id" uuid NOT NULL PRIMARY KEY,
                    "EnvelopeId" uuid NOT NULL,
                    "FamilyId" uuid NOT NULL,
                    "Kind" character varying(30) NOT NULL,
                    "AmountMinor" bigint NOT NULL,
                    "BalanceAfterMinor" bigint NOT NULL,
                    "ActorMemberId" uuid NOT NULL,
                    "Memo" character varying(500) NULL,
                    "ExternalRef" character varying(200) NULL,
                    "RelatedEnvelopeId" uuid NULL,
                    "CorrelationId" uuid NULL,
                    "RelatedAllowanceId" uuid NULL,
                    "OccurredAtUtc" timestamp with time zone NOT NULL,
                    "CreatedAtUtc" timestamp with time zone NOT NULL,
                    "UpdatedAtUtc" timestamp with time zone NULL,
                    "IsDeleted" boolean NOT NULL DEFAULT false
                );
                CREATE INDEX IF NOT EXISTS "IX_EnvelopeLedgerEntries_EnvelopeId"
                    ON familyos."EnvelopeLedgerEntries" ("EnvelopeId");
                CREATE INDEX IF NOT EXISTS "IX_EnvelopeLedgerEntries_FamilyId"
                    ON familyos."EnvelopeLedgerEntries" ("FamilyId");
                CREATE INDEX IF NOT EXISTS "IX_EnvelopeLedgerEntries_CorrelationId"
                    ON familyos."EnvelopeLedgerEntries" ("CorrelationId");

                CREATE TABLE IF NOT EXISTS familyos."Allowances" (
                    "Id" uuid NOT NULL PRIMARY KEY,
                    "FamilyId" uuid NOT NULL,
                    "Name" character varying(200) NOT NULL,
                    "BeneficiaryMemberId" uuid NOT NULL,
                    "TargetEnvelopeId" uuid NOT NULL,
                    "SourceEnvelopeId" uuid NULL,
                    "AmountMinor" bigint NOT NULL,
                    "Cadence" character varying(20) NOT NULL,
                    "Status" character varying(20) NOT NULL DEFAULT 'Active',
                    "StartUtc" timestamp with time zone NOT NULL,
                    "NextPayoutUtc" timestamp with time zone NULL,
                    "LastPayoutUtc" timestamp with time zone NULL,
                    "EndUtc" timestamp with time zone NULL,
                    "CreatedByMemberId" uuid NOT NULL,
                    "Notes" character varying(1000) NULL,
                    "RequiresApproval" boolean NOT NULL DEFAULT false,
                    "CreatedAtUtc" timestamp with time zone NOT NULL,
                    "UpdatedAtUtc" timestamp with time zone NULL,
                    "IsDeleted" boolean NOT NULL DEFAULT false
                );
                CREATE INDEX IF NOT EXISTS "IX_Allowances_FamilyId"
                    ON familyos."Allowances" ("FamilyId");
                CREATE INDEX IF NOT EXISTS "IX_Allowances_FamilyId_BeneficiaryMemberId"
                    ON familyos."Allowances" ("FamilyId", "BeneficiaryMemberId");
                """);
            logger.LogInformation("Finance schema ensured");
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "EnsureFinanceSchema failed");
        }
    }
}
