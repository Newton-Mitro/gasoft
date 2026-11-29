using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Gasoft.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPosPaymentMethodsAndLoyalty : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "BankTransferSettlementAccountId",
                table: "PosSettings",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "CardSettlementAccountId",
                table: "PosSettings",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "LoyaltyExpenseAccountId",
                table: "PosSettings",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "LoyaltyLiabilityAccountId",
                table: "PosSettings",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "MobileWalletSettlementAccountId",
                table: "PosSettings",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "OtherSettlementAccountId",
                table: "PosSettings",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PaymentMethod",
                table: "Payments",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "LoyaltyPointTransactions",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<long>(type: "bigint", nullable: false),
                    PartyId = table.Column<long>(type: "bigint", nullable: false),
                    SalesInvoiceId = table.Column<long>(type: "bigint", nullable: false),
                    Type = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    Points = table.Column<long>(type: "bigint", nullable: false),
                    CurrencyAmount = table.Column<decimal>(type: "numeric(20,6)", precision: 20, scale: 6, nullable: false),
                    TransactionDate = table.Column<DateOnly>(type: "date", nullable: false),
                    TenantId = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LoyaltyPointTransactions", x => x.Id);
                    table.CheckConstraint("CK_LoyaltyPointTransactions_Values", "\"Points\" > 0 AND \"CurrencyAmount\" > 0 AND \"Type\" IN ('Earn', 'Redeem')");
                    table.ForeignKey(
                        name: "FK_LoyaltyPointTransactions_Companies_TenantId_CompanyId",
                        columns: x => new { x.TenantId, x.CompanyId },
                        principalTable: "Companies",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LoyaltyPointTransactions_Parties_TenantId_PartyId",
                        columns: x => new { x.TenantId, x.PartyId },
                        principalTable: "Parties",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LoyaltyPointTransactions_SalesInvoices_TenantId_CompanyId_S~",
                        columns: x => new { x.TenantId, x.CompanyId, x.SalesInvoiceId },
                        principalTable: "SalesInvoices",
                        principalColumns: new[] { "TenantId", "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_LoyaltyPointTransactions_TenantId_CompanyId_PartyId",
                table: "LoyaltyPointTransactions",
                columns: new[] { "TenantId", "CompanyId", "PartyId" });

            migrationBuilder.CreateIndex(
                name: "IX_LoyaltyPointTransactions_TenantId_CompanyId_SalesInvoiceId_~",
                table: "LoyaltyPointTransactions",
                columns: new[] { "TenantId", "CompanyId", "SalesInvoiceId", "Type" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LoyaltyPointTransactions_TenantId_PartyId",
                table: "LoyaltyPointTransactions",
                columns: new[] { "TenantId", "PartyId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "LoyaltyPointTransactions");

            migrationBuilder.DropColumn(
                name: "BankTransferSettlementAccountId",
                table: "PosSettings");

            migrationBuilder.DropColumn(
                name: "CardSettlementAccountId",
                table: "PosSettings");

            migrationBuilder.DropColumn(
                name: "LoyaltyExpenseAccountId",
                table: "PosSettings");

            migrationBuilder.DropColumn(
                name: "LoyaltyLiabilityAccountId",
                table: "PosSettings");

            migrationBuilder.DropColumn(
                name: "MobileWalletSettlementAccountId",
                table: "PosSettings");

            migrationBuilder.DropColumn(
                name: "OtherSettlementAccountId",
                table: "PosSettings");

            migrationBuilder.DropColumn(
                name: "PaymentMethod",
                table: "Payments");
        }
    }
}
