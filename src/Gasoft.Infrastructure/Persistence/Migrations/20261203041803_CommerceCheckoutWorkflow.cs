using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gasoft.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CommerceCheckoutWorkflow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "VariantOptionsJson",
                table: "Items",
                type: "text",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<string>(
                name: "CouponsJson",
                table: "CommerceStoreSettings",
                type: "text",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<string>(
                name: "DeliveryMethodsJson",
                table: "CommerceStoreSettings",
                type: "text",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<string>(
                name: "CouponCode",
                table: "CommerceOrders",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DeliveryMethod",
                table: "CommerceOrders",
                type: "character varying(120)",
                maxLength: 120,
                nullable: false,
                defaultValue: "Standard delivery");

            migrationBuilder.AddColumn<decimal>(
                name: "DiscountTotal",
                table: "CommerceOrders",
                type: "numeric(20,6)",
                precision: 20,
                scale: 6,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "ShippingTotal",
                table: "CommerceOrders",
                type: "numeric(20,6)",
                precision: 20,
                scale: 6,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.Sql("""
                UPDATE "CommerceOrders"
                SET "Status" = CASE "Status"
                    WHEN 'AwaitingPayment' THEN 'PendingPayment'
                    WHEN 'AwaitingFulfillment' THEN 'Confirmed'
                    WHEN 'Fulfilled' THEN 'Delivered'
                    ELSE "Status"
                END
                WHERE "Status" IN ('AwaitingPayment', 'AwaitingFulfillment', 'Fulfilled');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                UPDATE "CommerceOrders"
                SET "Status" = CASE "Status"
                    WHEN 'PendingPayment' THEN 'AwaitingPayment'
                    WHEN 'Confirmed' THEN 'AwaitingFulfillment'
                    WHEN 'Processing' THEN 'Fulfilled'
                    WHEN 'Packed' THEN 'Fulfilled'
                    WHEN 'Shipped' THEN 'Fulfilled'
                    WHEN 'Delivered' THEN 'Fulfilled'
                    ELSE "Status"
                END
                WHERE "Status" IN ('PendingPayment', 'Confirmed', 'Processing', 'Packed', 'Shipped', 'Delivered');
                """);

            migrationBuilder.DropColumn(
                name: "VariantOptionsJson",
                table: "Items");

            migrationBuilder.DropColumn(
                name: "CouponsJson",
                table: "CommerceStoreSettings");

            migrationBuilder.DropColumn(
                name: "DeliveryMethodsJson",
                table: "CommerceStoreSettings");

            migrationBuilder.DropColumn(
                name: "CouponCode",
                table: "CommerceOrders");

            migrationBuilder.DropColumn(
                name: "DeliveryMethod",
                table: "CommerceOrders");

            migrationBuilder.DropColumn(
                name: "DiscountTotal",
                table: "CommerceOrders");

            migrationBuilder.DropColumn(
                name: "ShippingTotal",
                table: "CommerceOrders");
        }
    }
}
