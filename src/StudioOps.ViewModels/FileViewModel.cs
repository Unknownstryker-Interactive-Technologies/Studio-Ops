using System.Collections.ObjectModel;
using StudioOps.Core.Persistence;
using StudioOps.ViewModels.Infrastructure;

namespace StudioOps.ViewModels;

public sealed class RecentFileRow
{
    public RecentFileRow(string path, bool isCurrent, bool exists)
    {
        Path = path;
        IsCurrent = isCurrent;
        Exists = exists;
    }

    public string Path { get; }

    public string Name => System.IO.Path.GetFileName(Path);

    public string Folder => System.IO.Path.GetDirectoryName(Path) ?? "";

    public bool IsCurrent { get; }

    public bool Exists { get; }

    public bool CanOpen => Exists && !IsCurrent;

    public string StateText => IsCurrent ? L.T("열려 있음") : Exists ? "" : L.T("찾을 수 없음");
}

/// <summary>파일 화면: 데이터 파일 열기·새로 만들기·다른 이름으로 저장·사본 저장(공유)·백업.</summary>
public sealed class FileViewModel : PageViewModel
{
    public FileViewModel(StudioSession session) : base(session)
    {
        NewFileCommand = new RelayCommand(NewFile);
        OpenFileCommand = new RelayCommand(OpenFile);
        SaveAsCommand = new RelayCommand(SaveAs);
        SaveCopyCommand = new RelayCommand(SaveCopy);
        OpenFolderCommand = new RelayCommand(() => Dialogs.OpenPath(Session.DataDirectory));
        OpenBackupFolderCommand = new RelayCommand(OpenBackupFolder);
        RestoreBackupCommand = new RelayCommand(RestoreBackup);
        OpenRecentCommand = new RelayCommand<RecentFileRow>(OpenRecent, r => r is { CanOpen: true });
        ForgetRecentCommand = new RelayCommand<RecentFileRow>(ForgetRecent, r => r is { IsCurrent: false });
        OpenExampleCommand = new RelayCommand(() => Session.OpenExample());
        OpenMyFileCommand = new RelayCommand(() => Session.OpenMyFile());
    }

    public override string Title => L.T("파일");

    public override string Subtitle => L.T("모든 데이터는 파일 하나에 들어 있습니다 — 열기·저장·공유·백업");

    public string FileName => Session.FileName;

    public string FilePath => Session.DataFilePath;

    public string FolderPath => Session.DataDirectory;

    public bool IsExample => Session.IsExampleFile;

    public bool SaveFailed => Session.HasUnsavedChanges;

    public string SavedText => Session.HasUnsavedChanges
        ? L.T("마지막 변경을 저장하지 못했습니다. [다른 이름으로 저장]으로 다른 위치에 저장하세요.")
        : Session.LastSavedAt is { } at
            ? L.F("자동 저장됨 · {0:HH:mm:ss}", at)
            : L.T("자동 저장 — 바꾼 내용은 바로 이 파일에 저장됩니다");

    public string ContentSummary
    {
        get
        {
            var d = Session.Data;
            var company = string.IsNullOrWhiteSpace(d.Settings.CompanyName) ? L.T("회사 이름 없음") : d.Settings.CompanyName;
            return L.F("{0} · 직원 {1}명 · 외주처 {2}곳 · 발주 {3}건 · 현금 기록 {4}건 · 매출 기록 {5}건 · 고정비 {6}개", company, d.Employees.Count, d.Contractors.Count, d.Orders.Count, d.CashSnapshots.Count, d.Revenues.Count, d.Expenses.Count);
        }
    }

    public string BackupFolder => Session.BackupDirectory;

    public ObservableCollection<RecentFileRow> RecentFiles { get; } = new();

    public bool HasRecentFiles => RecentFiles.Count > 0;

    public RelayCommand NewFileCommand { get; }
    public RelayCommand OpenFileCommand { get; }
    public RelayCommand SaveAsCommand { get; }
    public RelayCommand SaveCopyCommand { get; }
    public RelayCommand OpenFolderCommand { get; }
    public RelayCommand OpenBackupFolderCommand { get; }
    public RelayCommand RestoreBackupCommand { get; }
    public RelayCommand<RecentFileRow> OpenRecentCommand { get; }
    public RelayCommand<RecentFileRow> ForgetRecentCommand { get; }
    public RelayCommand OpenExampleCommand { get; }
    public RelayCommand OpenMyFileCommand { get; }

    public override void Refresh()
    {
        RecentFiles.Clear();
        foreach (var path in Session.RecentFiles)
        {
            RecentFiles.Add(new RecentFileRow(path, StudioFile.SamePath(path, Session.DataFilePath), File.Exists(path)));
        }

        OnPropertiesChanged(
            nameof(FileName), nameof(FilePath), nameof(FolderPath), nameof(IsExample), nameof(SaveFailed), nameof(SavedText),
            nameof(ContentSummary), nameof(BackupFolder), nameof(HasRecentFiles));
    }

    private string StartFolder => IsExample ? Session.Paths.DocumentsFolder : Session.DataDirectory;

    private void NewFile()
    {
        var path = Dialogs.PickSaveFile(
            L.T("새 파일 만들기"),
            Path.GetFileName(StudioFile.UniquePath(Path.Combine(StartFolder, L.T("새 스튜디오") + StudioFile.Extension))),
            StudioFile.SaveFilter,
            StartFolder);
        if (path is not null)
        {
            Session.CreateNewFile(path);
        }
    }

    private void OpenFile()
    {
        var path = Dialogs.PickOpenFile(L.T("파일 열기"), StudioFile.OpenFilter, StartFolder);
        if (path is not null)
        {
            Session.OpenFile(path);
        }
    }

    private void SaveAs()
    {
        // 예시에서 내 파일을 만들 때는 이미 있는 내 파일과 겹치지 않는 이름을 권합니다.
        var name = IsExample
            ? Path.GetFileName(StudioFile.UniquePath(Path.Combine(StartFolder, L.T("새 스튜디오") + StudioFile.Extension)))
            : Session.FileName;
        var path = Dialogs.PickSaveFile(L.T("다른 이름으로 저장"), name, StudioFile.SaveFilter, StartFolder);
        if (path is not null)
        {
            Session.SaveAs(path);
        }
    }

    private void SaveCopy()
    {
        var stem = Path.GetFileNameWithoutExtension(Session.FileName);
        var path = Dialogs.PickSaveFile(
            L.T("사본 저장 (공유용)"),
            L.F("{0} 사본 {1:yyyyMMdd}{2}", stem, Session.Today, StudioFile.Extension),
            StudioFile.SaveFilter,
            Session.Paths.DocumentsFolder);
        if (path is not null && Session.SaveCopy(path))
        {
            Dialogs.ShowInfo(
                L.F("사본을 저장했습니다.\n{0}\n\n이 파일을 메일·메신저·USB로 보내면, 받는 사람은 StudioOps의 [파일 > 열기]로 열 수 있습니다.\n지금 화면은 계속 원래 파일에 저장됩니다.", path),
                L.T("사본 저장"));
        }
    }

    private void OpenBackupFolder()
    {
        Directory.CreateDirectory(Session.BackupDirectory);
        Dialogs.OpenPath(Session.BackupDirectory);
    }

    private void RestoreBackup()
    {
        Directory.CreateDirectory(Session.BackupDirectory);
        var path = Dialogs.PickOpenFile(L.T("백업에서 되살리기"), StudioFile.BackupFilter, Session.BackupDirectory);
        if (path is not null)
        {
            Session.RestoreFrom(path);
        }
    }

    private void OpenRecent(RecentFileRow? row)
    {
        if (row is null)
        {
            return;
        }

        if (!File.Exists(row.Path))
        {
            if (Dialogs.Confirm(L.F("파일을 찾을 수 없습니다.\n{0}\n\n최근 목록에서 뺄까요?", row.Path), L.T("최근 파일")))
            {
                Session.AppState?.Forget(row.Path);
                Refresh();
            }

            return;
        }

        Session.OpenFile(row.Path);
    }

    private void ForgetRecent(RecentFileRow? row)
    {
        if (row is null || row.IsCurrent)
        {
            return;
        }

        Session.AppState?.Forget(row.Path);
        Refresh();
    }
}
