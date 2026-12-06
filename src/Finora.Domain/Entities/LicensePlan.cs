namespace Finora.Domain.Entities;

public sealed class LicensePlan
{
    public required string Code { get; set; }
    public required string Name { get; set; }
    public int? MaxCompanies { get; set; }
    public int? MaxActiveMembers { get; set; }
    public required string BillingTerm { get; set; }
    public int? TrialDays { get; set; }
    public bool IsAvailable { get; set; } = true;
    public long? MonthlyPriceMinorUnits { get; set; }
    public long? AnnualPriceMinorUnits { get; set; }
    public string? PriceCurrencyCode { get; set; }
}
