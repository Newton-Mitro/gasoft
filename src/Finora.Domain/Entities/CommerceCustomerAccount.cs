namespace Finora.Domain.Entities;

public sealed class CommerceCustomerAccount : TenantOwnedEntity
{
    public long CompanyId { get; set; }
    public long UserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
