namespace StudioOps.Core.Services;

public sealed record WorkerStatusIndicator(string Id, string Text, bool IsCore);

public enum WorkerStatusRisk
{
    Low,
    Caution,
    High,
}

public sealed record WorkerStatusAssessment(WorkerStatusRisk Risk, int CoreCount, int TotalCount)
{
    public string Label => Risk switch
    {
        WorkerStatusRisk.High => L.T("높음"),
        WorkerStatusRisk.Caution => L.T("주의"),
        _ => L.T("낮음"),
    };
}

/// <summary>
/// 외주(프리랜서) 계약의 근로자성 자가 점검.
/// 판례가 보는 요소(업무 내용 결정, 지휘·감독, 근무시간·장소 구속, 고정급, 도구 소유,
/// 대체 가능성, 계속성·전속성 등)를 체크리스트로 옮긴 것으로, 법적 판단이 아니라
/// 위험 신호를 미리 보기 위한 도구입니다.
/// </summary>
public static class WorkerStatusAssessor
{
    private static readonly PerLanguage<IReadOnlyList<WorkerStatusIndicator>> IndicatorsByLanguage = new(CreateIndicators);

    /// <summary>점검 항목(화면 언어로).</summary>
    public static IReadOnlyList<WorkerStatusIndicator> Indicators => IndicatorsByLanguage.Value;

    private static IReadOnlyList<WorkerStatusIndicator> CreateIndicators() => new[]
    {
        new WorkerStatusIndicator("fixed-hours", L.T("근무시간(출퇴근 시간)을 회사가 정한다"), true),
        new WorkerStatusIndicator("fixed-place", L.T("근무 장소를 회사가 지정한다 (사무실 출근 등)"), true),
        new WorkerStatusIndicator("supervision", L.T("결과물이 아니라 작업 과정을 상시 지시·감독한다"), true),
        new WorkerStatusIndicator("fixed-pay", L.T("결과물과 관계없이 매월 고정액을 지급한다"), true),
        new WorkerStatusIndicator("rules", L.T("근태 보고·정기 회의 참석 등 직원과 같은 규율을 적용한다"), true),
        new WorkerStatusIndicator("task-assign", L.T("업무 내용을 그때그때 회사가 정해 준다 (결과물 단위 계약이 아님)"), false),
        new WorkerStatusIndicator("company-tools", L.T("회사 장비·계정·툴로 작업한다"), false),
        new WorkerStatusIndicator("no-substitute", L.T("다른 사람에게 맡기거나 대신 수행시킬 수 없다"), false),
        new WorkerStatusIndicator("exclusive", L.T("다른 회사 일을 할 수 없거나 사실상 우리 일만 한다"), false),
        new WorkerStatusIndicator("long-term", L.T("계약을 반복 갱신하며 6개월 이상 계속 일한다"), false),
    };

    public static WorkerStatusAssessment Assess(IEnumerable<string> checkedIds)
    {
        var set = new HashSet<string>(checkedIds);
        var matched = Indicators.Where(i => set.Contains(i.Id)).ToList();
        var core = matched.Count(i => i.IsCore);
        var total = matched.Count;

        var risk = core >= 2 || total >= 5
            ? WorkerStatusRisk.High
            : core >= 1 || total >= 2
                ? WorkerStatusRisk.Caution
                : WorkerStatusRisk.Low;

        return new WorkerStatusAssessment(risk, core, total);
    }
}
