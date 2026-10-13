using StudioOps.Core.Models;

namespace StudioOps.Core.Services;

public sealed record Alert(Severity Severity, string Title, string Detail);

/// <summary>대시보드에 띄울 점검 알림(날짜와 무관한 상태 점검).</summary>
public static class AlertGenerator
{
    /// <summary>외주처가 '현재 일하는 중'으로 볼 최근 발주 기간.</summary>
    public const int ActiveContractorDays = 90;

    public static IReadOnlyList<Alert> Generate(StudioData data, DateOnly today)
    {
        var settings = data.Settings;
        var alerts = new List<Alert>();
        var calendar = OperatingCalendar.From(settings);
        var activeToday = data.Employees.Count(e => e.IsEmployedOn(today));

        // 1) 상시근로자 수
        var headcount = HeadcountCalculator.Calculate(data.Employees, today, calendar, settings.FoundedDate);
        if (headcount.IsCovered)
        {
            alerts.Add(new Alert(
                Severity.Warning,
                L.T("5인 이상 사업장으로 판정됩니다"),
                L.F("최근 산정기간 평균 {0:0.##}명. 연차휴가, 연장·야간·휴일 가산수당, 해고 제한이 적용됩니다.", headcount.Average)));
        }
        else if (activeToday >= HeadcountCalculator.Threshold)
        {
            alerts.Add(new Alert(
                Severity.Warning,
                L.F("재직 인원 {0}명", activeToday),
                L.T("지금 인원이 유지되면 다음 산정기간부터 5인 이상 사업장으로 판정될 수 있습니다.")));
        }

        // 2) 근로자성이 높은 외주
        var activeContractors = ActiveContractors(data, today);
        var highRisk = activeContractors
            .Where(c => WorkerStatusAssessor.Assess(c.WorkerStatusFlags).Risk == WorkerStatusRisk.High)
            .ToList();
        if (highRisk.Count > 0)
        {
            alerts.Add(new Alert(
                Severity.Warning,
                L.F("근로자성 '높음' 외주 {0}곳", highRisk.Count),
                L.F("{0} — 결과물 단위 계약으로 바꾸거나 근로계약 전환을 검토하세요.", Names(highRisk))));

            if (activeToday < HeadcountCalculator.Threshold && activeToday + highRisk.Count >= HeadcountCalculator.Threshold)
            {
                alerts.Add(new Alert(
                    Severity.Critical,
                    L.F("외주를 근로자로 보면 {0}명 — 5인 이상", activeToday + highRisk.Count),
                    L.T("직원은 5명 미만인데 근로자처럼 일하는 3.3% 외주가 많은 구조는 위장고용 감독에서 보는 패턴입니다.")));
            }
        }

        // 3) 외주 계약서
        var withOrders = data.Contractors
            .Where(c => !c.Archived && data.Orders.Any(o => o.ContractorId == c.Id && o.Status != OrderStatus.Cancelled))
            .ToList();
        var missingContract = withOrders.Where(c => c.ContractSignedDate is null).ToList();
        var missingRights = withOrders.Where(c => !c.RightsIncludeDerivativeWorks).ToList();
        if (missingContract.Count > 0 || missingRights.Count > 0)
        {
            var parts = new List<string>();
            if (missingContract.Count > 0)
            {
                parts.Add(L.F("용역계약서 미등록: {0}", Names(missingContract)));
            }

            if (missingRights.Count > 0)
            {
                parts.Add(L.F("2차적저작물작성권 양도 미확인: {0}", Names(missingRights)));
            }

            alerts.Add(new Alert(Severity.Warning, L.T("외주 계약서 점검 필요"), string.Join(" / ", parts)));
        }

        // 4) 자금
        var finance = FinanceAnalyzer.Summarize(data, today);
        if (finance.Cash is null)
        {
            alerts.Add(new Alert(Severity.Info, L.T("현금 잔고를 입력하세요"), L.T("런웨이와 채용 판단에 필요합니다 (자금 화면).")));
        }
        else
        {
            if (finance.RunwayMonthsNoRevenue is { } runway && runway < settings.MinRunwayMonths)
            {
                alerts.Add(new Alert(
                    runway < 6 ? Severity.Critical : Severity.Warning,
                    L.F("매출 0 가정 런웨이 {0:0.#}개월", runway),
                    L.F("기준 {0}개월보다 짧습니다. 고정비 증가(채용)는 보류하는 편이 안전합니다.", settings.MinRunwayMonths)));
            }

            if (finance.CashDate is { } cashDate && today.DayNumber - cashDate.DayNumber > 45)
            {
                alerts.Add(new Alert(
                    Severity.Info,
                    L.T("현금 잔고 기록이 오래됐습니다"),
                    L.F("마지막 기록 {0:yyyy-MM-dd}. 런웨이 계산이 실제와 다를 수 있습니다.", cashDate)));
            }
        }

        // 5) 외주 진행
        var overdue = data.Orders.Count(o => o.IsOpen && o.DueDate is { } d && d < today);
        if (overdue > 0)
        {
            alerts.Add(new Alert(Severity.Warning, L.F("마감 지난 외주 {0}건", overdue), L.T("외주 화면에서 일정과 상태를 확인하세요.")));
        }

        var unpaid = data.Orders.Count(o =>
            o.Status == OrderStatus.Accepted
            && (o.AcceptedDate ?? o.OrderDate).AddDays(settings.UnpaidAlertDays) <= today);
        if (unpaid > 0)
        {
            alerts.Add(new Alert(
                Severity.Warning,
                L.F("검수 완료 후 미지급 {0}건", unpaid),
                L.F("검수 후 {0}일이 지났습니다. 지급하고 '지급 완료'로 바꾸세요.", settings.UnpaidAlertDays)));
        }

        // 6) 할 일
        var overdueTasks = data.Tasks.Count(t => t.IsOverdue(today));
        if (overdueTasks > 0)
        {
            alerts.Add(new Alert(Severity.Warning, L.F("마감 지난 할 일 {0}건", overdueTasks), L.T("조직·할 일 화면에서 담당자와 마감일을 확인하세요.")));
        }

        var soonTasks = data.Tasks.Count(t => t.IsOpen && t.DueDate is { } due && due >= today && due.DayNumber - today.DayNumber <= SoonTaskDays);
        if (soonTasks > 0)
        {
            alerts.Add(new Alert(Severity.Info, L.F("{0}일 안에 마감되는 할 일 {1}건", SoonTaskDays, soonTasks), L.T("조직·할 일 화면에서 진행 상황을 확인하세요.")));
        }

        // 7) 인력 투입: 투입률 합이 100%를 넘는 직원(비용은 100%로 줄여 나눕니다).
        var overloaded = ProjectCosts.PeopleLoad(data, today).Where(l => l.IsOver).ToList();
        if (overloaded.Count > 0)
        {
            alerts.Add(new Alert(
                Severity.Warning,
                L.F("투입률 합이 100%를 넘는 직원 {0}명", overloaded.Count),
                string.Join(", ", overloaded.Select(l => $"{l.Employee.Name} {l.TotalPercent}%")) +
                L.T(" — 프로젝트 화면의 인력 투입에서 비율을 고르게 맞추세요(비용은 100%로 나눠 계산합니다).")));
        }

        // 8) 프로젝트에 배정한 자금·월 예산
        var capital = ResourcePool.Capital(data, today);
        foreach (var funding in capital.Projects.Where(f => !f.Project.IsClosed && f.HasAllocation))
        {
            var usage = funding.Usage ?? 0m;
            if (funding.IsOver)
            {
                alerts.Add(new Alert(
                    Severity.Warning,
                    L.F("'{0}' 배정 자금 초과 ({1:P0})", funding.Project.Name, usage),
                    L.F("지금까지 {0:#,0}원 / 배정 {1:#,0}원. 자금을 더 배정하거나 비용을 줄이세요.", funding.Spent, funding.Allocated)));
            }
            else if (usage >= BudgetWarningRatio)
            {
                alerts.Add(new Alert(
                    Severity.Info,
                    L.F("'{0}' 배정 자금 {1:P0} 사용", funding.Project.Name, usage),
                    L.F("지금까지 {0:#,0}원 / 배정 {1:#,0}원.", funding.Spent, funding.Allocated)));
            }
        }

        var overMonthly = capital.Projects.Where(f => !f.Project.IsClosed && f.IsOverMonthly).ToList();
        if (overMonthly.Count > 0)
        {
            alerts.Add(new Alert(
                Severity.Info,
                L.F("월 예산을 넘는 프로젝트 {0}개", overMonthly.Count),
                string.Join(", ", overMonthly.Select(f => L.F("{0} 이번 달 {1:#,0}원 / 월 예산 {2:#,0}원", f.Project.Name, f.ThisMonth, f.MonthlyBudget))) +
                L.T(" — 이번 달 비용은 인건비·매달 나가는 돈 한 달 치와 이번 달에 낸 돈입니다.")));
        }

        // 9) 자금 풀: 진행 중 프로젝트에 배정하고 아직 안 쓴 돈이 현금보다 많음
        if (capital.Free is < 0 && capital.Cash is { } cash)
        {
            alerts.Add(new Alert(
                Severity.Warning,
                L.T("배정한 자금이 현금보다 많습니다"),
                L.F("현금 {0:#,0}원, 프로젝트에 배정하고 아직 안 쓴 돈 {1:#,0}원 — {2:#,0}원 모자랍니다. ", cash, capital.Committed, -capital.Free) +
                L.T("배정을 줄이거나 들어올 자금을 확인하세요.")));
        }

        // 10) 자금 출처: 들어온 돈보다 많이 배정, 사용 기한이 다가옴
        foreach (var status in ResourcePool.Sources(data).Where(s => s.IsOverAllocated))
        {
            alerts.Add(new Alert(
                Severity.Warning,
                L.F("'{0}'에서 들어온 돈보다 많이 배정했습니다", status.Source.Name),
                L.F("금액 {0:#,0}원 / 배정 {1:#,0}원. 프로젝트 화면이나 [자금 배정]에서 배정을 줄이세요.", status.Source.Amount, status.Allocated)));
        }

        var dueSources = data.FundingSources
            .Where(s => s.UseBy is { } useBy && useBy >= today && useBy.DayNumber - today.DayNumber <= ResourcePool.UseByAlertDays)
            .OrderBy(s => s.UseBy)
            .ToList();
        if (dueSources.Count > 0)
        {
            alerts.Add(new Alert(
                Severity.Info,
                L.F("사용 기한이 {0}일 안인 자금 {1}건", ResourcePool.UseByAlertDays, dueSources.Count),
                string.Join(", ", dueSources.Select(s => $"{s.Name} ({s.UseBy:yyyy-MM-dd})")) + L.T(" — 정산할 비용과 남은 돈을 확인하세요.")));
        }

        // 11) 장비·좌석: 가진 것보다 많이 배정, 갱신일이 다가옴
        var shortGear = data.Gear.Select(g => ResourcePool.Gear(data, g)).Where(g => g.IsOver).ToList();
        if (shortGear.Count > 0)
        {
            alerts.Add(new Alert(
                Severity.Warning,
                L.F("가진 것보다 많이 배정한 장비·좌석 {0}개", shortGear.Count),
                string.Join(", ", shortGear.Select(g => L.F("{0} {1}개 중 {2}개 배정", g.Item.Name, g.Item.Quantity, g.Allocated))) +
                L.T(" — 더 사거나(좌석 추가) 배정을 줄이세요.")));
        }

        var renewals = data.Gear
            .Where(g => g.RenewalDate is { } renewal && renewal >= today && renewal.DayNumber - today.DayNumber <= ResourcePool.RenewalAlertDays)
            .OrderBy(g => g.RenewalDate)
            .ToList();
        if (renewals.Count > 0)
        {
            alerts.Add(new Alert(
                Severity.Info,
                L.F("{0}일 안에 갱신일인 장비·좌석 {1}개", ResourcePool.RenewalAlertDays, renewals.Count),
                string.Join(", ", renewals.Select(g => $"{g.Name} ({g.RenewalDate:yyyy-MM-dd})")) + L.T(" — 계속 쓸지, 좌석 수가 맞는지 확인하세요.")));
        }

        return alerts.OrderByDescending(a => a.Severity).ToList();
    }

    /// <summary>며칠 안에 마감되는 할 일을 알릴지.</summary>
    public const int SoonTaskDays = 3;

    /// <summary>배정한 자금을 이만큼 쓰면 미리 알립니다.</summary>
    public const decimal BudgetWarningRatio = 0.9m;

    /// <summary>보관하지 않았고, 진행 중 발주가 있거나 최근 90일 안에 발주한 외주처.</summary>
    public static List<Contractor> ActiveContractors(StudioData data, DateOnly today)
    {
        var since = today.AddDays(-ActiveContractorDays);
        return data.Contractors
            .Where(c => !c.Archived && data.Orders.Any(o =>
                o.ContractorId == c.Id
                && o.Status != OrderStatus.Cancelled
                && (o.IsOpen || o.OrderDate >= since)))
            .ToList();
    }

    private static string Names(IEnumerable<Contractor> contractors) => string.Join(", ", contractors.Select(c => c.Name));
}
