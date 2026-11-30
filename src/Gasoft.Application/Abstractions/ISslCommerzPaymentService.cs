using Gasoft.Application.Billing;

namespace Gasoft.Application.Abstractions;

public interface ISslCommerzPaymentService
{
    Task<StartSslCommerzPaymentDto> StartAsync(
        long companyId,
        StartSslCommerzPaymentRequest request,
        CancellationToken cancellationToken);

    Task<StartSslCommerzPaymentDto> StartCommerceOrderAsync(
        long companyId,
        long orderId,
        StartSslCommerzPaymentRequest request,
        CancellationToken cancellationToken);

    Task<SslCommerzCallbackResult> HandleCallbackAsync(
        string callbackKind,
        IReadOnlyDictionary<string, string?> form,
        CancellationToken cancellationToken);

    Task<SslCommerzPaymentStatusDto?> GetStatusAsync(
        long companyId,
        string transactionId,
        CancellationToken cancellationToken);
}
