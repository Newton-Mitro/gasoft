using System.Security.Claims;
using Finora.Application.Abstractions;
using Finora.Application.Licensing;

namespace Finora.Api.Endpoints;

public static class TenantLicenseEndpoints
{
    public static IEndpointRouteBuilder MapTenantLicenseEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/tenant/license", async (
            HttpContext context,
            ITenantUserService users,
            ITenantLicenseService licenses,
            CancellationToken cancellationToken) =>
        {
            if (!long.TryParse(context.User.FindFirstValue("tenant_id"), out var tenantId) ||
                !long.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
                return Results.Unauthorized();
            if (await users.GetActiveMembershipRoleAsync(tenantId, userId, cancellationToken) is null)
                return Results.Forbid();
            return Results.Ok(await licenses.GetSummaryAsync(tenantId, cancellationToken));
        })
        .RequireAuthorization()
        .WithName("GetTenantLicense");

        var platformLicenses = app.MapGroup("/api/v1/platform/licenses")
            .RequireAuthorization("PlatformLicenseAdmin")
            .AddEndpointFilterFactory(RequestShapeValidationEndpointFilter.Create);

        platformLicenses.MapGet("/plans", async (
            ITenantLicenseService licenses,
            CancellationToken cancellationToken) =>
                Results.Ok(await licenses.GetPlansAsync(cancellationToken)))
            .WithName("GetLicensePlans");

        platformLicenses.MapGet("/tenants", async (
            ITenantLicenseService licenses,
            CancellationToken cancellationToken) =>
                Results.Ok(await licenses.GetPlatformTenantsAsync(cancellationToken)))
            .WithName("GetPlatformTenantLicenses");

        platformLicenses.MapGet("/tenants/page", async (
            ITenantLicenseService licenses,
            CancellationToken cancellationToken,
            int page = 1,
            int pageSize = 25,
            string? search = null) =>
        {
            if (page < 1 || pageSize is < 1 or > 100)
                return Results.BadRequest(new { error = "Page must be positive and page size must be between 1 and 100." });
            if (search?.Length > 120)
                return Results.BadRequest(new { error = "Search must be no more than 120 characters." });
            return Results.Ok(await licenses.GetPlatformTenantsPageAsync(
                page, pageSize, search, cancellationToken));
        })
        .WithName("GetPlatformTenantLicensesPage");

        platformLicenses.MapPut("/tenants/{tenantId:long}", async (
            long tenantId,
            AssignTenantLicenseRequest request,
            HttpContext context,
            ITenantLicenseService licenses,
            CancellationToken cancellationToken) =>
        {
            if (!long.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorUserId))
                return Results.Unauthorized();
            try
            {
                return Results.Ok(await licenses.AssignAsync(
                    tenantId, actorUserId, request, cancellationToken));
            }
            catch (LicenseAssignmentValidationException exception)
            {
                return Results.ValidationProblem(exception.Errors);
            }
            catch (LicenseTenantNotFoundException exception)
            {
                return Results.NotFound(new { error = exception.Message });
            }
            catch (LicensePlanNotFoundException exception)
            {
                return Results.NotFound(new { error = exception.Message });
            }
            catch (TrialAlreadyUsedException exception)
            {
                return Results.Conflict(new { code = "trial_already_used", error = exception.Message });
            }
        })
        .WithName("AssignTenantLicense");

        platformLicenses.MapPut("/plans/{planCode}/pricing", async (
            string planCode,
            UpdateLicensePlanPricingRequest request,
            HttpContext context,
            ITenantLicenseService licenses,
            CancellationToken cancellationToken) =>
        {
            if (!long.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorUserId))
                return Results.Unauthorized();
            try
            {
                return Results.Ok(await licenses.UpdatePlanPricingAsync(
                    planCode, actorUserId, request, cancellationToken));
            }
            catch (LicenseAssignmentValidationException exception)
            {
                return Results.ValidationProblem(exception.Errors);
            }
            catch (LicensePlanNotFoundException exception)
            {
                return Results.NotFound(new { error = exception.Message });
            }
        })
        .WithName("UpdateLicensePlanPricing");

        return app;
    }
}
