using System.Net.Mail;
using System.Text.Encodings.Web;
using System.Text.Json;
using Finora.Application.Abstractions;
using Finora.Application.Billing;
using Finora.Application.Common;
using Finora.Application.Ecommerce;
using Finora.Domain.Entities;
using Finora.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System.Net;

namespace Finora.Infrastructure.Authentication;

public sealed class CommerceCustomerAccountService(
    AppDbContext db,
    UserManager<ApplicationUser> userManager,
    SignInManager<ApplicationUser> signInManager,
    ITokenService tokenService,
    IEmailSender emailSender,
    IOptions<EmailOptions> emailOptions,
    ILogger<CommerceCustomerAccountService> logger) : ICommerceCustomerAccountService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private const string RegistrationMessage =
        "If an account can be created, check your email for a verification link. Existing customers can sign in with their account.";
    private const string InvalidResetTokenMessage = "This reset link is invalid or has expired. Request a new one.";

    public async Task<StoreCustomerRegistrationResult> RegisterAsync(
        string storeSlug,
        RegisterStoreCustomerRequest request,
        CancellationToken cancellationToken)
    {
        var (displayName, email, password) = ValidateRegistration(request);
        var store = await ResolveStoreAsync(storeSlug, cancellationToken)
            ?? throw new CommerceStoreNotFoundException("This store is unavailable.");
        var user = await userManager.FindByEmailAsync(email);

        if (user is not null)
        {
            var passwordCheck = await signInManager.CheckPasswordSignInAsync(
                user,
                password,
                lockoutOnFailure: true);
            if (!passwordCheck.Succeeded) return new StoreCustomerRegistrationResult(RegistrationMessage, null);

            if (!user.EmailConfirmed && !emailSender.IsConfigured)
                throw new CommerceCustomerEmailUnavailableException();
            await EnsureAccountMappingAsync(user.Id, store, cancellationToken);
            if (user.EmailConfirmed)
                return new StoreCustomerRegistrationResult(
                    "You are signed in.",
                    CreateSession(user, store));
        }
        else
        {
            if (!emailSender.IsConfigured) throw new CommerceCustomerEmailUnavailableException();
            user = new ApplicationUser
            {
                UserName = email,
                Email = email,
                DisplayName = displayName
            };
            var createResult = await userManager.CreateAsync(user, password);
            if (!createResult.Succeeded)
            {
                if (createResult.Errors.Any(error =>
                        error.Code is "DuplicateEmail" or "DuplicateUserName"))
                    return new StoreCustomerRegistrationResult(RegistrationMessage, null);

                throw new CommerceCustomerAccountValidationException(
                    createResult.Errors
                        .Select(error => (
                            Key: error.Code.StartsWith("Password", StringComparison.OrdinalIgnoreCase)
                                ? "password"
                                : "email",
                            error.Description))
                        .GroupBy(error => error.Key)
                        .ToDictionary(
                            group => group.Key,
                            group => group.Select(error => error.Description).ToArray()));
            }
        }

        await EnsureAccountMappingAsync(user.Id, store, cancellationToken);
        await SendVerificationEmailAsync(user, store, cancellationToken);
        return new StoreCustomerRegistrationResult(RegistrationMessage, null);
    }

    public async Task<StoreCustomerSessionDto?> LoginAsync(
        string storeSlug,
        StoreCustomerLoginRequest request,
        CancellationToken cancellationToken)
    {
        var (email, password) = ValidateLogin(request);
        var store = await ResolveStoreAsync(storeSlug, cancellationToken);
        if (store is null) return null;

        var user = await userManager.FindByEmailAsync(email);
        if (user is null ||
            !user.EmailConfirmed ||
            !await HasAccountMappingAsync(user.Id, store, cancellationToken))
            return null;

        var result = await signInManager.CheckPasswordSignInAsync(
            user,
            password,
            lockoutOnFailure: true);
        return result.Succeeded ? CreateSession(user, store) : null;
    }

    public async Task<StoreCustomerSessionDto?> ConfirmEmailAsync(
        string storeSlug,
        StoreCustomerEmailTokenRequest request,
        CancellationToken cancellationToken)
    {
        var email = request.Email?.Trim() ?? string.Empty;
        var token = request.Token ?? string.Empty;
        if (!IsValidEmail(email) || token.Length is 0 or > 4096) return null;

        var store = await ResolveStoreAsync(storeSlug, cancellationToken);
        var user = await userManager.FindByEmailAsync(email);
        if (store is null ||
            user is null ||
            !await HasAccountMappingAsync(user.Id, store, cancellationToken))
            return null;

        var provider = userManager.Options.Tokens.EmailConfirmationTokenProvider;
        var isValid = await userManager.VerifyUserTokenAsync(
            user,
            provider,
            UserManager<ApplicationUser>.ConfirmEmailTokenPurpose,
            token);
        if (!isValid) return null;

        if (!user.EmailConfirmed)
        {
            var result = await userManager.ConfirmEmailAsync(user, token);
            if (!result.Succeeded) return null;
        }

        return CreateSession(user, store);
    }

    public async Task<StoreCustomerSessionDto?> UpdateProfileAsync(
        string storeSlug,
        long userId,
        long tenantId,
        long companyId,
        UpdateStoreCustomerProfileRequest request,
        CancellationToken cancellationToken)
    {
        var phone = request.Phone?.Trim() ?? string.Empty;
        if (phone.Length == 0)
            throw new CommerceCustomerAccountValidationException(
                new Dictionary<string, string[]> { ["phone"] = ["Enter a mobile number."] });
        if (phone.Length > 40)
            throw new CommerceCustomerAccountValidationException(
                new Dictionary<string, string[]> { ["phone"] = ["Mobile number must be 40 characters or fewer."] });

        var store = await ResolveStoreAsync(storeSlug, cancellationToken);
        if (store is null ||
            store.TenantId != tenantId ||
            store.CompanyId != companyId ||
            !await HasAccountMappingAsync(userId, store, cancellationToken))
            return null;

        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user?.Email is null || !user.EmailConfirmed) return null;

        user.PhoneNumber = phone;
        var result = await userManager.UpdateAsync(user);
        if (!result.Succeeded)
            throw new CommerceCustomerAccountValidationException(
                new Dictionary<string, string[]>
                {
                    ["phone"] = result.Errors.Select(error => error.Description).ToArray()
                });

        return CreateSession(user, store);
    }

    public async Task<bool> RequestPasswordResetAsync(
        string storeSlug,
        string? email,
        CancellationToken cancellationToken)
    {
        if (!emailSender.IsConfigured) return false;

        var normalizedEmail = email?.Trim() ?? string.Empty;
        if (!IsValidEmail(normalizedEmail)) return true;

        var store = await ResolveStoreAsync(storeSlug, cancellationToken);
        if (store is null) return true;

        var user = await userManager.FindByEmailAsync(normalizedEmail);
        if (user is null ||
            !user.EmailConfirmed ||
            !await HasAccountMappingAsync(user.Id, store, cancellationToken))
            return true;

        var token = await userManager.GeneratePasswordResetTokenAsync(user);
        var resetLink = BuildAccountLink(
            store.StoreSlug,
            ("resetPassword", token),
            ("email", user.Email ?? normalizedEmail));
        await SendAccountEmailAsync(
            user.Email ?? normalizedEmail,
            "Reset your store customer password",
            $"<p>We received a request to reset your account password.</p><p><a href=\"{HtmlEncoder.Default.Encode(resetLink)}\">Reset your password</a></p><p>This link expires in 30 minutes. If you did not request a reset, you can ignore this email.</p>",
            $"Reset your password using this link: {resetLink}\n\nThis link expires in 30 minutes. If you did not request a reset, ignore this email.",
            cancellationToken);
        return true;
    }

    public async Task<IReadOnlyDictionary<string, string[]>?> ResetPasswordAsync(
        string storeSlug,
        StoreCustomerPasswordResetRequest request,
        CancellationToken cancellationToken)
    {
        var email = request.Email?.Trim() ?? string.Empty;
        var token = request.Token ?? string.Empty;
        var newPassword = request.NewPassword ?? string.Empty;
        var errors = new Dictionary<string, string[]>();
        if (!IsValidEmail(email)) errors["email"] = ["Enter a valid email address."];
        if (token.Length is 0 or > 4096) errors["token"] = [InvalidResetTokenMessage];
        if (newPassword.Length is 0 or > 256)
            errors["newPassword"] = ["Enter a password between 1 and 256 characters."];
        if (errors.Count != 0) return errors;

        var store = await ResolveStoreAsync(storeSlug, cancellationToken);
        var user = await userManager.FindByEmailAsync(email);
        if (store is null ||
            user is null ||
            !user.EmailConfirmed ||
            !await HasAccountMappingAsync(user.Id, store, cancellationToken))
            return new Dictionary<string, string[]> { ["token"] = [InvalidResetTokenMessage] };

        var result = await userManager.ResetPasswordAsync(user, token, newPassword);
        if (result.Succeeded) return null;

        return result.Errors
            .Select(error => error.Code == "InvalidToken"
                ? ("token", InvalidResetTokenMessage)
                : ("newPassword", error.Description))
            .GroupBy(error => error.Item1)
            .ToDictionary(group => group.Key, group => group.Select(error => error.Item2).ToArray());
    }

    public async Task<bool> CanAccessStoreAsync(
        string storeSlug,
        long userId,
        long tenantId,
        long companyId,
        CancellationToken cancellationToken)
    {
        var store = await ResolveStoreAsync(storeSlug, cancellationToken);
        return store is not null &&
               store.TenantId == tenantId &&
               store.CompanyId == companyId &&
               await HasAccountMappingAsync(userId, store, cancellationToken);
    }

    public async Task<PagedResultDto<StoreCustomerOrderDto>?> GetOrdersPageAsync(
        string storeSlug,
        long userId,
        long tenantId,
        long companyId,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var store = await ResolveStoreAsync(storeSlug, cancellationToken);
        if (store is null ||
            store.TenantId != tenantId ||
            store.CompanyId != companyId ||
            !await HasAccountMappingAsync(userId, store, cancellationToken))
            return null;

        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user?.Email is null || !user.EmailConfirmed) return null;
        var normalizedEmail = user.Email.ToUpperInvariant();

        var query = db.CommerceOrders.IgnoreQueryFilters().AsNoTracking()
            .Where(order =>
                order.TenantId == store.TenantId &&
                order.CompanyId == store.CompanyId &&
                order.StoreSlug == store.StoreSlug &&
                order.CustomerEmail.ToUpper() == normalizedEmail);
        var totalCount = await query.CountAsync(cancellationToken);
        var totalPages = (int)Math.Ceiling(totalCount / (double)pageSize);
        var normalizedPage = totalPages == 0 ? 1 : Math.Min(page, totalPages);
        var orders = await query
            .OrderByDescending(order => order.CreatedAt)
            .ThenByDescending(order => order.Id)
            .Skip((normalizedPage - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return new PagedResultDto<StoreCustomerOrderDto>(
            orders.Select(order => new StoreCustomerOrderDto(
                order.OrderNumber,
                order.Status,
                order.PaymentMethod,
                order.PaymentStatus,
                order.CurrencyCode,
                order.GrandTotal,
                order.CreatedAt,
                JsonSerializer.Deserialize<List<CommerceOrderLineDto>>(order.LinesJson, JsonOptions)
                    ?? throw new InvalidOperationException("The saved commerce order lines are invalid."),
                order.DiscountTotal,
                order.ShippingTotal,
                order.DeliveryMethod,
                order.CouponCode,
                JsonSerializer.Deserialize<TaxComponentDto[]>(order.TaxBreakdownJson, JsonOptions)
                    ?? throw new InvalidOperationException("The saved commerce order tax breakdown is invalid.")))
                .ToList(),
            normalizedPage,
            pageSize,
            totalCount,
            totalPages);
    }

    private async Task<ResolvedStore?> ResolveStoreAsync(
        string storeSlug,
        CancellationToken cancellationToken)
    {
        var slug = storeSlug.Trim().ToLowerInvariant();
        if (slug.Length == 0) return null;

        return await (
            from settings in db.CommerceStoreSettings.IgnoreQueryFilters().AsNoTracking()
            join company in db.Companies.IgnoreQueryFilters().AsNoTracking()
                on new { settings.TenantId, settings.CompanyId }
                equals new { company.TenantId, CompanyId = company.Id }
            join tenant in db.Tenants.IgnoreQueryFilters().AsNoTracking()
                on settings.TenantId equals tenant.Id
            where settings.StoreSlug == slug &&
                  settings.IsEnabled &&
                  settings.CustomerAccountsEnabled &&
                  tenant.Status == "active"
            select new ResolvedStore(
                settings.TenantId,
                company.Id,
                settings.StoreSlug,
                company.LegalName))
            .SingleOrDefaultAsync(cancellationToken);
    }

    private Task<bool> HasAccountMappingAsync(
        long userId,
        ResolvedStore store,
        CancellationToken cancellationToken) =>
        db.CommerceCustomerAccounts.IgnoreQueryFilters().AnyAsync(
            account =>
                account.TenantId == store.TenantId &&
                account.CompanyId == store.CompanyId &&
                account.UserId == userId,
            cancellationToken);

    private async Task EnsureAccountMappingAsync(
        long userId,
        ResolvedStore store,
        CancellationToken cancellationToken)
    {
        if (await HasAccountMappingAsync(userId, store, cancellationToken)) return;

        db.CommerceCustomerAccounts.Add(new CommerceCustomerAccount
        {
            TenantId = store.TenantId,
            CompanyId = store.CompanyId,
            UserId = userId,
            CreatedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task SendVerificationEmailAsync(
        ApplicationUser user,
        ResolvedStore store,
        CancellationToken cancellationToken)
    {
        var token = await userManager.GenerateEmailConfirmationTokenAsync(user);
        var verificationLink = BuildAccountLink(
            store.StoreSlug,
            ("verifyEmail", token),
            ("email", user.Email ?? string.Empty));
        await SendAccountEmailAsync(
            user.Email ?? throw new InvalidOperationException("The customer account has no email address."),
            "Verify your store customer account",
            $"<p>Verify your email address to access your {HtmlEncoder.Default.Encode(store.StoreName)} store account.</p><p><a href=\"{HtmlEncoder.Default.Encode(verificationLink)}\">Verify email address</a></p><p>This link expires in 30 minutes.</p>",
            $"Verify your email address using this link: {verificationLink}\n\nThis link expires in 30 minutes.",
            cancellationToken);
    }

    private async Task SendAccountEmailAsync(
        string email,
        string subject,
        string htmlBody,
        string textBody,
        CancellationToken cancellationToken)
    {
        try
        {
            await emailSender.SendEmailAsync(email, subject, htmlBody, textBody, cancellationToken);
        }
        catch (SmtpException exception)
        {
            logger.LogError(exception, "Could not deliver a store customer account email.");
            throw new CommerceCustomerEmailUnavailableException();
        }
        catch (InvalidOperationException exception)
        {
            logger.LogError(exception, "Store customer account email settings are incomplete.");
            throw new CommerceCustomerEmailUnavailableException();
        }
    }

    private StoreCustomerSessionDto CreateSession(ApplicationUser user, ResolvedStore store)
    {
        var email = user.Email ?? throw new InvalidOperationException("The customer account has no email address.");
        return new StoreCustomerSessionDto(
            tokenService.CreateStoreCustomerToken(user.Id, email, store.TenantId, store.CompanyId),
            email,
            string.IsNullOrWhiteSpace(user.DisplayName) ? email : user.DisplayName,
            user.PhoneNumber ?? string.Empty)
        {
            ProfileImageUrl = user.ProfileImageUrl
        };
    }

    private string BuildAccountLink(string storeSlug, params (string Key, string Value)[] query)
    {
        var parameters = string.Join(
            "&",
            query.Select(item => $"{Uri.EscapeDataString(item.Key)}={Uri.EscapeDataString(item.Value)}"));
        var storefrontBaseUrl = string.IsNullOrWhiteSpace(emailOptions.Value.CommerceFrontendBaseUrl)
            ? emailOptions.Value.FrontendBaseUrl
            : emailOptions.Value.CommerceFrontendBaseUrl;
        return $"{storefrontBaseUrl.TrimEnd('/')}/shop/{Uri.EscapeDataString(storeSlug)}?{parameters}";
    }

    private static (string DisplayName, string Email, string Password) ValidateRegistration(
        RegisterStoreCustomerRequest request)
    {
        var displayName = request.DisplayName?.Trim() ?? string.Empty;
        var email = request.Email?.Trim() ?? string.Empty;
        var password = request.Password ?? string.Empty;
        var errors = new Dictionary<string, string[]>();
        if (displayName.Length is 0 or > 200)
            errors["displayName"] = ["Enter a name between 1 and 200 characters."];
        if (!IsValidEmail(email)) errors["email"] = ["Enter a valid email address."];
        if (password.Length is 0 or > 256)
            errors["password"] = ["Enter a password between 1 and 256 characters."];
        if (errors.Count != 0) throw new CommerceCustomerAccountValidationException(errors);
        return (displayName, email, password);
    }

    private static (string Email, string Password) ValidateLogin(StoreCustomerLoginRequest request)
    {
        var email = request.Email?.Trim() ?? string.Empty;
        var password = request.Password ?? string.Empty;
        var errors = new Dictionary<string, string[]>();
        if (!IsValidEmail(email)) errors["email"] = ["Enter a valid email address."];
        if (password.Length is 0 or > 256)
            errors["password"] = ["Enter a password between 1 and 256 characters."];
        if (errors.Count != 0) throw new CommerceCustomerAccountValidationException(errors);
        return (email, password);
    }

    private static bool IsValidEmail(string email) =>
        email.Length is > 0 and <= 320 &&
        MailAddress.TryCreate(email, out var address) &&
        string.Equals(address.Address, email, StringComparison.OrdinalIgnoreCase);

    private sealed record ResolvedStore(
        long TenantId,
        long CompanyId,
        string StoreSlug,
        string StoreName);
}
