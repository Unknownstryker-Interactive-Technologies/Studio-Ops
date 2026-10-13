using StudioOps.Core.Models;
using StudioOps.Core.Persistence;
using StudioOps.Core.Services;
using StudioOps.ViewModels;
using StudioOps.ViewModels.Infrastructure;

namespace StudioOps.Tests;

/// <summary>코드 리뷰에서 찾은 문제들이 다시 생기지 않는지 확인합니다.</summary>
public static class RegressionTests
{
    // ── 화면을 떠날 때 WPF가 콤보박스에 null을 밀어 넣어도 값이 바뀌지 않아야 함 ──

    [Test]
    public static void Leaving_staff_page_keeps_editor_values()
    {
        var data = new StudioData();
        data.Employees.Add(new Employee
        {
            Name = "계약직",
            Type = EmploymentType.FixedTerm,
            StartDate = new DateOnly(2026, 1, 1),
            ContractEndDate = new DateOnly(2026, 12, 31),
            MonthlySalary = 3_000_000m,
        });
        var (session, _, _) = VmTestHost.Create(data);
        var vm = new StaffViewModel(session);
        vm.Refresh();
        vm.SelectedEmployee = vm.Employees.Single();

        // WPF가 뷰를 떼어 낼 때 하는 일
        vm.Editor.SelectedType = null!;
        vm.SelectedEmployee = null;

        vm.Refresh(); // 다시 들어옴
        vm.Editor.Notes = "메모 수정";
        vm.SaveCommand.Execute(null);

        var saved = session.Data.Employees.Single();
        Assert.Equal(EmploymentType.FixedTerm, saved.Type);
        Assert.Equal(new DateOnly(2026, 12, 31), saved.ContractEndDate);
        Assert.Equal("메모 수정", saved.Notes);
    }

    [Test]
    public static void Leaving_contractor_page_keeps_editor_values()
    {
        var data = new StudioData();
        var c = new Contractor { Name = "사운드랩", Kind = ContractorKind.Business, Category = ContractorCategory.Sound };
        data.Contractors.Add(c);
        var order = new WorkOrder
        {
            ContractorId = c.Id,
            Title = "BGM",
            OrderDate = new DateOnly(2026, 9, 1),
            Amount = 1_000_000m,
            Status = OrderStatus.Paid,
            AcceptedDate = new DateOnly(2026, 9, 20),
            PaidDate = new DateOnly(2026, 9, 25),
        };
        order.Payment = PaymentCalculator.Calculate(order, c, data.Settings);
        data.Orders.Add(order);
        var (session, _, _) = VmTestHost.Create(data);
        var vm = new ContractorsViewModel(session);
        vm.Refresh();
        vm.SelectedContractor = vm.Contractors.Single();
        vm.SelectedOrder = vm.Orders.Single();
        vm.OrderFilter = vm.OrderFilters.First(f => f.Value == ContractorsViewModel.FilterPaid);
        vm.SelectedMonth = vm.MonthOptions.First(m => m.Value == new YearMonth(2026, 9));
        vm.SelectedTab = 2;

        // WPF가 뷰를 떼어 낼 때 하는 일
        vm.ContractorEditor.SelectedCategory = null!;
        vm.ContractorEditor.SelectedKind = null!;
        vm.OrderEditor.SelectedContractor = null;
        vm.OrderEditor.SelectedStatus = null!;
        vm.OrderFilter = null!;
        vm.SelectedMonth = null;
        vm.SelectedTab = -1;
        vm.SelectedContractor = null;
        vm.SelectedOrder = null;

        vm.Refresh(); // 다시 들어옴
        Assert.Equal(2, vm.SelectedTab);
        Assert.Equal(ContractorsViewModel.FilterPaid, vm.OrderFilter.Value);
        Assert.Equal(new YearMonth(2026, 9), vm.SelectedMonth!.Value);
        Assert.Equal(1, vm.Payments.Count);

        vm.ContractorEditor.Notes = "메모";
        vm.SaveContractorCommand.Execute(null);
        Assert.Equal(ContractorKind.Business, c.Kind);
        Assert.Equal(ContractorCategory.Sound, c.Category);

        vm.OrderEditor.Notes = "메모";
        vm.SaveOrderCommand.Execute(null);
        Assert.Equal("", vm.OrderEditor.Error);
        Assert.Equal(OrderStatus.Paid, order.Status);
        Assert.Equal(new DateOnly(2026, 9, 25), order.PaidDate);
        Assert.Equal(100_000m, order.Payment!.Vat);
    }

    [Test]
    public static void Null_selection_is_ignored_on_other_pages()
    {
        var (session, _, _) = VmTestHost.Create(ExampleData.Create(VmTestHost.Today));

        var hiring = new HiringViewModel(session);
        hiring.SalaryText = "300만";
        hiring.SelectedCategory = Options.OptionalCategories.First(o => o.Value == ContractorCategory.Animation);
        hiring.EvaluateCommand.Execute(null);
        hiring.SelectedCategory = null!;
        Assert.True(hiring.HasResult);
        Assert.Equal(ContractorCategory.Animation, hiring.SelectedCategory.Value);

        var finance = new FinanceViewModel(session);
        finance.Refresh();
        finance.SelectedExpenseCategory = Options.Find(Options.ExpenseCategories, ExpenseCategory.Software);
        finance.SelectedExpenseCategory = null!;
        Assert.Equal(ExpenseCategory.Software, finance.SelectedExpenseCategory.Value);

        var compliance = new ComplianceViewModel(session);
        compliance.Refresh();
        compliance.Window = compliance.WindowOptions.First(o => o.Value == 90);
        compliance.Window = null!;
        Assert.Equal(90, compliance.Window.Value);

        var main = new MainViewModel(session);
        main.Navigate("finance");
        main.SelectedNav = null;
        Assert.True(main.CurrentPage is FinanceViewModel);
    }

    // ── 데이터 전체가 바뀌면 편집 칸을 비움 ──

    [Test]
    public static void Editors_reset_after_data_is_replaced()
    {
        var (session, _, _) = VmTestHost.Create(ExampleData.Create(VmTestHost.Today));
        var main = new MainViewModel(session);

        main.Staff.Refresh();
        main.Staff.SelectedEmployee = main.Staff.Employees.First();
        main.Contractors.Refresh();
        main.Contractors.SelectedContractor = main.Contractors.Contractors.First();
        main.Contractors.SelectedOrder = main.Contractors.Orders.First();
        main.Finance.Refresh();
        main.Finance.SelectedExpense = main.Finance.ExpenseRows.First();
        Assert.False(main.Staff.Editor.IsNew);

        session.ReplaceData(new StudioData(), "전체 초기화");

        Assert.True(main.Staff.Editor.IsNew);
        Assert.False(main.Staff.DeleteCommand.CanExecute(null));
        Assert.True(main.Contractors.ContractorEditor.IsNew);
        Assert.True(main.Contractors.OrderEditor.IsNew);
        Assert.Equal("새 고정비", main.Finance.ExpenseHeader);

        // 저장해도 예전 직원이 되살아나지 않음
        main.Staff.SaveCommand.Execute(null);
        Assert.Equal(0, session.Data.Employees.Count);
    }

    // ── 회사 휴무일은 신고 기한을 미루지 않음 ──

    [Test]
    public static void Company_closure_day_does_not_delay_tax_deadline()
    {
        var data = new StudioData();
        data.Employees.Add(TestData.Emp("직원", "2026-01-01"));
        data.Settings.Holidays.Add(new Holiday { Date = new DateOnly(2026, 11, 10), Name = "창립기념일", IsStatutory = false });

        var calendar = OperatingCalendar.From(data.Settings);
        Assert.False(calendar.IsOperatingDay(new DateOnly(2026, 11, 10)));
        Assert.True(calendar.IsBusinessDay(new DateOnly(2026, 11, 10)));

        var items = ComplianceScheduler.Generate(data, new DateOnly(2026, 11, 1), 15);
        Assert.True(items.Any(i => i.Title.StartsWith("원천세", StringComparison.Ordinal) && i.Date == new DateOnly(2026, 11, 10)));

        data.Settings.Holidays.Last().IsStatutory = true; // 임시공휴일이라면 미뤄짐
        items = ComplianceScheduler.Generate(data, new DateOnly(2026, 11, 1), 15);
        Assert.True(items.Any(i => i.Title.StartsWith("원천세", StringComparison.Ordinal) && i.Date == new DateOnly(2026, 11, 11)));
    }

    // ── 급여일 전에 퇴사해도 마지막 달 급여·원천세·4대보험 일정이 나옴 ──

    [Test]
    public static void Employee_leaving_before_payday_still_gets_last_month_items()
    {
        var data = new StudioData();
        data.Employees.Add(TestData.Emp("퇴사 예정", "2026-01-01", "2026-10-15"));
        var items = ComplianceScheduler.Generate(data, new DateOnly(2026, 10, 1), 45);

        var payroll = Assert.NotNull(items.FirstOrDefault(i => i.Category == DueCategory.Payroll && i.Date == new DateOnly(2026, 10, 25)));
        Assert.Contains("지급 대상 1명", payroll.Detail);
        Assert.True(items.Any(i => i.Category == DueCategory.Insurance && i.Date == new DateOnly(2026, 11, 10)));
        Assert.True(items.Any(i => i.Title.StartsWith("원천세", StringComparison.Ordinal) && i.Date == new DateOnly(2026, 11, 10)));
        Assert.False(items.Any(i => i.Category == DueCategory.Payroll && i.Date == new DateOnly(2026, 11, 25)));
    }

    // ── 신고 자료는 지급 당시 유형·세액 기준 ──

    [Test]
    public static void Schedule_and_csv_use_kind_recorded_at_payment()
    {
        var data = new StudioData();
        var c = new Contractor { Name = "프리랜서", Kind = ContractorKind.Individual };
        data.Contractors.Add(c);
        var order = new WorkOrder { ContractorId = c.Id, Title = "원화", OrderDate = new DateOnly(2026, 9, 1), Amount = 1_000_000m, Status = OrderStatus.Paid, PaidDate = new DateOnly(2026, 9, 25) };
        order.Payment = PaymentCalculator.Calculate(order, c, data.Settings);
        data.Orders.Add(order);

        c.Kind = ContractorKind.Business; // 나중에 사업자로 바뀜

        var items = ComplianceScheduler.Generate(data, new DateOnly(2026, 10, 1), 45);
        var withholding = Assert.NotNull(items.FirstOrDefault(i => i.Title.StartsWith("원천세", StringComparison.Ordinal)));
        Assert.Contains("사업소득 1건", withholding.Detail);
        Assert.Contains("2026-09-25,프리랜서,개인", CsvExporter.PaymentsForMonth(data, new YearMonth(2026, 9)));

        // 유형 기록이 없는 예전 기록은 지금 외주처 유형으로 채움
        order.Payment.Kind = null;
        Assert.Equal(ContractorKind.Business, PaymentCalculator.Resolve(order, data)!.Kind);
    }

    [Test]
    public static void Resaving_paid_order_keeps_recorded_tax()
    {
        var data = new StudioData();
        var c = new Contractor { Name = "프리랜서", Kind = ContractorKind.Individual };
        data.Contractors.Add(c);
        var order = new WorkOrder { ContractorId = c.Id, Title = "원화", OrderDate = new DateOnly(2026, 9, 1), Amount = 2_400_000m, Status = OrderStatus.Paid, AcceptedDate = new DateOnly(2026, 9, 20), PaidDate = new DateOnly(2026, 9, 25) };
        order.Payment = PaymentCalculator.Calculate(order, c, data.Settings);
        data.Orders.Add(order);
        var (session, _, _) = VmTestHost.Create(data);
        var vm = new ContractorsViewModel(session);
        vm.Refresh();

        data.Settings.BusinessIncomeTaxRate = 0.05m; // 요율이 나중에 바뀜
        vm.SelectedOrder = vm.Orders.Single();
        vm.OrderEditor.Notes = "메모만 수정";
        vm.SaveOrderCommand.Execute(null);
        Assert.Equal(72_000m, order.Payment!.IncomeTax);

        vm.OrderEditor.AmountText = "250만"; // 금액을 고치면 다시 계산
        vm.SaveOrderCommand.Execute(null);
        Assert.Equal(125_000m, order.Payment!.IncomeTax);
    }

    [Test]
    public static void Order_of_archived_contractor_can_be_saved()
    {
        var data = new StudioData();
        var c = new Contractor { Name = "예전 외주", Archived = true };
        data.Contractors.Add(c);
        data.Orders.Add(new WorkOrder { ContractorId = c.Id, Title = "예전 작업", OrderDate = new DateOnly(2026, 5, 1), Amount = 100_000m });
        var (session, _, _) = VmTestHost.Create(data);
        var vm = new ContractorsViewModel(session);
        vm.Refresh();

        vm.SelectedOrder = vm.Orders.Single();
        Assert.NotNull(vm.OrderEditor.SelectedContractor);
        vm.OrderEditor.Notes = "메모";
        vm.SaveOrderCommand.Execute(null);
        Assert.Equal("", vm.OrderEditor.Error);
        Assert.Equal("메모", data.Orders.Single().Notes);
    }

    // ── 숫자·기준 ──

    [Test]
    public static void Runway_just_under_minimum_fails_hiring_gate()
    {
        var data = new StudioData();
        data.Settings.FoundedDate = new DateOnly(2025, 1, 1);
        data.Expenses.Add(new RecurringExpense { Name = "고정비", MonthlyAmount = 1_000_000m });
        // 소진액 1,000,000원, 현금 17,960,000원 = 17.96개월(반올림하면 18개월이 되어 기준을 통과해 버림)
        data.CashSnapshots.Add(new CashSnapshot { Date = new DateOnly(2026, 10, 1), Balance = 17_960_000m });

        var summary = FinanceAnalyzer.Summarize(data, new DateOnly(2026, 10, 10));
        Assert.Equal(17.9m, summary.RunwayMonthsNoRevenue);

        // 총비용이 0으로 반올림되는 아주 작은 급여로 런웨이 조건만 봄
        var result = HiringGateEvaluator.Evaluate(data, new HiringInput("", 0.0001m, null, 3, true), new DateOnly(2026, 10, 10));
        Assert.False(result.Gates[0].Passed);
        Assert.True(AlertGenerator.Generate(data, new DateOnly(2026, 10, 10)).Any(a => a.Title.Contains("17.9개월", StringComparison.Ordinal)));
    }

    [Test]
    public static void Latest_cash_on_same_day_is_the_last_entered()
    {
        var data = new StudioData();
        data.CashSnapshots.Add(new CashSnapshot { Date = new DateOnly(2026, 10, 1), Balance = 100m });
        data.CashSnapshots.Add(new CashSnapshot { Date = new DateOnly(2026, 10, 1), Balance = 200m });
        data.CashSnapshots.Add(new CashSnapshot { Date = new DateOnly(2026, 9, 1), Balance = 999m });
        Assert.Equal(200m, data.LatestCash(new DateOnly(2026, 10, 10))!.Balance);
    }

    [Test]
    public static void Outsourcing_average_starts_at_first_order_when_founded_date_is_later()
    {
        var data = new StudioData();
        data.Settings.FoundedDate = new DateOnly(2026, 12, 1); // 잘못 넣은 미래 날짜
        var c = new Contractor { Name = "외주" };
        data.Contractors.Add(c);
        data.Orders.Add(new WorkOrder { ContractorId = c.Id, OrderDate = new DateOnly(2026, 8, 5), Amount = 600_000m });
        data.Orders.Add(new WorkOrder { ContractorId = c.Id, OrderDate = new DateOnly(2026, 9, 5), Amount = 600_000m });
        var s = FinanceAnalyzer.Summarize(data, new DateOnly(2026, 10, 10));
        Assert.Equal(2, s.OutsourcingMonthsConsidered);
        Assert.Equal(600_000m, s.AverageMonthlyOutsourcing);
    }

    [Test]
    public static void Future_founded_date_is_rejected_in_settings()
    {
        var (session, _, _) = VmTestHost.Create();
        var vm = new SettingsViewModel(session);
        vm.Refresh();
        vm.FoundedDate = new DateTime(2027, 1, 1);
        vm.SaveCommand.Execute(null);
        Assert.Contains("사업 개시일", vm.Error);
        Assert.Null(session.Settings.FoundedDate);
    }

    [Test]
    public static void Settings_can_add_statutory_or_closure_days()
    {
        var (session, _, _) = VmTestHost.Create();
        var vm = new SettingsViewModel(session);
        vm.Refresh();

        vm.NewHolidayDate = new DateTime(2026, 11, 20);
        vm.AddHolidayCommand.Execute(null);
        var closure = session.Settings.Holidays.Single(h => h.Date == new DateOnly(2026, 11, 20));
        Assert.False(closure.IsStatutory);
        Assert.Equal("회사 휴무일", closure.Name);

        vm.NewHolidayDate = new DateTime(2026, 11, 27);
        vm.NewHolidayIsStatutory = true;
        vm.AddHolidayCommand.Execute(null);
        Assert.True(session.Settings.Holidays.Single(h => h.Date == new DateOnly(2026, 11, 27)).IsStatutory);
        Assert.False(vm.NewHolidayIsStatutory); // 다음 입력을 위해 되돌림
        Assert.Equal("공휴일", vm.Holidays.First(h => h.Model.Date == new DateOnly(2026, 11, 27)).KindLabel);
    }

    [Test]
    public static void Compliance_window_follows_settings_value()
    {
        var (session, _, _) = VmTestHost.Create();
        var vm = new ComplianceViewModel(session);
        vm.Refresh();
        Assert.Equal(30, vm.Window.Value);

        session.Settings.AlertWindowDays = 45;
        vm.Refresh();
        Assert.Equal(45, vm.Window.Value);
        Assert.Equal("45일", vm.Window.Label);
        Assert.True(vm.WindowOptions.Select(o => o.Value).SequenceEqual(new[] { 14, 30, 45, 60, 90, 180 }));
    }

    [Test]
    public static void Dashboard_withholding_caption_respects_semiannual_filing()
    {
        var data = new StudioData();
        data.Settings.SemiAnnualWithholding = true;
        var c = new Contractor { Name = "프리랜서" };
        data.Contractors.Add(c);
        var order = new WorkOrder { ContractorId = c.Id, Title = "x", OrderDate = new DateOnly(2026, 10, 1), Amount = 1_000_000m, Status = OrderStatus.Paid, PaidDate = new DateOnly(2026, 10, 5) };
        order.Payment = PaymentCalculator.Calculate(order, c, data.Settings);
        data.Orders.Add(order);
        var (session, _, _) = VmTestHost.Create(data);
        var vm = new DashboardViewModel(session);
        vm.Refresh();
        var tile = vm.Tiles.Single(t => t.Label == "이번 달 외주 지급");
        Assert.Contains("2027-01-11까지 신고·납부", tile.Caption); // 1/10 일요일 → 1/11
    }

    // ── 손상된 파일 ──

    [Test]
    public static void Malformed_entries_are_cleaned_or_rejected()
    {
        var cleaned = JsonDataStore.Deserialize("""
            {
              "schemaVersion": 1,
              "settings": { "payDay": 99, "alertWindowDays": 0, "vatRate": 5, "operatingDays": ["Monday"],
                            "holidays": [null, { "date": "2026-10-09", "name": "한글날" }, { "date": "2026-11-20", "name": "창립" }] },
              "employees": [null],
              "cashSnapshots": [null],
              "reminders": [null],
              "contractors": [ { "name": "x", "workerStatusFlags": [null, "fixed-hours"] } ]
            }
            """);
        Assert.Equal(0, cleaned.Employees.Count);
        Assert.Equal(0, cleaned.CashSnapshots.Count);
        Assert.Equal(31, cleaned.Settings.PayDay);
        Assert.Equal(7, cleaned.Settings.AlertWindowDays);
        Assert.Equal(1m, cleaned.Settings.VatRate);
        Assert.Equal(2, cleaned.Settings.Holidays.Count);
        Assert.True(cleaned.Settings.Holidays[0].IsStatutory);  // 기본 공휴일 날짜는 법정 공휴일로 복원
        Assert.False(cleaned.Settings.Holidays[1].IsStatutory);
        Assert.Equal(1, cleaned.Contractors[0].WorkerStatusFlags.Count);
        Assert.Equal(0, StudioDataValidator.Check(cleaned, VmTestHost.Today).Count);

        var badMonth = Assert.Throws<DataLoadException>(() => JsonDataStore.Deserialize(
            """{"revenues":[{"year":2026,"month":0,"amount":1,"source":"Steam"}]}"""));
        Assert.Contains("연·월", badMonth.Message);

        var negative = Assert.Throws<DataLoadException>(() => JsonDataStore.Deserialize(
            """{"orders":[{"title":"x","orderDate":"2026-09-01","amount":-5}]}"""));
        Assert.Contains("음수", negative.Message);

        var farDate = Assert.Throws<DataLoadException>(() => JsonDataStore.Deserialize(
            """{"employees":[{"name":"x","startDate":"9999-12-31","monthlySalary":1}]}"""));
        Assert.Contains("입사일", farDate.Message);

        var noStart = Assert.Throws<DataLoadException>(() => JsonDataStore.Deserialize(
            """{"employees":[{"name":"x","monthlySalary":1}]}"""));
        Assert.Contains("입사일이 없습니다", noStart.Message);
    }

    [Test]
    public static void Restore_of_malformed_file_leaves_data_untouched()
    {
        var (session, dialogs, path) = VmTestHost.Create(ExampleData.Create(VmTestHost.Today));
        var vm = new FileViewModel(session);
        var bad = Path.Combine(Path.GetDirectoryName(path)!, "bad.json");
        Directory.CreateDirectory(Path.GetDirectoryName(bad)!);
        File.WriteAllText(bad, """{"revenues":[{"year":2026,"month":13,"amount":1}]}""");
        dialogs.OpenPath = bad;

        vm.RestoreBackupCommand.Execute(null);
        Assert.Equal(4, session.Data.Employees.Count);
        Assert.True(dialogs.Messages.Any(m => m.StartsWith("error:", StringComparison.Ordinal)));
    }

    [Test]
    public static void Example_data_and_empty_data_pass_validation()
    {
        Assert.Equal(0, StudioDataValidator.Check(ExampleData.Create(VmTestHost.Today), VmTestHost.Today).Count);
        Assert.Equal(0, StudioDataValidator.Check(new StudioData(), VmTestHost.Today).Count);
    }
}

public static class MoneyParserTests
{
    [Test]
    public static void Korean_units_including_cheon_and_baek()
    {
        void Is(string text, decimal expected)
        {
            Assert.True(InputParser.TryParseMoney(text, out var v), $"'{text}'을(를) 읽지 못함");
            Assert.Equal(expected, v, text);
        }

        Is("천만", 10_000_000m);
        Is("1억 천만", 110_000_000m);
        Is("1.5천만", 15_000_000m);
        Is("2.5백만", 2_500_000m);
        Is("2천5백만", 25_000_000m);
        Is("1억2천5백만", 125_000_000m);
        Is("만원", 10_000m);
        Is("5천", 5_000m);
        Is("십만", 100_000m);
        Is("1억2천", 100_002_000m);
        Is("1억 5000만", 150_000_000m);
        Is("3,200,000원", 3_200_000m);
        Is("320만", 3_200_000m);

        Assert.False(InputParser.TryParseMoney("백천", out _));
        Assert.False(InputParser.TryParseMoney("1..5", out _));
        Assert.False(InputParser.TryParseMoney("5만1억", out _));
        Assert.False(InputParser.TryParseMoney("99999999999999999999999999억", out _));
        Assert.False(InputParser.TryParseMoney("원", out _));
    }
}
