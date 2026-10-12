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
                "5인 이상 사업장으로 판정됩니다",
                $"최근 산정기간 평균 {headcount.Average:0.##}명. 연차휴가, 연장·야간·휴일 가산수당, 해고 제한이 적용됩니다."));
        }
        else if (activeToday >= HeadcountCalculator.Threshold)
        {
            alerts.Add(new Alert(
                Severity.Warning,
                $"재직 인원 {activeToday}명",
                "지금 인원이 유지되면 다음 산정기간부터 5인 이상 사업장으로 판정될 수 있습니다."));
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
                $"근로자성 '높음' 외주 {highRisk.Count}곳",
                $"{Names(highRisk)} — 결과물 단위 계약으로 바꾸거나 근로계약 전환을 검토하세요."));

            if (activeToday < HeadcountCalculator.Threshold && activeToday + highRisk.Count >= HeadcountCalculator.Threshold)
            {
                alerts.Add(new Alert(
                    Severity.Critical,
                    $"외주를 근로자로 보면 {activeToday + highRisk.Count}명 — 5인 이상",
                    "직원은 5명 미만인데 근로자처럼 일하는 3.3% 외주가 많은 구조는 위장고용 감독에서 보는 패턴입니다."));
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
                parts.Add($"용역계약서 미등록: {Names(missingContract)}");
            }

            if (missingRights.Count > 0)
            {
                parts.Add($"2차적저작물작성권 양도 미확인: {Names(missingRights)}");
            }

            alerts.Add(new Alert(Severity.Warning, "외주 계약서 점검 필요", string.Join(" / ", parts)));
        }

        // 4) 자금
        var finance = FinanceAnalyzer.Summarize(data, today);
        if (finance.Cash is null)
        {
            alerts.Add(new Alert(Severity.Info, "현금 잔고를 입력하세요", "런웨이와 채용 판단에 필요합니다 (자금 화면)."));
        }
        else
        {
            if (finance.RunwayMonthsNoRevenue is { } runway && runway < settings.MinRunwayMonths)
            {
                alerts.Add(new Alert(
                    runway < 6 ? Severity.Critical : Severity.Warning,
                    $"매출 0 가정 런웨이 {runway:0.#}개월",
                    $"기준 {settings.MinRunwayMonths}개월보다 짧습니다. 고정비 증가(채용)는 보류하는 편이 안전합니다."));
            }

            if (finance.CashDate is { } cashDate && today.DayNumber - cashDate.DayNumber > 45)
            {
                alerts.Add(new Alert(
                    Severity.Info,
                    "현금 잔고 기록이 오래됐습니다",
                    $"마지막 기록 {cashDate:yyyy-MM-dd}. 런웨이 계산이 실제와 다를 수 있습니다."));
            }
        }

        // 5) 외주 진행
        var overdue = data.Orders.Count(o => o.IsOpen && o.DueDate is { } d && d < today);
        if (overdue > 0)
        {
            alerts.Add(new Alert(Severity.Warning, $"마감 지난 외주 {overdue}건", "외주 화면에서 일정과 상태를 확인하세요."));
        }

        var unpaid = data.Orders.Count(o =>
            o.Status == OrderStatus.Accepted
            && (o.AcceptedDate ?? o.OrderDate).AddDays(settings.UnpaidAlertDays) <= today);
        if (unpaid > 0)
        {
            alerts.Add(new Alert(
                Severity.Warning,
                $"검수 완료 후 미지급 {unpaid}건",
                $"검수 후 {settings.UnpaidAlertDays}일이 지났습니다. 지급하고 '지급 완료'로 바꾸세요."));
        }

        return alerts.OrderByDescending(a => a.Severity).ToList();
    }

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
