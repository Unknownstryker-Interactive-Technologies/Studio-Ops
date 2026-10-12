using StudioOps.Core.Models;

namespace StudioOps.Core.Services;

public sealed record HiringInput(
    string Role,
    decimal MonthlySalary,
    ContractorCategory? RelatedCategory,
    int BottleneckMonths,
    bool CannotSolveWithOutsourcingOrTools);

public sealed record GateResult(string Title, bool Passed, string Detail);

public sealed record HiringEvaluation(
    decimal NewHireMonthlyCost,
    decimal BurnAfterHire,
    decimal? RunwayAfterHire,
    IReadOnlyList<GateResult> Gates,
    IReadOnlyList<string> Notes,
    IReadOnlyList<MonthAmount> OutsourcingSeries,
    decimal OutsourcingThreshold,
    int ConsecutiveMonthsOverThreshold)
{
    public int PassedCount => Gates.Count(g => g.Passed);
    public bool AllPassed => Gates.Count > 0 && Gates.All(g => g.Passed);
}

/// <summary>
/// 정규직 채용 3조건 점검.
/// <list type="number">
/// <item>채용 후에도 매출 0 가정으로 최소 개월(기본 18) 이상 버틸 현금</item>
/// <item>같은 병목이 최소 개월(기본 2) 이상 반복되고 외주·툴로 풀리지 않음</item>
/// <item>그 직무 외주비가 정규직 1명 총비용의 일정 비율(기본 60%) 이상인 달이 연속(기본 6개월)</item>
/// </list>
/// </summary>
public static class HiringGateEvaluator
{
    public static HiringEvaluation Evaluate(StudioData data, HiringInput input, DateOnly asOf)
    {
        var settings = data.Settings;
        var finance = FinanceAnalyzer.Summarize(data, asOf);
        var newHireCost = FinanceAnalyzer.EmployeeMonthlyCost(input.MonthlySalary, settings);
        var burnAfter = finance.MonthlyBurn + newHireCost;
        var runwayAfter = finance.Cash is { } cash ? FinanceAnalyzer.Runway(cash, burnAfter) : null;

        var gates = new List<GateResult>
        {
            RunwayGate(finance, burnAfter, runwayAfter, settings),
            BottleneckGate(input, settings),
        };

        var lastComplete = YearMonth.From(asOf).AddMonths(-1);
        var months = Math.Max(1, settings.OutsourcingConsecutiveMonths);
        var threshold = Math.Round(newHireCost * settings.OutsourcingCostRatioThreshold, 0);
        IReadOnlyList<MonthAmount> series = Array.Empty<MonthAmount>();
        var consecutive = 0;

        if (input.RelatedCategory is { } category)
        {
            var contractorIds = data.Contractors.Where(c => c.Category == category).Select(c => c.Id).ToHashSet();
            series = FinanceAnalyzer.MonthlyOutsourcing(
                data.Orders, lastComplete.AddMonths(-(months - 1)), lastComplete, o => contractorIds.Contains(o.ContractorId));

            for (var i = series.Count - 1; i >= 0 && threshold > 0 && series[i].Amount >= threshold; i--)
            {
                consecutive++;
            }

            var passed = threshold > 0 && consecutive >= months;
            gates.Add(new GateResult(
                "외주비가 정규직 비용을 넘어섬",
                passed,
                $"{DisplayNames.Of(category)} 외주비가 기준(월 {Money(threshold)} = 정규직 총비용의 {settings.OutsourcingCostRatioThreshold:P0}) " +
                $"이상인 달이 최근 {consecutive}개월 연속 (필요: {months}개월)."));
        }
        else
        {
            gates.Add(new GateResult(
                "외주비가 정규직 비용을 넘어섬",
                false,
                "관련 외주 분야를 고르면 실제 발주 기록으로 계산합니다. 외주로 맡겨 본 적 없는 직무라면 먼저 외주로 수요를 확인하세요."));
        }

        return new HiringEvaluation(
            newHireCost, burnAfter, runwayAfter, gates, BuildNotes(data, input, asOf), series, threshold, consecutive);
    }

    private static GateResult RunwayGate(FinanceSummary finance, decimal burnAfter, decimal? runwayAfter, StudioSettings settings)
    {
        const string title = "매출 0 가정 런웨이";
        if (finance.Cash is not { } cash)
        {
            return new GateResult(title, false, "현금 잔고 기록이 없습니다. 자금 화면에서 잔고를 먼저 입력하세요.");
        }

        var required = burnAfter * settings.MinRunwayMonths;
        var passed = runwayAfter is null || runwayAfter >= settings.MinRunwayMonths;
        var runwayText = runwayAfter is null ? "제한 없음" : $"{runwayAfter:0.#}개월";
        var detail = $"채용 후 월 소진액 {Money(burnAfter)}, 매출이 0이어도 {runwayText} 버팁니다 (기준 {settings.MinRunwayMonths}개월).";
        if (!passed)
        {
            detail += $" 기준을 채우려면 현금 {Money(required)}이 필요해 {Money(required - cash)} 부족합니다.";
        }

        return new GateResult(title, passed, detail);
    }

    private static GateResult BottleneckGate(HiringInput input, StudioSettings settings)
    {
        const string title = "반복되는 병목";
        var enoughMonths = input.BottleneckMonths >= settings.MinBottleneckMonths;
        var passed = enoughMonths && input.CannotSolveWithOutsourcingOrTools;

        string detail;
        if (passed)
        {
            detail = $"같은 병목이 {input.BottleneckMonths}개월째 이어졌고 외주·툴로 해결되지 않습니다.";
        }
        else if (!enoughMonths)
        {
            detail = $"병목이 {input.BottleneckMonths}개월째입니다. {settings.MinBottleneckMonths}개월 이상 반복되는지 지켜보세요.";
        }
        else
        {
            detail = "외주나 툴(자동화·LLM)로 먼저 풀 수 있는지 확인하세요. 풀리지 않을 때 정규직을 고려합니다.";
        }

        return new GateResult(title, passed, detail);
    }

    private static List<string> BuildNotes(StudioData data, HiringInput input, DateOnly asOf)
    {
        var settings = data.Settings;
        var notes = new List<string>();
        var activeNow = data.Employees.Count(e => e.IsEmployedOn(asOf));
        var after = activeNow + 1;

        if (activeNow < HeadcountCalculator.Threshold && after >= HeadcountCalculator.Threshold)
        {
            notes.Add($"채용하면 재직 인원이 {after}명이 되어 5인 이상 사업장이 될 수 있습니다. " +
                      "연차휴가, 연장·야간·휴일 가산수당, 해고 제한과 부당해고 구제신청이 적용됩니다.");
        }
        else if (activeNow >= HeadcountCalculator.Threshold)
        {
            notes.Add($"이미 재직 인원이 {activeNow}명입니다. 5인 이상 사업장 기준(연차·가산수당·해고 제한)으로 운영하세요.");
        }

        if (input.MonthlySalary > 0 && input.MonthlySalary < settings.DurunuriMonthlyWageLimit && after < 10)
        {
            notes.Add($"월보수 {Money(settings.DurunuriMonthlyWageLimit)} 미만이라 두루누리 지원 대상일 수 있습니다 " +
                      "(10인 미만 사업장 신규 가입자의 국민연금·고용보험료 80%, 최대 36개월 — 신규 가입 등 요건 확인).");
        }

        notes.Add("수습 3개월을 두고 평가 기준과 기록을 남기세요. 수습 후 본채용을 거절할 때도 합리적인 이유가 있어야 합니다.");
        return notes;
    }

    private static string Money(decimal value) => $"{value:#,0}원";
}
