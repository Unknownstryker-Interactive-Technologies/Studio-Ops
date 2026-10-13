using System.Collections;
using System.Globalization;
using System.Net;
using System.Reflection;
using System.Text.RegularExpressions;
using StudioOps.Core.Models;
using StudioOps.Core.Persistence;
using StudioOps.Core.Services;
using StudioOps.ViewModels;
using StudioOps.ViewModels.Infrastructure;

namespace StudioOps.Tests;

/// <summary>화면 언어: 한국어/영어 번역표, 영어 서식, 언어 바꾸기, 영어 화면에 한국어가 남지 않는지.</summary>
public static class LocalizationTests
{
    private static readonly DateOnly Today = VmTestHost.Today;

    private static readonly Regex Hangul = new("[가-힣ㄱ-ㆎ]", RegexOptions.CultureInvariant);

    /// <summary>영어로 바꿔 실행하고, 끝나면 늘 한국어로 되돌립니다(다른 테스트는 한국어 기준).</summary>
    private static void InEnglish(Action action)
    {
        L.Set(AppLanguage.English);
        try
        {
            action();
        }
        finally
        {
            L.Set(AppLanguage.Korean);
        }
    }

    // ── 번역표 ─────────────────────────────────────────────────────

    [Test]
    public static void Catalog_loads_without_conflicts_and_every_template_formats()
    {
        var catalog = L.EnglishCatalog;
        Assert.True(catalog.Count > 1500, $"번역표 {catalog.Count}개");
        Assert.Equal("", string.Join(" | ", L.CatalogConflicts));

        var placeholder = new Regex(@"\{(\d+)(?:[,:][^{}]*)?\}");
        var plural = new Regex(@"\{(\d+)\|[^{}|]*\|[^{}|]*\}");
        foreach (var (key, english) in catalog)
        {
            Assert.False(Hangul.IsMatch(english), $"영어 번역에 한국어: {key} → {english}");
            Assert.True(english.Trim().Length > 0, $"빈 번역: {key}");
            var keyIndexes = placeholder.Matches(key).Select(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)).ToHashSet();
            if (keyIndexes.Count == 0)
            {
                continue;
            }

            var used = placeholder.Matches(plural.Replace(english, "")).Select(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture))
                .Concat(plural.Matches(english).Select(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)))
                .ToHashSet();
            Assert.True(used.IsSubsetOf(keyIndexes), $"원문에 없는 자리 표시: {key} → {english}");

            var args = Enumerable.Range(0, keyIndexes.Max() + 1).Select(i => (object)(i + 2)).ToArray();
            try
            {
                string.Format(CultureInfo.InvariantCulture, L.ApplyPlurals(english, args), args);
            }
            catch (FormatException ex)
            {
                throw new AssertionException($"서식 오류: {key} → {english} ({ex.Message})");
            }
        }
    }

    [Test]
    public static void Every_text_in_code_and_xaml_has_an_english_translation()
    {
        var root = SourceRoot();
        var code = new Regex(@"\bL\.(?:T|F)\(\s*""((?:[^""\\\n]|\\.)*)""", RegexOptions.CultureInvariant);
        var xaml = new Regex(@"\{l:T\s+'((?:[^'\\]|\\.)*)'\s*\}", RegexOptions.CultureInvariant);
        var keys = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var file in Directory.EnumerateFiles(Path.Combine(root, "src"), "*.*", SearchOption.AllDirectories)
                     .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                                 && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)))
        {
            var text = File.ReadAllText(file);
            if (file.EndsWith(".cs", StringComparison.Ordinal))
            {
                foreach (Match m in code.Matches(text))
                {
                    keys.TryAdd(Regex.Unescape(m.Groups[1].Value), Path.GetFileName(file));
                }
            }
            else if (file.EndsWith(".xaml", StringComparison.Ordinal))
            {
                foreach (Match m in xaml.Matches(text))
                {
                    var value = Regex.Replace(WebUtility.HtmlDecode(m.Groups[1].Value), @"\\(.)", "$1");
                    keys.TryAdd(value, Path.GetFileName(file));
                }
            }
        }

        Assert.True(keys.Count > 1400, $"찾은 키 {keys.Count}개");
        var missing = keys.Where(k => !L.EnglishCatalog.ContainsKey(k.Key)).Select(k => $"{k.Value}: {k.Key}").ToList();
        Assert.Equal("", string.Join("\n", missing.Take(20)));
    }

    [Test]
    public static void Built_in_holidays_show_in_the_display_language_and_custom_ones_stay()
    {
        foreach (var name in DefaultHolidays.BuiltInNames)
        {
            Assert.True(L.EnglishCatalog.ContainsKey(name), name);
        }

        var chuseok = new Holiday { Date = new DateOnly(2026, 9, 25), Name = "추석", IsStatutory = true };
        var custom = new Holiday { Date = new DateOnly(2026, 8, 10), Name = "창립기념일" };
        var moved = new Holiday { Date = new DateOnly(2026, 9, 26), Name = "추석" }; // 날짜가 다르면 기본 목록이 아님
        Assert.Equal("추석", DefaultHolidays.DisplayName(chuseok));
        InEnglish(() =>
        {
            Assert.Equal("Chuseok", DefaultHolidays.DisplayName(chuseok));
            Assert.Equal("창립기념일", DefaultHolidays.DisplayName(custom));
            Assert.Equal("Chuseok holiday", DefaultHolidays.DisplayName(new Holiday { Date = new DateOnly(2026, 9, 24), Name = "추석 연휴" }));
            Assert.Equal("추석", DefaultHolidays.DisplayName(moved));
        });
    }

    [Test]
    public static void Lookup_falls_back_to_korean_and_strips_context()
    {
        Assert.Equal(AppLanguage.Korean, L.Current);
        Assert.Equal("저장", L.T("저장"));
        Assert.Equal("월", L.T("요일§월"));
        Assert.Equal("번역표에 없는 말", L.T("번역표에 없는 말"));
        Assert.Equal("직원 3명", L.F("직원 {0}명", 3));
        InEnglish(() =>
        {
            Assert.Equal("Save", L.T("저장"));
            Assert.Equal("Mon", L.T("요일§월"));
            Assert.Equal("Programming", L.T("분야§개발"));
            Assert.Equal("Development", L.T("단계§개발"));
            Assert.Equal("번역표에 없는 말", L.T("번역표에 없는 말"));
            Assert.Equal("없는 문장 7", L.F("없는 문장 {0}", 7));
        });
    }

    [Test]
    public static void Plural_tokens_pick_singular_only_for_one()
    {
        object[] One(object v) => new[] { v };
        Assert.Equal("1 day", string.Format(CultureInfo.InvariantCulture, L.ApplyPlurals("{0} {0|day|days}", One(1)), 1));
        Assert.Equal("2 days", string.Format(CultureInfo.InvariantCulture, L.ApplyPlurals("{0} {0|day|days}", One(2)), 2));
        Assert.Equal("0 days", string.Format(CultureInfo.InvariantCulture, L.ApplyPlurals("{0} {0|day|days}", One(0)), 0));
        Assert.Equal("day", L.ApplyPlurals("{0|day|days}", One(1.0m)));
        Assert.Equal("days", L.ApplyPlurals("{0|day|days}", One(1.5m)));
        Assert.Equal("day", L.ApplyPlurals("{0|day|days}", One(-1)));
        Assert.Equal("days", L.ApplyPlurals("{0|day|days}", One("1")));
        InEnglish(() =>
        {
            Assert.Equal("1 employee on staff", L.F("재직 인원 {0}명", 1));
            Assert.Equal("4 employees on staff", L.F("재직 인원 {0}명", 4));
        });
    }

    // ── 서식 ───────────────────────────────────────────────────────

    [Test]
    public static void English_formats_money_dates_and_counts()
    {
        Assert.Equal("1,234원", Fmt.Money(1234m));
        Assert.Equal("477만 원", Fmt.Man(4_770_000m));
        InEnglish(() =>
        {
            Assert.Equal("₩1,234", Fmt.Money(1234m));
            Assert.Equal("-₩5,000", Fmt.Money(-5000m));
            Assert.Equal("—", Fmt.Money(null));
            Assert.Equal("₩9,000", Fmt.Man(9_000m));
            Assert.Equal("₩90K", Fmt.Man(90_000m));
            Assert.Equal("₩4.77M", Fmt.Man(4_770_000m));
            Assert.Equal("₩1.52M", Fmt.Man(1_522_684m));
            Assert.Equal("₩51.7M", Fmt.Man(51_680_095m));
            Assert.Equal("₩185M", Fmt.Man(185_000_000m));
            Assert.Equal("₩1M", Fmt.Man(999_999m));
            Assert.Equal("₩1.2B", Fmt.Man(1_200_000_000m));
            Assert.Equal("-₩1.5M", Fmt.Man(-1_500_000m));
            Assert.Equal("1 month", Fmt.Months(1m));
            Assert.Equal("8.8 months", Fmt.Months(8.8m));
            Assert.Equal("No limit", Fmt.Months(null));
            Assert.Equal("1.5 FTE", Fmt.Fte(1.5m));
            Assert.Equal("Today", Fmt.DDay(Today, Today));
            Assert.Equal("in 1 day", Fmt.DDay(Today.AddDays(1), Today));
            Assert.Equal("in 6 days", Fmt.DDay(Today.AddDays(6), Today));
            Assert.Equal("3 days ago", Fmt.DDay(Today.AddDays(-3), Today));
            Assert.Equal("2026-10-10 (Sat)", Fmt.DateWithDay(Today));
            Assert.Equal("From the start ~ 2026-09-30", Fmt.Period(null, new DateOnly(2026, 9, 30)));
            Assert.Equal("Oct 2026", new YearMonth(2026, 10).ToDisplay());
            Assert.Equal("Oct", new YearMonth(2026, 10).ToShortDisplay());
        });
        Assert.Equal("2026년 10월", new YearMonth(2026, 10).ToDisplay());
        Assert.Equal("10월", new YearMonth(2026, 10).ToShortDisplay());
    }

    [Test]
    public static void Money_input_accepts_english_suffixes_in_both_languages()
    {
        foreach (var (text, expected) in new[]
                 {
                     ("500k", 500_000m), ("1.5M", 1_500_000m), ("2b", 2_000_000_000m), ("₩3,000,000", 3_000_000m),
                     ("3,000,000 KRW", 3_000_000m), ("120 won", 120m), ("350만", 3_500_000m), ("1억 2천만", 120_000_000m),
                 })
        {
            Assert.True(InputParser.TryParseMoney(text, out var value), text);
            Assert.Equal(expected, value);
        }

        Assert.True(InputParser.TryParseSignedMoney("-1.5M", out var negative));
        Assert.Equal(-1_500_000m, negative);
        Assert.False(InputParser.TryParseMoney("1.5X", out _));
        Assert.False(InputParser.TryParseMoney("M", out _));
    }

    [Test]
    public static void Option_lists_follow_the_language_and_keep_their_instances()
    {
        var korean = Options.ProjectStages;
        Assert.Equal("기획", korean[0].Label);
        InEnglish(() =>
        {
            Assert.Equal("Planning", Options.ProjectStages[0].Label);
            Assert.Equal("Full-time", Options.EmploymentTypes[0].Label);
            Assert.Equal("Company-wide (no project)", Pickers.CommonProject);
            Assert.Equal("Programming", Options.ContractorCategories.Single(o => o.Value == ContractorCategory.Programming).Label);
        });
        Assert.True(ReferenceEquals(korean, Options.ProjectStages)); // 같은 언어면 같은 목록(콤보박스 선택 유지)
    }

    [Test]
    public static void First_run_follows_the_windows_display_language()
    {
        Assert.Equal(AppLanguage.Korean, L.FromCulture(CultureInfo.GetCultureInfo("ko-KR")));
        Assert.Equal(AppLanguage.English, L.FromCulture(CultureInfo.GetCultureInfo("en-US")));
        Assert.Equal(AppLanguage.English, L.FromCulture(CultureInfo.GetCultureInfo("ja-JP")));
        Assert.Equal(AppLanguage.English, L.FromCode("en"));
        Assert.Equal(AppLanguage.Korean, L.FromCode(" KO "));
        Assert.Null(L.FromCode("fr"));
        Assert.Null(L.FromCode(null));
    }

    // ── 언어 바꾸기 ────────────────────────────────────────────────

    [Test]
    public static void Switching_language_rebuilds_the_screens_and_is_remembered_on_this_pc()
    {
        var (session, _, _) = VmTestHost.Create(ExampleData.Create(Today));
        var main = new MainViewModel(session);
        main.Navigate("settings");
        Assert.Equal("대시보드", main.NavItems[0].Title);
        Assert.True(main.IsKorean);
        Assert.Equal("한국어|English", string.Join("|", main.Settings.LanguageOptions.Select(o => o.Label)));
        var changed = 0;
        void OnChanged(object? s, EventArgs e) => changed++;
        L.LanguageChanged += OnChanged;
        try
        {
            main.Settings.SelectedLanguage = main.Settings.LanguageOptions.Single(o => o.Value == AppLanguage.English);
            Assert.Equal(AppLanguage.English, L.Current);
            Assert.Equal(1, changed);
            Assert.Equal(AppLanguage.English, new AppStateStore(session.Paths.StatePath).Language); // 이 PC의 app.json에 저장
            Assert.Contains("\"language\": \"en\"", File.ReadAllText(session.Paths.StatePath));
            session.Commit("check");
            session.Commit("check");
            Assert.False(File.ReadAllText(session.DataFilePath).Contains("\"language\"", StringComparison.Ordinal)); // 데이터 파일에는 안 씀

            var english = main.Recreate();
            Assert.Equal("settings", english.CurrentKey);
            Assert.True(english.CurrentPage is SettingsViewModel);
            Assert.Equal("Dashboard", english.NavItems[0].Title);
            Assert.Equal("Settings", english.Settings.Title);
            Assert.True(english.IsEnglish);
            Assert.Equal(AppLanguage.English, english.Settings.SelectedLanguage.Value);

            // 정리한 예전 화면 상태는 저장 알림을 더 받지 않음
            var before = main.StatusText;
            session.Commit("test");
            Assert.Equal(before, main.StatusText);
            Assert.Contains("test", english.StatusText);

            english.SetLanguageCommand.Execute("ko");
            Assert.Equal(AppLanguage.Korean, L.Current);
            Assert.Equal(AppLanguage.Korean, new AppStateStore(session.Paths.StatePath).Language);
            var korean = english.Recreate();
            Assert.Equal("대시보드", korean.NavItems[0].Title);
            english.SetLanguageCommand.Execute("xx"); // 모르는 코드는 무시
            Assert.Equal(AppLanguage.Korean, L.Current);
        }
        finally
        {
            L.LanguageChanged -= OnChanged;
            L.Set(AppLanguage.Korean);
        }
    }

    [Test]
    public static void Example_file_and_new_file_name_follow_the_language()
    {
        var paths = VmTestHost.NewPaths();
        var korean = paths.ExamplePath;
        Assert.Contains("예시 스튜디오.studioops", korean);
        Assert.Contains("내 스튜디오.studioops", paths.DefaultNewFilePath);
        InEnglish(() =>
        {
            Assert.Contains("Example Studio.studioops", paths.ExamplePath);
            Assert.Contains("My Studio.studioops", paths.DefaultNewFilePath);
            Assert.True(paths.IsExample(korean)); // 언어를 바꿔도 열려 있는 한국어 예시는 예시로 봄
            var data = ExampleData.Create(Today);
            Assert.Equal("Example Studio", data.Settings.CompanyName);
        });
        Assert.True(paths.IsExample(paths.ExamplePathFor(AppLanguage.English)));
        Assert.Equal("예시 스튜디오", ExampleData.Create(Today).Settings.CompanyName);
    }

    [Test]
    public static void English_example_has_the_same_records_as_the_korean_one()
    {
        var korean = ExampleData.Create(Today, AppLanguage.Korean);
        var english = ExampleData.Create(Today, AppLanguage.English);
        Assert.Equal(0, StudioDataValidator.Check(english, Today).Count);
        Assert.Equal(korean.Employees.Count, english.Employees.Count);
        Assert.Equal(string.Join(",", korean.Employees.Select(e => e.Id)), string.Join(",", english.Employees.Select(e => e.Id)));
        Assert.Equal(string.Join(",", korean.Tasks.Select(t => t.Id)), string.Join(",", english.Tasks.Select(t => t.Id)));
        Assert.Equal(korean.CapitalAllocations.Sum(a => a.Amount), english.CapitalAllocations.Sum(a => a.Amount));
        Assert.Equal(korean.GearAllocations.Count, english.GearAllocations.Count);
        Assert.Equal(korean.Orders.Sum(o => o.Amount), english.Orders.Sum(o => o.Amount));
        Assert.Equal(korean.Settings.Holidays.Count, english.Settings.Holidays.Count);

        var text = JsonDataStore.Serialize(english);
        var holidayNames = english.Settings.Holidays.Select(h => h.Name).ToHashSet();
        foreach (Match m in Regex.Matches(text, "\"((?:[^\"\\\\]|\\\\.)*)\""))
        {
            var value = m.Groups[1].Value;
            Assert.True(!Hangul.IsMatch(value) || holidayNames.Contains(value), $"영어 예시에 한국어: {value}");
        }
    }

    // ── 영어 화면에 한국어가 남지 않는지 ─────────────────────────────

    [Test]
    public static void English_screens_show_no_korean_text()
    {
        InEnglish(() =>
        {
            var data = ExampleData.Create(Today);
            var (session, dialogs, _) = VmTestHost.Create(data);
            var main = new MainViewModel(session);
            var problems = new List<string>();

            void Check(string where)
            {
                Walk(main, where, problems, new HashSet<object>(ReferenceEqualityComparer.Instance), 0);
            }

            foreach (var key in main.NavItems.Select(n => n.Key).ToList())
            {
                main.Navigate(key);
                Check(key);
            }

            var p = main.Projects;
            foreach (var section in new[] { "list", "people", "capital", "gear", "costs", "guide" })
            {
                main.Navigate("projects:" + section);
                Check("projects:" + section);
            }

            p.SelectedTab = ProjectsViewModel.TabProjects;
            foreach (var row in p.ProjectRows.ToList())
            {
                p.SelectedProject = row;
                foreach (var resource in new[] { 0, 1, 2, 3 })
                {
                    p.Resources.IsPeople = resource == 0;
                    p.Resources.IsCapital = resource == 1;
                    p.Resources.IsContractors = resource == 2;
                    p.Resources.IsGear = resource == 3;
                    Check($"project {row.Name} resource {resource}");
                }
            }

            p.SelectedTab = ProjectsViewModel.TabPeople;
            p.SelectedPerson = p.People.First();
            p.SelectedAssignment = p.PersonAssignments.FirstOrDefault();
            Check("people detail");
            p.SelectedTab = ProjectsViewModel.TabCapital;
            p.Capital.IsSourceList = true;
            p.Capital.SelectedSourceRow = p.Capital.SourceRows.First();
            Check("capital sources");
            p.Capital.IsAllocationList = true;
            p.Capital.SelectedAllocationRow = p.Capital.AllocationRows.First();
            Check("capital allocations");
            p.SelectedTab = ProjectsViewModel.TabGear;
            p.Gear.SelectedRow = p.Gear.Rows.First();
            Check("gear");
            p.SelectedTab = ProjectsViewModel.TabCosts;
            p.SelectedCost = p.CostRows.First();
            Check("costs");

            main.Navigate("org:tasks");
            main.Org.SelectedTask = main.Org.TaskRows.First();
            main.Org.EditTeamCommand.Execute(main.Org.Teams.First());
            Check("org tasks");

            main.Navigate("staff");
            main.Staff.SelectedEmployee = main.Staff.Employees.First();
            Check("staff");

            main.Navigate("contractors");
            main.Contractors.SelectedContractor = main.Contractors.Contractors.First();
            main.Navigate("contractors:orders");
            main.Contractors.SelectedOrder = main.Contractors.Orders.First();
            main.Navigate("contractors:payments");
            main.Contractors.SelectedMonth = main.Contractors.MonthOptions.First(m => m.Value == new YearMonth(2026, 9));
            Check("contractors");

            main.Navigate("hiring");
            main.Hiring.Role = "Animator";
            main.Hiring.SalaryText = "3.2M";
            main.Hiring.SelectedCategory = Options.OptionalCategories.First(o => o.Value == ContractorCategory.Animation);
            main.Hiring.BottleneckMonthsText = "3";
            main.Hiring.EvaluateCommand.Execute(null);
            Assert.True(main.Hiring.HasResult);
            Check("hiring");

            main.Navigate("finance");
            main.Finance.SelectedExpense = main.Finance.ExpenseRows.First();
            Check("finance");

            // 확인·안내 창의 글자
            main.Dashboard.CopyBriefingCommand.Execute(null);
            dialogs.ConfirmResult = false;
            main.Navigate("projects:list");
            main.Projects.SelectedProject = main.Projects.ProjectRows.First();
            main.Projects.DeleteProjectCommand.Execute(null);
            main.Navigate("staff");
            main.Staff.SelectedEmployee = main.Staff.Employees.First();
            main.Staff.DeleteCommand.Execute(null);
            foreach (var message in dialogs.Messages)
            {
                if (Hangul.IsMatch(message))
                {
                    problems.Add("dialog: " + message);
                }
            }

            var clipboard = Assert.NotNull(dialogs.Clipboard);
            Assert.Contains("# Indie game studio status (as of 2026-10-10)", clipboard);
            if (Hangul.IsMatch(clipboard))
            {
                problems.Add("briefing: " + string.Join(" / ", clipboard.Split('\n').Where(l => Hangul.IsMatch(l))));
            }

            Assert.Equal("", string.Join("\n", problems.Distinct().Take(30)));
        });
    }

    [Test]
    public static void English_core_outputs_have_no_korean()
    {
        InEnglish(() =>
        {
            var data = ExampleData.Create(Today);
            var lines = new List<string>();
            lines.AddRange(AlertGenerator.Generate(data, Today).Select(a => a.Title + " " + a.Detail));
            lines.AddRange(ComplianceScheduler.Generate(data, Today, 365).Select(d => d.Title + " " + d.Detail));
            lines.Add(StatusReport.Build(data, Today));
            lines.Add(CsvExporter.PaymentsForMonth(data, new YearMonth(2026, 9)));
            lines.AddRange(CostGuide.Entries.Select(e => string.Join(" ", e.Title, e.Group, e.What, e.Examples, e.Reference)));
            lines.AddRange(CostGuide.Sources.Select(s => s.Title));
            lines.AddRange(WorkerStatusAssessor.Indicators.Select(i => i.Text));
            lines.Add(HeadcountCalculator.Calculate(data.Employees, Today, OperatingCalendar.From(data.Settings), data.Settings.FoundedDate).Explanation);
            var hiring = HiringGateEvaluator.Evaluate(data, new HiringInput("Animator", 3_000_000m, ContractorCategory.Animation, 3, true), Today);
            lines.AddRange(hiring.Gates.Select(g => g.Title + " " + g.Detail));
            lines.AddRange(hiring.Notes);
            var error = Assert.Throws<DataLoadException>(() => JsonDataStore.Deserialize("""{ "format": "StudioOps", "schemaVersion": 99 }"""));
            lines.Add(error.Message);
            Assert.Contains("newer version", error.Message);

            var korean = lines.Where(l => Hangul.IsMatch(l)).ToList();
            Assert.Equal("", string.Join("\n", korean.Take(10)));
            Assert.Contains("Payment date,Contractor,Type,Field,Work", lines.Single(l => l.Contains("Payment date", StringComparison.Ordinal)));
        });
    }

    /// <summary>화면 상태(ViewModel)의 공개 글자 속성을 모두 훑어 한국어가 남았는지 봅니다. 사용자 데이터(Core 모델)와 언어 이름은 뺍니다.</summary>
    private static void Walk(object? value, string where, List<string> problems, HashSet<object> seen, int depth)
    {
        if (value is null || depth > 6)
        {
            return;
        }

        if (value is string text)
        {
            if (Hangul.IsMatch(text) && text is not ("한국어"))
            {
                problems.Add($"{where}: {text}");
            }

            return;
        }

        var type = value.GetType();
        if (type.IsPrimitive || type.IsEnum || value is decimal or DateOnly or DateTime or Guid || value is System.Windows.Input.ICommand)
        {
            return;
        }

        if (!seen.Add(value))
        {
            return;
        }

        if (value is IEnumerable items)
        {
            var i = 0;
            foreach (var item in items)
            {
                if (i++ > 300)
                {
                    break;
                }

                Walk(item, $"{where}[]", problems, seen, depth + 1);
            }

            return;
        }

        var ns = type.Namespace ?? "";
        var isOption = type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Option<>);
        if (!ns.StartsWith("StudioOps.ViewModels", StringComparison.Ordinal) && !isOption
            && !(ns.StartsWith("StudioOps.Core.Services", StringComparison.Ordinal) && type.Name.EndsWith("Entry", StringComparison.Ordinal)))
        {
            return; // 사용자 데이터(직원·프로젝트 이름 등)는 번역 대상이 아님
        }

        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (property.GetIndexParameters().Length > 0 || property.Name is "LanguageOptions" or "SelectedLanguage" or "Model")
            {
                continue;
            }

            object? child;
            try
            {
                child = property.GetValue(value);
            }
            catch (TargetInvocationException ex)
            {
                problems.Add($"{where}.{property.Name}: 예외 {ex.InnerException?.Message}");
                continue;
            }

            Walk(child, $"{where}.{type.Name}.{property.Name}", problems, seen, depth + 1);
        }
    }

    /// <summary>저장소 맨 위 폴더(StudioOps.sln이 있는 곳).</summary>
    private static string SourceRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "StudioOps.sln")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("StudioOps.sln을 찾지 못했습니다.");
    }
}
