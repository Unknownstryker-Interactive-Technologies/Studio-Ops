using StudioOps.Core.Models;
using StudioOps.Core.Services;
using StudioOps.ViewModels;

namespace StudioOps.Tests;

public static class TutorialTests
{
    [Test]
    public static void Empty_file_shows_first_steps_not_done()
    {
        var (session, _, _) = VmTestHost.Create();
        var vm = new TutorialViewModel(session);
        vm.Refresh();

        Assert.Equal(8, vm.Steps.Count);
        Assert.Equal(4, vm.RequiredTotal);
        Assert.Equal(0, vm.RequiredDone);
        Assert.False(vm.AllRequiredDone);
        Assert.Equal(0d, vm.Progress);
        Assert.Equal("다음 할 일: 회사 정보 넣기", vm.NextStepText);
        Assert.Equal("settings", vm.NextStep!.Target);
        Assert.Contains("비어 있습니다", vm.WelcomeText);
        Assert.Contains("회사 이름, 사업 개시일", vm.Steps[0].Status);
        // 필수: 회사 정보·현금·고정비·프로젝트, 나머지(직원·팀과 할 일·외주·매출)는 선택
        Assert.Equal("1,2,3,5", string.Join(",", vm.Steps.Where(s => !s.IsOptional).Select(s => s.Number)));
        Assert.Equal("projects", vm.Steps.Single(s => s.Number == 5).Target);
        Assert.Equal("org", vm.Steps.Single(s => s.Number == 6).Target);
    }

    [Test]
    public static void Steps_turn_done_as_data_is_entered()
    {
        var (session, _, _) = VmTestHost.Create();
        var main = new MainViewModel(session);
        var guide = main.Guide;

        main.Navigate("settings");
        main.Settings.CompanyName = "픽셀 공방";
        main.Settings.FoundedDate = new DateTime(2025, 3, 2);
        main.Settings.SaveCommand.Execute(null);

        main.Navigate("finance");
        main.Finance.NewCashAmountText = "5천만";
        main.Finance.AddCashCommand.Execute(null);

        main.Navigate("guide");
        Assert.True(guide.Steps[0].IsDone);
        Assert.Contains("픽셀 공방 · 사업 개시일 2025-03-02", guide.Steps[0].Status);
        Assert.True(guide.Steps[1].IsDone);
        Assert.Contains("50,000,000원", guide.Steps[1].Status);
        Assert.False(guide.Steps[2].IsDone);
        Assert.Equal("다음 할 일: 매달 나가는 고정비 등록", guide.NextStepText);

        main.Navigate("finance");
        main.Finance.NewExpenseCommand.Execute(null);
        main.Finance.ExpenseName = "사무실";
        main.Finance.ExpenseAmountText = "80만";
        main.Finance.SaveExpenseCommand.Execute(null);

        main.Navigate("guide");
        Assert.False(guide.AllRequiredDone);
        Assert.Equal("다음 할 일: 프로젝트 만들고 인력·자금 배정", guide.NextStepText);

        main.Navigate("projects");
        main.Projects.NewProjectCommand.Execute(null);
        main.Projects.Editor.Name = "첫 게임";
        main.Projects.SaveProjectCommand.Execute(null);

        main.Navigate("guide");
        Assert.True(guide.AllRequiredDone);
        Assert.False(guide.HasNextStep);
        Assert.Equal(1d, guide.Progress);
        Assert.Contains("모두 마쳤습니다", guide.ProgressText);
    }

    [Test]
    public static void Every_tutorial_link_goes_to_a_real_screen()
    {
        var (session, _, _) = VmTestHost.Create(ExampleData.Create(VmTestHost.Today));
        var main = new MainViewModel(session);
        main.Navigate("guide");
        var guide = main.Guide;

        var targets = guide.Steps.Select(s => s.Target)
            .Concat(guide.Routine.Select(r => r.Target))
            .Concat(guide.Screens.Select(s => s.Target))
            .Distinct()
            .ToList();
        Assert.True(targets.Count >= 8);

        foreach (var target in targets)
        {
            main.Navigate("guide");
            main.Navigate(target);
            var page = target.Split(':')[0];
            Assert.Equal(page, main.SelectedNav!.Key);
        }

        // 화면 안의 탭까지 이동
        main.Navigate("contractors:payments");
        Assert.Equal(2, main.Contractors.SelectedTab);
        main.Navigate("contractors:orders");
        Assert.Equal(1, main.Contractors.SelectedTab);
        main.Navigate("guide:terms");
        Assert.Equal(TutorialViewModel.TabTerms, main.Guide.SelectedTab);

        // 화면별 안내는 메뉴의 모든 화면을 다룸
        var covered = guide.Screens.Select(s => s.Target).ToHashSet();
        Assert.True(main.NavItems.Where(n => n.Key != "guide").All(n => covered.Contains(n.Key)));
    }

    [Test]
    public static void Monthly_routine_follows_pay_day()
    {
        var data = new StudioData();
        data.Settings.PayDay = 5;
        var (session, _, _) = VmTestHost.Create(data);
        var vm = new TutorialViewModel(session);
        vm.Refresh();
        var whens = vm.Routine.Select(r => r.When).ToList();
        Assert.Equal("월초", whens[0]);
        Assert.Equal("월초", whens[1]); // 프로젝트별 비용 확인
        Assert.Equal("5일", whens[2]);
        Assert.Equal("10일", whens[3]);
        Assert.Equal("말일", whens[4]);
        Assert.Equal("매주", whens[5]);
        Assert.Equal("채용 전", whens[^1]);
    }

    [Test]
    public static void Example_mode_changes_welcome_and_new_tab_is_kept()
    {
        var (session, _, _) = VmTestHost.Create();
        session.Commit("처음");
        var vm = new TutorialViewModel(session);
        vm.SelectedTab = TutorialViewModel.TabScreens;
        vm.SelectedTab = -1; // 화면을 떠날 때 WPF가 보내는 값
        Assert.Equal(TutorialViewModel.TabScreens, vm.SelectedTab);

        session.OpenExample();
        vm.Refresh();
        Assert.True(vm.IsExample);
        Assert.Contains("예시 파일", vm.WelcomeText);
        Assert.True(vm.Steps.All(s => s.IsDone)); // 예시는 모든 단계가 채워져 있음
    }
}

public static class EmptyStateTests
{
    [Test]
    public static void Every_screen_works_on_a_brand_new_file()
    {
        var (session, _, _) = VmTestHost.Create();
        var main = new MainViewModel(session);
        foreach (var item in main.NavItems)
        {
            main.Navigate(item.Key);
            Assert.True(main.CurrentPage == item.Page);
        }

        Assert.Equal(6, main.Dashboard.Tiles.Count);
        Assert.Equal("—", main.Dashboard.Tiles[0].Value);
        Assert.True(main.Dashboard.Alerts.Any(a => a.Title.Contains("현금 잔고", StringComparison.Ordinal)));
        Assert.Contains("아직 등록한 외주처가 없습니다", main.Contractors.ContractorsEmptyText);
        Assert.Contains("먼저 [외주처] 탭에서", main.Contractors.OrdersEmptyText);
        Assert.Equal("내 스튜디오", main.CompanyName); // 회사 이름이 없으면 파일 이름
        Assert.Equal("내 스튜디오 - StudioOps", main.WindowTitle);
    }

    [Test]
    public static void First_forms_are_ready_to_fill()
    {
        var (session, _, _) = VmTestHost.Create();
        var main = new MainViewModel(session);
        var today = new DateTime(2026, 10, 10);
        Assert.Equal(today, main.Staff.Editor.StartDate);
        Assert.Equal(today, main.Contractors.OrderEditor.OrderDate);
        Assert.Equal(ExpenseCategory.Other, main.Finance.SelectedExpenseCategory.Value);
        Assert.True(main.Staff.Editor.IsNew);

        // 바로 저장해도 입사일 오류 없이 들어감
        main.Staff.Editor.Name = "첫 직원";
        main.Staff.Editor.SalaryText = "300만";
        main.Staff.SaveCommand.Execute(null);
        Assert.Equal("", main.Staff.Editor.Error);
        Assert.Equal(1, session.Data.Employees.Count);
    }

    [Test]
    public static void Runway_is_not_shown_as_unlimited_before_any_spending()
    {
        var data = new StudioData();
        data.CashSnapshots.Add(new CashSnapshot { Date = VmTestHost.Today, Balance = 50_000_000m });
        var (session, _, _) = VmTestHost.Create(data);
        var main = new MainViewModel(session);

        var runway = main.Dashboard.Tiles.Single(t => t.Label == "런웨이 (매출 0 가정)");
        Assert.Equal("—", runway.Value);
        Assert.Equal(DashboardViewModel.NoBurnCaption, runway.Caption);
        main.Navigate("finance");
        Assert.Equal("—", main.Finance.Tiles.Single(t => t.Label == "런웨이 (보수적 매출)").Value);
        Assert.Contains("계산 안 함", StatusReport.Build(data, VmTestHost.Today));

        data.Expenses.Add(new RecurringExpense { Name = "사무실", MonthlyAmount = 1_000_000m });
        main.Navigate("dashboard");
        Assert.Equal("50개월", main.Dashboard.Tiles.Single(t => t.Label == "런웨이 (매출 0 가정)").Value);
    }

    [Test]
    public static void Order_hint_changes_with_filter_and_data()
    {
        var data = new StudioData();
        var c = new Contractor { Name = "외주" };
        data.Contractors.Add(c);
        var (session, _, _) = VmTestHost.Create(data);
        var vm = new ContractorsViewModel(session);
        vm.Refresh();
        Assert.Contains("[+ 새 발주]", vm.OrdersEmptyText);

        data.Orders.Add(new WorkOrder { ContractorId = c.Id, Title = "x", OrderDate = VmTestHost.Today, Amount = 1 });
        vm.OrderFilter = vm.OrderFilters.First(f => f.Value == ContractorsViewModel.FilterPaid);
        Assert.Equal(0, vm.Orders.Count);
        Assert.Contains("이 조건에 맞는 발주가 없습니다", vm.OrdersEmptyText);
    }
}
