using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Threading;
using StudioOps.App.Infrastructure;
using StudioOps.Core.Models;
using StudioOps.Core.Persistence;
using StudioOps.Core.Services;
using StudioOps.ViewModels;
using StudioOps.ViewModels.Infrastructure;

namespace StudioOps.App;

public partial class App : Application
{
    // 같은 PC에서 두 개를 동시에 열면 서로의 저장을 덮어쓸 수 있으므로 하나만 실행합니다.
    private const string SingleInstanceName = @"Local\StudioOps.SingleInstance";

    private Mutex? _singleInstance;
    private AppPaths _paths = AppPaths.Default();
    private AppStateStore? _appState;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // 화면 언어: 이 PC에 저장한 언어, 없으면 Windows 표시 언어(한국어가 아니면 영어).
        _appState = new AppStateStore(_paths.StatePath);
        var language = _appState.Language ?? L.FromCulture(CultureInfo.CurrentUICulture);
        L.Set(language);
        ApplyCulture(language);

        var fileArgument = e.Args.FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal));
        _singleInstance = new Mutex(initiallyOwned: true, SingleInstanceName, out var createdNew);
        if (!createdNew)
        {
            MessageDialog.Show(
                null,
                fileArgument is null
                    ? L.T("StudioOps가 이미 실행 중입니다. 열려 있는 창을 사용하세요.")
                    : L.F("StudioOps가 이미 실행 중입니다. 열려 있는 창에서 [파일 > 열기]로 이 파일을 여세요.\n{0}", fileArgument),
                "StudioOps",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            _singleInstance.Dispose();
            _singleInstance = null;
            Shutdown(0);
            return;
        }

        DispatcherUnhandledException += OnDispatcherUnhandledException;
        EnableBindingTrace();

        try
        {
            Start(e.Args, fileArgument);
        }
        catch (Exception ex)
        {
            WriteLog(ex);
            MessageBox.Show(L.F("시작하지 못했습니다.\n\n{0}\n\n로그: {1}", ex.Message, _paths.ErrorLogPath), "StudioOps",
                MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_singleInstance is not null)
        {
            _singleInstance.ReleaseMutex();
            _singleInstance.Dispose();
        }

        base.OnExit(e);
    }

    private void Start(string[] args, string? fileArgument)
    {
        var dialogs = new WpfDialogService();
        var appState = _appState ?? new AppStateStore(_paths.StatePath);
        var today = DateOnly.FromDateTime(DateTime.Now);

        // 개발·점검용: STUDIOOPS_DATA로 데이터 파일을 직접 지정할 수 있습니다(최근 파일 목록에는 남기지 않음).
        var plan = StartupPlanner.Decide(
            _paths,
            appState.State,
            Environment.GetEnvironmentVariable("STUDIOOPS_DATA"),
            fileArgument,
            File.Exists);

        if (!TryOpenAtStartup(plan, dialogs, today, out var store, out var data, out var created))
        {
            Shutdown(1);
            return;
        }

        if (plan.Remember && !_paths.IsExample(store.FilePath))
        {
            appState.RememberOpened(store.FilePath);
        }

        var session = new StudioSession(_paths, store, data, dialogs, appState);
        var main = new MainViewModel(session);

        // 새로 만든 빈 파일이면 사용법부터 보여 줍니다.
        if (created || data.IsEmpty)
        {
            main.Navigate("guide");
        }

        // 시작 화면 지정: StudioOps.exe --page=finance (dashboard, projects, org, staff, contractors, hiring, finance, compliance, guide, file, settings), 탭까지: --page=projects:people
        var page = args.FirstOrDefault(a => a.StartsWith("--page=", StringComparison.OrdinalIgnoreCase));
        if (page is not null)
        {
            main.Navigate(page["--page=".Length..]);
        }

        var window = new MainWindow { DataContext = main };
        MainWindow = window;
        window.Show();

        if (plan.IgnoredBackup is { } backup)
        {
            dialogs.ShowInfo(
                L.F("백업 폴더의 파일은 바로 열어 쓰지 않습니다.\n{0}\n\n[파일 > 백업에서 되살리기]로 지금 파일에 되살릴 수 있습니다.", backup),
                "StudioOps");
        }

        if (plan.MissingFile is { } missing && !StudioFile.SamePath(missing, store.FilePath))
        {
            dialogs.ShowInfo(
                L.F("지난번에 쓰던 파일을 찾을 수 없어 다른 파일을 열었습니다.\n찾을 수 없는 파일: {0}\n지금 연 파일: {1}\n\n파일을 옮겼다면 [파일 > 열기]로 다시 여세요. USB나 네트워크 드라이브라면 연결한 뒤 여세요.", missing, store.FilePath),
                "StudioOps");
        }
    }

    /// <summary>계획대로 파일을 열거나 만듭니다. 쓸 수 없는 파일이면 어떻게 할지 묻습니다(문제 파일은 건드리지 않음).</summary>
    private bool TryOpenAtStartup(
        StartupPlan plan,
        WpfDialogService dialogs,
        DateOnly today,
        out JsonDataStore store,
        out StudioData data,
        out bool created)
    {
        created = false;
        switch (plan.Action)
        {
            case StartupAction.Open:
                var path = plan.Path;
                while (true)
                {
                    store = _paths.CreateStore(path);
                    if (TryLoad(store, today, out data, out var problem))
                    {
                        return true;
                    }

                    // 문제 파일은 건드리지 않습니다(공유 폴더 파일일 수도 있음).
                    var answer = MessageDialog.Show(
                        null,
                        L.F("이 파일을 열 수 없습니다.\n{0}\n\n{1}\n\n[예] 다른 파일을 고릅니다\n[아니요] 빈 새 파일로 시작합니다 (이 파일은 그대로 두고, [파일] 화면의 최근 파일에서 다시 열 수 있습니다)\n[취소] 종료합니다", path, problem),
                        "StudioOps",
                        MessageBoxButton.YesNoCancel,
                        MessageBoxImage.Error);
                    if (answer == MessageBoxResult.Yes)
                    {
                        var picked = dialogs.PickOpenFile(L.T("파일 열기"), StudioFile.OpenFilter, Path.GetDirectoryName(path));
                        if (picked is not null && _paths.IsBackup(picked))
                        {
                            dialogs.ShowInfo(L.T("백업 폴더의 파일은 바로 열어 쓰지 않습니다. 앱을 연 뒤 [파일 > 백업에서 되살리기]를 쓰세요."), "StudioOps");
                        }
                        else if (picked is not null)
                        {
                            path = picked;
                        }

                        continue;
                    }

                    if (answer == MessageBoxResult.No)
                    {
                        return TryCreate(StudioFile.UniquePath(_paths.DefaultNewFilePath), dialogs, out store, out data, out created);
                    }

                    return false;
                }

            case StartupAction.AskLegacy when plan.LegacyPath is { } legacy && TryMigrateLegacy(legacy, plan.Path, today, out store, out data):
                return true;

            default:
                return TryCreate(StudioFile.UniquePath(plan.Path), dialogs, out store, out data, out created);
        }
    }

    /// <summary>1.0 버전의 studio.json을 새 파일로 옮겨 쓸지 묻습니다. 옮기지 않으면 false(빈 새 파일로 시작).</summary>
    private bool TryMigrateLegacy(string legacyPath, string targetPath, DateOnly today, out JsonDataStore store, out StudioData data)
    {
        store = _paths.CreateStore(targetPath);
        data = new StudioData();

        StudioData legacy;
        try
        {
            legacy = JsonDataStore.ReadFile(legacyPath);
        }
        catch (DataLoadException)
        {
            return false; // 읽을 수 없는 예전 파일은 그대로 두고 새로 시작합니다.
        }

        var looksLikeSample = legacy.Settings.CompanyName == "예시 스튜디오"; // loc:skip (1.0 예시 파일의 회사 이름)
        var answer = MessageDialog.Show(
            null,
            L.F("이전 버전(1.0)에서 쓰던 데이터가 있습니다.\n{0}\n직원 {1}명 · 외주처 {2}곳 · 발주 {3}건", legacyPath, legacy.Employees.Count, legacy.Contractors.Count, legacy.Orders.Count) +
            (looksLikeSample ? L.T("\n\n예시 데이터가 들어 있는 파일로 보입니다.") : "") +
            L.T("\n\n[예] 이 데이터를 새 파일로 옮겨 이어서 씁니다\n[아니요] 빈 새 파일로 시작합니다 (이전 파일은 그대로 둡니다)"),
            "StudioOps",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question,
            looksLikeSample ? MessageBoxResult.No : MessageBoxResult.Yes);
        if (answer != MessageBoxResult.Yes)
        {
            return false;
        }

        var target = StudioFile.UniquePath(targetPath);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            JsonDataStore.WriteCopy(target, legacy);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageDialog.Show(null, L.F("데이터를 옮기지 못해 빈 새 파일로 시작합니다.\n{0}", ex.Message), "StudioOps",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }

        store = _paths.CreateStore(target);
        if (TryLoad(store, today, out data, out var problem))
        {
            return true;
        }

        // 옮긴 사본을 쓸 수 없으면 사본은 지우고(원래 파일은 그대로) 빈 새 파일로 시작합니다.
        try
        {
            File.Delete(target);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            WriteLog(ex);
        }

        MessageDialog.Show(null, L.F("옮긴 데이터로는 계산을 할 수 없어 빈 새 파일로 시작합니다. 이전 파일은 그대로 있습니다.\n\n{0}", problem),
            "StudioOps", MessageBoxButton.OK, MessageBoxImage.Warning);
        return false;
    }

    /// <summary>빈 새 파일을 만듭니다. 문서 폴더에 쓸 수 없으면 이 PC의 앱 폴더에 만듭니다.</summary>
    private bool TryCreate(string path, WpfDialogService dialogs, out JsonDataStore store, out StudioData data, out bool created)
    {
        data = new StudioData();
        created = false;
        foreach (var candidate in new[] { path, StudioFile.UniquePath(Path.Combine(_paths.AppDataRoot, StudioFile.DefaultFileName)) })
        {
            store = _paths.CreateStore(candidate);
            try
            {
                store.Save(data);
                created = true;
                if (!StudioFile.SamePath(candidate, path))
                {
                    dialogs.ShowInfo(L.F("문서 폴더에 파일을 만들 수 없어 여기에 만들었습니다.\n{0}\n\n[파일 > 다른 이름으로 저장]으로 옮길 수 있습니다.", candidate), "StudioOps");
                }

                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                WriteLog(ex);
            }
        }

        store = _paths.CreateStore(path);
        MessageDialog.Show(null, L.F("데이터 파일을 만들 수 없습니다.\n{0}\n\n로그: {1}", path, _paths.ErrorLogPath), "StudioOps",
            MessageBoxButton.OK, MessageBoxImage.Error);
        return false;
    }

    /// <summary>파일을 읽고, 모든 계산이 되는지 확인합니다.</summary>
    private static bool TryLoad(JsonDataStore store, DateOnly today, out StudioData data, out string problem)
    {
        data = new StudioData();
        problem = "";
        if (!store.Exists)
        {
            problem = L.T("파일을 찾을 수 없습니다. 옮기거나 지웠을 수 있습니다.");
            return false;
        }

        try
        {
            data = store.Load(loaded =>
            {
                var issues = StudioDataValidator.Check(loaded, today);
                return issues.Count == 0 ? null : L.T("이 파일로는 계산을 할 수 없습니다.\n") + string.Join("\n", issues.Take(5));
            });
            return true;
        }
        catch (DataLoadException ex)
        {
            problem = ex.Message;
            return false;
        }
    }

    private static void ApplyCulture(AppLanguage language)
    {
        // 날짜·숫자 형식과 DatePicker·달력의 글자를 화면 언어에 맞춥니다(WPF 기본은 en-US).
        // 실행 중에 언어를 바꾸면 MainWindow가 LanguageCulture.Apply로 다시 맞춥니다.
        LanguageCulture.Apply(language);
        FrameworkElement.LanguageProperty.OverrideMetadata(
            typeof(FrameworkElement),
            new FrameworkPropertyMetadata(XmlLanguage.GetLanguage(language == AppLanguage.English ? "en-US" : "ko-KR")));
    }

    /// <summary>점검용: STUDIOOPS_TRACE_BINDINGS에 파일 경로를 주면 바인딩 오류를 그 파일에 남깁니다.</summary>
    private static void EnableBindingTrace()
    {
        if (Environment.GetEnvironmentVariable("STUDIOOPS_TRACE_BINDINGS") is not { Length: > 0 } path)
        {
            return;
        }

        PresentationTraceSources.Refresh();
        var listener = new TextWriterTraceListener(path) { TraceOutputOptions = TraceOptions.None };
        PresentationTraceSources.DataBindingSource.Listeners.Add(listener);
        PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Warning;
        PresentationTraceSources.ResourceDictionarySource.Listeners.Add(listener);
        PresentationTraceSources.ResourceDictionarySource.Switch.Level = SourceLevels.Warning;
        Trace.AutoFlush = true;
    }

    private void WriteLog(Exception ex)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_paths.ErrorLogPath)!);
            File.AppendAllText(_paths.ErrorLogPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {ex}\n\n");
        }
        catch (Exception)
        {
            // 로그를 못 남겨도 앱은 계속 씁니다.
        }
    }

    // 오류 알림은 화면(테마) 문제로 난 오류일 수도 있으니 Windows 기본 메시지 상자로 띄웁니다.
    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        WriteLog(e.Exception);
        e.Handled = true;

        // 창이 뜨기 전에 난 오류면 계속할 수 없으니 종료합니다(창 없이 프로세스만 남지 않게).
        if (MainWindow is not { IsLoaded: true })
        {
            MessageBox.Show(L.F("시작하지 못했습니다.\n\n{0}\n\n로그: {1}", e.Exception.Message, _paths.ErrorLogPath), "StudioOps",
                MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
            return;
        }

        MessageBox.Show(
            L.F("예상하지 못한 오류가 났습니다. 입력한 데이터는 마지막 저장 시점까지 보존됩니다.\n\n{0}\n\n로그: {1}", e.Exception.Message, _paths.ErrorLogPath),
            L.T("StudioOps 오류"),
            MessageBoxButton.OK,
            MessageBoxImage.Error);
    }
}
