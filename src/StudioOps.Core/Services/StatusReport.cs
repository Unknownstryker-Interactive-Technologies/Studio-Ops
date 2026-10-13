using System.Text;
using StudioOps.Core.Models;

namespace StudioOps.Core.Services;

/// <summary>
/// LLM(예: Claude)에 붙여 넣고 상담할 수 있는 운영 현황 요약(Markdown).
/// 사람 이름은 넣지 않고 숫자·건수만 담습니다.
/// </summary>
public static class StatusReport
{
    public static string Build(StudioData data, DateOnly today)
    {
        var s = data.Settings;
        var finance = FinanceAnalyzer.Summarize(data, today);
        var headcount = HeadcountCalculator.Calculate(data.Employees, today, OperatingCalendar.From(s), s.FoundedDate);
        var lastComplete = YearMonth.From(today).AddMonths(-1);
        var sb = new StringBuilder();

        sb.AppendLine(L.F("# 인디 게임 스튜디오 운영 현황 ({0:yyyy-MM-dd} 기준)", today));
        sb.AppendLine();
        sb.AppendLine(L.T("## 인력"));
        sb.AppendLine(L.F("- 재직 직원 {0}명 (대표 제외)", finance.ActiveEmployees));
        foreach (var group in data.Employees.Where(e => e.IsEmployedOn(today)).GroupBy(e => DisplayNames.Of(e.Type)))
        {
            sb.AppendLine(L.F("  - {0} {1}명", group.Key, group.Count()));
        }

        sb.AppendLine(headcount.HasOperatingDays
            ? headcount.IsCovered
                ? L.F("- 상시근로자 수 평균 {0:0.##}명 → 5인 이상 사업장 (근로기준법 시행령 제7조의2 기준)", headcount.Average)
                : L.F("- 상시근로자 수 평균 {0:0.##}명 → 5인 미만 사업장 (근로기준법 시행령 제7조의2 기준)", headcount.Average)
            : L.T("- 상시근로자 수: 산정기간에 가동일이 없음"));
        sb.AppendLine(L.F("- 월 인건비(회사 부담 총비용) {0}", Money(finance.MonthlyStaffCost)));
        sb.AppendLine();

        sb.AppendLine(L.T("## 외주"));
        var active = AlertGenerator.ActiveContractors(data, today);
        sb.AppendLine(L.F("- 최근 90일 안에 일한 외주처 {0}곳", active.Count));
        foreach (var group in active.GroupBy(c => DisplayNames.Of(c.Category)))
        {
            sb.AppendLine(L.F("  - {0} {1}곳", group.Key, group.Count()));
        }

        var risk = active.Select(c => WorkerStatusAssessor.Assess(c.WorkerStatusFlags).Risk).ToList();
        sb.AppendLine(L.F("- 근로자성 점검: 높음 {0} · 주의 {1} · 낮음 {2}", risk.Count(r => r == WorkerStatusRisk.High), risk.Count(r => r == WorkerStatusRisk.Caution), risk.Count(r => r == WorkerStatusRisk.Low)));
        var monthly = FinanceAnalyzer.MonthlyOutsourcing(data.Orders, lastComplete.AddMonths(-5), lastComplete);
        sb.AppendLine(L.T("- 최근 6개월 외주 발주액: ") + string.Join(", ", monthly.Select(m => $"{m.Month.ToShortDisplay()} {Money(m.Amount)}")));
        sb.AppendLine();

        sb.AppendLine(L.T("## 자금"));
        sb.AppendLine(L.F("- 현금 잔고 {0}", (finance.Cash is { } cash ? Money(cash) : L.T("기록 없음"))));
        sb.AppendLine(L.F("- 월 소진액 {0} (인건비 {1} + 고정비 {2} + 외주 평균 {3})", Money(finance.MonthlyBurn), Money(finance.MonthlyStaffCost), Money(finance.MonthlyFixedExpenses), Money(finance.AverageMonthlyOutsourcing)));
        sb.AppendLine(finance.MonthlyBurn <= 0
            ? L.T("- 런웨이: 계산 안 함(월 소진액 0원 — 고정비·인건비 기록 없음)")
            : L.F("- 런웨이: 매출 0 가정 {0}, 보수적 매출 가정 {1}", Runway(finance.Cash, finance.RunwayMonthsNoRevenue), Runway(finance.Cash, finance.RunwayMonthsConservative)));
        // 첫 매출(출시) 이전 달은 빼고 보여 줍니다.
        var revenue = FinanceAnalyzer.MonthlyRevenue(data.Revenues, lastComplete.AddMonths(-11), lastComplete)
            .SkipWhile(m => m.Amount == 0)
            .ToList();
        sb.AppendLine(revenue.Count == 0
            ? L.T("- 최근 12개월 매출: 기록 없음(출시 전)")
            : L.T("- 최근 매출(월별 입금액): ") + string.Join(", ", revenue.Select(m => $"{m.Month} {Money(m.Amount)}")));
        sb.AppendLine();

        var activeProjects = data.Projects.Where(p => !p.IsClosed).ToList();
        if (activeProjects.Count > 0)
        {
            sb.AppendLine(L.T("## 프로젝트 (이번 달 비용은 지금 기준 한 달 치, 누적은 시작일부터)"));
            var current = ProjectCosts.CurrentMonth(data, today).ToDictionary(c => c.ProjectId ?? Guid.Empty);
            foreach (var project in activeProjects)
            {
                var now = current[project.Id];
                var spent = ProjectCosts.SpentToDate(data, project, today);
                var allocated = ResourcePool.Allocated(data, project.Id);
                var budget = (allocated > 0 ? L.F(", 배정 자금 {0} 중 {1:P0} 사용", Money(allocated), spent.Total.Total / allocated) : "") +
                             (project.MonthlyBudget is > 0 ? L.F(", 월 예산 {0}", Money(project.MonthlyBudget.Value)) : "");
                var launch = project.LaunchDate is { } l
                    ? l > today ? L.F(", 출시 예정 {0:yyyy-MM-dd}", l) : L.F(", 출시 {0:yyyy-MM-dd}", l)
                    : "";
                sb.AppendLine(L.F("- {0}: {1}{2}, 엔진 {3}", project.Name, DisplayNames.Of(project.Stage), launch, DisplayNames.Of(project.Engine)));
                sb.AppendLine(L.F("  - 이번 달 {0} (투입 {1:0.#}명분 · 인건비 {2} · 외주 {3} · 그 밖의 비용 {4})", Money(now.Total), now.Fte, Money(now.Staff), Money(now.Outsourcing), Money(now.Recurring + now.OneOff)));
                sb.AppendLine(L.F("  - 누적 {0} (개발비 {1} · 운영비 {2}){3}, 연결된 매출 {4}", Money(spent.Total.Total), Money(spent.Total.Development), Money(spent.Total.Operation), budget, Money(spent.Revenue)));
            }

            var common = current[Guid.Empty];
            sb.AppendLine(L.F("- 회사 공통(프로젝트 미지정): 이번 달 {0}", Money(common.Total)));
            sb.AppendLine();
        }

        // 자원 풀: 사람 이름·외주처 이름 없이 수와 금액만.
        var people = ResourcePool.People(data, today);
        var capital = ResourcePool.Capital(data, today);
        var hasCapital = data.CapitalAllocations.Count > 0 || data.FundingSources.Count > 0;
        if (people.People > 0 || hasCapital || data.ContractorAssignments.Count > 0 || data.Gear.Count > 0)
        {
            sb.AppendLine(L.T("## 자원 배정 (회사 전체 풀)"));
            if (people.People > 0)
            {
                sb.AppendLine(L.F("- 인력: 재직 {0}명 중 프로젝트에 {1:0.#}명분 배정, 여유 {2:0.#}명분", people.People, people.AllocatedFte, people.FreeFte) +
                              (people.OverCount > 0 ? L.F(", 100% 넘게 배정된 사람 {0}명", people.OverCount) : ""));
            }

            if (hasCapital)
            {
                var free = capital.Free is { } f ? L.F(", 배정 안 한 돈 {0}", Money(f)) : "";
                sb.AppendLine(L.F("- 자금: 진행 중 프로젝트에 배정 {0}, 그중 아직 안 쓴 돈 {1}{2}", Money(capital.TotalAllocated), Money(capital.Committed), free));
            }

            foreach (var group in ResourcePool.Sources(data).GroupBy(s => s.Source.Kind))
            {
                sb.AppendLine(L.F("- 자금 출처({0}) {1}건: {2}, 프로젝트에 배정 {3}",
                    DisplayNames.Of(group.Key), group.Count(), Money(group.Sum(s => s.Source.Amount)), Money(group.Sum(s => s.Allocated))));
            }

            if (data.ContractorAssignments.Count > 0)
            {
                sb.AppendLine(L.F("- 외주 인력: 외주처 {0}곳을 프로젝트에 {1}건 배정",
                    data.ContractorAssignments.Select(a => a.ContractorId).Distinct().Count(), data.ContractorAssignments.Count));
            }

            if (data.Gear.Count > 0)
            {
                var gear = data.Gear.Select(g => ResourcePool.Gear(data, g)).ToList();
                sb.AppendLine(L.F("- 장비·툴 좌석: {0}종 {1}개 중 {2}개 배정", gear.Count, gear.Sum(g => g.Item.Quantity), gear.Sum(g => g.Allocated)) +
                              (gear.Any(g => g.IsOver) ? L.F(", 부족 {0}종", gear.Count(g => g.IsOver)) : ""));
            }

            sb.AppendLine();
        }

        if (data.Tasks.Count > 0)
        {
            var open = data.Tasks.Where(t => t.IsOpen).ToList();
            sb.AppendLine(L.T("## 할 일"));
            sb.AppendLine(L.F("- 열린 할 일 {0}건 (진행 중 {1} · 보류 {2})", open.Count, open.Count(t => t.Status == WorkStatus.InProgress), open.Count(t => t.Status == WorkStatus.OnHold)));
            sb.AppendLine(L.F("- 마감 지남 {0}건 · 7일 안에 마감 {1}건", open.Count(t => t.IsOverdue(today)), open.Count(t => t.DueDate is { } d && d >= today && d.DayNumber - today.DayNumber <= 7)));
            sb.AppendLine(L.F("- 팀 {0}개, 담당자 없는 열린 할 일 {1}건", data.Teams.Count, open.Count(t => t.AssigneeId is null)));
            sb.AppendLine();
        }

        sb.AppendLine(L.T("## 점검 알림"));
        var alerts = AlertGenerator.Generate(data, today);
        if (alerts.Count == 0)
        {
            sb.AppendLine(L.T("- 없음"));
        }

        foreach (var alert in alerts)
        {
            sb.AppendLine($"- [{DisplayNames.Of(alert.Severity)}] {alert.Title}"); // 제목에는 이름이 없고, 이름이 든 상세 문구는 넣지 않음
        }

        sb.AppendLine();
        sb.AppendLine(L.T("## 30일 안의 신고·납부 기한"));
        var dues = ComplianceScheduler.Generate(data, today, 30)
            .Where(d => d.Category is DueCategory.Tax or DueCategory.Insurance or DueCategory.Payroll)
            .ToList();
        if (dues.Count == 0)
        {
            sb.AppendLine(L.T("- 없음"));
        }

        foreach (var due in dues)
        {
            sb.AppendLine($"- {due.Date:yyyy-MM-dd} {due.Title}");
        }

        sb.AppendLine();
        sb.AppendLine(L.T("## 판단 기준(설정값)"));
        sb.AppendLine(L.F("- 정규직 채용 조건: 매출 0 가정 런웨이 {0}개월 이상, 같은 병목 {1}개월 이상 반복, 해당 직무 외주비가 정규직 총비용의 {2:P0} 이상인 달이 {3}개월 연속",
            s.MinRunwayMonths, s.MinBottleneckMonths, s.OutsourcingCostRatioThreshold, s.OutsourcingConsecutiveMonths));
        sb.AppendLine(L.F("- 정규직 1명 총비용 = 급여 × {0:0.###}", s.EmployeeCostMultiplier));
        return sb.ToString();
    }

    private static string Runway(decimal? cash, decimal? months) =>
        cash is null ? L.T("계산 불가(현금 기록 없음)") : months is { } m ? L.F("{0:0.#}개월", m) : L.T("제한 없음");

    private static string Money(decimal value) => L.F("{0:#,0}원", value);
}
