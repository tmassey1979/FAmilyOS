using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using FamilyOS.Infrastructure.Persistence;

#nullable disable

namespace FamilyOS.Infrastructure.Persistence.Migrations;

[DbContext(typeof(FamilyOsDbContext))]
[Migration("20261208020000_AddFamilyReferralRedemptions")]
public sealed class AddFamilyReferralRedemptions : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "FamilyReferralRedemptions",
            schema: "familyos",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                FamilyId = table.Column<Guid>(type: "uuid", nullable: false),
                UserId = table.Column<Guid>(type: "uuid", nullable: false),
                CodeHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                CodeName = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                RedeemedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_FamilyReferralRedemptions", x => x.Id);
                table.ForeignKey(
                    name: "FK_FamilyReferralRedemptions_Families_FamilyId",
                    column: x => x.FamilyId,
                    principalSchema: "familyos",
                    principalTable: "Families",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_FamilyReferralRedemptions_Users_UserId",
                    column: x => x.UserId,
                    principalSchema: "familyos",
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "UX_FamilyReferralRedemptions_Family_CodeHash",
            schema: "familyos",
            table: "FamilyReferralRedemptions",
            columns: new[] { "FamilyId", "CodeHash" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_FamilyReferralRedemptions_UserId_RedeemedAtUtc",
            schema: "familyos",
            table: "FamilyReferralRedemptions",
            columns: new[] { "UserId", "RedeemedAtUtc" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "FamilyReferralRedemptions", schema: "familyos");
    }
}
