using Finora.Application.Billing;

namespace Finora.Infrastructure.Tests;

public sealed class InstallmentScheduleBuilderTests
{
    [Fact]
    public void MonthlyScheduleKeepsMonthEndAndAdjustsOnlyFinalInstallment()
    {
        var schedule = InstallmentScheduleBuilder.Build(
            100,
            20,
            4,
            "Monthly",
            new DateOnly(2024, 1, 31),
            2);

        Assert.Equal(
            [new DateOnly(2024, 1, 31), new DateOnly(2024, 2, 29), new DateOnly(2024, 3, 31), new DateOnly(2024, 4, 30)],
            schedule.Select(item => item.DueDate));
        Assert.Equal([20m, 26.67m, 26.67m, 26.66m], schedule.Select(item => item.Amount));
        Assert.Equal(100m, schedule.Sum(item => item.Amount));
    }

    [Fact]
    public void EqualScheduleUsesFinalInstallmentForCurrencyRemainder()
    {
        var schedule = InstallmentScheduleBuilder.Build(
            10,
            0,
            3,
            "Weekly",
            new DateOnly(2026, 1, 4),
            2);

        Assert.Equal([3.33m, 3.33m, 3.34m], schedule.Select(item => item.Amount));
        Assert.Equal(
            [new DateOnly(2026, 1, 4), new DateOnly(2026, 1, 11), new DateOnly(2026, 1, 18)],
            schedule.Select(item => item.DueDate));
    }

    [Fact]
    public void RejectsTermsThatWouldCreateAnEmptyInstallment()
    {
        Assert.Throws<ArgumentException>(() => InstallmentScheduleBuilder.Build(
            100,
            100,
            3,
            "Monthly",
            new DateOnly(2026, 1, 1),
            2));
    }
}
