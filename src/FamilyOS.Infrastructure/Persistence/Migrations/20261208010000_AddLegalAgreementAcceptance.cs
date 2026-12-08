using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using FamilyOS.Infrastructure.Persistence;

#nullable disable

namespace FamilyOS.Infrastructure.Persistence.Migrations;

[DbContext(typeof(FamilyOsDbContext))]
[Migration("20261208010000_AddLegalAgreementAcceptance")]
public sealed class AddLegalAgreementAcceptance : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "LegalAgreementAcceptances",
            schema: "familyos",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                UserId = table.Column<Guid>(type: "uuid", nullable: false),
                FamilyId = table.Column<Guid>(type: "uuid", nullable: true),
                TermsVersion = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                PrivacyPolicyVersion = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                EndUserLicenseAgreementVersion = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                SubscriptionBillingTermsVersion = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                AcceptableUsePolicyVersion = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                AcceptedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                AppVersion = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                AcceptanceMethod = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_LegalAgreementAcceptances", x => x.Id);
                table.ForeignKey(
                    name: "FK_LegalAgreementAcceptances_Families_FamilyId",
                    column: x => x.FamilyId,
                    principalSchema: "familyos",
                    principalTable: "Families",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_LegalAgreementAcceptances_Users_UserId",
                    column: x => x.UserId,
                    principalSchema: "familyos",
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_LegalAgreementAcceptances_FamilyId_AcceptedAtUtc",
            schema: "familyos",
            table: "LegalAgreementAcceptances",
            columns: new[] { "FamilyId", "AcceptedAtUtc" });

        migrationBuilder.CreateIndex(
            name: "IX_LegalAgreementAcceptances_UserId_TermsVersion_PrivacyPolicyVersion_EndUserLicenseAgreementVersion_SubscriptionBillingTermsVersion_AcceptableUsePolicyVersion",
            schema: "familyos",
            table: "LegalAgreementAcceptances",
            columns: new[] { "UserId", "TermsVersion", "PrivacyPolicyVersion", "EndUserLicenseAgreementVersion", "SubscriptionBillingTermsVersion", "AcceptableUsePolicyVersion" },
            unique: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "LegalAgreementAcceptances", schema: "familyos");
    }
}
