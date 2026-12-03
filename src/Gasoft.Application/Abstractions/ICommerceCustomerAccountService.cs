using Gasoft.Application.Common;
using Gasoft.Application.Ecommerce;

namespace Gasoft.Application.Abstractions;

public interface ICommerceCustomerAccountService
{
    Task<StoreCustomerRegistrationResult> RegisterAsync(
        string storeSlug,
        RegisterStoreCustomerRequest request,
        CancellationToken cancellationToken);

    Task<StoreCustomerSessionDto?> LoginAsync(
        string storeSlug,
        StoreCustomerLoginRequest request,
        CancellationToken cancellationToken);

    Task<StoreCustomerSessionDto?> ConfirmEmailAsync(
        string storeSlug,
        StoreCustomerEmailTokenRequest request,
        CancellationToken cancellationToken);

    Task<bool> RequestPasswordResetAsync(
        string storeSlug,
        string? email,
        CancellationToken cancellationToken);

    Task<IReadOnlyDictionary<string, string[]>?> ResetPasswordAsync(
        string storeSlug,
        StoreCustomerPasswordResetRequest request,
        CancellationToken cancellationToken);

    Task<bool> CanAccessStoreAsync(
        string storeSlug,
        long userId,
        long tenantId,
        long companyId,
        CancellationToken cancellationToken);

    Task<PagedResultDto<StoreCustomerOrderDto>?> GetOrdersPageAsync(
        string storeSlug,
        long userId,
        long tenantId,
        long companyId,
        int page,
        int pageSize,
        CancellationToken cancellationToken);
}
