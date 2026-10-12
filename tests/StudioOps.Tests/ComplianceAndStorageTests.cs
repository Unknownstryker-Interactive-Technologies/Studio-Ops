using StudioOps.Core.Models;
using StudioOps.Core.Persistence;
using StudioOps.Core.Services;

namespace StudioOps.Tests;

public static class ComplianceTests
{
    private static (StudioData Data, Contractor Contractor) WithPaidIndividual(string paidDate, decimal amount = 1_000_000m)
    {
        var data = new StudioData();
        var c = new Contractor { Name = "개인 외주", Kind = ContractorKind.Individual, ContractSignedDate = new DateOnly(2026, 1, 1), RightsIncludeDerivativeWorks = true };
        data.Contractors.Add(c);
        var order = new WorkOrder
        {
            ContractorId = c.Id,
            Title = "원화 10장",
            OrderDate = new DateOnly(2026, 9, 1),
            Amount = amount,
            Status = OrderStatus.Paid,
            AcceptedDate = DateOnly.Parse(paidDate),
            PaidDate = DateOnly.Parse(paidDate),
        };
        order.Payment = PaymentCalculator.Calculate(order, c, data.Settings);
        data.Orders.Add(order);
        return (data, c);
    }

    [Test]
    public static void Business_income_withholding_and_statement_deadlines()
    {
        var (data, _) = WithPaidIndividual("2026-09-15");
        var items = ComplianceScheduler.Generate(data, new DateOnly(2026, 10, 1), 45);

        var withholding = Assert.NotNull(items.FirstOrDefault(i => i.Title.StartsWith("원천세", StringComparison.Ordinal)));
        Assert.Equal(new DateOnly(2026, 10, 12), withholding.Date); // 10/10 토 → 10/12 월
        Assert.Contains("사업소득 1건", withholding.Detail);
        Assert.Contains("소득세 30,000원", withholding.Detail);

        var statement = Assert.NotNull(items.FirstOrDefault(i => i.Title.Contains("사업소득", StringComparison.Ordinal) && i.Title.Contains("간이", StringComparison.Ordinal)));
        Assert.Equal(new DateOnly(2026, 11, 2), statement.Date); // 10/31 토 → 11/2 월
    }

    [Test]
    public static void Semi_annual_withholding_moves_to_january()
    {
        var (data, _) = WithPaidIndividual("2026-09-15");
        data.Settings.SemiAnnualWithholding = true;
        var items = ComplianceScheduler.Generate(data, new DateOnly(2026, 12, 20), 30);
        var withholding = Assert.NotNull(items.FirstOrDefault(i => i.Title.StartsWith("원천세", StringComparison.Ordinal)));
        Assert.Equal(new DateOnly(2027, 1, 11), withholding.Date); // 1/10 일 → 1/11 월
    }

    [Test]
    public static void Wage_statement_is_semiannual_in_2026_and_monthly_from_2027()
    {
        Assert.Equal(new DateOnly(2027, 1, 31), ComplianceScheduler.WageStatementDueRaw(new YearMonth(2026, 9)));
        Assert.Equal(new DateOnly(2026, 7, 31), ComplianceScheduler.WageStatementDueRaw(new YearMonth(2026, 3)));
        Assert.Equal(new DateOnly(2027, 2, 28), ComplianceScheduler.WageStatementDueRaw(new YearMonth(2027, 1)));

        var calendar = TestData.DefaultCalendar();
        Assert.Equal(new DateOnly(2027, 3, 2), calendar.OnOrNextBusinessDay(new DateOnly(2027, 2, 28))); // 일 → 삼일절 → 화
    }

    [Test]
    public static void Payroll_generates_payday_insurance_and_withholding()
    {
        var data = new StudioData();
        data.Employees.Add(TestData.Emp("직원", "2026-01-01"));
        var items = ComplianceScheduler.Generate(data, new DateOnly(2026, 10, 1), 45);

        Assert.True(items.Any(i => i.Category == DueCategory.Payroll && i.Date == new DateOnly(2026, 10, 25)));
        Assert.True(items.Any(i => i.Category == DueCategory.Insurance && i.Date == new DateOnly(2026, 10, 12)));
        Assert.True(items.Any(i => i.Category == DueCategory.Insurance && i.Date == new DateOnly(2026, 11, 10)));
        var withholding = items.Where(i => i.Title.StartsWith("원천세", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, withholding.Count);
        Assert.Contains("근로소득 1명", withholding[0].Detail);
    }

    [Test]
    public static void Withholding_merges_wages_and_business_income_on_same_day()
    {
        var (data, _) = WithPaidIndividual("2026-09-15");
        data.Employees.Add(TestData.Emp("직원", "2026-01-01"));
        var items = ComplianceScheduler.Generate(data, new DateOnly(2026, 10, 1), 20);
        var oct12 = items.Where(i => i.Title.StartsWith("원천세", StringComparison.Ordinal) && i.Date == new DateOnly(2026, 10, 12)).ToList();
        Assert.Equal(1, oct12.Count);
        Assert.Contains("근로소득 1명", oct12[0].Detail);
        Assert.Contains("사업소득 1건", oct12[0].Detail);
    }

    [Test]
    public static void Outsourcing_overdue_unpaid_and_reminders()
    {
        var data = new StudioData();
        var c = new Contractor { Name = "외주" };
        data.Contractors.Add(c);
        data.Orders.Add(new WorkOrder { ContractorId = c.Id, Title = "늦은 작업", OrderDate = new DateOnly(2026, 9, 1), DueDate = new DateOnly(2026, 9, 25), Amount = 100m });
        data.Orders.Add(new WorkOrder { ContractorId = c.Id, Title = "미지급", OrderDate = new DateOnly(2026, 9, 1), Amount = 100m, Status = OrderStatus.Accepted, AcceptedDate = new DateOnly(2026, 9, 10) });
        data.Reminders.Add(new Reminder { Title = "지난 메모", Date = new DateOnly(2026, 9, 28) });
        data.Reminders.Add(new Reminder { Title = "끝난 메모", Date = new DateOnly(2026, 9, 28), Done = true });

        var today = new DateOnly(2026, 10, 1);
        var items = ComplianceScheduler.Generate(data, today, 30);

        var late = Assert.NotNull(items.FirstOrDefault(i => i.Title.Contains("마감 지남", StringComparison.Ordinal)));
        Assert.Equal(Severity.Critical, late.Severity);
        Assert.Contains("6일 지남", late.Detail);

        var unpaid = Assert.NotNull(items.FirstOrDefault(i => i.Title.Contains("미지급", StringComparison.Ordinal)));
        Assert.Equal(Severity.Warning, unpaid.Severity);
        Assert.Equal(today, unpaid.Date);

        Assert.True(items.Any(i => i.Title == "지난 메모" && i.Severity == Severity.Critical));
        Assert.False(items.Any(i => i.Title == "끝난 메모"));
    }

    [Test]
    public static void Staff_events_for_probation_contract_end_and_anniversary()
    {
        var data = new StudioData();
        data.Employees.Add(new Employee { Name = "수습", StartDate = new DateOnly(2026, 8, 1), ProbationEndDate = new DateOnly(2026, 10, 31), MonthlySalary = 1 });
        data.Employees.Add(new Employee { Name = "계약", Type = EmploymentType.FixedTerm, StartDate = new DateOnly(2026, 1, 1), ContractEndDate = new DateOnly(2026, 10, 20), MonthlySalary = 1 });
        data.Employees.Add(new Employee { Name = "1년", StartDate = new DateOnly(2025, 10, 15), MonthlySalary = 1 });

        var items = ComplianceScheduler.Generate(data, new DateOnly(2026, 10, 1), 30);
        Assert.True(items.Any(i => i.Title == "수습 종료 — 수습" && i.Date == new DateOnly(2026, 10, 31)));
        Assert.True(items.Any(i => i.Title == "계약 종료 — 계약"));
        Assert.True(items.Any(i => i.Title == "근속 1년 — 1년" && i.Date == new DateOnly(2026, 10, 15)));
    }
}

public static class AlertTests
{
    [Test]
    public static void Misclassified_contractors_can_push_over_five()
    {
        var today = new DateOnly(2026, 10, 15);
        var data = new StudioData();
        data.Employees.AddRange(TestData.Many(3, "2026-01-01"));
        for (var i = 0; i < 2; i++)
        {
            var c = new Contractor
            {
                Name = $"상주 외주{i}",
                WorkerStatusFlags = new List<string> { "fixed-hours", "fixed-place" },
                ContractSignedDate = today,
                RightsIncludeDerivativeWorks = true,
            };
            data.Contractors.Add(c);
            data.Orders.Add(new WorkOrder { ContractorId = c.Id, Title = "월 작업", OrderDate = today.AddDays(-10), Amount = 1m });
        }

        var alerts = AlertGenerator.Generate(data, today);
        Assert.True(alerts.Any(a => a.Severity == Severity.Critical && a.Title.Contains("5인 이상", StringComparison.Ordinal)));
        Assert.Equal(Severity.Critical, alerts[0].Severity); // 심각한 것부터
    }

    [Test]
    public static void Paperwork_and_cash_alerts()
    {
        var today = new DateOnly(2026, 10, 15);
        var data = new StudioData();
        var c = new Contractor { Name = "계약서 없는 곳" };
        data.Contractors.Add(c);
        data.Orders.Add(new WorkOrder { ContractorId = c.Id, Title = "작업", OrderDate = today, Amount = 1m });

        var alerts = AlertGenerator.Generate(data, today);
        var paperwork = Assert.NotNull(alerts.FirstOrDefault(a => a.Title == "외주 계약서 점검 필요"));
        Assert.Contains("용역계약서 미등록: 계약서 없는 곳", paperwork.Detail);
        Assert.True(alerts.Any(a => a.Title == "현금 잔고를 입력하세요"));
    }
}

public static class StorageTests
{
    private static string TempDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), "studioops-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    [Test]
    public static void Round_trip_keeps_everything_readable()
    {
        var original = ExampleData.Create(new DateOnly(2026, 10, 10));
        var json = JsonDataStore.Serialize(original);

        Assert.True(json.TrimStart().StartsWith("{\n  \"format\": \"StudioOps\"", StringComparison.Ordinal) ||
                    json.TrimStart().StartsWith("{\r\n  \"format\": \"StudioOps\"", StringComparison.Ordinal), "파일 맨 앞에 형식 표시");
        Assert.False(json.Contains("isEmpty", StringComparison.Ordinal));
        Assert.Contains("예시 스튜디오", json);          // 한글이 \uXXXX로 바뀌지 않음
        Assert.Contains("\"kind\": \"Individual\"", json); // enum은 문자열
        Assert.Contains("\"startDate\": \"2025-11-10\"", json);
        Assert.False(json.Contains("employeeCostMultiplier", StringComparison.Ordinal));

        var loaded = JsonDataStore.Deserialize(json);
        Assert.Equal(original.Employees.Count, loaded.Employees.Count);
        Assert.Equal(original.Orders.Count, loaded.Orders.Count);
        Assert.Equal(original.Settings.Holidays.Count, loaded.Settings.Holidays.Count);
        Assert.Equal(original.Settings.OperatingDays.Count, loaded.Settings.OperatingDays.Count); // 기본값과 합쳐지지 않음
        Assert.Equal(original.Orders[0].Payment!.IncomeTax, loaded.Orders[0].Payment!.IncomeTax);
        Assert.Equal(original.Contractors[2].WorkerStatusFlags.Count, loaded.Contractors[2].WorkerStatusFlags.Count);
    }

    [Test]
    public static void Save_backs_up_once_per_session_and_replaces_atomically()
    {
        var dir = TempDir();
        var path = Path.Combine(dir, "files", "내 스튜디오.studioops");
        var backupRoot = Path.Combine(dir, "appdata", "backups");
        var store = new JsonDataStore(path, backupRoot);
        Assert.False(store.Exists);
        Assert.Equal(0, store.Load().Employees.Count);

        var data = new StudioData();
        store.Save(data);                       // 파일 없음 → 백업 없음
        data.Employees.Add(TestData.Emp("A", "2026-01-01"));
        store.Save(data);                       // 첫 덮어쓰기 → 백업 1개
        store.Save(data);                       // 같은 세션 → 추가 백업 없음

        Assert.Equal(1, Directory.GetFiles(store.BackupDirectory, "*.studioops").Length);
        Assert.True(store.BackupDirectory.StartsWith(backupRoot, StringComparison.Ordinal), "백업은 파일 옆이 아니라 이 PC의 백업 폴더에");
        Assert.False(Directory.Exists(Path.Combine(dir, "files", "backups")));
        Assert.False(File.Exists(path + ".tmp"));
        Assert.Equal(1, new JsonDataStore(path, backupRoot).Load().Employees.Count);

        Assert.NotNull(store.BackupNow());
        Assert.Equal(2, Directory.GetFiles(store.BackupDirectory, "*.studioops").Length);
    }

    [Test]
    public static void Backups_keep_only_the_latest_twenty()
    {
        var dir = TempDir();
        var store = new JsonDataStore(Path.Combine(dir, "a.studioops"), Path.Combine(dir, "backups"));
        store.Save(new StudioData());
        for (var i = 0; i < JsonDataStore.MaxBackups + 5; i++)
        {
            store.BackupNow();
        }

        Assert.Equal(JsonDataStore.MaxBackups, Directory.GetFiles(store.BackupDirectory).Length);
    }

    [Test]
    public static void Same_file_name_in_different_folders_gets_separate_backup_folders()
    {
        var dir = TempDir();
        var a = new JsonDataStore(Path.Combine(dir, "x", "studio.studioops"), Path.Combine(dir, "backups"));
        var b = new JsonDataStore(Path.Combine(dir, "y", "studio.studioops"), Path.Combine(dir, "backups"));
        Assert.False(a.BackupDirectory == b.BackupDirectory);
        Assert.True(Path.GetFileName(a.BackupDirectory).StartsWith("studio-", StringComparison.Ordinal));
    }

    [Test]
    public static void Corrupt_or_future_files_are_rejected()
    {
        Assert.Throws<DataLoadException>(() => JsonDataStore.Deserialize("{ not json"));
        Assert.Throws<DataLoadException>(() => JsonDataStore.Deserialize("null"));
        var ex = Assert.Throws<DataLoadException>(() => JsonDataStore.Deserialize("{\"schemaVersion\": 99}"));
        Assert.Contains("새로운 버전", ex.Message);
    }

    [Test]
    public static void Missing_lists_are_filled_in()
    {
        var data = JsonDataStore.Deserialize("{\"schemaVersion\":1,\"employees\":null,\"contractors\":[{\"name\":\"x\",\"workerStatusFlags\":null}]}");
        Assert.Equal(0, data.Employees.Count);
        Assert.Equal(0, data.Contractors[0].WorkerStatusFlags.Count);
        Assert.True(data.Settings.Holidays.Count > 0);
    }

    [Test]
    public static void Unreadable_file_reports_reason_without_touching_it()
    {
        var dir = TempDir();
        var path = Path.Combine(dir, "studio.studioops");
        File.WriteAllText(path, "garbage");
        var store = new JsonDataStore(path, Path.Combine(dir, "backups"));
        var ex = Assert.Throws<DataLoadException>(() => store.Load());
        Assert.Contains("StudioOps", ex.Message);
        Assert.Equal("garbage", File.ReadAllText(path));
    }
}

public static class CsvTests
{
    [Test]
    public static void Escaping_and_formula_injection_guard()
    {
        Assert.Equal("'=SUM(A1)", CsvExporter.Text("=SUM(A1)"));
        Assert.Equal("'-1", CsvExporter.Text("-1"));
        Assert.Equal("보통 글자", CsvExporter.Text("보통 글자"));
        Assert.Equal("\"a,b\"", CsvExporter.Escape("a,b"));
        Assert.Equal("\"say \"\"hi\"\"\"", CsvExporter.Escape("say \"hi\""));
        Assert.Equal("1234.5", CsvExporter.Number(1234.5m));
    }

    [Test]
    public static void Monthly_payment_csv_has_header_and_rows()
    {
        var data = ExampleData.Create(new DateOnly(2026, 10, 10));
        var month = new YearMonth(2026, 9);
        var csv = CsvExporter.PaymentsForMonth(data, month);
        var lines = csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Contains("지급일,외주처", lines[0]);
        Assert.Equal(2, lines.Length);
        Assert.Contains("2026-09-25,최애니,개인,애니메이션", lines[1]);
        Assert.Contains("2400000,72000,7200,0,2320800", lines[1]);
    }
}
