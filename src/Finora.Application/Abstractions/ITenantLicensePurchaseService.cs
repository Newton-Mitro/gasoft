using Finora.Application.Billing;

namespace Finora.Application.Abstractions;

public interface ITenantLicensePurchaseService
{
    Task<StartTenantLicensePaymentDto> StartAsync(
        long tenantId,
        long userId,
        StartTenantLicensePaymentRequest request,
        CancellationToken cancellationToken);

    Task<SslCommerzCallbackResult> HandleCallbackAsync(
        string callbackKind,
        IReadOnlyDictionary<string, string?> form,
        CancellationToken cancellationToken);

    Task<TenantLicensePaymentStatusDto?> GetStatusAsync(
        long tenantId,
        string transactionId,
        CancellationToken cancellationToken);
}
