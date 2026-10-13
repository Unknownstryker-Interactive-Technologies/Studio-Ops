using StudioOps.Core.Models;

namespace StudioOps.Core.Services;

public sealed record DailyHeadcount(DateOnly Date, int Count);

public sealed record HeadcountResult(
    DateOnly ReferenceDate,
    DateOnly PeriodStart,
    DateOnly PeriodEnd,
    int OperatingDays,
    int PersonDays,
    decimal Average,
    int DaysBelowThreshold,
    bool AverageMeetsThreshold,
    bool IsCovered,
    IReadOnlyList<DailyHeadcount> Days,
    string Explanation)
{
    public bool HasOperatingDays => OperatingDays > 0;

    /// <summary>평균과 최종 판정이 다른 경우(시행령 제7조의2 ②에 따라 뒤집힘).</summary>
    public bool OverriddenByDailyRule => HasOperatingDays && AverageMeetsThreshold != IsCovered;
}

/// <summary>
/// 상시근로자 수 산정 (근로기준법 시행령 제7조의2 ①·②).
/// <para>① 법 적용 사유 발생일 전 1개월(사업 성립 후 1개월 미만이면 성립일 이후) 동안 사용한
/// 근로자 연인원 ÷ 같은 기간 가동일수.</para>
/// <para>② 일별 근로자 수가 기준(5명)에 못 미친 날이 가동일수의 1/2 미만이면 적용 사업장으로,
/// 1/2 이상이면 적용 사업장이 아닌 것으로 봅니다(평균 결과보다 우선).</para>
/// </summary>
public static class HeadcountCalculator
{
    public const int Threshold = 5;

    /// <summary>산정기간: 기준일 전 1개월 ~ 기준일 전날. 사업 개시일이 그 안이면 개시일부터.</summary>
    public static (DateOnly Start, DateOnly End) GetPeriod(DateOnly referenceDate, DateOnly? foundedDate)
    {
        var end = referenceDate.AddDays(-1);
        var start = referenceDate.AddMonths(-1);
        if (foundedDate is { } founded && founded > start)
        {
            start = founded;
        }

        return (start, end);
    }

    /// <param name="extraWorkersPerDay">가정 시나리오: 매 가동일에 더할 인원(예: 근로자성이 높은 외주 인원).</param>
    public static HeadcountResult Calculate(
        IEnumerable<Employee> employees,
        DateOnly referenceDate,
        OperatingCalendar calendar,
        DateOnly? foundedDate = null,
        int extraWorkersPerDay = 0,
        int threshold = Threshold)
    {
        var staff = employees.ToList();
        var (start, end) = GetPeriod(referenceDate, foundedDate);

        var days = new List<DailyHeadcount>();
        for (var d = start; d <= end; d = d.AddDays(1))
        {
            if (!calendar.IsOperatingDay(d))
            {
                continue;
            }

            var count = staff.Count(e => e.IsEmployedOn(d)) + Math.Max(0, extraWorkersPerDay);
            days.Add(new DailyHeadcount(d, count));
        }

        var operatingDays = days.Count;
        var personDays = days.Sum(x => x.Count);
        var below = days.Count(x => x.Count < threshold);
        var average = operatingDays == 0 ? 0m : Math.Round((decimal)personDays / operatingDays, 2);
        var averageMeets = operatingDays > 0 && average >= threshold;

        // ②: 미달 일수가 가동일수의 1/2 미만이면 적용, 1/2 이상이면 미적용.
        var covered = operatingDays > 0 && below * 2 < operatingDays;

        var explanation = BuildExplanation(start, end, operatingDays, personDays, average, below, averageMeets, covered, threshold);

        return new HeadcountResult(
            referenceDate, start, end, operatingDays, personDays, average, below, averageMeets, covered, days, explanation);
    }

    private static string BuildExplanation(
        DateOnly start, DateOnly end, int operatingDays, int personDays, decimal average,
        int below, bool averageMeets, bool covered, int threshold)
    {
        if (operatingDays == 0)
        {
            return L.F("산정기간 {0:yyyy-MM-dd} ~ {1:yyyy-MM-dd}에 가동일이 없어 계산할 수 없습니다. ", start, end) +
                   L.T("영업 요일·휴무일 설정이나 사업 개시일을 확인하세요.");
        }

        var lines = new List<string>
        {
            L.F("산정기간 {0:yyyy-MM-dd} ~ {1:yyyy-MM-dd}, 가동일 {2}일", start, end, operatingDays),
            L.F("연인원 {0}명 ÷ 가동일 {1}일 = 평균 {2:0.##}명", personDays, operatingDays, average),
            L.F("{0}명 미만이었던 날 {1}일 / {2}일 ", threshold, below, operatingDays) +
            (below * 2 < operatingDays ? L.T("(절반 미만)") : L.T("(절반 이상)")),
        };

        if (averageMeets != covered)
        {
            lines.Add(covered
                ? L.F("평균은 {0}명 미만이지만, 미달한 날이 가동일의 절반 미만이라 {1}인 이상으로 봅니다 (시행령 제7조의2 ②).", threshold, threshold)
                : L.F("평균은 {0}명 이상이지만, 미달한 날이 가동일의 절반 이상이라 {1}인 미만으로 봅니다 (시행령 제7조의2 ②).", threshold, threshold));
        }

        lines.Add(covered ? L.F("→ {0}인 이상 사업장", threshold) : L.F("→ {0}인 미만 사업장", threshold));
        return string.Join(Environment.NewLine, lines);
    }
}
