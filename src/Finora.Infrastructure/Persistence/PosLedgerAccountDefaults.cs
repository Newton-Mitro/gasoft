using Finora.Application.Billing;
using Microsoft.EntityFrameworkCore;

namespace Finora.Infrastructure.Persistence;

internal static class PosLedgerAccountDefaults
{
    private static readonly IReadOnlyDictionary<string, string> CanadianTaxAccountCodes =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["GST"] = "2110",
            ["HST"] = "2120",
            ["PST"] = "2130",
            ["RST"] = "2150",
            ["QST"] = "2140"
        };

    public static Task<long?> GetShippingRevenueAccountIdAsync(
        AppDbContext db,
        long tenantId,
        long companyId,
        CancellationToken cancellationToken) =>
        GetAccountIdByCodeAsync(db, tenantId, companyId, "4300", "Revenue", cancellationToken);

    public static async Task<IReadOnlyList<TaxAccountMapping>> GetCanadianTaxAccountMappingsAsync(
        AppDbContext db,
        long tenantId,
        long companyId,
        CancellationToken cancellationToken)
    {
        var country = await db.Companies.IgnoreQueryFilters()
            .Where(company => company.TenantId == tenantId && company.Id == companyId)
            .Select(company => company.Country)
            .SingleOrDefaultAsync(cancellationToken);
        if (country?.Trim().ToUpperInvariant() is not ("CA" or "CAN" or "CANADA"))
            return [];

        var taxCodes = await (
            from code in db.TaxCodes.IgnoreQueryFilters()
            join jurisdiction in db.TaxJurisdictions.IgnoreQueryFilters()
                on code.JurisdictionId equals jurisdiction.Id
            where jurisdiction.CountryCode == "CA" &&
                  ((code.TenantId == null && code.CompanyId == null) ||
                   (code.TenantId == tenantId && code.CompanyId == companyId))
            select new { code.Id, code.TaxType })
            .ToArrayAsync(cancellationToken);

        var accountCodes = taxCodes
            .Select(code => CanadianTaxAccountCodes.GetValueOrDefault(code.TaxType))
            .OfType<string>()
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        if (accountCodes.Length == 0) return [];

        var accounts = await (
            from account in db.ChartOfAccounts.IgnoreQueryFilters()
            join accountGroup in db.AccountGroups.IgnoreQueryFilters()
                on new { account.TenantId, account.CompanyId, Id = account.AccountGroupId }
                equals new { accountGroup.TenantId, accountGroup.CompanyId, accountGroup.Id }
            where account.TenantId == tenantId &&
                  account.CompanyId == companyId &&
                  accountCodes.Contains(account.Code) &&
                  account.IsActive &&
                  account.AllowPosting &&
                  accountGroup.AccountType == "Liability"
            select new { account.Code, account.Id })
            .ToDictionaryAsync(account => account.Code, account => account.Id, cancellationToken);

        return taxCodes
            .Where(code => CanadianTaxAccountCodes.TryGetValue(code.TaxType, out var accountCode) &&
                           accounts.ContainsKey(accountCode))
            .Select(code => new TaxAccountMapping(
                code.Id,
                accounts[CanadianTaxAccountCodes[code.TaxType]]))
            .ToArray();
    }

    private static async Task<long?> GetAccountIdByCodeAsync(
        AppDbContext db,
        long tenantId,
        long companyId,
        string code,
        string accountType,
        CancellationToken cancellationToken) =>
        await (
            from account in db.ChartOfAccounts.IgnoreQueryFilters()
            join accountGroup in db.AccountGroups.IgnoreQueryFilters()
                on new { account.TenantId, account.CompanyId, Id = account.AccountGroupId }
                equals new { accountGroup.TenantId, accountGroup.CompanyId, accountGroup.Id }
            where account.TenantId == tenantId &&
                  account.CompanyId == companyId &&
                  account.Code == code &&
                  account.IsActive &&
                  account.AllowPosting &&
                  accountGroup.AccountType == accountType
            select (long?)account.Id)
            .SingleOrDefaultAsync(cancellationToken);
}
