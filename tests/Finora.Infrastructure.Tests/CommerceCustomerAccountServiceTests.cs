using Finora.Application.Abstractions;
using Finora.Application.Ecommerce;
using Finora.Domain.Entities;
using Finora.Infrastructure.Authentication;
using Finora.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System.Text.Json;

namespace Finora.Infrastructure.Tests;

public sealed class CommerceCustomerAccountServiceTests
{
    [Fact]
    public async Task RegistrationRequiresEmailVerificationBeforeLoginAndThenReturnsStoreScopedToken()
    {
        await using var provider = CreateProvider();
        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await SeedStoreAsync(db, 10, 20, "sample");
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var emailSender = new EmailSenderStub();
        var service = CreateService(scope.ServiceProvider, emailSender);

        var registration = await service.RegisterAsync(
            "sample",
            new RegisterStoreCustomerRequest("Customer Name", "customer@example.test", "StrongPassword1!"),
            CancellationToken.None);

        Assert.Null(registration.Session);
        Assert.Contains("customer@example.test", emailSender.LastEmail);
        Assert.Contains("https://storefront.example.test/shop/sample?verifyEmail=", emailSender.LastHtmlBody);
        var user = await users.FindByEmailAsync("customer@example.test");
        Assert.NotNull(user);
        Assert.False(user.EmailConfirmed);
        Assert.Null(await service.LoginAsync(
            "sample",
            new StoreCustomerLoginRequest("customer@example.test", "StrongPassword1!"),
            CancellationToken.None));

        var token = await users.GenerateEmailConfirmationTokenAsync(user);
        var session = await service.ConfirmEmailAsync(
            "sample",
            new StoreCustomerEmailTokenRequest("customer@example.test", token),
            CancellationToken.None);

        Assert.NotNull(session);
        Assert.Equal("store-customer-token", session.AccessToken);
        Assert.True((await users.FindByEmailAsync("customer@example.test"))!.EmailConfirmed);
        Assert.Null(await service.LoginAsync(
            "sample",
            new StoreCustomerLoginRequest("customer@example.test", "wrong-password"),
            CancellationToken.None));
        Assert.NotNull(await service.LoginAsync(
            "sample",
            new StoreCustomerLoginRequest("customer@example.test", "StrongPassword1!"),
            CancellationToken.None));
    }

    [Fact]
    public async Task CustomerOrderHistoryIsPagedAndLimitedToItsRegisteredStoreAndPasswordResetWorks()
    {
        await using var provider = CreateProvider();
        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await SeedStoreAsync(db, 10, 20, "sample");
        await SeedStoreAsync(db, 11, 21, "other");
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var emailSender = new EmailSenderStub();
        var service = CreateService(scope.ServiceProvider, emailSender);
        await service.RegisterAsync(
            "sample",
            new RegisterStoreCustomerRequest("Customer Name", "customer@example.test", "StrongPassword1!"),
            CancellationToken.None);
        var user = await users.FindByEmailAsync("customer@example.test");
        Assert.NotNull(user);
        var confirmationToken = await users.GenerateEmailConfirmationTokenAsync(user);
        Assert.NotNull(await service.ConfirmEmailAsync(
            "sample",
            new StoreCustomerEmailTokenRequest("customer@example.test", confirmationToken),
            CancellationToken.None));

        var firstOrder = CreateOrder(10, 20, "sample", "customer@example.test", "EC-0000000000000001");
        firstOrder.CreatedAt = DateTimeOffset.UtcNow.AddDays(-1);
        var latestOrder = CreateOrder(10, 20, "sample", "customer@example.test", "EC-0000000000000004");
        var olderOrder = CreateOrder(10, 20, "sample", "customer@example.test", "EC-0000000000000005");
        olderOrder.CreatedAt = DateTimeOffset.UtcNow.AddDays(-2);
        db.CommerceOrders.AddRange(
            firstOrder,
            CreateOrder(11, 21, "other", "customer@example.test", "EC-0000000000000002"),
            CreateOrder(10, 20, "sample", "another@example.test", "EC-0000000000000003"),
            latestOrder,
            olderOrder);
        await db.SaveChangesAsync();

        Assert.True(await service.CanAccessStoreAsync("sample", user.Id, 10, 20, CancellationToken.None));
        Assert.False(await service.CanAccessStoreAsync("other", user.Id, 10, 20, CancellationToken.None));
        var firstPage = await service.GetOrdersPageAsync("sample", user.Id, 10, 20, 1, 2, CancellationToken.None);
        Assert.NotNull(firstPage);
        Assert.Equal(3, firstPage.TotalCount);
        Assert.Equal(2, firstPage.TotalPages);
        Assert.Equal(
            ["EC-0000000000000004", "EC-0000000000000001"],
            firstPage.Items.Select(order => order.OrderNumber));

        var secondPage = await service.GetOrdersPageAsync("sample", user.Id, 10, 20, 2, 2, CancellationToken.None);
        Assert.NotNull(secondPage);
        Assert.Equal(2, secondPage.Page);
        Assert.Equal("EC-0000000000000005", Assert.Single(secondPage.Items).OrderNumber);
        Assert.Null(await service.GetOrdersPageAsync("other", user.Id, 10, 21, 1, 25, CancellationToken.None));

        var resetToken = await users.GeneratePasswordResetTokenAsync(user);
        var errors = await service.ResetPasswordAsync(
            "sample",
            new StoreCustomerPasswordResetRequest(
                "customer@example.test",
                resetToken,
                "NewStrongPassword2!"),
            CancellationToken.None);
        Assert.Null(errors);
        Assert.NotNull(await service.LoginAsync(
            "sample",
            new StoreCustomerLoginRequest("customer@example.test", "NewStrongPassword2!"),
            CancellationToken.None));
    }

    [Fact]
    public async Task CustomerCanSaveMobileNumberAndReceivesItInTheUpdatedSession()
    {
        await using var provider = CreateProvider();
        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await SeedStoreAsync(db, 10, 20, "sample");
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var service = CreateService(scope.ServiceProvider, new EmailSenderStub());
        await service.RegisterAsync(
            "sample",
            new RegisterStoreCustomerRequest("Customer Name", "customer@example.test", "StrongPassword1!"),
            CancellationToken.None);
        var user = await users.FindByEmailAsync("customer@example.test");
        Assert.NotNull(user);
        var confirmationToken = await users.GenerateEmailConfirmationTokenAsync(user);
        Assert.NotNull(await service.ConfirmEmailAsync(
            "sample",
            new StoreCustomerEmailTokenRequest("customer@example.test", confirmationToken),
            CancellationToken.None));
        user.ProfileImageUrl = $"/api/v1/account/profile/image/{user.Id}/avatar.jpg";
        Assert.True((await users.UpdateAsync(user)).Succeeded);

        var updatedSession = await service.UpdateProfileAsync(
            "sample",
            user.Id,
            10,
            20,
            new UpdateStoreCustomerProfileRequest("+880 1712 345678"),
            CancellationToken.None);

        Assert.NotNull(updatedSession);
        Assert.Equal("+880 1712 345678", updatedSession.Phone);
        Assert.Equal(user.ProfileImageUrl, updatedSession.ProfileImageUrl);
        Assert.Equal("+880 1712 345678", (await users.FindByIdAsync(user.Id.ToString()))!.PhoneNumber);
        Assert.Equal("+880 1712 345678", (await service.LoginAsync(
            "sample",
            new StoreCustomerLoginRequest("customer@example.test", "StrongPassword1!"),
            CancellationToken.None))!.Phone);
        Assert.Null(await service.UpdateProfileAsync(
            "other",
            user.Id,
            10,
            20,
            new UpdateStoreCustomerProfileRequest("+880 1712 345678"),
            CancellationToken.None));
    }

    [Fact]
    public async Task CustomerProfileRejectsBlankMobileNumber()
    {
        await using var provider = CreateProvider();
        using var scope = provider.CreateScope();
        var service = CreateService(scope.ServiceProvider, new EmailSenderStub());

        var exception = await Assert.ThrowsAsync<CommerceCustomerAccountValidationException>(() =>
            service.UpdateProfileAsync(
                "sample",
                1,
                10,
                20,
                new UpdateStoreCustomerProfileRequest(" "),
                CancellationToken.None));

        Assert.Contains("phone", exception.Errors.Keys);
    }

    [Fact]
    public async Task CustomerAccountsCannotRegisterWhenTheCompanyFeatureIsDisabled()
    {
        await using var provider = CreateProvider();
        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await SeedStoreAsync(db, 10, 20, "disabled", customerAccountsEnabled: false);
        var service = CreateService(scope.ServiceProvider, new EmailSenderStub());

        await Assert.ThrowsAsync<CommerceStoreNotFoundException>(() =>
            service.RegisterAsync(
                "disabled",
                new RegisterStoreCustomerRequest("Customer Name", "customer@example.test", "StrongPassword1!"),
                CancellationToken.None));
    }

    private static CommerceCustomerAccountService CreateService(
        IServiceProvider services,
        IEmailSender emailSender) =>
        new(
            services.GetRequiredService<AppDbContext>(),
            services.GetRequiredService<UserManager<ApplicationUser>>(),
            services.GetRequiredService<SignInManager<ApplicationUser>>(),
            new TokenServiceStub(),
            emailSender,
            Options.Create(new EmailOptions
            {
                FrontendBaseUrl = "https://main.example.test",
                CommerceFrontendBaseUrl = "https://storefront.example.test"
            }),
            services.GetRequiredService<ILogger<CommerceCustomerAccountService>>());

    private static async Task SeedStoreAsync(
        AppDbContext db,
        long tenantId,
        long companyId,
        string slug,
        bool customerAccountsEnabled = true)
    {
        if (!await db.Tenants.IgnoreQueryFilters().AnyAsync(item => item.Id == tenantId))
            db.Tenants.Add(new Tenant { Id = tenantId, Name = $"Tenant {tenantId}", Slug = slug });
        db.Companies.Add(new Company
        {
            Id = companyId,
            TenantId = tenantId,
            Code = $"C{companyId}",
            LegalName = $"Company {companyId}",
            FunctionalCurrencyCode = "USD"
        });
        db.CommerceStoreSettings.Add(new CommerceStoreSettings
        {
            TenantId = tenantId,
            CompanyId = companyId,
            StoreSlug = slug,
            IsEnabled = true,
            CustomerAccountsEnabled = customerAccountsEnabled
        });
        await db.SaveChangesAsync();
    }

    private static CommerceOrder CreateOrder(
        long tenantId,
        long companyId,
        string storeSlug,
        string customerEmail,
        string orderNumber) =>
        new()
        {
            TenantId = tenantId,
            CompanyId = companyId,
            PartyId = 1,
            StoreSlug = storeSlug,
            OrderNumber = orderNumber,
            Status = "PendingPayment",
            PaymentMethod = "CashOnDelivery",
            PaymentStatus = "Due",
            DeliveryMethod = "Standard delivery",
            CustomerName = "Customer",
            CustomerEmail = customerEmail,
            CustomerPhone = "+8801000000000",
            AddressLine1 = "Street",
            City = "Dhaka",
            CountryCode = "BD",
            CurrencyCode = "USD",
            LinesJson = JsonSerializer.Serialize(new[]
            {
                new CommerceOrderLineDto(1, "SKU-1", "Product", 1, 10, 10)
            }),
            CheckoutRequestJson = "{}",
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        };

    private static ServiceProvider CreateProvider()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDataProtection();
        services.AddAuthentication();
        services.AddHttpContextAccessor();
        services.AddSingleton<ICurrentTenant>(new CurrentTenantStub());
        services.AddDbContext<AppDbContext>(options =>
            options.UseInMemoryDatabase(Guid.NewGuid().ToString())
                .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning)));
        services.AddIdentityCore<ApplicationUser>(options =>
            {
                options.User.RequireUniqueEmail = true;
                options.Password.RequiredLength = 8;
                options.Password.RequireDigit = true;
                options.Password.RequireNonAlphanumeric = true;
                options.Lockout.AllowedForNewUsers = true;
            })
            .AddEntityFrameworkStores<AppDbContext>()
            .AddSignInManager()
            .AddDefaultTokenProviders();
        return services.BuildServiceProvider();
    }

    private sealed class CurrentTenantStub : ICurrentTenant
    {
        public long? TenantId => 10;
        public long? UserId => null;
    }

    private sealed class TokenServiceStub : ITokenService
    {
        public string CreateToken(long userId, string email, long tenantId, string role) => "workspace-token";
        public string CreateStoreCustomerToken(long userId, string email, long tenantId, long companyId) =>
            "store-customer-token";
    }

    private sealed class EmailSenderStub : IEmailSender
    {
        public bool IsConfigured => true;
        public bool CanSendEmail => true;
        public string LastEmail { get; private set; } = string.Empty;
        public string LastHtmlBody { get; private set; } = string.Empty;

        public Task SendPasswordResetAsync(string email, string resetLink, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task SendEmailAsync(
            string email,
            string subject,
            string htmlBody,
            string textBody,
            CancellationToken cancellationToken)
        {
            LastEmail = email;
            LastHtmlBody = htmlBody;
            return Task.CompletedTask;
        }
    }
}
