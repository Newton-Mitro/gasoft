using Gasoft.Application.Ecommerce;
using Gasoft.Application.Common;

namespace Gasoft.Application.Abstractions;

public interface ICommerceStoreService
{
    Task<CommerceStoreSettingsDto?> GetSettingsAsync(long companyId, CancellationToken cancellationToken);
    Task<CommerceStoreSettingsDto?> SaveSettingsAsync(
        long companyId,
        UpdateCommerceStoreSettingsRequest request,
        CancellationToken cancellationToken);
    Task<PublicStoreDto?> GetStorefrontAsync(string storeSlug, CancellationToken cancellationToken);
    Task<string?> GetStoreLogoUrlAsync(string storeSlug, CancellationToken cancellationToken);
    Task<PublicCommerceOrderDto> CreateOrderAsync(
        string storeSlug,
        CreateCommerceOrderRequest request,
        CancellationToken cancellationToken,
        string? authenticatedCustomerEmail = null);
    Task<CommerceCheckoutQuoteDto> GetCheckoutQuoteAsync(
        string storeSlug,
        CommerceCheckoutQuoteRequest request,
        CancellationToken cancellationToken,
        string? authenticatedCustomerEmail = null);
    Task<long> GetLoyaltyPointsAsync(
        string storeSlug,
        string authenticatedCustomerEmail,
        CancellationToken cancellationToken);
    Task<PublicCommerceOrderDto?> GetPublicOrderAsync(
        string storeSlug,
        string orderNumber,
        CancellationToken cancellationToken);
    Task<CommerceCouponValidationDto> ValidateCouponAsync(
        string storeSlug,
        ValidateCommerceCouponRequest request,
        CancellationToken cancellationToken);
    Task<IReadOnlyList<CommerceOrderAdminDto>> GetOrdersAsync(
        long companyId,
        CancellationToken cancellationToken);
    Task<PagedResultDto<CommerceOrderAdminDto>> GetOrdersPageAsync(
        long companyId,
        int page,
        int pageSize,
        CancellationToken cancellationToken);
    Task<CommerceOrderAdminDto?> FulfillOrderAsync(
        long companyId,
        long orderId,
        FulfillCommerceOrderRequest request,
        CancellationToken cancellationToken);
    Task<CommerceOrderAdminDto?> UpdateOrderStatusAsync(
        long companyId,
        long orderId,
        UpdateCommerceOrderStatusRequest request,
        CancellationToken cancellationToken);
}
