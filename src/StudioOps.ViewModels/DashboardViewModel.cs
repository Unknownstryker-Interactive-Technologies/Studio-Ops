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

    public override string Title => L.T("대시보드");

    public override string Subtitle => L.T("오늘 챙길 일과 숫자를 한눈에");

    public ObservableCollection<KpiTile> Tiles { get; } = new();

    public ObservableCollection<AlertRow> Alerts { get; } = new();

    public ObservableCollection<DueRow> Upcoming { get; } = new();

    public bool HasAlerts => Alerts.Count > 0;

    public bool HasUpcoming => Upcoming.Count > 0;

    /// <summary>진행 중인 프로젝트(종료 제외): 이번 달 돈·사람·할 일.</summary>
    public ObservableCollection<ProjectStripItem> ProjectStrip { get; } = new();

    public bool HasProjectStrip => ProjectStrip.Count > 0;

    public string ProjectStripCaption { get; private set; } = "";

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
            L.T("현금 잔고"),
            Fmt.Money(finance.Cash),
            finance.CashDate is { } cd ? L.F("{0} 기록", Fmt.Date(cd)) : L.T("자금 화면에서 입력")));

        Tiles.Add(new KpiTile(
            L.T("월 소진액"),
            Fmt.Money(finance.MonthlyBurn),
            L.F("인건비 {0} · 고정비 {1} · 외주 평균 {2}", Fmt.Money(finance.MonthlyStaffCost), Fmt.Money(finance.MonthlyFixedExpenses), Fmt.Money(finance.AverageMonthlyOutsourcing))));

        // 나가는 돈이 아직 하나도 없으면 런웨이는 계산하지 않습니다('제한 없음'으로 보이면 오해하기 쉬움).
        var noBurn = finance.MonthlyBurn <= 0;
        Tiles.Add(new KpiTile(
            L.T("런웨이 (매출 0 가정)"),
            finance.Cash is null || noBurn ? "—" : Fmt.Months(finance.RunwayMonthsNoRevenue),
            noBurn ? NoBurnCaption : L.F("채용 기준 {0}개월", settings.MinRunwayMonths),
            noBurn ? Tone.Neutral : RunwayTone(finance.Cash, finance.RunwayMonthsNoRevenue, settings.MinRunwayMonths)));

        Tiles.Add(new KpiTile(
            L.T("런웨이 (보수적 매출)"),
            finance.Cash is null || noBurn ? "—" : Fmt.Months(finance.RunwayMonthsConservative),
            noBurn
                ? NoBurnCaption
                : finance.RevenueMonthsConsidered > 0
                    ? L.F("최근 {0}개월 중 최저 월매출 {1} 반영", finance.RevenueMonthsConsidered, Fmt.Money(finance.ConservativeMonthlyRevenue))
                    : L.T("매출 기록이 없어 0으로 계산"),
            !noBurn && finance.CoveredByRevenue ? Tone.Good : Tone.Neutral));

        Tiles.Add(new KpiTile(
            L.T("상시근로자 수"),
            headcount.HasOperatingDays ? L.F("{0:0.##}명", headcount.Average) : "—",
            headcount.HasOperatingDays
                ? L.F("{0} · 오늘 재직 {1}명", (headcount.IsCovered ? L.T("5인 이상") : L.T("5인 미만")), finance.ActiveEmployees)
                : L.T("가동일 없음"),
            headcount.IsCovered ? Tone.Warning : Tone.Neutral));

        var thisMonth = YearMonth.From(today);
        var paid = CsvExporter.PaidOrders(data, thisMonth);
        var withheld = paid.Sum(p => p.Payment.TotalWithheld);
        var withholdingDue = OperatingCalendar.From(settings)
            .OnOrNextBusinessDay(ComplianceScheduler.WithholdingDueRaw(thisMonth, settings.SemiAnnualWithholding));
        Tiles.Add(new KpiTile(
            L.T("이번 달 외주 지급"),
            Fmt.Money(paid.Sum(p => p.Payment.NetPayable)),
            withheld > 0
                ? L.F("{0}건 · 원천징수 {1} ({2}까지 신고·납부)", paid.Count, Fmt.Money(withheld), Fmt.Date(withholdingDue))
                : L.F("{0}건", paid.Count)));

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

        BuildProjectStrip();
        OnPropertiesChanged(nameof(HasAlerts), nameof(HasUpcoming), nameof(IsNewFile), nameof(HasProjectStrip), nameof(ProjectStripCaption));
    }

    private void BuildProjectStrip()
    {
        var data = Session.Data;
        var today = Session.Today;
        var current = ProjectCosts.CurrentMonth(data, today).ToDictionary(c => c.ProjectId ?? Guid.Empty);
        ProjectStrip.Clear();
        var index = 0;
        foreach (var project in Pickers.OrderedProjects(data))
        {
            var shade = index++ % 5;
            if (project.IsClosed)
            {
                continue;
            }

            var tasks = data.Tasks.Where(t => t.ProjectId == project.Id && t.IsOpen).ToList();
            ProjectStrip.Add(new ProjectStripItem(project, current[project.Id], tasks.Count, tasks.Count(t => t.IsOverdue(today)), today, shade));
        }

        var common = current[Guid.Empty];
        ProjectStripCaption = common.Total > 0
            ? L.F("프로젝트를 정하지 않은 회사 공통 비용 이번 달 {0}", Fmt.Man(common.Total))
            : "";
    }

    private void CopyBriefing()
    {
        var report = StatusReport.Build(Session.Data, Session.Today);
        if (Dialogs.CopyToClipboard(report))
        {
            Dialogs.ShowInfo(
                L.T("운영 현황 요약을 복사했습니다(사람 이름은 빠져 있습니다).\n\nClaude 같은 LLM에 붙여 넣고 이렇게 물어보세요:\n· \"이 숫자로 다음 6개월 채용·외주 계획을 짜 줘\"\n· \"런웨이를 늘리려면 어떤 고정비부터 줄일까?\""),
                L.T("AI 상담용 요약"));
        }
    }

    /// <summary>월 소진액이 0원일 때 런웨이 카드 설명.</summary>
    public static string NoBurnCaption => L.T("월 소진액이 0원이라 계산하지 않음 — 고정비·직원을 넣으세요");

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
