using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using FamilyOS.Infrastructure.Persistence;

#nullable disable

namespace FamilyOS.Infrastructure.Persistence.Migrations;

[DbContext(typeof(FamilyOsDbContext))]
[Migration("20261208180000_AddGeneratedBirthdayCalendarEvents")]
public sealed class AddGeneratedBirthdayCalendarEvents : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "GeneratedEventKey",
            schema: "familyos",
            table: "CalendarEvents",
            type: "character varying(180)",
            maxLength: 180,
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "RelatedMemberId",
            schema: "familyos",
            table: "CalendarEvents",
            type: "uuid",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_CalendarEvents_FamilyId_GeneratedEventKey",
            schema: "familyos",
            table: "CalendarEvents",
            columns: new[] { "FamilyId", "GeneratedEventKey" },
            unique: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_CalendarEvents_FamilyId_GeneratedEventKey",
            schema: "familyos",
            table: "CalendarEvents");

        migrationBuilder.DropColumn(name: "GeneratedEventKey", schema: "familyos", table: "CalendarEvents");
        migrationBuilder.DropColumn(name: "RelatedMemberId", schema: "familyos", table: "CalendarEvents");
    }
}
