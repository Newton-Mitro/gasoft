using Gasoft.Application.Abstractions;
using Gasoft.Application.Billing;
using Gasoft.Application.Ecommerce;
using Gasoft.Application.Inventory;
using Gasoft.Infrastructure.Payments;

namespace Gasoft.Api.Endpoints;

public static class CommerceStoreEndpoints
{
    public static IEndpointRouteBuilder MapCommerceStoreEndpoints(this IEndpointRouteBuilder app)
    {
        var publicStore = app.MapGroup("/api/v1/public/stores/{storeSlug}")
            .AllowAnonymous()
            .RequireRateLimiting("public-storefront");

        publicStore.MapGet("", async (
            string storeSlug,
            ICommerceStoreService service,
            CancellationToken cancellationToken) =>
        {
            var store = await service.GetStorefrontAsync(storeSlug, cancellationToken);
            return store is null ? Results.NotFound() : Results.Ok(store);
        });

        publicStore.MapPost("/orders", async (
            string storeSlug,
            CreateCommerceOrderRequest request,
            ICommerceStoreService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                var order = await service.CreateOrderAsync(storeSlug, request, cancellationToken);
                return Results.Created(
                    $"/api/v1/public/stores/{storeSlug}/orders/{order.OrderNumber}",
                    order);
            }
            catch (CommerceOrderValidationException exception)
            {
                return Results.ValidationProblem(exception.Errors);
            }
            catch (CommerceStoreNotFoundException)
            {
                return Results.NotFound();
            }
            catch (CommerceOrderConflictException exception)
            {
                return Results.Conflict(new { error = exception.Message });
            }
            catch (SslCommerzPaymentValidationException exception)
            {
                return Results.ValidationProblem(exception.Errors);
            }
            catch (SslCommerzGatewayUnavailableException exception)
            {
                return Results.Problem(exception.Message, statusCode: StatusCodes.Status503ServiceUnavailable);
            }
            catch (SslCommerzGatewayException exception)
            {
                return Results.Problem(exception.Message, statusCode: StatusCodes.Status502BadGateway);
            }
        })
        .AddEndpointFilterFactory(RequestShapeValidationEndpointFilter.Create)
        .RequireRateLimiting("public-store-checkout");

        publicStore.MapGet("/orders/{orderNumber}", async (
            string storeSlug,
            string orderNumber,
            ICommerceStoreService service,
            CancellationToken cancellationToken) =>
        {
            var order = await service.GetPublicOrderAsync(storeSlug, orderNumber, cancellationToken);
            return order is null ? Results.NotFound() : Results.Ok(order);
        });

        var companies = app.MapGroup("/api/v1/companies/{companyId:long}/commerce")
            .RequireAuthorization(policy => policy.RequireRole("Owner", "Admin"))
            .AddEndpointFilterFactory(RequestShapeValidationEndpointFilter.Create);

        companies.MapGet("/store", async (
            long companyId,
            ICommerceStoreService service,
            CancellationToken cancellationToken) =>
        {
            var settings = await service.GetSettingsAsync(companyId, cancellationToken);
            return settings is null ? Results.NotFound() : Results.Ok(settings);
        });

        companies.MapPut("/store", async (
            long companyId,
            UpdateCommerceStoreSettingsRequest request,
            ICommerceStoreService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                var settings = await service.SaveSettingsAsync(companyId, request, cancellationToken);
                return settings is null ? Results.NotFound() : Results.Ok(settings);
            }
            catch (CommerceStoreSettingsValidationException exception)
            {
                return Results.ValidationProblem(exception.Errors);
            }
            catch (CommerceOrderConflictException exception)
            {
                return Results.Conflict(new { error = exception.Message });
            }
        });

        companies.MapGet("/orders", async (
            long companyId,
            ICommerceStoreService service,
            CancellationToken cancellationToken) =>
                Results.Ok(await service.GetOrdersAsync(companyId, cancellationToken)));

        companies.MapPost("/orders/{orderId:long}/fulfill", async (
            long companyId,
            long orderId,
            FulfillCommerceOrderRequest request,
            ICommerceStoreService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                var order = await service.FulfillOrderAsync(companyId, orderId, request, cancellationToken);
                return order is null ? Results.NotFound() : Results.Ok(order);
            }
            catch (CommerceOrderValidationException exception)
            {
                return Results.ValidationProblem(exception.Errors);
            }
            catch (CommerceOrderConflictException exception)
            {
                return Results.Conflict(new { error = exception.Message });
            }
            catch (BillingValidationException exception)
            {
                return Results.ValidationProblem(exception.Errors);
            }
            catch (BillingConflictException exception)
            {
                return Results.Conflict(new { error = exception.Message });
            }
            catch (InventoryValidationException exception)
            {
                return Results.ValidationProblem(exception.Errors.ToDictionary());
            }
            catch (InventoryConflictException exception)
            {
                return Results.Conflict(new { error = exception.Message });
            }
            catch (KeyNotFoundException exception)
            {
                return Results.NotFound(new { error = exception.Message });
            }
        });

        return app;
    }
}
