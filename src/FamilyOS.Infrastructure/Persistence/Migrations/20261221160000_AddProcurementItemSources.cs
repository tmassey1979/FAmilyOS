using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using FamilyOS.Infrastructure.Persistence;

#nullable disable

namespace FamilyOS.Infrastructure.Persistence.Migrations;

[DbContext(typeof(FamilyOsDbContext))]
[Migration("20261221160000_AddProcurementItemSources")]
public sealed class AddProcurementItemSources : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ProcurementItemSources",
            schema: "familyos",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                FamilyId = table.Column<Guid>(type: "uuid", nullable: false),
                ProcurementItemId = table.Column<Guid>(type: "uuid", nullable: false),
                SourceKey = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                IngredientKey = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                BaseQuantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                BaseUnit = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                IsDeleted = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ProcurementItemSources", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_ProcurementItemSources_FamilyId_SourceKey_IngredientKey",
            schema: "familyos",
            table: "ProcurementItemSources",
            columns: new[] { "FamilyId", "SourceKey", "IngredientKey" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_ProcurementItemSources_ProcurementItemId",
            schema: "familyos",
            table: "ProcurementItemSources",
            column: "ProcurementItemId");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "ProcurementItemSources", schema: "familyos");
    }
}
