using Gasoft.Application.Billing;

namespace Gasoft.Application.Abstractions;

public interface IStripePaymentService
{
    Task<StartStripePaymentDto> StartAsync(
        long companyId,
        StartStripePaymentRequest request,
        CancellationToken cancellationToken);

    Task<StartStripePaymentDto> StartCommerceOrderAsync(
        long companyId,
        long orderId,
        StartStripePaymentRequest request,
        CancellationToken cancellationToken);

    Task<StripePaymentStatusDto?> GetStatusAsync(
        long companyId,
        string transactionId,
        CancellationToken cancellationToken);

    Task HandleWebhookAsync(
        string payload,
        string signature,
        CancellationToken cancellationToken);

    Task<StripePaymentReturnResult> HandleReturnAsync(
        string transactionId,
        string? sessionId,
        bool cancelled,
        CancellationToken cancellationToken);
}
