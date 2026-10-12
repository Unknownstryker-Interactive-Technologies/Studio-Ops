using StudioOps.Core.Models;
using StudioOps.Core.Persistence;
using StudioOps.Core.Services;
using StudioOps.ViewModels;
using StudioOps.ViewModels.Infrastructure;

namespace StudioOps.Tests;

/// <summary>데이터를 파일 하나로 열고·저장하고·공유하는 흐름.</summary>
public static class FileFormatTests
{
    [Test]
    public static void Foreign_or_empty_json_is_not_opened()
    {
        Assert.Contains("StudioOps", Assert.Throws<DataLoadException>(() => JsonDataStore.Deserialize("{}")).Message);
        Assert.Contains("StudioOps", Assert.Throws<DataLoadException>(() => JsonDataStore.Deserialize("""{"name":"package","version":"1.0.0"}""")).Message);
        Assert.Contains("다른 프로그램", Assert.Throws<DataLoadException>(() => JsonDataStore.Deserialize("""{"format":"Other","employees":[]}""")).Message);
        Assert.Throws<DataLoadException>(() => JsonDataStore.Deserialize("[1,2,3]"));
        Assert.Throws<DataLoadException>(() => JsonDataStore.Deserialize("\"text\""));
    }

    [Test]
    public static void Version_one_file_without_format_marker_still_opens()
    {
        var data = JsonDataStore.Deserialize("""{"schemaVersion":1,"settings":{"companyName":"옛 파일"},"employees":[]}""");
        Assert.Equal("옛 파일", data.Settings.CompanyName);
        Assert.Equal(StudioData.FormatName, data.Format);
    }

    [Test]
    public static void File_with_bom_is_read()
    {
        var dir = Path.Combine(Path.GetTempPath(), "studioops-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "bom.studioops");
        File.WriteAllText(path, """{"format":"StudioOps","settings":{"companyName":"BOM"}}""", new System.Text.UTF8Encoding(true));
        Assert.Equal("BOM", JsonDataStore.ReadFile(path).Settings.CompanyName);
    }

    [Test]
    public static void New_file_has_no_example_values()
    {
        var data = new StudioData();
        Assert.Equal("", data.Settings.CompanyName);
        Assert.True(data.IsEmpty);
        Assert.Null(data.Settings.FoundedDate);
        Assert.True(data.Settings.Holidays.Count > 0, "공휴일·요율은 계산에 필요한 기준값이라 남김");

        var (session, _, _) = VmTestHost.Create();
        var finance = new FinanceViewModel(session);
        Assert.Equal("", finance.NewRevenueSource);
        var hiring = new HiringViewModel(session);
        Assert.Equal("", hiring.Role);
        Assert.Equal("", hiring.SalaryText);
    }
}

public static class ExternalChangeTests
{
    private static (JsonDataStore Store, string Path) NewStore()
    {
        var dir = Path.Combine(Path.GetTempPath(), "studioops-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "shared.studioops");
        return (new JsonDataStore(path, Path.Combine(dir, "backups")), path);
    }

    [Test]
    public static void Detects_content_changes_but_not_timestamp_only_changes()
    {
        var (store, path) = NewStore();
        Assert.Equal(ExternalChange.None, store.CheckExternalChange()); // 아직 디스크에 없음
        store.Save(new StudioData());
        Assert.Equal(ExternalChange.None, store.CheckExternalChange());

        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(5)); // 동기화 프로그램이 시간만 바꿈
        Assert.Equal(ExternalChange.None, store.CheckExternalChange());

        var other = new StudioData();
        other.Settings.CompanyName = "다른 PC에서 고침";
        File.WriteAllText(path, JsonDataStore.Serialize(other));
        Assert.Equal(ExternalChange.Modified, store.CheckExternalChange(out var hash));
        Assert.NotNull(hash);

        store.Load();
        Assert.Equal(ExternalChange.None, store.CheckExternalChange());

        File.Delete(path);
        Assert.Equal(ExternalChange.Missing, store.CheckExternalChange());
    }

    [Test]
    public static void Commit_after_external_change_can_overwrite_and_keeps_their_version()
    {
        var (session, dialogs, path) = VmTestHost.Create();
        session.Commit("처음");
        WriteOtherVersion(path, "다른 PC");

        dialogs.ConfirmResult = true; // [예] 내 화면 내용으로 저장
        session.Data.Settings.CompanyName = "내 PC";
        Assert.True(session.Commit("회사 이름"));

        Assert.Equal("내 PC", JsonDataStore.ReadFile(path).Settings.CompanyName);
        var backups = Directory.GetFiles(session.BackupDirectory).Select(JsonDataStore.ReadFile).ToList();
        Assert.True(backups.Any(b => b.Settings.CompanyName == "다른 PC"), "다른 곳에서 바뀐 내용은 백업에 남음");
    }

    [Test]
    public static void Commit_after_external_change_can_reload_and_keeps_my_version()
    {
        var (session, dialogs, path) = VmTestHost.Create();
        var main = new MainViewModel(session);
        session.Commit("처음");
        WriteOtherVersion(path, "다른 PC");

        dialogs.ConfirmResult = false; // [아니요] 다시 불러오기
        session.Data.Settings.CompanyName = "내 PC";
        Assert.False(session.Commit("회사 이름"));

        Assert.Equal("다른 PC", session.Settings.CompanyName);
        Assert.Equal("다른 PC", JsonDataStore.ReadFile(path).Settings.CompanyName);
        Assert.Equal("다른 PC", main.CompanyName);
        var backups = Directory.GetFiles(session.BackupDirectory).Select(JsonDataStore.ReadFile).ToList();
        Assert.True(backups.Any(b => b.Settings.CompanyName == "내 PC"), "방금 바꾼 내용은 백업에 남음");

        // 이후 저장은 묻지 않고 그대로 됨
        var asked = dialogs.Messages.Count;
        session.Data.Settings.PayDay = 10;
        Assert.True(session.Commit("급여일"));
        Assert.Equal(asked, dialogs.Messages.Count);
    }

    [Test]
    public static void Returning_to_window_asks_once_per_external_version()
    {
        var (session, dialogs, path) = VmTestHost.Create();
        session.Commit("처음");
        WriteOtherVersion(path, "버전 2");

        dialogs.ConfirmResult = false;
        session.CheckExternalChanges();
        session.CheckExternalChanges(); // 같은 변경은 다시 묻지 않음
        Assert.Equal(1, dialogs.Messages.Count(m => m.StartsWith("confirm:", StringComparison.Ordinal)));
        Assert.Equal("", session.Settings.CompanyName);

        WriteOtherVersion(path, "버전 3"); // 새 변경은 다시 물음
        dialogs.ConfirmResult = true;
        session.CheckExternalChanges();
        Assert.Equal(2, dialogs.Messages.Count(m => m.StartsWith("confirm:", StringComparison.Ordinal)));
        Assert.Equal("버전 3", session.Settings.CompanyName);
    }

    [Test]
    public static void Missing_file_is_recreated_or_saved_elsewhere()
    {
        var (session, dialogs, path) = VmTestHost.Create();
        session.Commit("처음");
        File.Delete(path);

        dialogs.ConfirmResult = true; // 같은 위치에 다시 만들기
        Assert.True(session.Commit("다시"));
        Assert.True(File.Exists(path));

        File.Delete(path);
        dialogs.ConfirmResult = false; // 다른 위치 고르기
        var elsewhere = Path.Combine(Path.GetDirectoryName(path)!, "옮긴 파일.studioops");
        dialogs.SavePath = elsewhere;
        Assert.True(session.Commit("옮김"));
        Assert.True(File.Exists(elsewhere));
        Assert.True(StudioFile.SamePath(elsewhere, session.DataFilePath));
        Assert.True(StudioFile.SamePath(elsewhere, session.AppState!.LastFile));
    }

    [Test]
    public static void Failed_save_is_reported_and_asked_before_switching_files()
    {
        var (session, dialogs, path) = VmTestHost.Create();
        var main = new MainViewModel(session);
        Directory.CreateDirectory(path); // 같은 이름의 폴더가 있어 파일을 쓸 수 없음
        dialogs.ConfirmResult = true;

        Assert.False(session.Commit("저장 시도"));
        Assert.True(session.HasUnsavedChanges);
        Assert.True(main.SaveFailed);
        Assert.Contains("저장하지 못했습니다", main.StatusText);

        var other = Path.Combine(Path.GetDirectoryName(path)!, "other.studioops");
        JsonDataStore.WriteCopy(other, new StudioData());
        dialogs.ConfirmResult = false; // 저장 못 한 내용을 버리지 않음
        Assert.False(session.OpenFile(other));
        Assert.True(dialogs.Messages.Last().Contains("저장하지 못했습니다", StringComparison.Ordinal));
    }

    private static void WriteOtherVersion(string path, string company)
    {
        var other = new StudioData();
        other.Settings.CompanyName = company;
        File.WriteAllText(path, JsonDataStore.Serialize(other));
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddSeconds(Random.Shared.Next(5, 500)));
    }
}

public static class SessionFileTests
{
    [Test]
    public static void Open_switches_file_refreshes_pages_and_remembers_it()
    {
        var (session, dialogs, path) = VmTestHost.Create();
        var main = new MainViewModel(session);
        session.Commit("처음");
        session.AppState!.RememberOpened(path); // 앱을 켤 때 하는 일
        main.Navigate("staff");

        var other = Path.Combine(Path.GetDirectoryName(path)!, "받은 파일.studioops");
        JsonDataStore.WriteCopy(other, ExampleData.Create(VmTestHost.Today));
        dialogs.OpenPath = other;
        main.Files.OpenFileCommand.Execute(null);

        Assert.True(StudioFile.SamePath(other, session.DataFilePath));
        Assert.Equal(3, main.Staff.Employees.Count);
        Assert.Equal("받은 파일 - StudioOps", main.WindowTitle);
        Assert.Equal("받은 파일.studioops", main.FileName);
        Assert.True(StudioFile.SamePath(other, session.RecentFiles[0]));
        Assert.True(StudioFile.SamePath(path, session.RecentFiles[1]));

        // 저장은 이제 새 파일로
        main.Staff.NewCommand.Execute(null);
        main.Staff.Editor.Name = "새 사람";
        main.Staff.Editor.SalaryText = "300만";
        main.Staff.SaveCommand.Execute(null);
        Assert.Equal(4, JsonDataStore.ReadFile(other).Employees.Count);
        Assert.Equal(0, JsonDataStore.ReadFile(path).Employees.Count);
    }

    [Test]
    public static void Bad_file_is_not_opened_and_current_file_stays()
    {
        var (session, dialogs, path) = VmTestHost.Create();
        session.Data.Settings.CompanyName = "지금 파일";
        session.Commit("처음");

        var bad = Path.Combine(Path.GetDirectoryName(path)!, "package.json");
        File.WriteAllText(bad, """{"name":"web","dependencies":{}}""");
        Assert.False(session.OpenFile(bad));
        Assert.True(StudioFile.SamePath(path, session.DataFilePath));
        Assert.Equal("지금 파일", session.Settings.CompanyName);
        Assert.Equal("""{"name":"web","dependencies":{}}""", File.ReadAllText(bad)); // 다른 프로그램 파일은 건드리지 않음
        Assert.True(dialogs.Messages.Last().StartsWith("error:", StringComparison.Ordinal));

        Assert.False(session.OpenFile(Path.Combine(Path.GetDirectoryName(path)!, "없는 파일.studioops")));
    }

    [Test]
    public static void Save_as_moves_to_new_file_and_save_copy_does_not()
    {
        var (session, dialogs, path) = VmTestHost.Create(ExampleData.Create(VmTestHost.Today));
        var main = new MainViewModel(session);
        session.Commit("처음");
        var dir = Path.GetDirectoryName(path)!;

        var copy = Path.Combine(dir, "공유용.studioops");
        dialogs.SavePath = copy;
        main.Files.SaveCopyCommand.Execute(null);
        Assert.True(File.Exists(copy));
        Assert.True(StudioFile.SamePath(path, session.DataFilePath), "사본 저장 뒤에도 원래 파일을 계속 씀");
        Assert.Equal(3, JsonDataStore.ReadFile(copy).Employees.Count);
        Assert.Contains("공유용", dialogs.Messages.Last());

        var moved = Path.Combine(dir, "새 이름.studioops");
        dialogs.SavePath = moved;
        main.SaveAsCommand.Execute(null);
        Assert.True(StudioFile.SamePath(moved, session.DataFilePath));
        Assert.Equal("새 이름 - StudioOps", main.WindowTitle);
        session.Data.Settings.CompanyName = "이름 바꾼 뒤";
        session.Commit("저장");
        Assert.Equal("이름 바꾼 뒤", JsonDataStore.ReadFile(moved).Settings.CompanyName);
        Assert.False(JsonDataStore.ReadFile(path).Settings.CompanyName == "이름 바꾼 뒤");
    }

    [Test]
    public static void New_file_starts_empty_and_old_file_stays()
    {
        var (session, dialogs, path) = VmTestHost.Create(ExampleData.Create(VmTestHost.Today));
        var main = new MainViewModel(session);
        session.Commit("처음");

        var fresh = Path.Combine(Path.GetDirectoryName(path)!, "두 번째 회사.studioops");
        dialogs.SavePath = fresh;
        main.NewFileCommand.Execute(null);

        Assert.True(StudioFile.SamePath(fresh, session.DataFilePath));
        Assert.True(session.Data.IsEmpty);
        Assert.Equal("", session.Settings.CompanyName);
        Assert.True(File.Exists(fresh));
        Assert.Equal(3, JsonDataStore.ReadFile(path).Employees.Count);
        Assert.Equal(0, main.Staff.Employees.Count);
    }

    [Test]
    public static void Recent_files_page_lists_and_forgets()
    {
        var (session, dialogs, path) = VmTestHost.Create();
        session.Commit("처음");
        session.AppState!.RememberOpened(path);
        var gone = Path.Combine(Path.GetDirectoryName(path)!, "지운 파일.studioops");
        session.AppState.RememberOpened(gone);
        session.AppState.RememberOpened(path);

        var vm = new FileViewModel(session);
        vm.Refresh();
        Assert.Equal(2, vm.RecentFiles.Count);
        Assert.True(vm.RecentFiles[0].IsCurrent);
        Assert.False(vm.OpenRecentCommand.CanExecute(vm.RecentFiles[0]));
        Assert.False(vm.RecentFiles[1].Exists);
        Assert.Equal("찾을 수 없음", vm.RecentFiles[1].StateText);

        vm.ForgetRecentCommand.Execute(vm.RecentFiles[1]);
        Assert.Equal(1, vm.RecentFiles.Count);
        Assert.Equal(1, new AppStateStore(session.Paths.StatePath).RecentFiles.Count); // 디스크에도 반영
    }

    [Test]
    public static void Dialogs_start_in_sensible_folders()
    {
        var (session, dialogs, path) = VmTestHost.Create();
        session.Commit("처음");
        var vm = new FileViewModel(session);

        vm.SaveAsCommand.Execute(null);
        Assert.Equal(Path.GetDirectoryName(path), dialogs.LastInitialDirectory);
        Assert.Equal(Path.GetFileName(path), dialogs.LastDefaultFileName);

        vm.SaveCopyCommand.Execute(null);
        Assert.Contains("사본 20261010", dialogs.LastDefaultFileName);

        vm.RestoreBackupCommand.Execute(null);
        Assert.Equal(session.BackupDirectory, dialogs.LastInitialDirectory);
    }
}

public static class ExampleFileTests
{
    [Test]
    public static void Example_opens_as_separate_file_and_is_not_remembered()
    {
        var (session, dialogs, path) = VmTestHost.Create();
        var main = new MainViewModel(session);
        session.Data.Settings.CompanyName = "내 회사";
        session.Commit("처음");
        session.AppState!.RememberOpened(path);

        main.Guide.OpenExampleCommand.Execute(null);
        Assert.True(session.IsExampleFile);
        Assert.True(main.IsExample);
        Assert.Equal("예시 파일 - StudioOps", main.WindowTitle);
        Assert.Equal(3, session.Data.Employees.Count);
        Assert.True(StudioFile.SamePath(path, session.RecentFiles[0]), "예시는 최근 목록에 넣지 않음");
        Assert.Equal("내 회사", JsonDataStore.ReadFile(path).Settings.CompanyName); // 내 파일은 그대로

        // 예시에서 바꾼 내용은 예시 파일에만
        session.Data.Settings.CompanyName = "예시에서 고침";
        session.Commit("예시 수정");
        Assert.Equal("내 회사", JsonDataStore.ReadFile(path).Settings.CompanyName);
        Assert.False(Directory.Exists(session.BackupDirectory) && Directory.GetFiles(session.BackupDirectory).Length > 0,
            "예시 파일은 백업을 남기지 않음");

        main.OpenMyFileCommand.Execute(null);
        Assert.False(session.IsExampleFile);
        Assert.True(StudioFile.SamePath(path, session.DataFilePath));
        Assert.Equal("내 회사", main.CompanyName);
    }

    [Test]
    public static void Example_is_rebuilt_each_time()
    {
        var (session, _, _) = VmTestHost.Create();
        session.Commit("처음");
        session.OpenExample();
        session.Data.Employees.Clear();
        session.Commit("예시 비움");

        session.OpenExample();
        Assert.Equal(3, session.Data.Employees.Count);
    }

    [Test]
    public static void Example_dates_move_with_today()
    {
        var base0 = ExampleData.Create(ExampleData.BaseDate);
        var later = ExampleData.Create(new DateOnly(2027, 3, 25));
        var days = new DateOnly(2027, 3, 25).DayNumber - ExampleData.BaseDate.DayNumber;

        Assert.Equal(base0.CashSnapshots[0].Date.AddDays(days), later.CashSnapshots[0].Date);
        Assert.Equal(base0.Orders[^1].DueDate!.Value.AddDays(days), later.Orders[^1].DueDate!.Value);
        Assert.Equal(base0.Settings.FoundedDate!.Value.AddDays(days), later.Settings.FoundedDate!.Value);
        var lastRevenue = later.Revenues.Max(r => r.Period);
        Assert.Equal(new YearMonth(2027, 2), lastRevenue); // 지난달까지 매출
        Assert.Equal(base0.Settings.Holidays.Count, later.Settings.Holidays.Count);
        Assert.Equal(0, StudioDataValidator.Check(later, new DateOnly(2027, 3, 25)).Count);

        // 예시를 연 날 기준으로 '현금 기록이 오래됨' 같은 알림이 생기지 않음
        Assert.False(AlertGenerator.Generate(later, new DateOnly(2027, 3, 25)).Any(a => a.Title.Contains("오래", StringComparison.Ordinal)));
    }

    [Test]
    public static void Example_template_matches_its_base_date()
    {
        var data = JsonDataStore.Deserialize(ExampleData.LoadTemplateJson());
        Assert.Equal("예시 스튜디오", data.Settings.CompanyName);
        Assert.Equal(ExampleData.BaseDate.AddDays(-3), data.CashSnapshots.Single().Date);
        Assert.True(ExampleData.LoadTemplateJson().TrimStart().StartsWith("{", StringComparison.Ordinal));
    }
}

public static class StartupTests
{
    private static (AppPaths Paths, AppState State, HashSet<string> Files) Setup()
    {
        var paths = VmTestHost.NewPaths();
        return (paths, new AppState(), new HashSet<string>(StringComparer.OrdinalIgnoreCase));
    }

    [Test]
    public static void First_run_creates_default_file()
    {
        var (paths, state, files) = Setup();
        var plan = StartupPlanner.Decide(paths, state, null, null, files.Contains);
        Assert.Equal(StartupAction.Create, plan.Action);
        Assert.True(StudioFile.SamePath(paths.DefaultNewFilePath, plan.Path));
        Assert.Contains(StudioFile.Extension, plan.Path);
        Assert.True(plan.Remember);
        Assert.Null(plan.MissingFile);
    }

    [Test]
    public static void Last_file_reopens_and_missing_last_file_falls_back()
    {
        var (paths, state, files) = Setup();
        var a = Path.Combine(paths.DocumentsFolder, "a.studioops");
        var b = Path.Combine(paths.DocumentsFolder, "b.studioops");
        state.LastFile = a;
        state.RecentFiles = new List<string> { a, b };
        files.Add(a);
        files.Add(b);
        Assert.True(StudioFile.SamePath(a, StartupPlanner.Decide(paths, state, null, null, files.Contains).Path));

        files.Remove(a); // USB를 빼 둠
        var plan = StartupPlanner.Decide(paths, state, null, null, files.Contains);
        Assert.Equal(StartupAction.Open, plan.Action);
        Assert.True(StudioFile.SamePath(b, plan.Path));
        Assert.True(StudioFile.SamePath(a, plan.MissingFile));
    }

    [Test]
    public static void Example_is_never_reopened_at_start()
    {
        var (paths, state, files) = Setup();
        state.LastFile = paths.ExamplePath;
        files.Add(paths.ExamplePath);
        var plan = StartupPlanner.Decide(paths, state, null, null, files.Contains);
        Assert.Equal(StartupAction.Create, plan.Action);
        Assert.Null(plan.MissingFile);
    }

    [Test]
    public static void File_argument_wins_and_override_is_not_remembered()
    {
        var (paths, state, files) = Setup();
        var arg = Path.Combine(paths.DocumentsFolder, "더블클릭.studioops");
        files.Add(arg);
        state.LastFile = Path.Combine(paths.DocumentsFolder, "last.studioops");
        files.Add(state.LastFile);
        Assert.True(StudioFile.SamePath(arg, StartupPlanner.Decide(paths, state, null, arg, files.Contains).Path));

        var dev = Path.Combine(paths.DocumentsFolder, "dev.studioops");
        var plan = StartupPlanner.Decide(paths, state, dev, arg, files.Contains);
        Assert.Equal(StartupAction.Create, plan.Action);
        Assert.False(plan.Remember);
    }

    [Test]
    public static void Version_one_data_is_offered_once()
    {
        var (paths, state, files) = Setup();
        files.Add(paths.LegacyDataPath);
        var plan = StartupPlanner.Decide(paths, state, null, null, files.Contains);
        Assert.Equal(StartupAction.AskLegacy, plan.Action);
        Assert.Equal(paths.LegacyDataPath, plan.LegacyPath);

        // 한 번 새 파일을 만든 뒤에는 묻지 않음
        files.Add(paths.DefaultNewFilePath);
        Assert.Equal(StartupAction.Open, StartupPlanner.Decide(paths, state, null, null, files.Contains).Action);
    }

    [Test]
    public static void App_state_keeps_recent_order_limit_and_survives_corruption()
    {
        var paths = VmTestHost.NewPaths();
        var store = new AppStateStore(paths.StatePath);
        for (var i = 0; i < AppStateStore.MaxRecent + 3; i++)
        {
            store.RememberOpened(Path.Combine(paths.DocumentsFolder, $"f{i}.studioops"));
        }

        store.RememberOpened(Path.Combine(paths.DocumentsFolder, "F3.STUDIOOPS")); // 같은 파일(대소문자만 다름)은 맨 위로
        var reread = new AppStateStore(paths.StatePath);
        Assert.Equal(AppStateStore.MaxRecent, reread.RecentFiles.Count);
        Assert.True(reread.RecentFiles[0].EndsWith("F3.STUDIOOPS", StringComparison.Ordinal));
        Assert.Equal(1, reread.RecentFiles.Count(p => p.EndsWith("f3.studioops", StringComparison.OrdinalIgnoreCase)));

        File.WriteAllText(paths.StatePath, "{ 깨진 파일");
        var broken = new AppStateStore(paths.StatePath);
        Assert.Equal(0, broken.RecentFiles.Count);
        Assert.Null(broken.LastFile);
    }

    [Test]
    public static void Unique_path_and_safe_names()
    {
        var taken = new HashSet<string> { "/x/내 스튜디오.studioops", "/x/내 스튜디오 (2).studioops" };
        Assert.Equal("/x/내 스튜디오 (3).studioops", StudioFile.UniquePath("/x/내 스튜디오.studioops", taken.Contains));
        Assert.Equal("a_b_c", StudioFile.SafeName("a:b?c"));
        Assert.Equal("studio", StudioFile.SafeName("  ..  "));
    }
}
