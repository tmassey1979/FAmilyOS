using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using FamilyOS.Infrastructure.Persistence;

#nullable disable

namespace FamilyOS.Infrastructure.Persistence.Migrations;

[DbContext(typeof(FamilyOsDbContext))]
[Migration("20261208170000_AddFamilyMemberDateOfBirth")]
public sealed class AddFamilyMemberDateOfBirth : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateOnly>(
            name: "DateOfBirth",
            schema: "familyos",
            table: "FamilyMembers",
            type: "date",
            nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "DateOfBirth",
            schema: "familyos",
            table: "FamilyMembers");
    }
}
