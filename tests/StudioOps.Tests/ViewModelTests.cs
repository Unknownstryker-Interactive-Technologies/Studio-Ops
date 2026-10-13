using StudioOps.Core.Models;
using StudioOps.Core.Persistence;
using StudioOps.Core.Services;
using StudioOps.ViewModels;
using StudioOps.ViewModels.Infrastructure;

namespace StudioOps.Tests;

public sealed class FakeDialogs : IDialogService
{
    public bool ConfirmResult { get; set; } = true;
    public string? SavePath { get; set; }
    public string? OpenPath { get; set; }
    public List<string> Messages { get; } = new();
    public List<string> Opened { get; } = new();

    /// <summary>차례로 돌려줄 확인 답(비면 ConfirmResult).</summary>
    public Queue<bool> ConfirmAnswers { get; } = new();

    /// <summary>기본 단추를 [아니요]로 한 확인 창의 내용(되돌릴 수 없는 일을 물을 때).</summary>
    public List<string> DefaultNoQuestions { get; } = new();

    public bool Confirm(string message, string title, bool defaultNo = false)
    {
        Messages.Add("confirm:" + message);
        if (defaultNo)
        {
            DefaultNoQuestions.Add(message);
        }

        return ConfirmAnswers.Count > 0 ? ConfirmAnswers.Dequeue() : ConfirmResult;
    }

    public void ShowInfo(string message, string title) => Messages.Add("info:" + message);

    public void ShowError(string message, string title) => Messages.Add("error:" + message);

    /// <summary>파일 선택 창에 넘어온 기본 이름·처음 폴더(마지막 호출).</summary>
    public string? LastDefaultFileName { get; private set; }
    public string? LastInitialDirectory { get; private set; }

    public string? PickSaveFile(string title, string defaultFileName, string filter, string? initialDirectory = null)
    {
        LastDefaultFileName = defaultFileName;
        LastInitialDirectory = initialDirectory;
        return SavePath;
    }

    public string? PickOpenFile(string title, string filter, string? initialDirectory = null)
    {
        LastInitialDirectory = initialDirectory;
        return OpenPath;
    }

    void IDialogService.OpenPath(string path) => Opened.Add(path);

    public string? Clipboard { get; private set; }

    public bool CopyToClipboard(string text)
    {
        Clipboard = text;
        return true;
    }
}

public static class VmTestHost
{
    public static readonly DateOnly Today = new(2026, 10, 10);

    /// <summary>테스트마다 새 임시 폴더: docs(데이터 파일), appdata(백업·최근 목록·예시).</summary>
    public static AppPaths NewPaths()
    {
        var root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "studioops-vm-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(System.IO.Path.Combine(root, "docs"));
        return new AppPaths(System.IO.Path.Combine(root, "appdata"), System.IO.Path.Combine(root, "docs"))
        {
            LegacyDataPath = System.IO.Path.Combine(root, "legacy", "studio.json"),
        };
    }

    public static (StudioSession Session, FakeDialogs Dialogs, string Path) Create(StudioData? data = null)
    {
        var paths = NewPaths();
        var path = paths.DefaultNewFilePath;
        var store = paths.CreateStore(path);
        var dialogs = new FakeDialogs();
        var appState = new AppStateStore(paths.StatePath);
        var session = new StudioSession(paths, store, data ?? new StudioData(), dialogs, appState, () => Today);
        return (session, dialogs, path);
    }
}

public static class ViewModelTests
{
    [Test]
    public static void Staff_add_employee_saves_to_disk()
    {
        var (session, _, path) = VmTestHost.Create();
        var vm = new StaffViewModel(session);
        vm.Refresh();

        vm.NewCommand.Execute(null);
        vm.Editor.Name = "새직원";
        vm.Editor.Role = "프로그래머";
        vm.Editor.SalaryText = "320만";
        vm.SaveCommand.Execute(null);

        Assert.Equal("", vm.Editor.Error);
        Assert.Equal(1, session.Data.Employees.Count);
        Assert.Equal(3_200_000m, session.Data.Employees[0].MonthlySalary);
        Assert.Equal(VmTestHost.Today, session.Data.Employees[0].StartDate);
        Assert.Equal(1, vm.Employees.Count);
        Assert.False(vm.Editor.IsNew);
        Assert.True(vm.DeleteCommand.CanExecute(null));
        Assert.Equal(1, new JsonDataStore(path, session.Paths.BackupRoot).Load().Employees.Count);
    }

    [Test]
    public static void Staff_validation_blocks_bad_input()
    {
        var (session, _, _) = VmTestHost.Create();
        var vm = new StaffViewModel(session);
        vm.NewCommand.Execute(null);
        vm.Editor.SalaryText = "300만";
        vm.SaveCommand.Execute(null);
        Assert.Contains("이름", vm.Editor.Error);

        vm.Editor.Name = "A";
        vm.Editor.SalaryText = "abc";
        vm.SaveCommand.Execute(null);
        Assert.Contains("월 급여", vm.Editor.Error);
        Assert.Equal(0, session.Data.Employees.Count);
    }

    [Test]
    public static void Staff_salary_warning_below_minimum_wage()
    {
        var (session, _, _) = VmTestHost.Create();
        var vm = new StaffViewModel(session);
        vm.Editor.SalaryText = "2,000,000";
        Assert.Contains("최저임금", vm.Editor.SalaryWarning);
        vm.Editor.SelectedType = Options.Find(Options.EmploymentTypes, EmploymentType.PartTime);
        Assert.Equal("", vm.Editor.SalaryWarning);
    }

    [Test]
    public static void Staff_headcount_panel_updates_with_scenario()
    {
        var data = new StudioData();
        data.Employees.AddRange(TestData.Many(4, "2026-01-01"));
        var c = new Contractor { Name = "상주", WorkerStatusFlags = new List<string> { "fixed-hours", "supervision" } };
        data.Contractors.Add(c);
        data.Orders.Add(new WorkOrder { ContractorId = c.Id, OrderDate = VmTestHost.Today.AddDays(-5), Amount = 1, Title = "x" });
        var (session, _, _) = VmTestHost.Create(data);

        var vm = new StaffViewModel(session);
        vm.Refresh();
        Assert.Equal("5인 미만 사업장", vm.VerdictText);
        Assert.Equal(1, vm.RiskyContractorCount);

        vm.IncludeRiskyContractors = true;
        Assert.Equal("5인 이상 사업장", vm.VerdictText);
        Assert.True(vm.HeadcountDays.Count > 0);
    }

    [Test]
    public static void Contractor_and_paid_order_compute_withholding()
    {
        var (session, _, _) = VmTestHost.Create();
        var vm = new ContractorsViewModel(session);
        vm.Refresh();

        vm.NewContractorCommand.Execute(null);
        vm.ContractorEditor.Name = "프리랜서 A";
        vm.ContractorEditor.Checklist.First(i => i.Id == "fixed-hours").IsChecked = true;
        vm.ContractorEditor.Checklist.First(i => i.Id == "supervision").IsChecked = true;
        Assert.Equal(WorkerStatusRisk.High, vm.ContractorEditor.Risk);
        vm.SaveContractorCommand.Execute(null);
        Assert.Equal(1, session.Data.Contractors.Count);
        Assert.Equal(2, session.Data.Contractors[0].WorkerStatusFlags.Count);

        vm.NewOrderForContractorCommand.Execute(null);
        Assert.Equal(1, vm.SelectedTab);
        Assert.NotNull(vm.OrderEditor.SelectedContractor);
        vm.OrderEditor.Title = "UI 아이콘 30종";
        vm.OrderEditor.AmountText = "1,000,000";
        Assert.Contains("실지급액 967,000원", vm.OrderEditor.PaymentPreview);
        vm.OrderEditor.SelectedStatus = Options.Find(Options.OrderStatuses, OrderStatus.Paid);
        vm.SaveOrderCommand.Execute(null);
        Assert.Contains("지급일", vm.OrderEditor.Error);

        vm.OrderEditor.PaidDate = new DateTime(2026, 10, 8);
        Assert.Equal(new DateTime(2026, 10, 10), vm.OrderEditor.OrderDate); // 발주일 기본값은 오늘
        vm.SaveOrderCommand.Execute(null);
        Assert.Contains("발주일보다 빠릅니다", vm.OrderEditor.Error);

        vm.OrderEditor.OrderDate = new DateTime(2026, 10, 1);
        vm.SaveOrderCommand.Execute(null);
        Assert.Equal("", vm.OrderEditor.Error);
        var order = session.Data.Orders.Single();
        Assert.Equal(30_000m, order.Payment!.IncomeTax);
        Assert.Equal(new DateOnly(2026, 10, 8), order.AcceptedDate);
        Assert.Equal(1, vm.Payments.Count); // 10월 지급 내역에 반영
        Assert.Contains("원천세 신고·납부 2026-11-10", vm.PaymentDeadlines);
    }

    [Test]
    public static void Mark_accepted_then_paid_flow()
    {
        var data = new StudioData();
        var c = new Contractor { Name = "사업자 B", Kind = ContractorKind.Business };
        data.Contractors.Add(c);
        data.Orders.Add(new WorkOrder { ContractorId = c.Id, Title = "BGM", OrderDate = new DateOnly(2026, 9, 1), Amount = 2_000_000m });
        var (session, dialogs, _) = VmTestHost.Create(data);
        var vm = new ContractorsViewModel(session);
        vm.Refresh();

        vm.SelectedOrder = vm.Orders.Single();
        Assert.True(vm.MarkAcceptedCommand.CanExecute(null));
        vm.MarkAcceptedCommand.Execute(null);
        Assert.Equal(OrderStatus.Accepted, data.Orders[0].Status);
        Assert.Equal(VmTestHost.Today, data.Orders[0].AcceptedDate);

        dialogs.ConfirmResult = false;
        vm.MarkPaidCommand.Execute(null);
        Assert.Equal(OrderStatus.Accepted, data.Orders[0].Status); // 취소하면 그대로

        dialogs.ConfirmResult = true;
        vm.MarkPaidCommand.Execute(null);
        Assert.Equal(OrderStatus.Paid, data.Orders[0].Status);
        Assert.Equal(2_200_000m, data.Orders[0].Payment!.NetPayable);
        Assert.Contains("이체할 금액: 2,200,000원", dialogs.Messages.Last(m => m.StartsWith("confirm:", StringComparison.Ordinal)));
    }

    [Test]
    public static void Contractor_with_orders_cannot_be_deleted()
    {
        var data = new StudioData();
        var c = new Contractor { Name = "기록 있음" };
        data.Contractors.Add(c);
        data.Orders.Add(new WorkOrder { ContractorId = c.Id, Title = "x", OrderDate = VmTestHost.Today, Amount = 1 });
        var (session, dialogs, _) = VmTestHost.Create(data);
        var vm = new ContractorsViewModel(session);
        vm.Refresh();
        vm.SelectedContractor = vm.Contractors.Single();
        vm.DeleteContractorCommand.Execute(null);
        Assert.Equal(1, data.Contractors.Count);
        Assert.True(dialogs.Messages.Any(m => m.StartsWith("info:", StringComparison.Ordinal) && m.Contains("보관", StringComparison.Ordinal)));
    }

    [Test]
    public static void Csv_export_writes_bom_file()
    {
        var (session, dialogs, path) = VmTestHost.Create(ExampleData.Create(VmTestHost.Today));
        var vm = new ContractorsViewModel(session);
        vm.Refresh();
        vm.SelectedMonth = vm.MonthOptions.First(m => m.Value == new YearMonth(2026, 9));
        Assert.Equal(1, vm.Payments.Count);

        dialogs.SavePath = Path.Combine(Path.GetDirectoryName(path)!, "out.csv");
        vm.ExportCsvCommand.Execute(null);
        var bytes = File.ReadAllBytes(dialogs.SavePath);
        Assert.True(bytes.Length > 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF, "UTF-8 BOM");
    }

    [Test]
    public static void Hiring_evaluate_and_clear_on_input_change()
    {
        var (session, _, _) = VmTestHost.Create(ExampleData.Create(VmTestHost.Today));
        var vm = new HiringViewModel(session);
        vm.Refresh();

        vm.SalaryText = "";
        vm.EvaluateCommand.Execute(null);
        Assert.Contains("월 급여", vm.InputError);

        vm.Role = "애니메이터";
        vm.SalaryText = "300만";
        vm.SelectedCategory = Options.OptionalCategories.First(o => o.Value == ContractorCategory.Animation);
        vm.BottleneckMonthsText = "3";
        vm.CannotSolve = true;
        vm.EvaluateCommand.Execute(null);

        Assert.True(vm.HasResult);
        Assert.Equal(3, vm.Gates.Count);
        Assert.Equal(6, vm.OutsourcingBars.Count);
        Assert.True(vm.Notes.Count > 0);

        vm.SalaryText = "310만";
        Assert.False(vm.HasResult); // 입력이 바뀌면 이전 판정을 지움
        Assert.Equal(0, vm.Gates.Count);
    }

    [Test]
    public static void Finance_add_cash_revenue_and_expense()
    {
        var (session, _, _) = VmTestHost.Create();
        var vm = new FinanceViewModel(session);
        vm.Refresh();

        vm.NewCashAmountText = "1억 2천만";
        vm.AddCashCommand.Execute(null);
        Assert.Equal(120_000_000m, session.Data.CashSnapshots.Single().Balance);

        vm.NewRevenueMonthText = "2026-13";
        vm.NewRevenueAmountText = "500만";
        vm.AddRevenueCommand.Execute(null);
        Assert.Contains("형식", vm.RevenueError);
        vm.NewRevenueMonthText = "2026-09";
        vm.AddRevenueCommand.Execute(null);
        Assert.Equal(5_000_000m, session.Data.Revenues.Single().Amount);

        vm.NewExpenseCommand.Execute(null);
        vm.ExpenseName = "구독";
        vm.ExpenseAmountText = "45만";
        vm.SaveExpenseCommand.Execute(null);
        Assert.Equal(450_000m, session.Data.Expenses.Single().MonthlyAmount);
        Assert.Equal(4, vm.Tiles.Count);
        Assert.Equal(12, vm.RevenueBars.Count);
    }

    [Test]
    public static void Settings_save_validates_and_applies()
    {
        var (session, _, _) = VmTestHost.Create();
        var vm = new SettingsViewModel(session);
        vm.Refresh();

        vm.EmployerInsuranceText = "200";
        vm.SaveCommand.Execute(null);
        Assert.Contains("사업주 4대보험", vm.Error);
        Assert.Equal(0.109m, session.Settings.EmployerInsuranceRate);

        vm.EmployerInsuranceText = "11.5%";
        vm.DayOptions.First(d => d.Day == DayOfWeek.Saturday).IsChecked = true;
        vm.MinRunwayText = "24";
        vm.SaveCommand.Execute(null);
        Assert.Equal("", vm.Error);
        Assert.Equal(0.115m, session.Settings.EmployerInsuranceRate);
        Assert.Equal(6, session.Settings.OperatingDays.Count);
        Assert.Equal(24, session.Settings.MinRunwayMonths);
    }

    [Test]
    public static void Settings_holidays_add_remove_restore()
    {
        var (session, dialogs, _) = VmTestHost.Create();
        var vm = new SettingsViewModel(session);
        vm.Refresh();
        var before = session.Settings.Holidays.Count;

        vm.NewHolidayDate = new DateTime(2026, 12, 31);
        vm.NewHolidayName = "창립기념일";
        vm.AddHolidayCommand.Execute(null);
        Assert.Equal(before + 1, session.Settings.Holidays.Count);

        vm.AddHolidayCommand.Execute(null);
        Assert.Contains("이미", vm.Error);

        vm.SelectedHoliday = vm.Holidays.First(h => h.Name == "창립기념일");
        vm.RemoveHolidayCommand.Execute(null);
        Assert.Equal(before, session.Settings.Holidays.Count);

        session.Settings.Holidays.RemoveAt(0);
        vm.RestoreHolidaysCommand.Execute(null);
        Assert.Equal(before, session.Settings.Holidays.Count);
        Assert.True(dialogs.Messages.Last().Contains("1일", StringComparison.Ordinal));
    }

    [Test]
    public static void Restore_from_backup_replaces_content_and_refreshes_pages()
    {
        var (session, dialogs, path) = VmTestHost.Create();
        var main = new MainViewModel(session);
        session.Commit("처음 저장");

        var backupPath = Path.Combine(Path.GetDirectoryName(path)!, "backup.studioops");
        JsonDataStore.WriteCopy(backupPath, ExampleData.Create(VmTestHost.Today));
        dialogs.OpenPath = backupPath;
        main.Files.RestoreBackupCommand.Execute(null);

        Assert.Equal(4, session.Data.Employees.Count);
        Assert.Equal("예시 스튜디오", main.CompanyName);
        Assert.True(StudioFile.SamePath(path, session.DataFilePath), "되살리기는 지금 파일의 내용만 바꿈");
        Assert.True(Directory.GetFiles(session.BackupDirectory).Length >= 1, "되살리기 전 내용이 백업됨");
        Assert.Contains("백업에서 되살림", main.StatusText);
        Assert.Equal(4, new JsonDataStore(path, session.Paths.BackupRoot).Load().Employees.Count);
    }

    [Test]
    public static void Main_navigation_and_dashboard()
    {
        var (session, _, _) = VmTestHost.Create(ExampleData.Create(VmTestHost.Today));
        var main = new MainViewModel(session);
        Assert.True(main.CurrentPage is DashboardViewModel);
        Assert.Equal(6, main.Dashboard.Tiles.Count);
        Assert.True(main.Dashboard.HasAlerts);
        Assert.True(main.Dashboard.HasUpcoming);

        main.NavigateCommand.Execute("finance");
        Assert.True(main.CurrentPage is FinanceViewModel);
        main.NavigateCommand.Execute("nope");
        Assert.True(main.CurrentPage is FinanceViewModel);
        Assert.Equal(11, main.NavItems.Count);
    }

    [Test]
    public static void Dashboard_copies_briefing_without_names()
    {
        var data = ExampleData.Create(VmTestHost.Today);
        var (session, dialogs, _) = VmTestHost.Create(data);
        var main = new MainViewModel(session);
        main.Dashboard.CopyBriefingCommand.Execute(null);

        var text = Assert.NotNull(dialogs.Clipboard);
        Assert.Contains("# 인디 게임 스튜디오 운영 현황 (2026-10-10 기준)", text);
        Assert.Contains("## 자금", text);
        Assert.Contains("재직 직원 4명", text);
        Assert.Contains("근로자성 점검: 높음 1", text);
        Assert.Contains("원천세 신고·납부", text);
        foreach (var name in data.Employees.Select(e => e.Name).Concat(data.Contractors.Select(c => c.Name)))
        {
            Assert.False(text.Contains(name, StringComparison.Ordinal), $"요약에 이름이 들어감: {name}");
        }
    }

    [Test]
    public static void Compliance_reminders_complete_and_delete()
    {
        var (session, _, _) = VmTestHost.Create(ExampleData.Create(VmTestHost.Today));
        var vm = new ComplianceViewModel(session);
        vm.Refresh();
        Assert.True(vm.HasItems);

        vm.NewReminderTitle = "IR 자료 업데이트";
        vm.NewReminderDate = new DateTime(2026, 10, 12);
        vm.AddReminderCommand.Execute(null);
        var row = vm.Items.First(i => i.Title == "IR 자료 업데이트");
        Assert.True(vm.CompleteItemCommand.CanExecute(row));
        vm.CompleteItemCommand.Execute(row);
        Assert.False(vm.Items.Any(i => i.Title == "IR 자료 업데이트"));
        Assert.True(session.Data.Reminders.Single(r => r.Title == "IR 자료 업데이트").Done);

        var reminderRow = vm.Reminders.First(r => r.Title == "IR 자료 업데이트");
        reminderRow.IsDone = false; // 다시 열기
        Assert.True(vm.Items.Any(i => i.Title == "IR 자료 업데이트"));

        vm.SelectedReminder = vm.Reminders.First(r => r.Title == "IR 자료 업데이트");
        vm.DeleteReminderCommand.Execute(null);
        Assert.False(session.Data.Reminders.Any(r => r.Title == "IR 자료 업데이트"));
    }
}

public static class ParserTests
{
    [Test]
    public static void Money_parsing_accepts_korean_units()
    {
        decimal v;
        Assert.True(InputParser.TryParseMoney("1,200,000", out v)); Assert.Equal(1_200_000m, v);
        Assert.True(InputParser.TryParseMoney("350만", out v)); Assert.Equal(3_500_000m, v);
        Assert.True(InputParser.TryParseMoney("1.5억", out v)); Assert.Equal(150_000_000m, v);
        Assert.True(InputParser.TryParseMoney("1억 2천만", out v)); Assert.Equal(120_000_000m, v);
        Assert.True(InputParser.TryParseMoney("₩ 5,000원", out v)); Assert.Equal(5_000m, v);
        Assert.True(InputParser.TryParseMoney("0", out v)); Assert.Equal(0m, v);
        Assert.False(InputParser.TryParseMoney("abc", out _));
        Assert.False(InputParser.TryParseMoney("", out _));
        Assert.False(InputParser.TryParseMoney("-5", out _));
    }

    [Test]
    public static void Percent_and_int_parsing()
    {
        Assert.True(InputParser.TryParsePercent("10.9", out var p)); Assert.Equal(0.109m, p);
        Assert.True(InputParser.TryParsePercent("10.9 %", out p)); Assert.Equal(0.109m, p);
        Assert.False(InputParser.TryParsePercent("150", out _));
        Assert.True(InputParser.TryParseInt(" 18 ", 1, 60, out var i)); Assert.Equal(18, i);
        Assert.False(InputParser.TryParseInt("0", 1, 60, out _));
    }

    [Test]
    public static void Formatting_helpers()
    {
        Assert.Equal("1,234,567원", Fmt.Money(1_234_567m));
        Assert.Equal("—", Fmt.Money((decimal?)null));
        Assert.Equal("18.5개월", Fmt.Months(18.5m));
        Assert.Equal("제한 없음", Fmt.Months(null));
        Assert.Equal("D-3", Fmt.DDay(new DateOnly(2026, 10, 13), VmTestHost.Today));
        Assert.Equal("오늘", Fmt.DDay(VmTestHost.Today, VmTestHost.Today));
        Assert.Equal("2일 지남", Fmt.DDay(new DateOnly(2026, 10, 8), VmTestHost.Today));
        Assert.Equal("10.9", Fmt.PercentInput(0.109m));
        Assert.Equal("2026-10-10 (토)", Fmt.DateWithDay(VmTestHost.Today));
    }
}
