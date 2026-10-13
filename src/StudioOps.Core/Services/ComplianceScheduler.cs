using StudioOps.Core.Models;

namespace StudioOps.Core.Services;

public sealed record DueItem(
    DateOnly Date,
    string Title,
    string Detail,
    DueCategory Category,
    Severity Severity,
    Guid? ReminderId = null,
    Guid? OrderId = null);

/// <summary>
/// 신고·납부 기한과 인력·외주 일정을 데이터에서 만들어 냅니다.
/// 기한이 토·일요일이나 공휴일이면 다음 영업일로 계산합니다.
/// <list type="bullet">
/// <item>원천세 신고·납부(지방소득세 포함): 지급한 달의 다음 달 10일. 반기별 납부 승인 시 7월 10일·1월 10일.</item>
/// <item>사업소득 간이지급명세서: 지급한 달의 다음 달 말일.</item>
/// <item>근로소득 간이지급명세서: 2026년 지급분까지 반기(7월 말·1월 말), 2027년 지급분부터 다음 달 말일.</item>
/// <item>4대보험료 납부: 다음 달 10일.</item>
/// </list>
/// </summary>
public static class ComplianceScheduler
{
    private const int LookBackMonths = 13;

    public static IReadOnlyList<DueItem> Generate(StudioData data, DateOnly today, int? windowDays = null)
    {
        var settings = data.Settings;
        var calendar = OperatingCalendar.From(settings);
        var horizon = today.AddDays(Math.Max(1, windowDays ?? settings.AlertWindowDays));

        var items = new List<DueItem>();
        var payMonths = BuildPayMonths(data, today, horizon);

        AddWithholding(items, payMonths, settings, calendar, today, horizon);
        AddSimplifiedStatements(items, payMonths, calendar, today, horizon);
        AddPayrollAndInsurance(items, payMonths, settings, calendar, today, horizon);
        AddStaffEvents(items, data, today, horizon);
        AddOutsourcingEvents(items, data, today, horizon);
        AddReminders(items, data, today, horizon);

        return items
            .OrderBy(i => i.Date)
            .ThenByDescending(i => i.Severity)
            .ThenBy(i => i.Title, StringComparer.Ordinal)
            .ToList();
    }

    // ── 기한 규칙 ────────────────────────────────────────────────────

    public static DateOnly WithholdingDueRaw(YearMonth paidMonth, bool semiAnnual)
    {
        if (!semiAnnual)
        {
            return paidMonth.AddMonths(1).DayClamped(10);
        }

        return paidMonth.Month <= 6
            ? new DateOnly(paidMonth.Year, 7, 10)
            : new DateOnly(paidMonth.Year + 1, 1, 10);
    }

    public static DateOnly BusinessIncomeStatementDueRaw(YearMonth paidMonth) => paidMonth.AddMonths(1).LastDay;

    public static DateOnly WageStatementDueRaw(YearMonth paidMonth)
    {
        if (paidMonth.Year >= 2027)
        {
            return paidMonth.AddMonths(1).LastDay;
        }

        return paidMonth.Month <= 6
            ? new DateOnly(paidMonth.Year, 7, 31)
            : new DateOnly(paidMonth.Year + 1, 1, 31);
    }

    public static DateOnly InsuranceDueRaw(YearMonth month) => month.AddMonths(1).DayClamped(10);

    // ── 월별 지급 집계 ───────────────────────────────────────────────

    private sealed record PayMonth(
        YearMonth Month,
        int PayrollHeadcount,
        int BusinessIncomeCount,
        decimal BusinessIncomeGross,
        decimal IncomeTax,
        decimal LocalTax);

    private static List<PayMonth> BuildPayMonths(StudioData data, DateOnly today, DateOnly horizon)
    {
        // 개인(인적용역 사업소득) 지급분: 지급할 때 기록한 유형·세액을 기준으로 봅니다.
        var paidIndividual = data.Orders
            .Where(o => o.Status == OrderStatus.Paid && o.PaidDate is not null)
            .Select(o => (Order: o, Payment: PaymentCalculator.Resolve(o, data)))
            .Where(x => x.Payment?.Kind == ContractorKind.Individual)
            .Select(x => (x.Order, Payment: x.Payment!))
            .ToList();

        var result = new List<PayMonth>();
        var from = YearMonth.From(today).AddMonths(-LookBackMonths);
        var to = YearMonth.From(horizon);
        foreach (var month in YearMonth.Range(from, to))
        {
            // 그 달에 하루라도 재직했다면 급여(마지막 달 급여 포함)·원천세 대상입니다.
            var headcount = data.Employees.Count(e => e.IsEmployedDuring(month.FirstDay, month.LastDay));

            var paid = paidIndividual.Where(x => month.Contains(x.Order.PaidDate!.Value)).ToList();
            if (headcount > 0 || paid.Count > 0)
            {
                result.Add(new PayMonth(
                    month,
                    headcount,
                    paid.Count,
                    paid.Sum(x => x.Payment.Gross),
                    paid.Sum(x => x.Payment.IncomeTax),
                    paid.Sum(x => x.Payment.LocalIncomeTax)));
            }
        }

        return result;
    }

    private static void AddWithholding(
        List<DueItem> items, List<PayMonth> months, StudioSettings settings, OperatingCalendar calendar,
        DateOnly today, DateOnly horizon)
    {
        var groups = months
            .GroupBy(m => calendar.OnOrNextBusinessDay(WithholdingDueRaw(m.Month, settings.SemiAnnualWithholding)))
            .Where(g => g.Key >= today && g.Key <= horizon);

        foreach (var group in groups)
        {
            var parts = new List<string>();
            foreach (var m in group.OrderBy(x => x.Month))
            {
                var pieces = new List<string>();
                if (m.PayrollHeadcount > 0)
                {
                    pieces.Add(L.F("근로소득 {0}명", m.PayrollHeadcount));
                }

                if (m.BusinessIncomeCount > 0)
                {
                    pieces.Add(L.F("사업소득 {0}건(소득세 {1}·지방소득세 {2})", m.BusinessIncomeCount, Money(m.IncomeTax), Money(m.LocalTax)));
                }

                parts.Add(L.F("{0} 지급분: {1}", m.Month.ToDisplay(), string.Join(", ", pieces)));
            }

            items.Add(new DueItem(
                group.Key,
                L.T("원천세 신고·납부 (지방소득세 포함)"),
                string.Join(" / ", parts),
                DueCategory.Tax,
                SeverityByDays(group.Key, today)));
        }
    }

    private static void AddSimplifiedStatements(
        List<DueItem> items, List<PayMonth> months, OperatingCalendar calendar, DateOnly today, DateOnly horizon)
    {
        foreach (var m in months.Where(x => x.BusinessIncomeCount > 0))
        {
            var due = calendar.OnOrNextBusinessDay(BusinessIncomeStatementDueRaw(m.Month));
            if (due >= today && due <= horizon)
            {
                items.Add(new DueItem(
                    due,
                    L.T("간이지급명세서 제출 (사업소득)"),
                    L.F("{0} 지급분 {1}건 · 지급액 합계 {2}", m.Month.ToDisplay(), m.BusinessIncomeCount, Money(m.BusinessIncomeGross)),
                    DueCategory.Tax,
                    SeverityByDays(due, today)));
            }
        }

        var wageGroups = months
            .Where(x => x.PayrollHeadcount > 0)
            .GroupBy(x => calendar.OnOrNextBusinessDay(WageStatementDueRaw(x.Month)))
            .Where(g => g.Key >= today && g.Key <= horizon);

        foreach (var group in wageGroups)
        {
            var ordered = group.OrderBy(x => x.Month).ToList();
            var range = ordered.Count == 1
                ? ordered[0].Month.ToDisplay()
                : $"{ordered[0].Month.ToDisplay()} ~ {ordered[^1].Month.ToDisplay()}";
            items.Add(new DueItem(
                group.Key,
                L.T("간이지급명세서 제출 (근로소득)"),
                L.F("{0} 지급분", range),
                DueCategory.Tax,
                SeverityByDays(group.Key, today)));
        }
    }

    private static void AddPayrollAndInsurance(
        List<DueItem> items, List<PayMonth> months, StudioSettings settings, OperatingCalendar calendar,
        DateOnly today, DateOnly horizon)
    {
        foreach (var m in months.Where(x => x.PayrollHeadcount > 0))
        {
            var payday = m.Month.DayClamped(settings.PayDay);
            if (payday >= today && payday <= horizon)
            {
                items.Add(new DueItem(
                    payday,
                    L.T("급여 지급 · 임금명세서 교부"),
                    L.F("지급 대상 {0}명 · 임금명세서는 5인 미만 사업장도 교부 의무가 있습니다.", m.PayrollHeadcount),
                    DueCategory.Payroll,
                    SeverityByDays(payday, today)));
            }

            var insuranceDue = calendar.OnOrNextBusinessDay(InsuranceDueRaw(m.Month));
            if (insuranceDue >= today && insuranceDue <= horizon)
            {
                items.Add(new DueItem(
                    insuranceDue,
                    L.T("4대보험료 납부"),
                    L.F("{0}분 · 대상 {1}명", m.Month.ToDisplay(), m.PayrollHeadcount),
                    DueCategory.Insurance,
                    SeverityByDays(insuranceDue, today)));
            }
        }
    }

    private static void AddStaffEvents(List<DueItem> items, StudioData data, DateOnly today, DateOnly horizon)
    {
        foreach (var e in data.Employees)
        {
            if (e.ProbationEndDate is { } probation && probation >= today && probation <= horizon && e.IsEmployedOn(probation))
            {
                items.Add(new DueItem(
                    probation,
                    L.F("수습 종료 — {0}", e.Name),
                    L.T("본채용 여부를 평가 기록과 함께 결정하세요."),
                    DueCategory.Staff,
                    SeverityByDays(probation, today, warnWithinDays: 7)));
            }

            if (e.ContractEndDate is { } contractEnd && contractEnd >= today && contractEnd <= horizon && e.IsEmployedOn(contractEnd))
            {
                items.Add(new DueItem(
                    contractEnd,
                    L.F("계약 종료 — {0}", e.Name),
                    L.T("갱신 여부를 미리 정해 서면으로 알리세요."),
                    DueCategory.Staff,
                    SeverityByDays(contractEnd, today, warnWithinDays: 14)));
            }

            var anniversary = e.StartDate.AddYears(1);
            if (anniversary >= today && anniversary <= horizon && e.IsEmployedOn(anniversary))
            {
                items.Add(new DueItem(
                    anniversary,
                    L.F("근속 1년 — {0}", e.Name),
                    L.T("계속근로 1년 이상(4주 평균 주 15시간 이상)이면 퇴직금 지급 대상이 됩니다."),
                    DueCategory.Staff,
                    Severity.Info));
            }
        }
    }

    private static void AddOutsourcingEvents(List<DueItem> items, StudioData data, DateOnly today, DateOnly horizon)
    {
        var settings = data.Settings;
        foreach (var order in data.Orders)
        {
            var contractor = data.FindContractor(order.ContractorId);
            var who = contractor?.Name ?? L.T("(삭제된 외주처)");

            if (order.IsOpen && order.DueDate is { } due)
            {
                if (due < today)
                {
                    items.Add(new DueItem(
                        due,
                        L.F("외주 마감 지남 — {0}", order.Title),
                        L.F("{0} · 마감 {1:yyyy-MM-dd} ({2}일 지남)", who, due, today.DayNumber - due.DayNumber),
                        DueCategory.Outsourcing,
                        Severity.Critical,
                        OrderId: order.Id));
                }
                else if (due <= horizon)
                {
                    items.Add(new DueItem(
                        due,
                        L.F("외주 마감 — {0}", order.Title),
                        $"{who} · {DisplayNames.Of(order.Status)}",
                        DueCategory.Outsourcing,
                        SeverityByDays(due, today),
                        OrderId: order.Id));
                }
            }

            if (order.Status == OrderStatus.Accepted)
            {
                var accepted = order.AcceptedDate ?? order.OrderDate;
                var alertDate = accepted.AddDays(Math.Max(0, settings.UnpaidAlertDays));
                if (alertDate <= horizon)
                {
                    var overdue = alertDate <= today;
                    var net = contractor is null
                        ? order.Amount
                        : PaymentCalculator.Calculate(order, contractor, settings).NetPayable;
                    items.Add(new DueItem(
                        overdue ? today : alertDate,
                        overdue ? L.F("검수 완료 후 미지급 — {0}", order.Title) : L.F("지급 예정 — {0}", order.Title),
                        L.F("{0} · 검수 {1:yyyy-MM-dd} · 실지급액 {2}", who, accepted, Money(net)),
                        DueCategory.Outsourcing,
                        overdue ? Severity.Warning : Severity.Info,
                        OrderId: order.Id));
                }
            }
        }
    }

    private static void AddReminders(List<DueItem> items, StudioData data, DateOnly today, DateOnly horizon)
    {
        foreach (var r in data.Reminders.Where(r => !r.Done && r.Date <= horizon))
        {
            var severity = r.Date < today ? Severity.Critical : SeverityByDays(r.Date, today);
            items.Add(new DueItem(r.Date, r.Title, r.Note, DueCategory.Reminder, severity, ReminderId: r.Id));
        }
    }

    private static Severity SeverityByDays(DateOnly date, DateOnly today, int warnWithinDays = 3) =>
        date < today
            ? Severity.Critical
            : date.DayNumber - today.DayNumber <= warnWithinDays ? Severity.Warning : Severity.Info;

    private static string Money(decimal value) => L.F("{0:#,0}원", value);
}
