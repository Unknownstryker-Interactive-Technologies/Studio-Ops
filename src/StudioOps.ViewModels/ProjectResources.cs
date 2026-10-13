using System.Collections.ObjectModel;
using StudioOps.Core.Models;
using StudioOps.Core.Services;
using StudioOps.ViewModels.Infrastructure;

namespace StudioOps.ViewModels;

/// <summary>프로젝트 화면 안의 작은 영역(상세의 자원 배정, 자금 배정 탭, 장비·좌석 탭)이 함께 쓰는 기능.</summary>
public abstract class ProjectSection : ObservableObject
{
    private readonly Action _refreshAll;

    protected ProjectSection(StudioSession session, Action refreshAll)
    {
        Session = session;
        _refreshAll = refreshAll;
    }

    protected StudioSession Session { get; }

    protected IDialogService Dialogs => Session.Dialogs;

    /// <summary>바꾼 내용을 저장합니다. 파일을 다시 불러와 데이터가 통째로 바뀌었으면 false(화면은 이미 새로 그려짐).</summary>
    protected bool Commit(string message)
    {
        var before = Session.Data;
        Session.Commit(message);
        return ReferenceEquals(before, Session.Data);
    }

    /// <summary>프로젝트 화면 전체(한눈에 보기·상세·탭)를 다시 그립니다.</summary>
    protected void RefreshAll() => _refreshAll();

    /// <summary>장비 종류에 맞는 단위를 붙인 수량: 2대 · 3석 · 4개 (영어: 2 units · 3 seats · 4 items).</summary>
    public static string Count(GearKind kind, int quantity) => kind switch
    {
        GearKind.Computer or GearKind.DevKit or GearKind.TestDevice => L.F("{0}대", quantity),
        GearKind.SoftwareSeat => L.F("{0}석", quantity),
        _ => L.F("{0}개", quantity),
    };
}

/// <summary>프로젝트에 배정한 자금 한 줄.</summary>
public sealed class CapitalRow
{
    public CapitalRow(CapitalAllocation model, StudioData data)
    {
        Model = model;
        DateText = Fmt.Date(model.Date);
        IsWithdrawal = model.Amount < 0;
        AmountText = IsWithdrawal ? L.F("회수 {0}", Fmt.Money(-model.Amount)) : Fmt.Money(model.Amount);
        SourceText = data.FindFundingSource(model.SourceId)?.Name ?? L.T("회사 현금");
        ProjectName = data.FindProject(model.ProjectId)?.Name ?? "";
    }

    public CapitalAllocation Model { get; }
    public Guid Id => Model.Id;
    public string DateText { get; }
    public string AmountText { get; }
    public bool IsWithdrawal { get; }
    public string SourceText { get; }
    public string ProjectName { get; }
    public string Note => Model.Note;
    public decimal Amount => Model.Amount;
}

/// <summary>프로젝트에 배정한 외주처 한 줄.</summary>
public sealed class ProjectContractorRow
{
    public ProjectContractorRow(ContractorAssignment model, Contractor contractor, StudioData data)
    {
        Model = model;
        Name = contractor.Archived ? L.F("{0} (보관)", contractor.Name) : contractor.Name;
        KindText = $"{DisplayNames.Of(contractor.Category)} · {DisplayNames.Short(contractor.Kind)}";
        var orders = data.Orders
            .Where(o => o.ContractorId == contractor.Id && o.ProjectId == model.ProjectId && o.Status != OrderStatus.Cancelled)
            .ToList();
        var open = orders.Count(o => o.IsOpen);
        OrdersText = orders.Count == 0
            ? L.T("이 프로젝트 발주 없음")
            : L.F("발주 {0}건 · {1}", orders.Count, Fmt.Man(orders.Sum(o => o.Amount))) + (open > 0 ? L.F(" · 진행 중 {0}건", open) : "");
        Initial = string.IsNullOrEmpty(contractor.Name) ? "?" : contractor.Name[..1];
    }

    public ContractorAssignment Model { get; }
    public string Name { get; }
    public string KindText { get; }
    public string Role => string.IsNullOrWhiteSpace(Model.Role) ? L.T("맡은 일 미정") : Model.Role;
    public string OrdersText { get; }
    public string Initial { get; }
}

/// <summary>프로젝트에 배정한 장비·좌석 한 줄.</summary>
public sealed class ProjectGearRow
{
    public ProjectGearRow(GearAllocation model, GearItem item, StudioData data)
    {
        Model = model;
        Name = item.Name;
        KindText = DisplayNames.Of(item.Kind);
        QuantityText = ProjectSection.Count(item.Kind, model.Quantity);
        PersonText = data.FindEmployee(model.EmployeeId)?.Name is { } person ? L.F("쓰는 사람: {0}", person) : L.T("쓰는 사람 미정");
        ProjectName = data.FindProject(model.ProjectId)?.Name ?? "";
    }

    public GearAllocation Model { get; }
    public string Name { get; }
    public string KindText { get; }
    public string QuantityText { get; }
    public string PersonText { get; }
    public string ProjectName { get; }
}

/// <summary>
/// 프로젝트 상세의 '자원 배정': 회사 전체 풀에서 이 프로젝트에 인력·자금·외주 인력·장비·툴 좌석을 바로 넣고 뺍니다.
/// </summary>
public sealed class ProjectResourcePanel : ProjectSection
{
    public const int SectionPeople = 0;
    public const int SectionCapital = 1;
    public const int SectionContractors = 2;
    public const int SectionGear = 3;

    private readonly Action<Guid, Guid> _openPerson;
    private Guid? _projectId;
    private int _section;
    private string _error = "";

    private Option<Guid?>? _selectedEmployee;
    private string _percentText = "";
    private string _capitalAmountText = "";
    private bool _isWithdrawal;
    private Option<Guid?>? _selectedSource;
    private DateTime? _capitalDate;
    private string _capitalNote = "";
    private Option<Guid?>? _selectedContractor;
    private string _contractorRole = "";
    private Option<Guid?>? _selectedGear;
    private string _gearQuantityText = "1";
    private Option<Guid?>? _selectedGearPerson;

    public ProjectResourcePanel(StudioSession session, Action refreshAll, Action<Guid, Guid> openPerson) : base(session, refreshAll)
    {
        _openPerson = openPerson;
        AddPersonCommand = new RelayCommand(AddPerson, () => _projectId is not null && _selectedEmployee?.Value is not null);
        RemovePersonCommand = new RelayCommand<PersonShareRow>(RemovePerson);
        ChangePersonCommand = new RelayCommand<PersonShareRow>(row =>
        {
            if (row is not null && _projectId is { } project)
            {
                _openPerson(row.EmployeeId, project);
            }
        });
        AddCapitalCommand = new RelayCommand(AddCapital, () => _projectId is not null);
        DeleteCapitalCommand = new RelayCommand<CapitalRow>(DeleteCapital);
        AddContractorCommand = new RelayCommand(AddContractor, () => _projectId is not null && _selectedContractor?.Value is not null);
        RemoveContractorCommand = new RelayCommand<ProjectContractorRow>(RemoveContractor);
        AddGearCommand = new RelayCommand(AddGear, () => _projectId is not null && _selectedGear?.Value is not null);
        RemoveGearCommand = new RelayCommand<ProjectGearRow>(RemoveGear);
    }

    // ── 고른 자원 종류 ───────────────────────────────────────────────

    public int Section
    {
        get => _section;
        set
        {
            if (value is >= SectionPeople and <= SectionGear && SetProperty(ref _section, value))
            {
                Error = "";
                OnPropertiesChanged(nameof(IsPeople), nameof(IsCapital), nameof(IsContractors), nameof(IsGear));
            }
        }
    }

    public bool IsPeople { get => _section == SectionPeople; set => Pick(value, SectionPeople); }

    public bool IsCapital { get => _section == SectionCapital; set => Pick(value, SectionCapital); }

    public bool IsContractors { get => _section == SectionContractors; set => Pick(value, SectionContractors); }

    public bool IsGear { get => _section == SectionGear; set => Pick(value, SectionGear); }

    public string PeopleLabel { get; private set; } = L.T("인력");

    public string CapitalLabel { get; private set; } = L.T("풀§자금");

    public string ContractorsLabel { get; private set; } = L.T("외주 인력");

    public string GearLabel { get; private set; } = L.T("장비·좌석");

    public string Error { get => _error; set => SetProperty(ref _error, value); }

    // ── 인력 ────────────────────────────────────────────────────────

    public ObservableCollection<PersonShareRow> People { get; } = new();

    public bool HasPeople => People.Count > 0;

    /// <summary>넣을 수 있는 직원(오늘 재직, 이 프로젝트에 아직 없음). 첫 항목은 '직원을 고르세요'.</summary>
    public ObservableCollection<Option<Guid?>> EmployeeOptions { get; } = new();

    public bool HasEmployees => Session.Data.Employees.Any(e => e.IsEmployedOn(Session.Today));

    public Option<Guid?>? SelectedEmployee
    {
        get => _selectedEmployee;
        set
        {
            if (value is null || !SetProperty(ref _selectedEmployee, value))
            {
                return;
            }

            // 고른 사람의 남은 여유만큼을 기본 투입률로.
            if (Session.Data.FindEmployee(value.Value) is { } employee)
            {
                var free = ProjectCosts.LoadOn(Session.Data, employee, Session.Today).FreePercent;
                PercentText = free > 0 ? free.ToString(System.Globalization.CultureInfo.InvariantCulture) : "";
            }

            AddPersonCommand.RaiseCanExecuteChanged();
        }
    }

    public string PercentText { get => _percentText; set => SetProperty(ref _percentText, value); }

    public RelayCommand AddPersonCommand { get; }

    public RelayCommand<PersonShareRow> RemovePersonCommand { get; }

    /// <summary>[인력 투입] 탭에서 그 사람의 이 프로젝트 투입을 고칩니다(기간·'오늘부터' 비율 변경).</summary>
    public RelayCommand<PersonShareRow> ChangePersonCommand { get; }

    // ── 자금 ────────────────────────────────────────────────────────

    public ObservableCollection<CapitalRow> CapitalRows { get; } = new();

    public bool HasCapital => CapitalRows.Count > 0;

    public string CapitalSummary { get; private set; } = "";

    public bool IsCapitalOver { get; private set; }

    public string MonthlyText { get; private set; } = "";

    public bool IsMonthlyOver { get; private set; }

    public string PoolText { get; private set; } = "";

    public bool IsPoolShort { get; private set; }

    public string CapitalAmountText { get => _capitalAmountText; set => SetProperty(ref _capitalAmountText, value); }

    /// <summary>배정을 줄이는(회수) 기록인지.</summary>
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

    /// <summary>회사 현금(null)과 자금 출처(남은 돈 표시).</summary>
    public ObservableCollection<Option<Guid?>> SourceOptions { get; } = new();

    public Option<Guid?>? SelectedSource
    {
        get => _selectedSource;
        set
        {
            if (value is not null)
            {
                SetProperty(ref _selectedSource, value);
            }
        }
    }

    public DateTime? CapitalDate { get => _capitalDate; set => SetProperty(ref _capitalDate, value); }

    public string CapitalNote { get => _capitalNote; set => SetProperty(ref _capitalNote, value); }

    public RelayCommand AddCapitalCommand { get; }

    public RelayCommand<CapitalRow> DeleteCapitalCommand { get; }

    // ── 외주 인력 ────────────────────────────────────────────────────

    public ObservableCollection<ProjectContractorRow> ContractorRows { get; } = new();

    public bool HasContractorRows => ContractorRows.Count > 0;

    public bool HasContractors => Session.Data.Contractors.Any(c => !c.Archived);

    public ObservableCollection<Option<Guid?>> ContractorOptions { get; } = new();

    public Option<Guid?>? SelectedContractor
    {
        get => _selectedContractor;
        set
        {
            if (value is not null && SetProperty(ref _selectedContractor, value))
            {
                AddContractorCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public string ContractorRole { get => _contractorRole; set => SetProperty(ref _contractorRole, value); }

    /// <summary>이 프로젝트에 발주는 있지만 배정하지 않은 외주처.</summary>
    public string OrderOnlyText { get; private set; } = "";

    public RelayCommand AddContractorCommand { get; }

    public RelayCommand<ProjectContractorRow> RemoveContractorCommand { get; }

    // ── 장비·툴 좌석 ─────────────────────────────────────────────────

    public ObservableCollection<ProjectGearRow> GearRows { get; } = new();

    public bool HasGearRows => GearRows.Count > 0;

    public bool HasGearItems => Session.Data.Gear.Count > 0;

    public ObservableCollection<Option<Guid?>> GearOptions { get; } = new();

    public Option<Guid?>? SelectedGear
    {
        get => _selectedGear;
        set
        {
            if (value is not null && SetProperty(ref _selectedGear, value))
            {
                AddGearCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public string GearQuantityText { get => _gearQuantityText; set => SetProperty(ref _gearQuantityText, value); }

    public ObservableCollection<Option<Guid?>> GearPersonOptions { get; } = new();

    public Option<Guid?>? SelectedGearPerson
    {
        get => _selectedGearPerson;
        set
        {
            if (value is not null)
            {
                SetProperty(ref _selectedGearPerson, value);
            }
        }
    }

    public RelayCommand AddGearCommand { get; }

    public RelayCommand<ProjectGearRow> RemoveGearCommand { get; }

    // ── 그리기 ──────────────────────────────────────────────────────

    /// <summary>프로젝트(null이면 비움)의 배정을 다시 그립니다. 넣기 칸의 입력은 다른 프로젝트로 바뀔 때만 비웁니다.</summary>
    public void Build(Guid? projectId)
    {
        var changed = projectId != _projectId;
        _projectId = projectId;
        if (changed)
        {
            Error = "";
            PercentText = "";
            CapitalAmountText = "";
            IsWithdrawal = false;
            CapitalNote = "";
            ContractorRole = "";
            GearQuantityText = "1";
        }

        BuildPeople();
        BuildCapital(changed);
        BuildContractors();
        BuildGear();
        AddPersonCommand.RaiseCanExecuteChanged();
        AddCapitalCommand.RaiseCanExecuteChanged();
        AddContractorCommand.RaiseCanExecuteChanged();
        AddGearCommand.RaiseCanExecuteChanged();
        OnPropertiesChanged(
            nameof(PeopleLabel), nameof(CapitalLabel), nameof(ContractorsLabel), nameof(GearLabel),
            nameof(HasPeople), nameof(HasEmployees), nameof(HasCapital), nameof(HasContractorRows), nameof(HasContractors),
            nameof(HasGearRows), nameof(HasGearItems));
    }

    private void BuildPeople()
    {
        var data = Session.Data;
        var today = Session.Today;
        People.Clear();
        var keep = _selectedEmployee?.Value;
        var options = new List<Option<Guid?>> { new(null, L.T("직원을 고르세요")) };
        if (data.FindProject(_projectId) is { } project)
        {
            foreach (var load in ProjectCosts.PeopleLoad(data, today))
            {
                var share = load.Shares.FirstOrDefault(s => s.ProjectId == project.Id);
                if (share is not null)
                {
                    People.Add(new PersonShareRow(
                        load.Employee,
                        data.FindTeam(load.Employee.TeamId)?.Name ?? "",
                        share.Percent,
                        share.Share,
                        FinanceAnalyzer.EmployeeMonthlyCost(load.Employee.MonthlySalary, data.Settings),
                        load.TotalPercent));
                }
                else
                {
                    var role = string.IsNullOrWhiteSpace(load.Employee.Role) ? "" : $" · {load.Employee.Role}";
                    var free = load.FreePercent > 0 ? L.F("여유 {0}%", load.FreePercent) : L.F("이미 {0}% 배정됨", load.TotalPercent);
                    options.Add(new Option<Guid?>(load.Employee.Id, $"{load.Employee.Name}{role} · {free}"));
                }
            }
        }

        // 목록만 바꾸고 고른 사람은 유지합니다(쓰던 투입률을 지우지 않게 필드에 바로 넣음).
        _selectedEmployee = Pickers.Replace(EmployeeOptions, options, keep);
        OnPropertyChanged(nameof(SelectedEmployee));

        PeopleLabel = People.Count == 0 ? L.T("인력") : L.F("인력 {0}명", People.Count);
    }

    private void BuildCapital(bool projectChanged)
    {
        var data = Session.Data;
        var today = Session.Today;
        CapitalRows.Clear();
        var project = data.FindProject(_projectId);
        foreach (var a in data.CapitalAllocations.Where(a => a.ProjectId == _projectId).OrderByDescending(a => a.Date))
        {
            CapitalRows.Add(new CapitalRow(a, data));
        }

        var keep = _selectedSource?.Value;
        var options = new List<Option<Guid?>> { new(null, L.T("회사 현금")) };
        options.AddRange(ResourcePool.Sources(data)
            .OrderByDescending(s => s.Source.ReceivedDate)
            .Select(s => new Option<Guid?>(s.Source.Id, L.F("{0} · 남은 {1}", s.Source.Name, Fmt.Man(Math.Max(0, s.Unallocated))))));
        SelectedSource = Pickers.Replace(SourceOptions, options, keep);
        if (projectChanged || CapitalDate is null)
        {
            CapitalDate = InputParser.ToDateTime(today);
        }

        IsCapitalOver = false;
        IsMonthlyOver = false;
        IsPoolShort = false;
        if (project is null)
        {
            CapitalSummary = "";
            MonthlyText = "";
            PoolText = "";
            CapitalLabel = L.T("풀§자금");
        }
        else
        {
            var funding = ResourcePool.Funding(data, project, today);
            CapitalLabel = funding.HasAllocation ? L.F("자금 {0}", Fmt.Man(funding.Allocated)) : L.T("풀§자금");
            CapitalSummary = funding.HasAllocation
                ? L.F("배정 {0} · 지금까지 쓴 돈 {1} · ", Fmt.Man(funding.Allocated), Fmt.Man(funding.Spent)) +
                  (funding.IsOver ? L.F("{0} 넘게 씀", Fmt.Man(-funding.Remaining)) : L.F("남은 돈 {0}", Fmt.Man(funding.Remaining))) +
                  L.F(" ({0:0}% 사용)", funding.Usage!.Value * 100)
                : L.T("아직 배정한 자금이 없습니다. 이 게임에 쓸 돈을 회사 현금이나 자금 출처(투자금·지원금 등)에서 배정하세요.");
            IsCapitalOver = funding.IsOver;
            MonthlyText = funding.MonthlyBudget is { } monthly
                ? L.F("월 예산 {0} · 이번 달 {1} ({2:0}%)", Fmt.Man(monthly), Fmt.Man(funding.ThisMonth), funding.ThisMonth / monthly * 100)
                : L.T("월 예산 없음 — [정보 고치기]에서 넣으면 한 달 비용과 비교합니다.");
            IsMonthlyOver = funding.IsOverMonthly;

            var pool = ResourcePool.Capital(data, today);
            if (pool.Free is { } free)
            {
                IsPoolShort = free < 0;
                PoolText = free < 0
                    ? L.F("회사 현금 {0}보다 배정한 돈이 {1} 많습니다.", Fmt.Man(pool.Cash!.Value), Fmt.Man(-free))
                    : L.F("회사 현금 {0} 중 아직 어느 프로젝트에도 배정하지 않은 돈 {1}", Fmt.Man(pool.Cash!.Value), Fmt.Man(free));
            }
            else
            {
                PoolText = L.T("현금 잔고 기록이 없어 배정하지 않은 돈은 계산하지 않습니다([자금]에서 기록).");
            }
        }

        OnPropertiesChanged(
            nameof(CapitalSummary), nameof(IsCapitalOver), nameof(MonthlyText), nameof(IsMonthlyOver), nameof(PoolText), nameof(IsPoolShort));
    }

    private void BuildContractors()
    {
        var data = Session.Data;
        ContractorRows.Clear();
        var assigned = new HashSet<Guid>();
        foreach (var a in data.ContractorAssignments.Where(a => a.ProjectId == _projectId))
        {
            if (data.FindContractor(a.ContractorId) is { } contractor)
            {
                ContractorRows.Add(new ProjectContractorRow(a, contractor, data));
                assigned.Add(contractor.Id);
            }
        }

        var keep = _selectedContractor?.Value;
        var options = new List<Option<Guid?>> { new(null, L.T("외주처를 고르세요")) };
        options.AddRange(data.Contractors
            .Where(c => !c.Archived && !assigned.Contains(c.Id))
            .OrderBy(c => c.Name, StringComparer.CurrentCulture)
            .Select(c => new Option<Guid?>(c.Id, $"{c.Name} · {DisplayNames.Of(c.Category)} · {DisplayNames.Short(c.Kind)}")));
        SelectedContractor = Pickers.Replace(ContractorOptions, options, keep);

        var orderOnly = data.Orders
            .Where(o => o.ProjectId == _projectId && _projectId is not null && o.Status != OrderStatus.Cancelled && !assigned.Contains(o.ContractorId))
            .Select(o => data.FindContractor(o.ContractorId)?.Name)
            .Where(n => !string.IsNullOrEmpty(n))
            .Distinct()
            .ToList();
        OrderOnlyText = orderOnly.Count == 0 ? "" : L.F("이 프로젝트에 발주는 있지만 배정하지 않은 외주처: {0}", string.Join(", ", orderOnly));
        ContractorsLabel = ContractorRows.Count == 0 ? L.T("외주 인력") : L.F("외주 {0}곳", ContractorRows.Count);
        OnPropertyChanged(nameof(OrderOnlyText));
    }

    private void BuildGear()
    {
        var data = Session.Data;
        GearRows.Clear();
        foreach (var a in data.GearAllocations.Where(a => a.ProjectId == _projectId))
        {
            if (data.FindGear(a.GearId) is { } item)
            {
                GearRows.Add(new ProjectGearRow(a, item, data));
            }
        }

        var keep = _selectedGear?.Value;
        var options = new List<Option<Guid?>> { new(null, L.T("장비·좌석을 고르세요")) };
        options.AddRange(data.Gear
            .OrderBy(g => g.Kind)
            .ThenBy(g => g.Name, StringComparer.CurrentCulture)
            .Select(g =>
            {
                var status = ResourcePool.Gear(data, g);
                return new Option<Guid?>(g.Id, L.F("{0} · 남은 {1} / {2}", g.Name, Count(g.Kind, Math.Max(0, status.Free)), Count(g.Kind, g.Quantity)));
            }));
        SelectedGear = Pickers.Replace(GearOptions, options, keep);

        var keepPerson = _selectedGearPerson?.Value;
        SelectedGearPerson = Pickers.Replace(GearPersonOptions, Pickers.Employees(data, Session.Today, L.T("쓰는 사람 미정"), keepPerson), keepPerson);
        var total = data.GearAllocations.Where(a => a.ProjectId == _projectId).Sum(a => a.Quantity);
        GearLabel = total == 0 ? L.T("장비·좌석") : L.F("장비·좌석 {0}개", total);
    }

    // ── 넣기·빼기 ───────────────────────────────────────────────────

    private void AddPerson()
    {
        var data = Session.Data;
        var today = Session.Today;
        var project = data.FindProject(_projectId);
        var employee = data.FindEmployee(_selectedEmployee?.Value);
        if (project is null || employee is null)
        {
            return;
        }

        if (!InputParser.TryParseInt(PercentText?.Trim().TrimEnd('%'), 1, 100, out var percent))
        {
            Error = L.T("투입률은 1~100 사이 숫자(%)로 입력하세요. 예: 50");
            return;
        }

        if (data.Assignments.Any(a => a.EmployeeId == employee.Id && a.ProjectId == project.Id && a.IsActiveOn(today)))
        {
            Error = L.F("{0}은(는) 이미 이 프로젝트에 투입 중입니다. 비율을 바꾸려면 그 줄의 [바꾸기]를 누르세요.", employee.Name);
            return;
        }

        var total = ProjectCosts.LoadOn(data, employee, today).TotalPercent + percent;
        if (total > 100 && !Dialogs.Confirm(
                L.F("{0}의 투입률 합이 {1}%가 됩니다(100% 초과).\n그래도 넣을까요? 비용은 100%로 줄여 나눠 계산합니다.", employee.Name, total),
                L.T("인력 배정")))
        {
            return;
        }

        // 오늘부터(프로젝트가 아직 시작 전이면 시작일부터).
        var start = project.StartDate is { } s && s > today ? s : today;
        data.Assignments.Add(new Assignment { EmployeeId = employee.Id, ProjectId = project.Id, Percent = percent, StartDate = start });
        if (!Commit(L.F("인력 배정: {0} → {1} {2}% ({3}부터)", employee.Name, project.Name, percent, Fmt.Date(start))))
        {
            return;
        }

        Error = "";
        PercentText = "";
        _selectedEmployee = null;
        RefreshAll();
    }

    private void RemovePerson(PersonShareRow? row)
    {
        var data = Session.Data;
        var today = Session.Today;
        var project = data.FindProject(_projectId);
        if (row is null || project is null)
        {
            return;
        }

        var active = data.Assignments.Where(a => a.EmployeeId == row.EmployeeId && a.ProjectId == project.Id && a.IsActiveOn(today)).ToList();
        if (active.Count == 0 || !Dialogs.Confirm(
                L.F("'{0}'을(를) 오늘부터 '{1}'에서 뺄까요?\n어제까지의 인건비는 이 프로젝트 비용으로 남습니다.", row.Name, project.Name),
                L.T("인력 배정 빼기")))
        {
            return;
        }

        foreach (var a in active)
        {
            if (a.StartDate is { } start && start >= today)
            {
                data.Assignments.Remove(a); // 오늘 넣은 것: 남길 기록이 없음
            }
            else
            {
                a.EndDate = today.AddDays(-1);
            }
        }

        if (Commit(L.F("인력 배정 빼기: {0} ← {1} (오늘부터)", row.Name, project.Name)))
        {
            RefreshAll();
        }
    }

    private void AddCapital()
    {
        var data = Session.Data;
        var today = Session.Today;
        var project = data.FindProject(_projectId);
        if (project is null)
        {
            return;
        }

        var date = InputParser.ToDateOnly(CapitalDate);
        if (!InputParser.TryParseMoney(CapitalAmountText, out var amount) || amount <= 0)
        {
            Error = L.T("금액을 숫자로 입력하세요. 예: 5천만");
            return;
        }

        if (date is null)
        {
            Error = L.T("배정한 날을 입력하세요.");
            return;
        }

        var sourceId = _selectedSource?.Value;
        var source = data.FindFundingSource(sourceId);
        if (sourceId is not null && source is null)
        {
            Error = L.T("고른 자금 출처가 지워졌습니다. 다시 고르세요.");
            BuildCapital(false);
            return;
        }

        var signed = IsWithdrawal ? -amount : amount;
        if (!CapitalChecks.Confirm(data, today, Dialogs, project, signed, source, null, out var error))
        {
            Error = error;
            return;
        }

        data.CapitalAllocations.Add(new CapitalAllocation
        {
            ProjectId = project.Id, Date = date.Value, Amount = signed, SourceId = source?.Id, Note = CapitalNote.Trim(),
        });
        var from = source?.Name ?? L.T("회사 현금");
        if (!Commit(IsWithdrawal
                ? L.F("자금 회수: {0} {1} → {2}", project.Name, Fmt.Money(amount), from)
                : L.F("자금 배정: {0} → {1} {2}", from, project.Name, Fmt.Money(amount))))
        {
            return;
        }

        Error = "";
        CapitalAmountText = "";
        CapitalNote = "";
        IsWithdrawal = false;
        RefreshAll();
    }

    private void DeleteCapital(CapitalRow? row)
    {
        var data = Session.Data;
        if (row is null || !data.CapitalAllocations.Contains(row.Model) || !Dialogs.Confirm(
                L.F("{0} {1} ({2}) 배정 기록을 지울까요?\n배정을 줄이려면 지우지 말고 '회수'로 기록해도 됩니다.", row.DateText, row.AmountText, row.SourceText),
                L.T("자금 배정 삭제"),
                defaultNo: true))
        {
            return;
        }

        data.CapitalAllocations.Remove(row.Model);
        if (Commit(L.F("자금 배정 기록 삭제: {0} {1}", row.ProjectName, row.AmountText)))
        {
            RefreshAll();
        }
    }

    private void AddContractor()
    {
        var data = Session.Data;
        var project = data.FindProject(_projectId);
        var contractor = _selectedContractor?.Value is { } id ? data.FindContractor(id) : null;
        if (project is null || contractor is null)
        {
            return;
        }

        if (data.ContractorAssignments.Any(a => a.ContractorId == contractor.Id && a.ProjectId == project.Id))
        {
            Error = L.F("{0}은(는) 이미 이 프로젝트에 배정했습니다.", contractor.Name);
            return;
        }

        var role = ContractorRole.Trim();
        data.ContractorAssignments.Add(new ContractorAssignment { ContractorId = contractor.Id, ProjectId = project.Id, Role = role });
        if (!Commit(L.F("외주 배정: {0} → {1}", contractor.Name, project.Name) + (role.Length > 0 ? $" ({role})" : "")))
        {
            return;
        }

        Error = "";
        ContractorRole = "";
        _selectedContractor = null;
        RefreshAll();
    }

    private void RemoveContractor(ProjectContractorRow? row)
    {
        var data = Session.Data;
        if (row is null || !data.ContractorAssignments.Contains(row.Model))
        {
            return;
        }

        data.ContractorAssignments.Remove(row.Model);
        var project = data.FindProject(row.Model.ProjectId)?.Name ?? "";
        if (Commit(L.F("외주 배정 빼기: {0} ← {1} (발주 기록은 그대로)", row.Name, project)))
        {
            RefreshAll();
        }
    }

    private void AddGear()
    {
        var data = Session.Data;
        var project = data.FindProject(_projectId);
        var item = data.FindGear(_selectedGear?.Value);
        if (project is null || item is null)
        {
            return;
        }

        if (!InputParser.TryParseInt(GearQuantityText?.Trim(), 1, 10_000, out var quantity))
        {
            Error = L.T("수량을 1 이상의 숫자로 입력하세요.");
            return;
        }

        var free = ResourcePool.Gear(data, item).Free;
        if (quantity > free && !Dialogs.Confirm(
                L.F("'{0}'은(는) 남은 것이 {1}입니다(가진 것 {2}).\n그래도 배정할까요? 가진 것보다 많이 배정하면 대시보드에 알립니다.", item.Name, Count(item.Kind, Math.Max(0, free)), Count(item.Kind, item.Quantity)),
                L.T("장비·좌석 배정")))
        {
            return;
        }

        var person = data.FindEmployee(_selectedGearPerson?.Value);
        data.GearAllocations.Add(new GearAllocation { GearId = item.Id, ProjectId = project.Id, Quantity = quantity, EmployeeId = person?.Id });
        if (!Commit(L.F("장비·좌석 배정: {0} {1} → {2}", item.Name, Count(item.Kind, quantity), project.Name) + (person is null ? "" : $" ({person.Name})")))
        {
            return;
        }

        Error = "";
        GearQuantityText = "1";
        _selectedGear = null;
        RefreshAll();
    }

    private void RemoveGear(ProjectGearRow? row)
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

    private void Pick(bool isChecked, int section)
    {
        if (isChecked)
        {
            Section = section;
        }
    }
}

/// <summary>자금 배정을 기록하기 전 확인(상세의 자원 배정과 자금 배정 탭이 함께 씀).</summary>
public static class CapitalChecks
{
    /// <summary>
    /// 회수가 배정보다 많으면 막고(<paramref name="error"/>), 출처의 남은 돈이나 회사 현금보다 많이 배정하면 묻습니다.
    /// <paramref name="replacing"/>은 고치는 중인 기존 기록(계산에서 뺌).
    /// </summary>
    public static bool Confirm(
        StudioData data, DateOnly today, IDialogService dialogs, Project project, decimal signedAmount, FundingSource? source,
        CapitalAllocation? replacing, out string error)
    {
        error = "";
        decimal Others(Func<CapitalAllocation, bool> filter) =>
            data.CapitalAllocations.Where(a => !ReferenceEquals(a, replacing) && filter(a)).Sum(a => a.Amount);

        if (signedAmount < 0)
        {
            var allocated = Others(a => a.ProjectId == project.Id);
            if (allocated + signedAmount < 0)
            {
                error = L.F("이 프로젝트에 배정한 자금({0})보다 많이 회수할 수 없습니다.", Fmt.Money(allocated));
                return false;
            }

            var fromSource = Others(a => a.ProjectId == project.Id && a.SourceId == source?.Id);
            if (fromSource + signedAmount < 0)
            {
                error = L.F("{0}에서 이 프로젝트에 배정한 돈({1})보다 많이 회수할 수 없습니다.", source?.Name ?? L.T("회사 현금"), Fmt.Money(fromSource));
                return false;
            }

            return true;
        }

        if (source is not null)
        {
            var left = source.Amount - Others(a => a.SourceId == source.Id);
            if (signedAmount > left && !dialogs.Confirm(
                    L.F("'{0}'의 남은 돈({1})보다 많이 배정합니다.\n그래도 배정할까요? 대시보드에 알립니다.", source.Name, Fmt.Money(Math.Max(0, left))),
                    L.T("자금 배정")))
            {
                return false;
            }

            return true;
        }

        var pool = ResourcePool.Capital(data, today);
        if (pool.Free is { } free)
        {
            // 고치는 중이면 예전 금액만큼은 이미 반영돼 있으니 늘어난 만큼만 비교합니다.
            var extra = signedAmount - (replacing is { SourceId: null } old && old.ProjectId == project.Id ? old.Amount : 0m);
            if (extra > 0 && extra > free && !dialogs.Confirm(
                    L.F("회사 현금 중 아직 배정하지 않은 돈({0})보다 많이 배정합니다.\n그래도 배정할까요? 대시보드에 알립니다.", Fmt.Money(Math.Max(0, free))),
                    L.T("자금 배정")))
            {
                return false;
            }
        }

        return true;
    }
}
