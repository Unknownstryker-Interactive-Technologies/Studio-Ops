using StudioOps.Core.Models;

namespace StudioOps.Core.Services;

/// <summary>프로젝트 하나의 자금: 배정한 돈, 지금까지 쓴 돈, 남은 돈, 월 예산과 이번 달 비용.</summary>
public sealed record ProjectFunding(Project Project, decimal Allocated, decimal Spent, decimal ThisMonth)
{
    /// <summary>배정 − 지금까지 쓴 돈(넘게 쓰면 음수).</summary>
    public decimal Remaining => Allocated - Spent;

    public bool HasAllocation => Allocated > 0;

    /// <summary>배정 대비 사용률(0~). 배정이 없으면 null.</summary>
    public decimal? Usage => Allocated > 0 ? Spent / Allocated : null;

    public bool IsOver => Allocated > 0 && Spent > Allocated;

    public bool IsNear => Usage is { } u && u >= AlertGenerator.BudgetWarningRatio && u <= 1m;

    /// <summary>배정하고 아직 안 쓴 돈. 종료한 프로젝트는 0(남은 배정은 회사 풀로 돌아감).</summary>
    public decimal Committed => Project.IsClosed ? 0m : Math.Max(0m, Allocated - Spent);

    public decimal? MonthlyBudget => Project.MonthlyBudget is > 0 ? Project.MonthlyBudget : null;

    public bool IsOverMonthly => MonthlyBudget is { } budget && ThisMonth > budget;
}

/// <summary>회사 자금 풀: 현금 중 프로젝트에 배정하고 아직 안 쓴 돈과 배정하지 않은 돈.</summary>
public sealed record CapitalPool(decimal? Cash, DateOnly? CashDate, IReadOnlyList<ProjectFunding> Projects)
{
    /// <summary>진행 중 프로젝트에 배정하고 아직 안 쓴 돈의 합.</summary>
    public decimal Committed => Projects.Sum(p => p.Committed);

    /// <summary>현금 − 배정하고 안 쓴 돈. 현금 기록이 없으면 null, 음수면 배정한 돈이 현금보다 많음.</summary>
    public decimal? Free => Cash is { } cash ? cash - Committed : null;

    public decimal TotalAllocated => Projects.Where(p => !p.Project.IsClosed).Sum(p => p.Allocated);

    public decimal MonthlyBudgets => Projects.Where(p => !p.Project.IsClosed).Sum(p => p.MonthlyBudget ?? 0m);
}

/// <summary>자금 출처 하나가 어느 프로젝트에 얼마나 배정됐는지.</summary>
public sealed record FundingStatus(FundingSource Source, IReadOnlyList<SourceShare> Shares)
{
    public decimal Allocated => Shares.Sum(s => s.Amount);

    public decimal Unallocated => Source.Amount - Allocated;

    public bool IsOverAllocated => Allocated > Source.Amount;
}

public sealed record SourceShare(Guid ProjectId, decimal Amount);

/// <summary>장비·좌석 하나의 배정 상태.</summary>
public sealed record GearStatus(GearItem Item, int Allocated)
{
    public int Free => Item.Quantity - Allocated;

    public bool IsOver => Allocated > Item.Quantity;
}

/// <summary>인력 풀(오늘 재직 중인 직원): 사람 수, 프로젝트에 배정한 명분, 여유 명분.</summary>
public sealed record PeoplePool(int People, decimal AllocatedFte, decimal FreeFte, int OverCount);

/// <summary>회사 전체 풀의 자원(인력·자금·외주 인력·장비·좌석)과 프로젝트 배정을 계산합니다.</summary>
public static class ResourcePool
{
    /// <summary>자금 출처의 사용 기한을 며칠 전부터 알릴지.</summary>
    public const int UseByAlertDays = 30;

    /// <summary>장비·라이선스 갱신일을 며칠 전부터 알릴지.</summary>
    public const int RenewalAlertDays = 14;

    /// <summary>프로젝트에 배정한 자금 합(회수 포함).</summary>
    public static decimal Allocated(StudioData data, Guid projectId) =>
        data.CapitalAllocations.Where(a => a.ProjectId == projectId).Sum(a => a.Amount);

    public static ProjectFunding Funding(StudioData data, Project project, DateOnly today)
    {
        var now = ProjectCosts.CurrentMonth(data, today).Single(c => c.ProjectId == project.Id);
        return Funding(data, project, today, now.Total);
    }

    public static CapitalPool Capital(StudioData data, DateOnly today)
    {
        var current = ProjectCosts.CurrentMonth(data, today).ToDictionary(c => c.ProjectId ?? Guid.Empty);
        var projects = data.Projects.Select(p => Funding(data, p, today, current[p.Id].Total)).ToList();
        var cash = data.LatestCash(today);
        return new CapitalPool(cash?.Balance, cash?.Date, projects);
    }

    public static FundingStatus Source(StudioData data, FundingSource source) => new(
        source,
        data.CapitalAllocations
            .Where(a => a.SourceId == source.Id)
            .GroupBy(a => a.ProjectId)
            .Select(g => new SourceShare(g.Key, g.Sum(a => a.Amount)))
            .Where(s => s.Amount != 0)
            .ToList());

    public static IReadOnlyList<FundingStatus> Sources(StudioData data) =>
        data.FundingSources.Select(s => Source(data, s)).ToList();

    public static GearStatus Gear(StudioData data, GearItem item) =>
        new(item, data.GearAllocations.Where(a => a.GearId == item.Id).Sum(a => a.Quantity));

    public static PeoplePool People(StudioData data, DateOnly today)
    {
        var loads = ProjectCosts.PeopleLoad(data, today);
        return new PeoplePool(
            loads.Count,
            loads.Sum(l => Math.Min(l.TotalPercent, 100) / 100m),
            loads.Sum(l => l.FreePercent / 100m),
            loads.Count(l => l.IsOver));
    }

    /// <summary>프로젝트에 배정한 외주처(보관한 외주처 포함).</summary>
    public static IReadOnlyList<ContractorAssignment> ContractorsOf(StudioData data, Guid projectId) =>
        data.ContractorAssignments.Where(a => a.ProjectId == projectId).ToList();

    private static ProjectFunding Funding(StudioData data, Project project, DateOnly today, decimal thisMonth) =>
        new(project, Allocated(data, project.Id), ProjectCosts.SpentToDate(data, project, today).Total.Total, thisMonth);
}
