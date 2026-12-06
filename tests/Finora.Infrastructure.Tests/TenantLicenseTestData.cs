using Finora.Application.Abstractions;
using Finora.Domain.Entities;
using Finora.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Finora.Infrastructure.Tests;

internal static class TenantLicenseTestData
{
    public static async Task SeedCatalogAsync(AppDbContext db)
    {
        var existingCodes = await db.LicensePlans.Select(plan => plan.Code).ToListAsync();
        var plans = new[]
        {
            new LicensePlan
            {
                Code = "TRIAL", Name = "Trial", MaxCompanies = 2, MaxActiveMembers = 2,
                BillingTerm = "Trial", TrialDays = 14
            },
            new LicensePlan
            {
                Code = "FREE", Name = "Free", MaxCompanies = 1, MaxActiveMembers = 2,
                BillingTerm = "Perpetual"
            },
            new LicensePlan
            {
                Code = "ENTERPRISE", Name = "Enterprise", BillingTerm = "Contract"
            },
            new LicensePlan
            {
                Code = "STARTER", Name = "Starter", MaxCompanies = 3, MaxActiveMembers = 5,
                BillingTerm = "MonthlyOrAnnual"
            }
        };
        db.LicensePlans.AddRange(plans.Where(plan => !existingCodes.Contains(plan.Code)));
        await db.SaveChangesAsync();
    }

    public static async Task SeedLicenseAsync(
        AppDbContext db,
        long tenantId,
        string planCode,
        int? companyLimit,
        int? memberLimit)
    {
        await SeedCatalogAsync(db);
        var now = DateTimeOffset.UtcNow;
        db.TenantLicenses.Add(new TenantLicense
        {
            TenantId = tenantId,
            PlanCode = planCode,
            Status = "Active",
            StartsAt = now,
            CompanyLimitOverride = companyLimit,
            ActiveMemberLimitOverride = memberLimit,
            UpdatedAt = now,
            Version = 1
        });
        await db.SaveChangesAsync();
    }

    public static TenantLicenseService CreateService(AppDbContext db, ICurrentTenant currentTenant) =>
        new(db, currentTenant, TimeProvider.System);
}
