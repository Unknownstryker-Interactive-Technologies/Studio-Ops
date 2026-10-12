using System.Collections.ObjectModel;
using StudioOps.Core.Models;
using StudioOps.Core.Services;
using StudioOps.ViewModels.Infrastructure;

namespace StudioOps.ViewModels;

public sealed class DashboardViewModel : PageViewModel
{
    public const int UpcomingDays = 14;

    public DashboardViewModel(StudioSession session) : base(session)
    {
        CopyBriefingCommand = new RelayCommand(CopyBriefing);
        OpenExampleCommand = new RelayCommand(() => Session.OpenExample());
    }

    /// <summary>예시 파일을 따로 엽니다(내 파일은 그대로).</summary>
    public RelayCommand OpenExampleCommand { get; }

    /// <summary>아직 아무것도 입력하지 않은 새 파일이면 true(사용법 안내를 보임).</summary>
    public bool IsNewFile => Session.Data.IsEmpty && !Session.IsExampleFile;

    /// <summary>LLM 상담용 운영 현황 요약을 클립보드에 복사.</summary>
    public RelayCommand CopyBriefingCommand { get; }

    public override string Title => "대시보드";

    public override string Subtitle => "오늘 챙길 일과 숫자를 한눈에";

    public ObservableCollection<KpiTile> Tiles { get; } = new();

    public ObservableCollection<AlertRow> Alerts { get; } = new();

    public ObservableCollection<DueRow> Upcoming { get; } = new();

    public bool HasAlerts => Alerts.Count > 0;

    public bool HasUpcoming => Upcoming.Count > 0;

    public override void Refresh()
    {
        var data = Session.Data;
        var today = Session.Today;
        var settings = data.Settings;
        var finance = FinanceAnalyzer.Summarize(data, today);
        var headcount = HeadcountCalculator.Calculate(
            data.Employees, today, OperatingCalendar.From(settings), settings.FoundedDate);

        Tiles.Clear();
        Tiles.Add(new KpiTile(
            "현금 잔고",
            Fmt.Money(finance.Cash),
            finance.CashDate is { } cd ? $"{Fmt.Date(cd)} 기록" : "자금 화면에서 입력"));

        Tiles.Add(new KpiTile(
            "월 소진액",
            Fmt.Money(finance.MonthlyBurn),
            $"인건비 {Fmt.Money(finance.MonthlyStaffCost)} · 고정비 {Fmt.Money(finance.MonthlyFixedExpenses)} · 외주 평균 {Fmt.Money(finance.AverageMonthlyOutsourcing)}"));

        // 나가는 돈이 아직 하나도 없으면 런웨이는 계산하지 않습니다('제한 없음'으로 보이면 오해하기 쉬움).
        var noBurn = finance.MonthlyBurn <= 0;
        Tiles.Add(new KpiTile(
            "런웨이 (매출 0 가정)",
            finance.Cash is null || noBurn ? "—" : Fmt.Months(finance.RunwayMonthsNoRevenue),
            noBurn ? NoBurnCaption : $"채용 기준 {settings.MinRunwayMonths}개월",
            noBurn ? Tone.Neutral : RunwayTone(finance.Cash, finance.RunwayMonthsNoRevenue, settings.MinRunwayMonths)));

        Tiles.Add(new KpiTile(
            "런웨이 (보수적 매출)",
            finance.Cash is null || noBurn ? "—" : Fmt.Months(finance.RunwayMonthsConservative),
            noBurn
                ? NoBurnCaption
                : finance.RevenueMonthsConsidered > 0
                    ? $"최근 {finance.RevenueMonthsConsidered}개월 중 최저 월매출 {Fmt.Money(finance.ConservativeMonthlyRevenue)} 반영"
                    : "매출 기록이 없어 0으로 계산",
            !noBurn && finance.CoveredByRevenue ? Tone.Good : Tone.Neutral));

        Tiles.Add(new KpiTile(
            "상시근로자 수",
            headcount.HasOperatingDays ? $"{headcount.Average:0.##}명" : "—",
            headcount.HasOperatingDays
                ? $"{(headcount.IsCovered ? "5인 이상" : "5인 미만")} · 오늘 재직 {finance.ActiveEmployees}명"
                : "가동일 없음",
            headcount.IsCovered ? Tone.Warning : Tone.Neutral));

        var thisMonth = YearMonth.From(today);
        var paid = CsvExporter.PaidOrders(data, thisMonth);
        var withheld = paid.Sum(p => p.Payment.TotalWithheld);
        var withholdingDue = OperatingCalendar.From(settings)
            .OnOrNextBusinessDay(ComplianceScheduler.WithholdingDueRaw(thisMonth, settings.SemiAnnualWithholding));
        Tiles.Add(new KpiTile(
            "이번 달 외주 지급",
            Fmt.Money(paid.Sum(p => p.Payment.NetPayable)),
            withheld > 0
                ? $"{paid.Count}건 · 원천징수 {Fmt.Money(withheld)} ({Fmt.Date(withholdingDue)}까지 신고·납부)"
                : $"{paid.Count}건"));

        Alerts.Clear();
        foreach (var alert in AlertGenerator.Generate(data, today))
        {
            Alerts.Add(new AlertRow(alert));
        }

        Upcoming.Clear();
        foreach (var item in ComplianceScheduler.Generate(data, today, UpcomingDays))
        {
            Upcoming.Add(new DueRow(item, today));
        }

        OnPropertiesChanged(nameof(HasAlerts), nameof(HasUpcoming), nameof(IsNewFile));
    }

    private void CopyBriefing()
    {
        var report = StatusReport.Build(Session.Data, Session.Today);
        if (Dialogs.CopyToClipboard(report))
        {
            Dialogs.ShowInfo(
                "운영 현황 요약을 복사했습니다(사람 이름은 빠져 있습니다).\n\n" +
                "Claude 같은 LLM에 붙여 넣고 이렇게 물어보세요:\n" +
                "· \"이 숫자로 다음 6개월 채용·외주 계획을 짜 줘\"\n" +
                "· \"런웨이를 늘리려면 어떤 고정비부터 줄일까?\"",
                "AI 상담용 요약");
        }
    }

    /// <summary>월 소진액이 0원일 때 런웨이 카드 설명.</summary>
    public const string NoBurnCaption = "월 소진액이 0원이라 계산하지 않음 — 고정비·직원을 넣으세요";

    private static Tone RunwayTone(decimal? cash, decimal? runway, int minimum)
    {
        if (cash is null)
        {
            return Tone.Neutral;
        }

        if (runway is null || runway >= minimum)
        {
            return Tone.Good;
        }

        return runway < 6 ? Tone.Critical : Tone.Warning;
    }
}
