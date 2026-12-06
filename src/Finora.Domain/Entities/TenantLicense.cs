namespace Finora.Domain.Entities;

public sealed class TenantLicense
{
    public long TenantId { get; set; }
    public required string PlanCode { get; set; }
    public required string Status { get; set; }
    public DateTimeOffset StartsAt { get; set; }
    public DateTimeOffset? ExpiresAt { get; set; }
    public DateTimeOffset? TrialStartedAt { get; set; }
    public int? CompanyLimitOverride { get; set; }
    public int? ActiveMemberLimitOverride { get; set; }
    public string? BillingTerm { get; set; }
    public int? RenewalDay { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public long? UpdatedByUserId { get; set; }
    public int Version { get; set; }
}
