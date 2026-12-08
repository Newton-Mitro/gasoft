using Finora.Application.Common;
using Finora.Application.Licensing;

namespace Finora.Application.Abstractions;

public interface ITenantLicenseService
{
    Task<TenantLicenseSummaryDto> GetSummaryAsync(long tenantId, CancellationToken cancellationToken);
    Task LockQuotaChangeAsync(long tenantId, CancellationToken cancellationToken);
    Task EnsureCompanyCapacityAsync(long tenantId, CancellationToken cancellationToken);
    Task EnsureActiveMemberCapacityAsync(long tenantId, CancellationToken cancellationToken);
    Task<IReadOnlyList<LicensePlanDto>> GetPlansAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<PlatformTenantLicenseDto>> GetPlatformTenantsAsync(CancellationToken cancellationToken);
    Task<PagedResultDto<PlatformTenantLicenseDto>> GetPlatformTenantsPageAsync(
        int page,
        int pageSize,
        string? search,
        CancellationToken cancellationToken);
    Task<PagedResultDto<PlatformLicensePaymentDto>> GetPlatformLicensePaymentsPageAsync(
        int page,
        int pageSize,
        string? search,
        string? status,
        CancellationToken cancellationToken);
    Task<PlatformTenantLicenseDto> AssignAsync(
        long tenantId,
        long actorUserId,
        AssignTenantLicenseRequest request,
        CancellationToken cancellationToken);
    Task<LicensePlanDto> UpdatePlanPricingAsync(
        string planCode,
        long actorUserId,
        UpdateLicensePlanPricingRequest request,
        CancellationToken cancellationToken);
    Task<LicensePlanDto> UpdatePlanAsync(
        string planCode,
        long actorUserId,
        UpdateLicensePlanRequest request,
        CancellationToken cancellationToken);
}
