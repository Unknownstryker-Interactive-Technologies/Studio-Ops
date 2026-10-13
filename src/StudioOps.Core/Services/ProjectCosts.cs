using StudioOps.Core.Models;

namespace StudioOps.Core.Services;

/// <summary>돈이 계산된 출처.</summary>
public enum CostSource
{
    Staff,        // 직원 인건비(투입률로 나눔)
    Outsourcing,  // 외주 발주
    Recurring,    // 매달 나가는 돈
    OneOff,       // 한 번 낸 돈
}

/// <summary>개발비(출시 전)와 운영비(출시 후)로 나눈 금액.</summary>
public readonly record struct CostSplit(decimal Development, decimal Operation)
{
    public decimal Total => Development + Operation;

    public static CostSplit operator +(CostSplit a, CostSplit b) =>
        new(a.Development + b.Development, a.Operation + b.Operation);
}

/// <summary>비용 한 줄: 출처(와 비용 종류)별 합계.</summary>
public sealed record CostLine(CostSource Source, ExpenseCategory? Category, CostSplit Amount);

/// <summary>한 프로젝트(또는 회사 공통)의 기간 비용과 매출.</summary>
public sealed class CostBreakdown
{
    public CostBreakdown(Guid? projectId, DateOnly from, DateOnly to, IReadOnlyList<CostLine> lines, decimal revenue)
    {
        ProjectId = projectId;
        From = from;
        To = to;
        Lines = lines;
        Revenue = revenue;
    }

    public Guid? ProjectId { get; }
    public DateOnly From { get; }
    public DateOnly To { get; }

    /// <summary>출처·종류별 줄. 직원·외주는 종류가 없습니다(null).</summary>
    public IReadOnlyList<CostLine> Lines { get; }

    /// <summary>기간 안의 연결된 매출(입금액).</summary>
    public decimal Revenue { get; }

    public CostSplit Staff => Sum(CostSource.Staff);
    public CostSplit Outsourcing => Sum(CostSource.Outsourcing);
    public CostSplit Recurring => Sum(CostSource.Recurring);
    public CostSplit OneOff => Sum(CostSource.OneOff);

    public CostSplit Total => Lines.Aggregate(default(CostSplit), (acc, line) => acc + line.Amount);

    /// <summary>매출 − 비용.</summary>
    public decimal Profit => Revenue - Total.Total;

    private CostSplit Sum(CostSource source) =>
        Lines.Where(l => l.Source == source).Aggregate(default(CostSplit), (acc, line) => acc + line.Amount);
}

/// <summary>지금(오늘) 기준 한 달 비용. 프로젝트가 null이면 회사 공통(어느 프로젝트에도 넣지 않은 몫).</summary>
public sealed record CurrentCost(
    Guid? ProjectId,
    decimal Staff,
    decimal Outsourcing,
    decimal Recurring,
    decimal OneOff,
    decimal Fte,
    int People)
{
    public decimal Total => Staff + Outsourcing + Recurring + OneOff;
}

/// <summary>직원 한 명이 그날 한 프로젝트에 쓰는 몫.</summary>
/// <param name="Percent">입력한 투입률(%).</param>
/// <param name="Share">비용을 나눌 때 쓰는 비율(0~1). 투입률 합이 100%를 넘으면 100%로 줄여 나눕니다.</param>
public sealed record ProjectShare(Guid ProjectId, int Percent, decimal Share);

/// <summary>직원 한 명의 그날 투입 현황.</summary>
public sealed record PersonLoad(Employee Employee, IReadOnlyList<ProjectShare> Shares, int TotalPercent)
{
    /// <summary>어느 프로젝트에도 넣지 않은 비율(%).</summary>
    public int FreePercent => Math.Max(0, 100 - TotalPercent);

    /// <summary>100%를 넘긴 만큼(%).</summary>
    public int OverPercent => Math.Max(0, TotalPercent - 100);

    public bool IsOver => TotalPercent > 100;

    /// <summary>회사 공통으로 남는 몫(0~1). 투입률(정수 %)로 계산해 나눗셈 찌꺼기가 남지 않게 합니다.</summary>
    public decimal UnallocatedShare => TotalPercent >= 100 ? 0m : (100 - TotalPercent) / 100m;
}

/// <summary>
/// 프로젝트별 사람·돈 계산.
/// <list type="bullet">
/// <item>직원 인건비 = 회사 부담 월 총비용 × 투입률. 투입률 합이 100%를 넘으면 비용은 100%로 줄여 나누고, 100%에 못 미치는 몫은 회사 공통입니다.</item>
/// <item>지난 기간은 하루 단위로 계산합니다(월 금액 ÷ 그 달 일수). 급여는 지금 급여로 계산합니다(급여 변경 이력은 저장하지 않음).</item>
/// <item>출시일 전은 개발비, 출시일부터는 운영비입니다. 외주는 발주일, 한 번 낸 돈은 낸 날 기준입니다(프로젝트 시작일 전에 미리 낸 것도 그날).
/// 인건비와 매달 나가는 돈은 프로젝트 시작일부터 셉니다.</item>
/// </list>
/// </summary>
public static class ProjectCosts
{
    // ── 사람 ────────────────────────────────────────────────────────

    /// <summary>그날 직원의 프로젝트별 몫. 프로젝트 시작일 전이거나 투입 기간 밖이면 넣지 않습니다.</summary>
    public static PersonLoad LoadOn(StudioData data, Employee employee, DateOnly date)
    {
        var shares = new List<(Guid ProjectId, int Percent)>();
        foreach (var a in data.Assignments)
        {
            if (a.EmployeeId != employee.Id || !a.IsActiveOn(date))
            {
                continue;
            }

            var project = data.FindProject(a.ProjectId);
            if (project is null || (project.StartDate is { } start && date < start))
            {
                continue;
            }

            var index = shares.FindIndex(s => s.ProjectId == a.ProjectId);
            if (index >= 0)
            {
                shares[index] = (a.ProjectId, shares[index].Percent + a.Percent);
            }
            else
            {
                shares.Add((a.ProjectId, a.Percent));
            }
        }

        var total = shares.Sum(s => s.Percent);
        var denominator = Math.Max(100m, total);
        return new PersonLoad(
            employee,
            shares.Select(s => new ProjectShare(s.ProjectId, s.Percent, s.Percent / denominator)).ToList(),
            total);
    }

    /// <summary>그날 재직 중인 직원 모두의 투입 현황(입사 순).</summary>
    public static IReadOnlyList<PersonLoad> PeopleLoad(StudioData data, DateOnly date) =>
        data.Employees
            .Where(e => e.IsEmployedOn(date))
            .OrderBy(e => e.StartDate)
            .Select(e => LoadOn(data, e, date))
            .ToList();

    // ── 이번 달(지금 기준) ───────────────────────────────────────────

    /// <summary>
    /// 지금 기준 한 달 비용: 직원은 오늘 재직·투입 기준 한 달 치(월 소진액의 인건비와 같은 기준),
    /// 매달 나가는 돈은 오늘 내는 중인 것, 외주·한 번 낸 돈은 이번 달 기록. 모든 프로젝트와 회사 공통(null)을 돌려줍니다.
    /// </summary>
    public static IReadOnlyList<CurrentCost> CurrentMonth(StudioData data, DateOnly today)
    {
        var settings = data.Settings;
        var month = YearMonth.From(today);
        var keys = data.Projects.Select(p => (Guid?)p.Id).Append(null).ToList();
        var staff = keys.ToDictionary(k => k ?? Guid.Empty, _ => 0m);
        var outsourcing = keys.ToDictionary(k => k ?? Guid.Empty, _ => 0m);
        var recurring = keys.ToDictionary(k => k ?? Guid.Empty, _ => 0m);
        var oneOff = keys.ToDictionary(k => k ?? Guid.Empty, _ => 0m);
        var fte = keys.ToDictionary(k => k ?? Guid.Empty, _ => 0m);
        var people = keys.ToDictionary(k => k ?? Guid.Empty, _ => 0);

        foreach (var load in PeopleLoad(data, today))
        {
            var cost = FinanceAnalyzer.EmployeeMonthlyCost(load.Employee.MonthlySalary, settings);
            foreach (var share in load.Shares.Where(s => s.Share > 0))
            {
                staff[share.ProjectId] += cost * share.Share;
                fte[share.ProjectId] += share.Share;
                people[share.ProjectId]++;
            }

            var rest = load.UnallocatedShare;
            if (rest > 0)
            {
                staff[Guid.Empty] += cost * rest;
                fte[Guid.Empty] += rest;
                people[Guid.Empty]++;
            }
        }

        foreach (var x in data.Expenses.Where(x => x.IsChargedOn(today)))
        {
            recurring[Key(data, x.ProjectId)] += x.MonthlyAmount;
        }

        foreach (var o in data.Orders.Where(o => o.Status != OrderStatus.Cancelled && month.Contains(o.OrderDate)))
        {
            outsourcing[Key(data, o.ProjectId)] += o.Amount;
        }

        foreach (var x in data.Spendings.Where(x => month.Contains(x.Date)))
        {
            oneOff[Key(data, x.ProjectId)] += x.Amount;
        }

        return keys
            .Select(k =>
            {
                var key = k ?? Guid.Empty;
                return new CurrentCost(k, staff[key], outsourcing[key], recurring[key], oneOff[key], fte[key], people[key]);
            })
            .ToList();
    }

    // ── 기간(누적·월별) ──────────────────────────────────────────────

    /// <summary>
    /// 기간 [from, to] 동안 프로젝트(null이면 회사 공통)에 들어간 돈. 하루 단위로 계산하고 출시일로 개발비·운영비를 나눕니다.
    /// </summary>
    public static CostBreakdown Spent(StudioData data, Guid? projectId, DateOnly from, DateOnly to)
    {
        var project = data.FindProject(projectId);
        if ((projectId is not null && project is null) || to < from)
        {
            return new CostBreakdown(projectId, from, to, Array.Empty<CostLine>(), 0m);
        }

        var settings = data.Settings;
        var operationStart = project?.OperationStart;
        var lines = new Dictionary<(CostSource, ExpenseCategory?), CostSplit>();

        void Add(CostSource source, ExpenseCategory? category, DateOnly date, decimal amount)
        {
            if (amount == 0)
            {
                return;
            }

            var split = operationStart is { } op && date >= op ? new CostSplit(0, amount) : new CostSplit(amount, 0);
            lines[(source, category)] = lines.TryGetValue((source, category), out var current) ? current + split : split;
        }

        // 직원: 하루씩, 그날의 투입률로 나눕니다(프로젝트 시작일 전 날은 LoadOn이 0이므로 건너뜀).
        foreach (var employee in data.Employees)
        {
            var first = Max(from, employee.StartDate);
            if (project?.StartDate is { } projectStart)
            {
                first = Max(first, projectStart);
            }

            var last = employee.EndDate is { } end ? Min(to, end) : to;
            if (first > last)
            {
                continue;
            }

            var monthlyCost = FinanceAnalyzer.EmployeeMonthlyCost(employee.MonthlySalary, settings);
            if (monthlyCost == 0)
            {
                continue;
            }

            for (var day = first; day <= last; day = day.AddDays(1))
            {
                var load = LoadOn(data, employee, day);
                var fraction = projectId is { } pid
                    ? load.Shares.Where(s => s.ProjectId == pid).Sum(s => s.Share)
                    : load.UnallocatedShare;
                if (fraction > 0)
                {
                    Add(CostSource.Staff, null, day, monthlyCost / DateTime.DaysInMonth(day.Year, day.Month) * fraction);
                }
            }
        }

        // 매달 나가는 돈: 낸 날마다 (월 금액 ÷ 그 달 일수). 인건비처럼 프로젝트 시작일 전 날은 세지 않습니다.
        foreach (var expense in data.Expenses.Where(x => x.ProjectId == projectId))
        {
            var first = expense.StartDate is { } start ? Max(from, start) : from;
            if (project?.StartDate is { } projectStart)
            {
                first = Max(first, projectStart);
            }

            var last = expense.EndDate is { } end ? Min(to, end) : to;
            for (var day = first; day <= last; day = day.AddDays(1))
            {
                if (expense.WasChargedOn(day))
                {
                    Add(CostSource.Recurring, expense.Category, day, expense.MonthlyAmount / DateTime.DaysInMonth(day.Year, day.Month));
                }
            }
        }

        foreach (var order in data.Orders.Where(o =>
                     o.ProjectId == projectId && o.Status != OrderStatus.Cancelled && o.OrderDate >= from && o.OrderDate <= to))
        {
            Add(CostSource.Outsourcing, null, order.OrderDate, order.Amount);
        }

        foreach (var spending in data.Spendings.Where(x => x.ProjectId == projectId && x.Date >= from && x.Date <= to))
        {
            Add(CostSource.OneOff, spending.Category, spending.Date, spending.Amount);
        }

        var fromMonth = YearMonth.From(from);
        var toMonth = YearMonth.From(to);
        var revenue = data.Revenues
            .Where(r => r.ProjectId == projectId && r.Period >= fromMonth && r.Period <= toMonth)
            .Sum(r => r.Amount);

        var ordered = lines
            .OrderBy(kv => kv.Key.Item1)
            .ThenBy(kv => kv.Key.Item2 is { } c ? (int)DisplayNames.GroupOf(c) : -1)
            .ThenByDescending(kv => kv.Value.Total)
            .Select(kv => new CostLine(kv.Key.Item1, kv.Key.Item2, kv.Value))
            .ToList();
        return new CostBreakdown(projectId, from, to, ordered, revenue);
    }

    /// <summary>
    /// 누적 비용을 세기 시작하는 날: 프로젝트 시작일(그보다 먼저 낸 외주·한 번 낸 돈이 있으면 그 가운데 가장 이른 날).
    /// 시작일이 없으면 연결된 기록 중 가장 이른 날(투입·외주·지출·고정비·매출), 그것도 없으면 오늘.
    /// </summary>
    public static DateOnly CumulativeStart(StudioData data, Project project, DateOnly today)
    {
        var paid = data.Orders.Where(o => o.ProjectId == project.Id && o.Status != OrderStatus.Cancelled).Select(o => o.OrderDate)
            .Concat(data.Spendings.Where(x => x.ProjectId == project.Id).Select(x => x.Date))
            .ToList();
        if (project.StartDate is { } start)
        {
            return paid.Count == 0 ? start : Min(start, paid.Min());
        }

        var candidates = new List<DateOnly>(paid);
        foreach (var a in data.Assignments.Where(a => a.ProjectId == project.Id))
        {
            if (a.StartDate is { } s)
            {
                candidates.Add(s);
            }
            else if (data.FindEmployee(a.EmployeeId) is { } e)
            {
                candidates.Add(e.StartDate);
            }
        }

        candidates.AddRange(data.Expenses.Where(x => x.ProjectId == project.Id && x.StartDate is not null).Select(x => x.StartDate!.Value));
        candidates.AddRange(data.Revenues.Where(r => r.ProjectId == project.Id).Select(r => r.Period.FirstDay));
        return candidates.Count == 0 ? today : Min(candidates.Min(), today);
    }

    /// <summary>시작부터 오늘까지 프로젝트에 들어간 돈.</summary>
    public static CostBreakdown SpentToDate(StudioData data, Project project, DateOnly today) =>
        Spent(data, project.Id, CumulativeStart(data, project, today), today);

    /// <summary>월별 합계(그래프용). 오늘 이후는 0, 프로젝트 시작 전 날짜는 세지 않습니다.</summary>
    public static IReadOnlyList<MonthAmount> MonthlyTotals(StudioData data, Project project, YearMonth fromMonth, YearMonth toMonth, DateOnly today)
    {
        var start = CumulativeStart(data, project, today);
        return YearMonth.Range(fromMonth, toMonth)
            .Select(m =>
            {
                var from = Max(m.FirstDay, start);
                var to = Min(m.LastDay, today);
                return new MonthAmount(m, from > to ? 0m : Spent(data, project.Id, from, to).Total.Total);
            })
            .ToList();
    }

    private static Guid Key(StudioData data, Guid? projectId) =>
        projectId is { } id && data.Projects.Any(p => p.Id == id) ? id : Guid.Empty;

    private static DateOnly Max(DateOnly a, DateOnly b) => a > b ? a : b;

    private static DateOnly Min(DateOnly a, DateOnly b) => a < b ? a : b;
}
