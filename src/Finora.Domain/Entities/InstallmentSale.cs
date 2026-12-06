namespace Finora.Domain.Entities;

public sealed class InstallmentSale : TenantOwnedEntity
{
    public long Id { get; set; }
    public long CompanyId { get; set; }
    public long SalesInvoiceId { get; set; }
    public required string PlanNumber { get; set; }
    public required string Cadence { get; set; }
    public int InstallmentCount { get; set; }
    public DateOnly FirstDueDate { get; set; }
    public decimal PrincipalAmount { get; set; }
    public decimal DownPaymentAmount { get; set; }
    public string Status { get; set; } = "Active";
    public int Revision { get; set; } = 1;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public SalesInvoice? Invoice { get; set; }
    public ICollection<Installment> Installments { get; set; } = new List<Installment>();
}
