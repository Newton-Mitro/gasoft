using Finora.Application.Abstractions;
using Finora.Application.Billing;
using Finora.Infrastructure.Assistant;
using Finora.Infrastructure.Authentication;
using Finora.Infrastructure.Payments;
using Finora.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Finora.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Default")
            ?? throw new InvalidOperationException("Configure ConnectionStrings:Default.");
        services.AddDbContext<AppDbContext>(options => options.UseNpgsql(connectionString));
        services.AddDataProtection().SetApplicationName("Finora");
        services.AddHostedService<CompanySetupSeederWorker>();
        services.AddHostedService<NotificationEmailOutboxWorker>();
        services.AddHttpContextAccessor();
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<ICurrentTenant, CurrentTenant>();
        services.AddScoped<IPartyService, PartyService>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<ITokenService, JwtTokenService>();
        services.AddScoped<IAccountService, AccountService>();
        services.AddScoped<ITenantRegistrationService, TenantRegistrationService>();
        services.AddScoped<IAccountingService, AccountingService>();
        services.AddScoped<IJournalEntryService, JournalEntryService>();
        services.AddScoped<IBillingService, BillingService>();
        services.AddScoped<IInstallmentSaleService, BillingService>();
        services.AddScoped<ISslCommerzPaymentService, SslCommerzPaymentService>();
        services.AddScoped<IStripePaymentService, StripePaymentService>();
        services.AddScoped<ICommerceStoreService, CommerceStoreService>();
        services.AddScoped<ICommerceCustomerAccountService, CommerceCustomerAccountService>();
        services.AddScoped<IPosSettingsService, PosSettingsService>();
        services.AddScoped<IInventoryService, InventoryService>();
        services.AddScoped<IStockMovementService, StockMovementService>();
        services.AddScoped<ICompanyReadService, CompanyReadService>();
        services.AddScoped<ISalesQuoteService, SalesQuoteService>();
        services.AddScoped<IBudgetService, BudgetService>();
        services.AddScoped<IPurchaseOrderService, PurchaseOrderService>();
        services.AddScoped<ITenantUserService, TenantUserService>();
        services.AddScoped<ICompanyAdministrationService, CompanyAdministrationService>();
        services.AddScoped<ITenantLicenseService, TenantLicenseService>();
        services.AddScoped<ITenantLicensePurchaseService, TenantLicensePurchaseService>();
        services.AddScoped<ICompanyDataExportService, CompanyDataExportService>();
        services.AddScoped<ITenantDataBackupService, TenantDataBackupService>();
        services.AddScoped<ITaxService, TaxService>();
        services.AddScoped<IFixedAssetService, FixedAssetService>();
        services.AddScoped<IReportingService, ReportingService>();
        services.AddOptions<OllamaAssistantOptions>()
            .Bind(configuration.GetSection(OllamaAssistantOptions.SectionName));
        services.AddHttpClient<IAiAssistantService, OllamaAssistantService>(client =>
            client.Timeout = TimeSpan.FromSeconds(30));
        services.AddOptions<SslCommerzOptions>()
            .Bind(configuration.GetSection(SslCommerzOptions.SectionName))
            .Configure(options =>
                options.PosReturnUrl = configuration["Payments:SSLCOMMERZ:PosReturnUrl"]
                    ?? configuration["App:PosUrl"]
                    ?? "http://localhost:14300")
            .Configure(options =>
                options.CommerceReturnUrl = configuration["Payments:SSLCOMMERZ:CommerceReturnUrl"]
                    ?? configuration["App:CommerceUrl"]
                    ?? "http://localhost:14301")
            .Configure(options =>
                options.LicenseReturnUrl = configuration["Payments:SSLCOMMERZ:LicenseReturnUrl"]
                    ?? configuration["App:MainUrl"]
                    ?? "http://localhost:14200");
        services.AddHttpClient<ISslCommerzGatewayClient, SslCommerzGatewayClient>(client =>
            client.Timeout = TimeSpan.FromSeconds(30))
            // The validation API requires store credentials in its query string.
            .RemoveAllLoggers();
        services.AddOptions<StripeOptions>()
            .Bind(configuration.GetSection(StripeOptions.SectionName))
            .Configure(options =>
                options.ApiBaseUrl = configuration["Payments:Stripe:ApiBaseUrl"]
                    ?? "http://localhost:5035")
            .Configure(options =>
                options.PosReturnUrl = configuration["Payments:Stripe:PosReturnUrl"]
                    ?? configuration["App:PosUrl"]
                    ?? "http://localhost:14300")
            .Configure(options =>
                options.CommerceReturnUrl = configuration["Payments:Stripe:CommerceReturnUrl"]
                    ?? configuration["App:CommerceUrl"]
                    ?? "http://localhost:14301");
        services.AddHttpClient<IStripeCheckoutGatewayClient, StripeCheckoutGatewayClient>(client =>
            {
                client.BaseAddress = new Uri("https://api.stripe.com/v1/");
                client.Timeout = TimeSpan.FromSeconds(30);
            })
            .RemoveAllLoggers();
        services.AddScoped<IConsolidationService, ConsolidationService>();
        services.AddScoped<IBankReconciliationService, BankReconciliationService>();
        services.AddScoped<IExpenseReportService, ExpenseReportService>();
        services.AddScoped<NotificationEmailOutboxProcessor>();
        services.AddIdentityCore<ApplicationUser>(options =>
            {
                options.User.RequireUniqueEmail = true;
                options.Password.RequiredLength = 12;
                options.Password.RequireDigit = true;
                options.Password.RequireNonAlphanumeric = true;
                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            })
            .AddRoles<IdentityRole<long>>()
            .AddEntityFrameworkStores<AppDbContext>()
            .AddSignInManager()
            .AddDefaultTokenProviders();
        services.Configure<DataProtectionTokenProviderOptions>(options =>
            options.TokenLifespan = TimeSpan.FromMinutes(30));
        services.AddOptions<EmailOptions>()
            .Bind(configuration.GetSection(EmailOptions.SectionName))
            .Validate(options => options.IsSupportedMailer, "Email:Mailer must be either 'smtp' or 'log'.")
            .Validate(options => !string.IsNullOrWhiteSpace(options.LogPath), "Email:LogPath cannot be empty.")
            .ValidateOnStart();
        services.AddTransient<IEmailSender, SmtpEmailSender>();
        services.AddTransient<SmtpEmailTransport>();
        services.AddTransient<LogEmailTransport>();
        services.AddTransient<ISmtpEmailTransport>(provider =>
        {
            var emailOptions = provider.GetRequiredService<IOptions<EmailOptions>>().Value;
            return emailOptions.IsLogMailer
                ? provider.GetRequiredService<LogEmailTransport>()
                : provider.GetRequiredService<SmtpEmailTransport>();
        });
        services.AddSingleton<IEmailPasswordProtector, EmailPasswordProtector>();
        services.AddOptions<JwtOptions>()
            .Bind(configuration.GetSection(JwtOptions.SectionName))
            .Validate(options =>
                !string.IsNullOrWhiteSpace(options.Issuer) &&
                !string.IsNullOrWhiteSpace(options.Audience) &&
                !string.IsNullOrWhiteSpace(options.SigningKey) &&
                EncodingByteCount(options.SigningKey) >= 32 &&
                options.ExpiresInMinutes is > 0 and <= 1440,
                "JWT issuer, audience, a signing key of at least 32 bytes, and a valid expiry are required.")
            .ValidateOnStart();

        return services;
    }

    private static int EncodingByteCount(string value) => System.Text.Encoding.UTF8.GetByteCount(value);
}
