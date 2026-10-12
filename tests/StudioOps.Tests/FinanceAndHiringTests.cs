using StudioOps.Core.Models;
using StudioOps.Core.Services;

namespace StudioOps.Tests;

public static class FinanceTests
{
    [Test]
    public static void Runway_is_cash_divided_by_burn()
    {
        Assert.Equal(12m, FinanceAnalyzer.Runway(120_000_000m, 10_000_000m));
        Assert.Null(FinanceAnalyzer.Runway(120_000_000m, 0m));
        Assert.Null(FinanceAnalyzer.Runway(120_000_000m, -5m));
        Assert.Equal(0m, FinanceAnalyzer.Runway(-1m, 10m));
    }

    [Test]
    public static void Conservative_revenue_counts_gaps_as_zero_after_first_sale()
    {
        var records = new List<RevenueRecord>
        {
            new() { Year = 2026, Month = 1, Amount = 5_000_000m },
            new() { Year = 2026, Month = 3, Amount = 3_000_000m },
        };
        var (amount, months) = FinanceAnalyzer.ConservativeRevenue(records, new YearMonth(2026, 4));
        Assert.Equal(0m, amount);   // 2월·4월은 기록이 없어 0
        Assert.Equal(4, months);    // 1~4월
    }

    [Test]
    public static void Conservative_revenue_is_lowest_month_in_window()
    {
        var records = Enumerable.Range(1, 9)
            .Select(m => new RevenueRecord { Year = 2026, Month = m, Amount = m * 1_000_000m })
            .ToList();
        records.Add(new RevenueRecord { Year = 2026, Month = 5, Amount = 500_000m }); // 같은 달 다른 출처는 합산
        var (amount, months) = FinanceAnalyzer.ConservativeRevenue(records, new YearMonth(2026, 9));
        Assert.Equal(1_000_000m, amount);
        Assert.Equal(9, months);
    }

    [Test]
    public static void No_revenue_records_means_zero()
    {
        var (amount, months) = FinanceAnalyzer.ConservativeRevenue(new List<RevenueRecord>(), new YearMonth(2026, 9));
        Assert.Equal(0m, amount);
        Assert.Equal(0, months);
    }

    [Test]
    public static void Summary_combines_staff_fixed_and_outsourcing()
    {
        var data = new StudioData();
        data.Settings.FoundedDate = new DateOnly(2026, 7, 1);
        data.Employees.Add(TestData.Emp("A", "2026-07-01", salary: 3_000_000m));
        data.Employees.Add(TestData.Emp("퇴사자", "2026-07-01", "2026-08-31", salary: 9_000_000m));
        data.Expenses.Add(new RecurringExpense { Name = "사무실", MonthlyAmount = 1_000_000m });
        data.Expenses.Add(new RecurringExpense { Name = "중지", MonthlyAmount = 999_999m, Active = false });
        var c = new Contractor { Name = "외주" };
        data.Contractors.Add(c);
        data.Orders.Add(new WorkOrder { ContractorId = c.Id, OrderDate = new DateOnly(2026, 7, 5), Amount = 1_200_000m });
        data.Orders.Add(new WorkOrder { ContractorId = c.Id, OrderDate = new DateOnly(2026, 8, 5), Amount = 5_000_000m, Status = OrderStatus.Cancelled });
        data.Orders.Add(new WorkOrder { ContractorId = c.Id, OrderDate = new DateOnly(2026, 9, 5), Amount = 600_000m });
        data.Orders.Add(new WorkOrder { ContractorId = c.Id, OrderDate = new DateOnly(2026, 10, 5), Amount = 9_000_000m }); // 이번 달은 평균에서 제외
        data.CashSnapshots.Add(new CashSnapshot { Date = new DateOnly(2026, 10, 1), Balance = 51_769_000m });

        var s = FinanceAnalyzer.Summarize(data, new DateOnly(2026, 10, 15));

        Assert.Equal(3_576_900m, s.MonthlyStaffCost);          // 3,000,000 × 1.1923
        Assert.Equal(1_000_000m, s.MonthlyFixedExpenses);
        Assert.Equal(3, s.OutsourcingMonthsConsidered);         // 7·8·9월 (개업 7월)
        Assert.Equal(600_000m, s.AverageMonthlyOutsourcing);    // (1.2M + 0 + 0.6M) / 3
        Assert.Equal(5_176_900m, s.MonthlyBurn);
        Assert.Equal(10m, s.RunwayMonthsNoRevenue);
        Assert.Equal(1, s.ActiveEmployees);
    }
}

public static class HiringTests
{
    private static readonly DateOnly Today = new(2026, 10, 15);

    private static StudioData DataWithArtOutsourcing(decimal monthlyArt, decimal cash, int employees = 2)
    {
        var data = new StudioData();
        data.Settings.FoundedDate = new DateOnly(2025, 1, 1);
        for (var i = 0; i < employees; i++)
        {
            data.Employees.Add(TestData.Emp($"직원{i}", "2025-01-01", salary: 3_000_000m));
        }

        var art = new Contractor { Name = "아트 외주", Category = ContractorCategory.Art };
        var sound = new Contractor { Name = "사운드 외주", Category = ContractorCategory.Sound };
        data.Contractors.AddRange(new[] { art, sound });
        for (var i = 1; i <= 6; i++)
        {
            var month = YearMonth.From(Today).AddMonths(-i);
            data.Orders.Add(new WorkOrder { ContractorId = art.Id, OrderDate = month.DayClamped(10), Amount = monthlyArt, Status = OrderStatus.Paid, PaidDate = month.DayClamped(25) });
            data.Orders.Add(new WorkOrder { ContractorId = sound.Id, OrderDate = month.DayClamped(10), Amount = 100_000m });
        }

        data.CashSnapshots.Add(new CashSnapshot { Date = Today.AddDays(-1), Balance = cash });
        return data;
    }

    [Test]
    public static void All_three_gates_pass()
    {
        var data = DataWithArtOutsourcing(monthlyArt: 2_200_000m, cash: 1_000_000_000m);
        var result = HiringGateEvaluator.Evaluate(data, new HiringInput("아티스트", 3_000_000m, ContractorCategory.Art, 3, true), Today);

        Assert.Equal(3_576_900m, result.NewHireMonthlyCost);
        Assert.Equal(2_146_140m, result.OutsourcingThreshold); // 60%
        Assert.Equal(6, result.ConsecutiveMonthsOverThreshold);
        Assert.True(result.AllPassed, string.Join(" | ", result.Gates.Select(g => $"{g.Title}:{g.Passed}:{g.Detail}")));
    }

    [Test]
    public static void Runway_gate_reports_shortfall()
    {
        var data = DataWithArtOutsourcing(monthlyArt: 2_200_000m, cash: 10_000_000m);
        var result = HiringGateEvaluator.Evaluate(data, new HiringInput("", 3_000_000m, ContractorCategory.Art, 3, true), Today);
        var gate = result.Gates[0];
        Assert.False(gate.Passed);
        Assert.Contains("부족", gate.Detail);
        Assert.Equal(2, result.PassedCount);
    }

    [Test]
    public static void Outsourcing_gate_needs_consecutive_months()
    {
        var data = DataWithArtOutsourcing(monthlyArt: 2_200_000m, cash: 1_000_000_000m);
        var lastMonth = YearMonth.From(Today).AddMonths(-1);
        foreach (var o in data.Orders.Where(o => lastMonth.Contains(o.OrderDate)))
        {
            o.Amount = 10_000m; // 가장 최근 달이 기준 미달 → 연속 0개월
        }

        var result = HiringGateEvaluator.Evaluate(data, new HiringInput("", 3_000_000m, ContractorCategory.Art, 3, true), Today);
        Assert.Equal(0, result.ConsecutiveMonthsOverThreshold);
        Assert.False(result.Gates[2].Passed);
    }

    [Test]
    public static void Missing_category_or_unsolved_bottleneck_fails()
    {
        var data = DataWithArtOutsourcing(monthlyArt: 2_200_000m, cash: 1_000_000_000m);
        var noCategory = HiringGateEvaluator.Evaluate(data, new HiringInput("", 3_000_000m, null, 3, true), Today);
        Assert.False(noCategory.Gates[2].Passed);

        var solvable = HiringGateEvaluator.Evaluate(data, new HiringInput("", 3_000_000m, ContractorCategory.Art, 3, false), Today);
        Assert.False(solvable.Gates[1].Passed);

        var tooEarly = HiringGateEvaluator.Evaluate(data, new HiringInput("", 3_000_000m, ContractorCategory.Art, 1, true), Today);
        Assert.False(tooEarly.Gates[1].Passed);
    }

    [Test]
    public static void Notes_warn_about_fifth_employee_and_durunuri()
    {
        var data = DataWithArtOutsourcing(monthlyArt: 2_200_000m, cash: 1_000_000_000m, employees: 4);
        var result = HiringGateEvaluator.Evaluate(data, new HiringInput("", 2_500_000m, ContractorCategory.Art, 3, true), Today);
        Assert.True(result.Notes.Any(n => n.Contains("5인 이상 사업장이 될 수", StringComparison.Ordinal)));
        Assert.True(result.Notes.Any(n => n.Contains("두루누리", StringComparison.Ordinal)));
    }
}
