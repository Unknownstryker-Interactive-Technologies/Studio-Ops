using StudioOps.Core.Models;
using StudioOps.Core.Persistence;
using StudioOps.Core.Services;
using StudioOps.ViewModels;

namespace StudioOps.Tests;

/// <summary>독립 검토에서 찾은 데이터 손실 경로가 다시 생기지 않는지 확인합니다.</summary>
public static class FileSafetyTests
{
    private static void WriteOther(string path, Action<StudioData> change)
    {
        var other = JsonDataStore.ReadFile(path);
        change(other);
        File.WriteAllText(path, JsonDataStore.Serialize(other));
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddSeconds(Random.Shared.Next(5, 500)));
    }

    /// <summary>백업 폴더 자리에 같은 이름의 파일을 두어 백업이 실패하게 합니다.</summary>
    private static void BreakBackups(string backupDirectory)
    {
        if (Directory.Exists(backupDirectory))
        {
            Directory.Delete(backupDirectory, recursive: true);
        }

        Directory.CreateDirectory(Path.GetDirectoryName(backupDirectory)!);
        File.WriteAllText(backupDirectory, "not a folder");
    }

    [Test]
    public static void Overwrite_is_asked_again_when_their_version_cannot_be_backed_up()
    {
        var (session, dialogs, path) = VmTestHost.Create();
        session.Commit("처음");
        WriteOther(path, d => d.Settings.CompanyName = "다른 PC");
        BreakBackups(session.BackupDirectory);

        dialogs.ConfirmAnswers.Enqueue(true);  // 내 화면으로 저장
        dialogs.ConfirmAnswers.Enqueue(false); // 백업 없이 덮어쓰지는 않음
        session.Data.Settings.CompanyName = "내 PC";
        Assert.False(session.Commit("회사 이름"));

        Assert.Equal("다른 PC", JsonDataStore.ReadFile(path).Settings.CompanyName);
        Assert.Equal("내 PC", session.Settings.CompanyName);
        Assert.True(session.HasUnsavedChanges);
    }

    [Test]
    public static void Reload_is_asked_again_when_my_version_cannot_be_backed_up()
    {
        var (session, dialogs, path) = VmTestHost.Create();
        session.Commit("처음");
        WriteOther(path, d => d.Settings.CompanyName = "다른 PC");
        BreakBackups(session.BackupDirectory);

        dialogs.ConfirmAnswers.Enqueue(false); // 다시 불러오기
        dialogs.ConfirmAnswers.Enqueue(false); // 백업 없이 내 변경을 버리지는 않음
        session.Data.Settings.CompanyName = "내 PC";
        Assert.False(session.Commit("회사 이름"));

        Assert.Equal("내 PC", session.Settings.CompanyName);
        Assert.Equal("다른 PC", JsonDataStore.ReadFile(path).Settings.CompanyName);
        Assert.True(session.HasUnsavedChanges);
    }

    [Test]
    public static void Failed_automatic_backup_does_not_block_saving()
    {
        var (session, _, path) = VmTestHost.Create();
        session.Commit("처음");
        var session2 = new ViewModels.Infrastructure.StudioSession(
            session.Paths, session.Paths.CreateStore(path), JsonDataStore.ReadFile(path), new FakeDialogs(), session.AppState, () => VmTestHost.Today);
        BreakBackups(session2.BackupDirectory);

        session2.Data.Settings.CompanyName = "백업 없이도 저장";
        Assert.True(session2.Commit("저장"));
        Assert.Equal("백업 없이도 저장", JsonDataStore.ReadFile(path).Settings.CompanyName);
    }

    [Test]
    public static void Backup_files_are_never_opened_as_working_files()
    {
        var (session, dialogs, path) = VmTestHost.Create();
        session.Data.Settings.CompanyName = "지금";
        session.Commit("처음");
        session.Data.Settings.CompanyName = "지금 2";
        session.Commit("둘째"); // 첫 덮어쓰기 → 백업 생김
        var backup = Directory.GetFiles(session.BackupDirectory).Single();

        dialogs.ConfirmResult = false;
        Assert.False(session.OpenFile(backup));
        Assert.True(StudioFile.SamePath(path, session.DataFilePath));

        dialogs.ConfirmResult = true; // 대신 지금 파일에 되살리기
        Assert.True(session.OpenFile(backup));
        Assert.True(StudioFile.SamePath(path, session.DataFilePath));
        Assert.Equal("지금", session.Settings.CompanyName);
        Assert.False(session.RecentFiles.Any(p => StudioFile.SamePath(p, backup)));

        Assert.False(session.SaveAs(Path.Combine(session.BackupDirectory, "여기에 저장.studioops")));
        Assert.False(session.CreateNewFile(Path.Combine(session.Paths.BackupRoot, "새.studioops")));
        Assert.True(StudioFile.SamePath(path, session.DataFilePath));
    }

    [Test]
    public static void Backup_cleanup_never_touches_files_it_did_not_make()
    {
        var dir = Path.Combine(Path.GetTempPath(), "studioops-tests", Guid.NewGuid().ToString("N"));
        var store = new JsonDataStore(Path.Combine(dir, "a.studioops"), Path.Combine(dir, "backups"));
        store.Save(new StudioData());
        store.BackupNow();
        var foreign = Path.Combine(store.BackupDirectory, "my-notes.studioops");
        File.WriteAllText(foreign, "{}");
        for (var i = 0; i < JsonDataStore.MaxBackups + 3; i++)
        {
            store.BackupNow();
        }

        Assert.True(File.Exists(foreign));
        Assert.Equal(JsonDataStore.MaxBackups, Directory.GetFiles(store.BackupDirectory).Count(f => StudioFile.IsBackupName(Path.GetFileName(f))));
        Assert.True(StudioFile.IsBackupName("20261012-213745-331 내 스튜디오.studioops"));
        Assert.True(StudioFile.IsBackupName("20261012-213745-331-내가바꾼내용 a.studioops"));
        Assert.False(StudioFile.IsBackupName("내 스튜디오.studioops"));
    }

    [Test]
    public static void Declining_reload_keeps_my_screen_in_backups()
    {
        var (session, dialogs, path) = VmTestHost.Create();
        session.Data.Settings.CompanyName = "내 화면";
        session.Commit("처음");
        WriteOther(path, d => d.Settings.CompanyName = "다른 PC");

        dialogs.ConfirmResult = false;
        session.CheckExternalChanges();
        var kept = Directory.GetFiles(session.BackupDirectory).Select(JsonDataStore.ReadFile).ToList();
        Assert.True(kept.Any(d => d.Settings.CompanyName == "내 화면"));
    }

    [Test]
    public static void Reload_of_missing_file_keeps_current_data()
    {
        var (session, dialogs, path) = VmTestHost.Create();
        session.Data.Settings.CompanyName = "남아 있어야 함";
        session.Commit("처음");
        File.Delete(path);

        Assert.False(session.Reload());
        Assert.Equal("남아 있어야 함", session.Settings.CompanyName);
        Assert.True(dialogs.Messages.Last().StartsWith("error:", StringComparison.Ordinal));
    }

    [Test]
    public static void Unusable_external_change_is_never_overwritten_silently()
    {
        var (session, dialogs, path) = VmTestHost.Create();
        session.Commit("처음");
        // 읽을 수는 있지만 계산이 안 되는 내용(아주 큰 급여)으로 바뀜
        var other = new StudioData();
        other.Employees.Add(new Employee { Name = "x", StartDate = new DateOnly(2026, 1, 1), MonthlySalary = decimal.MaxValue });
        File.WriteAllText(path, JsonDataStore.Serialize(other));
        Assert.True(StudioDataValidator.Check(other, VmTestHost.Today).Count > 0);

        dialogs.ConfirmResult = false; // 다시 불러오기 → 실패
        session.Data.Settings.CompanyName = "내 변경";
        Assert.False(session.Commit("변경"));
        Assert.True(session.HasUnsavedChanges);
        Assert.Equal("내 변경", session.Settings.CompanyName);

        // 다음 저장도 조용히 덮어쓰지 않고 다시 물음
        var asked = dialogs.Messages.Count(m => m.StartsWith("confirm:", StringComparison.Ordinal));
        dialogs.ConfirmResult = true;
        Assert.True(session.Commit("다시"));
        Assert.True(dialogs.Messages.Count(m => m.StartsWith("confirm:", StringComparison.Ordinal)) > asked);
        var backups = Directory.GetFiles(session.BackupDirectory).Select(File.ReadAllText).ToList();
        Assert.True(backups.Any(b => b.Contains("79228162514264337593543950335", StringComparison.Ordinal)), "덮어쓰기 전 그 내용은 백업에 남음");
    }

    [Test]
    public static void Page_does_not_refill_editor_with_discarded_data()
    {
        var data = new StudioData();
        data.Employees.Add(TestData.Emp("기존", "2026-01-01"));
        var (session, dialogs, path) = VmTestHost.Create(data);
        session.Commit("처음");
        var main = new MainViewModel(session);
        main.Navigate("staff");
        main.Staff.SelectedEmployee = main.Staff.Employees.Single();
        main.Staff.Editor.Name = "내가 바꾼 이름";
        WriteOther(path, d => d.Employees[0].Name = "다른 PC 이름");

        dialogs.ConfirmResult = false; // 다시 불러오기
        main.Staff.SaveCommand.Execute(null);

        Assert.Equal("다른 PC 이름", session.Data.Employees.Single().Name);
        Assert.True(main.Staff.Editor.IsNew, "버린 데이터의 직원을 편집 칸에 다시 채우지 않음");
        Assert.Equal("다른 PC 이름", main.Staff.Employees.Single().Name);

        main.Staff.Editor.Name = "새 사람";
        main.Staff.Editor.SalaryText = "300만";
        main.Staff.SaveCommand.Execute(null);
        Assert.Equal(2, session.Data.Employees.Count);
        Assert.Equal("다른 PC 이름", session.Data.Employees[0].Name); // 다시 불러온 직원을 덮어쓰지 않음
    }

    [Test]
    public static void Restore_keeps_unsaved_screen_in_backups()
    {
        var (session, dialogs, path) = VmTestHost.Create();
        session.Commit("처음");
        var restoreFrom = Path.Combine(Path.GetDirectoryName(path)!, "restore.studioops");
        JsonDataStore.WriteCopy(restoreFrom, ExampleData.Create(VmTestHost.Today));

        // 저장 실패 상태를 만든 뒤 되살리기
        File.Delete(path);
        Directory.CreateDirectory(path);
        dialogs.ConfirmResult = true;
        session.Data.Settings.CompanyName = "저장 못 한 내용";
        Assert.False(session.Commit("실패"));
        Assert.True(session.HasUnsavedChanges);
        Directory.Delete(path);

        Assert.True(session.RestoreFrom(restoreFrom));
        var backups = Directory.GetFiles(session.BackupDirectory).Select(JsonDataStore.ReadFile).ToList();
        Assert.True(backups.Any(b => b.Settings.CompanyName == "저장 못 한 내용"));
        Assert.Equal("예시 스튜디오", session.Settings.CompanyName);
    }

    [Test]
    public static void Reloading_on_return_first_backs_up_unsaved_changes()
    {
        var (session, dialogs, path) = VmTestHost.Create();
        session.Commit("처음");
        // 저장 실패로 저장 못 한 내용을 만듦
        File.Delete(path);
        Directory.CreateDirectory(path);
        dialogs.ConfirmResult = true;
        session.Data.Settings.CompanyName = "저장 못 한 내 변경";
        Assert.False(session.Commit("실패"));
        Directory.Delete(path);
        var other = new StudioData();
        other.Settings.CompanyName = "다른 PC";
        File.WriteAllText(path, JsonDataStore.Serialize(other));

        session.CheckExternalChanges(); // [예] 다시 불러오기
        Assert.Equal("다른 PC", session.Settings.CompanyName);
        var backups = Directory.GetFiles(session.BackupDirectory).Select(JsonDataStore.ReadFile).ToList();
        Assert.True(backups.Any(b => b.Settings.CompanyName == "저장 못 한 내 변경"));
    }

    [Test]
    public static void Refused_reload_is_not_asked_again_right_away()
    {
        var (session, dialogs, path) = VmTestHost.Create();
        session.Commit("처음");
        WriteOther(path, d => d.Settings.CompanyName = "다른 PC");
        BreakBackups(session.BackupDirectory);

        dialogs.ConfirmAnswers.Enqueue(false); // 다시 불러오기
        dialogs.ConfirmAnswers.Enqueue(false); // 백업 없이 버리지는 않음
        session.Data.Settings.CompanyName = "내 PC";
        Assert.False(session.Commit("회사 이름"));
        var asked = dialogs.Messages.Count(m => m.StartsWith("confirm:", StringComparison.Ordinal));

        session.CheckExternalChanges(); // 대화상자가 닫히며 창이 다시 활성화됨
        Assert.Equal(asked, dialogs.Messages.Count(m => m.StartsWith("confirm:", StringComparison.Ordinal)));
        Assert.Equal("내 PC", session.Settings.CompanyName);
    }

    [Test]
    public static void Destructive_questions_default_to_no()
    {
        var (session, dialogs, path) = VmTestHost.Create();
        session.Commit("처음");
        WriteOther(path, d => d.Settings.CompanyName = "다른 PC");
        BreakBackups(session.BackupDirectory);
        dialogs.ConfirmAnswers.Enqueue(true);
        dialogs.ConfirmAnswers.Enqueue(false);
        session.Commit("저장");
        Assert.True(dialogs.DefaultNoQuestions.Any(q => q.Contains("그래도 덮어쓸까요", StringComparison.Ordinal)));

        dialogs.ConfirmResult = false;
        Assert.False(session.ConfirmExit()); // 저장 못 한 내용이 있으면 닫기 전에 물음
        Assert.True(dialogs.DefaultNoQuestions.Any(q => q.Contains("그래도 닫을까요", StringComparison.Ordinal)));
    }

    [Test]
    public static void Declined_reload_without_backup_is_marked_unsaved()
    {
        var (session, dialogs, path) = VmTestHost.Create();
        session.Commit("처음");
        WriteOther(path, d => d.Settings.CompanyName = "다른 PC");
        BreakBackups(session.BackupDirectory);

        dialogs.ConfirmResult = false;
        session.CheckExternalChanges();
        Assert.True(session.HasUnsavedChanges, "내 화면이 어디에도 없으니 닫거나 다른 파일로 갈 때 물어야 함");
    }

    [Test]
    public static void Validating_load_of_missing_file_throws()
    {
        var dir = Path.Combine(Path.GetTempPath(), "studioops-tests", Guid.NewGuid().ToString("N"));
        var store = new JsonDataStore(Path.Combine(dir, "없음.studioops"), Path.Combine(dir, "backups"));
        Assert.Equal(0, store.Load().Employees.Count); // 새 파일 만들 때는 빈 데이터
        Assert.Throws<DataLoadException>(() => store.Load(_ => null));
    }

    [Test]
    public static void Startup_ignores_backup_files()
    {
        var paths = VmTestHost.NewPaths();
        var backup = Path.Combine(paths.BackupRoot, "a-12345678", "20261012-213745-331 a.studioops");
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { backup };
        var state = new AppState { LastFile = backup, RecentFiles = new List<string> { backup } };

        var plan = StartupPlanner.Decide(paths, state, null, backup, files.Contains);
        Assert.Equal(StartupAction.Create, plan.Action);
        Assert.True(StudioFile.SamePath(backup, plan.IgnoredBackup));
        Assert.Null(plan.MissingFile);
    }

    [Test]
    public static void Saving_example_as_my_file_suggests_a_new_name()
    {
        var (session, dialogs, path) = VmTestHost.Create();
        session.Commit("처음"); // 문서 폴더에 '내 스튜디오' 파일이 있음
        session.OpenExample();
        var vm = new FileViewModel(session);
        vm.SaveAsCommand.Execute(null);
        Assert.Equal("새 스튜디오.studioops", dialogs.LastDefaultFileName);
        Assert.Equal(session.Paths.DocumentsFolder, dialogs.LastInitialDirectory);
    }
}
