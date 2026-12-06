namespace Finora.Domain.Entities;

public sealed class Installment : TenantOwnedEntity
{
    public long Id { get; set; }
    public long CompanyId { get; set; }
    public long InstallmentSaleId { get; set; }
    public long SalesInvoiceId { get; set; }
    public int Sequence { get; set; }
    public DateOnly DueDate { get; set; }
    public decimal ScheduledAmount { get; set; }
}
