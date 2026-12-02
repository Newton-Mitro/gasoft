using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gasoft.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddStripePaymentProvider : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "GatewayProvider",
                table: "PosGatewayPayments",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "SslCommerz");

            migrationBuilder.AddColumn<bool>(
                name: "StripeEnabled",
                table: "CommerceStoreSettings",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "GatewayProvider",
                table: "PosGatewayPayments");

            migrationBuilder.DropColumn(
                name: "StripeEnabled",
                table: "CommerceStoreSettings");
        }
    }
}
