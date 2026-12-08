namespace Finora.Application.Licensing;

public static class TenantLicenseBilling
{
    public static DateTimeOffset AddTerm(DateTimeOffset startsFrom, string term, int renewalDay)
    {
        var months = term == "Monthly" ? 1 : 12;
        var targetMonth = new DateTimeOffset(
            startsFrom.Year,
            startsFrom.Month,
            1,
            0,
            0,
            0,
            startsFrom.Offset).AddMonths(months);
        var day = Math.Min(renewalDay, DateTime.DaysInMonth(targetMonth.Year, targetMonth.Month));
        return targetMonth.AddDays(day - 1).Add(startsFrom.TimeOfDay);
    }
}
