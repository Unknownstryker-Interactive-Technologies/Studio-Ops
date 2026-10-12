using System.Collections.ObjectModel;
using StudioOps.Core.Models;
using StudioOps.Core.Services;
using StudioOps.ViewModels.Infrastructure;

namespace StudioOps.ViewModels;

public sealed class EmployeeRow
{
    public EmployeeRow(Employee employee, DateOnly today, StudioSettings settings)
    {
        Model = employee;
        IsActive = employee.IsEmployedOn(today);
        StatusText = employee.StartDate > today
            ? "입사 예정"
            : employee.EndDate is { } end && end < today
                ? "퇴사"
                : employee.ProbationEndDate is { } p && p >= today
                    ? $"수습 ~{p:MM-dd}"
                    : "재직";
        MonthlyCost = FinanceAnalyzer.EmployeeMonthlyCost(employee.MonthlySalary, settings);
        MonthlyCostText = Fmt.Number(MonthlyCost);
    }

    public decimal MonthlyCost { get; }

    public Employee Model { get; }
    public string Name => Model.Name;
    public string Role => Model.Role;
    public string TypeLabel => DisplayNames.Of(Model.Type);
    public string StartText => Fmt.Date(Model.StartDate);
    public string EndText => Fmt.Date(Model.EndDate);
    public string SalaryText => Fmt.Number(Model.MonthlySalary);
    public string MonthlyCostText { get; }
    public string StatusText { get; }
    public string TypeAndStatus => $"{TypeLabel} · {StatusText}";
    public bool IsActive { get; }
}

public sealed class DayCell
{
    public DayCell(DailyHeadcount day, int threshold)
    {
        Label = day.Date.Day.ToString();
        Count = day.Count;
        IsBelow = day.Count < threshold;
        Tooltip = $"{Fmt.DateWithDay(day.Date)}: {day.Count}명";
    }

    public string Label { get; }
    public int Count { get; }
    public bool IsBelow { get; }
    public string Tooltip { get; }
}

public sealed class EmployeeEditor : ObservableObject
{
    private readonly Func<StudioSettings> _settings;
    private Guid? _editingId;
    private string _name = "";
    private string _role = "";
    private Option<EmploymentType> _selectedType = Options.EmploymentTypes[0];
    private DateTime? _startDate;
    private DateTime? _endDate;
    private DateTime? _probationEndDate;
    private DateTime? _contractEndDate;
    private string _salaryText = "";
    private string _notes = "";
    private string _error = "";

    public EmployeeEditor(Func<StudioSettings> settings)
    {
        _settings = settings;
    }

    public IReadOnlyList<Option<EmploymentType>> TypeOptions => Options.EmploymentTypes;

    public Guid? EditingId => _editingId;

    public bool IsNew => _editingId is null;

    public string Header => IsNew ? "새 직원" : "직원 정보 수정";

    public string Name { get => _name; set => SetProperty(ref _name, value); }

    public string Role { get => _role; set => SetProperty(ref _role, value); }

    public Option<EmploymentType> SelectedType
    {
        get => _selectedType;
        set
        {
            // 화면을 떠날 때 WPF가 콤보박스 선택을 null로 되돌려 보내므로 무시합니다(값이 기본값으로 바뀌는 것 방지).
            if (value is null)
            {
                return;
            }

            if (SetProperty(ref _selectedType, value))
            {
                OnPropertiesChanged(nameof(IsFixedTerm), nameof(SalaryWarning));
            }
        }
    }

    public bool IsFixedTerm => _selectedType.Value == EmploymentType.FixedTerm;

    public DateTime? StartDate { get => _startDate; set => SetProperty(ref _startDate, value); }

    public DateTime? EndDate { get => _endDate; set => SetProperty(ref _endDate, value); }

    public DateTime? ProbationEndDate { get => _probationEndDate; set => SetProperty(ref _probationEndDate, value); }

    public DateTime? ContractEndDate { get => _contractEndDate; set => SetProperty(ref _contractEndDate, value); }

    public string SalaryText
    {
        get => _salaryText;
        set
        {
            if (SetProperty(ref _salaryText, value))
            {
                OnPropertiesChanged(nameof(CostPreview), nameof(SalaryWarning));
            }
        }
    }

    public string Notes { get => _notes; set => SetProperty(ref _notes, value); }

    public string Error { get => _error; set => SetProperty(ref _error, value); }

    public string CostPreview
    {
        get
        {
            if (!InputParser.TryParseMoney(SalaryText, out var salary))
            {
                return "월 급여를 입력하면 회사 부담 총비용을 계산합니다.";
            }

            var s = _settings();
            return $"회사 부담 월 총비용 약 {Fmt.Money(FinanceAnalyzer.EmployeeMonthlyCost(salary, s))} " +
                   $"(급여 × {s.EmployeeCostMultiplier:0.###}: 4대보험 {Fmt.Percent(s.EmployerInsuranceRate)} + 퇴직금 {Fmt.Percent(s.SeveranceAccrualRate)})";
        }
    }

    public string SalaryWarning
    {
        get
        {
            if (_selectedType.Value == EmploymentType.PartTime || !InputParser.TryParseMoney(SalaryText, out var salary) || salary <= 0)
            {
                return "";
            }

            var minimum = _settings().MinimumMonthlyWage;
            return salary < minimum
                ? $"주 40시간 근무라면 최저임금 월 환산액({Fmt.Money(minimum)})보다 낮습니다."
                : "";
        }
    }

    public void Load(Employee? employee)
    {
        _editingId = employee?.Id;
        Name = employee?.Name ?? "";
        Role = employee?.Role ?? "";
        SelectedType = Options.Find(Options.EmploymentTypes, employee?.Type ?? EmploymentType.Regular);
        StartDate = employee is null ? null : InputParser.ToDateTime(employee.StartDate);
        EndDate = InputParser.ToDateTime(employee?.EndDate);
        ProbationEndDate = InputParser.ToDateTime(employee?.ProbationEndDate);
        ContractEndDate = InputParser.ToDateTime(employee?.ContractEndDate);
        SalaryText = employee is null ? "" : Fmt.MoneyInput(employee.MonthlySalary);
        Notes = employee?.Notes ?? "";
        Error = "";
        OnPropertiesChanged(nameof(IsNew), nameof(Header), nameof(EditingId));
    }

    /// <summary>입력값을 검사하고, 문제가 없으면 target에 씁니다. 실패하면 false(Error에 이유).</summary>
    public bool TryApply(Employee target)
    {
        var start = InputParser.ToDateOnly(StartDate);
        var end = InputParser.ToDateOnly(EndDate);
        var probation = InputParser.ToDateOnly(ProbationEndDate);
        var contractEnd = IsFixedTerm ? InputParser.ToDateOnly(ContractEndDate) : null;

        string? error = null;
        if (string.IsNullOrWhiteSpace(Name))
        {
            error = "이름을 입력하세요.";
        }
        else if (start is null)
        {
            error = "입사일을 입력하세요.";
        }
        else if (!InputParser.TryParseMoney(SalaryText, out _))
        {
            error = "월 급여를 숫자로 입력하세요. 예: 3,200,000 또는 320만";
        }
        else if (end is { } e && e < start)
        {
            error = "퇴사일이 입사일보다 빠릅니다.";
        }
        else if (probation is { } p && p <= start)
        {
            error = "수습 종료일은 입사일 이후여야 합니다.";
        }
        else if (contractEnd is { } c && c < start)
        {
            error = "계약 종료일이 입사일보다 빠릅니다.";
        }

        if (error is not null)
        {
            Error = error;
            return false;
        }

        InputParser.TryParseMoney(SalaryText, out var salary);
        target.Name = Name.Trim();
        target.Role = Role.Trim();
        target.Type = SelectedType.Value;
        target.StartDate = start!.Value;
        target.EndDate = end;
        target.ProbationEndDate = probation;
        target.ContractEndDate = contractEnd;
        target.MonthlySalary = salary;
        target.Notes = Notes.Trim();
        Error = "";
        return true;
    }
}

public sealed class StaffViewModel : PageViewModel
{
    private EmployeeRow? _selectedEmployee;
    private bool _showFormer;
    private bool _suppressSelection;
    private DateTime? _referenceDate;
    private bool _includeRiskyContractors;
    private HeadcountResult? _headcount;
    private int _riskyContractorCount;
    private string _riskyContractorNames = "";

    public StaffViewModel(StudioSession session) : base(session)
    {
        Editor = new EmployeeEditor(() => Session.Settings);
        NewCommand = new RelayCommand(StartNew);
        SaveCommand = new RelayCommand(Save);
        DeleteCommand = new RelayCommand(Delete, () => !Editor.IsNew);
        _referenceDate = InputParser.ToDateTime(session.Today);
        ResetEditor();
    }

    public override string Title => "인력";

    public override string Subtitle => "직원 정보와 상시근로자 수(5인 기준) 판정";

    public ObservableCollection<EmployeeRow> Employees { get; } = new();

    public ObservableCollection<DayCell> HeadcountDays { get; } = new();

    public EmployeeEditor Editor { get; }

    public RelayCommand NewCommand { get; }

    public RelayCommand SaveCommand { get; }

    public RelayCommand DeleteCommand { get; }

    public EmployeeRow? SelectedEmployee
    {
        get => _selectedEmployee;
        set
        {
            if (!SetProperty(ref _selectedEmployee, value) || _suppressSelection)
            {
                return;
            }

            if (value is not null)
            {
                Editor.Load(value.Model);
                DeleteCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public bool ShowFormer
    {
        get => _showFormer;
        set
        {
            if (SetProperty(ref _showFormer, value))
            {
                RebuildList(Editor.EditingId);
            }
        }
    }

    public string ActiveSummary { get; private set; } = "";

    // ── 상시근로자 수 ───────────────────────────────────────────────

    public DateTime? ReferenceDate
    {
        get => _referenceDate;
        set
        {
            if (SetProperty(ref _referenceDate, value))
            {
                RecalculateHeadcount();
            }
        }
    }

    public bool IncludeRiskyContractors
    {
        get => _includeRiskyContractors;
        set
        {
            if (SetProperty(ref _includeRiskyContractors, value))
            {
                RecalculateHeadcount();
            }
        }
    }

    public int RiskyContractorCount => _riskyContractorCount;

    public string RiskyContractorText => _riskyContractorCount == 0
        ? "근로자성 '높음'인 외주가 없습니다."
        : $"근로자성 '높음' 외주 {_riskyContractorCount}곳({_riskyContractorNames})을 근로자로 보고 계산";

    public bool IsCovered => _headcount?.IsCovered ?? false;

    public string VerdictText => _headcount is null || !_headcount.HasOperatingDays
        ? "계산할 수 없음"
        : _headcount.IsCovered ? "5인 이상 사업장" : "5인 미만 사업장";

    public string AverageText => _headcount is { HasOperatingDays: true } h ? $"평균 {h.Average:0.##}명" : "";

    public string Explanation => _headcount?.Explanation ?? "";

    public string CoverageNote =>
        "5인 미만 사업장에는 해고 제한·부당해고 구제신청, 연차휴가, 연장·야간·휴일 가산수당이 적용되지 않습니다. " +
        "최저임금, 근로계약서·임금명세서 교부, 퇴직금, 해고예고는 규모와 관계없이 적용됩니다. " +
        "연차휴가는 '전 1년간 월 단위로 계속 5명 이상'인지도 따로 봅니다(시행령 제7조의2 ③). " +
        "휴직자·파견근로자 등 세부 포함 기준은 노무사와 확인하세요.";

    public override void Refresh()
    {
        // 편집 중이던 직원이 사라졌으면(삭제·불러오기) 편집 칸을 비웁니다.
        if (Editor.EditingId is { } id && Session.Data.Employees.All(e => e.Id != id))
        {
            ResetEditor();
        }

        RebuildList(Editor.EditingId);
        RecalculateHeadcount();
    }

    public override void OnDataReplaced()
    {
        ResetEditor();
        Refresh();
    }

    private void RebuildList(Guid? keepSelectedId)
    {
        var today = Session.Today;
        var settings = Session.Settings;

        _suppressSelection = true;
        try
        {
            Employees.Clear();
            var rows = Session.Data.Employees
                .Select(e => new EmployeeRow(e, today, settings))
                .Where(r => ShowFormer || r.Model.EndDate is null || r.Model.EndDate >= today)
                .OrderByDescending(r => r.IsActive)
                .ThenBy(r => r.Model.StartDate);
            foreach (var row in rows)
            {
                Employees.Add(row);
            }

            SelectedEmployee = keepSelectedId is { } id ? Employees.FirstOrDefault(r => r.Model.Id == id) : null;
        }
        finally
        {
            _suppressSelection = false;
        }

        var active = Session.Data.Employees.Where(e => e.IsEmployedOn(today)).ToList();
        ActiveSummary = $"오늘 재직 {active.Count}명 · 월 인건비(회사 부담 총비용) " +
                        Fmt.Money(FinanceAnalyzer.StaffMonthlyCost(active, today, settings));
        OnPropertyChanged(nameof(ActiveSummary));
    }

    private void RecalculateHeadcount()
    {
        var data = Session.Data;
        var reference = InputParser.ToDateOnly(ReferenceDate) ?? Session.Today;
        var risky = AlertGenerator.ActiveContractors(data, reference)
            .Where(c => WorkerStatusAssessor.Assess(c.WorkerStatusFlags).Risk == WorkerStatusRisk.High)
            .ToList();
        _riskyContractorCount = risky.Count;
        _riskyContractorNames = string.Join(", ", risky.Select(c => c.Name));

        _headcount = HeadcountCalculator.Calculate(
            data.Employees,
            reference,
            OperatingCalendar.From(data.Settings),
            data.Settings.FoundedDate,
            IncludeRiskyContractors ? risky.Count : 0);

        HeadcountDays.Clear();
        foreach (var day in _headcount.Days)
        {
            HeadcountDays.Add(new DayCell(day, HeadcountCalculator.Threshold));
        }

        OnPropertiesChanged(
            nameof(IsCovered), nameof(VerdictText), nameof(AverageText), nameof(Explanation),
            nameof(RiskyContractorCount), nameof(RiskyContractorText));
    }

    private void StartNew()
    {
        _suppressSelection = true;
        SelectedEmployee = null;
        _suppressSelection = false;
        ResetEditor();
    }

    /// <summary>편집 칸을 '새 직원'으로 비웁니다. 입사일은 오늘로 채워 둡니다.</summary>
    private void ResetEditor()
    {
        Editor.Load(null);
        Editor.StartDate = InputParser.ToDateTime(Session.Today);
        DeleteCommand.RaiseCanExecuteChanged();
    }

    private void Save()
    {
        var data = Session.Data;
        Employee target;
        var isNew = Editor.IsNew;
        if (isNew)
        {
            target = new Employee();
        }
        else
        {
            target = data.Employees.FirstOrDefault(e => e.Id == Editor.EditingId) ?? new Employee();
            isNew = !data.Employees.Contains(target);
        }

        if (!Editor.TryApply(target))
        {
            return;
        }

        if (isNew)
        {
            data.Employees.Add(target);
        }

        if (!CommitChange(isNew ? $"직원 추가: {target.Name}" : $"직원 수정: {target.Name}"))
        {
            return;
        }

        Editor.Load(target);
        RebuildList(target.Id);
        RecalculateHeadcount();
        DeleteCommand.RaiseCanExecuteChanged();
    }

    private void Delete()
    {
        var id = Editor.EditingId;
        var target = Session.Data.Employees.FirstOrDefault(e => e.Id == id);
        if (target is null)
        {
            return;
        }

        if (!Dialogs.Confirm(
                $"{target.Name} 님의 기록을 삭제할까요?\n퇴사했다면 삭제 대신 퇴사일을 입력하세요. 상시근로자 수 계산에 과거 기록이 쓰입니다.",
                "직원 삭제"))
        {
            return;
        }

        Session.Data.Employees.Remove(target);
        if (!CommitChange($"직원 삭제: {target.Name}"))
        {
            return;
        }

        ResetEditor();
        RebuildList(null);
        RecalculateHeadcount();
    }
}
