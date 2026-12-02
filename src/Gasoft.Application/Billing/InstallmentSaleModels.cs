using Gasoft.Application.Common;

namespace Gasoft.Application.Billing;

public sealed record CreateInstallmentSaleRequest(
    long SalesInvoiceId,
    int InvoiceRevision,
    decimal DownPaymentAmount,
    int InstallmentCount,
    string Cadence);

public sealed record InstallmentSaleFilter(string? Search, string? Status);

public sealed record InstallmentDueDateChange(long InstallmentId, DateOnly DueDate);

public sealed record RescheduleInstallmentsRequest(
    int ExpectedRevision,
    IReadOnlyList<InstallmentDueDateChange> DueDates);

public sealed record CancelInstallmentSaleRequest(int ExpectedRevision);

public sealed record InstallmentCollectionAllocation(long InstallmentId, decimal Amount);

public sealed record CollectInstallmentSaleRequest(
    int ExpectedRevision,
    string PaymentNumber,
    DateOnly PaymentDate,
    string PaymentMethod,
    long JournalId,
    long AccountingPeriodId,
    long CashAccountId,
    long ControlAccountId,
    IReadOnlyList<InstallmentCollectionAllocation> Allocations);

public sealed record InstallmentEligibleInvoiceDto(
    long Id,
    int Revision,
    long CustomerId,
    string CustomerName,
    string InvoiceNumber,
    DateOnly InvoiceDate,
    string CurrencyCode,
    decimal GrandTotal,
    decimal OutstandingAmount);

public sealed record InstallmentDto(
    long Id,
    int Sequence,
    DateOnly DueDate,
    decimal ScheduledAmount,
    decimal PaidAmount,
    decimal RemainingAmount,
    string State);

public sealed record InstallmentSaleSummaryDto(
    long Id,
    string PlanNumber,
    string Status,
    long SalesInvoiceId,
    string InvoiceNumber,
    long CustomerId,
    string CustomerName,
    string CurrencyCode,
    decimal PrincipalAmount,
    decimal PaidAmount,
    decimal RemainingAmount,
    DateOnly? NextDueDate,
    decimal OverdueAmount,
    string Cadence,
    int InstallmentCount,
    int Revision);

public sealed record InstallmentSaleDto(
    long Id,
    string PlanNumber,
    string Status,
    long SalesInvoiceId,
    string InvoiceNumber,
    long CustomerId,
    string CustomerName,
    string CurrencyCode,
    DateOnly InvoiceDate,
    decimal InvoiceTotal,
    decimal PrincipalAmount,
    decimal DownPaymentAmount,
    decimal PaidAmount,
    decimal RemainingAmount,
    DateOnly FirstDueDate,
    string Cadence,
    int InstallmentCount,
    int Revision,
    IReadOnlyList<InstallmentDto> Installments);

public sealed record InstallmentCollectionDto(
    InstallmentSaleDto Plan,
    PaymentDto Payment);

public interface IInstallmentSaleService
{
    Task<PagedResultDto<InstallmentSaleSummaryDto>> GetPageAsync(
        long companyId,
        int page,
        int pageSize,
        InstallmentSaleFilter filter,
        CancellationToken cancellationToken);

    Task<PagedResultDto<InstallmentEligibleInvoiceDto>> GetEligibleInvoicesPageAsync(
        long companyId,
        int page,
        int pageSize,
        string? search,
        CancellationToken cancellationToken);

    Task<InstallmentSaleDto?> GetAsync(long companyId, long installmentSaleId, CancellationToken cancellationToken);

    Task<InstallmentSaleDto> CreateAsync(
        long companyId,
        CreateInstallmentSaleRequest request,
        CancellationToken cancellationToken);

    Task<InstallmentCollectionDto?> CollectAsync(
        long companyId,
        long installmentSaleId,
        CollectInstallmentSaleRequest request,
        CancellationToken cancellationToken);

    Task<InstallmentSaleDto?> RescheduleAsync(
        long companyId,
        long installmentSaleId,
        RescheduleInstallmentsRequest request,
        CancellationToken cancellationToken);

    Task<InstallmentSaleDto?> CancelAsync(
        long companyId,
        long installmentSaleId,
        CancelInstallmentSaleRequest request,
        CancellationToken cancellationToken);
}
