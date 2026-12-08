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
                ALTER TABLE familyos."Families"
                    ADD COLUMN IF NOT EXISTS "StarValueInUsd" numeric(10,6) NOT NULL DEFAULT 0.01;
                CREATE TABLE IF NOT EXISTS familyos."BudgetEnvelopes" (
                    "Id" uuid NOT NULL PRIMARY KEY,
                    "FamilyId" uuid NOT NULL,
                    "Name" character varying(200) NOT NULL,
                    "Category" character varying(100) NULL,
                    "Notes" character varying(1000) NULL,
                    "BalanceMinor" bigint NOT NULL DEFAULT 0,
                    "Currency" character varying(10) NOT NULL DEFAULT 'Usd',
                    "Status" character varying(20) NOT NULL DEFAULT 'Active',
                    "BackingKind" character varying(30) NOT NULL DEFAULT 'Cash',
                    "PhysicalAccountId" uuid NULL,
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
                -- Upgrade existing installations before creating indexes that depend
                -- on columns introduced after BudgetEnvelopes was first deployed.
                ALTER TABLE familyos."BudgetEnvelopes"
                    ADD COLUMN IF NOT EXISTS "BackingKind" character varying(30) NOT NULL DEFAULT 'Cash';
                ALTER TABLE familyos."BudgetEnvelopes"
                    ADD COLUMN IF NOT EXISTS "PhysicalAccountId" uuid NULL;

                CREATE INDEX IF NOT EXISTS "IX_BudgetEnvelopes_PhysicalAccountId"
                    ON familyos."BudgetEnvelopes" ("PhysicalAccountId");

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
                CREATE UNIQUE INDEX IF NOT EXISTS "UX_EnvelopeLedgerEntries_TaskReward_ExternalRef"
                    ON familyos."EnvelopeLedgerEntries" ("ExternalRef")
                    WHERE "ExternalRef" LIKE 'task-reward:%';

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

                CREATE TABLE IF NOT EXISTS familyos."PhysicalAccounts" (
                    "Id" uuid NOT NULL PRIMARY KEY,
                    "FamilyId" uuid NOT NULL,
                    "Name" character varying(200) NOT NULL,
                    "AccountType" character varying(30) NOT NULL DEFAULT 'Checking',
                    "Status" character varying(20) NOT NULL DEFAULT 'Active',
                    "Institution" character varying(200) NULL,
                    "LastFour" character varying(4) NULL,
                    "BalanceMinor" bigint NOT NULL DEFAULT 0,
                    "Currency" character varying(10) NOT NULL DEFAULT 'Usd',
                    "IsIncomeAccount" boolean NOT NULL DEFAULT false,
                    "CreatedByMemberId" uuid NOT NULL,
                    "Notes" character varying(1000) NULL,
                    "CreatedAtUtc" timestamp with time zone NOT NULL,
                    "UpdatedAtUtc" timestamp with time zone NULL,
                    "IsDeleted" boolean NOT NULL DEFAULT false
                );
                CREATE INDEX IF NOT EXISTS "IX_PhysicalAccounts_FamilyId"
                    ON familyos."PhysicalAccounts" ("FamilyId");
                CREATE INDEX IF NOT EXISTS "IX_PhysicalAccounts_FamilyId_Name"
                    ON familyos."PhysicalAccounts" ("FamilyId", "Name");

                CREATE TABLE IF NOT EXISTS familyos."SavingsGoals" (
                    "Id" uuid NOT NULL PRIMARY KEY,
                    "FamilyId" uuid NOT NULL,
                    "OwnerMemberId" uuid NOT NULL,
                    "EnvelopeId" uuid NOT NULL,
                    "CreatedByMemberId" uuid NOT NULL,
                    "Name" character varying(160) NOT NULL,
                    "TargetAmountMinor" bigint NOT NULL,
                    "Currency" character varying(10) NOT NULL,
                    "IsArchived" boolean NOT NULL DEFAULT false,
                    "CreatedAtUtc" timestamp with time zone NOT NULL,
                    "UpdatedAtUtc" timestamp with time zone NULL,
                    "IsDeleted" boolean NOT NULL DEFAULT false
                );
                CREATE INDEX IF NOT EXISTS "IX_SavingsGoals_FamilyId_OwnerMemberId_IsArchived"
                    ON familyos."SavingsGoals" ("FamilyId", "OwnerMemberId", "IsArchived");
                CREATE INDEX IF NOT EXISTS "IX_SavingsGoals_EnvelopeId"
                    ON familyos."SavingsGoals" ("EnvelopeId");

                CREATE TABLE IF NOT EXISTS familyos."Bills" (
                    "Id" uuid NOT NULL PRIMARY KEY,
                    "FamilyId" uuid NOT NULL,
                    "Name" character varying(200) NOT NULL,
                    "Payee" character varying(200) NULL,
                    "Notes" character varying(1000) NULL,
                    "AmountMinor" bigint NOT NULL,
                    "Cadence" character varying(20) NOT NULL,
                    "Status" character varying(20) NOT NULL DEFAULT 'Active',
                    "EnvelopeId" uuid NOT NULL,
                    "PhysicalAccountId" uuid NULL,
                    "StartUtc" timestamp with time zone NOT NULL,
                    "NextDueUtc" timestamp with time zone NULL,
                    "LastPaidUtc" timestamp with time zone NULL,
                    "EndUtc" timestamp with time zone NULL,
                    "AutoPay" boolean NOT NULL DEFAULT false,
                    "CreatedByMemberId" uuid NOT NULL,
                    "CreatedAtUtc" timestamp with time zone NOT NULL,
                    "UpdatedAtUtc" timestamp with time zone NULL,
                    "IsDeleted" boolean NOT NULL DEFAULT false
                );
                CREATE INDEX IF NOT EXISTS "IX_Bills_FamilyId"
                    ON familyos."Bills" ("FamilyId");
                CREATE INDEX IF NOT EXISTS "IX_Bills_EnvelopeId"
                    ON familyos."Bills" ("EnvelopeId");
                CREATE INDEX IF NOT EXISTS "IX_Bills_FamilyId_NextDueUtc"
                    ON familyos."Bills" ("FamilyId", "NextDueUtc");
                """);
            logger.LogInformation("Finance schema ensured (accounts + bills)");
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "EnsureFinanceSchema failed");
        }
    }
}
