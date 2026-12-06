using Finora.Domain.Entities;

namespace Finora.Infrastructure.Persistence;

internal static class TaxCategorySeed
{
    public const long StandardId = 1001;
    public const long ZeroRatedId = 1002;
    public const long ExemptId = 1003;
    public const long ProvincialSpecialId = 1004;

    public static readonly TaxCategory[] All =
    [
        new() { Id = StandardId, Code = "STANDARD", Name = "Standard taxable" },
        new() { Id = ZeroRatedId, Code = "ZERO_RATED", Name = "Zero-rated" },
        new() { Id = ExemptId, Code = "EXEMPT", Name = "Exempt" },
        new() { Id = ProvincialSpecialId, Code = "PROVINCIAL_SPECIAL", Name = "Provincial special rate" }
    ];
}
