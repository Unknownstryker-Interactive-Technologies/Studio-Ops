using System.Collections.ObjectModel;
using StudioOps.ViewModels.Infrastructure;

namespace StudioOps.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    private readonly StudioSession _session;
    private NavItem? _selectedNav;
    private string _statusText = "";

    public MainViewModel(StudioSession session)
    {
        _session = session;

        Dashboard = new DashboardViewModel(session);
        Staff = new StaffViewModel(session);
        Contractors = new ContractorsViewModel(session);
        Hiring = new HiringViewModel(session);
        Finance = new FinanceViewModel(session);
        Compliance = new ComplianceViewModel(session);
        Guide = new TutorialViewModel(session);
        Files = new FileViewModel(session);
        Settings = new SettingsViewModel(session);

        // 글리프는 Segoe MDL2 Assets / Segoe Fluent Icons 코드입니다.
        NavItems = new ObservableCollection<NavItem>
        {
            new("dashboard", "대시보드", "", Dashboard),
            new("staff", "인력", "", Staff),
            new("contractors", "외주", "", Contractors),
            new("hiring", "채용 판단", "", Hiring),
            new("finance", "자금", "", Finance),
            new("compliance", "일정·신고", "", Compliance),
            new("guide", "사용법", "", Guide, startsGroup: true),
            new("file", "파일", "", Files),
            new("settings", "설정", "", Settings),
        };

        NavigateCommand = new RelayCommand<string>(Navigate);
        NewFileCommand = Files.NewFileCommand;
        OpenFileCommand = Files.OpenFileCommand;
        SaveAsCommand = Files.SaveAsCommand;
        OpenMyFileCommand = Files.OpenMyFileCommand;

        _session.Saved += (_, _) => UpdateStatus();
        _session.FileChanged += (_, _) => OnFileChanged();
        _session.DataReplaced += (_, _) =>
        {
            foreach (var item in NavItems)
            {
                item.Page.OnDataReplaced();
            }

            UpdateStatus();
        };

        SelectedNav = NavItems[0];
        UpdateStatus();
    }

    public ObservableCollection<NavItem> NavItems { get; }

    public DashboardViewModel Dashboard { get; }
    public StaffViewModel Staff { get; }
    public ContractorsViewModel Contractors { get; }
    public HiringViewModel Hiring { get; }
    public FinanceViewModel Finance { get; }
    public ComplianceViewModel Compliance { get; }
    public TutorialViewModel Guide { get; }
    public FileViewModel Files { get; }
    public SettingsViewModel Settings { get; }

    public RelayCommand<string> NavigateCommand { get; }

    public RelayCommand NewFileCommand { get; }

    public RelayCommand OpenFileCommand { get; }

    public RelayCommand SaveAsCommand { get; }

    public RelayCommand OpenMyFileCommand { get; }

    public NavItem? SelectedNav
    {
        get => _selectedNav;
        set
        {
            // Ctrl+클릭으로 선택이 풀려도 지금 화면을 유지하고, 목록의 선택 표시를 되돌립니다.
            if (value is null)
            {
                OnPropertyChanged();
                return;
            }

            if (SetProperty(ref _selectedNav, value))
            {
                value.Page.Refresh();
                OnPropertyChanged(nameof(CurrentPage));
            }
        }
    }

    public PageViewModel? CurrentPage => _selectedNav?.Page;

    /// <summary>왼쪽 위에 보이는 이름: 회사 이름, 없으면 파일 이름.</summary>
    public string CompanyName => string.IsNullOrWhiteSpace(_session.Settings.CompanyName)
        ? Path.GetFileNameWithoutExtension(_session.FileName)
        : _session.Settings.CompanyName;

    public string WindowTitle => _session.IsExampleFile
        ? "예시 파일 - StudioOps"
        : $"{Path.GetFileNameWithoutExtension(_session.FileName)} - StudioOps";

    public string FileName => _session.FileName;

    public string DataFilePath => _session.DataFilePath;

    public bool IsExample => _session.IsExampleFile;

    public bool SaveFailed => _session.HasUnsavedChanges;

    public string TodayText => Fmt.DateWithDay(_session.Today);

    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    /// <summary>"contractors" 또는 "contractors:orders"처럼 화면(과 그 안의 탭)으로 이동합니다.</summary>
    public void Navigate(string? key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return;
        }

        var parts = key.Split(':', 2);
        var target = NavItems.FirstOrDefault(n => n.Key == parts[0]);
        if (target is null)
        {
            return;
        }

        if (parts.Length == 2)
        {
            target.Page.ShowSection(parts[1]);
        }

        SelectedNav = target;
    }

    /// <summary>창으로 돌아왔을 때: 다른 곳에서 파일이 바뀌었는지 확인합니다.</summary>
    public void CheckExternalChanges() => _session.CheckExternalChanges();

    /// <summary>창을 닫아도 되는지(저장하지 못한 변경이 있으면 물음).</summary>
    public bool ConfirmExit() => _session.ConfirmExit();

    /// <summary>창에 끌어다 놓은 파일을 엽니다.</summary>
    public void OpenDroppedFile(string path)
    {
        if (_session.OpenFile(path))
        {
            Navigate("dashboard");
        }
    }

    private void OnFileChanged()
    {
        OnPropertiesChanged(nameof(WindowTitle), nameof(FileName), nameof(DataFilePath), nameof(IsExample));
        CurrentPage?.Refresh();
    }

    private void UpdateStatus()
    {
        StatusText = _session.HasUnsavedChanges
            ? $"{_session.LastMessage} — 파일에 저장되지 않은 내용이 있습니다 ([파일] 화면에서 다른 위치에 저장할 수 있습니다)"
            : _session.LastSavedAt is { } at
                ? $"{_session.LastMessage} · {at:HH:mm:ss} 저장됨"
                : string.IsNullOrEmpty(_session.LastMessage)
                    ? "자동 저장 · 바꾼 내용은 바로 파일에 저장됩니다"
                    : _session.LastMessage;
        OnPropertiesChanged(nameof(CompanyName), nameof(SaveFailed), nameof(WindowTitle), nameof(IsExample));
    }
}
