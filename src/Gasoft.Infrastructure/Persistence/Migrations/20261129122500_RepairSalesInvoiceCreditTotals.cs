using Gasoft.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Gasoft.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261129122500_RepairSalesInvoiceCreditTotals")]
public sealed class RepairSalesInvoiceCreditTotals : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            ALTER TABLE "SalesInvoices"
                ADD COLUMN IF NOT EXISTS "CreditedTotal" numeric(20,6) NOT NULL DEFAULT 0,
                ADD COLUMN IF NOT EXISTS "RefundedTotal" numeric(20,6) NOT NULL DEFAULT 0;

            UPDATE "SalesInvoices" AS invoice
            SET "CreditedTotal" = (
                SELECT COALESCE(SUM(note."GrandTotal"), 0)
                FROM "SalesCreditNotes" AS note
                WHERE note."TenantId" = invoice."TenantId"
                  AND note."CompanyId" = invoice."CompanyId"
                  AND note."SalesInvoiceId" = invoice."Id"
                  AND note."Status" = 'Posted'
            ),
            "RefundedTotal" = (
                SELECT COALESCE(SUM(refund."Amount"), 0)
                FROM "CustomerRefunds" AS refund
                JOIN "SalesCreditNotes" AS note
                  ON note."TenantId" = refund."TenantId"
                 AND note."CompanyId" = refund."CompanyId"
                 AND note."Id" = refund."SalesCreditNoteId"
                WHERE note."TenantId" = invoice."TenantId"
                  AND note."CompanyId" = invoice."CompanyId"
                  AND note."SalesInvoiceId" = invoice."Id"
                  AND note."Status" = 'Posted'
                  AND refund."Status" = 'Posted'
            );

            ALTER TABLE "SalesInvoices"
                DROP CONSTRAINT IF EXISTS "CK_SalesInvoices_Totals";
            ALTER TABLE "SalesInvoices"
                ADD CONSTRAINT "CK_SalesInvoices_Totals"
                CHECK ("NetTotal" >= 0 AND "TaxTotal" >= 0
                    AND "GrandTotal" = "NetTotal" + "TaxTotal"
                    AND "AllocatedTotal" >= 0 AND "AllocatedTotal" <= "GrandTotal"
                    AND "CreditedTotal" >= 0 AND "CreditedTotal" <= "GrandTotal"
                    AND "RefundedTotal" >= 0 AND "RefundedTotal" <= "CreditedTotal");
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
    }
}
