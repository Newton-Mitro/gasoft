using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Finora.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TenantLicensing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "LicensePlans",
                columns: table => new
                {
                    Code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    MaxCompanies = table.Column<int>(type: "integer", nullable: true),
                    MaxActiveMembers = table.Column<int>(type: "integer", nullable: true),
                    BillingTerm = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    TrialDays = table.Column<int>(type: "integer", nullable: true),
                    IsAvailable = table.Column<bool>(type: "boolean", nullable: false),
                    MonthlyPriceMinorUnits = table.Column<long>(type: "bigint", nullable: true),
                    AnnualPriceMinorUnits = table.Column<long>(type: "bigint", nullable: true),
                    PriceCurrencyCode = table.Column<string>(type: "character(3)", fixedLength: true, maxLength: 3, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LicensePlans", x => x.Code);
                });

            migrationBuilder.CreateTable(
                name: "TenantLicenses",
                columns: table => new
                {
                    TenantId = table.Column<long>(type: "bigint", nullable: false),
                    PlanCode = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    StartsAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    TrialStartedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CompanyLimitOverride = table.Column<int>(type: "integer", nullable: true),
                    ActiveMemberLimitOverride = table.Column<int>(type: "integer", nullable: true),
                    BillingTerm = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    RenewalDay = table.Column<int>(type: "integer", nullable: true),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedByUserId = table.Column<long>(type: "bigint", nullable: true),
                    Version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TenantLicenses", x => x.TenantId);
                    table.CheckConstraint(
                        "CK_TenantLicenses_RenewalDay",
                        "\"RenewalDay\" IS NULL OR (\"RenewalDay\" >= 1 AND \"RenewalDay\" <= 31)");
                    table.ForeignKey(
                        name: "FK_TenantLicenses_LicensePlans_PlanCode",
                        column: x => x.PlanCode,
                        principalTable: "LicensePlans",
                        principalColumn: "Code",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TenantLicenses_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "LicensePlans",
                columns: new[] { "Code", "AnnualPriceMinorUnits", "BillingTerm", "IsAvailable", "MaxActiveMembers", "MaxCompanies", "MonthlyPriceMinorUnits", "Name", "PriceCurrencyCode", "TrialDays" },
                values: new object[,]
                {
                    { "BUSINESS", null, "MonthlyOrAnnual", true, 25, 10, null, "Business", null, null },
                    { "ENTERPRISE", null, "Contract", true, null, null, null, "Enterprise", null, null },
                    { "FREE", null, "Perpetual", true, 2, 1, null, "Free", null, null },
                    { "LEGACY", null, "Perpetual", true, null, null, null, "Legacy", null, null },
                    { "STARTER", null, "MonthlyOrAnnual", true, 5, 3, null, "Starter", null, null },
                    { "TRIAL", null, "Trial", true, 2, 2, null, "Trial", null, 14 }
                });

            migrationBuilder.Sql("""
                INSERT INTO "TenantLicenses"
                    ("TenantId", "PlanCode", "Status", "StartsAt", "ExpiresAt", "TrialStartedAt",
                     "CompanyLimitOverride", "ActiveMemberLimitOverride", "BillingTerm", "UpdatedAt",
                     "UpdatedByUserId", "Version")
                SELECT tenant."Id",
                       'LEGACY',
                       'Active',
                       CURRENT_TIMESTAMP,
                       NULL,
                       NULL,
                       (SELECT COUNT(*) FROM "Companies" company WHERE company."TenantId" = tenant."Id"),
                       (SELECT COUNT(*) FROM "TenantUsers" membership
                        WHERE membership."TenantId" = tenant."Id" AND membership."IsActive"),
                       'Perpetual',
                       CURRENT_TIMESTAMP,
                       NULL,
                       1
                FROM "Tenants" tenant;
                """);

            migrationBuilder.CreateIndex(
                name: "IX_TenantLicenses_PlanCode",
                table: "TenantLicenses",
                column: "PlanCode");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TenantLicenses");

            migrationBuilder.DropTable(
                name: "LicensePlans");
        }
    }
}
