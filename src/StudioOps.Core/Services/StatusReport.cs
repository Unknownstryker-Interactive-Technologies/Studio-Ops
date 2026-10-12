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

        sb.AppendLine($"# 인디 게임 스튜디오 운영 현황 ({today:yyyy-MM-dd} 기준)");
        sb.AppendLine();
        sb.AppendLine("## 인력");
        sb.AppendLine($"- 재직 직원 {finance.ActiveEmployees}명 (대표 제외)");
        foreach (var group in data.Employees.Where(e => e.IsEmployedOn(today)).GroupBy(e => DisplayNames.Of(e.Type)))
        {
            sb.AppendLine($"  - {group.Key} {group.Count()}명");
        }

        sb.AppendLine(headcount.HasOperatingDays
            ? $"- 상시근로자 수 평균 {headcount.Average:0.##}명 → {(headcount.IsCovered ? "5인 이상" : "5인 미만")} 사업장 (근로기준법 시행령 제7조의2 기준)"
            : "- 상시근로자 수: 산정기간에 가동일이 없음");
        sb.AppendLine($"- 월 인건비(회사 부담 총비용) {Money(finance.MonthlyStaffCost)}");
        sb.AppendLine();

        sb.AppendLine("## 외주");
        var active = AlertGenerator.ActiveContractors(data, today);
        sb.AppendLine($"- 최근 90일 안에 일한 외주처 {active.Count}곳");
        foreach (var group in active.GroupBy(c => DisplayNames.Of(c.Category)))
        {
            sb.AppendLine($"  - {group.Key} {group.Count()}곳");
        }

        var risk = active.Select(c => WorkerStatusAssessor.Assess(c.WorkerStatusFlags).Risk).ToList();
        sb.AppendLine($"- 근로자성 점검: 높음 {risk.Count(r => r == WorkerStatusRisk.High)} · 주의 {risk.Count(r => r == WorkerStatusRisk.Caution)} · 낮음 {risk.Count(r => r == WorkerStatusRisk.Low)}");
        var monthly = FinanceAnalyzer.MonthlyOutsourcing(data.Orders, lastComplete.AddMonths(-5), lastComplete);
        sb.AppendLine("- 최근 6개월 외주 발주액: " + string.Join(", ", monthly.Select(m => $"{m.Month.Month}월 {Money(m.Amount)}")));
        sb.AppendLine();

        sb.AppendLine("## 자금");
        sb.AppendLine($"- 현금 잔고 {(finance.Cash is { } cash ? Money(cash) : "기록 없음")}");
        sb.AppendLine($"- 월 소진액 {Money(finance.MonthlyBurn)} (인건비 {Money(finance.MonthlyStaffCost)} + 고정비 {Money(finance.MonthlyFixedExpenses)} + 외주 평균 {Money(finance.AverageMonthlyOutsourcing)})");
        sb.AppendLine(finance.MonthlyBurn <= 0
            ? "- 런웨이: 계산 안 함(월 소진액 0원 — 고정비·인건비 기록 없음)"
            : $"- 런웨이: 매출 0 가정 {Runway(finance.Cash, finance.RunwayMonthsNoRevenue)}, 보수적 매출 가정 {Runway(finance.Cash, finance.RunwayMonthsConservative)}");
        // 첫 매출(출시) 이전 달은 빼고 보여 줍니다.
        var revenue = FinanceAnalyzer.MonthlyRevenue(data.Revenues, lastComplete.AddMonths(-11), lastComplete)
            .SkipWhile(m => m.Amount == 0)
            .ToList();
        sb.AppendLine(revenue.Count == 0
            ? "- 최근 12개월 매출: 기록 없음(출시 전)"
            : "- 최근 매출(월별 입금액): " + string.Join(", ", revenue.Select(m => $"{m.Month} {Money(m.Amount)}")));
        sb.AppendLine();

        sb.AppendLine("## 점검 알림");
        var alerts = AlertGenerator.Generate(data, today);
        if (alerts.Count == 0)
        {
            sb.AppendLine("- 없음");
        }

        foreach (var alert in alerts)
        {
            sb.AppendLine($"- [{DisplayNames.Of(alert.Severity)}] {alert.Title}"); // 제목에는 이름이 없고, 이름이 든 상세 문구는 넣지 않음
        }

        sb.AppendLine();
        sb.AppendLine("## 30일 안의 신고·납부 기한");
        var dues = ComplianceScheduler.Generate(data, today, 30)
            .Where(d => d.Category is DueCategory.Tax or DueCategory.Insurance or DueCategory.Payroll)
            .ToList();
        if (dues.Count == 0)
        {
            sb.AppendLine("- 없음");
        }

        foreach (var due in dues)
        {
            sb.AppendLine($"- {due.Date:yyyy-MM-dd} {due.Title}");
        }

        sb.AppendLine();
        sb.AppendLine("## 판단 기준(설정값)");
        sb.AppendLine($"- 정규직 채용 조건: 매출 0 가정 런웨이 {s.MinRunwayMonths}개월 이상, 같은 병목 {s.MinBottleneckMonths}개월 이상 반복, " +
                      $"해당 직무 외주비가 정규직 총비용의 {s.OutsourcingCostRatioThreshold:P0} 이상인 달이 {s.OutsourcingConsecutiveMonths}개월 연속");
        sb.AppendLine($"- 정규직 1명 총비용 = 급여 × {s.EmployeeCostMultiplier:0.###}");
        return sb.ToString();
    }

    private static string Runway(decimal? cash, decimal? months) =>
        cash is null ? "계산 불가(현금 기록 없음)" : months is { } m ? $"{m:0.#}개월" : "제한 없음";

    private static string Money(decimal value) => $"{value:#,0}원";
}
