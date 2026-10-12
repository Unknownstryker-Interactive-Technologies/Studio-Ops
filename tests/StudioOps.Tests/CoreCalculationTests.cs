using StudioOps.Core.Models;
using StudioOps.Core.Services;

namespace StudioOps.Tests;

public static class TestData
{
    public static readonly DateOnly D20261010 = new(2026, 10, 10);

    public static OperatingCalendar DefaultCalendar() => OperatingCalendar.From(new StudioSettings());

    public static Employee Emp(string name, string start, string? end = null, decimal salary = 3_000_000m) => new()
    {
        Name = name,
        StartDate = DateOnly.Parse(start),
        EndDate = end is null ? null : DateOnly.Parse(end),
        MonthlySalary = salary,
    };

    public static List<Employee> Many(int count, string start, string? end = null) =>
        Enumerable.Range(1, count).Select(i => Emp($"직원{i}", start, end)).ToList();
}

public static class HeadcountTests
{
    [Test]
    public static void Period_is_one_month_before_reference_date()
    {
        var (start, end) = HeadcountCalculator.GetPeriod(TestData.D20261010, null);
        Assert.Equal(new DateOnly(2026, 9, 10), start);
        Assert.Equal(new DateOnly(2026, 10, 9), end);
    }

    [Test]
    public static void Operating_days_exclude_weekends_and_holidays()
    {
        // 2026-09-10 ~ 10-09 평일 23일 중 추석(9/24·25), 대체공휴일(10/5), 한글날(10/9) 제외 → 18일
        var result = HeadcountCalculator.Calculate(TestData.Many(1, "2026-01-01"), TestData.D20261010, TestData.DefaultCalendar());
        Assert.Equal(18, result.OperatingDays);
        Assert.False(result.Days.Any(d => d.Date == new DateOnly(2026, 9, 24)));
        Assert.False(result.Days.Any(d => d.Date.DayOfWeek == DayOfWeek.Saturday));
    }

    [Test]
    public static void Four_employees_is_under_five()
    {
        var result = HeadcountCalculator.Calculate(TestData.Many(4, "2026-01-01"), TestData.D20261010, TestData.DefaultCalendar());
        Assert.Equal(72, result.PersonDays);
        Assert.Equal(4m, result.Average);
        Assert.Equal(18, result.DaysBelowThreshold);
        Assert.False(result.IsCovered);
        Assert.Contains("5인 미만 사업장", result.Explanation);
    }

    [Test]
    public static void Five_employees_is_covered()
    {
        var result = HeadcountCalculator.Calculate(TestData.Many(5, "2026-01-01"), TestData.D20261010, TestData.DefaultCalendar());
        Assert.Equal(5m, result.Average);
        Assert.Equal(0, result.DaysBelowThreshold);
        Assert.True(result.IsCovered);
    }

    [Test]
    public static void Average_over_five_but_half_the_days_below_is_not_covered()
    {
        // 처음 8가동일(9/10~9/21)은 10명, 나머지 10일은 2명 → 평균 5.56명이지만 미달일 10 ≥ 18/2
        var staff = TestData.Many(2, "2026-01-01");
        staff.AddRange(TestData.Many(8, "2026-09-01", "2026-09-21"));
        var result = HeadcountCalculator.Calculate(staff, TestData.D20261010, TestData.DefaultCalendar());

        Assert.Equal(5.56m, result.Average);
        Assert.Equal(10, result.DaysBelowThreshold);
        Assert.True(result.AverageMeetsThreshold);
        Assert.False(result.IsCovered);
        Assert.True(result.OverriddenByDailyRule);
        Assert.Contains("절반 이상", result.Explanation);
    }

    [Test]
    public static void Average_under_five_but_most_days_at_five_is_covered()
    {
        // 처음 10가동일(9/10~9/23)은 5명, 나머지 8일은 0명 → 평균 2.78명이지만 미달일 8 < 9
        var staff = TestData.Many(5, "2026-01-01", "2026-09-23");
        var result = HeadcountCalculator.Calculate(staff, TestData.D20261010, TestData.DefaultCalendar());

        Assert.Equal(2.78m, result.Average);
        Assert.Equal(8, result.DaysBelowThreshold);
        Assert.False(result.AverageMeetsThreshold);
        Assert.True(result.IsCovered);
        Assert.True(result.OverriddenByDailyRule);
    }

    [Test]
    public static void Business_founded_within_period_starts_at_founding()
    {
        var result = HeadcountCalculator.Calculate(
            TestData.Many(5, "2026-10-01"), TestData.D20261010, TestData.DefaultCalendar(), new DateOnly(2026, 10, 1));
        Assert.Equal(new DateOnly(2026, 10, 1), result.PeriodStart);
        Assert.Equal(5, result.OperatingDays); // 10/1, 10/2, 10/6, 10/7, 10/8
        Assert.True(result.IsCovered);
    }

    [Test]
    public static void Extra_workers_scenario_adds_to_each_day()
    {
        var calendar = TestData.DefaultCalendar();
        var staff = TestData.Many(3, "2026-01-01");
        Assert.False(HeadcountCalculator.Calculate(staff, TestData.D20261010, calendar).IsCovered);
        Assert.True(HeadcountCalculator.Calculate(staff, TestData.D20261010, calendar, extraWorkersPerDay: 2).IsCovered);
    }

    [Test]
    public static void No_operating_days_cannot_be_covered()
    {
        var calendar = new OperatingCalendar(Array.Empty<DayOfWeek>(), Array.Empty<DateOnly>());
        var result = HeadcountCalculator.Calculate(TestData.Many(9, "2026-01-01"), TestData.D20261010, calendar);
        Assert.False(result.HasOperatingDays);
        Assert.False(result.IsCovered);
        Assert.Contains("가동일이 없어", result.Explanation);
    }
}

public static class PaymentTests
{
    private static readonly StudioSettings Settings = new();

    [Test]
    public static void Individual_withholding_is_3_3_percent()
    {
        var p = PaymentCalculator.Calculate(1_000_000m, ContractorKind.Individual, true, Settings);
        Assert.Equal(30_000m, p.IncomeTax);
        Assert.Equal(3_000m, p.LocalIncomeTax);
        Assert.Equal(967_000m, p.NetPayable);
        Assert.Equal(0m, p.Vat);
    }

    [Test]
    public static void Withholding_truncates_below_10_won()
    {
        var p = PaymentCalculator.Calculate(333_333m, ContractorKind.Individual, true, Settings);
        Assert.Equal(9_990m, p.IncomeTax);   // 9,999.99 → 9,990
        Assert.Equal(990m, p.LocalIncomeTax); // 999 → 990
        Assert.Equal(322_353m, p.NetPayable);
    }

    [Test]
    public static void Business_adds_vat_when_applicable()
    {
        var withVat = PaymentCalculator.Calculate(1_000_000m, ContractorKind.Business, true, Settings);
        Assert.Equal(100_000m, withVat.Vat);
        Assert.Equal(1_100_000m, withVat.NetPayable);
        Assert.Equal(0m, withVat.TotalWithheld);

        var noVat = PaymentCalculator.Calculate(1_000_000m, ContractorKind.Business, false, Settings);
        Assert.Equal(0m, noVat.Vat);
        Assert.Equal(1_000_000m, noVat.NetPayable);
    }

    [Test]
    public static void Overseas_is_not_auto_taxed()
    {
        var p = PaymentCalculator.Calculate(500_000m, ContractorKind.Overseas, true, Settings);
        Assert.Equal(500_000m, p.NetPayable);
        Assert.Equal(0m, p.TotalWithheld + p.Vat);
    }

    [Test]
    public static void Negative_amount_is_rejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => PaymentCalculator.Calculate(-1m, ContractorKind.Individual, true, Settings));
    }
}

public static class CalendarTests
{
    [Test]
    public static void Deadline_on_weekend_or_holiday_moves_to_next_business_day()
    {
        var calendar = TestData.DefaultCalendar();
        Assert.Equal(new DateOnly(2026, 10, 12), calendar.OnOrNextBusinessDay(new DateOnly(2026, 10, 10))); // 토
        Assert.Equal(new DateOnly(2026, 10, 12), calendar.OnOrNextBusinessDay(new DateOnly(2026, 10, 9)));  // 한글날
        Assert.Equal(new DateOnly(2026, 3, 3), calendar.OnOrNextBusinessDay(new DateOnly(2026, 3, 1)));     // 일→대체공휴일→화
        Assert.Equal(new DateOnly(2026, 11, 10), calendar.OnOrNextBusinessDay(new DateOnly(2026, 11, 10))); // 평일
    }

    [Test]
    public static void Year_month_parsing_and_ranges()
    {
        Assert.True(YearMonth.TryParse("2026-09", out var m));
        Assert.Equal(new YearMonth(2026, 9), m);
        Assert.True(YearMonth.TryParse("2026.9", out _));
        Assert.False(YearMonth.TryParse("2026-13", out _));
        Assert.Equal(new YearMonth(2027, 1), new YearMonth(2026, 12).AddMonths(1));
        Assert.Equal(new DateOnly(2027, 2, 28), new YearMonth(2027, 2).DayClamped(31));
        Assert.Equal(3, YearMonth.Range(new YearMonth(2026, 11), new YearMonth(2027, 1)).Count());
        Assert.Equal(0, YearMonth.Range(new YearMonth(2027, 1), new YearMonth(2026, 11)).Count());
    }
}

public static class WorkerStatusTests
{
    [Test]
    public static void Risk_levels_follow_core_and_total_counts()
    {
        Assert.Equal(WorkerStatusRisk.Low, WorkerStatusAssessor.Assess(Array.Empty<string>()).Risk);
        Assert.Equal(WorkerStatusRisk.Low, WorkerStatusAssessor.Assess(new[] { "company-tools" }).Risk);
        Assert.Equal(WorkerStatusRisk.Caution, WorkerStatusAssessor.Assess(new[] { "fixed-hours" }).Risk);
        Assert.Equal(WorkerStatusRisk.Caution, WorkerStatusAssessor.Assess(new[] { "company-tools", "exclusive" }).Risk);
        Assert.Equal(WorkerStatusRisk.High, WorkerStatusAssessor.Assess(new[] { "fixed-hours", "supervision" }).Risk);
        Assert.Equal(
            WorkerStatusRisk.High,
            WorkerStatusAssessor.Assess(new[] { "task-assign", "company-tools", "no-substitute", "exclusive", "long-term" }).Risk);
    }

    [Test]
    public static void Unknown_ids_are_ignored()
    {
        var a = WorkerStatusAssessor.Assess(new[] { "nope", "fixed-pay" });
        Assert.Equal(1, a.TotalCount);
        Assert.Equal(1, a.CoreCount);
    }
}
