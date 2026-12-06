# Database migrations

The current schema is consolidated into the single EF Core migration
`20261203054534_InitialBaseline`. New databases can be initialized with:

```sh
dotnet ef database update \
  --project src/Finora.Infrastructure/Finora.Infrastructure.csproj \
  --startup-project src/Finora.Api/Finora.Api.csproj
```

Future schema changes should use incremental migrations after this baseline.

## Existing databases

Back up each existing database first. The baseline creates the current schema
from scratch, so do not run it against an existing database without first
reconciling its migration history. Only use the following adoption steps after
confirming that the database has the complete pre-squash schema. This includes
databases that already applied the previous baseline or the removed company
feature-settings migration.

The SQL adds columns introduced after the original migration chain if they are
missing, removes previous migration-history entries, and records the consolidated
baseline. It does not drop or recreate application tables or data:

```sql
BEGIN;

ALTER TABLE "PosSettings"
    ADD COLUMN IF NOT EXISTS "ShippingRevenueAccountId" bigint;

ALTER TABLE "Payments"
    ADD COLUMN IF NOT EXISTS "ExternalReference" character varying(120);

ALTER TABLE "CommerceStoreSettings"
    ADD COLUMN IF NOT EXISTS "CouponsEnabled" boolean NOT NULL DEFAULT TRUE;

ALTER TABLE "CommerceStoreSettings"
    ADD COLUMN IF NOT EXISTS "CustomerAccountsEnabled" boolean NOT NULL DEFAULT TRUE;

ALTER TABLE "CommerceStoreSettings"
    ADD COLUMN IF NOT EXISTS "DeliveryMethodsEnabled" boolean NOT NULL DEFAULT TRUE;

ALTER TABLE "CommerceStoreSettings"
    ADD COLUMN IF NOT EXISTS "LoyaltyEnabled" boolean NOT NULL DEFAULT TRUE;

ALTER TABLE "CommerceStoreSettings"
    ADD COLUMN IF NOT EXISTS "TaxCalculationEnabled" boolean NOT NULL DEFAULT TRUE;

DELETE FROM "__EFMigrationsHistory"
WHERE "MigrationId" IN (
    '20261202055755_InitialCreate',
    '20261202111148_AddStripePaymentProvider',
    '20261202111320_IncreaseGatewayTransactionIdLength',
    '20261203041803_CommerceCheckoutWorkflow',
    '20261203050122_CanadianSalesTaxSupport',
    '20261203050422_CanadianTaxComponents',
    '20261203050742_CommerceOrderTaxBreakdown',
    '20261203051139_PosTaxAccountMappings',
    '20261203051327_CanadianTaxRateHistory',
    '20261203060542_ShippingRevenueAccountMapping',
    '20261203102040_AddPaymentExternalReference',
    '20261205095445_AddCompanyFeatureSettings'
);

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20261203054534_InitialBaseline', '10.0.14')
ON CONFLICT ("MigrationId") DO NOTHING;

COMMIT;
```

This adoption also applies to databases that have already run the shipping
account or payment-reference migrations: their columns remain in place while
the separate history rows are removed. Databases that have not applied the
complete pre-squash schema must be upgraded and validated separately before
adopting the baseline.
