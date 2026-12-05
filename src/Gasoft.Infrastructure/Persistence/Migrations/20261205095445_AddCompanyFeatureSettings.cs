using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gasoft.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCompanyFeatureSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "CouponsEnabled",
                table: "CommerceStoreSettings",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "CustomerAccountsEnabled",
                table: "CommerceStoreSettings",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "DeliveryMethodsEnabled",
                table: "CommerceStoreSettings",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "LoyaltyEnabled",
                table: "CommerceStoreSettings",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "TaxCalculationEnabled",
                table: "CommerceStoreSettings",
                type: "boolean",
                nullable: false,
                defaultValue: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CouponsEnabled",
                table: "CommerceStoreSettings");

            migrationBuilder.DropColumn(
                name: "CustomerAccountsEnabled",
                table: "CommerceStoreSettings");

            migrationBuilder.DropColumn(
                name: "DeliveryMethodsEnabled",
                table: "CommerceStoreSettings");

            migrationBuilder.DropColumn(
                name: "LoyaltyEnabled",
                table: "CommerceStoreSettings");

            migrationBuilder.DropColumn(
                name: "TaxCalculationEnabled",
                table: "CommerceStoreSettings");
        }
    }
}
