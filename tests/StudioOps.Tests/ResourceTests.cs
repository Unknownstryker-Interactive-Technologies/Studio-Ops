using StudioOps.Core.Models;
using StudioOps.Core.Persistence;
using StudioOps.Core.Services;
using StudioOps.ViewModels;
using StudioOps.ViewModels.Infrastructure;

namespace StudioOps.Tests;

/// <summary>자원 배정: 회사 전체 풀의 인력·자금·외주 인력·장비·좌석을 프로젝트에 배정하기.</summary>
public static class ResourceTests
{
    private static readonly DateOnly Today = VmTestHost.Today; // 2026-10-10

    private static (StudioData Data, Project A, Project B) TwoProjects()
    {
        var data = new StudioData();
        var a = new Project { Name = "던전 크래프트", StartDate = new DateOnly(2026, 3, 2), LaunchDate = new DateOnly(2027, 5, 20) };
        var b = new Project { Name = "우주 농장", StartDate = new DateOnly(2026, 9, 21) };
        data.Projects.Add(a);
        data.Projects.Add(b);
        return (data, a, b);
    }

    private static CapitalAllocation Allocate(StudioData data, Project project, decimal amount, FundingSource? source = null, string date = "2026-09-01")
    {
        var allocation = new CapitalAllocation { ProjectId = project.Id, Date = DateOnly.Parse(date), Amount = amount, SourceId = source?.Id };
        data.CapitalAllocations.Add(allocation);
        return allocation;
    }

    private static void Cash(StudioData data, decimal balance) =>
        data.CashSnapshots.Add(new CashSnapshot { Date = Today.AddDays(-1), Balance = balance });

    // ── 계산 ───────────────────────────────────────────────────────

    [Test]
    public static void Purchases_before_project_start_count_on_their_own_date()
    {
        var (data, _, b) = TwoProjects();
        data.Spendings.Add(new Spending { Title = "사전 조사", Category = ExpenseCategory.Other, Amount = 50_000m, Date = new DateOnly(2026, 8, 1), ProjectId = b.Id });
        data.Orders.Add(new WorkOrder { Title = "콘셉트 아트", Amount = 400_000m, OrderDate = new DateOnly(2026, 9, 1), ProjectId = b.Id, Status = OrderStatus.Paid });
        // 시작 전부터 내던 매달 비용은 시작일부터만(인건비와 같은 기준)
        data.Expenses.Add(new RecurringExpense { Name = "빌드 서버", Category = ExpenseCategory.Server, MonthlyAmount = 310_000m, ProjectId = b.Id, StartDate = new DateOnly(2026, 6, 1) });

        Assert.Equal(new DateOnly(2026, 8, 1), ProjectCosts.CumulativeStart(data, b, Today)); // 미리 낸 날부터 셈
        var spent = ProjectCosts.SpentToDate(data, b, Today);
        Assert.Equal(50_000m, spent.OneOff.Total);
        Assert.Equal(400_000m, spent.Outsourcing.Total);
        Assert.Equal(Math.Round(310_000m / 30m * 10m + 310_000m / 31m * 10m, 2), Math.Round(spent.Recurring.Total, 2)); // 9/21~10/10

        var months = ProjectCosts.MonthlyTotals(data, b, new YearMonth(2026, 7), new YearMonth(2026, 9), Today);
        Assert.Equal(0m, months[0].Amount);
        Assert.Equal(50_000m, months[1].Amount); // 8월: 낸 달
        Assert.Equal(400_000m, Math.Round(months[2].Amount - 310_000m / 30m * 10m, 0)); // 9월: 발주 + 시작일부터 매달 비용
    }

    [Test]
    public static void This_month_and_project_totals_agree_for_a_project_that_has_not_started()
    {
        var (data, _, b) = TwoProjects();
        b.StartDate = new DateOnly(2026, 11, 2);
        Assert.True(ProjectCosts.SpentToDate(data, b, Today).From > Today); // 아직 시작 전

        data.Spendings.Add(new Spending { Title = "미리 산 타일셋", Category = ExpenseCategory.Assets, Amount = 300_000m, Date = new DateOnly(2026, 10, 5), ProjectId = b.Id });
        Assert.Equal(300_000m, ProjectCosts.CurrentMonth(data, Today).Single(c => c.ProjectId == b.Id).OneOff);
        var spent = ProjectCosts.SpentToDate(data, b, Today);
        Assert.Equal(new DateOnly(2026, 10, 5), spent.From);
        Assert.Equal(300_000m, spent.Total.Total);
        Assert.Equal(300_000m, ProjectCosts.MonthlyTotals(data, b, new YearMonth(2026, 10), new YearMonth(2026, 10), Today).Single().Amount);
    }

    [Test]
    public static void Capital_pool_counts_committed_and_free_cash()
    {
        var (data, a, b) = TwoProjects();
        var closed = new Project { Name = "끝난 게임", Stage = ProjectStage.Closed, StartDate = new DateOnly(2025, 1, 1) };
        data.Projects.Add(closed);
        Cash(data, 100_000_000m);
        data.Spendings.Add(new Spending { Title = "콘셉트", Amount = 15_000_000m, Date = new DateOnly(2026, 6, 1), ProjectId = a.Id });
        Allocate(data, a, 60_000_000m);
        Allocate(data, a, -10_000_000m, date: "2026-10-01"); // 회수
        Allocate(data, b, 20_000_000m);
        Allocate(data, closed, 10_000_000m);

        Assert.Equal(50_000_000m, ResourcePool.Allocated(data, a.Id));
        var pool = ResourcePool.Capital(data, Today);
        var fa = pool.Projects.Single(p => p.Project == a);
        Assert.Equal(15_000_000m, fa.Spent);
        Assert.Equal(35_000_000m, fa.Remaining);
        Assert.Equal(0.3m, fa.Usage);
        Assert.Equal(35_000_000m + 20_000_000m, pool.Committed); // 종료한 프로젝트의 남은 배정은 풀로
        Assert.Equal(45_000_000m, pool.Free);
        Assert.Equal(70_000_000m, pool.TotalAllocated);

        // 현금 기록이 없으면 '배정 안 한 돈'은 계산하지 않음
        data.CashSnapshots.Clear();
        Assert.Null(ResourcePool.Capital(data, Today).Free);
    }

    [Test]
    public static void Allocating_more_than_cash_raises_an_alert()
    {
        var (data, a, _) = TwoProjects();
        Cash(data, 10_000_000m);
        Allocate(data, a, 8_000_000m);
        Assert.False(AlertGenerator.Generate(data, Today).Any(x => x.Title.Contains("현금보다")));

        Allocate(data, a, 5_000_000m);
        var alert = AlertGenerator.Generate(data, Today).Single(x => x.Title == "배정한 자금이 현금보다 많습니다");
        Assert.Equal(Severity.Warning, alert.Severity);
        Assert.Contains("3,000,000원 모자랍니다", alert.Detail);
    }

    [Test]
    public static void Funding_sources_show_shares_and_over_allocation()
    {
        var (data, a, b) = TwoProjects();
        var grant = new FundingSource { Name = "콘텐츠 제작 지원", Kind = FundingKind.Grant, Amount = 50_000_000m, ReceivedDate = new DateOnly(2026, 4, 1) };
        data.FundingSources.Add(grant);
        Allocate(data, a, 30_000_000m, grant);
        Allocate(data, b, 25_000_000m, grant);
        Allocate(data, b, 5_000_000m); // 회사 현금

        var status = ResourcePool.Source(data, grant);
        Assert.Equal(55_000_000m, status.Allocated);
        Assert.Equal(-5_000_000m, status.Unallocated);
        Assert.True(status.IsOverAllocated);
        Assert.Equal(2, status.Shares.Count);
        Assert.Equal(25_000_000m, status.Shares.Single(s => s.ProjectId == b.Id).Amount);
        Assert.True(AlertGenerator.Generate(data, Today).Any(x => x.Title.Contains("'콘텐츠 제작 지원'에서 들어온 돈보다 많이")));

        // 출처를 지우면 배정은 '회사 현금에서'로 바뀌고 금액은 그대로
        DataLinks.RemoveFundingSource(data, grant);
        Assert.Equal(0, data.FundingSources.Count);
        Assert.True(data.CapitalAllocations.All(x => x.SourceId is null));
        Assert.Equal(30_000_000m, ResourcePool.Allocated(data, b.Id));
    }

    [Test]
    public static void Monthly_budget_is_compared_with_this_month()
    {
        var (data, a, _) = TwoProjects();
        a.MonthlyBudget = 1_000_000m;
        data.Spendings.Add(new Spending { Title = "트레일러", Amount = 1_500_000m, Date = new DateOnly(2026, 10, 3), ProjectId = a.Id });

        var funding = ResourcePool.Funding(data, a, Today);
        Assert.Equal(1_500_000m, funding.ThisMonth);
        Assert.True(funding.IsOverMonthly);
        var alert = AlertGenerator.Generate(data, Today).Single(x => x.Title == "월 예산을 넘는 프로젝트 1개");
        Assert.Contains("던전 크래프트 이번 달 1,500,000원 / 월 예산 1,000,000원", alert.Detail);

        a.MonthlyBudget = 2_000_000m;
        Assert.False(AlertGenerator.Generate(data, Today).Any(x => x.Title.Contains("월 예산")));
    }

    [Test]
    public static void Use_by_and_renewal_dates_raise_reminders()
    {
        var data = new StudioData();
        data.FundingSources.Add(new FundingSource { Name = "지원금", Kind = FundingKind.Grant, Amount = 1m, ReceivedDate = new DateOnly(2026, 1, 1), UseBy = Today.AddDays(30) });
        data.FundingSources.Add(new FundingSource { Name = "먼 지원금", Kind = FundingKind.Grant, Amount = 1m, ReceivedDate = new DateOnly(2026, 1, 1), UseBy = Today.AddDays(31) });
        data.Gear.Add(new GearItem { Name = "Unity Pro", Kind = GearKind.SoftwareSeat, Quantity = 2, RenewalDate = Today.AddDays(14) });
        data.Gear.Add(new GearItem { Name = "Rider", Kind = GearKind.SoftwareSeat, Quantity = 2, RenewalDate = Today.AddDays(15) });

        var alerts = AlertGenerator.Generate(data, Today);
        var useBy = alerts.Single(x => x.Title.Contains("사용 기한"));
        Assert.Equal(Severity.Info, useBy.Severity);
        Assert.Contains("지원금 (2026-11-09)", useBy.Detail);
        Assert.False(useBy.Detail.Contains("먼 지원금"));
        var renewal = alerts.Single(x => x.Title.Contains("갱신일"));
        Assert.Contains("Unity Pro", renewal.Detail);
        Assert.False(renewal.Detail.Contains("Rider"));
    }

    [Test]
    public static void Gear_cannot_silently_be_over_allocated()
    {
        var (data, a, b) = TwoProjects();
        var kit = new GearItem { Name = "PS5 개발 키트", Kind = GearKind.DevKit, Quantity = 2 };
        data.Gear.Add(kit);
        data.GearAllocations.Add(new GearAllocation { GearId = kit.Id, ProjectId = a.Id, Quantity = 2 });
        Assert.Equal(0, ResourcePool.Gear(data, kit).Free);
        Assert.False(AlertGenerator.Generate(data, Today).Any(x => x.Title.Contains("장비·좌석")));

        data.GearAllocations.Add(new GearAllocation { GearId = kit.Id, ProjectId = b.Id, Quantity = 1 });
        var status = ResourcePool.Gear(data, kit);
        Assert.True(status.IsOver);
        Assert.Equal(-1, status.Free);
        Assert.Contains("PS5 개발 키트 2개 중 3개 배정", AlertGenerator.Generate(data, Today).Single(x => x.Title.Contains("많이 배정한 장비·좌석")).Detail);
    }

    [Test]
    public static void People_pool_counts_free_capacity()
    {
        var (data, a, b) = TwoProjects();
        var kim = TestData.Emp("김개발", "2026-01-01");
        var lee = TestData.Emp("이아트", "2026-01-01");
        data.Employees.Add(kim);
        data.Employees.Add(lee);
        data.Assignments.Add(new Assignment { EmployeeId = kim.Id, ProjectId = a.Id, Percent = 70 });
        data.Assignments.Add(new Assignment { EmployeeId = lee.Id, ProjectId = a.Id, Percent = 80 });
        data.Assignments.Add(new Assignment { EmployeeId = lee.Id, ProjectId = b.Id, Percent = 40 });

        var pool = ResourcePool.People(data, Today);
        Assert.Equal(2, pool.People);
        Assert.Equal(1.7m, pool.AllocatedFte); // 0.7 + 1.0(120%는 100%로)
        Assert.Equal(0.3m, pool.FreeFte);
        Assert.Equal(1, pool.OverCount);
    }

    [Test]
    public static void Deleting_things_cleans_up_their_allocations()
    {
        var (data, a, b) = TwoProjects();
        var kim = TestData.Emp("김개발", "2026-01-01");
        data.Employees.Add(kim);
        var studio = new Contractor { Name = "사운드랩" };
        data.Contractors.Add(studio);
        var pc = new GearItem { Name = "개발용 PC", Quantity = 3 };
        data.Gear.Add(pc);
        Allocate(data, a, 10_000_000m);
        data.ContractorAssignments.Add(new ContractorAssignment { ContractorId = studio.Id, ProjectId = a.Id, Role = "BGM" });
        data.ContractorAssignments.Add(new ContractorAssignment { ContractorId = studio.Id, ProjectId = b.Id, Role = "효과음" });
        data.GearAllocations.Add(new GearAllocation { GearId = pc.Id, ProjectId = a.Id, EmployeeId = kim.Id });
        data.GearAllocations.Add(new GearAllocation { GearId = pc.Id, ProjectId = b.Id, EmployeeId = kim.Id });

        var links = DataLinks.CountProjectLinks(data, a.Id);
        Assert.Equal(1, links.Capital);
        Assert.Equal(1, links.Contractors);
        Assert.Equal(1, links.Gear);
        Assert.Equal(3, links.Released);
        Assert.False(links.IsEmpty);

        DataLinks.RemoveProject(data, a);
        Assert.Equal(0, data.CapitalAllocations.Count); // 회사 풀로
        Assert.Equal(b.Id, data.ContractorAssignments.Single().ProjectId);
        Assert.Equal(b.Id, data.GearAllocations.Single().ProjectId);

        DataLinks.RemoveEmployee(data, kim);
        Assert.Null(data.GearAllocations.Single().EmployeeId); // 프로젝트 배정은 남고 쓰는 사람만 비움

        DataLinks.RemoveContractor(data, studio);
        Assert.Equal(0, data.ContractorAssignments.Count);

        DataLinks.RemoveGear(data, pc);
        Assert.Equal(0, data.GearAllocations.Count);
    }

    // ── 파일 ───────────────────────────────────────────────────────

    [Test]
    public static void Resources_round_trip_through_the_file()
    {
        var (data, a, _) = TwoProjects();
        var kim = TestData.Emp("김개발", "2026-01-01");
        data.Employees.Add(kim);
        var contractor = new Contractor { Name = "사운드랩" };
        data.Contractors.Add(contractor);
        var grant = new FundingSource { Name = "지원금", Kind = FundingKind.Grant, Amount = 50_000_000m, ReceivedDate = new DateOnly(2026, 4, 1), UseBy = new DateOnly(2026, 12, 31), Note = "협약" };
        data.FundingSources.Add(grant);
        Allocate(data, a, 30_000_000m, grant).Note = "1차";
        a.MonthlyBudget = 15_000_000m;
        data.ContractorAssignments.Add(new ContractorAssignment { ContractorId = contractor.Id, ProjectId = a.Id, Role = "BGM 작곡" });
        var seat = new GearItem { Name = "Unity Pro", Kind = GearKind.SoftwareSeat, Quantity = 3, AcquiredDate = new DateOnly(2026, 1, 5), RenewalDate = new DateOnly(2027, 1, 5) };
        data.Gear.Add(seat);
        data.GearAllocations.Add(new GearAllocation { GearId = seat.Id, ProjectId = a.Id, Quantity = 2, EmployeeId = kim.Id });

        var json = JsonDataStore.Serialize(data);
        Assert.Contains("\"kind\": \"Grant\"", json);
        Assert.Contains("\"monthlyBudget\": 15000000", json);
        var back = JsonDataStore.Deserialize(json);
        var source = back.FundingSources.Single();
        Assert.Equal("지원금", source.Name);
        Assert.Equal(new DateOnly(2026, 12, 31), source.UseBy);
        var allocation = back.CapitalAllocations.Single();
        Assert.Equal(30_000_000m, allocation.Amount);
        Assert.Equal(source.Id, allocation.SourceId);
        Assert.Equal("1차", allocation.Note);
        Assert.Equal(15_000_000m, back.Projects.Single(p => p.Id == a.Id).MonthlyBudget);
        Assert.Equal("BGM 작곡", back.ContractorAssignments.Single().Role);
        var gear = back.Gear.Single();
        Assert.Equal(GearKind.SoftwareSeat, gear.Kind);
        Assert.Equal(3, gear.Quantity);
        Assert.Equal(new DateOnly(2027, 1, 5), gear.RenewalDate);
        Assert.Equal(kim.Id, back.GearAllocations.Single().EmployeeId);
        Assert.Equal(2, back.GearAllocations.Single().Quantity);
    }

    [Test]
    public static void Old_total_budget_becomes_a_capital_allocation()
    {
        var p = Guid.NewGuid();
        var json = $$"""
            { "format": "StudioOps", "schemaVersion": 2,
              "settings": { "foundedDate": "2025-03-02" },
              "projects": [
                { "id": "{{p}}", "name": "별빛 정원", "startDate": "2025-08-10", "budget": 60000000 },
                { "name": "예산 없음" },
                { "name": "시작일 없음", "budget": 1000 } ] }
            """;
        var data = JsonDataStore.Deserialize(json);
        var moved = data.CapitalAllocations.Single(a => a.ProjectId == p);
        Assert.Equal(60_000_000m, moved.Amount);
        Assert.Equal(new DateOnly(2025, 8, 10), moved.Date);
        Assert.Null(moved.SourceId);
        Assert.Contains("총예산", moved.Note);
        Assert.Equal(new DateOnly(2025, 3, 2), data.CapitalAllocations.Single(a => a.Amount == 1000m).Date); // 시작일이 없으면 사업 개시일
        Assert.Equal(2, data.CapitalAllocations.Count);
        Assert.True(data.Projects.All(x => x.LegacyBudget is null));

        var saved = JsonDataStore.Serialize(data);
        Assert.False(saved.Contains("\"budget\"", StringComparison.Ordinal));
        Assert.Equal(2, JsonDataStore.Deserialize(saved).CapitalAllocations.Count); // 다시 읽어도 두 번 옮기지 않음
    }

    [Test]
    public static void Schema_3_assets_become_one_off_spendings_again()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var shared = Guid.NewGuid();
        var json = $$"""
            { "format": "StudioOps", "schemaVersion": 3,
              "projects": [ { "id": "{{a}}", "name": "A" }, { "id": "{{b}}", "name": "B" } ],
              "spendings": [ { "date": "2026-09-28", "title": "Steam Direct", "category": "Platform", "amount": 135000, "projectId": "{{a}}" } ],
              "assets": [
                { "id": "{{shared}}", "name": "효과음 라이브러리", "kind": "Audio", "source": "itch.io", "price": 100001, "purchaseDate": "2026-06-02",
                  "license": "MultiProject", "note": "상업용", "projectIds": [ "{{a}}", "{{b}}", "{{Guid.NewGuid()}}" ] },
                { "name": "아이콘 팩", "price": 38000, "purchaseDate": "2026-04-10", "projectIds": [] } ] }
            """;
        var data = JsonDataStore.Deserialize(json);

        Assert.Equal(StudioData.CurrentSchemaVersion, data.SchemaVersion);
        var assets = data.Spendings.Where(x => x.Category == ExpenseCategory.Assets).ToList();
        Assert.Equal(3, assets.Count);
        var first = assets.Single(x => x.Id == shared);
        Assert.Equal(a, first.ProjectId);
        Assert.Equal(50_001m, first.Amount); // 나머지 1원은 첫 프로젝트에
        Assert.Equal(50_000m, assets.Single(x => x.ProjectId == b).Amount);
        Assert.Equal("효과음 라이브러리 (프로젝트 2개가 나눔)", first.Title);
        Assert.Equal("상업용 · 산 곳: itch.io", first.Note);
        Assert.Equal(new DateOnly(2026, 6, 2), first.Date);
        var common = assets.Single(x => x.Title == "아이콘 팩");
        Assert.Null(common.ProjectId);
        Assert.Equal(38_000m, common.Amount);
        Assert.Null(data.LegacyAssets);
        Assert.False(JsonDataStore.Serialize(data).Contains("\"assets\"", StringComparison.Ordinal));
    }

    [Test]
    public static void Loading_cleans_resource_links_and_rejects_bad_values()
    {
        var p = Guid.NewGuid();
        var c = Guid.NewGuid();
        var g = Guid.NewGuid();
        var s = Guid.NewGuid();
        var gone = Guid.NewGuid();
        string File(string extra) => $$"""
            { "format": "StudioOps", "schemaVersion": 4,
              "projects": [ { "id": "{{p}}", "name": "A" } ],
              "contractors": [ { "id": "{{c}}", "name": "사운드랩" } ],
              {{extra}} }
            """;

        var data = JsonDataStore.Deserialize(File($$"""
            "fundingSources": [ { "id": "{{s}}", "name": "투자", "amount": 100, "receivedDate": "2026-01-01", "kind": 77 } ],
            "capitalAllocations": [
              { "projectId": "{{p}}", "date": "2026-02-01", "amount": 50, "sourceId": "{{gone}}", "note": null },
              { "projectId": "{{gone}}", "date": "2026-02-01", "amount": 50 } ],
            "contractorAssignments": [
              { "contractorId": "{{c}}", "projectId": "{{p}}", "role": null },
              { "contractorId": "{{c}}", "projectId": "{{p}}", "role": "중복" },
              { "contractorId": "{{gone}}", "projectId": "{{p}}" } ],
            "gear": [ { "id": "{{g}}", "name": "PC", "quantity": 2 } ],
            "gearAllocations": [
              { "gearId": "{{g}}", "projectId": "{{p}}", "quantity": 0, "employeeId": "{{gone}}" },
              { "gearId": "{{gone}}", "projectId": "{{p}}" } ]
            """));
        Assert.Equal(FundingKind.Other, data.FundingSources.Single().Kind);
        var allocation = data.CapitalAllocations.Single();
        Assert.Null(allocation.SourceId);
        Assert.Equal("", allocation.Note);
        Assert.Equal("", data.ContractorAssignments.Single().Role);
        var gearAllocation = data.GearAllocations.Single();
        Assert.Equal(1, gearAllocation.Quantity);
        Assert.Null(gearAllocation.EmployeeId);

        var negative = Assert.Throws<DataLoadException>(() => JsonDataStore.Deserialize(File(
            """ "fundingSources": [ { "name": "음수", "amount": -1, "receivedDate": "2026-01-01" } ] """)));
        Assert.Contains("자금 출처 '음수': 금액이 음수입니다", negative.Message);
        var noDate = Assert.Throws<DataLoadException>(() => JsonDataStore.Deserialize(File(
            """ "fundingSources": [ { "name": "날짜 없음", "amount": 1 } ] """)));
        Assert.Contains("자금 출처 '날짜 없음': 들어온 날이 없습니다", noDate.Message);
        var badGear = Assert.Throws<DataLoadException>(() => JsonDataStore.Deserialize(File(
            """ "gear": [ { "name": "PC", "quantity": -2 } ] """)));
        Assert.Contains("장비·좌석 'PC': 수량이 음수입니다", badGear.Message);
    }

    [Test]
    public static void Status_report_has_resource_section_without_names()
    {
        var (data, a, _) = TwoProjects();
        var kim = TestData.Emp("김개발", "2026-01-01");
        data.Employees.Add(kim);
        data.Assignments.Add(new Assignment { EmployeeId = kim.Id, ProjectId = a.Id, Percent = 60 });
        Cash(data, 100_000_000m);
        var grant = new FundingSource { Name = "콘진원 지원", Kind = FundingKind.Grant, Amount = 50_000_000m, ReceivedDate = new DateOnly(2026, 4, 1) };
        data.FundingSources.Add(grant);
        Allocate(data, a, 30_000_000m, grant);
        var studio = new Contractor { Name = "사운드랩" };
        data.Contractors.Add(studio);
        data.ContractorAssignments.Add(new ContractorAssignment { ContractorId = studio.Id, ProjectId = a.Id });
        var seat = new GearItem { Name = "Unity Pro", Kind = GearKind.SoftwareSeat, Quantity = 3 };
        data.Gear.Add(seat);
        data.GearAllocations.Add(new GearAllocation { GearId = seat.Id, ProjectId = a.Id, Quantity = 2 });

        var report = StatusReport.Build(data, Today);
        Assert.Contains("## 자원 배정 (회사 전체 풀)", report);
        Assert.Contains("- 인력: 재직 1명 중 프로젝트에 0.6명분 배정, 여유 0.4명분", report);
        Assert.Contains("- 자금: 진행 중 프로젝트에 배정 30,000,000원", report);
        Assert.Contains("- 자금 출처(정부·기관 지원금) 1건: 50,000,000원, 프로젝트에 배정 30,000,000원", report);
        Assert.Contains("- 외주 인력: 외주처 1곳을 프로젝트에 1건 배정", report);
        Assert.Contains("- 장비·툴 좌석: 1종 3개 중 2개 배정", report);
        Assert.Contains("배정 자금 30,000,000원 중", report);
        Assert.False(report.Contains("김개발"));
        Assert.False(report.Contains("사운드랩"));
    }

    [Test]
    public static void Example_file_has_resource_allocations()
    {
        var data = ExampleData.Create(Today);
        Assert.Equal(StudioData.CurrentSchemaVersion, data.SchemaVersion);
        Assert.True(data.FundingSources.Count >= 2);
        Assert.True(data.CapitalAllocations.Count >= 3);
        Assert.True(data.CapitalAllocations.Any(a => a.SourceId is not null));
        Assert.True(data.ContractorAssignments.Count >= 2);
        Assert.True(data.Gear.Count >= 4);
        Assert.True(data.GearAllocations.Count >= 4);
        Assert.True(data.Projects.Any(p => p.MonthlyBudget is > 0));
        Assert.True(data.Gear.Any(g => ResourcePool.Gear(data, g).Free > 0));
        Assert.True(ResourcePool.Capital(data, Today).Free > 0);
        Assert.Equal(0, StudioDataValidator.Check(data, Today).Count);
    }

    // ── 화면: 프로젝트 상세의 자원 배정 ─────────────────────────────

    private static (StudioSession Session, FakeDialogs Dialogs, ProjectsViewModel Vm) OpenDetail(StudioData data, Project project)
    {
        var (session, dialogs, _) = VmTestHost.Create(data);
        var vm = new ProjectsViewModel(session);
        vm.Refresh();
        vm.SelectedTab = ProjectsViewModel.TabProjects;
        vm.SelectedProject = vm.ProjectRows.Single(r => r.Model.Id == project.Id);
        return (session, dialogs, vm);
    }

    [Test]
    public static void Detail_allocates_people_from_the_pool()
    {
        var (data, a, b) = TwoProjects();
        var kim = TestData.Emp("김개발", "2026-01-01");
        var lee = TestData.Emp("이아트", "2026-01-01");
        data.Employees.Add(kim);
        data.Employees.Add(lee);
        data.Assignments.Add(new Assignment { EmployeeId = lee.Id, ProjectId = b.Id, Percent = 80, StartDate = new DateOnly(2026, 9, 21) });
        var (session, dialogs, vm) = OpenDetail(data, a);
        var panel = vm.Resources;

        Assert.True(panel.IsPeople);
        Assert.Equal("인력", panel.PeopleLabel);
        Assert.Equal("직원을 고르세요|김개발 · 여유 100%|이아트 · 여유 20%", string.Join("|", panel.EmployeeOptions.Select(o => o.Label)));
        Assert.False(panel.AddPersonCommand.CanExecute(null));

        panel.SelectedEmployee = panel.EmployeeOptions.Single(o => o.Value == kim.Id);
        Assert.Equal("100", panel.PercentText); // 남은 여유가 기본값
        panel.PercentText = "60";
        panel.AddPersonCommand.Execute(null);

        var assignment = session.Data.Assignments.Single(x => x.EmployeeId == kim.Id);
        Assert.Equal(a.Id, assignment.ProjectId);
        Assert.Equal(60, assignment.Percent);
        Assert.Equal(Today, assignment.StartDate);
        Assert.Equal("인력 1명", panel.PeopleLabel);
        Assert.Equal("전체 60% · 여유 40%", panel.People.Single().LoadText);
        Assert.False(panel.EmployeeOptions.Any(o => o.Value == kim.Id));
        Assert.Equal("", panel.PercentText);

        // 100%를 넘기면 묻고, 거절하면 넣지 않음
        panel.SelectedEmployee = panel.EmployeeOptions.Single(o => o.Value == lee.Id);
        panel.PercentText = "50";
        dialogs.ConfirmAnswers.Enqueue(false);
        panel.AddPersonCommand.Execute(null);
        Assert.Contains("130%", dialogs.Messages[^1]);
        Assert.Equal(1, session.Data.Assignments.Count(x => x.EmployeeId == lee.Id));
        panel.AddPersonCommand.Execute(null);
        Assert.Equal(2, session.Data.Assignments.Count(x => x.EmployeeId == lee.Id));
        Assert.True(panel.People.Single(p => p.EmployeeId == lee.Id).IsOver);

        // 잘못된 투입률
        panel.SelectedEmployee = panel.EmployeeOptions[0];
        Assert.False(panel.AddPersonCommand.CanExecute(null));

        // [바꾸기] → 인력 투입 탭에서 그 사람의 이 프로젝트 투입
        panel.ChangePersonCommand.Execute(panel.People.Single(p => p.EmployeeId == kim.Id));
        Assert.Equal(ProjectsViewModel.TabPeople, vm.SelectedTab);
        Assert.Equal(kim.Id, vm.SelectedPerson!.Employee.Id);
        Assert.Equal(assignment.Id, vm.SelectedAssignment!.Model.Id);

        // [빼기]: 오늘 넣은 투입은 지우고, 예전부터 하던 투입은 어제로 끝냄
        vm.SelectedTab = ProjectsViewModel.TabProjects;
        panel.RemovePersonCommand.Execute(panel.People.Single(p => p.EmployeeId == kim.Id));
        Assert.False(session.Data.Assignments.Any(x => x.EmployeeId == kim.Id));
        var older = new Assignment { EmployeeId = kim.Id, ProjectId = a.Id, Percent = 30, StartDate = new DateOnly(2026, 9, 1) };
        session.Data.Assignments.Add(older);
        vm.Refresh();
        panel.RemovePersonCommand.Execute(panel.People.Single(p => p.EmployeeId == kim.Id));
        Assert.Equal(Today.AddDays(-1), older.EndDate);
        Assert.False(panel.People.Any(p => p.EmployeeId == kim.Id));
    }

    [Test]
    public static void Detail_allocates_capital_and_checks_limits()
    {
        var (data, a, b) = TwoProjects();
        Cash(data, 100_000_000m);
        var grant = new FundingSource { Name = "콘텐츠 제작 지원", Kind = FundingKind.Grant, Amount = 30_000_000m, ReceivedDate = new DateOnly(2026, 4, 1) };
        data.FundingSources.Add(grant);
        var (session, dialogs, vm) = OpenDetail(data, a);
        var panel = vm.Resources;
        panel.IsCapital = true;
        Assert.Equal(ProjectResourcePanel.SectionCapital, panel.Section);
        Assert.Contains("아직 배정한 자금이 없습니다", panel.CapitalSummary);
        Assert.Equal("회사 현금|콘텐츠 제작 지원 · 남은 3,000만 원", string.Join("|", panel.SourceOptions.Select(o => o.Label)));

        panel.CapitalAmountText = "5천만";
        panel.CapitalNote = "1차";
        panel.AddCapitalCommand.Execute(null);
        var first = session.Data.CapitalAllocations.Single();
        Assert.Equal(50_000_000m, first.Amount);
        Assert.Null(first.SourceId);
        Assert.Equal("1차", first.Note);
        Assert.Equal(Today, first.Date);
        Assert.Equal("자금 5,000만 원", panel.CapitalLabel);
        Assert.Contains("배정 5,000만 원", panel.CapitalSummary);
        Assert.Contains("아직 어느 프로젝트에도 배정하지 않은 돈 5,000만 원", panel.PoolText);
        Assert.Equal("", panel.CapitalAmountText);

        // 출처의 남은 돈보다 많으면 묻습니다
        panel.SelectedSource = panel.SourceOptions.Single(o => o.Value == grant.Id);
        panel.CapitalAmountText = "4천만";
        dialogs.ConfirmAnswers.Enqueue(false);
        panel.AddCapitalCommand.Execute(null);
        Assert.Contains("남은 돈(30,000,000원)보다 많이", dialogs.Messages[^1]);
        Assert.Equal(1, session.Data.CapitalAllocations.Count);
        panel.AddCapitalCommand.Execute(null);
        Assert.Equal(40_000_000m, session.Data.CapitalAllocations.Single(x => x.SourceId == grant.Id).Amount);

        // 회수: 그 출처에서 배정한 것보다 많이는 못 함
        panel.SelectedSource = panel.SourceOptions.Single(o => o.Value is null);
        panel.IsWithdrawal = true;
        panel.CapitalAmountText = "6천만";
        panel.AddCapitalCommand.Execute(null);
        Assert.Contains("회사 현금에서 이 프로젝트에 배정한 돈(50,000,000원)보다 많이 회수할 수 없습니다", panel.Error);
        panel.CapitalAmountText = "1천만";
        panel.AddCapitalCommand.Execute(null);
        Assert.Equal(-10_000_000m, session.Data.CapitalAllocations.Single(x => x.Amount < 0).Amount);
        Assert.Equal(80_000_000m, ResourcePool.Allocated(session.Data, a.Id));
        Assert.False(panel.IsWithdrawal); // 기록 뒤에는 다시 '배정'
        Assert.True(panel.CapitalRows.Single(r => r.Amount < 0).IsWithdrawal);
        Assert.Equal("회수 10,000,000원", panel.CapitalRows.Single(r => r.Amount < 0).AmountText);

        // 회사 현금 중 배정하지 않은 돈보다 많으면 묻습니다(현금 1억 − 안 쓴 배정 8천만 = 2천만)
        panel.CapitalAmountText = "3천만";
        dialogs.ConfirmAnswers.Enqueue(false);
        panel.AddCapitalCommand.Execute(null);
        Assert.Contains("아직 배정하지 않은 돈(20,000,000원)보다 많이", dialogs.Messages[^1]);
        Assert.Equal(3, session.Data.CapitalAllocations.Count);

        // 지우기는 [아니요]가 기본
        var row = panel.CapitalRows.Single(r => r.Amount == 40_000_000m);
        panel.DeleteCapitalCommand.Execute(row);
        Assert.Contains("배정 기록을 지울까요", dialogs.DefaultNoQuestions[^1]);
        Assert.Equal(2, session.Data.CapitalAllocations.Count);

        // 다른 프로젝트로 바꾸면 입력 칸을 비움
        panel.CapitalAmountText = "123";
        vm.SelectedProject = vm.ProjectRows.Single(r => r.Model.Id == b.Id);
        Assert.Equal("", panel.CapitalAmountText);
        Assert.Contains("아직 배정한 자금이 없습니다", panel.CapitalSummary);
    }

    [Test]
    public static void Detail_assigns_contractors_and_gear()
    {
        var (data, a, _) = TwoProjects();
        var kim = TestData.Emp("김개발", "2026-01-01");
        data.Employees.Add(kim);
        var studio = new Contractor { Name = "사운드랩", Category = ContractorCategory.Sound };
        var archived = new Contractor { Name = "예전 외주", Archived = true };
        data.Contractors.Add(studio);
        data.Contractors.Add(archived);
        data.Orders.Add(new WorkOrder { ContractorId = studio.Id, Title = "BGM", Amount = 2_000_000m, OrderDate = new DateOnly(2026, 9, 1), ProjectId = a.Id });
        var kit = new GearItem { Name = "PS5 개발 키트", Kind = GearKind.DevKit, Quantity = 2 };
        data.Gear.Add(kit);
        var (session, dialogs, vm) = OpenDetail(data, a);
        var panel = vm.Resources;

        panel.IsContractors = true;
        Assert.Contains("발주는 있지만 배정하지 않은 외주처: 사운드랩", panel.OrderOnlyText);
        Assert.Equal("외주처를 고르세요|사운드랩 · 사운드 · 개인", string.Join("|", panel.ContractorOptions.Select(o => o.Label)));
        panel.SelectedContractor = panel.ContractorOptions[1];
        panel.ContractorRole = " BGM 작곡 ";
        panel.AddContractorCommand.Execute(null);
        var assigned = session.Data.ContractorAssignments.Single();
        Assert.Equal("BGM 작곡", assigned.Role);
        Assert.Equal("외주 1곳", panel.ContractorsLabel);
        Assert.Equal("발주 1건 · 200만 원 · 진행 중 1건", panel.ContractorRows.Single().OrdersText);
        Assert.Equal("", panel.OrderOnlyText);
        Assert.Equal(1, panel.ContractorOptions.Count);
        panel.RemoveContractorCommand.Execute(panel.ContractorRows.Single());
        Assert.Equal(0, session.Data.ContractorAssignments.Count);
        Assert.Equal(1, session.Data.Orders.Count); // 발주 기록은 그대로

        panel.IsGear = true;
        Assert.Equal("장비·좌석을 고르세요|PS5 개발 키트 · 남은 2대 / 2대", string.Join("|", panel.GearOptions.Select(o => o.Label)));
        panel.SelectedGear = panel.GearOptions[1];
        panel.SelectedGearPerson = panel.GearPersonOptions.Single(o => o.Value == kim.Id);
        panel.AddGearCommand.Execute(null);
        var allocation = session.Data.GearAllocations.Single();
        Assert.Equal(1, allocation.Quantity);
        Assert.Equal(kim.Id, allocation.EmployeeId);
        Assert.Equal("1대", panel.GearRows.Single().QuantityText);
        Assert.Equal("쓰는 사람: 김개발", panel.GearRows.Single().PersonText);
        Assert.Equal("장비·좌석 1개", panel.GearLabel);

        // 남은 것보다 많이 배정하면 묻습니다
        panel.SelectedGear = panel.GearOptions[1];
        panel.GearQuantityText = "2";
        dialogs.ConfirmAnswers.Enqueue(false);
        panel.AddGearCommand.Execute(null);
        Assert.Contains("남은 것이 1대입니다", dialogs.Messages[^1]);
        Assert.Equal(1, session.Data.GearAllocations.Count);
        panel.GearQuantityText = "0";
        panel.AddGearCommand.Execute(null);
        Assert.Contains("수량", panel.Error);

        panel.RemoveGearCommand.Execute(panel.GearRows.Single());
        Assert.Equal(0, session.Data.GearAllocations.Count);
    }

    [Test]
    public static void Closing_or_deleting_a_project_releases_its_resources()
    {
        var (data, a, b) = TwoProjects();
        var studio = new Contractor { Name = "사운드랩" };
        data.Contractors.Add(studio);
        var pc = new GearItem { Name = "개발용 PC", Quantity = 3 };
        data.Gear.Add(pc);
        data.ContractorAssignments.Add(new ContractorAssignment { ContractorId = studio.Id, ProjectId = a.Id });
        data.GearAllocations.Add(new GearAllocation { GearId = pc.Id, ProjectId = a.Id, Quantity = 2 });
        data.ContractorAssignments.Add(new ContractorAssignment { ContractorId = studio.Id, ProjectId = b.Id });
        data.GearAllocations.Add(new GearAllocation { GearId = pc.Id, ProjectId = b.Id });
        Allocate(data, b, 5_000_000m);
        var (session, dialogs, vm) = OpenDetail(data, a);

        vm.Editor.SelectedStage = Options.Find(Options.ProjectStages, ProjectStage.Closed);
        vm.SaveProjectCommand.Execute(null);
        Assert.Contains("장비·좌석 2개와 외주 인력 1곳을 회사 풀로 돌릴까요", dialogs.Messages[^1]);
        Assert.False(session.Data.GearAllocations.Any(x => x.ProjectId == a.Id));
        Assert.False(session.Data.ContractorAssignments.Any(x => x.ProjectId == a.Id));

        vm.SelectedProject = vm.ProjectRows.Single(r => r.Model.Id == b.Id);
        vm.DeleteProjectCommand.Execute(null);
        Assert.Contains("자금 배정 1건, 외주 배정 1건, 장비·좌석 배정 1건은 지워지고 회사 풀로 돌아갑니다", dialogs.DefaultNoQuestions[^1]);
        Assert.Equal(0, session.Data.CapitalAllocations.Count);
        Assert.Equal(0, session.Data.GearAllocations.Count);
    }

    // ── 화면: 자금 배정 탭 ───────────────────────────────────────────

    [Test]
    public static void Capital_tab_manages_sources_and_allocations()
    {
        var (data, a, _) = TwoProjects();
        Cash(data, 100_000_000m);
        var (session, dialogs, _) = VmTestHost.Create(data);
        var vm = new ProjectsViewModel(session);
        vm.Refresh();
        vm.ShowSection("capital");
        Assert.Equal(ProjectsViewModel.TabCapital, vm.SelectedTab);
        var capital = vm.Capital;
        Assert.Equal("회사 현금|배정하고 아직 안 쓴 돈|배정 안 한 돈|자금 출처", string.Join("|", capital.Tiles.Select(t => t.Label)));
        Assert.Equal("1억 원", capital.Tiles[2].Value);

        // 자금 출처 넣기
        capital.NewSourceCommand.Execute(null);
        Assert.True(capital.IsSourceList);
        Assert.True(capital.IsSourceMode);
        var editor = capital.SourceEditor;
        capital.SaveSourceCommand.Execute(null);
        Assert.Contains("이름", editor.Error);
        editor.Name = "시드 투자";
        editor.AmountText = "1억";
        editor.UseBy = new DateTime(2026, 1, 1);
        editor.ReceivedDate = new DateTime(2026, 5, 1);
        capital.SaveSourceCommand.Execute(null);
        Assert.Contains("사용 기한이 들어온 날보다 빠릅니다", editor.Error);
        editor.UseBy = null;
        capital.SaveSourceCommand.Execute(null);
        var source = session.Data.FundingSources.Single();
        Assert.Equal(100_000_000m, source.Amount);
        Assert.Equal("자금 출처 1", capital.SourcesLabel);
        Assert.Equal(source.Id, capital.SelectedSourceRow!.Id);
        Assert.Contains("아직 어느 프로젝트에도 배정하지 않았습니다", editor.SharesText);

        // 이 출처에서 배정
        capital.AllocateFromSourceCommand.Execute(null);
        Assert.True(capital.IsProjectList);
        Assert.True(capital.IsAllocationMode);
        var allocation = capital.AllocationEditor;
        Assert.Equal(source.Id, allocation.SelectedSource!.Value);
        capital.SaveAllocationCommand.Execute(null);
        Assert.Contains("프로젝트를 고르세요", allocation.Error);
        allocation.SelectedProject = allocation.ProjectOptions.Single(o => o.Value == a.Id);
        allocation.AmountText = "6천만";
        capital.SaveAllocationCommand.Execute(null);
        var saved = session.Data.CapitalAllocations.Single();
        Assert.Equal(60_000_000m, saved.Amount);
        Assert.Equal(source.Id, saved.SourceId);
        Assert.False(allocation.IsNew);
        Assert.Equal("배정 기록 고치기", allocation.Header);
        Assert.Equal("6,000만 원", capital.ProjectRows.Single(r => r.Id == a.Id).AllocatedText);
        Assert.Equal("4,000만 원", capital.SourceRows.Single().UnallocatedText);

        // 프로젝트 줄을 누르면 그 프로젝트의 새 배정
        capital.SelectedProjectRow = capital.ProjectRows.Single(r => r.Id == a.Id);
        Assert.True(allocation.IsNew);
        Assert.Equal(a.Id, allocation.SelectedProject!.Value);

        // 배정 기록을 골라 고치기
        capital.IsAllocationList = true;
        capital.SelectedAllocationRow = capital.AllocationRows.Single();
        Assert.Equal("60,000,000", allocation.AmountText);
        allocation.AmountText = "7천만";
        capital.SaveAllocationCommand.Execute(null);
        Assert.Equal(70_000_000m, saved.Amount);
        Assert.Equal(1, session.Data.CapitalAllocations.Count);

        // 출처를 지우면 배정은 회사 현금에서로
        capital.SelectedSourceRow = null;
        capital.IsSourceList = true;
        capital.SelectedSourceRow = capital.SourceRows.Single();
        capital.DeleteSourceCommand.Execute(null);
        Assert.Contains("'회사 현금에서 배정'으로 바뀝니다", dialogs.DefaultNoQuestions[^1]);
        Assert.Equal(0, session.Data.FundingSources.Count);
        Assert.Null(saved.SourceId);

        // 배정 기록 지우기
        capital.IsAllocationList = true;
        capital.SelectedAllocationRow = capital.AllocationRows.Single();
        capital.DeleteAllocationCommand.Execute(null);
        Assert.Equal(0, session.Data.CapitalAllocations.Count);
        Assert.True(allocation.IsNew);
    }

    // ── 화면: 장비·좌석 탭 ──────────────────────────────────────────

    [Test]
    public static void Gear_tab_registers_items_and_allocates_them()
    {
        var (data, a, _) = TwoProjects();
        var kim = TestData.Emp("김개발", "2026-01-01");
        data.Employees.Add(kim);
        var (session, dialogs, _) = VmTestHost.Create(data);
        var vm = new ProjectsViewModel(session);
        vm.Refresh();
        vm.ShowSection("gear");
        Assert.Equal(ProjectsViewModel.TabGear, vm.SelectedTab);
        var gear = vm.Gear;
        Assert.False(gear.CanAllocate);

        gear.NewCommand.Execute(null);
        gear.Editor.Name = "Unity Pro";
        gear.Editor.SelectedKind = Options.Find(Options.GearKinds, GearKind.SoftwareSeat);
        Assert.Equal("좌석 수", gear.Editor.QuantityLabel);
        gear.Editor.QuantityText = "셋";
        gear.SaveCommand.Execute(null);
        Assert.Contains("좌석 수", gear.Editor.Error);
        gear.Editor.QuantityText = "3";
        gear.Editor.RenewalDate = new DateTime(2026, 10, 20);
        gear.SaveCommand.Execute(null);
        var item = session.Data.Gear.Single();
        Assert.Equal(3, item.Quantity);
        Assert.True(gear.CanAllocate);
        Assert.Equal(item.Id, gear.SelectedRow!.Id);
        Assert.True(gear.SelectedRow.IsRenewalSoon);

        gear.SelectedProject = gear.ProjectOptions.Single(o => o.Value == a.Id);
        gear.SelectedPerson = gear.PersonOptions.Single(o => o.Value == kim.Id);
        gear.AllocationQuantityText = "2";
        gear.AddAllocationCommand.Execute(null);
        Assert.Equal(2, session.Data.GearAllocations.Single().Quantity);
        Assert.Equal("1석", gear.Rows.Single().FreeText);
        Assert.Equal("던전 크래프트 2", gear.Rows.Single().ProjectsText);
        Assert.Contains("가진 것 3석 중 2석 배정", gear.AllocationSummary);

        // 배정한 수보다 적게 줄이면 묻습니다
        gear.Editor.QuantityText = "1";
        dialogs.ConfirmAnswers.Enqueue(false);
        gear.SaveCommand.Execute(null);
        Assert.Equal(3, item.Quantity);
        gear.SaveCommand.Execute(null);
        Assert.Equal(1, item.Quantity);
        Assert.True(gear.Rows.Single().IsOver);
        Assert.Equal("1석 부족", gear.Rows.Single().FreeText);

        // 상세의 자원 배정에도 보임
        vm.SelectedTab = ProjectsViewModel.TabProjects;
        vm.SelectedProject = vm.ProjectRows.Single(r => r.Model.Id == a.Id);
        Assert.Equal("Unity Pro", vm.Resources.GearRows.Single().Name);
        Assert.Equal("2석", vm.Resources.GearRows.Single().QuantityText);

        gear.RemoveAllocationCommand.Execute(gear.Allocations.Single());
        Assert.Equal(0, session.Data.GearAllocations.Count);
        gear.DeleteCommand.Execute(null);
        Assert.Equal(0, session.Data.Gear.Count);
        Assert.False(gear.CanAllocate);
    }

    // ── 화면: 한눈에 보기·외주·사용법 ────────────────────────────────

    [Test]
    public static void Overview_shows_the_resource_pool()
    {
        var (data, a, _) = TwoProjects();
        var kim = TestData.Emp("김개발", "2026-01-01");
        data.Employees.Add(kim);
        data.Assignments.Add(new Assignment { EmployeeId = kim.Id, ProjectId = a.Id, Percent = 60 });
        Cash(data, 100_000_000m);
        Allocate(data, a, 60_000_000m);
        var studio = new Contractor { Name = "사운드랩" };
        data.Contractors.Add(studio);
        data.ContractorAssignments.Add(new ContractorAssignment { ContractorId = studio.Id, ProjectId = a.Id });
        var pc = new GearItem { Name = "개발용 PC", Quantity = 3 };
        data.Gear.Add(pc);
        data.GearAllocations.Add(new GearAllocation { GearId = pc.Id, ProjectId = a.Id, Quantity = 2 });
        var (session, _, _) = VmTestHost.Create(data);
        var vm = new ProjectsViewModel(session);
        vm.Refresh();

        Assert.Equal("인력|자금|외주 인력|장비·툴 좌석", string.Join("|", vm.PoolTiles.Select(t => t.Label)));
        Assert.Equal("여유 0.4명분", vm.PoolTiles[0].Value);
        Assert.Equal("projects:people", vm.PoolTiles[0].Target);
        Assert.True(vm.PoolTiles[1].Value.StartsWith("배정 안 한 돈 ", StringComparison.Ordinal), vm.PoolTiles[1].Value);
        Assert.Equal("projects:capital", vm.PoolTiles[1].Target);
        Assert.Equal("1곳 배정", vm.PoolTiles[2].Value);
        Assert.Equal("contractors", vm.PoolTiles[2].Target);
        Assert.Equal("남은 것 1개", vm.PoolTiles[3].Value);
        Assert.Equal("projects:gear", vm.PoolTiles[3].Target);
        Assert.True(vm.Cards.Single(c => c.Model.Id == a.Id).BudgetText.StartsWith("배정 자금 6,000만 원 중", StringComparison.Ordinal), vm.Cards.Single(c => c.Model.Id == a.Id).BudgetText);

        var main = new MainViewModel(session);
        main.Navigate("projects:capital");
        Assert.Equal(ProjectsViewModel.TabCapital, main.Projects.SelectedTab);
        main.Navigate("projects:gear");
        Assert.Equal(ProjectsViewModel.TabGear, main.Projects.SelectedTab);

        var guide = new TutorialViewModel(session);
        guide.Refresh();
        Assert.Contains("배정 자금 6,000만 원", guide.Steps.Single(s => s.Number == 5).Status);
    }

    [Test]
    public static void Contractor_list_shows_assigned_projects_and_cleans_up_on_delete()
    {
        var (data, a, _) = TwoProjects();
        var studio = new Contractor { Name = "사운드랩" };
        data.Contractors.Add(studio);
        data.ContractorAssignments.Add(new ContractorAssignment { ContractorId = studio.Id, ProjectId = a.Id });
        var (session, dialogs, _) = VmTestHost.Create(data);
        var vm = new ContractorsViewModel(session);
        vm.Refresh();
        Assert.Equal("프로젝트: 던전 크래프트", vm.Contractors.Single().ProjectsText);

        vm.SelectedContractor = vm.Contractors.Single();
        vm.DeleteContractorCommand.Execute(null);
        Assert.Contains("프로젝트 배정 1건도 함께 지워집니다", dialogs.Messages[^1]);
        Assert.Equal(0, session.Data.Contractors.Count);
        Assert.Equal(0, session.Data.ContractorAssignments.Count);
    }
}
