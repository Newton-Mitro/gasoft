namespace Finora.Application.Abstractions;

public interface ICurrentTenant
{
    long? TenantId { get; }
    long? UserId { get; }
}
