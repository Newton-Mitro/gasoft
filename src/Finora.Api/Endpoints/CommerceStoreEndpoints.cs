using Finora.Application.Abstractions;
using Finora.Application.Billing;
using Finora.Application.Ecommerce;
using Finora.Application.Inventory;
using Finora.Infrastructure.Payments;
using System.Security.Claims;

namespace Finora.Api.Endpoints;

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

        publicStore.MapGet("/logo", async (
            string storeSlug,
            ICommerceStoreService service,
            IWebHostEnvironment environment,
            CancellationToken cancellationToken) =>
        {
            var logoUrl = await service.GetStoreLogoUrlAsync(storeSlug, cancellationToken);
            var image = ImageUpload.OpenCompanyLogoRead(environment, logoUrl);
            return image.Stream is null || image.ContentType is null
                ? Results.NotFound()
                : Results.File(image.Stream, image.ContentType);
        })
        .WithName("GetPublicStoreLogo");

        publicStore.MapPost("/quote", async (
            string storeSlug,
            CommerceCheckoutQuoteRequest request,
            ICommerceStoreService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                return Results.Ok(await service.GetCheckoutQuoteAsync(storeSlug, request, cancellationToken));
            }
            catch (CommerceOrderValidationException exception)
            {
                return Results.ValidationProblem(exception.Errors);
            }
            catch (BillingValidationException exception)
            {
                return Results.ValidationProblem(exception.Errors);
            }
            catch (CommerceStoreNotFoundException)
            {
                return Results.NotFound();
            }
        })
        .AddEndpointFilterFactory(RequestShapeValidationEndpointFilter.Create)
        .RequireRateLimiting("public-store-checkout")
        .WithName("GetPublicCommerceCheckoutQuote");

        publicStore.MapPost("/orders", (
            string storeSlug,
            CreateCommerceOrderRequest request,
            ICommerceStoreService service,
            CancellationToken cancellationToken) =>
                CreateOrderAsync(storeSlug, request, service, cancellationToken))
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

        publicStore.MapPost("/coupons/validate", async (
            string storeSlug,
            ValidateCommerceCouponRequest request,
            ICommerceStoreService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                return Results.Ok(await service.ValidateCouponAsync(storeSlug, request, cancellationToken));
            }
            catch (CommerceStoreNotFoundException)
            {
                return Results.NotFound();
            }
        });

        var customerAccounts = app.MapGroup("/api/v1/public/stores/{storeSlug}/account")
            .RequireRateLimiting("public-store-account")
            .AddEndpointFilterFactory(RequestShapeValidationEndpointFilter.Create);

        customerAccounts.MapPost("/register", async (
            string storeSlug,
            RegisterStoreCustomerRequest request,
            ICommerceCustomerAccountService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                return Results.Ok(await service.RegisterAsync(storeSlug, request, cancellationToken));
            }
            catch (CommerceCustomerAccountValidationException exception)
            {
                return Results.ValidationProblem(exception.Errors);
            }
            catch (CommerceStoreNotFoundException)
            {
                return Results.NotFound();
            }
            catch (CommerceCustomerEmailUnavailableException exception)
            {
                return Results.Problem(exception.Message, statusCode: StatusCodes.Status503ServiceUnavailable);
            }
        }).AllowAnonymous();

        customerAccounts.MapPost("/login", async (
            string storeSlug,
            StoreCustomerLoginRequest request,
            ICommerceCustomerAccountService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                var session = await service.LoginAsync(storeSlug, request, cancellationToken);
                return session is null ? Results.Unauthorized() : Results.Ok(session);
            }
            catch (CommerceCustomerAccountValidationException exception)
            {
                return Results.ValidationProblem(exception.Errors);
            }
        }).AllowAnonymous();

        customerAccounts.MapPost("/verify-email", async (
            string storeSlug,
            StoreCustomerEmailTokenRequest request,
            ICommerceCustomerAccountService service,
            CancellationToken cancellationToken) =>
        {
            var session = await service.ConfirmEmailAsync(storeSlug, request, cancellationToken);
            return session is null
                ? Results.BadRequest(new { error = "This verification link is invalid or has expired." })
                : Results.Ok(session);
        }).AllowAnonymous();

        customerAccounts.MapPost("/password/forgot", async (
            string storeSlug,
            StoreCustomerEmailRequest request,
            ICommerceCustomerAccountService service,
            CancellationToken cancellationToken) =>
        {
            if (!await service.RequestPasswordResetAsync(storeSlug, request.Email, cancellationToken))
                return Results.Problem(
                    "Customer account email delivery is unavailable.",
                    statusCode: StatusCodes.Status503ServiceUnavailable);

            return Results.Ok(new
            {
                message = "If an account exists for this store, a password reset link will be sent."
            });
        }).AllowAnonymous();

        customerAccounts.MapPost("/password/reset", async (
            string storeSlug,
            StoreCustomerPasswordResetRequest request,
            ICommerceCustomerAccountService service,
            CancellationToken cancellationToken) =>
        {
            var errors = await service.ResetPasswordAsync(storeSlug, request, cancellationToken);
            return errors is null ? Results.NoContent() : Results.ValidationProblem(errors);
        }).AllowAnonymous();

        customerAccounts.MapPut("/profile", async (
            string storeSlug,
            UpdateStoreCustomerProfileRequest request,
            ClaimsPrincipal user,
            ICommerceCustomerAccountService service,
            CancellationToken cancellationToken) =>
        {
            if (!TryGetStoreCustomerClaims(user, out var userId, out var tenantId, out var companyId, out _))
                return Results.Unauthorized();

            try
            {
                var session = await service.UpdateProfileAsync(
                    storeSlug, userId, tenantId, companyId, request, cancellationToken);
                return session is null ? Results.NotFound() : Results.Ok(session);
            }
            catch (CommerceCustomerAccountValidationException exception)
            {
                return Results.ValidationProblem(exception.Errors);
            }
        }).RequireAuthorization("StoreCustomer");

        customerAccounts.MapGet("/orders", async (
            string storeSlug,
            ClaimsPrincipal user,
            ICommerceCustomerAccountService service,
            CancellationToken cancellationToken,
            int page = 1,
            int pageSize = 25) =>
        {
            if (page < 1 || pageSize is < 1 or > 100)
                return Results.BadRequest(new { error = "Page must be positive and page size must be between 1 and 100." });
            if (!long.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var userId) ||
                !long.TryParse(user.FindFirstValue("tenant_id"), out var tenantId) ||
                !long.TryParse(user.FindFirstValue("company_id"), out var companyId))
                return Results.Unauthorized();
            var orders = await service.GetOrdersPageAsync(
                storeSlug,
                userId,
                tenantId,
                companyId,
                page,
                pageSize,
                cancellationToken);
            return orders is null ? Results.NotFound() : Results.Ok(orders);
        }).RequireAuthorization("StoreCustomer");

        customerAccounts.MapGet("/loyalty", async (
            string storeSlug,
            ClaimsPrincipal user,
            ICommerceCustomerAccountService accountService,
            ICommerceStoreService storeService,
            CancellationToken cancellationToken) =>
        {
            if (!TryGetStoreCustomerClaims(user, out var userId, out var tenantId, out var companyId, out var email))
                return Results.Unauthorized();
            if (!await accountService.CanAccessStoreAsync(
                    storeSlug, userId, tenantId, companyId, cancellationToken))
                return Results.NotFound();

            var points = await storeService.GetLoyaltyPointsAsync(storeSlug, email, cancellationToken);
            return Results.Ok(new StoreCustomerLoyaltyBalanceDto(points));
        }).RequireAuthorization("StoreCustomer");

        customerAccounts.MapPost("/quote", async (
            string storeSlug,
            CommerceCheckoutQuoteRequest request,
            ClaimsPrincipal user,
            ICommerceCustomerAccountService accountService,
            ICommerceStoreService storeService,
            CancellationToken cancellationToken) =>
        {
            if (!TryGetStoreCustomerClaims(user, out var userId, out var tenantId, out var companyId, out var email))
                return Results.Unauthorized();
            if (!await accountService.CanAccessStoreAsync(
                    storeSlug, userId, tenantId, companyId, cancellationToken))
                return Results.NotFound();

            try
            {
                return Results.Ok(await storeService.GetCheckoutQuoteAsync(
                    storeSlug, request, cancellationToken, email));
            }
            catch (CommerceOrderValidationException exception)
            {
                return Results.ValidationProblem(exception.Errors);
            }
            catch (BillingValidationException exception)
            {
                return Results.ValidationProblem(exception.Errors);
            }
            catch (CommerceStoreNotFoundException)
            {
                return Results.NotFound();
            }
        })
        .RequireAuthorization("StoreCustomer");

        customerAccounts.MapPost("/orders", async (
            string storeSlug,
            CreateCommerceOrderRequest request,
            ClaimsPrincipal user,
            ICommerceCustomerAccountService accountService,
            ICommerceStoreService storeService,
            CancellationToken cancellationToken) =>
        {
            if (!TryGetStoreCustomerClaims(user, out var userId, out var tenantId, out var companyId, out var email))
                return Results.Unauthorized();
            if (!await accountService.CanAccessStoreAsync(
                    storeSlug,
                    userId,
                    tenantId,
                    companyId,
                    cancellationToken))
                return Results.NotFound();

            return await CreateOrderAsync(
                storeSlug,
                request with { Email = email },
                storeService,
                cancellationToken,
                email);
        })
        .RequireAuthorization("StoreCustomer");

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

        companies.MapGet("/coupons/page", async (
            long companyId,
            int page,
            int pageSize,
            ICommerceStoreService service,
            CancellationToken cancellationToken) =>
        {
            if (page < 1 || pageSize is < 1 or > 100)
                return Results.BadRequest(new { error = "Page must be positive and page size must be between 1 and 100." });
            var result = await service.GetCouponsPageAsync(companyId, page, pageSize, cancellationToken);
            return result is null
                ? Results.NotFound(new { error = "Company was not found in this workspace." })
                : Results.Ok(result);
        })
        .WithName("GetCommerceCouponsPage");

        companies.MapPost("/coupons", async (
            long companyId,
            CommerceCouponDto coupon,
            ICommerceStoreService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                var created = await service.CreateCouponAsync(companyId, coupon, cancellationToken);
                return created is null
                    ? Results.NotFound(new { error = "Company was not found in this workspace." })
                    : Results.Created(
                        $"/api/v1/companies/{companyId}/commerce/coupons/{Uri.EscapeDataString(created.Code)}",
                        created);
            }
            catch (CommerceStoreSettingsValidationException exception)
            {
                return Results.ValidationProblem(exception.Errors);
            }
            catch (CommerceOrderConflictException exception)
            {
                return Results.Conflict(new { error = exception.Message });
            }
        })
        .WithName("CreateCommerceCoupon");

        companies.MapPut("/coupons/{code}", async (
            long companyId,
            string code,
            CommerceCouponDto coupon,
            ICommerceStoreService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                var updated = await service.UpdateCouponAsync(companyId, code, coupon, cancellationToken);
                return updated is null
                    ? Results.NotFound(new { error = "Coupon was not found." })
                    : Results.Ok(updated);
            }
            catch (CommerceStoreSettingsValidationException exception)
            {
                return Results.ValidationProblem(exception.Errors);
            }
        })
        .WithName("UpdateCommerceCoupon");

        companies.MapDelete("/coupons/{code}", async (
            long companyId,
            string code,
            ICommerceStoreService service,
            CancellationToken cancellationToken) =>
        {
            var deleted = await service.DeleteCouponAsync(companyId, code, cancellationToken);
            return deleted ? Results.NoContent() : Results.NotFound(new { error = "Coupon was not found." });
        })
        .WithName("DeleteCommerceCoupon");

        companies.MapGet("/orders", async (
            long companyId,
            ICommerceStoreService service,
            CancellationToken cancellationToken) =>
                Results.Ok(await service.GetOrdersAsync(companyId, cancellationToken)));

        companies.MapGet("/orders/page", async (
            long companyId,
            int page,
            int pageSize,
            ICommerceStoreService service,
            CancellationToken cancellationToken) =>
        {
            if (page < 1 || pageSize is < 1 or > 100)
                return Results.BadRequest(new { error = "Page must be positive and page size must be between 1 and 100." });
            return Results.Ok(await service.GetOrdersPageAsync(companyId, page, pageSize, cancellationToken));
        });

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

        companies.MapPost("/orders/{orderId:long}/status", async (
            long companyId,
            long orderId,
            UpdateCommerceOrderStatusRequest request,
            ICommerceStoreService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                var order = await service.UpdateOrderStatusAsync(companyId, orderId, request, cancellationToken);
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

    private static async Task<IResult> CreateOrderAsync(
        string storeSlug,
        CreateCommerceOrderRequest request,
        ICommerceStoreService service,
        CancellationToken cancellationToken,
        string? authenticatedCustomerEmail = null)
    {
        try
        {
            var order = await service.CreateOrderAsync(
                storeSlug, request, cancellationToken, authenticatedCustomerEmail);
            return Results.Created(
                $"/api/v1/public/stores/{storeSlug}/orders/{order.OrderNumber}",
                order);
        }
        catch (CommerceOrderValidationException exception)
        {
            return Results.ValidationProblem(exception.Errors);
        }
        catch (BillingValidationException exception)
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
        catch (StripePaymentValidationException exception)
        {
            return Results.ValidationProblem(exception.Errors.ToDictionary());
        }
        catch (StripeGatewayUnavailableException exception)
        {
            return Results.Problem(exception.Message, statusCode: StatusCodes.Status503ServiceUnavailable);
        }
        catch (StripeGatewayException exception)
        {
            return Results.Problem(exception.Message, statusCode: StatusCodes.Status502BadGateway);
        }
    }

    private static bool TryGetStoreCustomerClaims(
        ClaimsPrincipal user,
        out long userId,
        out long tenantId,
        out long companyId,
        out string email)
    {
        email = user.FindFirstValue(ClaimTypes.Email) ?? "";
        userId = 0;
        tenantId = 0;
        companyId = 0;
        return long.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out userId) &&
               long.TryParse(user.FindFirstValue("tenant_id"), out tenantId) &&
               long.TryParse(user.FindFirstValue("company_id"), out companyId) &&
               email.Length > 0;
    }
}
