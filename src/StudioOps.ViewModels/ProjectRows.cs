using StudioOps.Core.Models;
using StudioOps.Core.Services;
using StudioOps.ViewModels.Infrastructure;

namespace StudioOps.ViewModels;

/// <summary>'이번 달 돈 나눔' 막대 한 칸과 범례.</summary>
public sealed class SplitSegment
{
    public SplitSegment(string label, decimal amount, decimal total, int shade, bool isCommon)
    {
        Label = label;
        Amount = amount;
        Ratio = total <= 0 ? 0 : (double)(amount / total);
        Shade = shade;
        IsCommon = isCommon;
    }

    public string Label { get; }
    public decimal Amount { get; }
    public string AmountText => Fmt.Man(Amount);

    /// <summary>합계 대비 비율(0~1). 막대 너비에 씁니다.</summary>
    public double Ratio { get; }

    public string PercentText => (Ratio * 100).ToString("0", System.Globalization.CultureInfo.InvariantCulture) + "%";

    /// <summary>색 순서(0~4). 공통은 회색.</summary>
    public int Shade { get; }

    public bool IsCommon { get; }

    public string Tooltip => $"{Label}: {Fmt.Money(Amount)} ({PercentText})";
}

/// <summary>한눈에 보기의 '회사 전체 풀' 칸 하나(누르면 그 자원을 배정하는 곳으로).</summary>
public sealed class PoolTile
{
    public PoolTile(string label, string value, string caption, Tone tone, string target)
    {
        Label = label;
        Value = value;
        Caption = caption;
        Tone = tone;
        Target = target;
    }

    public string Label { get; }
    public string Value { get; }
    public string Caption { get; }
    public Tone Tone { get; }

    /// <summary>누르면 갈 곳(예: "projects:capital", "contractors").</summary>
    public string Target { get; }
}

/// <summary>한눈에 보기의 프로젝트 카드.</summary>
public sealed class ProjectCard
{
    public ProjectCard(Project model, CurrentCost now, CostBreakdown spent, DateOnly today, int shade, decimal allocated)
    {
        Model = model;
        Shade = shade;
        StageLabel = DisplayNames.Of(model.Stage);
        LaunchText = model.LaunchDate is { } launch
            ? launch > today ? L.F("출시 {0} · {1}", Fmt.DDay(launch, today), Fmt.Date(launch)) : L.F("출시 {0}", Fmt.Date(launch))
            : model.Stage is ProjectStage.Live ? L.T("라이브 운영 중") : L.T("출시일 미정");
        PeopleText = now.People == 0 ? L.T("투입 인원 없음") : L.F("{0}명 · {1}", now.People, Fmt.Fte(now.Fte));
        MonthTotalText = Fmt.Man(now.Total);
        MonthBreakdown = L.F("인건비 {0} · 외주 {1} · 그 밖 {2}", Fmt.Man(now.Staff), Fmt.Man(now.Outsourcing), Fmt.Man(now.Recurring + now.OneOff));
        SpentText = Fmt.Man(spent.Total.Total);
        SpentSplitText = L.F("개발비 {0} · 운영비 {1}", Fmt.Man(spent.Total.Development), Fmt.Man(spent.Total.Operation));
        // 예산 = 이 프로젝트에 배정한 자금(자원 배정 > 자금).
        decimal? usage = allocated > 0 ? spent.Total.Total / allocated : null;
        HasBudget = usage is not null;
        BudgetRatio = usage is { } u ? (double)Math.Min(1m, u) : 0;
        IsOverBudget = usage is > 1m;
        IsNearBudget = usage is { } near && near >= AlertGenerator.BudgetWarningRatio && near <= 1m;
        BudgetText = usage is { } v ? L.F("배정 자금 {0} 중 {1:0}% 사용", Fmt.Man(allocated), v * 100) : L.T("배정한 자금 없음");
        RevenueText = spent.Revenue > 0 ? L.F("매출 {0}", Fmt.Man(spent.Revenue)) : L.T("연결된 매출 없음");
        ProfitText = spent.Revenue > 0 ? L.F("손익 {0}", Fmt.Man(spent.Profit)) : "";
        IsLoss = spent.Revenue > 0 && spent.Profit < 0;
    }

    public Project Model { get; }
    public string Name => Model.Name;
    public int Shade { get; }
    public string StageLabel { get; }
    public ProjectStage Stage => Model.Stage;
    public bool IsLive => Model.Stage == ProjectStage.Live;
    public string LaunchText { get; }
    public string PeopleText { get; }
    public string MonthTotalText { get; }
    public string MonthBreakdown { get; }
    public string SpentText { get; }
    public string SpentSplitText { get; }
    public bool HasBudget { get; }
    public double BudgetRatio { get; }
    public bool IsOverBudget { get; }

    /// <summary>배정 자금의 90% 이상을 썼지만 넘지는 않음.</summary>
    public bool IsNearBudget { get; }

    public string BudgetText { get; }
    public string RevenueText { get; }
    public string ProfitText { get; }
    public bool IsLoss { get; }
}

/// <summary>프로젝트 탭 왼쪽 목록 한 줄.</summary>
public sealed class ProjectRow
{
    public ProjectRow(Project model, CurrentCost now, int shade)
    {
        Model = model;
        Shade = shade;
        StageLabel = DisplayNames.Of(model.Stage);
        SummaryText = L.F("이번 달 {0} · {1}", Fmt.Man(now.Total), (now.People == 0 ? L.T("투입 없음") : Fmt.Fte(now.Fte)));
    }

    public Project Model { get; }
    public string Name => Model.Name;
    public int Shade { get; }
    public string StageLabel { get; }
    public ProjectStage Stage => Model.Stage;
    public string SummaryText { get; }
}

/// <summary>프로젝트에 투입된 사람 한 줄(오늘 기준).</summary>
public sealed class PersonShareRow
{
    public PersonShareRow(Employee employee, string teamName, int percent, decimal share, decimal monthlyCost, int totalPercent = 0)
    {
        EmployeeId = employee.Id;
        Name = employee.Name;
        IsOver = totalPercent > 100;
        LoadText = totalPercent > 100 ? L.F("전체 {0}% · 100% 넘음", totalPercent) : L.F("전체 {0}% · 여유 {1}%", totalPercent, 100 - totalPercent);
        Role = employee.Role;
        TeamName = teamName;
        PercentText = $"{percent}%";
        CostText = Fmt.Money(Math.Round(monthlyCost * share, 0));
        Initial = string.IsNullOrEmpty(employee.Name) ? "?" : employee.Name[..1];
    }

    public Guid EmployeeId { get; }
    public string Name { get; }
    public string Role { get; }
    public string TeamName { get; }
    public string PercentText { get; }
    public string CostText { get; }
    public string Initial { get; }

    /// <summary>이 사람의 모든 프로젝트 투입률 합과 남은 여유.</summary>
    public string LoadText { get; }

    public bool IsOver { get; }
    public string RoleAndTeam => string.IsNullOrEmpty(TeamName) ? Role : $"{Role} · {TeamName}";
}

/// <summary>누적 비용 표 한 줄.</summary>
public sealed class CostLineRow
{
    public CostLineRow(string label, string group, CostSplit amount, bool isTotal = false)
    {
        Label = label;
        Group = group;
        DevelopmentText = Fmt.Number(Math.Round(amount.Development, 0));
        OperationText = Fmt.Number(Math.Round(amount.Operation, 0));
        TotalText = Fmt.Number(Math.Round(amount.Total, 0));
        IsTotal = isTotal;
    }

    public string Label { get; }
    public string Group { get; }
    public string DevelopmentText { get; }
    public string OperationText { get; }
    public string TotalText { get; }
    public bool IsTotal { get; }

    public static CostLineRow From(CostLine line) => new(
        line.Source switch
        {
            CostSource.Staff => L.T("직원 인건비"),
            CostSource.Outsourcing => L.T("외주비"),
            _ => line.Category is { } c ? DisplayNames.Of(c) : L.T("기타"),
        },
        line.Source switch
        {
            CostSource.Staff or CostSource.Outsourcing => L.T("사람"),
            _ => line.Category is { } c ? DisplayNames.Of(DisplayNames.GroupOf(c)) : "",
        },
        line.Amount);
}

/// <summary>인력 투입 막대의 한 칸(프로젝트 하나).</summary>
public sealed class LoadSegment
{
    public LoadSegment(string projectName, int percent, double ratio, int shade, bool isOver = false)
    {
        ProjectName = projectName;
        Percent = percent;
        Ratio = ratio;
        Shade = shade;
        IsOver = isOver;
    }

    public string ProjectName { get; }
    public int Percent { get; }

    /// <summary>막대 전체 대비 너비(0~1).</summary>
    public double Ratio { get; }

    public int Shade { get; }

    /// <summary>100%를 넘친 부분(빨강).</summary>
    public bool IsOver { get; }

    public string Tooltip => IsOver ? L.F("100%를 넘친 {0}%", Percent) : $"{ProjectName} {Percent}%";
}

/// <summary>인력 투입 탭의 사람 한 줄.</summary>
public sealed class PersonLoadRow
{
    public PersonLoadRow(PersonLoad load, string teamName, IReadOnlyList<LoadSegment> segments)
    {
        Load = load;
        TeamName = teamName;
        Segments = segments;
        TotalText = load.IsOver
            ? L.F("{0}% · {1}% 넘침", load.TotalPercent, load.OverPercent)
            : load.FreePercent > 0 ? L.F("{0}% · {1}% 공통", load.TotalPercent, load.FreePercent) : "100%";
        Breakdown = load.Shares.Count == 0
            ? L.T("아직 어느 프로젝트에도 넣지 않았습니다(모두 회사 공통)")
            : string.Join(" · ", segments.Where(s => !s.IsOver).Select(s => $"{s.ProjectName} {s.Percent}%"));
    }

    public PersonLoad Load { get; }
    public Employee Employee => Load.Employee;
    public string Name => Employee.Name;
    public string Role => Employee.Role;
    public string TeamName { get; }
    public string RoleAndTeam => string.IsNullOrEmpty(TeamName) ? Role : $"{Role} · {TeamName}";
    public string Initial => string.IsNullOrEmpty(Employee.Name) ? "?" : Employee.Name[..1];
    public IReadOnlyList<LoadSegment> Segments { get; }
    public bool IsOver => Load.IsOver;
    public bool HasFree => Load.FreePercent > 0;
    public string TotalText { get; }
    public string Breakdown { get; }
}

/// <summary>한 사람의 투입 기록 한 줄.</summary>
public sealed class AssignmentRow
{
    public AssignmentRow(Assignment model, string projectName, DateOnly today)
    {
        Model = model;
        ProjectName = projectName;
        PercentText = $"{model.Percent}%";
        PeriodText = Fmt.Period(model.StartDate, model.EndDate);
        IsActive = model.IsActiveOn(today);
        StatusText = IsActive ? L.T("투입 중") : model.StartDate is { } s && s > today ? L.T("예정") : L.T("끝남");
    }

    public Assignment Model { get; }
    public string ProjectName { get; }
    public string PercentText { get; }
    public string PeriodText { get; }
    public bool IsActive { get; }
    public string StatusText { get; }
}

/// <summary>비용 기록 탭의 한 줄(한 번 낸 돈 또는 매달 나가는 돈).</summary>
public sealed class CostRecordRow
{
    public CostRecordRow(Spending spending, string projectName)
    {
        Spending = spending;
        KindLabel = L.T("한 번");
        DateText = Fmt.Date(spending.Date);
        Title = spending.Title;
        CategoryLabel = DisplayNames.Of(spending.Category);
        ProjectName = projectName;
        AmountText = Fmt.Number(spending.Amount);
        StatusText = "";
        SortKey = (2, -spending.Date.DayNumber, 0m);
    }

    public CostRecordRow(RecurringExpense expense, string projectName, DateOnly today)
    {
        Expense = expense;
        KindLabel = L.T("매달");
        var charged = expense.IsChargedOn(today);
        var upcoming = !charged && expense.Active && expense.StartDate is { } first && first > today;
        DateText = expense.StartDate is { } s ? L.F("{0}부터", Fmt.Date(s)) : "—";
        Title = expense.Name;
        CategoryLabel = DisplayNames.Of(expense.Category);
        ProjectName = projectName;
        AmountText = Fmt.Number(expense.MonthlyAmount) + L.T(" /월");
        StatusText = charged ? L.T("사용 중") : upcoming ? L.T("시작 전") : expense.EndDate is { } e ? L.F("{0}까지", Fmt.Date(e)) : L.T("중지");
        IsStopped = !charged && !upcoming;
        SortKey = (charged ? 0 : upcoming ? 1 : 3, 0, -expense.MonthlyAmount);
    }

    public Spending? Spending { get; }
    public RecurringExpense? Expense { get; }
    public bool IsRecurring => Expense is not null;
    public Guid Id => Spending?.Id ?? Expense!.Id;
    public string KindLabel { get; }
    public string DateText { get; }
    public string Title { get; }
    public string CategoryLabel { get; }
    public string ProjectName { get; }
    public string AmountText { get; }
    public string StatusText { get; }
    public bool IsStopped { get; }

    /// <summary>정렬: 사용 중인 매달 비용(큰 순) → 한 번 낸 돈(최근 순) → 멈춘 매달 비용.</summary>
    public (int Group, int Date, decimal Amount) SortKey { get; }
}

/// <summary>비용 종류 안내의 묶음.</summary>
public sealed class GuideGroup
{
    public GuideGroup(string title, IReadOnlyList<CostGuideEntry> entries)
    {
        Title = title;
        Entries = entries;
    }

    public string Title { get; }
    public IReadOnlyList<CostGuideEntry> Entries { get; }
}

/// <summary>대시보드의 프로젝트 띠 한 칸.</summary>
public sealed class ProjectStripItem
{
    public ProjectStripItem(Project model, CurrentCost now, int openTasks, int overdueTasks, DateOnly today, int shade)
    {
        Model = model;
        Shade = shade;
        StageLabel = DisplayNames.Of(model.Stage);
        LaunchText = model.LaunchDate is { } launch
            ? launch > today ? L.F("출시예정§출시 {0}", Fmt.DDay(launch, today)) : L.F("출시 {0}", Fmt.Date(launch))
            : model.Stage is ProjectStage.Live ? L.T("라이브 운영 중") : L.T("출시일 미정");
        MonthText = L.F("이번 달 {0}", Fmt.Man(now.Total));
        PeopleText = now.People == 0 ? L.T("투입 인원 없음") : L.F("{0}명 · {1}", now.People, Fmt.Fte(now.Fte));
        TaskText = openTasks == 0 ? L.T("열린 할 일 없음") : L.F("열린 할 일 {0}건", openTasks);
        OverdueText = overdueTasks > 0 ? L.F("마감 지남 {0}", overdueTasks) : "";
    }

    public Project Model { get; }
    public string Name => Model.Name;
    public int Shade { get; }
    public string StageLabel { get; }
    public string LaunchText { get; }
    public string MonthText { get; }
    public string PeopleText { get; }
    public string TaskText { get; }
    public string OverdueText { get; }
    public bool HasOverdue => OverdueText.Length > 0;
}
