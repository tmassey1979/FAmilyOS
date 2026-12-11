using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using FamilyOS.Infrastructure.Persistence;

#nullable disable

namespace FamilyOS.Infrastructure.Persistence.Migrations;

[DbContext(typeof(FamilyOsDbContext))]
[Migration("20261209010000_AddPreferredRoutineTime")]
public sealed class AddPreferredRoutineTime : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Some databases may already contain this column from an earlier schema
        // rollout that preceded the EF migration history entry. Keep the migration
        // safe for both clean installs and those partially upgraded databases.
        migrationBuilder.Sql(
            """
            ALTER TABLE familyos."RecurrenceDefinitions"
                ADD COLUMN IF NOT EXISTS "PreferredTime" time without time zone NULL;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            ALTER TABLE familyos."RecurrenceDefinitions"
                DROP COLUMN IF EXISTS "PreferredTime";
            """);
    }
}
