using System.Collections.ObjectModel;
using StudioOps.Core.Models;
using StudioOps.Core.Services;
using StudioOps.ViewModels.Infrastructure;

namespace StudioOps.ViewModels;

/// <summary>장비·좌석 목록 한 줄.</summary>
public sealed class GearRow
{
    public GearRow(GearStatus status, StudioData data, DateOnly today)
    {
        var item = status.Item;
        Model = item;
        KindLabel = DisplayNames.Of(item.Kind);
        QuantityText = ProjectSection.Count(item.Kind, item.Quantity);
        AllocatedText = ProjectSection.Count(item.Kind, status.Allocated);
        IsOver = status.IsOver;
        FreeText = status.IsOver ? L.F("{0} 부족", ProjectSection.Count(item.Kind, -status.Free)) : ProjectSection.Count(item.Kind, status.Free);
        HasFree = status.Free > 0;
        var byProject = data.GearAllocations
            .Where(a => a.GearId == item.Id)
            .GroupBy(a => a.ProjectId)
            .Select(g => $"{data.FindProject(g.Key)?.Name} {g.Sum(a => a.Quantity)}")
            .ToList();
        ProjectsText = byProject.Count == 0 ? L.T("배정 안 함") : string.Join(", ", byProject);
        RenewalText = item.RenewalDate is { } renewal ? $"{Fmt.Date(renewal)} ({Fmt.DDay(renewal, today)})" : "";
        IsRenewalSoon = item.RenewalDate is { } soon && soon >= today && soon.DayNumber - today.DayNumber <= ResourcePool.RenewalAlertDays;
    }

    public GearItem Model { get; }
    public Guid Id => Model.Id;
    public string Name => Model.Name;
    public string KindLabel { get; }
    public string QuantityText { get; }
    public string AllocatedText { get; }
    public string FreeText { get; }
    public bool IsOver { get; }
    public bool HasFree { get; }
    public string ProjectsText { get; }
    public string RenewalText { get; }
    public bool IsRenewalSoon { get; }
}

/// <summary>장비·좌석 편집 칸.</summary>
public sealed class GearEditor : ObservableObject
{
    private Guid? _editingId;
    private string _name = "";
    private Option<GearKind> _kind = Options.Find(Options.GearKinds, GearKind.Computer);
    private string _quantityText = "1";
    private DateTime? _acquiredDate;
    private DateTime? _renewalDate;
    private string _note = "";
    private string _error = "";

    public IReadOnlyList<Option<GearKind>> KindOptions => Options.GearKinds;

    public Guid? EditingId => _editingId;

    public bool IsNew => _editingId is null;

    public string Header => IsNew ? L.T("새 장비·좌석") : L.T("장비·좌석 고치기");

    public string Name { get => _name; set => SetProperty(ref _name, value); }

    public Option<GearKind> SelectedKind
    {
        get => _kind;
        set
        {
            if (value is not null && SetProperty(ref _kind, value))
            {
                OnPropertiesChanged(nameof(QuantityLabel), nameof(KindHelp));
            }
        }
    }

    public string QuantityLabel => _kind.Value == GearKind.SoftwareSeat ? L.T("좌석 수") : L.T("가진 수량");

    public string KindHelp => _kind.Value switch
    {
        GearKind.SoftwareSeat => L.T("엔진·툴 라이선스는 좌석 수를 넣고 프로젝트(와 쓰는 사람)에 나눠 배정하세요. 갱신일을 넣으면 14일 전부터 알립니다. 요금은 [비용 기록]의 매달 나가는 돈으로 넣습니다."),
        GearKind.DevKit => L.T("콘솔 개발 키트는 보통 플랫폼 회사에서 빌리거나 사며 수가 적으니 어느 프로젝트가 쓰는지 정해 두세요. 반납일이 있으면 갱신일 칸에 넣으세요."),
        GearKind.TestDevice => L.T("모바일 테스트용 폰·태블릿. 기종은 이름이나 메모에 적으세요."),
        _ => L.T("산 값은 [비용 기록]의 한 번 낸 돈으로 넣습니다(프로젝트를 고르면 그 프로젝트 비용)."),
    };

    public string QuantityText { get => _quantityText; set => SetProperty(ref _quantityText, value); }

    public DateTime? AcquiredDate { get => _acquiredDate; set => SetProperty(ref _acquiredDate, value); }

    public DateTime? RenewalDate { get => _renewalDate; set => SetProperty(ref _renewalDate, value); }

    public string Note { get => _note; set => SetProperty(ref _note, value); }

    public string Error { get => _error; set => SetProperty(ref _error, value); }

    public void Load(GearItem? item)
    {
        _editingId = item?.Id;
        Name = item?.Name ?? "";
        SelectedKind = Options.Find(Options.GearKinds, item?.Kind ?? GearKind.Computer);
        QuantityText = (item?.Quantity ?? 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
        AcquiredDate = InputParser.ToDateTime(item?.AcquiredDate);
        RenewalDate = InputParser.ToDateTime(item?.RenewalDate);
        Note = item?.Note ?? "";
        Error = "";
        OnPropertiesChanged(nameof(IsNew), nameof(Header), nameof(EditingId), nameof(QuantityLabel), nameof(KindHelp));
    }

    public bool TryRead(out int quantity)
    {
        quantity = 0;
        string? error = null;
        if (string.IsNullOrWhiteSpace(Name))
        {
            error = L.T("이름을 입력하세요. 예: 개발용 PC, Unity Pro, PS5 개발 키트");
        }
        else if (!InputParser.TryParseInt(QuantityText?.Trim(), 0, 10_000, out quantity))
        {
            error = L.F("{0}을(를) 0 이상의 숫자로 입력하세요.", QuantityLabel);
        }

        Error = error ?? "";
        return error is null;
    }

    public void Apply(GearItem target, int quantity)
    {
        target.Name = Name.Trim();
        target.Kind = SelectedKind.Value;
        target.Quantity = quantity;
        target.AcquiredDate = InputParser.ToDateOnly(AcquiredDate);
        target.RenewalDate = InputParser.ToDateOnly(RenewalDate);
        target.Note = Note.Trim();
    }
}

/// <summary>
/// 프로젝트 화면의 '장비·좌석' 탭: 회사가 가진 PC·개발 키트·테스트 기기·엔진/툴 좌석을 등록하고
/// 프로젝트(와 쓰는 사람)에 나눠 줍니다. 남은 수와 부족, 갱신일을 봅니다.
/// </summary>
public sealed class GearViewModel : ProjectSection
{
    private bool _suppress;
    private GearRow? _selectedRow;
    private Option<Guid?>? _selectedProject;
    private string _allocationQuantityText = "1";
    private Option<Guid?>? _selectedPerson;
    private string _allocationError = "";

    public GearViewModel(StudioSession session, Action refreshAll) : base(session, refreshAll)
    {
        NewCommand = new RelayCommand(New);
        SaveCommand = new RelayCommand(Save);
        DeleteCommand = new RelayCommand(Delete, () => !Editor.IsNew);
        AddAllocationCommand = new RelayCommand(AddAllocation, () => !Editor.IsNew && _selectedProject?.Value is not null);
        RemoveAllocationCommand = new RelayCommand<ProjectGearRow>(RemoveAllocation);
        Editor.Load(null);
    }

    public ObservableCollection<GearRow> Rows { get; } = new();

    public string Summary { get; private set; } = "";

    public string EmptyText => L.T("아직 등록한 장비·좌석이 없습니다.\n개발용 PC, 콘솔 개발 키트, 테스트 폰,\n엔진·툴 라이선스 좌석을 오른쪽 칸에 넣으세요.");

    public GearRow? SelectedRow
    {
        get => _selectedRow;
        set
        {
            if (!SetProperty(ref _selectedRow, value) || _suppress || value is null)
            {
                return;
            }

            Editor.Load(value.Model);
            AllocationError = "";
            BuildAllocations();
            RaiseCommands();
        }
    }

    public GearEditor Editor { get; } = new();

    public RelayCommand NewCommand { get; }

    public RelayCommand SaveCommand { get; }

    public RelayCommand DeleteCommand { get; }

    // ── 고른 장비의 배정 ────────────────────────────────────────────

    public ObservableCollection<ProjectGearRow> Allocations { get; } = new();

    public bool HasAllocations => Allocations.Count > 0;

    /// <summary>저장한 장비만 배정할 수 있습니다.</summary>
    public bool CanAllocate => !Editor.IsNew;

    public string AllocationSummary { get; private set; } = "";

    public ObservableCollection<Option<Guid?>> ProjectOptions { get; } = new();

    public Option<Guid?>? SelectedProject
    {
        get => _selectedProject;
        set
        {
            if (value is not null && SetProperty(ref _selectedProject, value))
            {
                AddAllocationCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public string AllocationQuantityText { get => _allocationQuantityText; set => SetProperty(ref _allocationQuantityText, value); }

    public ObservableCollection<Option<Guid?>> PersonOptions { get; } = new();

    public Option<Guid?>? SelectedPerson
    {
        get => _selectedPerson;
        set
        {
            if (value is not null)
            {
                SetProperty(ref _selectedPerson, value);
            }
        }
    }

    public string AllocationError { get => _allocationError; set => SetProperty(ref _allocationError, value); }

    public RelayCommand AddAllocationCommand { get; }

    public RelayCommand<ProjectGearRow> RemoveAllocationCommand { get; }

    // ── 그리기 ──────────────────────────────────────────────────────

    public void Build()
    {
        var data = Session.Data;
        var today = Session.Today;
        if (Editor.EditingId is { } editing && data.FindGear(editing) is null)
        {
            Editor.Load(null);
        }

        var statuses = data.Gear.Select(g => ResourcePool.Gear(data, g)).ToList();
        _suppress = true;
        try
        {
            Rows.Clear();
            foreach (var status in statuses.OrderBy(s => s.Item.Kind).ThenBy(s => s.Item.Name, StringComparer.CurrentCulture))
            {
                Rows.Add(new GearRow(status, data, today));
            }

            SelectedRow = Editor.EditingId is { } id ? Rows.FirstOrDefault(r => r.Id == id) : null;
        }
        finally
        {
            _suppress = false;
        }

        Summary = statuses.Count == 0
            ? L.T("장비·좌석 0개")
            : L.F("{0}종 · 가진 것 {1}개 · 배정 {2}개 · 남은 것 {3}개", statuses.Count, statuses.Sum(s => s.Item.Quantity), statuses.Sum(s => s.Allocated), statuses.Sum(s => Math.Max(0, s.Free))) +
              (statuses.Any(s => s.IsOver) ? L.F(" · 부족 {0}종", statuses.Count(s => s.IsOver)) : "");
        OnPropertyChanged(nameof(Summary));
        BuildAllocations();
        RaiseCommands();
    }

    public void Reset()
    {
        Editor.Load(null);
        AllocationError = "";
    }

    private void BuildAllocations()
    {
        var data = Session.Data;
        Allocations.Clear();
        var item = data.FindGear(Editor.EditingId);
        if (item is not null)
        {
            foreach (var a in data.GearAllocations.Where(a => a.GearId == item.Id))
            {
                Allocations.Add(new ProjectGearRow(a, item, data));
            }

            var status = ResourcePool.Gear(data, item);
            AllocationSummary = status.IsOver
                ? L.F("가진 것 {0}보다 {1} 많이 배정했습니다.", Count(item.Kind, item.Quantity), Count(item.Kind, -status.Free))
                : L.F("가진 것 {0} 중 {1} 배정 · 남은 것 {2}", Count(item.Kind, item.Quantity), Count(item.Kind, status.Allocated), Count(item.Kind, status.Free));
        }
        else
        {
            AllocationSummary = L.T("저장한 뒤 프로젝트에 배정할 수 있습니다.");
        }

        var keepProject = _selectedProject?.Value;
        SelectedProject = Pickers.Replace(ProjectOptions, Pickers.Projects(data, L.T("프로젝트를 고르세요"), keepProject), keepProject);
        var keepPerson = _selectedPerson?.Value;
        SelectedPerson = Pickers.Replace(PersonOptions, Pickers.Employees(data, Session.Today, L.T("쓰는 사람 미정"), keepPerson), keepPerson);
        OnPropertiesChanged(nameof(HasAllocations), nameof(CanAllocate), nameof(AllocationSummary));
    }

    private void New()
    {
        _suppress = true;
        SelectedRow = null;
        _suppress = false;
        Editor.Load(null);
        AllocationError = "";
        BuildAllocations();
        RaiseCommands();
    }

    private void Save()
    {
        var data = Session.Data;
        var target = data.FindGear(Editor.EditingId);
        var isNew = target is null;
        if (!Editor.TryRead(out var quantity))
        {
            return;
        }

        if (target is not null)
        {
            var allocated = ResourcePool.Gear(data, target).Allocated;
            if (quantity < allocated && !Dialogs.Confirm(
                    L.F("프로젝트에 배정한 수({0})보다 적게 줄입니다.\n그래도 저장할까요? 대시보드에 부족으로 알립니다.", allocated),
                    L.T("장비·좌석")))
            {
                return;
            }
        }

        target ??= new GearItem();
        Editor.Apply(target, quantity);
        if (isNew)
        {
            data.Gear.Add(target);
        }

        if (!Commit(isNew ? L.F("장비·좌석 추가: {0} {1}", target.Name, Count(target.Kind, quantity)) : L.F("장비·좌석 수정: {0}", target.Name)))
        {
            return;
        }

        Editor.Load(target);
        RefreshAll();
    }

    private void Delete()
    {
        var data = Session.Data;
        var target = data.FindGear(Editor.EditingId);
        if (target is null)
        {
            return;
        }

        var allocations = data.GearAllocations.Count(a => a.GearId == target.Id);
        var detail = allocations > 0 ? L.F("\n프로젝트 배정 {0}건도 함께 지워집니다.", allocations) : "";
        if (!Dialogs.Confirm(L.F("'{0}'을(를) 지울까요?{1}", target.Name, detail), L.T("장비·좌석 삭제"), defaultNo: true))
        {
            return;
        }

        DataLinks.RemoveGear(data, target);
        if (!Commit(L.F("장비·좌석 삭제: {0}", target.Name)))
        {
            return;
        }

        Editor.Load(null);
        RefreshAll();
    }

    private void AddAllocation()
    {
        var data = Session.Data;
        var item = data.FindGear(Editor.EditingId);
        var project = data.FindProject(_selectedProject?.Value);
        if (item is null || project is null)
        {
            return;
        }

        if (!InputParser.TryParseInt(AllocationQuantityText?.Trim(), 1, 10_000, out var quantity))
        {
            AllocationError = L.T("수량을 1 이상의 숫자로 입력하세요.");
            return;
        }

        var free = ResourcePool.Gear(data, item).Free;
        if (quantity > free && !Dialogs.Confirm(
                L.F("'{0}'은(는) 남은 것이 {1}입니다(가진 것 {2}).\n그래도 배정할까요? 가진 것보다 많이 배정하면 대시보드에 알립니다.", item.Name, Count(item.Kind, Math.Max(0, free)), Count(item.Kind, item.Quantity)),
                L.T("장비·좌석 배정")))
        {
            return;
        }

        var person = data.FindEmployee(_selectedPerson?.Value);
        data.GearAllocations.Add(new GearAllocation { GearId = item.Id, ProjectId = project.Id, Quantity = quantity, EmployeeId = person?.Id });
        if (!Commit(L.F("장비·좌석 배정: {0} {1} → {2}", item.Name, Count(item.Kind, quantity), project.Name) + (person is null ? "" : $" ({person.Name})")))
        {
            return;
        }

        AllocationError = "";
        AllocationQuantityText = "1";
        RefreshAll();
    }

    private void RemoveAllocation(ProjectGearRow? row)
    {
        var data = Session.Data;
        if (row is null || !data.GearAllocations.Contains(row.Model))
        {
            return;
        }

        data.GearAllocations.Remove(row.Model);
        if (Commit(L.F("장비·좌석 배정 빼기: {0} {1} ← {2}", row.Name, row.QuantityText, row.ProjectName)))
        {
            RefreshAll();
        }
    }

    private void RaiseCommands()
    {
        DeleteCommand.RaiseCanExecuteChanged();
        AddAllocationCommand.RaiseCanExecuteChanged();
        OnPropertyChanged(nameof(CanAllocate));
    }
}
