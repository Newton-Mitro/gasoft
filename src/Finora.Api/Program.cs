using System.Security.Claims;
using System.Text;
using Finora.Api.Endpoints;
using Finora.Infrastructure;
using Finora.Api.Middleware;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.IdentityModel.Tokens;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);

var signingKey = builder.Configuration["Jwt:SigningKey"]
    ?? throw new InvalidOperationException("Configure Jwt:SigningKey using user-secrets or an environment variable.");

builder.Services.AddOpenApi();
builder.Services.AddExceptionHandler<BadRequestBodyExceptionHandler>();
builder.Services.AddProblemDetails();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (context, cancellationToken) =>
    {
        await context.HttpContext.Response.WriteAsJsonAsync(
            new Microsoft.AspNetCore.Mvc.ProblemDetails
            {
                Status = StatusCodes.Status429TooManyRequests,
                Title = "Too many requests",
                Detail = "Wait a minute before trying again."
            },
            cancellationToken);
    };
    options.AddPolicy("public-auth", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 10,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }));
    options.AddPolicy("ai-assistant", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.User.FindFirstValue(ClaimTypes.NameIdentifier) ??
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 20,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }));
    options.AddPolicy("public-storefront", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 60,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }));
    options.AddPolicy("public-store-checkout", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 10,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }));
    options.AddPolicy("public-store-account", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 10,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }));
    options.AddPolicy("store-customer-account", context =>
    {
        var storeSlug = context.Request.RouteValues["storeSlug"]?.ToString() ?? string.Empty;
        var partitionKey = $"{context.Connection.RemoteIpAddress?.ToString() ?? "unknown"}:{storeSlug}";
        return RateLimitPartition.GetFixedWindowLimiter(
            partitionKey,
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 60,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            });
    });
});

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = builder.Configuration["Jwt:Issuer"],
            ValidateAudience = true,
            ValidAudience = builder.Configuration["Jwt:Audience"],
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey)),
            NameClaimType = ClaimTypes.NameIdentifier,
            ClockSkew = TimeSpan.FromSeconds(30)
        };
    })
    .AddJwtBearer("StoreCustomer", options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = builder.Configuration["Jwt:Issuer"],
            ValidateAudience = true,
            ValidAudience = $"{builder.Configuration["Jwt:Audience"]}:store-customer",
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey)),
            NameClaimType = ClaimTypes.NameIdentifier,
            ClockSkew = TimeSpan.FromSeconds(30)
        };
    });
builder.Services.AddAuthorization(options =>
{
    var platformAdminEmails = (builder.Configuration["Licensing:PlatformAdminEmails"] ?? string.Empty)
        .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    options.AddPolicy("PlatformLicenseAdmin", policy =>
        policy.RequireAuthenticatedUser()
            .RequireAssertion(context =>
            {
                var email = context.User.FindFirstValue(ClaimTypes.Email) ??
                            context.User.FindFirstValue("email");
                return email is not null &&
                       platformAdminEmails.Contains(email, StringComparer.OrdinalIgnoreCase);
            }));
    options.AddPolicy("StoreCustomer", policy =>
        policy.AddAuthenticationSchemes("StoreCustomer")
            .RequireAuthenticatedUser()
            .RequireClaim(ClaimTypes.NameIdentifier)
            .RequireClaim(ClaimTypes.Email)
            .RequireClaim("tenant_id")
            .RequireClaim("company_id")
            .RequireClaim("customer_scope", "store"));
});

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseExceptionHandler();
app.UseHttpsRedirection();
app.UseAuthentication();
app.UseRateLimiter();
app.UseMiddleware<TenantMembershipMiddleware>();
app.UseAuthorization();

app.MapGet("/health", () => Results.Ok(new { status = "healthy" })).AllowAnonymous();
static string PublicBaseUrl(string? value, string fallback) =>
    Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
    (uri.Scheme is "http" or "https")
        ? uri.GetLeftPart(UriPartial.Authority)
        : fallback;

app.MapGet("/api/v1/public/app-config", (IConfiguration configuration) =>
{
    var appName = configuration["App:Name"]?.Trim();
    return Results.Ok(new
    {
        appName = string.IsNullOrWhiteSpace(appName) ? "Finora" : appName,
        mainAppUrl = PublicBaseUrl(configuration["App:MainUrl"], "http://localhost:14200"),
        posAppUrl = PublicBaseUrl(configuration["App:PosUrl"], "http://localhost:14300"),
        commerceAppUrl = PublicBaseUrl(configuration["App:CommerceUrl"], "http://localhost:14301"),
        licenseAppUrl = PublicBaseUrl(configuration["App:LicenseUrl"], "http://localhost:14210")
    });
}).AllowAnonymous();
app.MapAuthEndpoints();
app.MapAccountEndpoints();
app.MapTenantRegistrationEndpoints();
app.MapPartyEndpoints();
app.MapAccountingEndpoints();
app.MapBillingEndpoints();
app.MapInstallmentSaleEndpoints();
app.MapSalesQuoteEndpoints();
app.MapInventoryEndpoints();
app.MapReportingEndpoints();
app.MapAiAssistantEndpoints();
app.MapCompanyAdministrationEndpoints();
app.MapTenantDataBackupEndpoints();
app.MapTenantUserEndpoints();
app.MapTenantLicenseEndpoints();
app.MapTaxEndpoints();
app.MapBankReconciliationEndpoints();
app.MapConsolidationEndpoints();
app.MapPurchaseOrderEndpoints();
app.MapBudgetEndpoints();
app.MapFixedAssetEndpoints();
app.MapExpenseEndpoints();
app.MapNotificationAndAuditEndpoints();
app.MapTenantEmailConfigurationEndpoints();
app.MapCommerceStoreEndpoints();

app.Run();

public partial class Program;
