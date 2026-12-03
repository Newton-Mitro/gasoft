using Gasoft.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using Gasoft.Application.Billing;

namespace Gasoft.Infrastructure.Persistence;

public static class CompanySetupSeeder
{
    private static readonly (string Code, string Name, string AccountType)[] AccountGroups =
    [
        ("ASSET", "Assets", "Asset"),
        ("LIABILITY", "Liabilities", "Liability"),
        ("EQUITY", "Equity", "Equity"),
        ("REVENUE", "Revenue", "Revenue"),
        ("EXPENSE", "Expenses", "Expense")
    ];

    private static readonly (string Code, string Name, string AccountType, string? CashFlowCategory)[] Accounts =
    [
        ("1000", "Cash and cash equivalents", "Asset", null),
        ("1010", "Petty cash", "Asset", null),
        ("1020", "Operating bank account", "Asset", null),
        ("1030", "Card settlement clearing", "Asset", null),
        ("1040", "Bank transfer clearing", "Asset", null),
        ("1050", "Mobile wallet clearing", "Asset", null),
        ("1060", "Other payment clearing", "Asset", null),
        ("1100", "Accounts receivable", "Asset", "WorkingCapitalAsset"),
        ("1200", "Inventory", "Asset", "WorkingCapitalAsset"),
        ("1300", "Recoverable tax", "Asset", "WorkingCapitalAsset"),
        ("1400", "Property, plant and equipment", "Asset", "Investing"),
        ("1450", "Furniture and equipment", "Asset", "Investing"),
        ("1490", "Accumulated depreciation", "Asset", null),
        ("1500", "Computer equipment", "Asset", "Investing"),
        ("1600", "Intangible assets", "Asset", "Investing"),
        ("2000", "Accounts payable", "Liability", "WorkingCapitalLiability"),
        ("2100", "Tax payable", "Liability", "WorkingCapitalLiability"),
        ("2110", "GST payable", "Liability", "WorkingCapitalLiability"),
        ("2120", "HST payable", "Liability", "WorkingCapitalLiability"),
        ("2130", "PST payable", "Liability", "WorkingCapitalLiability"),
        ("2140", "QST payable", "Liability", "WorkingCapitalLiability"),
        ("2150", "RST payable", "Liability", "WorkingCapitalLiability"),
        ("2200", "Loans payable", "Liability", "Financing"),
        ("2300", "Accrued expenses", "Liability", "WorkingCapitalLiability"),
        ("2400", "Deferred revenue", "Liability", "WorkingCapitalLiability"),
        ("2500", "Loyalty points liability", "Liability", "WorkingCapitalLiability"),
        ("3000", "Opening balance equity", "Equity", "Financing"),
        ("3100", "Retained earnings", "Equity", "Financing"),
        ("3200", "Owner contributions", "Equity", "Financing"),
        ("4000", "Sales revenue", "Revenue", "Operating"),
        ("4100", "Service revenue", "Revenue", "Operating"),
        ("4200", "Other operating income", "Revenue", "Operating"),
        ("4300", "Shipping and delivery revenue", "Revenue", "Operating"),
        ("5000", "Cost of goods sold", "Expense", "Operating"),
        ("6000", "General expenses", "Expense", "Operating"),
        ("6100", "Inventory adjustments", "Expense", null),
        ("6150", "Loyalty rewards expense", "Expense", "Operating"),
        ("6200", "Depreciation expense", "Expense", "NonCashAdjustment"),
        ("6300", "Interest expense", "Expense", "Operating"),
        ("6400", "Salaries and wages", "Expense", "Operating"),
        ("6500", "Rent and occupancy", "Expense", "Operating"),
        ("6600", "Utilities", "Expense", "Operating"),
        ("6700", "Insurance", "Expense", "Operating"),
        ("6800", "Professional fees", "Expense", "Operating"),
        ("6900", "Bank charges", "Expense", "Operating"),
        ("7000", "Income tax expense", "Expense", "Operating")
    ];

    public static async Task SeedLedgerDefaultsAsync(
        AppDbContext db,
        long tenantId,
        long companyId,
        CancellationToken cancellationToken)
    {
        var existingGroups = await db.AccountGroups
            .IgnoreQueryFilters()
            .Where(item => item.TenantId == tenantId && item.CompanyId == companyId)
            .ToListAsync(cancellationToken);
        var groupsToAdd = AccountGroups
            .Where(seed => existingGroups.All(existing => existing.Code != seed.Code))
            .Select(group => new AccountGroup
            {
                TenantId = tenantId,
                CompanyId = companyId,
                Code = group.Code,
                Name = group.Name,
                AccountType = group.AccountType,
                NormalBalance = group.AccountType is "Asset" or "Expense" ? "Debit" : "Credit"
            })
            .ToArray();
        db.AccountGroups.AddRange(groupsToAdd);

        var existingJournals = await db.Journals
            .IgnoreQueryFilters()
            .Where(item => item.TenantId == tenantId && item.CompanyId == companyId)
            .ToListAsync(cancellationToken);
        var journalsToAdd = GetDefaultJournals(tenantId, companyId)
            .Where(seed => existingJournals.All(existing => existing.Code != seed.Code))
            .ToArray();
        db.Journals.AddRange(journalsToAdd);

        await db.SaveChangesAsync(cancellationToken);

        var groupsByCode = existingGroups.Concat(groupsToAdd)
            .ToDictionary(group => group.Code, StringComparer.Ordinal);
        var groupsByType = AccountGroups.ToDictionary(
            group => group.AccountType,
            group => groupsByCode[group.Code]);
        var existingAccountCodes = await db.ChartOfAccounts
            .IgnoreQueryFilters()
            .Where(item => item.TenantId == tenantId && item.CompanyId == companyId)
            .Select(item => item.Code)
            .ToListAsync(cancellationToken);
        var accountsToAdd = Accounts
            .Where(seed => !existingAccountCodes.Contains(seed.Code, StringComparer.Ordinal))
            .Select(account => new ChartOfAccount
            {
                TenantId = tenantId,
                CompanyId = companyId,
                AccountGroupId = groupsByType[account.AccountType].Id,
                Code = account.Code,
                Name = account.Name,
                AllowPosting = true,
                IsActive = true,
                CashFlowCategory = account.CashFlowCategory
            })
            .ToArray();
        db.ChartOfAccounts.AddRange(accountsToAdd);
        await db.SaveChangesAsync(cancellationToken);

        var posSettings = await db.PosSettings.IgnoreQueryFilters()
            .SingleOrDefaultAsync(
                item => item.TenantId == tenantId && item.CompanyId == companyId,
                cancellationToken);
        if (posSettings is not null)
        {
            var changed = false;
            if (posSettings.ShippingRevenueAccountId is null)
            {
                var shippingRevenueAccountId = await PosLedgerAccountDefaults.GetShippingRevenueAccountIdAsync(
                    db, tenantId, companyId, cancellationToken);
                if (shippingRevenueAccountId.HasValue)
                {
                    posSettings.ShippingRevenueAccountId = shippingRevenueAccountId.Value;
                    changed = true;
                }
            }

            var existingTaxMappings = JsonSerializer.Deserialize<TaxAccountMapping[]>(posSettings.TaxAccountsJson)
                ?? throw new InvalidOperationException("The saved POS tax account mappings are invalid.");
            if (existingTaxMappings.Length == 0)
            {
                var defaults = await PosLedgerAccountDefaults.GetCanadianTaxAccountMappingsAsync(
                    db, tenantId, companyId, cancellationToken);
                if (defaults.Count > 0)
                {
                    posSettings.TaxAccountsJson = JsonSerializer.Serialize(defaults);
                    changed = true;
                }
            }

            if (changed) await db.SaveChangesAsync(cancellationToken);
        }
    }

    public static async Task<int> SeedExistingCompaniesAsync(
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        var companies = await db.Companies
            .IgnoreQueryFilters()
            .OrderBy(item => item.Id)
            .Select(item => new { item.Id, item.TenantId })
            .ToArrayAsync(cancellationToken);
        var seededCompanyCount = 0;
        foreach (var company in companies)
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            if (db.Database.IsNpgsql())
            {
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"SELECT 1 FROM \"Companies\" WHERE \"Id\" = {company.Id} FOR UPDATE",
                    cancellationToken);
            }

            if (!await db.Companies.IgnoreQueryFilters()
                    .AnyAsync(item => item.Id == company.Id, cancellationToken))
            {
                await transaction.RollbackAsync(cancellationToken);
                continue;
            }

            await SeedLedgerDefaultsAsync(db, company.TenantId, company.Id, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            seededCompanyCount++;
        }

        return seededCompanyCount;
    }

    private static Journal[] GetDefaultJournals(long tenantId, long companyId) =>
    [
        new()
        {
            TenantId = tenantId,
            CompanyId = companyId,
            Code = "GEN",
            Name = "General journal",
            JournalType = "General"
        },
        new()
        {
            TenantId = tenantId,
            CompanyId = companyId,
            Code = "SALES",
            Name = "Sales journal",
            JournalType = "Sales"
        },
        new()
        {
            TenantId = tenantId,
            CompanyId = companyId,
            Code = "PURCHASE",
            Name = "Purchase journal",
            JournalType = "Purchase"
        },
        new()
        {
            TenantId = tenantId,
            CompanyId = companyId,
            Code = "BANK",
            Name = "Bank journal",
            JournalType = "Bank"
        },
        new()
        {
            TenantId = tenantId,
            CompanyId = companyId,
            Code = "CASHREC",
            Name = "Cash receipts journal",
            JournalType = "Cash"
        },
        new()
        {
            TenantId = tenantId,
            CompanyId = companyId,
            Code = "CASHPAY",
            Name = "Cash payments journal",
            JournalType = "Cash"
        }
    ];
}
