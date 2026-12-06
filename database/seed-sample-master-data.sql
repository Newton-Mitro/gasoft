-- Sample master data for Finora's PostgreSQL database.
-- Apply the EF Core migrations first, then replace these IDs with an existing
-- tenant/company pair. Existing records are preserved except NULL company
-- prices and missing or blank item descriptions, which are filled.
-- Selling prices are illustrative demo values in the company's functional
-- currency; review them before using the items for live sales.
--
-- To find IDs:
-- SELECT "Id", "Name" FROM "Tenants" ORDER BY "Id";
-- SELECT "Id", "TenantId", "Code", "LegalName" FROM "Companies" ORDER BY "Id";

DO $seed$
DECLARE
    target_tenant_id bigint := 1; -- Set this to the target tenant ID.
    target_company_id bigint := 1; -- Set this to a company in that tenant.
BEGIN
    IF target_tenant_id IS NULL OR target_tenant_id <= 0
       OR target_company_id IS NULL OR target_company_id <= 0 THEN
        RAISE EXCEPTION 'Set target_tenant_id and target_company_id before running this script.';
    END IF;

    IF NOT EXISTS (
        SELECT 1
        FROM "Tenants"
        WHERE "Id" = target_tenant_id
    ) THEN
        RAISE EXCEPTION 'Tenant % does not exist.', target_tenant_id;
    END IF;

    IF NOT EXISTS (
        SELECT 1
        FROM "Companies"
        WHERE "TenantId" = target_tenant_id
          AND "Id" = target_company_id
    ) THEN
        RAISE EXCEPTION 'Company % does not belong to tenant %.',
            target_company_id, target_tenant_id;
    END IF;

    INSERT INTO "Parties"
        ("TenantId", "PartyNo", "DisplayName", "IsCustomer", "IsSupplier",
         "Email", "Phone", "DefaultCurrencyCode")
    VALUES
        (target_tenant_id, 'CUST-SEED-001', 'Sample Retail Customer',
         TRUE, FALSE, 'customer@example.com', NULL, NULL),
        (target_tenant_id, 'CUST-SEED-002', 'Sample Business Customer',
         TRUE, FALSE, 'business-customer@example.com', NULL, NULL),
        (target_tenant_id, 'SUP-SEED-001', 'Sample Office Supplier',
         FALSE, TRUE, 'office-supplier@example.com', NULL, NULL),
        (target_tenant_id, 'SUP-SEED-002', 'Sample Electronics Supplier',
         FALSE, TRUE, 'electronics-supplier@example.com', NULL, NULL)
    ON CONFLICT ("TenantId", "PartyNo") DO NOTHING;

    INSERT INTO "ItemCategories" ("TenantId", "Code", "Name")
    VALUES
        (target_tenant_id, 'OFFICE', 'Office Supplies'),
        (target_tenant_id, 'ELECTRONICS', 'Electronics'),
        (target_tenant_id, 'CONSUMABLES', 'Consumables')
    ON CONFLICT ("TenantId", "Code") DO NOTHING;

    INSERT INTO "Items"
        ("TenantId", "CategoryId", "BaseUnitCode", "Sku", "Name", "Description",
         "CostingMethod", "IsActive")
    SELECT
        target_tenant_id,
        category."Id",
        seed."BaseUnitCode",
        seed."Sku",
        seed."Name",
        seed."Description",
        seed."CostingMethod",
        TRUE
    FROM (VALUES
        ('PAPER-A4', 'A4 Copy Paper', '500-sheet pack of smooth white A4 paper for everyday printing.', 'OFFICE', 'EA', 'FIFO'),
        ('PEN-BLUE', 'Blue Ballpoint Pen', 'Reliable blue ballpoint pen for everyday writing.', 'OFFICE', 'EA', 'AVCO'),
        ('MOUSE-USB', 'USB Optical Mouse', 'Wired optical mouse with a responsive scroll wheel.', 'ELECTRONICS', 'EA', 'FIFO'),
        ('WATER-BOX', 'Bottled Water (Box)', 'Box of bottled drinking water for the office.', 'CONSUMABLES', 'BOX', 'AVCO'),
        ('NOTEBOOK-A5', 'A5 Ruled Notebook', 'Compact ruled notebook for notes and lists.', 'OFFICE', 'EA', 'FIFO'),
        ('STAPLER-STD', 'Standard Stapler', 'Desktop stapler for binding everyday documents.', 'OFFICE', 'EA', 'FIFO'),
        ('TAPE-CLEAR', 'Clear Adhesive Tape', 'Transparent adhesive tape for packing and office use.', 'OFFICE', 'EA', 'AVCO'),
        ('KEYBOARD-USB', 'USB Keyboard', 'Full-size wired keyboard with a standard USB connection.', 'ELECTRONICS', 'EA', 'FIFO'),
        ('HEADSET-USB', 'USB Headset', 'Wired headset with microphone for calls and meetings.', 'ELECTRONICS', 'EA', 'FIFO'),
        ('USB-CABLE-1M', 'USB Cable (1 m)', 'One-metre USB cable for charging and data transfer.', 'ELECTRONICS', 'EA', 'AVCO'),
        ('COFFEE-250G', 'Ground Coffee (250 g)', '250 g pack of ground coffee for a rich everyday brew.', 'CONSUMABLES', 'EA', 'AVCO'),
        ('TISSUE-BOX', 'Facial Tissue Box', 'Soft facial tissues in a convenient desktop box.', 'CONSUMABLES', 'BOX', 'AVCO')
    ) AS seed("Sku", "Name", "Description", "CategoryCode", "BaseUnitCode", "CostingMethod")
    JOIN "ItemCategories" AS category
      ON category."TenantId" = target_tenant_id
     AND category."Code" = seed."CategoryCode"
    WHERE TRUE
    ON CONFLICT ("TenantId", "Sku") DO UPDATE
    SET "Description" = EXCLUDED."Description"
    WHERE NULLIF(BTRIM("Items"."Description"), '') IS NULL;

    -- Seed illustrative company-specific selling prices. Fill prior NULL
    -- placeholders, but preserve any price already configured in Inventory.
    INSERT INTO "CompanyItemPrices"
        ("TenantId", "CompanyId", "ItemId", "UnitSellingPrice", "CurrencyCode")
    SELECT
        target_tenant_id,
        target_company_id,
        item."Id",
        seed."UnitSellingPrice",
        company."FunctionalCurrencyCode"
    FROM "Companies" AS company
    JOIN (VALUES
        ('PAPER-A4', 75.00::numeric),
        ('PEN-BLUE', 20.00::numeric),
        ('MOUSE-USB', 900.00::numeric),
        ('WATER-BOX', 300.00::numeric),
        ('NOTEBOOK-A5', 120.00::numeric),
        ('STAPLER-STD', 350.00::numeric),
        ('TAPE-CLEAR', 45.00::numeric),
        ('KEYBOARD-USB', 1100.00::numeric),
        ('HEADSET-USB', 1800.00::numeric),
        ('USB-CABLE-1M', 180.00::numeric),
        ('COFFEE-250G', 320.00::numeric),
        ('TISSUE-BOX', 95.00::numeric)
    ) AS seed("Sku", "UnitSellingPrice")
      ON TRUE
    JOIN "Items" AS item
      ON item."TenantId" = target_tenant_id
     AND item."Sku" = seed."Sku"
    WHERE company."TenantId" = target_tenant_id
      AND company."Id" = target_company_id
    ON CONFLICT ("TenantId", "CompanyId", "ItemId") DO UPDATE
    SET "UnitSellingPrice" = EXCLUDED."UnitSellingPrice",
        "CurrencyCode" = EXCLUDED."CurrencyCode"
    WHERE "CompanyItemPrices"."UnitSellingPrice" IS NULL;

    INSERT INTO "Warehouses" ("TenantId", "CompanyId", "Code", "Name")
    VALUES (target_tenant_id, target_company_id, 'MAIN', 'Main Warehouse')
    ON CONFLICT ("TenantId", "CompanyId", "Code") DO NOTHING;

    -- Seed opening stock movements and valuation layers only; no accounting
    -- voucher is created. Unit costs use the company's functional currency.
    WITH stock_seed("Sku", "Quantity", "UnitCost") AS (
        VALUES
            ('PAPER-A4', 100::numeric, 55.00::numeric),
            ('PEN-BLUE', 500::numeric, 12.00::numeric),
            ('MOUSE-USB', 40::numeric, 650.00::numeric),
            ('WATER-BOX', 80::numeric, 240.00::numeric),
            ('NOTEBOOK-A5', 80::numeric, 75.00::numeric),
            ('STAPLER-STD', 25::numeric, 240.00::numeric),
            ('TAPE-CLEAR', 80::numeric, 25.00::numeric),
            ('KEYBOARD-USB', 20::numeric, 800.00::numeric),
            ('HEADSET-USB', 15::numeric, 1300.00::numeric),
            ('USB-CABLE-1M', 50::numeric, 100.00::numeric),
            ('COFFEE-250G', 40::numeric, 240.00::numeric),
            ('TISSUE-BOX', 60::numeric, 60.00::numeric)
    ),
    inserted_movements AS (
        INSERT INTO "StockMovements"
            ("TenantId", "CompanyId", "ItemId", "WarehouseId", "MovementNumber",
             "MovementType", "MovementDate", "QuantityIn", "QuantityOut",
             "UnitCost", "TotalCost", "Revision")
        SELECT
            target_tenant_id,
            target_company_id,
            item."Id",
            warehouse."Id",
            'OPENING-SEED-' || stock_seed."Sku",
            'OpeningBalance',
            CURRENT_DATE,
            stock_seed."Quantity",
            0,
            stock_seed."UnitCost",
            stock_seed."Quantity" * stock_seed."UnitCost",
            0
        FROM stock_seed
        JOIN "Items" AS item
          ON item."TenantId" = target_tenant_id
         AND item."Sku" = stock_seed."Sku"
        JOIN "Warehouses" AS warehouse
          ON warehouse."TenantId" = target_tenant_id
         AND warehouse."CompanyId" = target_company_id
         AND warehouse."Code" = 'MAIN'
        WHERE TRUE
        ON CONFLICT ("TenantId", "CompanyId", "MovementNumber") DO NOTHING
        RETURNING
            "TenantId", "CompanyId", "Id", "ItemId", "WarehouseId",
            "QuantityIn", "UnitCost"
    )
    INSERT INTO "InventoryValuationLayers"
        ("TenantId", "CompanyId", "StockMovementId", "ItemId", "WarehouseId",
         "RemainingQuantity", "UnitCost", "Revision")
    SELECT
        "TenantId", "CompanyId", "Id", "ItemId", "WarehouseId",
        "QuantityIn", "UnitCost", 0
    FROM inserted_movements;

END;
$seed$;
