using Gasoft.Domain.Entities;

namespace Gasoft.Infrastructure.Persistence;

internal static class CanadianTaxSeed
{
    private const long StandardCategoryId = TaxCategorySeed.StandardId;
    private const long ZeroRatedCategoryId = TaxCategorySeed.ZeroRatedId;
    private const long CanadaJurisdictionId = 124;

    public static readonly TaxCode[] Codes =
    [
        Code(2001, CanadaJurisdictionId, StandardCategoryId, "GST-CA", "GST"),
        Code(2002, 1009, StandardCategoryId, "HST-ON", "HST"),
        Code(2003, 1006, StandardCategoryId, "HST-NS", "HST"),
        Code(2004, 1004, StandardCategoryId, "HST-NB", "HST"),
        Code(2005, 1005, StandardCategoryId, "HST-NL", "HST"),
        Code(2006, 1010, StandardCategoryId, "HST-PE", "HST"),
        Code(2007, 1002, StandardCategoryId, "PST-BC", "PST"),
        Code(2008, 1003, StandardCategoryId, "RST-MB", "RST"),
        Code(2009, 1012, StandardCategoryId, "PST-SK", "PST"),
        Code(2010, 1011, StandardCategoryId, "QST-QC", "QST"),
        Code(2011, CanadaJurisdictionId, ZeroRatedCategoryId, "ZERO-CA", "GST")
    ];

    public static readonly TaxRate[] Rates =
    [
        Rate(3001, 2001, 5m, new DateOnly(2008, 1, 1)),
        Rate(3002, 2002, 13m, new DateOnly(2010, 7, 1)),
        Rate(3003, 2003, 14m, new DateOnly(2025, 4, 1)),
        Rate(3004, 2004, 15m, new DateOnly(2016, 7, 1)),
        Rate(3005, 2005, 15m, new DateOnly(2016, 7, 1)),
        Rate(3006, 2006, 15m, new DateOnly(2016, 10, 1)),
        Rate(3007, 2007, 7m, new DateOnly(2013, 4, 1)),
        Rate(3008, 2008, 7m, new DateOnly(2019, 7, 1)),
        Rate(3009, 2009, 6m, new DateOnly(2017, 3, 23)),
        Rate(3010, 2010, 9.975m, new DateOnly(2013, 1, 1)),
        Rate(3011, 2011, 0m, new DateOnly(2008, 1, 1)),
        Rate(3012, 2003, 15m, new DateOnly(2010, 7, 1), new DateOnly(2025, 3, 31)),
        Rate(3013, 2004, 13m, new DateOnly(2010, 7, 1), new DateOnly(2016, 6, 30)),
        Rate(3014, 2005, 13m, new DateOnly(2010, 7, 1), new DateOnly(2016, 6, 30)),
        Rate(3015, 2006, 14m, new DateOnly(2013, 4, 1), new DateOnly(2016, 9, 30)),
        Rate(3016, 2008, 8m, new DateOnly(2008, 7, 1), new DateOnly(2019, 6, 30)),
        Rate(3017, 2009, 5m, new DateOnly(2006, 1, 1), new DateOnly(2017, 3, 22))
    ];

    private static TaxCode Code(long id, long jurisdictionId, long categoryId, string code, string type) =>
        new()
        {
            Id = id,
            JurisdictionId = jurisdictionId,
            CategoryId = categoryId,
            Code = code,
            TaxType = type
        };

    private static TaxRate Rate(
        long id,
        long taxCodeId,
        decimal percent,
        DateOnly validFrom,
        DateOnly? validTo = null) =>
        new()
        {
            Id = id,
            TaxCodeId = taxCodeId,
            RatePercent = percent,
            ValidFrom = validFrom,
            ValidTo = validTo
        };
}
