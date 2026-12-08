namespace Finora.Application.Licensing;

public sealed record TenantLicenseSummaryDto(
    string PlanCode,
    string PlanName,
    string Status,
    DateTimeOffset StartsAt,
    DateTimeOffset? ExpiresAt,
    DateTimeOffset? GraceEndsAt,
    int CompanyUsage,
    int? CompanyLimit,
    int ActiveMemberUsage,
    int? ActiveMemberLimit,
    bool IsOverQuota,
    long? MonthlyPriceMinorUnits,
    long? AnnualPriceMinorUnits,
    string? PriceCurrencyCode,
    int? DaysUntilExpiry);

public sealed record LicensePlanDto(
    string Code,
    string Name,
    int? MaxCompanies,
    int? MaxActiveMembers,
    string BillingTerm,
    int? TrialDays,
    bool IsAvailable,
    long? MonthlyPriceMinorUnits,
    long? AnnualPriceMinorUnits,
    string? PriceCurrencyCode);

public sealed record PlatformTenantLicenseDto(
    long TenantId,
    string TenantName,
    string TenantSlug,
    TenantLicenseSummaryDto License);

public sealed record PlatformLicensePaymentDto(
    long Id,
    long TenantId,
    string TenantName,
    string TenantSlug,
    long UserId,
    string TransactionId,
    string PlanCode,
    string PlanName,
    string BillingTerm,
    decimal Amount,
    string CurrencyCode,
    string Status,
    string? GatewayTransactionId,
    string? ValidationId,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record AssignTenantLicenseRequest(
    string PlanCode,
    string? Term,
    DateTimeOffset? ExpiresAt,
    int? CompanyLimitOverride,
    int? ActiveMemberLimitOverride,
    bool Suspended = false);

public sealed record UpdateLicensePlanPricingRequest(
    long? MonthlyPriceMinorUnits,
    long? AnnualPriceMinorUnits,
    string? PriceCurrencyCode);

public sealed record UpdateLicensePlanRequest(
    string Name,
    int? MaxCompanies,
    int? MaxActiveMembers,
    int? TrialDays,
    bool IsAvailable);

public sealed class LicenseLimitExceededException(
    string resource,
    int current,
    int limit)
    : Exception($"The {resource} license limit has been reached ({current} of {limit}).")
{
    public string Resource { get; } = resource;
    public int Current { get; } = current;
    public int Limit { get; } = limit;
}

public sealed class LicenseAssignmentValidationException(
    IReadOnlyDictionary<string, string[]> errors)
    : Exception("The license assignment is invalid.")
{
    public IReadOnlyDictionary<string, string[]> Errors { get; } = errors;
}

public sealed class LicenseTenantNotFoundException(long tenantId)
    : Exception($"Tenant {tenantId} was not found.");

public sealed class LicensePlanNotFoundException(string planCode)
    : Exception($"License plan '{planCode}' was not found.");

public sealed class TrialAlreadyUsedException()
    : Exception("The workspace has already used its one-time trial.");
