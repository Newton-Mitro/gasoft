using Finora.Application.Abstractions;
using Finora.Application.Licensing;
using Finora.Domain.Entities;
using Finora.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;

namespace Finora.Api.Endpoints;

public static class TenantDataBackupEndpoints
{
    private const long MaximumBackupBytes = 50 * 1024 * 1024;

    public static IEndpointRouteBuilder MapTenantDataBackupEndpoints(this IEndpointRouteBuilder app)
    {
        var backups = app.MapGroup("/api/v1/tenant/backup")
            .RequireAuthorization(policy => policy.RequireRole("Owner", "Admin"));

        backups.MapGet("", async (
            ITenantDataBackupService service,
            AppDbContext db,
            ICurrentTenant currentTenant,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            TenantDataBackup? backup;
            try
            {
                backup = await service.ExportAsync(cancellationToken);
            }
            catch (TenantDataBackupValidationException exception)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status413PayloadTooLarge,
                    title: "Workspace backup is too large",
                    detail: exception.Message);
            }

            if (backup is null)
                return Results.NotFound(new { error = "The active workspace could not be found." });

            if (currentTenant.TenantId is long tenantId)
            {
                db.AuditLogs.Add(new AuditLog
                {
                    TenantId = tenantId,
                    ActorUserId = currentTenant.UserId,
                    Action = "WorkspaceBackupExported",
                    EntityType = nameof(Tenant),
                    EntityId = tenantId.ToString(),
                    DetailsJson = System.Text.Json.JsonSerializer.Serialize(new
                    {
                        fileName = backup.FileName,
                        format = "ZIP",
                    }),
                    CreatedAt = DateTimeOffset.UtcNow,
                });
                await db.SaveChangesAsync(cancellationToken);
            }

            httpContext.Response.Headers.CacheControl = "no-store";
            httpContext.Response.Headers.Pragma = "no-cache";
            return Results.File(backup.Content, "application/zip", backup.FileName);
        })
        .WithName("ExportTenantBackup");

        backups.MapPost("/restore", async (
            [FromForm] IFormFile file,
            [FromForm] string workspaceName,
            ITenantDataBackupService service,
            CancellationToken cancellationToken) =>
        {
            if (file.Length is <= 0 or > MaximumBackupBytes)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["file"] = ["Choose a non-empty ZIP backup no larger than 50 MB."],
                });
            }

            try
            {
                await using var stream = file.OpenReadStream();
                var result = await service.RestoreAsCopyAsync(
                    stream,
                    workspaceName,
                    cancellationToken);
                return Results.Ok(result);
            }
            catch (TenantDataBackupValidationException exception)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["backup"] = [exception.Message],
                });
            }
            catch (LicenseLimitExceededException exception)
            {
                return Results.Conflict(new
                {
                    code = "license_limit_reached",
                    resource = exception.Resource,
                    current = exception.Current,
                    limit = exception.Limit,
                    error = exception.Message
                });
            }
        })
        .WithMetadata(new RequestSizeLimitAttribute(MaximumBackupBytes + 1024 * 1024))
        .DisableAntiforgery()
        .WithName("RestoreTenantBackupAsCopy");

        return app;
    }
}
