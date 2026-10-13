using StudioOps.Core.Models;
using StudioOps.Core.Persistence;
using StudioOps.Core.Services;

namespace StudioOps.Tests;

/// <summary>프로젝트·인력 투입·비용·할 일·수수료 계산.</summary>
public static class ProjectTests
{
    private static readonly DateOnly Today = new(2026, 10, 10);

    // 기본 요율에서 급여 300만 원의 회사 부담 월 총비용 = 3,000,000 × 1.1923 = 3,576,900
    private const decimal Cost300 = 3_576_900m;

    private static (StudioData Data, Employee E, Project P) OneEmployeeOneProject(int percent = 100, string? launch = null)
    {
        var data = new StudioData();
        var e = TestData.Emp("김개발", "2026-01-01");
        var p = new Project { Name = "하늘섬", StartDate = new DateOnly(2026, 9, 1), LaunchDate = launch is null ? null : DateOnly.Parse(launch) };
        data.Employees.Add(e);
        data.Projects.Add(p);
        data.Assignments.Add(new Assignment { EmployeeId = e.Id, ProjectId = p.Id, Percent = percent });
        return (data, e, p);
    }

    [Test]
    public static void Load_normalizes_when_total_is_over_100()
    {
        var (data, e, p) = OneEmployeeOneProject(70);
        var q = new Project { Name = "던전 러너" };
        data.Projects.Add(q);
        data.Assignments.Add(new Assignment { EmployeeId = e.Id, ProjectId = q.Id, Percent = 50 });

        var load = ProjectCosts.LoadOn(data, e, Today);
        Assert.Equal(120, load.TotalPercent);
        Assert.True(load.IsOver);
        Assert.Equal(20, load.OverPercent);
        Assert.Equal(70m / 120m, load.Shares.Single(s => s.ProjectId == p.Id).Share);
        Assert.Equal(0m, load.UnallocatedShare);
    }

    [Test]
    public static void Load_ignores_days_before_project_start_and_outside_assignment()
    {
        var (data, e, p) = OneEmployeeOneProject();
        data.Assignments[0].EndDate = new DateOnly(2026, 9, 30);

        Assert.Equal(0, ProjectCosts.LoadOn(data, e, new DateOnly(2026, 8, 31)).TotalPercent); // 프로젝트 시작 전
        Assert.Equal(100, ProjectCosts.LoadOn(data, e, new DateOnly(2026, 9, 30)).TotalPercent);
        Assert.Equal(0, ProjectCosts.LoadOn(data, e, new DateOnly(2026, 10, 1)).TotalPercent); // 투입 끝난 뒤
        Assert.Equal(1m, ProjectCosts.LoadOn(data, e, new DateOnly(2026, 10, 1)).UnallocatedShare);
    }

    [Test]
    public static void Current_month_staff_cost_adds_up_to_monthly_staff_cost()
    {
        var data = new StudioData();
        var e1 = TestData.Emp("A", "2026-01-01");
        var e2 = TestData.Emp("B", "2026-01-01", salary: 2_000_000m); // 2,384,600
        var p = new Project { Name = "P" };
        var q = new Project { Name = "Q" };
        data.Employees.AddRange(new[] { e1, e2 });
        data.Projects.AddRange(new[] { p, q });
        data.Assignments.Add(new Assignment { EmployeeId = e1.Id, ProjectId = p.Id, Percent = 100 });
        data.Assignments.Add(new Assignment { EmployeeId = e2.Id, ProjectId = p.Id, Percent = 50 });
        data.Assignments.Add(new Assignment { EmployeeId = e2.Id, ProjectId = q.Id, Percent = 30 });

        var current = ProjectCosts.CurrentMonth(data, Today);
        var forP = current.Single(c => c.ProjectId == p.Id);
        var forQ = current.Single(c => c.ProjectId == q.Id);
        var common = current.Single(c => c.ProjectId is null);

        Assert.Equal(Cost300 + 1_192_300m, forP.Staff);
        Assert.Equal(715_380m, forQ.Staff);
        Assert.Equal(476_920m, common.Staff);
        Assert.Equal(FinanceAnalyzer.StaffMonthlyCost(data.Employees, Today, data.Settings), forP.Staff + forQ.Staff + common.Staff);
        Assert.Equal(1.5m, forP.Fte);
        Assert.Equal(2, forP.People);
        Assert.Equal(0.2m, common.Fte);
    }

    [Test]
    public static void Current_month_puts_costs_on_their_project_or_common()
    {
        var (data, _, p) = OneEmployeeOneProject();
        data.Expenses.Add(new RecurringExpense { Name = "서버", Category = ExpenseCategory.Server, MonthlyAmount = 180_000m, ProjectId = p.Id });
        data.Expenses.Add(new RecurringExpense { Name = "오피스", Category = ExpenseCategory.Rent, MonthlyAmount = 1_200_000m });
        data.Expenses.Add(new RecurringExpense { Name = "멈춤", MonthlyAmount = 999m, ProjectId = p.Id, Active = false, EndDate = new DateOnly(2026, 9, 1) });
        data.Expenses.Add(new RecurringExpense { Name = "아직", MonthlyAmount = 777m, ProjectId = p.Id, StartDate = new DateOnly(2026, 11, 1) });
        data.Spendings.Add(new Spending { Date = new DateOnly(2026, 10, 2), Title = "에셋", Category = ExpenseCategory.Assets, Amount = 280_000m, ProjectId = p.Id });
        data.Spendings.Add(new Spending { Date = new DateOnly(2026, 9, 30), Title = "지난달", Amount = 50_000m, ProjectId = p.Id });
        var c = new Contractor { Name = "외주" };
        data.Contractors.Add(c);
        data.Orders.Add(new WorkOrder { ContractorId = c.Id, Title = "BGM", OrderDate = new DateOnly(2026, 10, 1), Amount = 1_500_000m, ProjectId = p.Id });
        data.Orders.Add(new WorkOrder { ContractorId = c.Id, Title = "취소", OrderDate = new DateOnly(2026, 10, 1), Amount = 9_000_000m, ProjectId = p.Id, Status = OrderStatus.Cancelled });

        var current = ProjectCosts.CurrentMonth(data, Today);
        var forP = current.Single(x => x.ProjectId == p.Id);
        var common = current.Single(x => x.ProjectId is null);

        Assert.Equal(180_000m, forP.Recurring);
        Assert.Equal(280_000m, forP.OneOff);
        Assert.Equal(1_500_000m, forP.Outsourcing);
        Assert.Equal(Cost300, forP.Staff);
        Assert.Equal(1_200_000m, common.Recurring);
        Assert.Equal(0m, common.Staff);
    }

    [Test]
    public static void Spent_prorates_staff_by_day_and_splits_at_launch_date()
    {
        var (data, _, p) = OneEmployeeOneProject(launch: "2026-09-16");

        var spent = ProjectCosts.Spent(data, p.Id, new DateOnly(2026, 9, 1), new DateOnly(2026, 9, 30));
        Assert.Equal(Cost300 / 2m, spent.Staff.Development); // 9/1~9/15
        Assert.Equal(Cost300 / 2m, spent.Staff.Operation);   // 9/16~9/30
        Assert.Equal(Cost300, spent.Total.Total);
    }

    [Test]
    public static void Spent_for_common_is_the_unallocated_share()
    {
        var (data, _, _) = OneEmployeeOneProject(60);
        var common = ProjectCosts.Spent(data, null, new DateOnly(2026, 9, 1), new DateOnly(2026, 9, 30));
        Assert.Equal(Cost300 * 0.4m, common.Staff.Total);
    }

    [Test]
    public static void Spent_recurring_respects_start_end_and_skips_stopped_without_end()
    {
        var (data, _, p) = OneEmployeeOneProject(0);
        data.Expenses.Add(new RecurringExpense { Name = "서버", Category = ExpenseCategory.Server, MonthlyAmount = 300_000m, ProjectId = p.Id, StartDate = new DateOnly(2026, 9, 11) });
        data.Expenses.Add(new RecurringExpense { Name = "끝남", Category = ExpenseCategory.LiveOps, MonthlyAmount = 300_000m, ProjectId = p.Id, Active = false, EndDate = new DateOnly(2026, 9, 10) });
        data.Expenses.Add(new RecurringExpense { Name = "언제 멈췄는지 모름", MonthlyAmount = 300_000m, ProjectId = p.Id, Active = false });

        var spent = ProjectCosts.Spent(data, p.Id, new DateOnly(2026, 9, 1), new DateOnly(2026, 9, 30));
        Assert.Equal(200_000m, spent.Lines.Single(l => l.Category == ExpenseCategory.Server).Amount.Total); // 9/11~30 = 20일
        Assert.Equal(100_000m, spent.Lines.Single(l => l.Category == ExpenseCategory.LiveOps).Amount.Total); // 9/1~10 = 10일
        Assert.Equal(300_000m, spent.Recurring.Total);
    }

    [Test]
    public static void Spent_counts_orders_spendings_and_revenue_in_window()
    {
        var (data, _, p) = OneEmployeeOneProject(0, launch: "2026-09-20");
        var c = new Contractor { Name = "외주" };
        data.Contractors.Add(c);
        data.Orders.Add(new WorkOrder { ContractorId = c.Id, Title = "전", OrderDate = new DateOnly(2026, 9, 5), Amount = 1_000_000m, ProjectId = p.Id });
        data.Orders.Add(new WorkOrder { ContractorId = c.Id, Title = "후", OrderDate = new DateOnly(2026, 9, 25), Amount = 2_000_000m, ProjectId = p.Id });
        data.Orders.Add(new WorkOrder { ContractorId = c.Id, Title = "밖", OrderDate = new DateOnly(2026, 10, 5), Amount = 4_000_000m, ProjectId = p.Id });
        data.Spendings.Add(new Spending { Date = new DateOnly(2026, 9, 2), Title = "Steam Direct", Category = ExpenseCategory.Platform, Amount = 135_000m, ProjectId = p.Id });
        data.Revenues.Add(new RevenueRecord { Year = 2026, Month = 9, Amount = 7_000_000m, Source = "Steam", ProjectId = p.Id });
        data.Revenues.Add(new RevenueRecord { Year = 2026, Month = 9, Amount = 5_000_000m, Source = "지원금" });

        var spent = ProjectCosts.Spent(data, p.Id, new DateOnly(2026, 9, 1), new DateOnly(2026, 9, 30));
        Assert.Equal(new CostSplit(1_000_000m, 2_000_000m), spent.Outsourcing);
        Assert.Equal(new CostSplit(135_000m, 0m), spent.OneOff);
        Assert.Equal(7_000_000m, spent.Revenue);
        Assert.Equal(7_000_000m - 3_135_000m, spent.Profit);
    }

    [Test]
    public static void Live_project_without_launch_date_counts_everything_as_operation()
    {
        var (data, _, p) = OneEmployeeOneProject();
        p.Stage = ProjectStage.Live;
        var spent = ProjectCosts.Spent(data, p.Id, new DateOnly(2026, 9, 1), new DateOnly(2026, 9, 30));
        Assert.Equal(0m, spent.Total.Development);
        Assert.Equal(Cost300, spent.Total.Operation);
    }

    [Test]
    public static void Cumulative_start_uses_project_start_then_earliest_record()
    {
        var (data, e, p) = OneEmployeeOneProject();
        Assert.Equal(new DateOnly(2026, 9, 1), ProjectCosts.CumulativeStart(data, p, Today));

        p.StartDate = null;
        Assert.Equal(e.StartDate, ProjectCosts.CumulativeStart(data, p, Today)); // 시작일 없는 투입 → 입사일
        data.Spendings.Add(new Spending { Date = new DateOnly(2025, 12, 1), Title = "에셋", Amount = 1m, ProjectId = p.Id });
        Assert.Equal(new DateOnly(2025, 12, 1), ProjectCosts.CumulativeStart(data, p, Today));

        var empty = new Project { Name = "새 프로젝트" };
        data.Projects.Add(empty);
        Assert.Equal(Today, ProjectCosts.CumulativeStart(data, empty, Today));
    }

    [Test]
    public static void Monthly_totals_skip_days_before_start_and_after_today()
    {
        var (data, _, p) = OneEmployeeOneProject();
        var months = ProjectCosts.MonthlyTotals(data, p, new YearMonth(2026, 8), new YearMonth(2026, 11), Today);
        Assert.Equal(0m, months[0].Amount);           // 8월: 시작 전
        Assert.Equal(Cost300, months[1].Amount);      // 9월 한 달
        Assert.Equal(Math.Round(Cost300 / 31m * 10m, 2), Math.Round(months[2].Amount, 2)); // 10/1~10/10 (하루치를 더하므로 끝자리만 다를 수 있음)
        Assert.Equal(0m, months[3].Amount);           // 11월: 미래
    }

    [Test]
    public static void Budget_alerts_at_90_percent_and_over_budget()
    {
        var (data, _, p) = OneEmployeeOneProject();
        var spent = ProjectCosts.SpentToDate(data, p, Today).Total.Total;
        var allocation = new CapitalAllocation { ProjectId = p.Id, Date = new DateOnly(2026, 9, 1), Amount = Math.Round(spent / 0.95m, 0) };
        data.CapitalAllocations.Add(allocation);
        Assert.True(AlertGenerator.Generate(data, Today).Any(a => a.Severity == Severity.Info && a.Title.Contains("배정 자금")));

        allocation.Amount = Math.Round(spent / 2m, 0);
        var over = AlertGenerator.Generate(data, Today).Single(a => a.Title.Contains("배정 자금 초과"));
        Assert.Equal(Severity.Warning, over.Severity);

        p.Stage = ProjectStage.Closed;
        Assert.False(AlertGenerator.Generate(data, Today).Any(a => a.Title.Contains("배정 자금")));
    }

    [Test]
    public static void Task_alerts_count_overdue_and_soon_but_not_done()
    {
        var data = new StudioData();
        data.Tasks.Add(new WorkTask { Title = "지남", DueDate = Today.AddDays(-1) });
        data.Tasks.Add(new WorkTask { Title = "지남 완료", DueDate = Today.AddDays(-1), Status = WorkStatus.Done });
        data.Tasks.Add(new WorkTask { Title = "오늘", DueDate = Today, Status = WorkStatus.InProgress });
        data.Tasks.Add(new WorkTask { Title = "3일 뒤", DueDate = Today.AddDays(3) });
        data.Tasks.Add(new WorkTask { Title = "4일 뒤", DueDate = Today.AddDays(4) });

        var alerts = AlertGenerator.Generate(data, Today);
        Assert.True(alerts.Any(a => a.Title == "마감 지난 할 일 1건" && a.Severity == Severity.Warning));
        Assert.True(alerts.Any(a => a.Title == "3일 안에 마감되는 할 일 2건" && a.Severity == Severity.Info));
    }

    [Test]
    public static void Overallocation_alert_keeps_names_out_of_title()
    {
        var (data, e, _) = OneEmployeeOneProject(80);
        var q = new Project { Name = "Q" };
        data.Projects.Add(q);
        data.Assignments.Add(new Assignment { EmployeeId = e.Id, ProjectId = q.Id, Percent = 40 });

        var alert = AlertGenerator.Generate(data, Today).Single(a => a.Title.Contains("100%를 넘는"));
        Assert.False(alert.Title.Contains(e.Name), "제목에는 이름을 넣지 않습니다(AI 요약에 제목이 들어감)");
        Assert.Contains("김개발 120%", alert.Detail);
        Assert.False(StatusReport.Build(data, Today).Contains(e.Name));
    }

    [Test]
    public static void Status_report_has_project_and_task_sections()
    {
        var (data, e, p) = OneEmployeeOneProject(launch: "2027-06-30");
        data.CapitalAllocations.Add(new CapitalAllocation { ProjectId = p.Id, Date = new DateOnly(2026, 9, 1), Amount = 100_000_000m });
        data.Tasks.Add(new WorkTask { Title = "보스 패턴", AssigneeId = e.Id, ProjectId = p.Id, Status = WorkStatus.InProgress, DueDate = Today.AddDays(2) });

        var report = StatusReport.Build(data, Today);
        Assert.Contains("## 프로젝트", report);
        Assert.Contains("- 하늘섬: 개발, 출시 예정 2027-06-30", report);
        Assert.Contains("배정 자금 100,000,000원 중", report);
        Assert.Contains("## 할 일", report);
        Assert.Contains("진행 중 1", report);
        Assert.False(report.Contains("보스 패턴"), "할 일 제목은 넣지 않습니다");
        Assert.False(report.Contains(e.Name));
    }

    // ── 수수료 계산기 ───────────────────────────────────────────────

    [Test]
    public static void Fee_steam_tiers_and_unreal_royalty()
    {
        // 환율 1,000원: 판매액 150억 원 = 1,500만 달러
        var fee = FeeEstimator.Estimate(15_000_000_000m, SalesChannel.Steam, GameEngine.Unreal, 1_000m);
        Assert.Equal(3_000_000_000m + 1_250_000_000m, fee.StoreFee); // 30% × 100억 + 25% × 50억
        Assert.Equal(700_000_000m, fee.EngineRoyalty);                // 5% × (150억 − 10억)
        Assert.Equal(15_000_000_000m - 4_250_000_000m - 700_000_000m, fee.Net);
    }

    [Test]
    public static void Fee_small_steam_sale_is_flat_30_percent_and_no_royalty_under_threshold()
    {
        var fee = FeeEstimator.Estimate(100_000_000m, SalesChannel.Steam, GameEngine.Unreal, 1_350m);
        Assert.Equal(30_000_000m, fee.StoreFee);
        Assert.Equal(0m, fee.EngineRoyalty);
    }

    [Test]
    public static void Fee_epic_first_million_free_and_no_unreal_royalty()
    {
        var fee = FeeEstimator.Estimate(3_000_000_000m, SalesChannel.EpicGamesStore, GameEngine.Unreal, 1_000m);
        Assert.Equal(240_000_000m, fee.StoreFee); // 12% × (30억 − 10억)
        Assert.Equal(0m, fee.EngineRoyalty);      // 에픽 스토어 매출은 면제
    }

    [Test]
    public static void Fee_google_play_and_app_store()
    {
        var google = FeeEstimator.Estimate(3_000_000_000m, SalesChannel.GooglePlay, GameEngine.Unity, 1_000m);
        Assert.Equal(150_000_000m + 600_000_000m, google.StoreFee); // 15% × 10억 + 30% × 20억

        Assert.Equal(30_000_000m, FeeEstimator.Estimate(100_000_000m, SalesChannel.AppStore, GameEngine.Godot, 1_000m).StoreFee);
        Assert.Equal(15_000_000m, FeeEstimator.Estimate(100_000_000m, SalesChannel.AppStoreSmallBusiness, GameEngine.Godot, 1_000m).StoreFee);
        Assert.Equal(5_000_000m, FeeEstimator.Estimate(100_000_000m, SalesChannel.Custom, GameEngine.Other, 1_000m, 0.05m).StoreFee);
    }

    [Test]
    public static void Fee_unity_note_mentions_pro_above_personal_limit()
    {
        var small = FeeEstimator.Estimate(100_000_000m, SalesChannel.Steam, GameEngine.Unity, 1_000m);
        var big = FeeEstimator.Estimate(300_000_000m, SalesChannel.Steam, GameEngine.Unity, 1_000m);
        Assert.True(small.Notes.Any(n => n.Contains("Personal 무료")));
        Assert.True(big.Notes.Any(n => n.Contains("Unity Pro가 필요")));
        Assert.Equal(0m, big.EngineRoyalty);
    }

    [Test]
    public static void Cost_guide_covers_every_category()
    {
        foreach (var category in Enum.GetValues<ExpenseCategory>())
        {
            Assert.NotNull(CostGuide.For(category));
        }

        Assert.True(CostGuide.Sources.All(s => s.Url.StartsWith("https://", StringComparison.Ordinal)));
    }

    // ── 파일 ────────────────────────────────────────────────────────

    [Test]
    public static void Loading_drops_dangling_links()
    {
        var data = new StudioData();
        var e = TestData.Emp("A", "2026-01-01");
        var p = new Project { Name = "P" };
        var team = new Team { Name = "개발팀", LeadId = e.Id };
        e.TeamId = team.Id;
        data.Employees.Add(e);
        data.Projects.Add(p);
        data.Teams.Add(team);
        data.Assignments.Add(new Assignment { EmployeeId = e.Id, ProjectId = p.Id, Percent = 150 });
        data.Assignments.Add(new Assignment { EmployeeId = Guid.NewGuid(), ProjectId = p.Id });
        data.Assignments.Add(new Assignment { EmployeeId = e.Id, ProjectId = Guid.NewGuid() });
        data.Tasks.Add(new WorkTask { Title = "T", AssigneeId = Guid.NewGuid(), ProjectId = Guid.NewGuid() });
        data.Spendings.Add(new Spending { Title = "S", Date = Today, Amount = 1m, ProjectId = Guid.NewGuid() });
        data.Expenses.Add(new RecurringExpense { Name = "X", ProjectId = Guid.NewGuid() });
        data.Revenues.Add(new RevenueRecord { Year = 2026, Month = 9, Amount = 1m, ProjectId = Guid.NewGuid() });
        data.Teams.Add(new Team { Name = "빈 팀", LeadId = Guid.NewGuid() });

        var loaded = JsonDataStore.Deserialize(JsonDataStore.Serialize(data));
        Assert.Equal(1, loaded.Assignments.Count);
        Assert.Equal(100, loaded.Assignments[0].Percent);
        Assert.Null(loaded.Tasks[0].AssigneeId);
        Assert.Null(loaded.Tasks[0].ProjectId);
        Assert.Null(loaded.Spendings[0].ProjectId);
        Assert.Null(loaded.Expenses[0].ProjectId);
        Assert.Null(loaded.Revenues[0].ProjectId);
        Assert.Equal(e.Id, loaded.Teams[0].LeadId);
        Assert.Null(loaded.Teams[1].LeadId);
        Assert.Equal(team.Id, loaded.Employees[0].TeamId);
    }

    [Test]
    public static void Saved_file_is_schema_4_and_older_schema_still_loads()
    {
        var json = JsonDataStore.Serialize(new StudioData());
        Assert.Contains("\"schemaVersion\": 4", json);
        Assert.Contains("\"capitalAllocations\": []", json);
        Assert.False(json.Contains("\"assets\"", StringComparison.Ordinal), "형식 3의 에셋 목록은 다시 쓰지 않습니다");
        Assert.False(json.Contains("\"budget\"", StringComparison.Ordinal), "예전 '총예산'은 자금 배정으로 옮겨 다시 쓰지 않습니다");

        var old = "{ \"format\": \"StudioOps\", \"schemaVersion\": 1, \"employees\": [], \"expenses\": [ { \"name\": \"오피스\", \"category\": \"Rent\", \"monthlyAmount\": 1000, \"active\": true } ] }";
        var loaded = JsonDataStore.Deserialize(old);
        Assert.Equal(StudioData.CurrentSchemaVersion, loaded.SchemaVersion);
        Assert.Equal(0, loaded.Projects.Count);
        Assert.Null(loaded.Expenses[0].ProjectId);
    }

    [Test]
    public static void Example_shift_moves_new_dates()
    {
        var (data, e, p) = OneEmployeeOneProject(launch: "2027-01-01");
        data.Assignments[0].StartDate = new DateOnly(2026, 9, 1);
        data.Tasks.Add(new WorkTask { Title = "T", DueDate = new DateOnly(2026, 10, 12), DoneDate = new DateOnly(2026, 10, 1) });
        data.Spendings.Add(new Spending { Title = "S", Date = new DateOnly(2026, 10, 2) });
        data.Expenses.Add(new RecurringExpense { Name = "X", StartDate = new DateOnly(2026, 1, 1), EndDate = new DateOnly(2026, 2, 1) });

        ExampleData.ShiftDays(data, 10);
        Assert.Equal(new DateOnly(2026, 9, 11), p.StartDate);
        Assert.Equal(new DateOnly(2027, 1, 11), p.LaunchDate);
        Assert.Equal(new DateOnly(2026, 9, 11), data.Assignments[0].StartDate);
        Assert.Equal(new DateOnly(2026, 10, 22), data.Tasks[0].DueDate);
        Assert.Equal(new DateOnly(2026, 10, 11), data.Tasks[0].DoneDate);
        Assert.Equal(new DateOnly(2026, 10, 12), data.Spendings[0].Date);
        Assert.Equal(new DateOnly(2026, 1, 11), data.Expenses[0].StartDate);
        Assert.Equal(new DateOnly(2026, 2, 11), data.Expenses[0].EndDate);
        Assert.Equal(new DateOnly(2026, 1, 11), e.StartDate);
    }
}
