using System.Collections.ObjectModel;
using StudioOps.Core.Models;
using StudioOps.Core.Services;
using StudioOps.ViewModels.Infrastructure;

namespace StudioOps.ViewModels;

/// <summary>자금 배정 탭의 프로젝트 한 줄: 배정·쓴 돈·남은 돈·월 예산.</summary>
public sealed class ProjectFundingRow
{
    public ProjectFundingRow(ProjectFunding funding, int shade)
    {
        Model = funding.Project;
        Shade = shade;
        Name = funding.Project.IsClosed ? L.F("{0} (종료)", funding.Project.Name) : funding.Project.Name;
        HasAllocation = funding.HasAllocation;
        AllocatedText = funding.HasAllocation ? Fmt.Man(funding.Allocated) : L.T("배정 없음");
        SpentText = Fmt.Man(funding.Spent);
        RemainingText = !funding.HasAllocation ? "—" : funding.IsOver ? L.F("{0} 초과", Fmt.Man(-funding.Remaining)) : Fmt.Man(funding.Remaining);
        UsageText = funding.Usage is { } usage ? $"{usage * 100:0}%" : "";
        UsageRatio = funding.Usage is { } ratio ? (double)Math.Min(1m, ratio) : 0;
        IsOver = funding.IsOver;
        IsNear = funding.IsNear;

        // 좁은 칸이라 '원'을 빼고 만 단위로: 152만 / 200만.
        static string Short(decimal value) => L.IsEnglish ? Fmt.Man(value) : Fmt.Man(value).Replace(" 원", "", StringComparison.Ordinal); // loc:skip (한국어 단위만 뺌)
        MonthlyText = funding.MonthlyBudget is { } budget
            ? $"{Short(funding.ThisMonth)} / {Short(budget)}"
            : L.F("{0} / 없음", Short(funding.ThisMonth));
        IsOverMonthly = funding.IsOverMonthly;
    }

    public Project Model { get; }
    public Guid Id => Model.Id;
    public int Shade { get; }
    public string Name { get; }
    public bool HasAllocation { get; }
    public string AllocatedText { get; }
    public string SpentText { get; }
    public string RemainingText { get; }
    public string UsageText { get; }
    public double UsageRatio { get; }
    public bool IsOver { get; }
    public bool IsNear { get; }

    /// <summary>이번 달 비용 / 월 예산.</summary>
    public string MonthlyText { get; }

    public bool IsOverMonthly { get; }
}

/// <summary>자금 출처 한 줄.</summary>
public sealed class FundingSourceRow
{
    public FundingSourceRow(FundingStatus status, StudioData data, DateOnly today)
    {
        var source = status.Source;
        Model = source;
        KindLabel = DisplayNames.Of(source.Kind);
        AmountText = Fmt.Man(source.Amount);
        IsPending = source.ReceivedDate > today;
        DateText = Fmt.Date(source.ReceivedDate) + (IsPending ? L.T(" (예정)") : "");
        AllocatedText = Fmt.Man(status.Allocated);
        IsOverAllocated = status.IsOverAllocated;
        UnallocatedText = status.IsOverAllocated ? L.F("{0} 초과", Fmt.Man(-status.Unallocated)) : Fmt.Man(status.Unallocated);
        UseByText = source.UseBy is { } useBy ? $"{Fmt.Date(useBy)} ({Fmt.DDay(useBy, today)})" : "";
        IsUseBySoon = source.UseBy is { } soon && soon >= today && soon.DayNumber - today.DayNumber <= ResourcePool.UseByAlertDays;
        IsExpired = source.UseBy is { } expired && expired < today;
        SharesText = status.Shares.Count == 0
            ? L.T("아직 배정하지 않음")
            : string.Join(", ", status.Shares.Select(s => $"{data.FindProject(s.ProjectId)?.Name} {Fmt.Man(s.Amount)}"));
    }

    public FundingSource Model { get; }
    public Guid Id => Model.Id;
    public string Name => Model.Name;
    public string KindLabel { get; }
    public string AmountText { get; }
    public decimal Amount => Model.Amount;
    public string DateText { get; }
    public bool IsPending { get; }
    public string AllocatedText { get; }
    public string UnallocatedText { get; }
    public bool IsOverAllocated { get; }
    public string UseByText { get; }
    public bool IsUseBySoon { get; }
    public bool IsExpired { get; }
    public string SharesText { get; }
}

/// <summary>자금 배정 기록 편집 칸.</summary>
public sealed class AllocationEditor : ObservableObject
{
    private Guid? _editingId;
    private Option<Guid?>? _project;
    private bool _isWithdrawal;
    private string _amountText = "";
    private Option<Guid?>? _source;
    private DateTime? _date;
    private string _note = "";
    private string _error = "";

    public ObservableCollection<Option<Guid?>> ProjectOptions { get; } = new();

    public ObservableCollection<Option<Guid?>> SourceOptions { get; } = new();

    public Guid? EditingId => _editingId;

    public bool IsNew => _editingId is null;

    public string Header => IsNew ? L.T("자금 배정하기") : L.T("배정 기록 고치기");

    public Option<Guid?>? SelectedProject
    {
        get => _project;
        set
        {
            if (value is not null)
            {
                SetProperty(ref _project, value);
            }
        }
    }

    public bool IsWithdrawal
    {
        get => _isWithdrawal;
        set
        {
            if (SetProperty(ref _isWithdrawal, value))
            {
                OnPropertyChanged(nameof(IsDeposit));
            }
        }
    }

    public bool IsDeposit { get => !_isWithdrawal; set => IsWithdrawal = !value; }

    public string AmountText { get => _amountText; set => SetProperty(ref _amountText, value); }

    public Option<Guid?>? SelectedSource
    {
        get => _source;
        set
        {
            if (value is not null)
            {
                SetProperty(ref _source, value);
            }
        }
    }

    public DateTime? Date { get => _date; set => SetProperty(ref _date, value); }

    public string Note { get => _note; set => SetProperty(ref _note, value); }

    public string Error { get => _error; set => SetProperty(ref _error, value); }

    /// <summary>프로젝트·출처 목록을 다시 채웁니다(고른 값은 남김).</summary>
    public void SetOptions(StudioData data, Guid? keepProject, Guid? keepSource)
    {
        SelectedProject = Pickers.Replace(ProjectOptions, Pickers.Projects(data, L.T("프로젝트를 고르세요"), keepProject), keepProject);
        var sources = new List<Option<Guid?>> { new(null, L.T("회사 현금")) };
        sources.AddRange(ResourcePool.Sources(data)
            .OrderByDescending(s => s.Source.ReceivedDate)
            .Select(s => new Option<Guid?>(s.Source.Id, L.F("{0} · 남은 {1}", s.Source.Name, Fmt.Man(Math.Max(0, s.Unallocated))))));
        SelectedSource = Pickers.Replace(SourceOptions, sources, keepSource);
    }

    public void Load(StudioData data, CapitalAllocation? allocation, Guid? projectId, Guid? sourceId, DateOnly today)
    {
        _editingId = allocation?.Id;
        SetOptions(data, allocation?.ProjectId ?? projectId, allocation?.SourceId ?? sourceId);
        IsWithdrawal = allocation?.Amount < 0;
        AmountText = allocation is null ? "" : Fmt.MoneyInput(Math.Abs(allocation.Amount));
        Date = InputParser.ToDateTime(allocation?.Date ?? today);
        Note = allocation?.Note ?? "";
        Error = "";
        OnPropertiesChanged(nameof(IsNew), nameof(Header), nameof(EditingId));
    }

    public bool TryRead(StudioData data, out Project? project, out decimal signedAmount, out FundingSource? source, out DateOnly date)
    {
        project = data.FindProject(SelectedProject?.Value);
        source = data.FindFundingSource(SelectedSource?.Value);
        signedAmount = 0;
        date = default;
        string? error = null;
        if (project is null)
        {
            error = SelectedProject?.Value is null ? L.T("프로젝트를 고르세요.") : L.T("고른 프로젝트가 지워졌습니다. 다시 고르세요.");
        }
        else if (!InputParser.TryParseMoney(AmountText, out var amount) || amount <= 0)
        {
            error = L.T("금액을 숫자로 입력하세요. 예: 5천만");
        }
        else if (SelectedSource?.Value is not null && source is null)
        {
            error = L.T("고른 자금 출처가 지워졌습니다. 다시 고르세요.");
        }
        else if (InputParser.ToDateOnly(Date) is not { } picked)
        {
            error = L.T("배정한 날을 입력하세요.");
        }
        else
        {
            signedAmount = IsWithdrawal ? -amount : amount;
            date = picked;
        }

        Error = error ?? "";
        return error is null;
    }
}

/// <summary>자금 출처 편집 칸.</summary>
public sealed class FundingSourceEditor : ObservableObject
{
    private Guid? _editingId;
    private string _name = "";
    private Option<FundingKind> _kind = Options.Find(Options.FundingKinds, FundingKind.Investment);
    private string _amountText = "";
    private DateTime? _receivedDate;
    private DateTime? _useBy;
    private string _note = "";
    private string _error = "";

    public IReadOnlyList<Option<FundingKind>> KindOptions => Options.FundingKinds;

    public Guid? EditingId => _editingId;

    public bool IsNew => _editingId is null;

    public string Header => IsNew ? L.T("새 자금 출처") : L.T("자금 출처 고치기");

    public string Name { get => _name; set => SetProperty(ref _name, value); }

    public Option<FundingKind> SelectedKind
    {
        get => _kind;
        set
        {
            if (value is not null && SetProperty(ref _kind, value))
            {
                OnPropertyChanged(nameof(KindHelp));
            }
        }
    }

    public string KindHelp => _kind.Value switch
    {
        FundingKind.Investment => L.T("엔젤·VC 투자금. 투자 계약에 정한 용도가 있으면 메모에 적어 두세요."),
        FundingKind.Grant => L.T("정부·기관 지원사업의 지원금. 협약 기간을 사용 기한으로 넣으면 30일 전부터 알립니다. 정산에 쓸 수 있는 비용 항목을 확인하세요."),
        FundingKind.PublisherAdvance => L.T("퍼블리셔가 먼저 준 개발비(선급금). 보통 그 게임 매출에서 먼저 회수하므로 해당 프로젝트에 배정하세요."),
        FundingKind.Loan => L.T("대출금. 매달 갚는 돈은 [자금]의 고정비로, 갚을 날과 이자는 메모에 적어 두세요."),
        FundingKind.OwnCapital => L.T("대표가 회사에 넣은 돈(자본금·출자금)."),
        _ => L.T("그 밖에 들어온 돈."),
    };

    public string AmountText { get => _amountText; set => SetProperty(ref _amountText, value); }

    public DateTime? ReceivedDate { get => _receivedDate; set => SetProperty(ref _receivedDate, value); }

    public DateTime? UseBy { get => _useBy; set => SetProperty(ref _useBy, value); }

    public string Note { get => _note; set => SetProperty(ref _note, value); }

    public string Error { get => _error; set => SetProperty(ref _error, value); }

    /// <summary>이 출처에서 어느 프로젝트에 얼마를 배정했는지.</summary>
    public string SharesText { get; private set; } = "";

    public void Load(FundingSource? source, StudioData data, DateOnly today)
    {
        _editingId = source?.Id;
        Name = source?.Name ?? "";
        SelectedKind = Options.Find(Options.FundingKinds, source?.Kind ?? FundingKind.Investment);
        AmountText = source is null ? "" : Fmt.MoneyInput(source.Amount);
        ReceivedDate = InputParser.ToDateTime(source?.ReceivedDate ?? today);
        UseBy = InputParser.ToDateTime(source?.UseBy);
        Note = source?.Note ?? "";
        Error = "";
        RefreshShares(data);
        OnPropertiesChanged(nameof(IsNew), nameof(Header), nameof(EditingId), nameof(KindHelp));
    }

    /// <summary>배정 현황 글만 새로 씁니다(쓰던 입력은 그대로).</summary>
    public void RefreshShares(StudioData data)
    {
        if (data.FindFundingSource(_editingId) is not { } source)
        {
            SharesText = L.T("저장한 뒤 [이 출처에서 배정]으로 프로젝트에 나눠 주세요.");
        }
        else
        {
            var status = ResourcePool.Source(data, source);
            SharesText = status.Shares.Count == 0
                ? L.T("아직 어느 프로젝트에도 배정하지 않았습니다.")
                : string.Join(", ", status.Shares.Select(s => $"{data.FindProject(s.ProjectId)?.Name} {Fmt.Man(s.Amount)}")) +
                  (status.IsOverAllocated ? L.F(" — {0} 넘게 배정", Fmt.Man(-status.Unallocated)) : L.F(" — 남은 돈 {0}", Fmt.Man(status.Unallocated)));
        }

        OnPropertyChanged(nameof(SharesText));
    }

    public bool TryApply(FundingSource target)
    {
        string? error = null;
        decimal amount = 0;
        var received = InputParser.ToDateOnly(ReceivedDate);
        var useBy = InputParser.ToDateOnly(UseBy);
        if (string.IsNullOrWhiteSpace(Name))
        {
            error = L.T("이름을 입력하세요. 예: 시드 투자(엔젤), 콘텐츠 제작 지원사업");
        }
        else if (!InputParser.TryParseMoney(AmountText, out amount) || amount <= 0)
        {
            error = L.T("금액을 숫자로 입력하세요. 예: 1억");
        }
        else if (received is null)
        {
            error = L.T("들어온 날(예정이면 들어올 날)을 입력하세요.");
        }
        else if (useBy is { } u && u < received)
        {
            error = L.T("사용 기한이 들어온 날보다 빠릅니다.");
        }

        if (error is not null)
        {
            Error = error;
            return false;
        }

        target.Name = Name.Trim();
        target.Kind = SelectedKind.Value;
        target.Amount = amount;
        target.ReceivedDate = received!.Value;
        target.UseBy = useBy;
        target.Note = Note.Trim();
        Error = "";
        return true;
    }
}

/// <summary>
/// 프로젝트 화면의 '자금 배정' 탭: 회사 현금과 자금 출처(투자금·지원금·선급금)를 프로젝트에 나눠 주고,
/// 배정·쓴 돈·남은 돈, 월 예산과 이번 달 비용, 아직 배정하지 않은 돈을 봅니다.
/// </summary>
public sealed class CapitalViewModel : ProjectSection
{
    public const int ModeAllocation = 0;
    public const int ModeSource = 1;

    public const int ListProjects = 0;
    public const int ListSources = 1;
    public const int ListAllocations = 2;

    private readonly Action<Guid> _openProject;
    private bool _suppress;
    private int _editorMode;
    private int _listMode;
    private ProjectFundingRow? _selectedProjectRow;
    private FundingSourceRow? _selectedSourceRow;
    private CapitalRow? _selectedAllocationRow;

    public CapitalViewModel(StudioSession session, Action refreshAll, Action<Guid> openProject) : base(session, refreshAll)
    {
        _openProject = openProject;
        NewAllocationCommand = new RelayCommand(() =>
        {
            if (_listMode == ListSources)
            {
                ListMode = ListProjects;
            }

            NewAllocation(null, null);
        });
        SaveAllocationCommand = new RelayCommand(SaveAllocation);
        DeleteAllocationCommand = new RelayCommand(DeleteAllocation, () => !AllocationEditor.IsNew);
        NewSourceCommand = new RelayCommand(() =>
        {
            ListMode = ListSources;
            NewSource();
        });
        SaveSourceCommand = new RelayCommand(SaveSource);
        DeleteSourceCommand = new RelayCommand(DeleteSource, () => !SourceEditor.IsNew);
        AllocateFromSourceCommand = new RelayCommand(
            () =>
            {
                var source = SourceEditor.EditingId;
                ListMode = ListProjects;
                NewAllocation(null, source);
            },
            () => !SourceEditor.IsNew);
        OpenProjectCommand = new RelayCommand<ProjectFundingRow>(row =>
        {
            if (row is not null)
            {
                _openProject(row.Id);
            }
        });
        AllocationEditor.Load(session.Data, null, null, null, session.Today);
        SourceEditor.Load(null, session.Data, session.Today);
    }

    public ObservableCollection<KpiTile> Tiles { get; } = new();

    public ObservableCollection<ProjectFundingRow> ProjectRows { get; } = new();

    public bool HasProjectRows => ProjectRows.Count > 0;

    public ObservableCollection<FundingSourceRow> SourceRows { get; } = new();

    public bool HasSourceRows => SourceRows.Count > 0;

    public ObservableCollection<CapitalRow> AllocationRows { get; } = new();

    public bool HasAllocationRows => AllocationRows.Count > 0;

    public ProjectFundingRow? SelectedProjectRow
    {
        get => _selectedProjectRow;
        set
        {
            if (!SetProperty(ref _selectedProjectRow, value) || _suppress || value is null)
            {
                return;
            }

            NewAllocation(value.Id, null);
        }
    }

    public FundingSourceRow? SelectedSourceRow
    {
        get => _selectedSourceRow;
        set
        {
            if (!SetProperty(ref _selectedSourceRow, value) || _suppress || value is null)
            {
                return;
            }

            SourceEditor.Load(value.Model, Session.Data, Session.Today);
            EditorMode = ModeSource;
            ClearSelection(source: false);
            RaiseCommands();
        }
    }

    public CapitalRow? SelectedAllocationRow
    {
        get => _selectedAllocationRow;
        set
        {
            if (!SetProperty(ref _selectedAllocationRow, value) || _suppress || value is null)
            {
                return;
            }

            AllocationEditor.Load(Session.Data, value.Model, null, null, Session.Today);
            EditorMode = ModeAllocation;
            ClearSelection(allocation: false);
            RaiseCommands();
        }
    }

    // ── 왼쪽 목록: 프로젝트별 / 자금 출처 / 배정 기록 ────────────────

    public int ListMode
    {
        get => _listMode;
        set
        {
            if (value is < ListProjects or > ListAllocations || !SetProperty(ref _listMode, value))
            {
                return;
            }

            OnPropertiesChanged(nameof(IsProjectList), nameof(IsSourceList), nameof(IsAllocationList));

            // 오른쪽 칸은 목록에 맞춰: 자금 출처 목록이면 출처 칸, 아니면 배정 칸.
            EditorMode = value == ListSources ? ModeSource : ModeAllocation;
        }
    }

    public bool IsProjectList { get => _listMode == ListProjects; set => PickList(value, ListProjects); }

    public bool IsSourceList { get => _listMode == ListSources; set => PickList(value, ListSources); }

    public bool IsAllocationList { get => _listMode == ListAllocations; set => PickList(value, ListAllocations); }

    public string SourcesLabel => SourceRows.Count == 0 ? L.T("자금 출처") : L.F("자금 출처 {0}", SourceRows.Count);

    public string AllocationsLabel => AllocationRows.Count == 0 ? L.T("배정 기록") : L.F("배정 기록 {0}", AllocationRows.Count);

    // ── 오른쪽 칸 ───────────────────────────────────────────────────

    public int EditorMode
    {
        get => _editorMode;
        set
        {
            if (value is ModeAllocation or ModeSource && SetProperty(ref _editorMode, value))
            {
                OnPropertiesChanged(nameof(IsAllocationMode), nameof(IsSourceMode));
            }
        }
    }

    public bool IsAllocationMode
    {
        get => _editorMode == ModeAllocation;
        set
        {
            if (value)
            {
                EditorMode = ModeAllocation;
            }
        }
    }

    public bool IsSourceMode
    {
        get => _editorMode == ModeSource;
        set
        {
            if (value)
            {
                EditorMode = ModeSource;
            }
        }
    }

    public AllocationEditor AllocationEditor { get; } = new();

    public FundingSourceEditor SourceEditor { get; } = new();

    public RelayCommand NewAllocationCommand { get; }

    public RelayCommand SaveAllocationCommand { get; }

    public RelayCommand DeleteAllocationCommand { get; }

    public RelayCommand NewSourceCommand { get; }

    public RelayCommand SaveSourceCommand { get; }

    public RelayCommand DeleteSourceCommand { get; }

    /// <summary>고치는 중인 자금 출처에서 새 배정을 씁니다.</summary>
    public RelayCommand AllocateFromSourceCommand { get; }

    /// <summary>프로젝트 상세(자원 배정)로 갑니다.</summary>
    public RelayCommand<ProjectFundingRow> OpenProjectCommand { get; }

    // ── 그리기 ──────────────────────────────────────────────────────

    public void Build()
    {
        var data = Session.Data;
        var today = Session.Today;
        var pool = ResourcePool.Capital(data, today);
        var sources = ResourcePool.Sources(data);
        var active = pool.Projects.Where(p => !p.Project.IsClosed).ToList();

        Tiles.Clear();
        Tiles.Add(new KpiTile(
            L.T("회사 현금"),
            pool.Cash is { } cash ? Fmt.Man(cash) : L.T("기록 없음"),
            pool.CashDate is { } date ? L.F("{0} 잔고 기록", Fmt.Date(date)) : L.T("[자금]에서 현금 잔고를 기록하세요")));
        Tiles.Add(new KpiTile(
            L.T("배정하고 아직 안 쓴 돈"),
            Fmt.Man(pool.Committed),
            L.F("진행 중 프로젝트 {0}개에 배정 {1}", active.Count(p => p.HasAllocation), Fmt.Man(pool.TotalAllocated))));
        Tiles.Add(new KpiTile(
            L.T("배정 안 한 돈"),
            pool.Free is { } free ? Fmt.Man(free) : "—",
            pool.Free is null ? L.T("현금 잔고 기록이 있어야 계산합니다") : pool.Free < 0 ? L.T("배정한 돈이 현금보다 많습니다") : L.T("새 프로젝트나 여유 자금으로 쓸 수 있는 돈"),
            pool.Free is null ? Tone.Neutral : pool.Free < 0 ? Tone.Critical : Tone.Good));
        Tiles.Add(new KpiTile(
            L.T("자금 출처"),
            sources.Count == 0 ? L.T("없음") : Fmt.Man(sources.Sum(s => s.Source.Amount)),
            sources.Count == 0
                ? L.T("투자금·지원금·선급금을 넣으면 어느 게임용인지 나눠 봅니다")
                : L.F("{0}건 · 배정 {1} · 남은 {2}", sources.Count, Fmt.Man(sources.Sum(s => s.Allocated)), Fmt.Man(sources.Sum(s => Math.Max(0, s.Unallocated)))),
            sources.Any(s => s.IsOverAllocated) ? Tone.Warning : Tone.Neutral));

        var shades = Pickers.OrderedProjects(data).Select((p, i) => (p.Id, i)).ToDictionary(x => x.Id, x => x.i % 5);
        _suppress = true;
        try
        {
            ProjectRows.Clear();
            foreach (var project in Pickers.OrderedProjects(data))
            {
                ProjectRows.Add(new ProjectFundingRow(pool.Projects.Single(p => p.Project.Id == project.Id), shades[project.Id]));
            }

            SourceRows.Clear();
            foreach (var status in sources.OrderByDescending(s => s.Source.ReceivedDate).ThenBy(s => s.Source.Name, StringComparer.CurrentCulture))
            {
                SourceRows.Add(new FundingSourceRow(status, data, today));
            }

            AllocationRows.Clear();
            foreach (var a in data.CapitalAllocations.OrderByDescending(a => a.Date).ThenBy(a => data.FindProject(a.ProjectId)?.Name))
            {
                AllocationRows.Add(new CapitalRow(a, data));
            }

            SelectedProjectRow = null;
            SelectedSourceRow = _editorMode == ModeSource && SourceEditor.EditingId is { } sid ? SourceRows.FirstOrDefault(r => r.Id == sid) : null;
            SelectedAllocationRow = _editorMode == ModeAllocation && AllocationEditor.EditingId is { } aid
                ? AllocationRows.FirstOrDefault(r => r.Id == aid)
                : null;
        }
        finally
        {
            _suppress = false;
        }

        // 고치던 기록이 지워졌으면 새로 쓰기 칸으로, 아니면 목록(프로젝트·출처의 남은 돈)만 새로.
        if (AllocationEditor.EditingId is { } editing && data.CapitalAllocations.All(a => a.Id != editing))
        {
            AllocationEditor.Load(data, null, null, null, today);
        }
        else
        {
            AllocationEditor.SetOptions(data, AllocationEditor.SelectedProject?.Value, AllocationEditor.SelectedSource?.Value);
        }

        if (SourceEditor.EditingId is { } sourceId && data.FindFundingSource(sourceId) is null)
        {
            SourceEditor.Load(null, data, today);
        }
        else
        {
            SourceEditor.RefreshShares(data);
        }

        OnPropertiesChanged(
            nameof(HasProjectRows), nameof(HasSourceRows), nameof(HasAllocationRows), nameof(SourcesLabel), nameof(AllocationsLabel));
        RaiseCommands();
    }

    /// <summary>파일이 통째로 바뀌었을 때: 편집 칸을 비웁니다.</summary>
    public void Reset()
    {
        ListMode = ListProjects;
        EditorMode = ModeAllocation;
        AllocationEditor.Load(Session.Data, null, null, null, Session.Today);
        SourceEditor.Load(null, Session.Data, Session.Today);
    }

    private void NewAllocation(Guid? projectId, Guid? sourceId)
    {
        AllocationEditor.Load(Session.Data, null, projectId, sourceId, Session.Today);
        EditorMode = ModeAllocation;
        ClearSelection();
        RaiseCommands();
    }

    private void NewSource()
    {
        SourceEditor.Load(null, Session.Data, Session.Today);
        EditorMode = ModeSource;
        ClearSelection();
        RaiseCommands();
    }

    private void SaveAllocation()
    {
        var data = Session.Data;
        var today = Session.Today;
        if (!AllocationEditor.TryRead(data, out var project, out var signed, out var source, out var date))
        {
            return;
        }

        var existing = data.CapitalAllocations.FirstOrDefault(a => a.Id == AllocationEditor.EditingId);
        if (!CapitalChecks.Confirm(data, today, Dialogs, project!, signed, source, existing, out var error))
        {
            AllocationEditor.Error = error;
            return;
        }

        var target = existing ?? new CapitalAllocation();
        target.ProjectId = project!.Id;
        target.Date = date;
        target.Amount = signed;
        target.SourceId = source?.Id;
        target.Note = AllocationEditor.Note.Trim();
        if (existing is null)
        {
            data.CapitalAllocations.Add(target);
        }

        var from = source?.Name ?? L.T("회사 현금");
        var message = existing is not null
            ? signed < 0
                ? L.F("자금 배정 수정: {0} 회수 {1}", project.Name, Fmt.Money(-signed))
                : L.F("자금 배정 수정: {0} {1}", project.Name, Fmt.Money(signed))
            : signed < 0
                ? L.F("자금 회수: {0} {1} → {2}", project.Name, Fmt.Money(-signed), from)
                : L.F("자금 배정: {0} → {1} {2}", from, project.Name, Fmt.Money(signed));
        if (!Commit(message))
        {
            return;
        }

        AllocationEditor.Load(data, target, null, null, today);
        RefreshAll();
    }

    private void DeleteAllocation()
    {
        var data = Session.Data;
        var target = data.CapitalAllocations.FirstOrDefault(a => a.Id == AllocationEditor.EditingId);
        if (target is null)
        {
            return;
        }

        var row = new CapitalRow(target, data);
        if (!Dialogs.Confirm(
                L.F("{0} {1} {2} ({3}) 배정 기록을 지울까요?\n배정을 줄이려면 지우지 말고 '회수'로 기록해도 됩니다.", row.DateText, row.ProjectName, row.AmountText, row.SourceText),
                L.T("자금 배정 삭제"),
                defaultNo: true))
        {
            return;
        }

        data.CapitalAllocations.Remove(target);
        if (!Commit(L.F("자금 배정 기록 삭제: {0} {1}", row.ProjectName, row.AmountText)))
        {
            return;
        }

        AllocationEditor.Load(data, null, null, null, Session.Today);
        RefreshAll();
    }

    private void SaveSource()
    {
        var data = Session.Data;
        var target = data.FindFundingSource(SourceEditor.EditingId);
        var isNew = target is null;
        target ??= new FundingSource();
        if (!SourceEditor.TryApply(target))
        {
            return;
        }

        if (isNew)
        {
            data.FundingSources.Add(target);
        }

        if (!Commit(isNew ? L.F("자금 출처 추가: {0} {1}", target.Name, Fmt.Money(target.Amount)) : L.F("자금 출처 수정: {0}", target.Name)))
        {
            return;
        }

        SourceEditor.Load(target, data, Session.Today);
        EditorMode = ModeSource;
        RefreshAll();
    }

    private void DeleteSource()
    {
        var data = Session.Data;
        var target = data.FindFundingSource(SourceEditor.EditingId);
        if (target is null)
        {
            return;
        }

        var used = data.CapitalAllocations.Where(a => a.SourceId == target.Id).ToList();
        var detail = used.Count == 0
            ? ""
            : L.F("\n이 출처에서 배정한 {0}건(합계 {1})은 '회사 현금에서 배정'으로 바뀝니다.", used.Count, Fmt.Money(used.Sum(a => a.Amount)));
        if (!Dialogs.Confirm(L.F("'{0}' 자금 출처를 지울까요?{1}", target.Name, detail), L.T("자금 출처 삭제"), defaultNo: true))
        {
            return;
        }

        DataLinks.RemoveFundingSource(data, target);
        if (!Commit(L.F("자금 출처 삭제: {0}", target.Name)))
        {
            return;
        }

        SourceEditor.Load(null, data, Session.Today);
        RefreshAll();
    }

    private void PickList(bool isChecked, int list)
    {
        if (isChecked)
        {
            ListMode = list;
        }
    }

    private void ClearSelection(bool project = true, bool source = true, bool allocation = true)
    {
        _suppress = true;
        try
        {
            if (project)
            {
                SelectedProjectRow = null;
            }

            if (source)
            {
                SelectedSourceRow = null;
            }

            if (allocation)
            {
                SelectedAllocationRow = null;
            }
        }
        finally
        {
            _suppress = false;
        }
    }

    private void RaiseCommands()
    {
        DeleteAllocationCommand.RaiseCanExecuteChanged();
        DeleteSourceCommand.RaiseCanExecuteChanged();
        AllocateFromSourceCommand.RaiseCanExecuteChanged();
    }
}
