using System.Collections.ObjectModel;
using StudioOps.ViewModels.Infrastructure;

namespace StudioOps.ViewModels;

public sealed class MainViewModel : ObservableObject, IDisposable
{
    private readonly StudioSession _session;
    private readonly EventHandler _onSaved;
    private readonly EventHandler _onFileChanged;
    private readonly EventHandler _onDataReplaced;
    private NavItem? _selectedNav;
    private string _statusText = "";
    private bool _disposed;

    public MainViewModel(StudioSession session)
    {
        _session = session;

        Dashboard = new DashboardViewModel(session);
        Projects = new ProjectsViewModel(session);
        Org = new OrgViewModel(session);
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
            new("dashboard", L.T("대시보드"), "", Dashboard),
            new("projects", L.T("프로젝트"), "", Projects),
            new("org", L.T("조직·할 일"), "", Org),
            new("staff", L.T("인력"), "", Staff),
            new("contractors", L.T("외주"), "", Contractors),
            new("hiring", L.T("채용 판단"), "", Hiring),
            new("finance", L.T("자금"), "", Finance),
            new("compliance", L.T("일정·신고"), "", Compliance),
            new("guide", L.T("사용법"), "", Guide, startsGroup: true),
            new("file", L.T("파일"), "", Files),
            new("settings", L.T("설정"), "", Settings),
        };

        NavigateCommand = new RelayCommand<string>(Navigate);
        NewFileCommand = Files.NewFileCommand;
        OpenFileCommand = Files.OpenFileCommand;
        SaveAsCommand = Files.SaveAsCommand;
        OpenMyFileCommand = Files.OpenMyFileCommand;

        LanguageOptions = L.All.Select(l => new Option<AppLanguage>(l, L.NativeName(l))).ToList();
        SetLanguageCommand = new RelayCommand<string>(code =>
        {
            if (L.FromCode(code) is { } language)
            {
                _session.ChangeLanguage(language);
            }
        });

        _onSaved = (_, _) => UpdateStatus();
        _onFileChanged = (_, _) => OnFileChanged();
        _onDataReplaced = (_, _) =>
        {
            foreach (var item in NavItems)
            {
                item.Page.OnDataReplaced();
            }

            UpdateStatus();
        };
        _session.Saved += _onSaved;
        _session.FileChanged += _onFileChanged;
        _session.DataReplaced += _onDataReplaced;

        SelectedNav = NavItems[0];
        UpdateStatus();
    }

    public ObservableCollection<NavItem> NavItems { get; }

    public DashboardViewModel Dashboard { get; }
    public ProjectsViewModel Projects { get; }
    public OrgViewModel Org { get; }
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

    /// <summary>왼쪽 아래 언어 고르기(한국어 · English). 언어 이름은 늘 그 언어로 보입니다.</summary>
    public IReadOnlyList<Option<AppLanguage>> LanguageOptions { get; }

    /// <summary>"ko" 또는 "en".</summary>
    public RelayCommand<string> SetLanguageCommand { get; }

    public bool IsKorean => !L.IsEnglish;

    public bool IsEnglish => L.IsEnglish;

    /// <summary>지금 보고 있는 화면의 키(dashboard, projects, …).</summary>
    public string? CurrentKey => _selectedNav?.Key;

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
        ? L.T("예시 파일 - StudioOps")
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

    /// <summary>
    /// 언어를 바꾼 뒤: 같은 파일·같은 화면으로 화면 상태를 새 언어로 다시 만들고, 이 인스턴스는 정리합니다.
    /// 화면의 모든 글자(목록·콤보박스 항목 포함)가 새 언어로 다시 계산됩니다.
    /// </summary>
    public MainViewModel Recreate()
    {
        var next = new MainViewModel(_session);
        next.Navigate(CurrentKey);
        Dispose();
        return next;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _session.Saved -= _onSaved;
        _session.FileChanged -= _onFileChanged;
        _session.DataReplaced -= _onDataReplaced;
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
            ? L.F("{0} — 파일에 저장되지 않은 내용이 있습니다 ([파일] 화면에서 다른 위치에 저장할 수 있습니다)", _session.LastMessage)
            : _session.LastSavedAt is { } at
                ? L.F("{0} · {1:HH:mm:ss} 저장됨", _session.LastMessage, at)
                : string.IsNullOrEmpty(_session.LastMessage)
                    ? L.T("자동 저장 · 바꾼 내용은 바로 파일에 저장됩니다")
                    : _session.LastMessage;
        OnPropertiesChanged(nameof(CompanyName), nameof(SaveFailed), nameof(WindowTitle), nameof(IsExample));
    }
}
