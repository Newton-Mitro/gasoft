using System.Text.Json;
using Finora.Application.Abstractions;
using Finora.Application.Billing;
using Finora.Application.Pos;
using Finora.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Finora.Infrastructure.Persistence;

public sealed class PosSettingsService(AppDbContext db, ICurrentTenant currentTenant)
    : IPosSettingsService
{
    public async Task<PosSettingsDto?> GetAsync(long companyId, CancellationToken cancellationToken)
    {
        var company = await db.Companies.AsNoTracking()
            .Where(item => item.Id == companyId)
            .Select(item => new { item.TenantId, item.Id })
            .SingleOrDefaultAsync(cancellationToken);
        if (company is null) return null;

        var settings = await db.PosSettings.AsNoTracking()
            .SingleOrDefaultAsync(item => item.CompanyId == companyId, cancellationToken);
        return await ToDtoAsync(settings, company.TenantId, companyId, cancellationToken);
    }

    public async Task<PosSettingsDto?> SaveAsync(
        long companyId,
        SavePosSettingsRequest request,
        CancellationToken cancellationToken)
    {
        var tenantId = currentTenant.TenantId;
        if (!tenantId.HasValue ||
            !await db.Companies.AnyAsync(company => company.Id == companyId, cancellationToken))
            return null;

        var settings = await db.PosSettings
            .SingleOrDefaultAsync(item => item.CompanyId == companyId, cancellationToken);
        var errors = new Dictionary<string, string[]>();
        await ValidateReferenceAsync(
            errors, "warehouseId", request.WarehouseId,
            "Select a warehouse belonging to this company.",
            db.Warehouses.AnyAsync(item =>
                item.Id == request.WarehouseId && item.CompanyId == companyId, cancellationToken));
        await ValidateReferenceAsync(
            errors, "journalId", request.JournalId,
            "Select an active journal belonging to this company.",
            db.Journals.AnyAsync(item =>
                item.Id == request.JournalId && item.CompanyId == companyId && item.IsActive, cancellationToken));
        await ValidateReferenceAsync(
            errors, "accountingPeriodId", request.AccountingPeriodId,
            "Select an open accounting period belonging to this company.",
            db.AccountingPeriods.AnyAsync(item =>
                item.Id == request.AccountingPeriodId &&
                item.CompanyId == companyId &&
                item.Status == "Open", cancellationToken));
        await ValidateAccountAsync(
            errors, "revenueAccountId", request.RevenueAccountId, companyId, "Revenue", cancellationToken);
        var shippingRevenueAccountId = request.ShippingRevenueAccountId ??
            await PosLedgerAccountDefaults.GetShippingRevenueAccountIdAsync(
                db, tenantId.Value, companyId, cancellationToken);
        await ValidateAccountAsync(
            errors, "shippingRevenueAccountId", shippingRevenueAccountId, companyId, "Revenue", cancellationToken);
        await ValidateAccountAsync(
            errors, "receivableAccountId", request.ReceivableAccountId, companyId, "Asset", cancellationToken);
        await ValidateAccountAsync(
            errors, "settlementAccountId", request.SettlementAccountId, companyId, "Asset", cancellationToken);
        await ValidateAccountAsync(
            errors, "cardSettlementAccountId", request.CardSettlementAccountId, companyId, "Asset", cancellationToken);
        await ValidateAccountAsync(
            errors, "bankTransferSettlementAccountId", request.BankTransferSettlementAccountId, companyId, "Asset", cancellationToken);
        await ValidateAccountAsync(
            errors, "mobileWalletSettlementAccountId", request.MobileWalletSettlementAccountId, companyId, "Asset", cancellationToken);
        await ValidateAccountAsync(
            errors, "otherSettlementAccountId", request.OtherSettlementAccountId, companyId, "Asset", cancellationToken);
        await ValidateAccountAsync(
            errors, "inventoryAccountId", request.InventoryAccountId, companyId, "Asset", cancellationToken);
        await ValidateAccountAsync(
            errors, "costOfGoodsSoldAccountId", request.CostOfGoodsSoldAccountId, companyId, "Expense", cancellationToken);
        await ValidateAccountAsync(
            errors, "loyaltyLiabilityAccountId", request.LoyaltyLiabilityAccountId, companyId, "Liability", cancellationToken);
        await ValidateAccountAsync(
            errors, "loyaltyExpenseAccountId", request.LoyaltyExpenseAccountId, companyId, "Expense", cancellationToken);

        if (request.TaxCodeId is not null)
        {
            if (request.TaxCodeId <= 0 ||
                !await db.TaxCodes.AnyAsync(code =>
                    code.Id == request.TaxCodeId &&
                    ((code.TenantId == null && code.CompanyId == null) ||
                     (code.TenantId == tenantId.Value && code.CompanyId == companyId)),
                    cancellationToken))
                errors["taxCodeId"] = ["Select a valid tax code for this company."];

            await ValidateAccountAsync(
                errors, "taxAccountId", request.TaxAccountId, companyId, "Liability", cancellationToken);
        }
        else if (request.TaxAccountId is not null)
        {
            errors["taxAccountId"] = ["Choose a tax code before selecting a tax liability account."];
        }

        var existingTaxMappings = settings is null
            ? []
            : JsonSerializer.Deserialize<TaxAccountMapping[]>(settings.TaxAccountsJson)
                ?? throw new InvalidOperationException("The saved POS tax account mappings are invalid.");
        var taxMappings = request.TaxAccounts ??
            (existingTaxMappings.Length > 0
                ? existingTaxMappings
                : await PosLedgerAccountDefaults.GetCanadianTaxAccountMappingsAsync(
                    db, tenantId.Value, companyId, cancellationToken));
        if (taxMappings.Count == 0)
        {
            taxMappings = await PosLedgerAccountDefaults.GetCanadianTaxAccountMappingsAsync(
                db, tenantId.Value, companyId, cancellationToken);
        }
        if (taxMappings.GroupBy(mapping => mapping.TaxCodeId).Any(group => group.Count() > 1))
            errors["taxAccounts"] = ["Provide only one liability account for each tax code."];
        for (var index = 0; index < taxMappings.Count; index++)
        {
            var mapping = taxMappings[index];
            var validCode = mapping.TaxCodeId > 0 &&
                await db.TaxCodes.AnyAsync(code =>
                    code.Id == mapping.TaxCodeId &&
                    ((code.TenantId == null && code.CompanyId == null) ||
                     (code.TenantId == tenantId.Value && code.CompanyId == companyId)),
                    cancellationToken);
            if (!validCode)
            {
                errors[$"taxAccounts[{index}].taxCodeId"] = ["Select a valid tax code for this company."];
                continue;
            }

            await ValidateAccountAsync(
                errors,
                $"taxAccounts[{index}].accountId",
                mapping.AccountId,
                companyId,
                "Liability",
                cancellationToken);
        }

        if (errors.Count != 0) throw new PosSettingsValidationException(errors);

        if (settings is null)
        {
            settings = new PosSettings { TenantId = tenantId.Value, CompanyId = companyId };
            db.PosSettings.Add(settings);
        }

        settings.WarehouseId = request.WarehouseId!.Value;
        settings.JournalId = request.JournalId!.Value;
        settings.AccountingPeriodId = request.AccountingPeriodId!.Value;
        settings.RevenueAccountId = request.RevenueAccountId!.Value;
        settings.ShippingRevenueAccountId = shippingRevenueAccountId!.Value;
        settings.ReceivableAccountId = request.ReceivableAccountId!.Value;
        settings.SettlementAccountId = request.SettlementAccountId!.Value;
        settings.CardSettlementAccountId = request.CardSettlementAccountId!.Value;
        settings.BankTransferSettlementAccountId = request.BankTransferSettlementAccountId!.Value;
        settings.MobileWalletSettlementAccountId = request.MobileWalletSettlementAccountId!.Value;
        settings.OtherSettlementAccountId = request.OtherSettlementAccountId!.Value;
        settings.TaxCodeId = request.TaxCodeId;
        settings.TaxAccountId = request.TaxAccountId;
        settings.TaxAccountsJson = JsonSerializer.Serialize(taxMappings);
        settings.InventoryAccountId = request.InventoryAccountId!.Value;
        settings.CostOfGoodsSoldAccountId = request.CostOfGoodsSoldAccountId!.Value;
        settings.LoyaltyLiabilityAccountId = request.LoyaltyLiabilityAccountId!.Value;
        settings.LoyaltyExpenseAccountId = request.LoyaltyExpenseAccountId!.Value;
        await db.SaveChangesAsync(cancellationToken);
        return await ToDtoAsync(settings, tenantId.Value, companyId, cancellationToken);
    }

    private async Task ValidateAccountAsync(
        IDictionary<string, string[]> errors,
        string field,
        long? accountId,
        long companyId,
        string accountType,
        CancellationToken cancellationToken)
    {
        if (accountId is null or <= 0 ||
            !await (
                from account in db.ChartOfAccounts
                join accountGroup in db.AccountGroups on new
                {
                    account.TenantId,
                    account.CompanyId,
                    Id = account.AccountGroupId
                } equals new
                {
                    accountGroup.TenantId,
                    accountGroup.CompanyId,
                    accountGroup.Id
                }
                where account.Id == accountId &&
                      account.CompanyId == companyId &&
                      account.IsActive &&
                      account.AllowPosting &&
                      accountGroup.AccountType == accountType
                select account.Id
            ).AnyAsync(cancellationToken))
        {
            errors[field] = [$"Select an active, postable {accountType.ToLowerInvariant()} account."];
        }
    }

    private static async Task ValidateReferenceAsync(
        IDictionary<string, string[]> errors,
        string field,
        long? value,
        string message,
        Task<bool> exists)
    {
        if (value is null or <= 0 || !await exists)
            errors[field] = [message];
    }

    private async Task<PosSettingsDto> ToDtoAsync(
        PosSettings? settings,
        long tenantId,
        long companyId,
        CancellationToken cancellationToken)
    {
        var featureSettings = await db.CommerceStoreSettings.AsNoTracking()
            .Where(item => item.CompanyId == companyId)
            .Select(item => new { item.TaxCalculationEnabled, item.LoyaltyEnabled })
            .SingleOrDefaultAsync(cancellationToken);
        var shippingRevenueAccountId = settings?.ShippingRevenueAccountId ??
            await PosLedgerAccountDefaults.GetShippingRevenueAccountIdAsync(
                db, tenantId, companyId, cancellationToken);
        var taxMappings = settings is null
            ? []
            : JsonSerializer.Deserialize<TaxAccountMapping[]>(settings.TaxAccountsJson)
                ?? throw new InvalidOperationException("The saved POS tax account mappings are invalid.");
        if (taxMappings.Length == 0)
        {
            taxMappings = (await PosLedgerAccountDefaults.GetCanadianTaxAccountMappingsAsync(
                db, tenantId, companyId, cancellationToken)).ToArray();
        }

        return settings is null
            ? new PosSettingsDto(
                null, null, null, null, null, null, null, null, null, null,
                null, null, null, null, null, null, taxMappings, shippingRevenueAccountId)
              {
                  TaxCalculationEnabled = featureSettings?.TaxCalculationEnabled ?? true,
                  LoyaltyEnabled = featureSettings?.LoyaltyEnabled ?? true
              }
            : new PosSettingsDto(
                settings.WarehouseId,
                settings.JournalId,
                settings.AccountingPeriodId,
                settings.RevenueAccountId,
                settings.ReceivableAccountId,
                settings.SettlementAccountId,
                settings.TaxCodeId,
                settings.TaxAccountId,
                settings.InventoryAccountId,
                settings.CostOfGoodsSoldAccountId,
                settings.CardSettlementAccountId,
                settings.BankTransferSettlementAccountId,
                settings.MobileWalletSettlementAccountId,
                settings.OtherSettlementAccountId,
                settings.LoyaltyLiabilityAccountId,
                settings.LoyaltyExpenseAccountId,
                taxMappings,
                shippingRevenueAccountId)
              {
                  TaxCalculationEnabled = featureSettings?.TaxCalculationEnabled ?? true,
                  LoyaltyEnabled = featureSettings?.LoyaltyEnabled ?? true
              };
    }
}
