using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using FamilyOS.Infrastructure.Persistence;

#nullable disable

namespace FamilyOS.Infrastructure.Persistence.Migrations;

[DbContext(typeof(FamilyOsDbContext))]
[Migration("20261207180000_AddGooglePlayBillingPersistence")]
public sealed class AddGooglePlayBillingPersistence : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "GooglePlayPurchaseRecords",
            schema: "familyos",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                FamilyId = table.Column<Guid>(type: "uuid", nullable: false),
                UserId = table.Column<Guid>(type: "uuid", nullable: false),
                PurchaseTokenHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                EncryptedPurchaseToken = table.Column<byte[]>(type: "bytea", nullable: false),
                ProductId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                BasePlanId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                OfferId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                OrderId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                PurchaseState = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                PurchasedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                ExpiresAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                LastVerifiedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_GooglePlayPurchaseRecords", x => x.Id);
                table.ForeignKey(name: "FK_GooglePlayPurchaseRecords_Families_FamilyId", column: x => x.FamilyId, principalTable: "Families", principalColumn: "Id", onDelete: ReferentialAction.Restrict, principalSchema: "familyos");
                table.ForeignKey(name: "FK_GooglePlayPurchaseRecords_Users_UserId", column: x => x.UserId, principalTable: "Users", principalColumn: "Id", onDelete: ReferentialAction.Restrict, principalSchema: "familyos");
            });

        migrationBuilder.CreateIndex(
            name: "IX_GooglePlayPurchaseRecords_PurchaseTokenHash",
            schema: "familyos",
            table: "GooglePlayPurchaseRecords",
            column: "PurchaseTokenHash",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_GooglePlayPurchaseRecords_FamilyId_PurchaseState",
            schema: "familyos",
            table: "GooglePlayPurchaseRecords",
            columns: new[] { "FamilyId", "PurchaseState" });

        migrationBuilder.CreateIndex(
            name: "IX_GooglePlayPurchaseRecords_UserId",
            schema: "familyos",
            table: "GooglePlayPurchaseRecords",
            column: "UserId");

        migrationBuilder.CreateTable(
            name: "FamilyEntitlements",
            schema: "familyos",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                FamilyId = table.Column<Guid>(type: "uuid", nullable: false),
                EntitlementKey = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                Status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                ValidFromUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                ValidUntilUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                SourcePurchaseId = table.Column<Guid>(type: "uuid", nullable: true),
                UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_FamilyEntitlements", x => x.Id);
                table.ForeignKey(name: "FK_FamilyEntitlements_Families_FamilyId", column: x => x.FamilyId, principalTable: "Families", principalColumn: "Id", onDelete: ReferentialAction.Restrict, principalSchema: "familyos");
                table.ForeignKey(name: "FK_FamilyEntitlements_GooglePlayPurchaseRecords_SourcePurchaseId", column: x => x.SourcePurchaseId, principalTable: "GooglePlayPurchaseRecords", principalColumn: "Id", onDelete: ReferentialAction.Restrict, principalSchema: "familyos");
            });

        migrationBuilder.CreateIndex(
            name: "IX_FamilyEntitlements_FamilyId_EntitlementKey",
            schema: "familyos",
            table: "FamilyEntitlements",
            columns: new[] { "FamilyId", "EntitlementKey" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_FamilyEntitlements_SourcePurchaseId",
            schema: "familyos",
            table: "FamilyEntitlements",
            column: "SourcePurchaseId");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "FamilyEntitlements", schema: "familyos");
        migrationBuilder.DropTable(name: "GooglePlayPurchaseRecords", schema: "familyos");
    }
}
