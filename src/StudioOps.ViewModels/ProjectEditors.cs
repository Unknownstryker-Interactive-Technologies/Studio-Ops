using System.Collections.ObjectModel;
using StudioOps.Core.Models;
using StudioOps.Core.Services;
using StudioOps.ViewModels.Infrastructure;

namespace StudioOps.ViewModels;

/// <summary>프로젝트 정보 편집 칸.</summary>
public sealed class ProjectEditor : ObservableObject
{
    private Guid? _editingId;
    private string _name = "";
    private Option<ProjectStage> _stage = Options.Find(Options.ProjectStages, ProjectStage.Development);
    private DateTime? _startDate;
    private DateTime? _launchDate;
    private Option<GameEngine> _engine = Options.Find(Options.Engines, GameEngine.Other);
    private string _platforms = "";
    private string _monthlyBudgetText = "";
    private string _note = "";
    private string _error = "";

    public IReadOnlyList<Option<ProjectStage>> StageOptions => Options.ProjectStages;

    public IReadOnlyList<Option<GameEngine>> EngineOptions => Options.Engines;

    public Guid? EditingId => _editingId;

    public bool IsNew => _editingId is null;

    public string Header => IsNew ? L.T("새 프로젝트") : L.T("프로젝트 정보");

    public string Name { get => _name; set => SetProperty(ref _name, value); }

    public Option<ProjectStage> SelectedStage
    {
        get => _stage;
        set
        {
            // 화면을 떠날 때 WPF가 콤보박스 선택을 null로 되돌려 보내므로 무시합니다.
            if (value is not null)
            {
                SetProperty(ref _stage, value);
            }
        }
    }

    public DateTime? StartDate { get => _startDate; set => SetProperty(ref _startDate, value); }

    public DateTime? LaunchDate { get => _launchDate; set => SetProperty(ref _launchDate, value); }

    public Option<GameEngine> SelectedEngine
    {
        get => _engine;
        set
        {
            if (value is not null)
            {
                SetProperty(ref _engine, value);
            }
        }
    }

    public string Platforms { get => _platforms; set => SetProperty(ref _platforms, value); }

    /// <summary>월 예산(선택). 프로젝트 전체에 쓸 돈은 상세의 '자원 배정 > 자금'에서 배정합니다.</summary>
    public string MonthlyBudgetText { get => _monthlyBudgetText; set => SetProperty(ref _monthlyBudgetText, value); }

    public string Note { get => _note; set => SetProperty(ref _note, value); }

    public string Error { get => _error; set => SetProperty(ref _error, value); }

    public void Load(Project? project, DateOnly today)
    {
        _editingId = project?.Id;
        Name = project?.Name ?? "";
        SelectedStage = Options.Find(Options.ProjectStages, project?.Stage ?? ProjectStage.Development);
        StartDate = InputParser.ToDateTime(project is null ? today : project.StartDate);
        LaunchDate = InputParser.ToDateTime(project?.LaunchDate);
        SelectedEngine = Options.Find(Options.Engines, project?.Engine ?? GameEngine.Other);
        Platforms = project?.Platforms ?? "";
        MonthlyBudgetText = project?.MonthlyBudget is { } budget ? Fmt.MoneyInput(budget) : "";
        Note = project?.Note ?? "";
        Error = "";
        OnPropertiesChanged(nameof(IsNew), nameof(Header), nameof(EditingId));
    }

    public bool TryApply(Project target)
    {
        var start = InputParser.ToDateOnly(StartDate);
        var launch = InputParser.ToDateOnly(LaunchDate);
        decimal? monthlyBudget = null;
        string? error = null;
        if (string.IsNullOrWhiteSpace(Name))
        {
            error = L.T("프로젝트 이름을 입력하세요.");
        }
        else if (start is { } s && launch is { } l && l < s)
        {
            error = L.T("출시일이 시작일보다 빠릅니다.");
        }
        else if (!string.IsNullOrWhiteSpace(MonthlyBudgetText))
        {
            if (InputParser.TryParseMoney(MonthlyBudgetText, out var parsed))
            {
                monthlyBudget = parsed > 0 ? parsed : null;
            }
            else
            {
                error = L.T("월 예산을 숫자로 입력하세요. 예: 1,500만. 없으면 비워 두세요.");
            }
        }

        if (error is not null)
        {
            Error = error;
            return false;
        }

        target.Name = Name.Trim();
        target.Stage = SelectedStage.Value;
        target.StartDate = start;
        target.LaunchDate = launch;
        target.Engine = SelectedEngine.Value;
        target.Platforms = Platforms.Trim();
        target.MonthlyBudget = monthlyBudget;
        target.Note = Note.Trim();
        Error = "";
        return true;
    }
}

/// <summary>한 사람의 프로젝트 투입 편집 칸.</summary>
public sealed class AssignmentEditor : ObservableObject
{
    private Guid? _editingId;
    private Option<Guid?>? _selectedProject;
    private string _percentText = "100";
    private DateTime? _startDate;
    private DateTime? _endDate;
    private string _error = "";

    public ObservableCollection<Option<Guid?>> ProjectOptions { get; } = new();

    public Guid? EditingId => _editingId;

    public bool IsNew => _editingId is null;

    public string Header => IsNew ? L.T("프로젝트에 넣기") : L.T("투입 고치기");

    public Option<Guid?>? SelectedProject
    {
        get => _selectedProject;
        set
        {
            if (value is not null)
            {
                SetProperty(ref _selectedProject, value);
            }
        }
    }

    public string PercentText { get => _percentText; set => SetProperty(ref _percentText, value); }

    public DateTime? StartDate { get => _startDate; set => SetProperty(ref _startDate, value); }

    public DateTime? EndDate { get => _endDate; set => SetProperty(ref _endDate, value); }

    public string Error { get => _error; set => SetProperty(ref _error, value); }

    /// <summary>프로젝트 목록을 다시 채웁니다(첫 항목 '프로젝트를 고르세요'는 값 없음).</summary>
    public void SetProjects(StudioData data, Guid? keep)
    {
        var options = Pickers.Projects(data, L.T("프로젝트를 고르세요"), keep);
        SelectedProject = Pickers.Replace(ProjectOptions, options, keep);
    }

    public void Load(Assignment? assignment, Guid? projectId, int percent, DateOnly? start)
    {
        _editingId = assignment?.Id;
        SelectedProject = ProjectOptions.FirstOrDefault(o => o.Value == (assignment?.ProjectId ?? projectId)) ?? ProjectOptions.FirstOrDefault();
        PercentText = (assignment?.Percent ?? percent).ToString(System.Globalization.CultureInfo.InvariantCulture);
        StartDate = InputParser.ToDateTime(assignment is null ? start : assignment.StartDate);
        EndDate = InputParser.ToDateTime(assignment?.EndDate);
        Error = "";
        OnPropertiesChanged(nameof(IsNew), nameof(Header), nameof(EditingId));
    }

    public bool TryRead(out Guid projectId, out int percent, out DateOnly? start, out DateOnly? end)
    {
        projectId = Guid.Empty;
        start = InputParser.ToDateOnly(StartDate);
        end = InputParser.ToDateOnly(EndDate);
        percent = 0;
        string? error = null;
        if (SelectedProject?.Value is not { } id)
        {
            error = L.T("프로젝트를 고르세요.");
        }
        else if (!InputParser.TryParseInt(PercentText?.Trim().TrimEnd('%'), 1, 100, out percent))
        {
            error = L.T("투입률은 1~100 사이 숫자(%)로 입력하세요.");
        }
        else if (start is { } s && end is { } e && e < s)
        {
            error = L.T("끝나는 날이 시작일보다 빠릅니다.");
        }
        else
        {
            projectId = id;
        }

        Error = error ?? "";
        return error is null;
    }
}

/// <summary>비용 기록 편집 칸(한 번 낸 돈 / 매달 나가는 돈).</summary>
public sealed class CostEditor : ObservableObject
{
    private Guid? _editingId;
    private bool _isRecurring;
    private string _title = "";
    private Option<ExpenseCategory> _category = Options.Find(Options.ExpenseCategories, ExpenseCategory.Other);
    private Option<Guid?>? _selectedProject;
    private string _amountText = "";
    private DateTime? _date;
    private DateTime? _startDate;
    private bool _active = true;
    private string _note = "";
    private string _error = "";

    public IReadOnlyList<Option<ExpenseCategory>> CategoryOptions => Options.ExpenseCategories;

    public ObservableCollection<Option<Guid?>> ProjectOptions { get; } = new();

    public Guid? EditingId => _editingId;

    public bool IsNew => _editingId is null;

    public string Header => IsNew ? L.T("비용 추가") : IsRecurring ? L.T("매달 나가는 돈 고치기") : L.T("한 번 낸 돈 고치기");

    /// <summary>매달 나가는 돈인지. 새로 넣을 때만 바꿀 수 있습니다.</summary>
    public bool IsRecurring
    {
        get => _isRecurring;
        set
        {
            if (IsNew && SetProperty(ref _isRecurring, value))
            {
                OnPropertiesChanged(nameof(IsOneOff), nameof(AmountLabel), nameof(Header));
            }
        }
    }

    /// <summary>한 번 낸 돈인지(IsRecurring의 반대, 고르기 단추용).</summary>
    public bool IsOneOff
    {
        get => !_isRecurring;
        set => IsRecurring = !value;
    }

    public bool CanChangeKind => IsNew;

    public string AmountLabel => _isRecurring ? L.T("월 금액 (원)") : L.T("금액 (원)");

    public string Title { get => _title; set => SetProperty(ref _title, value); }

    public Option<ExpenseCategory> SelectedCategory
    {
        get => _category;
        set
        {
            if (value is not null && SetProperty(ref _category, value))
            {
                OnPropertyChanged(nameof(CategoryHelp));
            }
        }
    }

    /// <summary>고른 종류의 설명과 예(비용 종류 안내에서).</summary>
    public string CategoryHelp => CostGuide.For(_category.Value) is { } entry ? L.F("{0} 예: {1}", entry.What, entry.Examples) : "";

    public Option<Guid?>? SelectedProject
    {
        get => _selectedProject;
        set
        {
            if (value is not null)
            {
                SetProperty(ref _selectedProject, value);
            }
        }
    }

    public string AmountText { get => _amountText; set => SetProperty(ref _amountText, value); }

    public DateTime? Date { get => _date; set => SetProperty(ref _date, value); }

    public DateTime? StartDate { get => _startDate; set => SetProperty(ref _startDate, value); }

    public bool Active { get => _active; set => SetProperty(ref _active, value); }

    public string Note { get => _note; set => SetProperty(ref _note, value); }

    public string Error { get => _error; set => SetProperty(ref _error, value); }

    public void SetProjects(StudioData data, Guid? keep)
    {
        SelectedProject = Pickers.Replace(ProjectOptions, Pickers.Projects(data, keep: keep), keep);
    }

    public void LoadNew(Guid? projectId, DateOnly today)
    {
        _editingId = null;
        _isRecurring = false;
        Title = "";
        SelectedCategory = Options.Find(Options.ExpenseCategories, ExpenseCategory.Other);
        SelectedProject = ProjectOptions.FirstOrDefault(o => o.Value == projectId) ?? ProjectOptions.FirstOrDefault();
        AmountText = "";
        Date = InputParser.ToDateTime(today);
        StartDate = InputParser.ToDateTime(today);
        Active = true;
        Note = "";
        Error = "";
        RaiseAll();
    }

    public void Load(Spending spending)
    {
        _editingId = spending.Id;
        _isRecurring = false;
        Title = spending.Title;
        SelectedCategory = Options.Find(Options.ExpenseCategories, spending.Category);
        SelectedProject = ProjectOptions.FirstOrDefault(o => o.Value == spending.ProjectId) ?? ProjectOptions.FirstOrDefault();
        AmountText = Fmt.MoneyInput(spending.Amount);
        Date = InputParser.ToDateTime(spending.Date);
        StartDate = null;
        Active = true;
        Note = spending.Note;
        Error = "";
        RaiseAll();
    }

    public void Load(RecurringExpense expense)
    {
        _editingId = expense.Id;
        _isRecurring = true;
        Title = expense.Name;
        SelectedCategory = Options.Find(Options.ExpenseCategories, expense.Category);
        SelectedProject = ProjectOptions.FirstOrDefault(o => o.Value == expense.ProjectId) ?? ProjectOptions.FirstOrDefault();
        AmountText = Fmt.MoneyInput(expense.MonthlyAmount);
        Date = null;
        StartDate = InputParser.ToDateTime(expense.StartDate);
        Active = expense.Active;
        Note = expense.Note;
        Error = "";
        RaiseAll();
    }

    /// <summary>입력값 확인. 성공하면 금액과 날짜를 돌려줍니다.</summary>
    public bool TryRead(out decimal amount, out DateOnly date, out DateOnly? start)
    {
        amount = 0;
        date = default;
        start = InputParser.ToDateOnly(StartDate);
        string? error = null;
        if (string.IsNullOrWhiteSpace(Title))
        {
            error = L.T("무엇에 쓴 돈인지 입력하세요. 예: Steam Direct 등록비");
        }
        else if (!InputParser.TryParseMoney(AmountText, out amount) || amount < 0)
        {
            error = IsRecurring ? L.T("월 금액을 숫자로 입력하세요. 예: 180,000") : L.T("금액을 숫자로 입력하세요. 예: 135,000");
        }
        else if (IsOneOff)
        {
            if (InputParser.ToDateOnly(Date) is { } d)
            {
                date = d;
            }
            else
            {
                error = L.T("낸 날짜를 입력하세요.");
            }
        }

        Error = error ?? "";
        return error is null;
    }

    private void RaiseAll() =>
        OnPropertiesChanged(nameof(IsNew), nameof(Header), nameof(IsRecurring), nameof(IsOneOff), nameof(CanChangeKind),
            nameof(AmountLabel), nameof(EditingId), nameof(CategoryHelp));
}

/// <summary>스토어 수수료·엔진 로열티 계산기.</summary>
public sealed class FeeCalculator : ObservableObject
{
    private string _grossText = L.T("1억");
    private Option<SalesChannel> _channel = Options.SalesChannels[0];
    private Option<GameEngine> _engine = Options.Find(Options.Engines, GameEngine.Unity);
    private string _rateText = Fmt.MoneyInput(CostGuide.ReferenceKrwPerUsd);
    private string _customRateText = "5";
    private string _error = "";
    private FeeEstimate? _result;

    public FeeCalculator()
    {
        Recalculate();
    }

    public IReadOnlyList<Option<SalesChannel>> ChannelOptions => Options.SalesChannels;

    public IReadOnlyList<Option<GameEngine>> EngineOptions => Options.Engines;

    public string GrossText
    {
        get => _grossText;
        set
        {
            if (SetProperty(ref _grossText, value))
            {
                Recalculate();
            }
        }
    }

    public Option<SalesChannel> SelectedChannel
    {
        get => _channel;
        set
        {
            if (value is not null && SetProperty(ref _channel, value))
            {
                OnPropertyChanged(nameof(IsCustom));
                Recalculate();
            }
        }
    }

    public bool IsCustom => _channel.Value == SalesChannel.Custom;

    public Option<GameEngine> SelectedEngine
    {
        get => _engine;
        set
        {
            if (value is not null && SetProperty(ref _engine, value))
            {
                Recalculate();
            }
        }
    }

    public string RateText
    {
        get => _rateText;
        set
        {
            if (SetProperty(ref _rateText, value))
            {
                Recalculate();
            }
        }
    }

    public string RateNote => L.F("원/달러 — 기본값은 {0}", CostGuide.ReferenceRateNote);

    public string CustomRateText
    {
        get => _customRateText;
        set
        {
            if (SetProperty(ref _customRateText, value))
            {
                Recalculate();
            }
        }
    }

    public string Error { get => _error; private set => SetProperty(ref _error, value); }

    public bool HasResult => _result is not null;

    public string StoreFeeText => _result is { } r ? Fmt.Money(r.StoreFee) : "—";

    public string RoyaltyText => _result is { } r ? Fmt.Money(r.EngineRoyalty) : "—";

    public string NetText => _result is { } r ? Fmt.Money(r.Net) : "—";

    public string NetShareText => _result is { Gross: > 0 } r ? L.F("판매액의 {0:0.#}%", r.Net / r.Gross * 100) : "";

    public IReadOnlyList<string> Notes => _result?.Notes ?? Array.Empty<string>();

    /// <summary>프로젝트의 엔진으로 맞춥니다(프로젝트를 고를 때).</summary>
    public void UseEngine(GameEngine engine) => SelectedEngine = Options.Find(Options.Engines, engine);

    private void Recalculate()
    {
        string? error = null;
        decimal customRate = 0;
        if (!InputParser.TryParseMoney(GrossText, out var gross))
        {
            error = L.T("판매액을 숫자로 입력하세요. 예: 1억 2천만");
        }
        else if (!InputParser.TryParseMoney(RateText, out var rate) || rate <= 0)
        {
            error = L.T("환율(1달러에 몇 원인지)을 숫자로 입력하세요. 예: 1,350");
        }
        else if (IsCustom && !InputParser.TryParsePercent(CustomRateText, out customRate))
        {
            error = L.T("수수료율을 숫자(%)로 입력하세요. 예: 5");
        }
        else
        {
            _result = FeeEstimator.Estimate(gross, SelectedChannel.Value, SelectedEngine.Value, rate, customRate);
        }

        if (error is not null)
        {
            _result = null;
        }

        Error = error ?? "";
        OnPropertiesChanged(nameof(HasResult), nameof(StoreFeeText), nameof(RoyaltyText), nameof(NetText), nameof(NetShareText), nameof(Notes));
    }
}
