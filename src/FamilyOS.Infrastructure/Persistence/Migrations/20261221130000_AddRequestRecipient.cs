using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using FamilyOS.Infrastructure.Persistence;

#nullable disable

namespace FamilyOS.Infrastructure.Persistence.Migrations;

/// <summary>
/// Adds the optional request recipient so requester (creator), recipient and assigned
/// reviewer are separate member identities.
/// </summary>
[DbContext(typeof(FamilyOsDbContext))]
[Migration("20261221130000_AddRequestRecipient")]
public sealed class AddRequestRecipient : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            ALTER TABLE familyos."Requests"
                ADD COLUMN IF NOT EXISTS "RecipientMemberId" uuid NULL;
            CREATE INDEX IF NOT EXISTS "IX_Requests_FamilyId_RecipientMemberId"
                ON familyos."Requests" ("FamilyId", "RecipientMemberId");
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            DROP INDEX IF EXISTS familyos."IX_Requests_FamilyId_RecipientMemberId";
            ALTER TABLE familyos."Requests"
                DROP COLUMN IF EXISTS "RecipientMemberId";
            """);
    }
}
