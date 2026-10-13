using StudioOps.Core.Models;
using StudioOps.Core.Persistence;
using StudioOps.Core.Services;
using StudioOps.ViewModels;
using StudioOps.ViewModels.Infrastructure;

namespace StudioOps.Tests;

/// <summary>프로젝트 화면(정보·인력 투입·비용 기록·수수료 계산기).</summary>
public static class ProjectPageTests
{
    private static readonly DateOnly Today = VmTestHost.Today;

    private static (StudioData Data, Employee Kim, Employee Lee) TwoPeople()
    {
        var data = new StudioData();
        var kim = new Employee { Name = "김개발", Role = "프로그래머", StartDate = new DateOnly(2026, 1, 1), MonthlySalary = 3_000_000m };
        var lee = new Employee { Name = "이아트", Role = "아티스트", StartDate = new DateOnly(2026, 1, 1), MonthlySalary = 3_000_000m };
        data.Employees.Add(kim);
        data.Employees.Add(lee);
        return (data, kim, lee);
    }

    [Test]
    public static void Project_is_created_and_detail_is_shown()
    {
        var (data, kim, _) = TwoPeople();
        var (session, _, path) = VmTestHost.Create(data);
        var vm = new ProjectsViewModel(session);
        vm.Refresh();
        Assert.False(vm.HasProjects);
        Assert.Equal(Today.ToDateTime(TimeOnly.MinValue), vm.Editor.StartDate); // 새 프로젝트 시작일 = 오늘

        vm.NewProjectCommand.Execute(null);
        vm.Editor.Name = "  던전 크래프트 ";
        vm.Editor.SelectedEngine = Options.Find(Options.Engines, GameEngine.Unreal);
        vm.Editor.StartDate = new DateTime(2026, 3, 1);
        vm.Editor.LaunchDate = new DateTime(2027, 5, 20);
        vm.Editor.MonthlyBudgetText = "1,500만";
        vm.SaveProjectCommand.Execute(null);

        Assert.Equal("", vm.Editor.Error);
        var project = session.Data.Projects.Single();
        Assert.Equal("던전 크래프트", project.Name);
        Assert.Equal(15_000_000m, project.MonthlyBudget);
        Assert.Equal(new DateOnly(2027, 5, 20), project.LaunchDate);
        Assert.False(vm.Editor.IsNew);
        Assert.True(vm.DeleteProjectCommand.CanExecute(null));
        Assert.True(vm.HasProjects);
        Assert.True(vm.HasDetail);
        Assert.Equal("던전 크래프트", vm.DetailTitle);
        Assert.Contains("출시 예정 2027-05-20", vm.DetailMeta);
        Assert.Equal(4, vm.DetailTiles.Count);
        Assert.Equal(12, vm.DetailBars.Count);
        Assert.Equal(GameEngine.Unreal, vm.Fee.SelectedEngine.Value); // 수수료 계산기 엔진도 맞춤
        Assert.Equal(1, vm.ProjectRows.Count);
        Assert.Equal(1, vm.Cards.Count);
        Assert.Equal(1, JsonDataStore.ReadFile(path).Projects.Count);

        // 사람을 넣으면 상세에 보이고 인건비가 나뉨
        session.Data.Assignments.Add(new Assignment { EmployeeId = kim.Id, ProjectId = project.Id, Percent = 50 });
        vm.Refresh();
        Assert.Equal(1, vm.Resources.People.Count);
        Assert.Equal("50%", vm.Resources.People[0].PercentText);
        Assert.Equal("전체 50% · 여유 50%", vm.Resources.People[0].LoadText);
        Assert.True(vm.DetailLines.Any(l => l.Label == "직원 인건비"));
        Assert.True(vm.DetailLines[^1].IsTotal);
    }

    [Test]
    public static void Project_editor_rejects_bad_input()
    {
        var (session, _, _) = VmTestHost.Create();
        var vm = new ProjectsViewModel(session);
        vm.Refresh();

        vm.SaveProjectCommand.Execute(null);
        Assert.Contains("이름", vm.Editor.Error);

        vm.Editor.Name = "A";
        vm.Editor.StartDate = new DateTime(2026, 5, 1);
        vm.Editor.LaunchDate = new DateTime(2026, 4, 1);
        vm.SaveProjectCommand.Execute(null);
        Assert.Contains("출시일", vm.Editor.Error);

        vm.Editor.LaunchDate = null;
        vm.Editor.MonthlyBudgetText = "많이";
        vm.SaveProjectCommand.Execute(null);
        Assert.Contains("월 예산", vm.Editor.Error);
        Assert.Equal(0, session.Data.Projects.Count);

        // 화면을 떠날 때 WPF가 보내는 null은 무시
        vm.Editor.SelectedStage = Options.Find(Options.ProjectStages, ProjectStage.Live);
        vm.Editor.SelectedStage = null!;
        vm.Editor.SelectedEngine = null!;
        Assert.Equal(ProjectStage.Live, vm.Editor.SelectedStage.Value);
        Assert.Equal(GameEngine.Other, vm.Editor.SelectedEngine.Value);
    }

    [Test]
    public static void Closing_a_project_can_end_its_assignments_today()
    {
        var (data, kim, lee) = TwoPeople();
        var project = new Project { Name = "A", StartDate = new DateOnly(2026, 1, 1) };
        data.Projects.Add(project);
        data.Assignments.Add(new Assignment { EmployeeId = kim.Id, ProjectId = project.Id, Percent = 100 });
        data.Assignments.Add(new Assignment { EmployeeId = lee.Id, ProjectId = project.Id, Percent = 50, EndDate = new DateOnly(2026, 6, 30) });
        var (session, dialogs, _) = VmTestHost.Create(data);
        var vm = new ProjectsViewModel(session);
        vm.Refresh();
        vm.SelectedProject = vm.ProjectRows.Single();

        vm.Editor.SelectedStage = Options.Find(Options.ProjectStages, ProjectStage.Closed);
        vm.SaveProjectCommand.Execute(null);

        Assert.Contains("아직 투입 중인 직원이 1명", dialogs.Messages.Last());
        Assert.Equal(Today, data.Assignments[0].EndDate);
        Assert.Equal(new DateOnly(2026, 6, 30), data.Assignments[1].EndDate); // 이미 끝난 투입은 그대로
        Assert.Equal(0, vm.Cards.Count); // 종료한 프로젝트 카드는 숨김
        vm.ShowClosed = true;
        Assert.Equal(1, vm.Cards.Count);
    }

    [Test]
    public static void Deleting_a_project_asks_with_link_counts_and_moves_records_to_common()
    {
        var (data, kim, _) = TwoPeople();
        var project = new Project { Name = "A" };
        var contractor = new Contractor { Name = "외주" };
        data.Projects.Add(project);
        data.Contractors.Add(contractor);
        data.Assignments.Add(new Assignment { EmployeeId = kim.Id, ProjectId = project.Id });
        data.Orders.Add(new WorkOrder { ContractorId = contractor.Id, Title = "BGM", OrderDate = Today, Amount = 1, ProjectId = project.Id });
        data.Spendings.Add(new Spending { Date = Today, Title = "에셋", Amount = 1, ProjectId = project.Id });
        data.Tasks.Add(new WorkTask { Title = "빌드", ProjectId = project.Id });
        var (session, dialogs, _) = VmTestHost.Create(data);
        var vm = new ProjectsViewModel(session);
        vm.Refresh();
        vm.SelectedProject = vm.ProjectRows.Single();
        Assert.Contains("투입 1건", vm.DetailLinksText);

        dialogs.ConfirmResult = false;
        vm.DeleteProjectCommand.Execute(null);
        Assert.Equal(1, data.Projects.Count);
        var question = dialogs.DefaultNoQuestions.Single();
        Assert.Contains("투입 기록 1건은 지워지고", question);
        Assert.Contains("3건은 '공통(프로젝트 없음)'으로", question);

        dialogs.ConfirmResult = true;
        vm.DeleteProjectCommand.Execute(null);
        Assert.Equal(0, data.Projects.Count);
        Assert.Equal(0, data.Assignments.Count);
        Assert.Null(data.Orders[0].ProjectId);
        Assert.Null(data.Spendings[0].ProjectId);
        Assert.Null(data.Tasks[0].ProjectId);
        Assert.True(vm.Editor.IsNew);
        Assert.False(vm.HasDetail);
    }

    [Test]
    public static void Assignment_change_can_start_today_and_keep_past_costs()
    {
        var (data, kim, _) = TwoPeople();
        var a = new Project { Name = "A", StartDate = new DateOnly(2026, 1, 1) };
        var b = new Project { Name = "B", StartDate = new DateOnly(2026, 1, 1) };
        data.Projects.Add(a);
        data.Projects.Add(b);
        var (session, dialogs, _) = VmTestHost.Create(data);
        var vm = new ProjectsViewModel(session);
        vm.Refresh();
        Assert.Equal(2, vm.People.Count);
        Assert.False(vm.NewAssignmentCommand.CanExecute(null)); // 사람을 고르기 전

        vm.SelectedPerson = vm.People.First(p => p.Employee.Id == kim.Id);
        Assert.True(vm.HasSelectedPerson);
        Assert.Equal("100", vm.AssignmentEditor.PercentText); // 비어 있는 몫
        Assert.Equal(a.Id, vm.AssignmentEditor.SelectedProject!.Value); // 아직 넣지 않은 첫 프로젝트

        vm.AssignmentEditor.StartDate = new DateTime(2026, 1, 1);
        vm.AssignmentEditor.PercentText = "60%";
        vm.SaveAssignmentCommand.Execute(null);
        Assert.Equal("", vm.AssignmentEditor.Error);
        Assert.Equal(1, data.Assignments.Count);
        Assert.Equal(60, data.Assignments[0].Percent);
        Assert.Equal("40", vm.AssignmentEditor.PercentText); // 다음 칸은 남은 40%
        Assert.Equal(b.Id, vm.AssignmentEditor.SelectedProject!.Value);

        // 같은 프로젝트를 같은 기간에 또 넣으면 막음
        vm.AssignmentEditor.SelectedProject = vm.AssignmentEditor.ProjectOptions.First(o => o.Value == a.Id);
        vm.SaveAssignmentCommand.Execute(null);
        Assert.Contains("이미 같은 기간에 넣은 프로젝트", vm.AssignmentEditor.Error);
        Assert.Equal(1, data.Assignments.Count);

        // 비율만 바꾸고 '오늘부터'를 고르면 기록을 둘로 나눔
        vm.SelectedAssignment = vm.PersonAssignments.Single();
        vm.AssignmentEditor.PercentText = "30";
        dialogs.ConfirmAnswers.Enqueue(true);
        vm.SaveAssignmentCommand.Execute(null);
        Assert.Equal(2, data.Assignments.Count);
        Assert.Equal(Today.AddDays(-1), data.Assignments[0].EndDate);
        Assert.Equal(60, data.Assignments[0].Percent);
        Assert.Equal(Today, data.Assignments[1].StartDate);
        Assert.Equal(30, data.Assignments[1].Percent);
        Assert.Equal(30, ProjectCosts.LoadOn(data, kim, Today).TotalPercent);
        Assert.Equal(60, ProjectCosts.LoadOn(data, kim, Today.AddDays(-1)).TotalPercent);

        // 오늘 시작한 기록은 묻지 않고 그대로 고침
        var asked = dialogs.Messages.Count;
        vm.SelectedAssignment = vm.PersonAssignments.First(r => r.Model.Percent == 30);
        vm.AssignmentEditor.PercentText = "50";
        vm.SaveAssignmentCommand.Execute(null);
        Assert.Equal(asked, dialogs.Messages.Count);
        Assert.Equal(2, data.Assignments.Count);
        Assert.Equal(50, data.Assignments[1].Percent);

        // 오늘로 끝내기
        vm.SelectedAssignment = vm.PersonAssignments.First(r => r.IsActive);
        Assert.True(vm.EndAssignmentCommand.CanExecute(null));
        vm.EndAssignmentCommand.Execute(null);
        Assert.Equal(Today, data.Assignments[1].EndDate);
    }

    [Test]
    public static void Over_allocation_is_shown_in_red_segment_terms()
    {
        var (data, kim, _) = TwoPeople();
        var a = new Project { Name = "A" };
        var b = new Project { Name = "B" };
        data.Projects.Add(a);
        data.Projects.Add(b);
        data.Assignments.Add(new Assignment { EmployeeId = kim.Id, ProjectId = a.Id, Percent = 80 });
        data.Assignments.Add(new Assignment { EmployeeId = kim.Id, ProjectId = b.Id, Percent = 40 });
        var (session, _, _) = VmTestHost.Create(data);
        var vm = new ProjectsViewModel(session);
        vm.Refresh();

        var row = vm.People.First(p => p.Employee.Id == kim.Id);
        Assert.True(row.IsOver);
        Assert.Equal("120% · 20% 넘침", row.TotalText);
        Assert.Equal(2, row.Segments.Count);
        Assert.True(Math.Abs(row.Segments.Sum(s => s.Ratio) - 1d) < 1e-9); // 막대는 120%를 꽉 채움
        // 비용은 100%로 줄여 나눔(80:40 → 0.7명분 : 0.3명분), 넣지 않은 이아트는 공통
        Assert.Equal("오늘 재직 2명 → A 0.7명분 · B 0.3명분 · 공통 1명분", vm.FteSummary);
    }

    [Test]
    public static void Cost_records_save_one_off_and_monthly_costs_to_projects()
    {
        var data = new StudioData();
        var project = new Project { Name = "A" };
        data.Projects.Add(project);
        var (session, dialogs, _) = VmTestHost.Create(data);
        var vm = new ProjectsViewModel(session);
        vm.Refresh();

        // 한 번 낸 돈
        vm.CostFilter = vm.CostFilterOptions.First(o => o.Value == project.Id.ToString());
        vm.NewCostCommand.Execute(null);
        Assert.Equal(project.Id, vm.CostEditor.SelectedProject!.Value); // 거르기에서 고른 프로젝트로 채움
        vm.SaveCostCommand.Execute(null);
        Assert.Contains("무엇에 쓴 돈", vm.CostEditor.Error);
        vm.CostEditor.Title = "Steam Direct 등록비";
        vm.CostEditor.SelectedCategory = Options.Find(Options.ExpenseCategories, ExpenseCategory.Platform);
        Assert.Contains("Steam Direct", vm.CostEditor.CategoryHelp);
        vm.CostEditor.AmountText = "135,000";
        vm.SaveCostCommand.Execute(null);
        var spending = data.Spendings.Single();
        Assert.Equal(135_000m, spending.Amount);
        Assert.Equal(Today, spending.Date);
        Assert.Equal(project.Id, spending.ProjectId);
        Assert.False(vm.CostEditor.IsNew);
        Assert.False(vm.CostEditor.CanChangeKind);

        // 매달 나가는 돈
        vm.NewCostCommand.Execute(null);
        vm.CostEditor.IsRecurring = true;
        Assert.Equal("월 금액 (원)", vm.CostEditor.AmountLabel);
        vm.CostEditor.Title = "AWS";
        vm.CostEditor.SelectedCategory = Options.Find(Options.ExpenseCategories, ExpenseCategory.Server);
        vm.CostEditor.AmountText = "18만";
        vm.CostEditor.StartDate = new DateTime(2026, 9, 1);
        vm.SaveCostCommand.Execute(null);
        var expense = data.Expenses.Single();
        Assert.Equal(180_000m, expense.MonthlyAmount);
        Assert.Equal(new DateOnly(2026, 9, 1), expense.StartDate);
        Assert.Equal(project.Id, expense.ProjectId);
        Assert.Equal(2, vm.CostRows.Count);
        Assert.True(vm.CostRows[0].IsRecurring); // 사용 중인 매달 비용이 먼저
        Assert.Contains("월 180,000원", vm.CostSummary);

        // 사용 중을 끄면 오늘이 끝나는 날, 다시 켜면 지움
        vm.CostEditor.Active = false;
        vm.SaveCostCommand.Execute(null);
        Assert.Equal(Today, expense.EndDate);
        Assert.False(expense.Active);
        Assert.True(expense.WasChargedOn(new DateOnly(2026, 9, 15))); // 지난 비용은 남음
        vm.CostEditor.Active = true;
        vm.SaveCostCommand.Execute(null);
        Assert.Null(expense.EndDate);

        // 시작일이 끝난 날보다 늦으면 막음
        vm.CostEditor.Active = false;
        vm.CostEditor.StartDate = new DateTime(2026, 12, 1);
        vm.SaveCostCommand.Execute(null);
        Assert.Contains("시작일이 끝난 날", vm.CostEditor.Error);
        Assert.True(expense.Active);

        // 매달 비용 삭제는 기본 [아니요]로 물음
        vm.SelectedCost = vm.CostRows.First(r => r.IsRecurring);
        dialogs.ConfirmResult = false;
        vm.DeleteCostCommand.Execute(null);
        Assert.Equal(1, data.Expenses.Count);
        Assert.Contains("'사용 중'을 끄세요", dialogs.DefaultNoQuestions.Single());

        // 공통만 거르기
        vm.CostFilter = vm.CostFilterOptions.First(o => o.Label == Pickers.CommonProject);
        Assert.Equal(0, vm.CostRows.Count);
    }

    [Test]
    public static void Unlinked_revenue_can_be_linked_by_source()
    {
        var data = new StudioData();
        var project = new Project { Name = "A", Stage = ProjectStage.Live, LaunchDate = new DateOnly(2026, 1, 15) };
        data.Projects.Add(project);
        data.Revenues.Add(new RevenueRecord { Year = 2026, Month = 8, Amount = 5_000_000m, Source = "Steam" });
        data.Revenues.Add(new RevenueRecord { Year = 2026, Month = 9, Amount = 4_000_000m, Source = "Steam" });
        data.Revenues.Add(new RevenueRecord { Year = 2026, Month = 9, Amount = 1_000_000m, Source = "외주 개발" });
        var (session, _, _) = VmTestHost.Create(data);
        var vm = new ProjectsViewModel(session);
        vm.Refresh();
        vm.SelectedProject = vm.ProjectRows.Single();

        Assert.True(vm.HasUnlinkedRevenue);
        Assert.Equal(3, vm.UnlinkedSources.Count); // 모두 + Steam + 외주 개발
        Assert.Equal("Steam", vm.SelectedUnlinkedSource!.Value); // 가장 많은 출처
        vm.LinkRevenueCommand.Execute(null);

        Assert.Equal(2, data.Revenues.Count(r => r.ProjectId == project.Id));
        Assert.Null(data.Revenues.Single(r => r.Source == "외주 개발").ProjectId);
        Assert.Equal("900만 원", vm.DetailTiles.Single(t => t.Label == "매출 · 손익").Value);
        Assert.True(vm.HasUnlinkedRevenue);
        Assert.Equal(2, vm.UnlinkedSources.Count); // 남은 1건: 모두 + 외주 개발
    }

    [Test]
    public static void Overview_splits_this_month_money_across_projects_and_common()
    {
        var data = ExampleData.Create(Today);
        var (session, _, _) = VmTestHost.Create(data);
        var vm = new ProjectsViewModel(session);
        vm.Refresh();

        Assert.True(vm.HasMoney);
        Assert.Equal(3, vm.Cards.Count);
        Assert.True(vm.MoneySplit.Count(s => !s.IsCommon) == 3);
        Assert.True(vm.MoneySplit.Last().IsCommon);
        Assert.True(Math.Abs(vm.MoneySplit.Sum(s => s.Ratio) - 1d) < 1e-9);
        var total = ProjectCosts.CurrentMonth(data, Today).Sum(c => c.Total);
        Assert.Equal($"이번 달 {Fmt.Money(Math.Round(total, 0))}", vm.MonthTotalText);

        // 이번 달 인건비 합 = 대시보드 월 소진액의 인건비
        var staff = ProjectCosts.CurrentMonth(data, Today).Sum(c => c.Staff);
        Assert.Equal(Math.Round(FinanceAnalyzer.Summarize(data, Today).MonthlyStaffCost, 0), Math.Round(staff, 0));

        // 카드를 누르면 프로젝트 탭의 그 프로젝트로
        var card = vm.Cards.First(c => c.Name == "던전 크래프트");
        vm.OpenProjectCommand.Execute(card);
        Assert.Equal(ProjectsViewModel.TabProjects, vm.SelectedTab);
        Assert.Equal("던전 크래프트", vm.DetailTitle);
        Assert.Equal(4, vm.Resources.People.Count);
        Assert.Contains("개발비", vm.DetailTiles[1].Caption);
    }

    [Test]
    public static void Project_tab_shows_the_first_project_unless_a_new_one_is_being_written()
    {
        var (session, _, _) = VmTestHost.Create(ExampleData.Create(Today));
        var vm = new ProjectsViewModel(session);
        vm.Refresh();
        Assert.True(vm.HasDetail);
        Assert.Equal("별빛 정원", vm.DetailTitle);
        Assert.Equal("별빛 정원", vm.SelectedProject!.Name);
        Assert.False(vm.IsEditorOpen);
        Assert.False(vm.Editor.IsNew);

        vm.ToggleEditorCommand.Execute(null);
        Assert.True(vm.IsEditorOpen);

        vm.NewProjectCommand.Execute(null);
        vm.Editor.Name = "쓰는 중";
        vm.Refresh(); // 다른 화면에 다녀와도 쓰던 새 프로젝트 칸은 그대로
        Assert.False(vm.HasDetail);
        Assert.True(vm.IsEditorOpen);
        Assert.Equal("쓰는 중", vm.Editor.Name);

        vm.SelectedProject = vm.ProjectRows[1];
        Assert.False(vm.IsEditorOpen);
        Assert.Equal(vm.ProjectRows[1].Name, vm.DetailTitle);
    }

    [Test]
    public static void Fee_calculator_follows_inputs()
    {
        var (session, _, _) = VmTestHost.Create();
        var vm = new ProjectsViewModel(session);
        var fee = vm.Fee;
        Assert.True(fee.HasResult);
        Assert.Equal("30,000,000원", fee.StoreFeeText); // 1억 × 30%

        fee.SelectedEngine = Options.Find(Options.Engines, GameEngine.Unreal);
        fee.GrossText = "20억";
        Assert.Equal("600,000,000원", fee.StoreFeeText);
        Assert.Equal("32,500,000원", fee.RoyaltyText); // (20억 − 100만 달러 × 1,350) × 5%
        Assert.Equal("1,367,500,000원", fee.NetText);
        Assert.Contains("68.4%", fee.NetShareText);

        fee.SelectedChannel = Options.SalesChannels.First(o => o.Value == SalesChannel.EpicGamesStore);
        Assert.Equal("0원", fee.RoyaltyText); // 에픽 스토어 매출에는 로열티 없음
        Assert.True(fee.Notes.Any(n => n.Contains("에픽게임즈 스토어 매출에는 로열티가 없습니다", StringComparison.Ordinal)));

        fee.SelectedChannel = Options.SalesChannels.First(o => o.Value == SalesChannel.Custom);
        Assert.True(fee.IsCustom);
        fee.CustomRateText = "abc";
        Assert.False(fee.HasResult);
        Assert.Contains("수수료율", fee.Error);
        fee.CustomRateText = "10";
        Assert.Equal("200,000,000원", fee.StoreFeeText);

        fee.GrossText = "";
        Assert.False(fee.HasResult);
        Assert.Equal("—", fee.NetText);

        vm.OpenSourceCommand.Execute(vm.Sources[0]);
        Assert.Equal(vm.Sources[0].Url, ((FakeDialogs)session.Dialogs).Opened.Single());
        Assert.Equal(CostGuide.Entries.Select(e => e.Group).Distinct().Count(), vm.GuideGroups.Count);
    }

    [Test]
    public static void Sections_open_the_right_tab()
    {
        var (session, _, _) = VmTestHost.Create();
        var main = new MainViewModel(session);
        main.Navigate("projects:people");
        Assert.Equal(ProjectsViewModel.TabPeople, main.Projects.SelectedTab);
        main.Navigate("projects:costs");
        Assert.Equal(ProjectsViewModel.TabCosts, main.Projects.SelectedTab);
        main.Navigate("projects:guide");
        Assert.Equal(ProjectsViewModel.TabGuide, main.Projects.SelectedTab);
        main.Projects.SelectedTab = -1; // 화면을 떠날 때 WPF가 보내는 값
        Assert.Equal(ProjectsViewModel.TabGuide, main.Projects.SelectedTab);
        main.Navigate("org:tasks");
        Assert.Equal(OrgViewModel.TabTasks, main.Org.SelectedTab);
    }
}

/// <summary>조직·할 일 화면.</summary>
public static class OrgPageTests
{
    private static readonly DateOnly Today = VmTestHost.Today;

    [Test]
    public static void Org_chart_puts_lead_above_members_with_current_work_and_deadlines()
    {
        var data = ExampleData.Create(Today);
        var (session, _, _) = VmTestHost.Create(data);
        var vm = new OrgViewModel(session);
        vm.Refresh();

        Assert.Equal("예시 스튜디오", vm.CompanyTitle);
        Assert.Contains("재직 4명 · 팀 2개", vm.CompanyDetail);
        Assert.Equal(2, vm.Teams.Count); // 모두 팀에 속해 '팀 미배정'은 없음
        Assert.True(vm.Teams[0].IsFirst && vm.Teams[^1].IsLast);

        var dev = vm.Teams.Single(t => t.Name == "개발팀");
        Assert.Equal("김개발", dev.Lead!.Name);
        Assert.True(dev.Lead.IsLead);
        Assert.Equal("박신입", dev.Members.Single().Name);
        Assert.True(dev.Members.Single().IsLastMember);
        Assert.Contains("던전 크래프트", dev.ProjectsText);

        // 팀장: 진행 중인 일이 먼저, 그다음 마감 빠른 순
        var lead = dev.Lead;
        Assert.Equal("던전 생성기 리팩터링", lead.Lines[0].Title);
        Assert.True(lead.Lines[0].IsInProgress);
        Assert.Equal("D-6", lead.Lines[0].DueText);
        Assert.Equal("별빛 정원 1.3 패치 빌드", lead.Lines[1].Title);
        Assert.Equal(DueState.Soon, lead.Lines[1].State);
        Assert.Contains("별빛 정원 30%", lead.ProjectsText);

        // 팀원: 마감 지난 일 표시
        var park = dev.Members.Single();
        Assert.Equal(1, park.OverdueCount);
        Assert.Equal("지남 1", park.OverdueText);
        Assert.True(park.Lines.Any(l => l.State == DueState.Overdue && l.DueText == "2일 지남"));
        Assert.True(dev.HasOverdue);

        Assert.True(vm.HasUnassignedTasks);
        Assert.Contains("1건", vm.UnassignedTaskText);
    }

    [Test]
    public static void Team_editor_moves_members_and_keeps_one_lead_per_person()
    {
        var data = new StudioData();
        var a = new Employee { Name = "가", StartDate = new DateOnly(2026, 1, 1) };
        var b = new Employee { Name = "나", StartDate = new DateOnly(2026, 1, 1) };
        var c = new Employee { Name = "다", StartDate = new DateOnly(2026, 1, 1) };
        data.Employees.AddRange(new[] { a, b, c });
        var (session, dialogs, path) = VmTestHost.Create(data);
        var vm = new OrgViewModel(session);
        vm.Refresh();
        Assert.True(vm.HasPeople);
        Assert.Equal("팀 미배정", vm.Teams.Single().Name); // 팀이 없으면 모두 미배정
        Assert.Equal(3, vm.Teams.Single().Members.Count);

        vm.SaveTeamCommand.Execute(null);
        Assert.Contains("팀 이름", vm.TeamEditor.Error);

        // 개발팀: 팀장 가, 팀원 나
        vm.TeamEditor.Name = "개발팀";
        vm.TeamEditor.SelectedLead = vm.TeamEditor.LeadOptions.First(o => o.Value == a.Id);
        Assert.True(vm.TeamEditor.Members.Single(m => m.Id == a.Id).IsChecked); // 팀장은 자동으로 팀원
        vm.TeamEditor.Members.Single(m => m.Id == b.Id).IsChecked = true;
        vm.SaveTeamCommand.Execute(null);
        var dev = data.Teams.Single();
        Assert.Equal(a.Id, dev.LeadId);
        Assert.Equal(dev.Id, a.TeamId);
        Assert.Equal(dev.Id, b.TeamId);
        Assert.Null(c.TeamId);
        Assert.Equal(2, vm.Teams.Count); // 개발팀 + 미배정(다)
        Assert.True(vm.Teams[0].IsSelected);

        // 같은 이름은 막음
        vm.NewTeamCommand.Execute(null);
        vm.TeamEditor.Name = "개발팀";
        vm.SaveTeamCommand.Execute(null);
        Assert.Contains("같은 이름", vm.TeamEditor.Error);

        // 아트팀이 '가'를 데려오면 개발팀의 팀장 자리는 빔
        vm.TeamEditor.Name = "아트팀";
        Assert.Contains("지금 개발팀", vm.TeamEditor.Members.Single(m => m.Id == a.Id).Detail);
        vm.TeamEditor.SelectedLead = vm.TeamEditor.LeadOptions.First(o => o.Value == a.Id);
        vm.TeamEditor.Members.Single(m => m.Id == c.Id).IsChecked = true;
        vm.SaveTeamCommand.Execute(null);
        var art = data.Teams.Single(t => t.Name == "아트팀");
        Assert.Equal(art.Id, a.TeamId);
        Assert.Null(dev.LeadId);
        Assert.True(vm.Teams.Single(t => t.Name == "개발팀").ShowLeadPlaceholder);
        Assert.Equal(2, JsonDataStore.ReadFile(path).Teams.Count);

        // 팀 삭제: 팀원은 미배정, 기본 [아니요]로 물음
        vm.EditTeamCommand.Execute(vm.Teams.Single(t => t.Name == "개발팀"));
        Assert.Equal("팀 정보", vm.TeamEditor.Header);
        vm.DeleteTeamCommand.Execute(null);
        Assert.Contains("팀원 1명은 '팀 미배정'", dialogs.DefaultNoQuestions.Single());
        Assert.Equal(1, data.Teams.Count);
        Assert.Null(b.TeamId);
        Assert.True(vm.TeamEditor.IsNew);
    }

    [Test]
    public static void Tasks_are_added_started_completed_and_reopened()
    {
        var data = new StudioData();
        var kim = new Employee { Name = "김개발", StartDate = new DateOnly(2026, 1, 1) };
        var project = new Project { Name = "A" };
        data.Employees.Add(kim);
        data.Projects.Add(project);
        var (session, dialogs, _) = VmTestHost.Create(data);
        var vm = new OrgViewModel(session);
        vm.Refresh();
        Assert.Contains("아직 할 일이 없습니다", vm.TasksEmptyText);

        vm.SaveTaskCommand.Execute(null);
        Assert.Contains("할 일을 입력", vm.TaskEditor.Error);

        vm.TaskEditor.Title = "보스 AI";
        vm.TaskEditor.SelectedAssignee = vm.TaskEditor.AssigneeOptions.First(o => o.Value == kim.Id);
        vm.TaskEditor.SelectedProject = vm.TaskEditor.ProjectOptions.First(o => o.Value == project.Id);
        vm.TaskEditor.DueDate = new DateTime(2026, 10, 12);
        vm.SaveTaskCommand.Execute(null);
        var task = data.Tasks.Single();
        Assert.Equal(kim.Id, task.AssigneeId);
        Assert.Equal(project.Id, task.ProjectId);
        Assert.Equal(new DateOnly(2026, 10, 12), task.DueDate);
        // 이어서 넣기: 같은 담당·프로젝트로 빈 칸
        Assert.True(vm.TaskEditor.IsNew);
        Assert.Equal("", vm.TaskEditor.Title);
        Assert.Equal(kim.Id, vm.TaskEditor.SelectedAssignee!.Value);
        Assert.Equal(project.Id, vm.TaskEditor.SelectedProject!.Value);

        var row = vm.TaskRows.Single();
        Assert.Equal("D-2", row.DueShort);
        Assert.Equal("10-12 · D-2", row.DueCell);
        Assert.Equal(DueState.Soon, row.State);
        vm.SelectedTask = row;
        Assert.True(vm.StartTaskCommand.CanExecute(null));
        Assert.False(vm.ReopenTaskCommand.CanExecute(null));
        vm.StartTaskCommand.Execute(null);
        Assert.Equal(WorkStatus.InProgress, task.Status);

        vm.CompleteTaskCommand.Execute(null);
        Assert.Equal(WorkStatus.Done, task.Status);
        Assert.Equal(Today, task.DoneDate);
        Assert.Contains("2026-10-10에 완료", vm.TaskEditor.DoneText);
        Assert.True(vm.TaskRows.Single().IsDone); // 고른 일은 걸러도 남아 있음
        Assert.Equal("10-10 완료", vm.TaskRows.Single().DueCell);

        vm.ReopenTaskCommand.Execute(null);
        Assert.Equal(WorkStatus.Todo, task.Status);
        Assert.Null(task.DoneDate);

        // 삭제는 물어보고
        vm.SelectedTask = vm.TaskRows.Single();
        dialogs.ConfirmResult = false;
        vm.DeleteTaskCommand.Execute(null);
        Assert.Equal(1, data.Tasks.Count);
        dialogs.ConfirmResult = true;
        vm.DeleteTaskCommand.Execute(null);
        Assert.Equal(0, data.Tasks.Count);
    }

    [Test]
    public static void Task_filters_by_person_team_project_and_status()
    {
        var data = ExampleData.Create(Today);
        var (session, _, _) = VmTestHost.Create(data);
        var vm = new OrgViewModel(session);
        vm.Refresh();
        var open = data.Tasks.Count(t => t.IsOpen);
        Assert.Equal(open, vm.TaskRows.Count); // 기본은 열린 일
        Assert.True(vm.TaskRows[0].State == DueState.Overdue); // 마감 지난 일이 맨 위

        vm.StatusFilter = vm.StatusFilterOptions.First(o => o.Value == OrgViewModel.StatusOverdue);
        Assert.Equal("전투 튜토리얼 스크립트", vm.TaskRows.Single().Title);

        vm.StatusFilter = vm.StatusFilterOptions.First(o => o.Value == OrgViewModel.StatusDone);
        Assert.True(vm.TaskRows.All(r => r.IsDone));
        Assert.Equal(2, vm.TaskRows.Count);

        vm.StatusFilter = vm.StatusFilterOptions.First(o => o.Value == OrgViewModel.StatusOpen);
        vm.PeopleFilter = vm.PeopleFilterOptions.First(o => o.Label == "팀: 아트팀");
        Assert.True(vm.TaskRows.All(r => r.TeamName == "아트팀"));
        Assert.Equal(5, vm.TaskRows.Count);

        vm.PeopleFilter = vm.PeopleFilterOptions.First(o => o.Value == OrgViewModel.PeopleNone);
        Assert.Equal("넥스트 페스트 트레일러 편집", vm.TaskRows.Single().Title);
        Assert.Equal(Pickers.NoAssignee, vm.TaskRows.Single().AssigneeName);

        vm.PeopleFilter = vm.PeopleFilterOptions[0];
        vm.ProjectFilter = vm.ProjectFilterOptions.First(o => o.Label == "별빛 정원");
        Assert.Equal(2, vm.TaskRows.Count);
        Assert.Contains("열린 할 일 2건", vm.TaskSummary);

        // 거르기에서 고른 사람·프로젝트가 새 할 일의 기본값
        vm.PeopleFilter = vm.PeopleFilterOptions.First(o => o.Label == "이아트");
        vm.NewTaskCommand.Execute(null);
        Assert.Equal("이아트", vm.TaskEditor.SelectedAssignee!.Label);
        Assert.Equal("별빛 정원", vm.TaskEditor.SelectedProject!.Label);
    }

    [Test]
    public static void Clicking_a_person_card_opens_their_tasks()
    {
        var data = ExampleData.Create(Today);
        var (session, _, _) = VmTestHost.Create(data);
        var main = new MainViewModel(session);
        main.Navigate("org");
        var org = main.Org;
        var park = org.Teams.SelectMany(t => t.Members).Single(m => m.Name == "박신입");

        org.ShowPersonTasksCommand.Execute(park);
        Assert.Equal(OrgViewModel.TabTasks, org.SelectedTab);
        Assert.Equal("박신입", org.PeopleFilter!.Label);
        Assert.Equal(3, org.TaskRows.Count);
        Assert.True(org.TaskEditor.IsNew);
        Assert.Equal(park.Model.Id, org.TaskEditor.SelectedAssignee!.Value);

        org.ShowUnassignedTasksCommand.Execute(null);
        Assert.Equal(1, org.TaskRows.Count);

        org.ShowTeamTasksCommand.Execute(org.Teams.Single(t => t.Name == "개발팀"));
        Assert.Equal("팀: 개발팀", org.PeopleFilter!.Label);
        Assert.Equal(6, org.TaskRows.Count);
    }

    [Test]
    public static void New_pages_work_on_an_empty_file_and_reset_on_replace()
    {
        var (session, _, _) = VmTestHost.Create(ExampleData.Create(Today));
        var main = new MainViewModel(session);
        main.Navigate("projects");
        main.Projects.SelectedProject = main.Projects.ProjectRows.First();
        main.Projects.SelectedPerson = main.Projects.People.First();
        main.Projects.SelectedCost = main.Projects.CostRows.First();
        main.Navigate("org");
        main.Org.EditTeamCommand.Execute(main.Org.Teams.First());
        main.Org.SelectedTask = main.Org.TaskRows.First();
        Assert.False(main.Projects.Editor.IsNew);
        Assert.False(main.Org.TeamEditor.IsNew);
        Assert.False(main.Org.TaskEditor.IsNew);

        session.ReplaceData(new StudioData(), "전체 초기화");

        Assert.True(main.Projects.Editor.IsNew);
        Assert.False(main.Projects.HasDetail);
        Assert.False(main.Projects.HasSelectedPerson);
        Assert.True(main.Projects.CostEditor.IsNew);
        Assert.True(main.Org.TeamEditor.IsNew);
        Assert.True(main.Org.TaskEditor.IsNew);
        Assert.Equal(0, main.Org.Teams.Count);
        Assert.False(main.Org.HasPeople);
        Assert.Equal(0, main.Projects.Cards.Count);
        Assert.False(main.Projects.HasMoney);
        Assert.Contains("재직 중인 직원이 없습니다", main.Projects.FteSummary);

        // 저장해도 예전 기록이 되살아나지 않음
        main.Org.TaskEditor.Title = "새 일";
        main.Org.SaveTaskCommand.Execute(null);
        Assert.Equal(1, session.Data.Tasks.Count);
        Assert.Null(session.Data.Tasks[0].AssigneeId);
        Assert.Equal(0, session.Data.Projects.Count);
    }
}

/// <summary>프로젝트가 다른 화면(인력·외주·자금·대시보드)과 맞물리는 부분.</summary>
public static class ProjectIntegrationTests
{
    private static readonly DateOnly Today = VmTestHost.Today;

    [Test]
    public static void Staff_team_field_moves_people_and_delete_cleans_links()
    {
        var data = new StudioData();
        var team = new Team { Name = "개발팀" };
        var project = new Project { Name = "A" };
        data.Teams.Add(team);
        data.Projects.Add(project);
        var (session, dialogs, _) = VmTestHost.Create(data);
        var vm = new StaffViewModel(session);
        vm.Refresh();
        Assert.Equal(Pickers.NoTeam, vm.Editor.SelectedTeam!.Label);

        vm.Editor.Name = "김개발";
        vm.Editor.SalaryText = "300만";
        vm.Editor.SelectedTeam = vm.Editor.TeamOptions.First(o => o.Value == team.Id);
        vm.SaveCommand.Execute(null);
        var kim = data.Employees.Single();
        Assert.Equal(team.Id, kim.TeamId);
        Assert.Equal("개발팀", vm.Employees.Single().TeamName);

        team.LeadId = kim.Id;
        data.Assignments.Add(new Assignment { EmployeeId = kim.Id, ProjectId = project.Id });
        data.Tasks.Add(new WorkTask { Title = "빌드", AssigneeId = kim.Id });

        // 다른 팀(없음)으로 옮기면 팀장 자리도 비움
        vm.Editor.SelectedTeam = vm.Editor.TeamOptions[0];
        vm.SaveCommand.Execute(null);
        Assert.Null(kim.TeamId);
        Assert.Null(team.LeadId);

        team.LeadId = kim.Id;
        kim.TeamId = team.Id;
        dialogs.ConfirmResult = false;
        vm.DeleteCommand.Execute(null);
        var question = dialogs.DefaultNoQuestions.Single();
        Assert.Contains("프로젝트 투입 기록 1건", question);
        Assert.Contains("할 일 1건은 '담당 미정'", question);
        Assert.Contains("개발팀 팀장 자리", question);
        Assert.Equal(1, data.Employees.Count);

        dialogs.ConfirmResult = true;
        vm.DeleteCommand.Execute(null);
        Assert.Equal(0, data.Employees.Count);
        Assert.Equal(0, data.Assignments.Count);
        Assert.Null(data.Tasks[0].AssigneeId);
        Assert.Null(team.LeadId);
    }

    [Test]
    public static void Work_order_records_its_project()
    {
        var data = new StudioData();
        var contractor = new Contractor { Name = "사운드랩", Kind = ContractorKind.Business };
        var live = new Project { Name = "별빛 정원" };
        var closed = new Project { Name = "옛 게임", Stage = ProjectStage.Closed };
        data.Contractors.Add(contractor);
        data.Projects.Add(live);
        data.Projects.Add(closed);
        var (session, _, _) = VmTestHost.Create(data);
        var vm = new ContractorsViewModel(session);
        vm.Refresh();

        Assert.Equal(2, vm.OrderEditor.ProjectOptions.Count); // 공통 + 진행 중인 프로젝트(종료 제외)
        vm.NewOrderCommand.Execute(null);
        vm.OrderEditor.SelectedContractor = vm.OrderEditor.ContractorOptions.Single();
        vm.OrderEditor.Title = "BGM";
        vm.OrderEditor.AmountText = "150만";
        vm.OrderEditor.SelectedProject = vm.OrderEditor.ProjectOptions.First(o => o.Value == live.Id);
        vm.SaveOrderCommand.Execute(null);

        var order = data.Orders.Single();
        Assert.Equal(live.Id, order.ProjectId);
        Assert.Equal("별빛 정원", vm.Orders.Single().ProjectName);
        Assert.Equal(1_500_000m, ProjectCosts.CurrentMonth(data, Today).Single(c => c.ProjectId == live.Id).Outsourcing);

        // 종료한 프로젝트의 예전 발주를 열면 그 프로젝트도 고를 수 있게 남김
        order.ProjectId = closed.Id;
        vm.NewOrderCommand.Execute(null);
        vm.Refresh();
        vm.SelectedOrder = vm.Orders.Single();
        Assert.Equal("옛 게임 (종료)", vm.OrderEditor.SelectedProject!.Label);
    }

    [Test]
    public static void Finance_links_revenue_and_fixed_costs_to_projects()
    {
        var data = new StudioData();
        var project = new Project { Name = "별빛 정원" };
        data.Projects.Add(project);
        var (session, _, _) = VmTestHost.Create(data);
        var vm = new FinanceViewModel(session);
        vm.Refresh();

        vm.NewRevenueMonthText = "2026-09";
        vm.NewRevenueAmountText = "500만";
        vm.NewRevenueSource = "Steam";
        vm.NewRevenueProject = vm.RevenueProjectOptions.First(o => o.Value == project.Id);
        vm.AddRevenueCommand.Execute(null);
        Assert.Equal(project.Id, data.Revenues.Single().ProjectId);
        Assert.Equal("별빛 정원", vm.RevenueRows.Single().ProjectName);
        Assert.Equal(project.Id, vm.NewRevenueProject!.Value); // 다음 입력도 같은 프로젝트

        vm.NewExpenseCommand.Execute(null);
        Assert.Equal(Today.ToDateTime(TimeOnly.MinValue), vm.ExpenseStartDate);
        vm.ExpenseName = "AWS";
        vm.ExpenseAmountText = "18만";
        vm.SelectedExpenseCategory = Options.Find(Options.ExpenseCategories, ExpenseCategory.Server);
        vm.SelectedExpenseProject = vm.ExpenseProjectOptions.First(o => o.Value == project.Id);
        vm.SaveExpenseCommand.Execute(null);
        var expense = data.Expenses.Single();
        Assert.Equal(project.Id, expense.ProjectId);
        Assert.Equal(Today, expense.StartDate);
        Assert.Equal("별빛 정원", vm.ExpenseRows.Single().ProjectName);

        vm.ExpenseActive = false;
        vm.SaveExpenseCommand.Execute(null);
        Assert.Equal(Today, expense.EndDate);
        Assert.Equal("2026-10-10까지", vm.ExpenseRows.Single().StatusText);
        Assert.False(vm.ExpenseRows.Single().IsCharged);
        vm.ExpenseActive = true;
        vm.SaveExpenseCommand.Execute(null);
        Assert.Null(expense.EndDate);

        // 프로젝트 화면에서 만든 값(끝나는 날)은 자금 화면에서 고쳐도 남음
        expense.EndDate = new DateOnly(2026, 12, 31);
        vm.NewExpenseCommand.Execute(null);
        vm.Refresh();
        vm.SelectedExpense = vm.ExpenseRows.Single();
        Assert.Equal("고정비 수정", vm.ExpenseHeader);
        vm.ExpenseAmountText = "20만";
        vm.SaveExpenseCommand.Execute(null);
        Assert.Equal(new DateOnly(2026, 12, 31), expense.EndDate);
        Assert.Equal(200_000m, expense.MonthlyAmount);

        vm.ExpenseStartDate = new DateTime(2027, 2, 1);
        vm.SaveExpenseCommand.Execute(null);
        Assert.Contains("시작일이 끝난 날", vm.ExpenseError);
    }

    [Test]
    public static void Dashboard_shows_a_strip_of_running_projects()
    {
        var data = ExampleData.Create(Today);
        var (session, _, _) = VmTestHost.Create(data);
        var main = new MainViewModel(session);

        var strip = main.Dashboard.ProjectStrip;
        Assert.True(main.Dashboard.HasProjectStrip);
        Assert.Equal(3, strip.Count);
        var dungeon = strip.Single(p => p.Name == "던전 크래프트");
        Assert.Equal("출시 D-222", dungeon.LaunchText);
        Assert.Equal("마감 지남 1", dungeon.OverdueText);
        Assert.Contains("회사 공통 비용", main.Dashboard.ProjectStripCaption);
        Assert.True(main.Dashboard.Alerts.Any(a => a.Title == "마감 지난 할 일 1건"));

        data.Projects.Single(p => p.Name == "별빛 정원").Stage = ProjectStage.Closed;
        main.Dashboard.Refresh();
        Assert.Equal(2, main.Dashboard.ProjectStrip.Count);
    }

    [Test]
    public static void Tutorial_has_project_and_org_steps_done_in_example()
    {
        var (session, _, _) = VmTestHost.Create(ExampleData.Create(Today));
        var vm = new TutorialViewModel(session);
        vm.Refresh();
        var project = vm.Steps.Single(s => s.Target == "projects");
        Assert.True(project.IsDone);
        Assert.Contains("프로젝트 3개 · 투입한 직원 4명", project.Status);
        var org = vm.Steps.Single(s => s.Target == "org");
        Assert.True(org.IsDone);
        Assert.Contains("팀 2개", org.Status);
        Assert.True(vm.Screens.Any(s => s.Target == "projects" && s.HasFlow));
        Assert.True(vm.Terms.Any(t => t.Title.StartsWith("개발비와 운영비", StringComparison.Ordinal)));
    }
}

/// <summary>검토에서 찾은 경계 사례들(고친 뒤 다시 생기지 않게).</summary>
public static class ProjectEdgeCaseTests
{
    private static readonly DateOnly Today = VmTestHost.Today;

    [Test]
    public static void Editors_drop_a_project_deleted_elsewhere()
    {
        var data = new StudioData();
        var kim = new Employee { Name = "김개발", StartDate = new DateOnly(2026, 1, 1), MonthlySalary = 3_000_000m };
        var p = new Project { Name = "P" };
        var q = new Project { Name = "Q" };
        data.Employees.Add(kim);
        data.Projects.Add(p);
        data.Projects.Add(q);
        data.Assignments.Add(new Assignment { EmployeeId = kim.Id, ProjectId = p.Id, Percent = 70 });
        var (session, _, _) = VmTestHost.Create(data);
        var vm = new ProjectsViewModel(session);
        vm.Refresh();

        // 비용 기록: P로 거른 채 새 비용을 쓰는 중
        vm.CostFilter = vm.CostFilterOptions.First(o => o.Value == p.Id.ToString());
        vm.NewCostCommand.Execute(null);
        vm.CostEditor.Title = "에셋";
        vm.CostEditor.AmountText = "10만";

        // 인력 투입: P 투입을 고치는 중
        vm.SelectedPerson = vm.People.Single();
        vm.SelectedAssignment = vm.PersonAssignments.Single();
        Assert.Equal(p.Id, vm.AssignmentEditor.SelectedProject!.Value);

        // P를 지움
        vm.SelectedProject = vm.ProjectRows.First(r => r.Model.Id == p.Id);
        vm.DeleteProjectCommand.Execute(null);
        Assert.Null(data.FindProject(p.Id));

        Assert.Null(vm.CostEditor.SelectedProject!.Value); // 공통으로
        vm.SaveCostCommand.Execute(null);
        Assert.Null(data.Spendings.Single().ProjectId);

        Assert.True(vm.AssignmentEditor.IsNew); // 고치던 투입은 함께 지워졌으므로 새로 넣기 칸
        Assert.Equal(q.Id, vm.AssignmentEditor.SelectedProject!.Value);
        Assert.True(vm.AssignmentEditor.ProjectOptions.All(o => o.Value != p.Id));

        // 새로 만든 프로젝트도 바로 고를 수 있음
        vm.NewProjectCommand.Execute(null);
        vm.Editor.Name = "R";
        vm.SaveProjectCommand.Execute(null);
        Assert.True(vm.CostEditor.ProjectOptions.Any(o => o.Label == "R"));
        Assert.True(vm.AssignmentEditor.ProjectOptions.Any(o => o.Label == "R"));
    }

    [Test]
    public static void Turning_a_stopped_monthly_cost_back_on_starts_a_new_record()
    {
        var data = new StudioData();
        var expense = new RecurringExpense
        {
            Name = "툴 구독", MonthlyAmount = 310_000m, StartDate = new DateOnly(2026, 1, 1),
            Active = false, EndDate = new DateOnly(2026, 3, 31),
        };
        data.Expenses.Add(expense);
        var (session, _, _) = VmTestHost.Create(data);
        var finance = new FinanceViewModel(session);
        finance.Refresh();
        finance.SelectedExpense = finance.ExpenseRows.Single();
        finance.ExpenseActive = true;
        finance.SaveExpenseCommand.Execute(null);

        Assert.Equal(2, data.Expenses.Count);
        Assert.False(expense.Active);                             // 예전 기록은 그대로
        Assert.Equal(new DateOnly(2026, 3, 31), expense.EndDate);
        var resumed = data.Expenses.Single(x => x != expense);
        Assert.True(resumed.Active);
        Assert.Equal(Today, resumed.StartDate);
        Assert.Null(resumed.EndDate);
        Assert.Equal(310_000m, resumed.MonthlyAmount);

        // 멈춘 4~9월은 비용이 0, 1~3월은 그대로
        Assert.Equal(0m, ProjectCosts.Spent(data, null, new DateOnly(2026, 4, 1), new DateOnly(2026, 9, 30)).Recurring.Total);
        Assert.Equal(930_000m, Math.Round(ProjectCosts.Spent(data, null, new DateOnly(2026, 1, 1), new DateOnly(2026, 3, 31)).Recurring.Total, 0));

        // 같은 날 껐다 켜면 새 기록 없이 끝나는 날만 지움(프로젝트 화면의 편집 칸)
        var projects = new ProjectsViewModel(session);
        projects.Refresh();
        projects.SelectedCost = projects.CostRows.First(r => r.Expense == resumed);
        projects.CostEditor.Active = false;
        projects.SaveCostCommand.Execute(null);
        Assert.Equal(Today, resumed.EndDate);
        projects.CostEditor.Active = true;
        projects.SaveCostCommand.Execute(null);
        Assert.Equal(2, data.Expenses.Count);
        Assert.Null(resumed.EndDate);
    }

    [Test]
    public static void Monthly_cost_that_starts_later_is_shown_as_not_started()
    {
        var data = new StudioData();
        data.Expenses.Add(new RecurringExpense { Name = "출시 후 서버", MonthlyAmount = 1m, StartDate = Today.AddDays(20) });
        var (session, _, _) = VmTestHost.Create(data);
        var vm = new ProjectsViewModel(session);
        vm.Refresh();
        var row = vm.CostRows.Single();
        Assert.Equal("시작 전", row.StatusText);
        Assert.False(row.IsStopped);
    }

    [Test]
    public static void Even_split_over_100_percent_leaves_no_common_share()
    {
        var data = new StudioData();
        var e = new Employee { Name = "김", StartDate = new DateOnly(2026, 1, 1), MonthlySalary = 3_000_000m };
        data.Employees.Add(e);
        foreach (var name in new[] { "A", "B", "C" })
        {
            var p = new Project { Name = name };
            data.Projects.Add(p);
            data.Assignments.Add(new Assignment { EmployeeId = e.Id, ProjectId = p.Id, Percent = 40 });
        }

        Assert.Equal(0m, ProjectCosts.LoadOn(data, e, Today).UnallocatedShare);
        var common = ProjectCosts.CurrentMonth(data, Today).Single(c => c.ProjectId is null);
        Assert.Equal(0, common.People);
        Assert.Equal(0m, common.Fte);

        var (session, _, _) = VmTestHost.Create(data);
        var vm = new ProjectsViewModel(session);
        vm.Refresh();
        Assert.False(vm.FteSummary.Contains("공통", StringComparison.Ordinal));
        Assert.False(vm.MoneySplit.Any(s => s.IsCommon));
    }

    [Test]
    public static void Spending_exactly_the_budget_is_full_not_over()
    {
        var data = new StudioData();
        var p = new Project { Name = "A" };
        data.Projects.Add(p);
        data.CapitalAllocations.Add(new CapitalAllocation { ProjectId = p.Id, Date = Today, Amount = 1_000_000m });
        data.Spendings.Add(new Spending { Date = Today, Title = "에셋", Amount = 1_000_000m, ProjectId = p.Id });

        var alerts = AlertGenerator.Generate(data, Today).Where(a => a.Title.Contains("배정 자금", StringComparison.Ordinal)).ToList();
        Assert.Equal(Severity.Info, alerts.Single().Severity);
        Assert.False(alerts.Single().Title.Contains("초과", StringComparison.Ordinal));

        var (session, _, _) = VmTestHost.Create(data);
        var vm = new ProjectsViewModel(session);
        vm.Refresh();
        var card = vm.Cards.Single();
        Assert.False(card.IsOverBudget);
        Assert.True(card.IsNearBudget);
        Assert.Equal(Tone.Warning, vm.DetailTiles.Single(t => t.Label == "배정 자금").Tone);

        data.Spendings[0].Amount = 1_000_001m;
        Assert.True(AlertGenerator.Generate(data, Today).Any(a => a.Title.Contains("배정 자금 초과", StringComparison.Ordinal)));
    }

    [Test]
    public static void Due_within_a_week_does_not_include_overdue_tasks()
    {
        var data = new StudioData();
        data.Tasks.Add(new WorkTask { Title = "오래 밀린 일", DueDate = Today.AddDays(-270) });
        data.Tasks.Add(new WorkTask { Title = "이번 주 일", DueDate = Today.AddDays(5) });
        var (session, _, _) = VmTestHost.Create(data);
        var vm = new OrgViewModel(session);
        vm.Refresh();
        vm.StatusFilter = vm.StatusFilterOptions.First(o => o.Value == OrgViewModel.StatusWeek);
        Assert.Equal("이번 주 일", vm.TaskRows.Single().Title);
    }
}
