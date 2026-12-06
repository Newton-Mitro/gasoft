using Finora.Application.Abstractions;
using Finora.Application.Billing;

namespace Finora.Api.Endpoints;

public static class InstallmentSaleEndpoints
{
    public static IEndpointRouteBuilder MapInstallmentSaleEndpoints(this IEndpointRouteBuilder app)
    {
        var companies = app.MapGroup("/api/v1/companies/{companyId:long}")
            .RequireAuthorization()
            .AddEndpointFilterFactory(RequestShapeValidationEndpointFilter.Create);

        companies.MapGet("/installment-sales/page", async (
            long companyId,
            int page,
            int pageSize,
            string? search,
            string? status,
            IInstallmentSaleService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                return Results.Ok(await service.GetPageAsync(
                    companyId,
                    page,
                    pageSize,
                    new InstallmentSaleFilter(search, status),
                    cancellationToken));
            }
            catch (BillingValidationException exception)
            {
                return Results.ValidationProblem(exception.Errors.ToDictionary());
            }
            catch (KeyNotFoundException exception)
            {
                return Results.NotFound(new { error = exception.Message });
            }
        });

        companies.MapGet("/installment-sales/eligible-invoices/page", async (
            long companyId,
            int page,
            int pageSize,
            string? search,
            IInstallmentSaleService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                return Results.Ok(await service.GetEligibleInvoicesPageAsync(
                    companyId,
                    page,
                    pageSize,
                    search,
                    cancellationToken));
            }
            catch (BillingValidationException exception)
            {
                return Results.ValidationProblem(exception.Errors.ToDictionary());
            }
            catch (KeyNotFoundException exception)
            {
                return Results.NotFound(new { error = exception.Message });
            }
        });

        companies.MapGet("/installment-sales/{installmentSaleId:long}", async (
            long companyId,
            long installmentSaleId,
            IInstallmentSaleService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                var plan = await service.GetAsync(companyId, installmentSaleId, cancellationToken);
                return plan is null ? Results.NotFound() : Results.Ok(plan);
            }
            catch (KeyNotFoundException exception)
            {
                return Results.NotFound(new { error = exception.Message });
            }
        });

        companies.MapPost("/installment-sales", async (
            long companyId,
            CreateInstallmentSaleRequest request,
            IInstallmentSaleService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                var plan = await service.CreateAsync(companyId, request, cancellationToken);
                return Results.Created(
                    $"/api/v1/companies/{companyId}/installment-sales/{plan.Id}",
                    plan);
            }
            catch (BillingValidationException exception)
            {
                return Results.ValidationProblem(exception.Errors.ToDictionary());
            }
            catch (BillingConflictException exception)
            {
                return Results.Conflict(new { error = exception.Message });
            }
            catch (KeyNotFoundException exception)
            {
                return Results.NotFound(new { error = exception.Message });
            }
        });

        companies.MapPost("/installment-sales/{installmentSaleId:long}/collections", async (
            long companyId,
            long installmentSaleId,
            CollectInstallmentSaleRequest request,
            IInstallmentSaleService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                var result = await service.CollectAsync(
                    companyId,
                    installmentSaleId,
                    request,
                    cancellationToken);
                return result is null ? Results.NotFound() : Results.Ok(result);
            }
            catch (BillingValidationException exception)
            {
                return Results.ValidationProblem(exception.Errors.ToDictionary());
            }
            catch (BillingConflictException exception)
            {
                return Results.Conflict(new { error = exception.Message });
            }
            catch (KeyNotFoundException exception)
            {
                return Results.NotFound(new { error = exception.Message });
            }
        });

        companies.MapPut("/installment-sales/{installmentSaleId:long}/schedule", async (
            long companyId,
            long installmentSaleId,
            RescheduleInstallmentsRequest request,
            IInstallmentSaleService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                var plan = await service.RescheduleAsync(
                    companyId,
                    installmentSaleId,
                    request,
                    cancellationToken);
                return plan is null ? Results.NotFound() : Results.Ok(plan);
            }
            catch (BillingValidationException exception)
            {
                return Results.ValidationProblem(exception.Errors.ToDictionary());
            }
            catch (BillingConflictException exception)
            {
                return Results.Conflict(new { error = exception.Message });
            }
            catch (KeyNotFoundException exception)
            {
                return Results.NotFound(new { error = exception.Message });
            }
        });

        companies.MapPost("/installment-sales/{installmentSaleId:long}/cancel", async (
            long companyId,
            long installmentSaleId,
            CancelInstallmentSaleRequest request,
            IInstallmentSaleService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                var plan = await service.CancelAsync(
                    companyId,
                    installmentSaleId,
                    request,
                    cancellationToken);
                return plan is null ? Results.NotFound() : Results.Ok(plan);
            }
            catch (BillingConflictException exception)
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
