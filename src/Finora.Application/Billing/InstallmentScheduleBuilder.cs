namespace Finora.Application.Billing;

public sealed record InstallmentScheduleLine(int Sequence, DateOnly DueDate, decimal Amount);

public static class InstallmentScheduleBuilder
{
    public static IReadOnlyList<InstallmentScheduleLine> Build(
        decimal principalAmount,
        decimal downPaymentAmount,
        int installmentCount,
        string cadence,
        DateOnly firstDueDate,
        int currencyDecimalPlaces)
    {
        if (principalAmount <= 0)
            throw new ArgumentOutOfRangeException(nameof(principalAmount));
        if (downPaymentAmount < 0 || downPaymentAmount > principalAmount)
            throw new ArgumentOutOfRangeException(nameof(downPaymentAmount));
        if (installmentCount is < 1 or > 120)
            throw new ArgumentOutOfRangeException(nameof(installmentCount));
        if (currencyDecimalPlaces is < 0 or > 6)
            throw new ArgumentOutOfRangeException(nameof(currencyDecimalPlaces));
        if (cadence is not ("Monthly" or "Weekly"))
            throw new ArgumentException("Cadence must be Monthly or Weekly.", nameof(cadence));
        if (downPaymentAmount > 0 &&
            (installmentCount == 1 && downPaymentAmount != principalAmount ||
             installmentCount > 1 && downPaymentAmount == principalAmount))
            throw new ArgumentException("The down payment and installment count leave no positive scheduled balance.");

        var result = new List<InstallmentScheduleLine>(installmentCount);
        var firstAmount = downPaymentAmount > 0
            ? downPaymentAmount
            : installmentCount == 1
                ? principalAmount
                : decimal.Round(principalAmount / installmentCount, currencyDecimalPlaces, MidpointRounding.AwayFromZero);
        result.Add(new InstallmentScheduleLine(1, firstDueDate, firstAmount));
        var remaining = principalAmount - firstAmount;
        var regularCount = downPaymentAmount > 0 ? installmentCount - 1 : installmentCount;
        var regularAmount = regularCount == 0
            ? 0
            : decimal.Round(
                (downPaymentAmount > 0 ? remaining : principalAmount) / regularCount,
                currencyDecimalPlaces,
                MidpointRounding.AwayFromZero);
        for (var index = 1; index < installmentCount; index++)
        {
            var amount = index == installmentCount - 1
                ? remaining
                : regularAmount;
            result.Add(new InstallmentScheduleLine(index + 1, DueDateAt(firstDueDate, cadence, index), amount));
            remaining -= amount;
        }

        if (result.Any(line => line.Amount <= 0) || result.Sum(line => line.Amount) != principalAmount)
            throw new ArgumentException("The principal cannot be represented by the requested number of currency installments.");
        return result;
    }

    private static DateOnly DueDateAt(DateOnly firstDueDate, string cadence, int interval)
    {
        if (cadence == "Weekly")
            return firstDueDate.AddDays(checked(interval * 7));

        var targetMonth = firstDueDate.AddMonths(interval);
        var isMonthEnd = firstDueDate.Day == DateTime.DaysInMonth(
            firstDueDate.Year,
            firstDueDate.Month);
        var day = isMonthEnd
            ? DateTime.DaysInMonth(targetMonth.Year, targetMonth.Month)
            : Math.Min(firstDueDate.Day, DateTime.DaysInMonth(targetMonth.Year, targetMonth.Month));
        return new DateOnly(targetMonth.Year, targetMonth.Month, day);
    }
}
