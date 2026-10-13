using StudioOps.Core.Models;

namespace StudioOps.Core.Services;

public sealed record MonthAmount(YearMonth Month, decimal Amount);

public sealed record FinanceSummary(
    DateOnly AsOf,
    decimal? Cash,
    DateOnly? CashDate,
    int ActiveEmployees,
    decimal MonthlyStaffCost,
    decimal MonthlyFixedExpenses,
    decimal AverageMonthlyOutsourcing,
    int OutsourcingMonthsConsidered,
    decimal MonthlyBurn,
    decimal ConservativeMonthlyRevenue,
    int RevenueMonthsConsidered,
    decimal? RunwayMonthsNoRevenue,
    decimal? RunwayMonthsConservative)
{
    /// <summary>보수적 매출만으로 월 소진액을 넘는지(흑자 구조).</summary>
    public bool CoveredByRevenue => MonthlyBurn > 0 && ConservativeMonthlyRevenue >= MonthlyBurn;
}

/// <summary>월 소진액과 런웨이 계산.</summary>
public static class FinanceAnalyzer
{
    public const int RevenueWindowMonths = 12;
    public const int OutsourcingWindowMonths = 6;

    /// <summary>직원 1명의 월 총비용 = 급여 × (1 + 사업주 4대보험 + 퇴직금 적립).</summary>
    public static decimal EmployeeMonthlyCost(decimal monthlySalary, StudioSettings settings) =>
        Math.Round(monthlySalary * settings.EmployeeCostMultiplier, 0);

    public static decimal StaffMonthlyCost(IEnumerable<Employee> employees, DateOnly asOf, StudioSettings settings) =>
        employees.Where(e => e.IsEmployedOn(asOf)).Sum(e => EmployeeMonthlyCost(e.MonthlySalary, settings));

    public static decimal FixedMonthlyExpenses(IEnumerable<RecurringExpense> expenses) =>
        expenses.Where(e => e.Active).Sum(e => e.MonthlyAmount);

    /// <summary>그날 내는 중인 고정비 합계(사용 중이고, 시작일·끝난 날이 있으면 그 안).</summary>
    public static decimal FixedMonthlyExpenses(IEnumerable<RecurringExpense> expenses, DateOnly asOf) =>
        expenses.Where(e => e.IsChargedOn(asOf)).Sum(e => e.MonthlyAmount);

    /// <summary>월별 매출 합계(기록이 없는 달은 0).</summary>
    public static IReadOnlyList<MonthAmount> MonthlyRevenue(IEnumerable<RevenueRecord> records, YearMonth from, YearMonth to)
    {
        var byMonth = records.GroupBy(r => r.Period).ToDictionary(g => g.Key, g => g.Sum(r => r.Amount));
        return YearMonth.Range(from, to)
            .Select(m => new MonthAmount(m, byMonth.TryGetValue(m, out var v) ? v : 0m))
            .ToList();
    }

    /// <summary>월별 외주 발주액(발주일 기준, 취소 제외). filter로 분야 등을 거를 수 있습니다.</summary>
    public static IReadOnlyList<MonthAmount> MonthlyOutsourcing(
        IEnumerable<WorkOrder> orders, YearMonth from, YearMonth to, Func<WorkOrder, bool>? filter = null)
    {
        var byMonth = orders
            .Where(o => o.Status != OrderStatus.Cancelled && (filter is null || filter(o)))
            .GroupBy(o => YearMonth.From(o.OrderDate))
            .ToDictionary(g => g.Key, g => g.Sum(o => o.Amount));

        return YearMonth.Range(from, to)
            .Select(m => new MonthAmount(m, byMonth.TryGetValue(m, out var v) ? v : 0m))
            .ToList();
    }

    public static FinanceSummary Summarize(StudioData data, DateOnly asOf)
    {
        var settings = data.Settings;
        var lastComplete = YearMonth.From(asOf).AddMonths(-1);

        // 최근 6개월(완료된 달) 평균 외주비. 활동 시작(개업 또는 첫 발주) 이전 달은 평균에서 뺍니다.
        var outsourcingStart = lastComplete.AddMonths(-(OutsourcingWindowMonths - 1));
        var activityStart = ActivityStart(data);
        if (activityStart is { } act && act > outsourcingStart)
        {
            outsourcingStart = act;
        }

        var outsourcingSeries = MonthlyOutsourcing(data.Orders, outsourcingStart, lastComplete);
        var outsourcingMonths = outsourcingSeries.Count;
        var averageOutsourcing = outsourcingMonths == 0
            ? 0m
            : Math.Round(outsourcingSeries.Sum(x => x.Amount) / outsourcingMonths, 0);

        var staff = StaffMonthlyCost(data.Employees, asOf, settings);
        var fixedCost = FixedMonthlyExpenses(data.Expenses, asOf);
        var burn = staff + fixedCost + averageOutsourcing;

        // 보수적 매출: 최근 12개월(첫 매출 달 이후) 중 가장 낮은 달.
        var (conservativeRevenue, revenueMonths) = ConservativeRevenue(data.Revenues, lastComplete);

        var cash = data.LatestCash(asOf);
        decimal? runwayNoRevenue = null;
        decimal? runwayConservative = null;
        if (cash is not null)
        {
            runwayNoRevenue = Runway(cash.Balance, burn);
            runwayConservative = Runway(cash.Balance, burn - conservativeRevenue);
        }

        return new FinanceSummary(
            asOf,
            cash?.Balance,
            cash?.Date,
            data.Employees.Count(e => e.IsEmployedOn(asOf)),
            staff,
            fixedCost,
            averageOutsourcing,
            outsourcingMonths,
            burn,
            conservativeRevenue,
            revenueMonths,
            runwayNoRevenue,
            runwayConservative);
    }

    /// <summary>
    /// 런웨이(개월). 소진액이 0 이하면 null(무한).
    /// 소수 첫째 자리 아래는 버립니다(17.96개월을 18개월로 올려 채용 기준을 통과시키지 않도록).
    /// </summary>
    public static decimal? Runway(decimal cash, decimal monthlyNetBurn)
    {
        if (monthlyNetBurn <= 0)
        {
            return null;
        }

        return Math.Floor(Math.Max(0, cash) / monthlyNetBurn * 10m) / 10m;
    }

    public static (decimal Amount, int MonthsConsidered) ConservativeRevenue(IEnumerable<RevenueRecord> records, YearMonth lastCompleteMonth)
    {
        var list = records.ToList();
        if (list.Count == 0)
        {
            return (0m, 0);
        }

        var firstMonth = list.Min(r => r.Period);
        if (firstMonth > lastCompleteMonth)
        {
            return (0m, 0);
        }

        var start = lastCompleteMonth.AddMonths(-(RevenueWindowMonths - 1));
        if (firstMonth > start)
        {
            start = firstMonth;
        }

        var series = MonthlyRevenue(list, start, lastCompleteMonth);
        return (series.Min(x => x.Amount), series.Count);
    }

    /// <summary>활동 시작 월: 사업 개시일과 첫 발주 중 이른 쪽.</summary>
    private static YearMonth? ActivityStart(StudioData data)
    {
        YearMonth? start = data.Settings.FoundedDate is { } founded ? YearMonth.From(founded) : null;
        if (data.Orders.Count > 0)
        {
            var firstOrder = YearMonth.From(data.Orders.Min(o => o.OrderDate));
            if (start is null || firstOrder < start.Value)
            {
                start = firstOrder;
            }
        }

        return start;
    }
}
