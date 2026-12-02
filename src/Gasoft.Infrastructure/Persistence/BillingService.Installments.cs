using Gasoft.Application.Billing;
using Gasoft.Application.Common;
using Gasoft.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Gasoft.Infrastructure.Persistence;

public sealed partial class BillingService
{
    public async Task<PagedResultDto<InstallmentSaleSummaryDto>> GetPageAsync(
        long companyId,
        int page,
        int pageSize,
        InstallmentSaleFilter filter,
        CancellationToken cancellationToken)
    {
        await EnsureCompanyAsync(companyId, cancellationToken);
        ValidatePage(page, pageSize);
        var query = db.InstallmentSales.AsNoTracking()
            .Include(plan => plan.Invoice)
            .Where(plan => plan.CompanyId == companyId);
        var search = filter.Search?.Trim().ToLowerInvariant();
        if (!string.IsNullOrEmpty(search))
        {
            query = query.Where(plan =>
                plan.PlanNumber.ToLower().Contains(search) ||
                plan.Invoice!.InvoiceNumber.ToLower().Contains(search) ||
                db.Parties.Any(party =>
                    party.Id == plan.Invoice.CustomerId &&
                    party.DisplayName.ToLower().Contains(search)));
        }

        var status = filter.Status?.Trim();
        if (!string.IsNullOrEmpty(status))
        {
            if (status is not ("Active" or "Completed" or "Cancelled"))
                throw Validation("status", "Choose Active, Completed, or Cancelled.");
            query = query.Where(plan => plan.Status == status);
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var totalPages = (int)Math.Ceiling(totalCount / (double)pageSize);
        var normalizedPage = totalPages == 0 ? 1 : Math.Min(page, totalPages);
        var plans = await query
            .OrderByDescending(plan => plan.CreatedAt)
            .ThenByDescending(plan => plan.Id)
            .Skip((normalizedPage - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);
        var planIds = plans.Select(plan => plan.Id).ToArray();
        var customerIds = plans.Select(plan => plan.Invoice!.CustomerId).Distinct().ToArray();
        var customerNames = await db.Parties.AsNoTracking()
            .Where(party => customerIds.Contains(party.Id))
            .ToDictionaryAsync(party => party.Id, party => party.DisplayName, cancellationToken);
        var installments = await db.Installments.AsNoTracking()
            .Where(installment => planIds.Contains(installment.InstallmentSaleId))
            .OrderBy(installment => installment.Sequence)
            .ToListAsync(cancellationToken);
        var paidAmounts = await GetPostedInstallmentPaidAmountsAsync(planIds, cancellationToken);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var summaries = plans.Select(plan =>
        {
            var rows = installments.Where(installment => installment.InstallmentSaleId == plan.Id).ToArray();
            var paid = rows.Sum(row => paidAmounts.GetValueOrDefault((plan.Id, row.Id)));
            var remaining = rows.Sum(row => Math.Max(
                0,
                row.ScheduledAmount - paidAmounts.GetValueOrDefault((plan.Id, row.Id))));
            var overdue = rows
                .Where(row => row.DueDate < today)
                .Sum(row => Math.Max(0, row.ScheduledAmount - paidAmounts.GetValueOrDefault((plan.Id, row.Id))));
            var nextDueDate = rows
                .Where(row => row.ScheduledAmount > paidAmounts.GetValueOrDefault((plan.Id, row.Id)))
                .OrderBy(row => row.DueDate)
                .Select(row => (DateOnly?)row.DueDate)
                .FirstOrDefault();
            return new InstallmentSaleSummaryDto(
                plan.Id,
                plan.PlanNumber,
                plan.Status,
                plan.SalesInvoiceId,
                plan.Invoice!.InvoiceNumber,
                plan.Invoice.CustomerId,
                customerNames.GetValueOrDefault(plan.Invoice.CustomerId, ""),
                plan.Invoice.CurrencyCode,
                plan.PrincipalAmount,
                paid,
                remaining,
                nextDueDate,
                overdue,
                plan.Cadence,
                plan.InstallmentCount,
                plan.Revision);
        }).ToArray();

        return new PagedResultDto<InstallmentSaleSummaryDto>(
            summaries, normalizedPage, pageSize, totalCount, totalPages);
    }

    public async Task<PagedResultDto<InstallmentEligibleInvoiceDto>> GetEligibleInvoicesPageAsync(
        long companyId,
        int page,
        int pageSize,
        string? search,
        CancellationToken cancellationToken)
    {
        await EnsureCompanyAsync(companyId, cancellationToken);
        ValidatePage(page, pageSize);
        var invoices =
            from invoice in db.SalesInvoices.AsNoTracking()
            join party in db.Parties.AsNoTracking() on invoice.CustomerId equals party.Id
            where invoice.CompanyId == companyId &&
                  invoice.Status == "Posted" &&
                  invoice.CreditedTotal == 0 &&
                  invoice.RefundedTotal == 0 &&
                  invoice.GrandTotal - invoice.AllocatedTotal - invoice.CreditedTotal + invoice.RefundedTotal > 0 &&
                  !db.InstallmentSales.Any(plan => plan.SalesInvoiceId == invoice.Id) &&
                  !db.PaymentAllocations.Any(allocation =>
                      allocation.SalesInvoiceId == invoice.Id &&
                      db.Payments.Any(payment =>
                          payment.Id == allocation.PaymentId &&
                          payment.Status != "Posted"))
            select new { invoice, party };
        var normalizedSearch = search?.Trim().ToLowerInvariant();
        if (!string.IsNullOrEmpty(normalizedSearch))
        {
            invoices = invoices.Where(row =>
                row.invoice.InvoiceNumber.ToLower().Contains(normalizedSearch) ||
                row.party.DisplayName.ToLower().Contains(normalizedSearch));
        }

        var totalCount = await invoices.CountAsync(cancellationToken);
        var totalPages = (int)Math.Ceiling(totalCount / (double)pageSize);
        var normalizedPage = totalPages == 0 ? 1 : Math.Min(page, totalPages);
        var items = await invoices
            .OrderByDescending(row => row.invoice.InvoiceDate)
            .ThenByDescending(row => row.invoice.Id)
            .Skip((normalizedPage - 1) * pageSize)
            .Take(pageSize)
            .Select(row => new InstallmentEligibleInvoiceDto(
                row.invoice.Id,
                row.invoice.Revision,
                row.invoice.CustomerId,
                row.party.DisplayName,
                row.invoice.InvoiceNumber,
                row.invoice.InvoiceDate,
                row.invoice.CurrencyCode,
                row.invoice.GrandTotal,
                row.invoice.GrandTotal - row.invoice.AllocatedTotal -
                    row.invoice.CreditedTotal + row.invoice.RefundedTotal))
            .ToListAsync(cancellationToken);
        return new PagedResultDto<InstallmentEligibleInvoiceDto>(
            items, normalizedPage, pageSize, totalCount, totalPages);
    }

    public async Task<InstallmentSaleDto?> GetAsync(
        long companyId,
        long installmentSaleId,
        CancellationToken cancellationToken)
    {
        await EnsureCompanyAsync(companyId, cancellationToken);
        var plan = await db.InstallmentSales.AsNoTracking()
            .Include(item => item.Invoice)
            .SingleOrDefaultAsync(
                item => item.Id == installmentSaleId && item.CompanyId == companyId,
                cancellationToken);
        if (plan?.Invoice is null)
            return null;

        var customerName = await db.Parties.AsNoTracking()
            .Where(party => party.Id == plan.Invoice.CustomerId)
            .Select(party => party.DisplayName)
            .SingleAsync(cancellationToken);
        var installments = await db.Installments.AsNoTracking()
            .Where(item => item.InstallmentSaleId == plan.Id)
            .OrderBy(item => item.Sequence)
            .ToListAsync(cancellationToken);
        var paidAmounts = await GetPostedInstallmentPaidAmountsAsync([plan.Id], cancellationToken);
        return ToInstallmentSaleDto(plan, customerName, installments, paidAmounts);
    }

    public async Task<InstallmentSaleDto> CreateAsync(
        long companyId,
        CreateInstallmentSaleRequest request,
        CancellationToken cancellationToken)
    {
        var tenantId = EnsureTenant();
        await EnsureCompanyAsync(companyId, cancellationToken);
        var cadence = request.Cadence?.Trim();
        if (cadence is not ("Monthly" or "Weekly"))
            throw Validation("cadence", "Choose Monthly or Weekly.");
        await using var transaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(cancellationToken)
            : null;
        if (db.Database.IsNpgsql())
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT 1 FROM \"SalesInvoices\" WHERE \"TenantId\" = {tenantId} AND \"CompanyId\" = {companyId} AND \"Id\" = {request.SalesInvoiceId} FOR UPDATE",
                cancellationToken);
        }

        var invoice = await db.SalesInvoices.SingleOrDefaultAsync(
            item => item.Id == request.SalesInvoiceId && item.CompanyId == companyId,
            cancellationToken)
            ?? throw new KeyNotFoundException("The invoice was not found in this company.");
        var existing = await db.InstallmentSales
            .SingleOrDefaultAsync(item => item.SalesInvoiceId == invoice.Id, cancellationToken);
        if (existing is not null)
        {
            if (!HasSameTerms(existing, request with { Cadence = cadence }))
                throw new BillingConflictException("An installment plan already exists for this invoice.");
            if (transaction is not null)
                await transaction.CommitAsync(cancellationToken);
            return await GetAsync(companyId, existing.Id, cancellationToken)
                ?? throw new KeyNotFoundException("The installment plan could not be found.");
        }

        ValidatePlanInvoice(invoice, request.InvoiceRevision);
        var plan = await CreatePlanForInvoiceAsync(
            companyId,
            invoice,
            request.DownPaymentAmount,
            request.InstallmentCount,
            cadence,
            cancellationToken);
        if (transaction is not null)
            await transaction.CommitAsync(cancellationToken);
        return await GetAsync(companyId, plan.Id, cancellationToken)
            ?? throw new KeyNotFoundException("The installment plan could not be found.");
    }

    public async Task<InstallmentCollectionDto?> CollectAsync(
        long companyId,
        long installmentSaleId,
        CollectInstallmentSaleRequest request,
        CancellationToken cancellationToken)
    {
        var tenantId = EnsureTenant();
        await EnsureCompanyAsync(companyId, cancellationToken);
        if (string.IsNullOrWhiteSpace(request.PaymentNumber) ||
            string.IsNullOrWhiteSpace(request.PaymentMethod) ||
            request.PaymentMethod.Trim().Length > 40 ||
            request.Allocations is null ||
            request.Allocations.Count is < 1 or > 120)
            throw Validation("collection", "Provide a payment number, method, and one or more installment amounts.");
        var paymentNumber = request.PaymentNumber.Trim().ToUpperInvariant();
        var existingPayment = await db.Payments.SingleOrDefaultAsync(
            payment => payment.CompanyId == companyId && payment.PaymentNumber == paymentNumber,
            cancellationToken);
        if (existingPayment is not null)
        {
            var existingAllocations = await db.PaymentAllocations.AsNoTracking()
                .Where(allocation => allocation.PaymentId == existingPayment.Id)
                .ToListAsync(cancellationToken);
            if (IsSameCollection(existingPayment, existingAllocations, installmentSaleId, request))
            {
                var existingPlan = await GetAsync(companyId, installmentSaleId, cancellationToken);
                if (existingPlan is null)
                    return null;
                return new InstallmentCollectionDto(existingPlan, ToDto(existingPayment));
            }
            throw new BillingConflictException("This payment number was already used for a different collection.");
        }

        await using var transaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(cancellationToken)
            : null;
        if (db.Database.IsNpgsql())
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT 1 FROM \"InstallmentSales\" WHERE \"TenantId\" = {tenantId} AND \"CompanyId\" = {companyId} AND \"Id\" = {installmentSaleId} FOR UPDATE",
                cancellationToken);
        }

        var plan = await db.InstallmentSales
            .Include(item => item.Invoice)
            .Include(item => item.Installments)
            .SingleOrDefaultAsync(
                item => item.Id == installmentSaleId && item.CompanyId == companyId,
                cancellationToken);
        if (plan?.Invoice is null)
            return null;
        if (plan.Status != "Active")
            throw new BillingConflictException("Only active installment plans can receive collections.");
        if (request.ExpectedRevision != plan.Revision)
            throw new BillingConflictException("This installment plan changed. Reload it before recording a collection.");
        if (plan.Invoice.Status != "Posted")
            throw new BillingConflictException("Collections require a posted sales invoice.");
        if (request.Allocations is null || request.Allocations.Count is < 1 or > 120)
            throw Validation("allocations", "Select one or more installments to collect.");
        if (request.Allocations.Select(item => item.InstallmentId).Distinct().Count() != request.Allocations.Count)
            throw Validation("allocations", "Each installment can appear only once in a collection.");

        var paidAmounts = await GetPostedInstallmentPaidAmountsAsync([plan.Id], cancellationToken);
        foreach (var allocation in request.Allocations)
        {
            var installment = plan.Installments.SingleOrDefault(item => item.Id == allocation.InstallmentId);
            if (installment is null)
                throw Validation("allocations", "An installment does not belong to this plan.");
            var remaining = installment.ScheduledAmount - paidAmounts.GetValueOrDefault((plan.Id, installment.Id));
            if (allocation.Amount <= 0 || allocation.Amount > remaining)
                throw Validation("allocations", "A collection cannot exceed the selected installment's remaining amount.");
        }

        var amount = request.Allocations.Sum(item => item.Amount);
        var invoiceBalance = SalesInvoiceBalance.AllocatableAmount(
            plan.Invoice.GrandTotal,
            plan.Invoice.AllocatedTotal,
            plan.Invoice.CreditedTotal,
            plan.Invoice.RefundedTotal);
        if (amount > invoiceBalance)
            throw Validation("allocations", "A collection cannot exceed the invoice's remaining receivable.");
        var payment = await CreatePaymentAsync(
            companyId,
            new CreatePaymentRequest(
                plan.Invoice.CustomerId,
                paymentNumber,
                "Receive",
                request.PaymentDate,
                plan.Invoice.CurrencyCode,
                plan.Invoice.ExchangeRate,
                amount),
            cancellationToken);
        var paymentEntity = await db.Payments.SingleAsync(
            item => item.Id == payment.Id && item.CompanyId == companyId,
            cancellationToken);
        paymentEntity.PaymentMethod = request.PaymentMethod.Trim();
        await db.SaveChangesAsync(cancellationToken);
        foreach (var allocation in request.Allocations)
        {
            _ = await AllocatePaymentInternalAsync(
                companyId,
                payment.Id,
                new AllocatePaymentRequest(
                    allocation.Amount,
                    plan.Invoice.Id,
                    null,
                    plan.Id,
                    allocation.InstallmentId),
                true,
                cancellationToken)
                ?? throw new KeyNotFoundException("The collection payment could not be found.");
        }

        var postedPayment = await PostPaymentAsync(
            companyId,
            payment.Id,
            new PostPaymentRequest(
                request.JournalId,
                request.AccountingPeriodId,
                request.CashAccountId,
                request.ControlAccountId),
            cancellationToken)
            ?? throw new KeyNotFoundException("The collection payment could not be found for posting.");

        plan.Revision++;
        plan.UpdatedAt = DateTimeOffset.UtcNow;
        var remainingInvoiceBalance = SalesInvoiceBalance.AllocatableAmount(
            plan.Invoice.GrandTotal,
            plan.Invoice.AllocatedTotal,
            plan.Invoice.CreditedTotal,
            plan.Invoice.RefundedTotal);
        if (remainingInvoiceBalance == 0)
            plan.Status = "Completed";
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null)
            await transaction.CommitAsync(cancellationToken);

        var updatedPlan = await GetAsync(companyId, plan.Id, cancellationToken)
            ?? throw new KeyNotFoundException("The installment plan could not be found after collection.");
        return new InstallmentCollectionDto(updatedPlan, postedPayment);
    }

    public async Task<InstallmentSaleDto?> RescheduleAsync(
        long companyId,
        long installmentSaleId,
        RescheduleInstallmentsRequest request,
        CancellationToken cancellationToken)
    {
        await EnsureCompanyAsync(companyId, cancellationToken);
        await using var transaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(cancellationToken)
            : null;
        var plan = await db.InstallmentSales
            .Include(item => item.Invoice)
            .Include(item => item.Installments)
            .SingleOrDefaultAsync(
                item => item.Id == installmentSaleId && item.CompanyId == companyId,
                cancellationToken);
        if (plan?.Invoice is null)
            return null;
        EnsureEditablePlan(plan, request.ExpectedRevision);
        if (request.DueDates is null || request.DueDates.Count is < 1 or > 120 ||
            request.DueDates.Select(item => item.InstallmentId).Distinct().Count() != request.DueDates.Count)
            throw Validation("dueDates", "Choose one or more distinct unpaid installments to reschedule.");

        var paidAmounts = await GetPostedInstallmentPaidAmountsAsync([plan.Id], cancellationToken);
        foreach (var change in request.DueDates)
        {
            var installment = plan.Installments.SingleOrDefault(item => item.Id == change.InstallmentId);
            if (installment is null)
                throw Validation("dueDates", "An installment does not belong to this plan.");
            if (paidAmounts.GetValueOrDefault((plan.Id, installment.Id)) > 0)
                throw Validation("dueDates", "A paid installment cannot be rescheduled.");
            if (change.DueDate < plan.Invoice.InvoiceDate)
                throw Validation("dueDates", "An installment cannot be due before the invoice date.");
            installment.DueDate = change.DueDate;
        }
        var orderedInstallments = plan.Installments.OrderBy(item => item.Sequence).ToArray();
        if (orderedInstallments.Zip(orderedInstallments.Skip(1))
            .Any(pair => pair.Second.DueDate < pair.First.DueDate))
            throw Validation("dueDates", "Installment due dates must remain in sequence.");

        plan.Revision++;
        plan.UpdatedAt = DateTimeOffset.UtcNow;
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            if (transaction is not null)
                await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new BillingConflictException("This installment plan changed concurrently. Reload it before rescheduling.");
        }
        return await GetAsync(companyId, plan.Id, cancellationToken);
    }

    public async Task<InstallmentSaleDto?> CancelAsync(
        long companyId,
        long installmentSaleId,
        CancelInstallmentSaleRequest request,
        CancellationToken cancellationToken)
    {
        await EnsureCompanyAsync(companyId, cancellationToken);
        var plan = await db.InstallmentSales.SingleOrDefaultAsync(
            item => item.Id == installmentSaleId && item.CompanyId == companyId,
            cancellationToken);
        if (plan is null)
            return null;
        EnsureEditablePlan(plan, request.ExpectedRevision);
        plan.Status = "Cancelled";
        plan.Revision++;
        plan.UpdatedAt = DateTimeOffset.UtcNow;
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new BillingConflictException("This installment plan changed concurrently. Reload it before cancelling.");
        }
        return await GetAsync(companyId, plan.Id, cancellationToken);
    }

    private async Task<InstallmentSale> CreatePlanForInvoiceAsync(
        long companyId,
        SalesInvoice invoice,
        decimal downPaymentAmount,
        int installmentCount,
        string cadence,
        CancellationToken cancellationToken)
    {
        if (invoice.Status != "Posted")
            throw Validation("salesInvoiceId", "Only posted invoices can have installment plans.");
        if (invoice.CreditedTotal != 0 || invoice.RefundedTotal != 0)
            throw Validation("salesInvoiceId", "Invoices with credit notes or refunds cannot be placed on installment plans.");
        if (await db.PaymentAllocations.AnyAsync(
                allocation => allocation.SalesInvoiceId == invoice.Id &&
                              db.Payments.Any(payment =>
                                  payment.Id == allocation.PaymentId &&
                                  payment.Status != "Posted"),
                cancellationToken))
            throw BillingConflictExceptionForDraftPayments();

        var principal = SalesInvoiceBalance.AllocatableAmount(
            invoice.GrandTotal,
            invoice.AllocatedTotal,
            invoice.CreditedTotal,
            invoice.RefundedTotal);
        if (principal <= 0)
            throw Validation("salesInvoiceId", "The invoice has no outstanding balance to schedule.");
        if (downPaymentAmount > principal || downPaymentAmount < 0)
            throw Validation("downPaymentAmount", "The down payment must be between zero and the invoice balance.");
        var normalizedCadence = cadence?.Trim();
        if (normalizedCadence is not ("Monthly" or "Weekly"))
            throw Validation("cadence", "Choose Monthly or Weekly.");
        IReadOnlyList<InstallmentScheduleLine> schedule;
        try
        {
            schedule = InstallmentScheduleBuilder.Build(
                principal,
                downPaymentAmount,
                installmentCount,
                normalizedCadence,
                invoice.InvoiceDate,
                await GetCurrencyDecimalPlacesAsync(invoice.CurrencyCode, cancellationToken));
        }
        catch (ArgumentException exception)
        {
            throw Validation("installmentCount", exception.Message);
        }

        var now = DateTimeOffset.UtcNow;
        var plan = new InstallmentSale
        {
            TenantId = invoice.TenantId,
            CompanyId = companyId,
            SalesInvoiceId = invoice.Id,
            PlanNumber = $"INS-{Guid.NewGuid():N}"[..16].ToUpperInvariant(),
            Cadence = normalizedCadence,
            InstallmentCount = schedule.Count,
            FirstDueDate = schedule[0].DueDate,
            PrincipalAmount = principal,
            DownPaymentAmount = downPaymentAmount,
            Status = "Active",
            Revision = 1,
            CreatedAt = now,
            UpdatedAt = now,
            Installments = schedule.Select(line => new Installment
            {
                TenantId = invoice.TenantId,
                CompanyId = companyId,
                SalesInvoiceId = invoice.Id,
                Sequence = line.Sequence,
                DueDate = line.DueDate,
                ScheduledAmount = line.Amount
            }).ToList()
        };
        db.InstallmentSales.Add(plan);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsUniqueConstraintViolation(exception))
        {
            throw new BillingConflictException("An installment plan already exists for this invoice.");
        }
        return plan;
    }

    private async Task ReconcileInstallmentPlanAsync(
        SalesInvoice invoice,
        CancellationToken cancellationToken)
    {
        var plan = await db.InstallmentSales
            .Include(item => item.Installments)
            .SingleOrDefaultAsync(
                item => item.SalesInvoiceId == invoice.Id && item.Status != "Cancelled",
                cancellationToken);
        if (plan is null)
            return;

        var paidAmounts = await GetPostedInstallmentPaidAmountsAsync([plan.Id], cancellationToken);
        var paidTotal = plan.Installments.Sum(row => paidAmounts.GetValueOrDefault((plan.Id, row.Id)));
        var invoiceBalance = SalesInvoiceBalance.AllocatableAmount(
            invoice.GrandTotal,
            invoice.AllocatedTotal,
            invoice.CreditedTotal,
            invoice.RefundedTotal);
        var targetScheduleTotal = paidTotal + invoiceBalance;
        var difference = targetScheduleTotal - plan.Installments.Sum(row => row.ScheduledAmount);
        if (difference < 0)
        {
            var amountToRemove = -difference;
            foreach (var installment in plan.Installments.OrderByDescending(row => row.Sequence).ToArray())
            {
                var paid = paidAmounts.GetValueOrDefault((plan.Id, installment.Id));
                var reduction = Math.Min(amountToRemove, installment.ScheduledAmount - paid);
                installment.ScheduledAmount -= reduction;
                amountToRemove -= reduction;
                if (installment.ScheduledAmount == 0)
                {
                    db.Installments.Remove(installment);
                    plan.Installments.Remove(installment);
                }
                if (amountToRemove == 0)
                    break;
            }
        }
        else if (difference > 0)
        {
            var lastUnpaid = plan.Installments
                .Where(row => row.ScheduledAmount > paidAmounts.GetValueOrDefault((plan.Id, row.Id)))
                .OrderByDescending(row => row.Sequence)
                .FirstOrDefault();
            if (lastUnpaid is not null)
            {
                lastUnpaid.ScheduledAmount += difference;
            }
            else
            {
                if (plan.InstallmentCount >= 120)
                    throw new BillingConflictException("The invoice adjustment exceeds the plan limit of 120 installments.");
                var today = DateOnly.FromDateTime(DateTime.UtcNow);
                plan.Installments.Add(new Installment
                {
                    TenantId = plan.TenantId,
                    CompanyId = plan.CompanyId,
                    SalesInvoiceId = plan.SalesInvoiceId,
                    Sequence = plan.Installments.Max(row => row.Sequence) + 1,
                    DueDate = today,
                    ScheduledAmount = difference
                });
            }
        }

        plan.InstallmentCount = plan.Installments.Count;
        plan.Status = invoiceBalance == 0 ? "Completed" : "Active";
        plan.Revision++;
        plan.UpdatedAt = DateTimeOffset.UtcNow;
    }

    private async Task<Dictionary<(long PlanId, long InstallmentId), decimal>> GetPostedInstallmentPaidAmountsAsync(
        IReadOnlyCollection<long> planIds,
        CancellationToken cancellationToken)
    {
        if (planIds.Count == 0)
            return [];
        var paidRows = await (
            from allocation in db.PaymentAllocations
            join payment in db.Payments
                on new { allocation.TenantId, allocation.CompanyId, Id = allocation.PaymentId }
                equals new { payment.TenantId, payment.CompanyId, Id = payment.Id }
            where allocation.InstallmentSaleId.HasValue &&
                  allocation.InstallmentSaleId.Value != 0 &&
                  planIds.Contains(allocation.InstallmentSaleId.Value) &&
                  allocation.InstallmentId.HasValue &&
                  payment.Direction == "Receive" &&
                  payment.Status == "Posted"
            group allocation by new
            {
                PlanId = allocation.InstallmentSaleId!.Value,
                InstallmentId = allocation.InstallmentId!.Value
            }
            into grouped
            select new { grouped.Key.PlanId, grouped.Key.InstallmentId, Amount = grouped.Sum(row => row.Amount) })
            .ToListAsync(cancellationToken);
        return paidRows.ToDictionary(
            row => (row.PlanId, row.InstallmentId),
            row => row.Amount);
    }

    private static InstallmentSaleDto ToInstallmentSaleDto(
        InstallmentSale plan,
        string customerName,
        IReadOnlyList<Installment> installments,
        IReadOnlyDictionary<(long PlanId, long InstallmentId), decimal> paidAmounts)
    {
        var rows = installments.Select(installment =>
        {
            var paid = paidAmounts.GetValueOrDefault((plan.Id, installment.Id));
            var remaining = Math.Max(0, installment.ScheduledAmount - paid);
            return new InstallmentDto(
                installment.Id,
                installment.Sequence,
                installment.DueDate,
                installment.ScheduledAmount,
                paid,
                remaining,
                InstallmentState(installment.DueDate, paid, remaining));
        }).ToArray();
        return new InstallmentSaleDto(
            plan.Id,
            plan.PlanNumber,
            plan.Status,
            plan.SalesInvoiceId,
            plan.Invoice!.InvoiceNumber,
            plan.Invoice.CustomerId,
            customerName,
            plan.Invoice.CurrencyCode,
            plan.Invoice.InvoiceDate,
            plan.Invoice.GrandTotal,
            plan.PrincipalAmount,
            plan.DownPaymentAmount,
            rows.Sum(row => row.PaidAmount),
            rows.Sum(row => row.RemainingAmount),
            plan.FirstDueDate,
            plan.Cadence,
            plan.InstallmentCount,
            plan.Revision,
            rows);
    }

    private static string InstallmentState(DateOnly dueDate, decimal paid, decimal remaining)
    {
        if (remaining == 0)
            return "Paid";
        if (paid > 0)
            return "Partially paid";
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        if (dueDate < today)
            return "Overdue";
        return dueDate == today ? "Due" : "Upcoming";
    }

    private static bool HasSameTerms(InstallmentSale plan, CreateInstallmentSaleRequest request) =>
        plan.Cadence == request.Cadence &&
        plan.DownPaymentAmount == request.DownPaymentAmount &&
        plan.InstallmentCount == request.InstallmentCount;

    private static bool IsSameCollection(
        Payment payment,
        IReadOnlyList<PaymentAllocation> existingAllocations,
        long planId,
        CollectInstallmentSaleRequest request)
    {
        var expected = request.Allocations
            .OrderBy(item => item.InstallmentId)
            .ToArray();
        var actual = existingAllocations
            .Where(item => item.InstallmentSaleId == planId)
            .OrderBy(item => item.InstallmentId)
            .ToArray();
        return payment.Status == "Posted" &&
               payment.Direction == "Receive" &&
               payment.PaymentDate == request.PaymentDate &&
               payment.PaymentMethod == request.PaymentMethod.Trim() &&
               payment.Amount == expected.Sum(item => item.Amount) &&
               actual.Length == expected.Length &&
               actual.Zip(expected).All(pair =>
                   pair.First.InstallmentId == pair.Second.InstallmentId &&
                   pair.First.Amount == pair.Second.Amount);
    }

    private static void ValidatePlanInvoice(SalesInvoice invoice, int expectedRevision)
    {
        if (invoice.Status != "Posted")
            throw Validation("salesInvoiceId", "Only posted invoices can have installment plans.");
        if (invoice.Revision != expectedRevision)
            throw new BillingConflictException("The invoice changed. Reload it before creating an installment plan.");
        if (invoice.CreditedTotal != 0 || invoice.RefundedTotal != 0)
            throw Validation("salesInvoiceId", "Invoices with credit notes or refunds cannot be placed on installment plans.");
    }

    private static void EnsureEditablePlan(InstallmentSale plan, int expectedRevision)
    {
        if (plan.Status != "Active")
            throw new BillingConflictException("Only active installment plans can be changed.");
        if (plan.Revision != expectedRevision)
            throw new BillingConflictException("This installment plan changed. Reload it before continuing.");
    }

    private static void ValidatePage(int page, int pageSize)
    {
        if (page < 1 || pageSize is < 1 or > 100)
            throw Validation("page", "Page must be positive and page size must be between 1 and 100.");
    }

    private static BillingConflictException BillingConflictExceptionForDraftPayments() =>
        new("Resolve all draft payment allocations on this invoice before creating an installment plan.");
}
