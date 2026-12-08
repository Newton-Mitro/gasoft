using Finora.Application.Abstractions;
using Finora.Application.Billing;
using Finora.Application.Inventory;
using Finora.Application.Pos;
using Finora.Infrastructure.Payments;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using System.Text.Json;

namespace Finora.Api.Endpoints;

public static class BillingEndpoints
{
    public static IEndpointRouteBuilder MapBillingEndpoints(this IEndpointRouteBuilder app)
    {
        var stripePayments = app.MapGroup("/api/v1/payments/stripe").AllowAnonymous();
        stripePayments.MapPost("/webhook", async (
            HttpRequest request,
            IStripePaymentService service,
            CancellationToken cancellationToken) =>
        {
            var signature = request.Headers["Stripe-Signature"].ToString();
            using var reader = new StreamReader(request.Body);
            var payload = await reader.ReadToEndAsync(cancellationToken);
            try
            {
                await service.HandleWebhookAsync(payload, signature, cancellationToken);
                return Results.Ok();
            }
            catch (StripeWebhookSignatureException)
            {
                return Results.BadRequest(new { error = "The Stripe webhook signature is invalid." });
            }
            catch (JsonException)
            {
                return Results.BadRequest(new { error = "The Stripe webhook payload is invalid." });
            }
        });

        stripePayments.MapGet("/return", async (
            string transactionId,
            string? sessionId,
            IStripePaymentService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                var result = await service.HandleReturnAsync(
                    transactionId,
                    sessionId,
                    cancelled: false,
                    cancellationToken);
                return Results.Redirect(result.RedirectUrl);
            }
            catch (KeyNotFoundException exception)
            {
                return Results.NotFound(new { error = exception.Message });
            }
        });

        stripePayments.MapGet("/cancel", async (
            string transactionId,
            IStripePaymentService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                var result = await service.HandleReturnAsync(
                    transactionId,
                    sessionId: null,
                    cancelled: true,
                    cancellationToken);
                return Results.Redirect(result.RedirectUrl);
            }
            catch (KeyNotFoundException exception)
            {
                return Results.NotFound(new { error = exception.Message });
            }
        });

        var sslCommerzCallbacks = app.MapGroup("/api/v1/payments/sslcommerz");
        foreach (var callbackKind in new[] { "success", "fail", "cancel", "ipn" })
        {
            sslCommerzCallbacks.MapPost($"/{callbackKind}", async (
                HttpRequest request,
                ISslCommerzPaymentService service,
                ITenantLicensePurchaseService licensePurchases,
                IOptions<SslCommerzOptions> options,
                CancellationToken cancellationToken) =>
            {
                if (!request.HasFormContentType)
                    return Results.BadRequest(new { error = "SSLCOMMERZ callbacks must use form data." });
                var form = await request.ReadFormAsync(cancellationToken);
                try
                {
                    var values = form.ToDictionary(pair => pair.Key, pair => (string?)pair.Value.ToString());
                    var transactionId = form["tran_id"].ToString();
                    var result = transactionId.StartsWith("LIC-", StringComparison.Ordinal)
                        ? await licensePurchases.HandleCallbackAsync(callbackKind, values, cancellationToken)
                        : await service.HandleCallbackAsync(callbackKind, values, cancellationToken);
                    if (callbackKind == "ipn")
                        return Results.Ok(new { status = result.Status });

                    if (result.RedirectUrl is not null)
                        return Results.Redirect(result.RedirectUrl);
                    if (transactionId.StartsWith("LIC-", StringComparison.Ordinal))
                        return Results.Problem("Could not resolve the license payment return URL.", statusCode: 503);

                    return RedirectToPos(options.Value.PosReturnUrl, result.Status, result.TransactionId)
                        ?? Results.Problem("The POS return URL is not configured.", statusCode: 503);
                }
                catch (SslCommerzPaymentValidationException exception)
                {
                    return Results.ValidationProblem(exception.Errors.ToDictionary());
                }
                catch (SslCommerzGatewayUnavailableException exception)
                {
                    return Results.Problem(exception.Message, statusCode: 503);
                }
                catch (SslCommerzGatewayException exception)
                {
                    if (callbackKind != "ipn")
                    {
                        var transactionId = form["tran_id"].ToString();
                        var redirect = RedirectToPos(options.Value.PosReturnUrl, "Initiated", transactionId);
                        if (redirect is not null)
                            return redirect;
                    }
                    return Results.Problem(exception.Message, statusCode: 502);
                }
            }).AllowAnonymous();
        }

        var companies = app.MapGroup("/api/v1/companies/{companyId:long}")
            .RequireAuthorization()
            .AddEndpointFilterFactory(RequestShapeValidationEndpointFilter.Create);

        companies.MapGet("/pos/settings", async (
            long companyId,
            IPosSettingsService service,
            CancellationToken cancellationToken) =>
        {
            var settings = await service.GetAsync(companyId, cancellationToken);
            return settings is null
                ? Results.NotFound(new { error = "Company was not found in this tenant." })
                : Results.Ok(settings);
        });

        companies.MapPut("/pos/settings", async (
            long companyId,
            SavePosSettingsRequest request,
            IPosSettingsService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                var settings = await service.SaveAsync(companyId, request, cancellationToken);
                return settings is null
                    ? Results.NotFound(new { error = "Company was not found in this tenant." })
                    : Results.Ok(settings);
            }
            catch (PosSettingsValidationException exception)
            {
                return Results.ValidationProblem(exception.Errors);
            }
        })
        .RequireAuthorization(policy => policy.RequireRole("Owner", "Admin"));

        companies.MapPost("/pos/checkout", async (
            long companyId,
            CheckoutPosSaleRequest request,
            IBillingService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                return Results.Ok(await service.CheckoutPosSaleAsync(companyId, request, cancellationToken));
            }
            catch (BillingValidationException exception) { return ValidationProblem(exception); }
            catch (BillingConflictException exception) { return Results.Conflict(new { error = exception.Message }); }
            catch (InventoryValidationException exception)
            {
                return Results.ValidationProblem(exception.Errors.ToDictionary(error => error.Key, error => error.Value));
            }
            catch (InventoryConflictException exception) { return Results.Conflict(new { error = exception.Message }); }
            catch (KeyNotFoundException exception) { return Results.NotFound(new { error = exception.Message }); }
        });

        companies.MapPost("/pos/sslcommerz", async (
            long companyId,
            StartSslCommerzPaymentRequest request,
            ISslCommerzPaymentService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                return Results.Ok(await service.StartAsync(companyId, request, cancellationToken));
            }
            catch (SslCommerzPaymentValidationException exception)
            {
                return Results.ValidationProblem(exception.Errors.ToDictionary());
            }
            catch (SslCommerzGatewayUnavailableException exception)
            {
                return Results.Problem(exception.Message, statusCode: 503);
            }
            catch (SslCommerzGatewayException exception)
            {
                return Results.Problem(exception.Message, statusCode: 502);
            }
            catch (BillingValidationException exception) { return ValidationProblem(exception); }
            catch (BillingConflictException exception) { return Results.Conflict(new { error = exception.Message }); }
            catch (KeyNotFoundException exception) { return Results.NotFound(new { error = exception.Message }); }
        });

        companies.MapGet("/pos/sslcommerz/{transactionId}", async (
            long companyId,
            string transactionId,
            ISslCommerzPaymentService service,
            CancellationToken cancellationToken) =>
        {
            var status = await service.GetStatusAsync(companyId, transactionId, cancellationToken);
            return status is null ? Results.NotFound() : Results.Ok(status);
        });

        companies.MapPost("/pos/stripe", async (
            long companyId,
            StartStripePaymentRequest request,
            IStripePaymentService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                return Results.Ok(await service.StartAsync(companyId, request, cancellationToken));
            }
            catch (StripePaymentValidationException exception)
            {
                return Results.ValidationProblem(exception.Errors.ToDictionary());
            }
            catch (StripeGatewayUnavailableException exception)
            {
                return Results.Problem(exception.Message, statusCode: 503);
            }
            catch (StripeGatewayException exception)
            {
                return Results.Problem(exception.Message, statusCode: 502);
            }
            catch (BillingValidationException exception)
            {
                return ValidationProblem(exception);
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

        companies.MapGet("/pos/stripe/{transactionId}", async (
            long companyId,
            string transactionId,
            IStripePaymentService service,
            CancellationToken cancellationToken) =>
        {
            var status = await service.GetStatusAsync(companyId, transactionId, cancellationToken);
            return status is null ? Results.NotFound() : Results.Ok(status);
        });

        companies.MapPost("/pos/quote", async (
            long companyId,
            PosSaleQuoteRequest request,
            IBillingService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                return Results.Ok(await service.GetPosSaleQuoteAsync(companyId, request, cancellationToken));
            }
            catch (BillingValidationException exception) { return ValidationProblem(exception); }
            catch (KeyNotFoundException exception) { return Results.NotFound(new { error = exception.Message }); }
        });

        companies.MapGet("/sales-invoices", async (
            long companyId,
            IBillingService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                return Results.Ok(await service.GetInvoicesAsync(companyId, cancellationToken));
            }
            catch (KeyNotFoundException exception)
            {
                return Results.NotFound(new { error = exception.Message });
            }
        });
        companies.MapGet("/sales-invoices/page", async (
            long companyId,
            IBillingService service,
            CancellationToken cancellationToken,
            int page = 1,
            int pageSize = 25) =>
        {
            if (page < 1 || pageSize is < 1 or > 100)
                return Results.BadRequest(new { error = "Page must be positive and page size must be between 1 and 100." });
            try
            {
                return Results.Ok(await service.GetInvoicesPageAsync(companyId, page, pageSize, cancellationToken));
            }
            catch (KeyNotFoundException exception)
            {
                return Results.NotFound(new { error = exception.Message });
            }
        });

        companies.MapPost("/sales-invoices", async (
            long companyId,
            CreateInvoiceRequest request,
            IBillingService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                var invoice = await service.CreateInvoiceAsync(companyId, request, cancellationToken);
                return Results.Created($"/api/v1/companies/{companyId}/sales-invoices/{invoice.Id}", invoice);
            }
            catch (BillingValidationException exception)
            {
                return ValidationProblem(exception);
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

        companies.MapGet("/sales-invoices/{invoiceId:long}", async (
            long companyId,
            long invoiceId,
            IBillingService service,
            CancellationToken cancellationToken) =>
        {
            var invoice = await service.GetInvoiceAsync(companyId, invoiceId, cancellationToken);
            return invoice is null ? Results.NotFound() : Results.Ok(invoice);
        });

        companies.MapPut("/sales-invoices/{invoiceId:long}", async (
            long companyId,
            long invoiceId,
            UpdateInvoiceRequest request,
            IBillingService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                var invoice = await service.UpdateInvoiceAsync(companyId, invoiceId, request, cancellationToken);
                return invoice is null ? Results.NotFound() : Results.Ok(invoice);
            }
            catch (BillingValidationException exception)
            {
                return ValidationProblem(exception);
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

        companies.MapPost("/sales-invoices/{invoiceId:long}/post", async (
            long companyId,
            long invoiceId,
            PostSalesInvoiceRequest request,
            IBillingService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                var invoice = await service.PostInvoiceAsync(companyId, invoiceId, request, cancellationToken);
                return invoice is null ? Results.NotFound() : Results.Ok(invoice);
            }
            catch (BillingValidationException exception)
            {
                return ValidationProblem(exception);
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

        companies.MapGet("/sales-credit-notes", async (
            long companyId,
            IBillingService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                return Results.Ok(await service.GetSalesCreditNotesAsync(companyId, cancellationToken));
            }
            catch (KeyNotFoundException exception)
            {
                return Results.NotFound(new { error = exception.Message });
            }
        });
        companies.MapGet("/sales-credit-notes/page", async (
            long companyId,
            IBillingService service,
            CancellationToken cancellationToken,
            int page = 1,
            int pageSize = 25) =>
        {
            if (page < 1 || pageSize is < 1 or > 100)
                return Results.BadRequest(new { error = "Page must be positive and page size must be between 1 and 100." });
            try
            {
                return Results.Ok(await service.GetSalesCreditNotesPageAsync(companyId, page, pageSize, cancellationToken));
            }
            catch (KeyNotFoundException exception)
            {
                return Results.NotFound(new { error = exception.Message });
            }
        });
        companies.MapPost("/sales-credit-notes", async (
            long companyId,
            CreateSalesCreditNoteRequest request,
            IBillingService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                var note = await service.CreateSalesCreditNoteAsync(companyId, request, cancellationToken);
                return Results.Created($"/api/v1/companies/{companyId}/sales-credit-notes/{note.Id}", note);
            }
            catch (BillingValidationException exception) { return ValidationProblem(exception); }
            catch (BillingConflictException exception) { return Results.Conflict(new { error = exception.Message }); }
            catch (KeyNotFoundException exception) { return Results.NotFound(new { error = exception.Message }); }
        });

        companies.MapPost("/sales-credit-notes/{creditNoteId:long}/post", async (
            long companyId,
            long creditNoteId,
            PostSalesCreditNoteRequest request,
            IBillingService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                var note = await service.PostSalesCreditNoteAsync(companyId, creditNoteId, request, cancellationToken);
                return note is null ? Results.NotFound() : Results.Ok(note);
            }
            catch (BillingValidationException exception) { return ValidationProblem(exception); }
            catch (BillingConflictException exception) { return Results.Conflict(new { error = exception.Message }); }
            catch (KeyNotFoundException exception) { return Results.NotFound(new { error = exception.Message }); }
        });

        companies.MapPost("/sales-credit-notes/{creditNoteId:long}/refunds", async (
            long companyId,
            long creditNoteId,
            CreateCustomerRefundRequest request,
            IBillingService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                var refund = await service.RefundSalesCreditNoteAsync(companyId, creditNoteId, request, cancellationToken);
                return refund is null ? Results.NotFound() : Results.Created(
                    $"/api/v1/companies/{companyId}/sales-credit-notes/{creditNoteId}/refunds/{refund.Id}", refund);
            }
            catch (BillingValidationException exception) { return ValidationProblem(exception); }
            catch (BillingConflictException exception) { return Results.Conflict(new { error = exception.Message }); }
            catch (KeyNotFoundException exception) { return Results.NotFound(new { error = exception.Message }); }
        });

        companies.MapGet("/purchase-bills", async (
            long companyId,
            IBillingService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                return Results.Ok(await service.GetBillsAsync(companyId, cancellationToken));
            }
            catch (KeyNotFoundException exception)
            {
                return Results.NotFound(new { error = exception.Message });
            }
        });
        companies.MapGet("/purchase-bills/page", async (
            long companyId,
            IBillingService service,
            CancellationToken cancellationToken,
            int page = 1,
            int pageSize = 25) =>
        {
            if (page < 1 || pageSize is < 1 or > 100)
                return Results.BadRequest(new { error = "Page must be positive and page size must be between 1 and 100." });
            try
            {
                return Results.Ok(await service.GetBillsPageAsync(companyId, page, pageSize, cancellationToken));
            }
            catch (KeyNotFoundException exception)
            {
                return Results.NotFound(new { error = exception.Message });
            }
        });

        companies.MapPost("/purchase-bills", async (
            long companyId,
            CreateBillRequest request,
            IBillingService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                var bill = await service.CreateBillAsync(companyId, request, cancellationToken);
                return Results.Created($"/api/v1/companies/{companyId}/purchase-bills/{bill.Id}", bill);
            }
            catch (BillingValidationException exception)
            {
                return ValidationProblem(exception);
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

        companies.MapGet("/purchase-bills/{billId:long}", async (
            long companyId,
            long billId,
            IBillingService service,
            CancellationToken cancellationToken) =>
        {
            var bill = await service.GetBillAsync(companyId, billId, cancellationToken);
            return bill is null ? Results.NotFound() : Results.Ok(bill);
        });

        companies.MapPut("/purchase-bills/{billId:long}", async (
            long companyId,
            long billId,
            UpdateBillRequest request,
            IBillingService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                var bill = await service.UpdateBillAsync(companyId, billId, request, cancellationToken);
                return bill is null ? Results.NotFound() : Results.Ok(bill);
            }
            catch (BillingValidationException exception)
            {
                return ValidationProblem(exception);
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

        companies.MapPost("/purchase-bills/{billId:long}/post", async (
            long companyId,
            long billId,
            PostPurchaseBillRequest request,
            IBillingService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                var bill = await service.PostBillAsync(companyId, billId, request, cancellationToken);
                return bill is null ? Results.NotFound() : Results.Ok(bill);
            }
            catch (BillingValidationException exception)
            {
                return ValidationProblem(exception);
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

        companies.MapPost("/payments", async (
            long companyId,
            CreatePaymentRequest request,
            IBillingService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                var payment = await service.CreatePaymentAsync(companyId, request, cancellationToken);
                return Results.Created($"/api/v1/companies/{companyId}/payments/{payment.Id}", payment);
            }
            catch (BillingValidationException exception)
            {
                return ValidationProblem(exception);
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

        companies.MapGet("/payments", async (
            long companyId,
            IBillingService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                return Results.Ok(await service.GetPaymentsAsync(companyId, cancellationToken));
            }
            catch (KeyNotFoundException exception)
            {
                return Results.NotFound(new { error = exception.Message });
            }
        });
        companies.MapGet("/payments/page", async (
            long companyId,
            IBillingService service,
            CancellationToken cancellationToken,
            int page = 1,
            int pageSize = 25) =>
        {
            if (page < 1 || pageSize is < 1 or > 100)
                return Results.BadRequest(new { error = "Page must be positive and page size must be between 1 and 100." });
            try
            {
                return Results.Ok(await service.GetPaymentsPageAsync(companyId, page, pageSize, cancellationToken));
            }
            catch (KeyNotFoundException exception)
            {
                return Results.NotFound(new { error = exception.Message });
            }
        });

        companies.MapGet("/payments/{paymentId:long}", async (
            long companyId,
            long paymentId,
            IBillingService service,
            CancellationToken cancellationToken) =>
        {
            var payment = await service.GetPaymentAsync(companyId, paymentId, cancellationToken);
            return payment is null ? Results.NotFound() : Results.Ok(payment);
        });

        companies.MapPut("/payments/{paymentId:long}", async (
            long companyId,
            long paymentId,
            UpdatePaymentRequest request,
            IBillingService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                var payment = await service.UpdatePaymentAsync(companyId, paymentId, request, cancellationToken);
                return payment is null ? Results.NotFound() : Results.Ok(payment);
            }
            catch (BillingValidationException exception)
            {
                return ValidationProblem(exception);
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

        companies.MapPost("/payments/{paymentId:long}/allocations", async (
            long companyId,
            long paymentId,
            AllocatePaymentRequest request,
            IBillingService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                var payment = await service.AllocatePaymentAsync(companyId, paymentId, request, cancellationToken);
                return payment is null ? Results.NotFound() : Results.Ok(payment);
            }
            catch (BillingValidationException exception)
            {
                return ValidationProblem(exception);
            }
            catch (BillingConflictException exception)
            {
                return Results.Conflict(new { error = exception.Message });
            }
        });

        companies.MapPost("/payments/{paymentId:long}/post", async (
            long companyId,
            long paymentId,
            PostPaymentRequest request,
            IBillingService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                var payment = await service.PostPaymentAsync(companyId, paymentId, request, cancellationToken);
                return payment is null ? Results.NotFound() : Results.Ok(payment);
            }
            catch (BillingValidationException exception)
            {
                return ValidationProblem(exception);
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

    private static IResult ValidationProblem(BillingValidationException exception) =>
        Results.ValidationProblem(exception.Errors.ToDictionary(error => error.Key, error => error.Value));

    private static IResult? RedirectToPos(string baseUrl, string status, string transactionId)
    {
        if (string.IsNullOrWhiteSpace(transactionId) ||
            !Uri.TryCreate(baseUrl, UriKind.Absolute, out var posUrl) ||
            posUrl.Scheme != Uri.UriSchemeHttp && posUrl.Scheme != Uri.UriSchemeHttps)
            return null;
        var returnUrl = new UriBuilder(posUrl)
        {
            Query = $"sslcommerz_status={Uri.EscapeDataString(status)}&sslcommerz_transaction={Uri.EscapeDataString(transactionId)}"
        };
        return Results.Redirect(returnUrl.Uri.ToString());
    }
}
