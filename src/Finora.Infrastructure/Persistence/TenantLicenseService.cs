using System.Text.Json;
using Finora.Application.Abstractions;
using Finora.Application.Common;
using Finora.Application.Licensing;
using Finora.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Finora.Infrastructure.Persistence;

public sealed class TenantLicenseService(
    AppDbContext db,
    ICurrentTenant currentTenant,
    TimeProvider timeProvider) : ITenantLicenseService
{
    private static readonly TimeSpan PaidGracePeriod = TimeSpan.FromDays(7);

    public async Task<TenantLicenseSummaryDto> GetSummaryAsync(
        long tenantId,
        CancellationToken cancellationToken)
    {
        var license = await db.TenantLicenses.IgnoreQueryFilters()
            .AsNoTracking()
            .SingleOrDefaultAsync(item => item.TenantId == tenantId, cancellationToken)
            ?? throw new InvalidOperationException(
                $"Tenant {tenantId} has no license record. Apply the licensing migration or contact support.");
        var plan = await db.LicensePlans.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Code == license.PlanCode, cancellationToken)
            ?? throw new InvalidOperationException(
                $"License plan '{license.PlanCode}' for tenant {tenantId} is missing.");
        var freePlan = await db.LicensePlans.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Code == "FREE", cancellationToken)
            ?? throw new InvalidOperationException(
                "Required fallback plan 'FREE' is missing. Apply the licensing migration or contact support.");

        var companyUsage = await db.Companies.IgnoreQueryFilters()
            .CountAsync(item => item.TenantId == tenantId, cancellationToken);
        var memberUsage = await db.TenantUsers.IgnoreQueryFilters()
            .CountAsync(item => item.TenantId == tenantId && item.IsActive, cancellationToken);
        var now = timeProvider.GetUtcNow();
        var effective = ResolveEffectiveLicense(license, plan, freePlan, now);
        int? daysUntilExpiry = license.ExpiresAt is DateTimeOffset expiry
            ? DateOnly.FromDateTime(expiry.UtcDateTime).DayNumber -
              DateOnly.FromDateTime(now.UtcDateTime).DayNumber
            : null;

        return new TenantLicenseSummaryDto(
            effective.Plan.Code,
            effective.Plan.Name,
            effective.Status,
            license.StartsAt,
            license.ExpiresAt,
            effective.GraceEndsAt,
            companyUsage,
            effective.CompanyLimit,
            memberUsage,
            effective.MemberLimit,
            IsOverQuota(companyUsage, effective.CompanyLimit) ||
            IsOverQuota(memberUsage, effective.MemberLimit),
            effective.Plan.MonthlyPriceMinorUnits,
            effective.Plan.AnnualPriceMinorUnits,
            effective.Plan.PriceCurrencyCode,
            daysUntilExpiry);
    }

    public async Task LockQuotaChangeAsync(long tenantId, CancellationToken cancellationToken)
    {
        if (!db.Database.IsRelational()) return;

        var lockId = tenantId ^ 0x4C4943454E53454C;
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock({lockId})",
            cancellationToken);
    }

    public async Task EnsureCompanyCapacityAsync(long tenantId, CancellationToken cancellationToken)
    {
        var summary = await GetSummaryAsync(tenantId, cancellationToken);
        if (summary.CompanyLimit is int limit && summary.CompanyUsage >= limit)
        {
            await RecordQuotaDenialAsync(
                tenantId, "companies", summary.CompanyUsage, limit, cancellationToken);
            throw new LicenseLimitExceededException("companies", summary.CompanyUsage, limit);
        }
    }

    public async Task EnsureActiveMemberCapacityAsync(
        long tenantId,
        CancellationToken cancellationToken)
    {
        var summary = await GetSummaryAsync(tenantId, cancellationToken);
        if (summary.ActiveMemberLimit is int limit && summary.ActiveMemberUsage >= limit)
        {
            await RecordQuotaDenialAsync(
                tenantId, "activeMembers", summary.ActiveMemberUsage, limit, cancellationToken);
            throw new LicenseLimitExceededException("activeMembers", summary.ActiveMemberUsage, limit);
        }
    }

    public async Task<IReadOnlyList<LicensePlanDto>> GetPlansAsync(CancellationToken cancellationToken) =>
        await db.LicensePlans.AsNoTracking()
            .OrderBy(plan => plan.Code)
            .Select(plan => new LicensePlanDto(
                plan.Code,
                plan.Name,
                plan.MaxCompanies,
                plan.MaxActiveMembers,
                plan.BillingTerm,
                plan.TrialDays,
                plan.IsAvailable,
                plan.MonthlyPriceMinorUnits,
                plan.AnnualPriceMinorUnits,
                plan.PriceCurrencyCode))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<PlatformTenantLicenseDto>> GetPlatformTenantsAsync(
        CancellationToken cancellationToken)
    {
        var tenants = await db.Tenants.IgnoreQueryFilters().AsNoTracking()
            .OrderBy(tenant => tenant.Name)
            .ThenBy(tenant => tenant.Id)
            .Select(tenant => new { tenant.Id, tenant.Name, tenant.Slug })
            .ToListAsync(cancellationToken);
        var result = new List<PlatformTenantLicenseDto>(tenants.Count);
        foreach (var tenant in tenants)
        {
            result.Add(new PlatformTenantLicenseDto(
                tenant.Id,
                tenant.Name,
                tenant.Slug,
                await GetSummaryAsync(tenant.Id, cancellationToken)));
        }

        return result;
    }

    public async Task<PagedResultDto<PlatformTenantLicenseDto>> GetPlatformTenantsPageAsync(
        int page,
        int pageSize,
        string? search,
        CancellationToken cancellationToken)
    {
        var tenants = db.Tenants.IgnoreQueryFilters().AsNoTracking();
        var term = search?.Trim().ToLowerInvariant();
        if (!string.IsNullOrEmpty(term))
        {
            var matchesTenantId = long.TryParse(term, out var tenantId);
            tenants = tenants.Where(tenant =>
                tenant.Name.ToLower().Contains(term) ||
                tenant.Slug.ToLower().Contains(term) ||
                (matchesTenantId && tenant.Id == tenantId));
        }

        var pageResult = await PagedQuery.ToPageAsync(
            tenants.OrderBy(tenant => tenant.Name).ThenBy(tenant => tenant.Id),
            page,
            pageSize,
            tenant => new TenantPageRow(tenant.Id, tenant.Name, tenant.Slug),
            cancellationToken);
        var result = new List<PlatformTenantLicenseDto>(pageResult.Items.Count);
        foreach (var tenant in pageResult.Items)
        {
            result.Add(new PlatformTenantLicenseDto(
                tenant.Id,
                tenant.Name,
                tenant.Slug,
                await GetSummaryAsync(tenant.Id, cancellationToken)));
        }

        return new PagedResultDto<PlatformTenantLicenseDto>(
            result,
            pageResult.Page,
            pageResult.PageSize,
            pageResult.TotalCount,
            pageResult.TotalPages);
    }

    public async Task<PagedResultDto<PlatformLicensePaymentDto>> GetPlatformLicensePaymentsPageAsync(
        int page,
        int pageSize,
        string? search,
        string? status,
        CancellationToken cancellationToken)
    {
        var payments =
            from payment in db.TenantLicensePayments.IgnoreQueryFilters().AsNoTracking()
            join tenant in db.Tenants.IgnoreQueryFilters().AsNoTracking()
                on payment.TenantId equals tenant.Id
            join plan in db.LicensePlans.IgnoreQueryFilters().AsNoTracking()
                on payment.PlanCode equals plan.Code
            select new { Payment = payment, Tenant = tenant, Plan = plan };

        var term = search?.Trim().ToLowerInvariant();
        if (!string.IsNullOrEmpty(term))
        {
            var matchesId = long.TryParse(term, out var id);
            payments = payments.Where(item =>
                item.Tenant.Name.ToLower().Contains(term) ||
                item.Tenant.Slug.ToLower().Contains(term) ||
                item.Payment.TransactionId.ToLower().Contains(term) ||
                (item.Payment.GatewayTransactionId != null &&
                 item.Payment.GatewayTransactionId.ToLower().Contains(term)) ||
                item.Payment.PlanCode.ToLower().Contains(term) ||
                item.Plan.Name.ToLower().Contains(term) ||
                item.Payment.Status.ToLower().Contains(term) ||
                (matchesId && (item.Payment.Id == id || item.Payment.TenantId == id)));
        }

        var normalizedStatus = status?.Trim().ToLowerInvariant();
        if (!string.IsNullOrEmpty(normalizedStatus))
            payments = payments.Where(item => item.Payment.Status.ToLower() == normalizedStatus);

        return await PagedQuery.ToPageAsync(
            payments.OrderByDescending(item => item.Payment.CreatedAt)
                .ThenByDescending(item => item.Payment.Id),
            page,
            pageSize,
            item => new PlatformLicensePaymentDto(
                item.Payment.Id,
                item.Payment.TenantId,
                item.Tenant.Name,
                item.Tenant.Slug,
                item.Payment.UserId,
                item.Payment.TransactionId,
                item.Payment.PlanCode,
                item.Plan.Name,
                item.Payment.BillingTerm,
                item.Payment.Amount,
                item.Payment.CurrencyCode,
                item.Payment.Status,
                item.Payment.GatewayTransactionId,
                item.Payment.ValidationId,
                item.Payment.CreatedAt,
                item.Payment.UpdatedAt),
            cancellationToken);
    }

    public async Task<PlatformTenantLicenseDto> AssignAsync(
        long tenantId,
        long actorUserId,
        AssignTenantLicenseRequest request,
        CancellationToken cancellationToken)
    {
        var planCode = request.PlanCode?.Trim().ToUpperInvariant() ?? string.Empty;
        var plan = await db.LicensePlans.SingleOrDefaultAsync(
            item => item.Code == planCode && item.IsAvailable,
            cancellationToken);
        if (plan is null) throw new LicensePlanNotFoundException(planCode);

        var now = timeProvider.GetUtcNow();
        var errors = new Dictionary<string, string[]>();
        ValidateOverrides(errors, request.CompanyLimitOverride, "companyLimitOverride");
        ValidateOverrides(errors, request.ActiveMemberLimitOverride, "activeMemberLimitOverride");

        var term = NormalizeTerm(request.Term);
        DateTimeOffset? expiresAt = null;
        if (plan.Code == "TRIAL")
        {
            if (request.CompanyLimitOverride.HasValue || request.ActiveMemberLimitOverride.HasValue)
                errors["limits"] = ["Trial limits cannot be overridden."];
            if (request.ExpiresAt.HasValue || term is not null)
                errors["term"] = ["Trial duration is fixed at 14 days."];
        }
        else if (plan.Code is "STARTER" or "BUSINESS")
        {
            if (term is not ("Monthly" or "Annual"))
                errors["term"] = ["Choose Monthly or Annual for this plan."];
            if (request.ExpiresAt.HasValue)
                errors["expiresAt"] = ["Starter and Business expiry is calculated from the selected term."];
        }
        else if (plan.Code == "ENTERPRISE")
        {
            if (term != "Contract")
                errors["term"] = ["Enterprise licenses require the Contract term."];
            if (request.ExpiresAt is not DateTimeOffset contractExpiry || contractExpiry <= now)
                errors["expiresAt"] = ["Enter a future contract expiry date in UTC."];
            else
                expiresAt = request.ExpiresAt.Value.ToUniversalTime();
        }
        else if (plan.Code == "FREE")
        {
            if (term is not null and not "Perpetual")
                errors["term"] = ["Free licenses do not expire."];
            if (request.ExpiresAt.HasValue)
                errors["expiresAt"] = ["Free licenses do not expire."];
        }
        else
        {
            errors["planCode"] = ["This plan cannot be assigned through the platform license workflow."];
        }

        if (errors.Count != 0) throw new LicenseAssignmentValidationException(errors);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await LockQuotaChangeAsync(tenantId, cancellationToken);
        var tenantExists = await db.Tenants.IgnoreQueryFilters()
            .AnyAsync(item => item.Id == tenantId, cancellationToken);
        if (!tenantExists) throw new LicenseTenantNotFoundException(tenantId);

        var license = await db.TenantLicenses.IgnoreQueryFilters()
            .SingleOrDefaultAsync(item => item.TenantId == tenantId, cancellationToken);
        if (license is null)
            throw new InvalidOperationException(
                $"Tenant {tenantId} has no license record. Apply the licensing migration or contact support.");

        if (plan.Code == "TRIAL" && license.TrialStartedAt.HasValue)
            throw new TrialAlreadyUsedException();

        var previousPlan = license.PlanCode;
        var previousStatus = license.Status;
        var previousExpiry = license.ExpiresAt;
        int? renewalDay = null;
        if (plan.Code == "TRIAL")
        {
            license.TrialStartedAt = now;
            expiresAt = now.AddDays(plan.TrialDays ?? 14);
        }
        else if (plan.Code is "STARTER" or "BUSINESS")
        {
            var continuesCurrentTerm = license.PlanCode == plan.Code &&
                                       license.BillingTerm == term &&
                                       license.ExpiresAt > now;
            var startsFrom = continuesCurrentTerm ? license.ExpiresAt!.Value : now;
            renewalDay = continuesCurrentTerm
                ? license.RenewalDay ?? startsFrom.Day
                : now.Day;
            expiresAt = TenantLicenseBilling.AddTerm(startsFrom, term!, renewalDay.Value);
        }

        license.PlanCode = plan.Code;
        license.Status = request.Suspended ? "Suspended" : plan.Code == "TRIAL" ? "Trial" : "Active";
        license.StartsAt = now;
        license.ExpiresAt = expiresAt;
        license.CompanyLimitOverride = request.CompanyLimitOverride;
        license.ActiveMemberLimitOverride = request.ActiveMemberLimitOverride;
        license.BillingTerm = plan.Code switch
        {
            "TRIAL" => "Trial",
            "FREE" => "Perpetual",
            "STARTER" or "BUSINESS" => term,
            "ENTERPRISE" => "Contract",
            _ => null
        };
        license.RenewalDay = renewalDay;
        license.UpdatedAt = now;
        license.UpdatedByUserId = actorUserId;
        license.Version++;

        db.AuditLogs.Add(new AuditLog
        {
            TenantId = tenantId,
            ActorUserId = actorUserId,
            Action = "LicenseAssigned",
            EntityType = nameof(TenantLicense),
            EntityId = tenantId.ToString(),
            DetailsJson = JsonSerializer.Serialize(new
            {
                previousPlan,
                previousStatus,
                previousExpiry,
                planCode = license.PlanCode,
                status = license.Status,
                expiresAt = license.ExpiresAt,
                license.BillingTerm,
                license.RenewalDay,
                license.CompanyLimitOverride,
                license.ActiveMemberLimitOverride
            }),
            CreatedAt = now
        });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        var tenant = await db.Tenants.IgnoreQueryFilters().AsNoTracking()
            .Where(item => item.Id == tenantId)
            .Select(item => new { item.Name, item.Slug })
            .SingleAsync(cancellationToken);
        return new PlatformTenantLicenseDto(
            tenantId,
            tenant.Name,
            tenant.Slug,
            await GetSummaryAsync(tenantId, cancellationToken));
    }

    public async Task<LicensePlanDto> UpdatePlanPricingAsync(
        string planCode,
        long actorUserId,
        UpdateLicensePlanPricingRequest request,
        CancellationToken cancellationToken)
    {
        var normalizedCode = planCode.Trim().ToUpperInvariant();
        var plan = await db.LicensePlans.SingleOrDefaultAsync(
            item => item.Code == normalizedCode,
            cancellationToken)
            ?? throw new LicensePlanNotFoundException(normalizedCode);
        var errors = new Dictionary<string, string[]>();
        const long maximumSafeJavaScriptInteger = 9_007_199_254_740_991;
        if (request.MonthlyPriceMinorUnits is < 0 or > maximumSafeJavaScriptInteger ||
            request.AnnualPriceMinorUnits is < 0 or > maximumSafeJavaScriptInteger)
            errors["price"] = ["Prices must be zero or a safely representable positive number of minor currency units."];

        var currency = request.PriceCurrencyCode?.Trim().ToUpperInvariant();
        if ((request.MonthlyPriceMinorUnits.HasValue || request.AnnualPriceMinorUnits.HasValue) &&
            (currency is null || currency.Length != 3 || currency.Any(character => character is < 'A' or > 'Z')))
            errors["priceCurrencyCode"] = ["A three-letter currency code is required when a price is configured."];
        if (!request.MonthlyPriceMinorUnits.HasValue && !request.AnnualPriceMinorUnits.HasValue &&
            currency is not null)
            errors["priceCurrencyCode"] = ["Currency must be empty when no prices are configured."];
        if (errors.Count != 0) throw new LicenseAssignmentValidationException(errors);

        var now = timeProvider.GetUtcNow();
        var previous = new
        {
            plan.MonthlyPriceMinorUnits,
            plan.AnnualPriceMinorUnits,
            plan.PriceCurrencyCode
        };
        plan.MonthlyPriceMinorUnits = request.MonthlyPriceMinorUnits;
        plan.AnnualPriceMinorUnits = request.AnnualPriceMinorUnits;
        plan.PriceCurrencyCode = currency;
        db.AuditLogs.Add(new AuditLog
        {
            TenantId = currentTenant.TenantId,
            ActorUserId = actorUserId,
            Action = "LicensePricingUpdated",
            EntityType = nameof(LicensePlan),
            EntityId = plan.Code,
            DetailsJson = JsonSerializer.Serialize(new
            {
                previous,
                monthlyPriceMinorUnits = plan.MonthlyPriceMinorUnits,
                annualPriceMinorUnits = plan.AnnualPriceMinorUnits,
                plan.PriceCurrencyCode
            }),
            CreatedAt = now
        });
        await db.SaveChangesAsync(cancellationToken);
        return ToDto(plan);
    }

    public async Task<LicensePlanDto> UpdatePlanAsync(
        string planCode,
        long actorUserId,
        UpdateLicensePlanRequest request,
        CancellationToken cancellationToken)
    {
        var normalizedCode = planCode.Trim().ToUpperInvariant();
        var plan = await db.LicensePlans.SingleOrDefaultAsync(
            item => item.Code == normalizedCode,
            cancellationToken)
            ?? throw new LicensePlanNotFoundException(normalizedCode);
        var name = request.Name.Trim();
        var errors = new Dictionary<string, string[]>();
        if (name.Length is < 1 or > 100)
            errors["name"] = ["Plan name is required and must be no more than 100 characters."];
        if (request.MaxCompanies is <= 0)
            errors["maxCompanies"] = ["Company limit must be greater than zero or left unlimited."];
        if (request.MaxActiveMembers is <= 0)
            errors["maxActiveMembers"] = ["Active-member limit must be greater than zero or left unlimited."];
        if (plan.Code == "TRIAL")
        {
            if (request.TrialDays is <= 0 or > 365)
                errors["trialDays"] = ["Trial duration must be between 1 and 365 days."];
            if (!request.IsAvailable)
                errors["isAvailable"] = ["The Trial plan must remain available for new workspace registrations."];
            if (request.MaxCompanies is null or <= 0)
                errors["maxCompanies"] = ["Trial plans must allow at least one company."];
            if (request.MaxActiveMembers is null or <= 0)
                errors["maxActiveMembers"] = ["Trial plans must allow at least one active member."];
        }
        else if (request.TrialDays.HasValue)
        {
            errors["trialDays"] = ["Only Trial plans can have a trial duration."];
        }
        if (errors.Count != 0) throw new LicenseAssignmentValidationException(errors);

        var now = timeProvider.GetUtcNow();
        var previous = new
        {
            plan.Name,
            plan.MaxCompanies,
            plan.MaxActiveMembers,
            plan.TrialDays,
            plan.IsAvailable
        };
        plan.Name = name;
        plan.MaxCompanies = request.MaxCompanies;
        plan.MaxActiveMembers = request.MaxActiveMembers;
        plan.TrialDays = request.TrialDays;
        plan.IsAvailable = request.IsAvailable;
        db.AuditLogs.Add(new AuditLog
        {
            TenantId = currentTenant.TenantId,
            ActorUserId = actorUserId,
            Action = "LicensePlanUpdated",
            EntityType = nameof(LicensePlan),
            EntityId = plan.Code,
            DetailsJson = JsonSerializer.Serialize(new
            {
                previous = new
                {
                    name = previous.Name,
                    maxCompanies = previous.MaxCompanies,
                    maxActiveMembers = previous.MaxActiveMembers,
                    trialDays = previous.TrialDays,
                    isAvailable = previous.IsAvailable
                },
                name = plan.Name,
                maxCompanies = plan.MaxCompanies,
                maxActiveMembers = plan.MaxActiveMembers,
                trialDays = plan.TrialDays,
                isAvailable = plan.IsAvailable
            }),
            CreatedAt = now
        });
        await db.SaveChangesAsync(cancellationToken);
        return ToDto(plan);
    }

    private static EffectiveLicense ResolveEffectiveLicense(
        TenantLicense license,
        LicensePlan assignedPlan,
        LicensePlan freePlan,
        DateTimeOffset now)
    {
        if (license.Status == "Suspended")
        {
            return new EffectiveLicense(freePlan, "Suspended", null, freePlan.MaxCompanies, freePlan.MaxActiveMembers);
        }

        if (license.PlanCode == "TRIAL" && license.ExpiresAt is DateTimeOffset trialExpiry &&
            now >= trialExpiry)
        {
            return new EffectiveLicense(freePlan, "Expired", null, freePlan.MaxCompanies, freePlan.MaxActiveMembers);
        }

        if (license.ExpiresAt is DateTimeOffset expiry && now >= expiry)
        {
            var graceEndsAt = expiry.Add(PaidGracePeriod);
            if ((license.PlanCode is "STARTER" or "BUSINESS" or "ENTERPRISE") && now < graceEndsAt)
            {
                return new EffectiveLicense(
                    assignedPlan,
                    "PastDue",
                    graceEndsAt,
                    license.CompanyLimitOverride ?? assignedPlan.MaxCompanies,
                    license.ActiveMemberLimitOverride ?? assignedPlan.MaxActiveMembers);
            }

            return new EffectiveLicense(freePlan, "Expired", null, freePlan.MaxCompanies, freePlan.MaxActiveMembers);
        }

        return new EffectiveLicense(
            assignedPlan,
            license.Status,
            null,
            license.CompanyLimitOverride ?? assignedPlan.MaxCompanies,
            license.ActiveMemberLimitOverride ?? assignedPlan.MaxActiveMembers);
    }

    private static bool IsOverQuota(int usage, int? limit) => limit is int value && usage > value;

    private async Task RecordQuotaDenialAsync(
        long tenantId,
        string resource,
        int current,
        int limit,
        CancellationToken cancellationToken)
    {
        db.AuditLogs.Add(new AuditLog
        {
            TenantId = tenantId,
            ActorUserId = currentTenant.UserId,
            Action = "LicenseLimitDenied",
            EntityType = nameof(TenantLicense),
            EntityId = tenantId.ToString(),
            DetailsJson = JsonSerializer.Serialize(new { resource, current, limit }),
            CreatedAt = timeProvider.GetUtcNow()
        });
        await db.SaveChangesAsync(cancellationToken);
    }

    private static string? NormalizeTerm(string? term)
    {
        var normalized = term?.Trim();
        return normalized?.ToUpperInvariant() switch
        {
            null => null,
            "MONTHLY" => "Monthly",
            "ANNUAL" => "Annual",
            "CONTRACT" => "Contract",
            "PERPETUAL" => "Perpetual",
            _ => string.Empty
        };
    }

    private static void ValidateOverrides(
        IDictionary<string, string[]> errors,
        int? value,
        string key)
    {
        if (value is <= 0)
            errors[key] = ["A custom limit must be greater than zero."];
    }

    private static LicensePlanDto ToDto(LicensePlan plan) => new(
        plan.Code,
        plan.Name,
        plan.MaxCompanies,
        plan.MaxActiveMembers,
        plan.BillingTerm,
        plan.TrialDays,
        plan.IsAvailable,
        plan.MonthlyPriceMinorUnits,
        plan.AnnualPriceMinorUnits,
        plan.PriceCurrencyCode);

    private sealed record EffectiveLicense(
        LicensePlan Plan,
        string Status,
        DateTimeOffset? GraceEndsAt,
        int? CompanyLimit,
        int? MemberLimit);

    private sealed record TenantPageRow(long Id, string Name, string Slug);
}
