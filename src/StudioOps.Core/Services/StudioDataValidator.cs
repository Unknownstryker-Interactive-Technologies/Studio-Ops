using StudioOps.Core.Models;

namespace StudioOps.Core.Services;

/// <summary>
/// 불러온 데이터로 앱의 모든 계산이 끝까지 되는지 미리 확인합니다.
/// 백업을 불러오거나 앱을 시작할 때, 문제가 있는 파일이 화면을 깨뜨리기 전에 막기 위한 것입니다.
/// </summary>
public static class StudioDataValidator
{
    /// <returns>문제 목록. 비어 있으면 정상.</returns>
    public static IReadOnlyList<string> Check(StudioData data, DateOnly today)
    {
        var problems = new List<string>();

        void Run(string what, Action action)
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                problems.Add($"{what}: {ex.Message}");
            }
        }

        Run("자금 계산", () => FinanceAnalyzer.Summarize(data, today));
        Run("상시근로자 수", () => HeadcountCalculator.Calculate(
            data.Employees, today, OperatingCalendar.From(data.Settings), data.Settings.FoundedDate));
        Run("점검 알림", () => AlertGenerator.Generate(data, today));
        Run("일정", () => ComplianceScheduler.Generate(data, today, 365));
        Run("채용 판단", () => HiringGateEvaluator.Evaluate(
            data, new HiringInput("", 3_000_000m, ContractorCategory.Art, data.Settings.MinBottleneckMonths, true), today));
        Run("운영 요약", () => StatusReport.Build(data, today));
        Run("지급 내역", () =>
        {
            var months = data.Orders
                .Where(o => o.Status == OrderStatus.Paid && o.PaidDate is not null)
                .Select(o => YearMonth.From(o.PaidDate!.Value))
                .Distinct();
            foreach (var month in months)
            {
                CsvExporter.PaymentsForMonth(data, month);
            }
        });

        return problems;
    }
}
