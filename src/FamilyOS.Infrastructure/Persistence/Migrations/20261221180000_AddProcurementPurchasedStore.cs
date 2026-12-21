using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using FamilyOS.Infrastructure.Persistence;

#nullable disable

namespace FamilyOS.Infrastructure.Persistence.Migrations;

/// <summary>
/// Records the store an item was actually bought at and indexes purchase history by date.
/// </summary>
[DbContext(typeof(FamilyOsDbContext))]
[Migration("20261221180000_AddProcurementPurchasedStore")]
public sealed class AddProcurementPurchasedStore : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            ALTER TABLE familyos."ProcurementItems"
                ADD COLUMN IF NOT EXISTS "PurchasedStore" character varying(120) NULL;
            CREATE INDEX IF NOT EXISTS "IX_ProcurementItems_FamilyId_PurchasedAtUtc"
                ON familyos."ProcurementItems" ("FamilyId", "PurchasedAtUtc");
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            DROP INDEX IF EXISTS familyos."IX_ProcurementItems_FamilyId_PurchasedAtUtc";
            ALTER TABLE familyos."ProcurementItems"
                DROP COLUMN IF EXISTS "PurchasedStore";
            """);
    }
}
