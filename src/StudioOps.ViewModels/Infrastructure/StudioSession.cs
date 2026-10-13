using StudioOps.Core.Models;
using StudioOps.Core.Persistence;
using StudioOps.Core.Services;

namespace StudioOps.ViewModels.Infrastructure;

/// <summary>
/// 지금 열려 있는 데이터 파일과 그 내용. 화면에서 무언가 바꾸면 <see cref="Commit"/>으로 바로 파일에 저장합니다.
/// 다른 파일 열기·새 파일·다른 이름으로 저장도 여기서 합니다.
/// 어떤 경우에도 한쪽 내용을 버리기 전에는 백업 폴더에 남기고, 남기지 못하면 사용자에게 다시 묻습니다.
/// </summary>
public sealed class StudioSession
{
    private static string ConflictMessage =>
        L.T("이 파일이 다른 곳에서 바뀌었습니다 (다른 PC, 공유 폴더 동기화 등).\n\n[예] 지금 화면의 내용으로 저장합니다. 다른 곳에서 바뀐 내용은 백업 폴더에 남깁니다.\n[아니요] 파일을 다시 불러옵니다. 방금 바꾼 내용은 백업 폴더에 남깁니다.");

    private readonly Func<DateOnly> _today;
    private JsonDataStore _store;
    private string? _declinedExternalHash;
    private int _busy;

    public StudioSession(
        AppPaths paths,
        JsonDataStore store,
        StudioData data,
        IDialogService dialogs,
        AppStateStore? appState = null,
        Func<DateOnly>? today = null)
    {
        Paths = paths;
        _store = store;
        Data = data;
        Dialogs = dialogs;
        AppState = appState;
        _today = today ?? (() => DateOnly.FromDateTime(DateTime.Now));
    }

    /// <summary>저장 시도 후(성공·실패 모두, 상태 표시줄 갱신용).</summary>
    public event EventHandler? Saved;

    /// <summary>파일 열기·되살리기·다시 불러오기로 데이터 전체가 바뀐 뒤.</summary>
    public event EventHandler? DataReplaced;

    /// <summary>열려 있는 파일(경로)이 바뀐 뒤.</summary>
    public event EventHandler? FileChanged;

    public AppPaths Paths { get; }

    public AppStateStore? AppState { get; }

    public StudioData Data { get; private set; }

    public StudioSettings Settings => Data.Settings;

    public IDialogService Dialogs { get; }

    public DateOnly Today => _today();

    public string DataFilePath => _store.FilePath;

    public string FileName => _store.FileName;

    public string DataDirectory => _store.DirectoryPath;

    public string BackupDirectory => _store.BackupDirectory;

    /// <summary>사용법 화면에서 연 예시 파일인지.</summary>
    public bool IsExampleFile => Paths.IsExample(DataFilePath);

    public IReadOnlyList<string> RecentFiles => AppState?.RecentFiles ?? Array.Empty<string>();

    /// <summary>지금 화면 언어.</summary>
    public AppLanguage Language => L.Current;

    /// <summary>
    /// 화면 언어를 바꾸고 이 PC에 기억합니다(데이터 파일에는 쓰지 않음).
    /// 화면은 <see cref="L.LanguageChanged"/>를 받아 새 언어로 다시 만듭니다(<see cref="MainViewModel.Recreate"/>).
    /// </summary>
    public void ChangeLanguage(AppLanguage language)
    {
        if (language == L.Current)
        {
            return;
        }

        AppState?.RememberLanguage(language);
        LastMessage = "";
        L.Set(language);
    }

    public DateTime? LastSavedAt { get; private set; }

    public string LastMessage { get; private set; } = "";

    /// <summary>마지막 변경을 파일에 쓰지 못했으면 true(다음 저장에 성공하면 false).</summary>
    public bool HasUnsavedChanges { get; private set; }

    // ── 저장 ──────────────────────────────────────────────────────

    public bool Commit(string message)
    {
        _busy++;
        try
        {
            if (!PrepareToWrite())
            {
                return false;
            }

            try
            {
                _store.Save(Data);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                MarkUnsaved(L.T("저장하지 못했습니다"));
                Dialogs.ShowError(
                    L.F("저장하지 못했습니다.\n{0}\n\n파일: {1}\n다른 프로그램이 파일을 쓰고 있지 않은지 확인하세요. [파일] 화면에서 다른 위치에 저장할 수도 있습니다.", ex.Message, DataFilePath),
                    L.T("저장 실패"));
                return false;
            }

            HasUnsavedChanges = false;
            LastSavedAt = DateTime.Now;
            LastMessage = message;
            Saved?.Invoke(this, EventArgs.Empty);
            return true;
        }
        finally
        {
            _busy--;
        }
    }

    /// <summary>지금 파일의 내용을 통째로 바꿉니다(백업에서 되살리기). 바꾸기 전 내용을 백업 폴더에 먼저 남깁니다.</summary>
    public bool ReplaceData(StudioData data, string message)
    {
        _busy++;
        try
        {
            // 디스크의 지금 파일, 그리고 저장하지 못한 화면 내용이 있으면 그것도 남깁니다.
            var backedUp = TryBackup(() => _store.BackupNow(L.T("되살리기전")))
                           && (!HasUnsavedChanges || TryBackup(() => _store.BackupData(Data, L.T("되살리기전-저장못한내용"))));
            if (!backedUp && !Dialogs.Confirm(L.T("현재 내용을 백업하지 못했습니다.\n그래도 바꿀까요? (지금 내용은 사라집니다)"), L.T("백업 실패"), defaultNo: true))
            {
                return false;
            }

            Data = data;
            _declinedExternalHash = null;
            var ok = Commit(message);
            DataReplaced?.Invoke(this, EventArgs.Empty);
            return ok;
        }
        finally
        {
            _busy--;
        }
    }

    // ── 파일 ──────────────────────────────────────────────────────

    /// <summary>다른 파일을 엽니다. 읽을 수 없거나 계산이 안 되는 파일이면 알리고 지금 파일을 그대로 둡니다.</summary>
    public bool OpenFile(string path)
    {
        _busy++;
        try
        {
            var full = Path.GetFullPath(path);
            if (StudioFile.SamePath(full, DataFilePath) && _store.Exists)
            {
                Dialogs.ShowInfo(L.F("이미 열려 있는 파일입니다.\n{0}", full), L.T("파일 열기"));
                return true;
            }

            // 백업은 작업 파일로 열지 않습니다(오래된 백업을 정리할 때 지워질 수 있음). 대신 되살리기를 권합니다.
            if (Paths.IsBackup(full))
            {
                return Dialogs.Confirm(
                           L.F("백업 폴더의 파일은 바로 열어 쓰지 않습니다.\n{0}\n\n지금 파일({1})의 내용을 이 백업으로 되살릴까요?\n(따로 열어 보고 싶다면 파일을 다른 폴더로 복사한 뒤 여세요.)", Path.GetFileName(full), FileName),
                           L.T("백업 파일"))
                       && RestoreFrom(full, alreadyConfirmed: true);
            }

            if (!ConfirmLeaveUnsaved())
            {
                return false;
            }

            if (!File.Exists(full))
            {
                Dialogs.ShowError(L.F("파일을 찾을 수 없습니다. 옮기거나 지웠을 수 있습니다.\n{0}", full), L.T("파일 열기"));
                return false;
            }

            var store = Paths.CreateStore(full);
            if (!TryLoad(store, out var data, out var problem))
            {
                Dialogs.ShowError(L.F("이 파일을 열 수 없습니다.\n{0}\n\n{1}", full, problem), L.T("파일 열기"));
                return false;
            }

            SwitchTo(store, data, Paths.IsExample(full) ? L.T("상태§예시 파일 열기") : L.F("{0} 열기", store.FileName));
            return true;
        }
        finally
        {
            _busy--;
        }
    }

    /// <summary>빈 새 파일을 만들어 엽니다. 같은 이름의 파일이 있으면(덮어쓰기를 확인한 경우) 백업한 뒤 덮어씁니다.</summary>
    public bool CreateNewFile(string path)
    {
        _busy++;
        try
        {
            var full = Path.GetFullPath(path);
            if (!CheckWritableLocation(full, L.T("새 파일")) || !ConfirmLeaveUnsaved())
            {
                return false;
            }

            var store = Paths.CreateStore(full);
            var data = new StudioData();
            try
            {
                store.Save(data);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Dialogs.ShowError(L.F("새 파일을 만들지 못했습니다.\n{0}\n{1}", ex.Message, full), L.T("새 파일"));
                return false;
            }

            SwitchTo(store, data, L.T("상태§새 파일 만듦"));
            LastSavedAt = DateTime.Now;
            Saved?.Invoke(this, EventArgs.Empty);
            return true;
        }
        finally
        {
            _busy--;
        }
    }

    /// <summary>지금 내용을 새 위치에 저장하고, 앞으로는 그 파일에 저장합니다.</summary>
    public bool SaveAs(string path)
    {
        _busy++;
        try
        {
            return SaveAsCore(path);
        }
        finally
        {
            _busy--;
        }
    }

    private bool SaveAsCore(string path)
    {
        var full = Path.GetFullPath(path);
        if (StudioFile.SamePath(full, DataFilePath))
        {
            return Commit(L.T("상태§저장"));
        }

        if (!CheckWritableLocation(full, L.T("다른 이름으로 저장")))
        {
            return false;
        }

        var store = Paths.CreateStore(full);
        try
        {
            store.Save(Data);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Dialogs.ShowError(L.F("저장하지 못했습니다.\n{0}\n{1}", ex.Message, full), L.T("다른 이름으로 저장"));
            return false;
        }

        _store = store;
        _declinedExternalHash = null;
        HasUnsavedChanges = false;
        Remember();
        LastSavedAt = DateTime.Now;
        LastMessage = L.T("상태§다른 이름으로 저장");
        FileChanged?.Invoke(this, EventArgs.Empty);
        Saved?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>지금 내용을 다른 위치에 한 부 더 저장합니다(공유용). 열려 있는 파일은 그대로입니다.</summary>
    public bool SaveCopy(string path)
    {
        _busy++;
        try
        {
            return SaveCopyCore(path);
        }
        finally
        {
            _busy--;
        }
    }

    private bool SaveCopyCore(string path)
    {
        var full = Path.GetFullPath(path);
        if (StudioFile.SamePath(full, DataFilePath))
        {
            return Commit(L.T("상태§저장"));
        }

        try
        {
            JsonDataStore.WriteCopy(full, Data);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Dialogs.ShowError(L.F("사본을 저장하지 못했습니다.\n{0}\n{1}", ex.Message, full), L.T("사본 저장"));
            return false;
        }
    }

    /// <summary>
    /// 백업이나 다른 파일의 내용을 읽어 확인한 뒤(물어보고) 지금 파일의 내용으로 바꿉니다.
    /// 지금 내용은 백업 폴더에 먼저 남깁니다.
    /// </summary>
    public bool RestoreFrom(string path, bool alreadyConfirmed = false)
    {
        _busy++;
        try
        {
            return RestoreFromCore(path, alreadyConfirmed);
        }
        finally
        {
            _busy--;
        }
    }

    private bool RestoreFromCore(string path, bool alreadyConfirmed)
    {
        StudioData restored;
        try
        {
            restored = JsonDataStore.ReadFile(path);
        }
        catch (DataLoadException ex)
        {
            Dialogs.ShowError(L.F("이 파일을 읽을 수 없습니다.\n{0}\n\n{1}", path, ex.Message), L.T("백업에서 되살리기"));
            return false;
        }

        var problems = StudioDataValidator.Check(restored, Today);
        if (problems.Count > 0)
        {
            Dialogs.ShowError(
                L.T("이 파일로는 계산이 끝까지 되지 않아 되살리지 않았습니다.\n\n") + string.Join("\n", problems.Take(5)),
                L.T("백업에서 되살리기"));
            return false;
        }

        if (!alreadyConfirmed && !Dialogs.Confirm(
                L.F("지금 파일({0})의 내용을 이 파일의 내용으로 바꿀까요?\n{1}\n직원 {2}명 · 외주처 {3}곳 · 발주 {4}건\n\n지금 내용은 백업 폴더에 먼저 남깁니다.", FileName, Path.GetFileName(path), restored.Employees.Count, restored.Contractors.Count, restored.Orders.Count),
                L.T("백업에서 되살리기")))
        {
            return false;
        }

        return ReplaceData(restored, L.T("백업에서 되살림"));
    }

    /// <summary>예시 파일을 새로 만들어 엽니다. 내 파일은 그대로이고, 최근 파일 목록에도 넣지 않습니다.</summary>
    public bool OpenExample()
    {
        _busy++;
        try
        {
            if (!ConfirmLeaveUnsaved())
            {
                return false;
            }

            var path = Paths.ExamplePath;
            try
            {
                JsonDataStore.WriteCopy(path, ExampleData.Create(Today));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or DataLoadException)
            {
                Dialogs.ShowError(L.F("예시 파일을 만들지 못했습니다.\n{0}", ex.Message), L.T("예시 파일"));
                return false;
            }

            var store = Paths.CreateStore(path);
            if (!TryLoad(store, out var data, out var problem))
            {
                Dialogs.ShowError(L.F("예시 파일을 열지 못했습니다.\n{0}", problem), L.T("예시 파일"));
                return false;
            }

            SwitchTo(store, data, L.T("예시 파일 열기"));
            return true;
        }
        finally
        {
            _busy--;
        }
    }

    /// <summary>예시를 보다가 내 파일로 돌아갑니다(최근에 연 내 파일, 없으면 기본 위치의 파일).</summary>
    public bool OpenMyFile()
    {
        var mine = RecentFiles.FirstOrDefault(p => !Paths.IsExample(p) && !Paths.IsBackup(p) && File.Exists(p));
        if (mine is not null)
        {
            return OpenFile(mine);
        }

        var defaultPath = Paths.DefaultNewFilePath;
        return File.Exists(defaultPath) ? OpenFile(defaultPath) : CreateNewFile(defaultPath);
    }

    /// <summary>파일을 디스크에서 다시 읽습니다(다른 곳에서 바뀐 내용 반영). 실패하면 지금 내용을 그대로 둡니다.</summary>
    public bool Reload(string? message = null)
    {
        message ??= L.T("파일을 다시 불러왔습니다");
        _busy++;
        try
        {
            if (!TryLoad(_store, out var data, out var problem))
            {
                Dialogs.ShowError(L.F("파일을 다시 불러오지 못했습니다.\n{0}\n\n지금 화면의 내용은 그대로 둡니다.", problem), L.T("다시 불러오기"));
                return false;
            }

            Data = data;
            _declinedExternalHash = null;
            HasUnsavedChanges = false;
            LastSavedAt = null; // 상태 표시줄에 예전 저장 시각이 붙지 않게
            LastMessage = $"{message} · {DateTime.Now:HH:mm:ss}";
            DataReplaced?.Invoke(this, EventArgs.Empty);
            Saved?.Invoke(this, EventArgs.Empty);
            return true;
        }
        finally
        {
            _busy--;
        }
    }

    /// <summary>
    /// 창으로 돌아올 때 호출합니다. 다른 곳에서 파일이 바뀌었으면 다시 불러올지 묻습니다.
    /// '아니요'면 지금 화면의 내용을 백업 폴더에 남기고, 같은 변경은 다시 묻지 않습니다(다음 저장 때 어느 쪽을 남길지 물음).
    /// 다른 작업(저장, 파일 열기 등)의 대화상자가 떠 있는 동안에는 묻지 않습니다.
    /// </summary>
    public void CheckExternalChanges()
    {
        if (_busy > 0)
        {
            return;
        }

        _busy++;
        try
        {
            if (_store.CheckExternalChange(out var diskHash) != ExternalChange.Modified || diskHash == _declinedExternalHash)
            {
                return;
            }

            if (Dialogs.Confirm(
                    L.T("이 파일이 다른 곳에서 바뀌었습니다 (다른 PC, 공유 폴더 동기화 등).\n바뀐 내용을 다시 불러올까요?\n\n입력하다 만 칸은 비워집니다. [아니요]를 누르면 지금 화면을 그대로 두고(백업 폴더에도 남김), 다음에 저장할 때 어느 쪽을 남길지 묻습니다."),
                    L.T("파일이 바뀜")))
            {
                // 저장하지 못한 내용이 있으면 먼저 백업합니다. 백업하지 못하면 다시 불러오지 않습니다.
                if (HasUnsavedChanges && !TryBackup(() => _store.BackupData(Data, L.T("불러오기전-저장못한내용"))))
                {
                    _declinedExternalHash = diskHash;
                    return;
                }

                if (!Reload(L.T("다른 곳에서 바뀐 내용을 불러왔습니다")))
                {
                    _declinedExternalHash = diskHash; // 읽을 수 없는 변경은 창을 볼 때마다 다시 묻지 않음
                }
            }
            else
            {
                _declinedExternalHash = diskHash;
                if (!TryBackup(() => _store.BackupData(Data, L.T("불러오지않은내화면"))))
                {
                    MarkUnsaved(L.T("지금 화면의 내용이 파일과 다르고 백업도 하지 못했습니다"));
                }
            }
        }
        finally
        {
            _busy--;
        }
    }

    /// <summary>앱을 닫아도 되는지. 저장하지 못한 변경이 있으면 묻습니다.</summary>
    public bool ConfirmExit()
    {
        if (!HasUnsavedChanges)
        {
            return true;
        }

        _busy++;
        try
        {
            return Dialogs.Confirm(
                L.T("마지막으로 바꾼 내용을 파일에 저장하지 못했습니다.\n그래도 닫을까요? (저장하지 못한 내용은 사라집니다)\n\n[아니요]를 누르고 [파일 > 다른 이름으로 저장]으로 다른 위치에 저장할 수 있습니다."),
                L.T("저장하지 못한 내용"),
                defaultNo: true);
        }
        finally
        {
            _busy--;
        }
    }

    // ── 내부 ──────────────────────────────────────────────────────

    /// <summary>저장 직전에 파일이 다른 곳에서 바뀌었거나 없어졌는지 보고, 어떻게 할지 묻습니다. false면 저장하지 않음.</summary>
    private bool PrepareToWrite()
    {
        switch (_store.CheckExternalChange(out var diskHash))
        {
            case ExternalChange.Modified:
                if (Dialogs.Confirm(ConflictMessage, L.T("파일이 다른 곳에서 바뀜")))
                {
                    if (TryBackup(() => _store.BackupNow(L.T("다른곳에서바뀐내용")))
                        || Dialogs.Confirm(
                            L.T("다른 곳에서 바뀐 내용을 백업하지 못했습니다.\n그래도 덮어쓸까요? (그 내용은 사라집니다)"), L.T("백업 실패"), defaultNo: true))
                    {
                        return true;
                    }

                    NotSaved(diskHash, L.T("저장하지 않았습니다 — 파일이 다른 곳에서 바뀜"));
                    return false;
                }

                if (!TryBackup(() => _store.BackupData(Data, L.T("내가바꾼내용")))
                    && !Dialogs.Confirm(
                        L.T("방금 바꾼 내용을 백업하지 못했습니다.\n그래도 파일을 다시 불러올까요? (방금 바꾼 내용은 사라집니다)"), L.T("백업 실패"), defaultNo: true))
                {
                    NotSaved(diskHash, L.T("저장하지 않았습니다 — 파일이 다른 곳에서 바뀜"));
                    return false;
                }

                if (!Reload(L.T("다른 곳에서 바뀐 내용을 불러왔습니다 (내 변경은 백업 폴더에)")))
                {
                    NotSaved(diskHash, L.T("저장하지 않았습니다 — 파일을 다시 불러오지 못함"));
                }

                return false;

            case ExternalChange.Missing:
                if (Dialogs.Confirm(
                        L.F("파일을 찾을 수 없습니다. 옮기거나 지웠을 수 있습니다.\n{0}\n\n[예] 이 위치에 다시 만들어 저장합니다.\n[아니요] 저장할 위치를 직접 고릅니다.", DataFilePath),
                        L.T("파일 없음")))
                {
                    return true;
                }

                var target = Dialogs.PickSaveFile(L.T("저장할 위치 고르기"), FileName, StudioFile.SaveFilter, Paths.DocumentsFolder);
                if (target is null || !CheckWritableLocation(target, L.T("저장")))
                {
                    MarkUnsaved(L.T("저장하지 않았습니다"));
                    return false;
                }

                _store = Paths.CreateStore(target);
                _declinedExternalHash = null;
                Remember();
                FileChanged?.Invoke(this, EventArgs.Empty);
                return true;

            default:
                return true;
        }
    }

    /// <summary>파일을 읽고 계산이 되는지 확인합니다. 받아들인 경우에만 '마지막으로 읽은 내용'이 바뀝니다.</summary>
    private bool TryLoad(JsonDataStore store, out StudioData data, out string problem)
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
            var today = Today;
            data = store.Load(loaded =>
            {
                var issues = StudioDataValidator.Check(loaded, today);
                return issues.Count == 0 ? null : L.T("이 파일로는 계산을 끝까지 할 수 없습니다.\n") + string.Join("\n", issues.Take(5));
            });
            return true;
        }
        catch (DataLoadException ex)
        {
            problem = ex.Message;
            return false;
        }
    }

    private void SwitchTo(JsonDataStore store, StudioData data, string message)
    {
        _store = store;
        Data = data;
        _declinedExternalHash = null;
        HasUnsavedChanges = false;
        LastSavedAt = null;
        LastMessage = message;
        Remember();
        FileChanged?.Invoke(this, EventArgs.Empty);
        DataReplaced?.Invoke(this, EventArgs.Empty);
        Saved?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>최근 파일 목록에 남깁니다. 예시 파일은 남기지 않습니다.</summary>
    private void Remember()
    {
        if (!IsExampleFile)
        {
            AppState?.RememberOpened(DataFilePath);
        }
    }

    /// <summary>
    /// 다른 곳에서 바뀐 파일 때문에 저장하지 않고 끝낼 때. 사용자가 이미 답한 그 변경은
    /// 창으로 돌아올 때 다시 묻지 않습니다(답을 뒤집는 '다시 불러오기'가 바로 이어서 뜨지 않게).
    /// </summary>
    private void NotSaved(string? diskHash, string message)
    {
        _declinedExternalHash = diskHash;
        MarkUnsaved(message);
    }

    private void MarkUnsaved(string message)
    {
        HasUnsavedChanges = true;
        LastMessage = message;
        Saved?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>백업 폴더는 작업 파일을 두는 곳이 아닙니다(오래된 백업을 정리할 때 지워질 수 있음).</summary>
    private bool CheckWritableLocation(string path, string title)
    {
        if (!Paths.IsBackup(path))
        {
            return true;
        }

        Dialogs.ShowError(L.T("백업 폴더에는 작업 파일을 둘 수 없습니다. 다른 폴더(예: 문서)를 고르세요."), title);
        return false;
    }

    private bool ConfirmLeaveUnsaved() =>
        !HasUnsavedChanges
        || Dialogs.Confirm(
            L.T("마지막으로 바꾼 내용을 파일에 저장하지 못했습니다. 그래도 다른 파일로 넘어갈까요?\n(저장하지 못한 내용은 사라집니다)"),
            L.T("저장하지 못한 내용"),
            defaultNo: true);

    /// <summary>백업을 시도합니다. 실패하면 알리고 false.</summary>
    private bool TryBackup(Action backup)
    {
        try
        {
            backup();
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Dialogs.ShowError(L.F("백업 폴더에 남기지 못했습니다.\n{0}", ex.Message), L.T("백업 실패"));
            return false;
        }
    }
}
