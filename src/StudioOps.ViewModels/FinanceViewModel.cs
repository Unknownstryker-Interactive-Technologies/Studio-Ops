using System.Collections.ObjectModel;
using StudioOps.Core.Models;
using StudioOps.Core.Services;
using StudioOps.ViewModels.Infrastructure;

namespace StudioOps.ViewModels;

public sealed class CashRow
{
    public CashRow(CashSnapshot model) => Model = model;
    public CashSnapshot Model { get; }
    public string DateText => Fmt.Date(Model.Date);
    public string BalanceText => Fmt.Money(Model.Balance);
    public string Note => Model.Note;
}

public sealed class RevenueRow
{
    public RevenueRow(RevenueRecord model, string projectName = "")
    {
        Model = model;
        ProjectName = projectName;
    }

    public RevenueRecord Model { get; }
    public string ProjectName { get; }
    public string MonthText => Model.Period.ToString();
    public string AmountText => Fmt.Money(Model.Amount);
    public string Source => Model.Source;
    public string Note => Model.Note;
}

public sealed class ExpenseRow
{
    public ExpenseRow(RecurringExpense model, string projectName, DateOnly today)
    {
        Model = model;
        ProjectName = projectName;
        IsCharged = model.IsChargedOn(today);
        StartText = model.StartDate is { } start ? Fmt.Date(start) : L.T("처음부터");
        StatusText = IsCharged
            ? L.T("사용 중")
            : model.StartDate is { } s && s > today
                ? L.T("시작 전")
                : model.EndDate is { } end ? L.F("{0}까지", Fmt.Date(end)) : L.T("중지");
    }

    public RecurringExpense Model { get; }
    public string ProjectName { get; }

    /// <summary>오늘 내고 있는지(사용 중이고 시작일~끝나는 날 안).</summary>
    public bool IsCharged { get; }

    public string StartText { get; }

    /// <summary>사용 중 / 2026-10-10까지 / 중지 / 시작 전.</summary>
    public string StatusText { get; }

    public string Name => Model.Name;
    public string CategoryLabel => DisplayNames.Of(Model.Category);
    public string AmountText => Fmt.Money(Model.MonthlyAmount);
}

public sealed class FinanceViewModel : PageViewModel
{
    private CashRow? _selectedCash;
    private DateTime? _newCashDate;
    private string _newCashAmountText = "";
    private string _newCashNote = "";
    private string _cashError = "";

    private RevenueRow? _selectedRevenue;
    private string _newRevenueMonthText = "";
    private string _newRevenueAmountText = "";
    private string _newRevenueSource = "";
    private string _newRevenueNote = "";
    private string _revenueError = "";
    private Option<Guid?>? _newRevenueProject;

    private ExpenseRow? _selectedExpense;
    private Guid? _editingExpenseId;
    private string _expenseName = "";
    private Option<ExpenseCategory> _expenseCategory = Options.ExpenseCategories[0];
    private string _expenseAmountText = "";
    private bool _expenseActive = true;
    private string _expenseNote = "";
    private string _expenseError = "";
    private Option<Guid?>? _expenseProject;
    private DateTime? _expenseStartDate;
    private bool _suppress;

    public FinanceViewModel(StudioSession session) : base(session)
    {
        AddCashCommand = new RelayCommand(AddCash);
        DeleteCashCommand = new RelayCommand(DeleteCash, () => _selectedCash is not null);
        AddRevenueCommand = new RelayCommand(AddRevenue);
        DeleteRevenueCommand = new RelayCommand(DeleteRevenue, () => _selectedRevenue is not null);
        NewExpenseCommand = new RelayCommand(NewExpense);
        SaveExpenseCommand = new RelayCommand(SaveExpense);
        DeleteExpenseCommand = new RelayCommand(DeleteExpense, () => _editingExpenseId is not null);
        ResetInputs();
        LoadExpense(null);
    }

    public override string Title => L.T("자금");

    public override string Subtitle => L.T("현금·매출·고정비로 월 소진액과 런웨이 계산");

    public ObservableCollection<KpiTile> Tiles { get; } = new();

    public ObservableCollection<BarItem> RevenueBars { get; } = new();

    public string RevenueChartCaption { get; private set; } = "";

    /// <summary>최근 12개월에 매출 기록이 하나라도 있는지(없으면 그래프 자리에 안내를 보임).</summary>
    public bool HasRevenueInChart { get; private set; }

    public string RunwayNote =>
        L.T("게임 매출은 출시 직후가 정점이라 평균보다 '최근 12개월 중 가장 낮은 달'로 계산합니다. 외주비는 최근 6개월 발주액 평균(취소 제외)입니다.");

    // ── 현금 ───────────────────────────────────────────────────────

    public ObservableCollection<CashRow> CashRows { get; } = new();

    public CashRow? SelectedCash
    {
        get => _selectedCash;
        set
        {
            if (SetProperty(ref _selectedCash, value))
            {
                DeleteCashCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public DateTime? NewCashDate { get => _newCashDate; set => SetProperty(ref _newCashDate, value); }

    public string NewCashAmountText { get => _newCashAmountText; set => SetProperty(ref _newCashAmountText, value); }

    public string NewCashNote { get => _newCashNote; set => SetProperty(ref _newCashNote, value); }

    public string CashError { get => _cashError; private set => SetProperty(ref _cashError, value); }

    public RelayCommand AddCashCommand { get; }

    public RelayCommand DeleteCashCommand { get; }

    // ── 매출 ───────────────────────────────────────────────────────

    public ObservableCollection<RevenueRow> RevenueRows { get; } = new();

    public RevenueRow? SelectedRevenue
    {
        get => _selectedRevenue;
        set
        {
            if (SetProperty(ref _selectedRevenue, value))
            {
                DeleteRevenueCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public string NewRevenueMonthText { get => _newRevenueMonthText; set => SetProperty(ref _newRevenueMonthText, value); }

    public string NewRevenueAmountText { get => _newRevenueAmountText; set => SetProperty(ref _newRevenueAmountText, value); }

    public string NewRevenueSource { get => _newRevenueSource; set => SetProperty(ref _newRevenueSource, value); }

    public string NewRevenueNote { get => _newRevenueNote; set => SetProperty(ref _newRevenueNote, value); }

    /// <summary>매출이 어느 프로젝트(게임)에서 나왔는지. 프로젝트 화면의 매출·손익에 더해집니다.</summary>
    public ObservableCollection<Option<Guid?>> RevenueProjectOptions { get; } = new();

    public Option<Guid?>? NewRevenueProject
    {
        get => _newRevenueProject;
        set
        {
            if (value is not null)
            {
                SetProperty(ref _newRevenueProject, value);
            }
        }
    }

    public string RevenueError { get => _revenueError; private set => SetProperty(ref _revenueError, value); }

    public RelayCommand AddRevenueCommand { get; }

    public RelayCommand DeleteRevenueCommand { get; }

    // ── 고정비 ─────────────────────────────────────────────────────

    public ObservableCollection<ExpenseRow> ExpenseRows { get; } = new();

    public IReadOnlyList<Option<ExpenseCategory>> ExpenseCategoryOptions => Options.ExpenseCategories;

    public ExpenseRow? SelectedExpense
    {
        get => _selectedExpense;
        set
        {
            if (!SetProperty(ref _selectedExpense, value) || _suppress || value is null)
            {
                return;
            }

            LoadExpense(value.Model);
        }
    }

    public string ExpenseHeader => _editingExpenseId is null ? L.T("새 고정비") : L.T("고정비 수정");

    public string ExpenseName { get => _expenseName; set => SetProperty(ref _expenseName, value); }

    public Option<ExpenseCategory> SelectedExpenseCategory
    {
        get => _expenseCategory;
        set
        {
            // 화면을 떠날 때 WPF가 콤보박스 선택을 null로 되돌려 보내므로 무시합니다(값이 기본값으로 바뀌는 것 방지).
            if (value is not null)
            {
                SetProperty(ref _expenseCategory, value);
            }
        }
    }

    public string ExpenseAmountText { get => _expenseAmountText; set => SetProperty(ref _expenseAmountText, value); }

    public bool ExpenseActive { get => _expenseActive; set => SetProperty(ref _expenseActive, value); }

    public string ExpenseNote { get => _expenseNote; set => SetProperty(ref _expenseNote, value); }

    public ObservableCollection<Option<Guid?>> ExpenseProjectOptions { get; } = new();

    /// <summary>처음 낸 날. 비워 두면 처음부터 낸 것으로 봅니다(프로젝트 누적 비용 계산에 씀).</summary>
    public DateTime? ExpenseStartDate { get => _expenseStartDate; set => SetProperty(ref _expenseStartDate, value); }

    public Option<Guid?>? SelectedExpenseProject
    {
        get => _expenseProject;
        set
        {
            if (value is not null)
            {
                SetProperty(ref _expenseProject, value);
            }
        }
    }

    public string ExpenseError { get => _expenseError; private set => SetProperty(ref _expenseError, value); }

    public RelayCommand NewExpenseCommand { get; }

    public RelayCommand SaveExpenseCommand { get; }

    public RelayCommand DeleteExpenseCommand { get; }

    public override void Refresh()
    {
        var data = Session.Data;
        var today = Session.Today;
        var settings = data.Settings;
        if (_editingExpenseId is { } expenseId && data.Expenses.All(e => e.Id != expenseId))
        {
            LoadExpense(null);
        }

        var summary = FinanceAnalyzer.Summarize(data, today);
        NewRevenueProject = Pickers.Replace(RevenueProjectOptions, Pickers.Projects(data, keep: _newRevenueProject?.Value), _newRevenueProject?.Value);
        SelectedExpenseProject = Pickers.Replace(ExpenseProjectOptions, Pickers.Projects(data, keep: _expenseProject?.Value), _expenseProject?.Value);

        Tiles.Clear();
        Tiles.Add(new KpiTile(L.T("현금 잔고"), Fmt.Money(summary.Cash), summary.CashDate is { } d ? L.F("{0} 기록", Fmt.Date(d)) : L.T("아래에서 입력")));
        Tiles.Add(new KpiTile(
            L.T("월 소진액"),
            Fmt.Money(summary.MonthlyBurn),
            L.F("인건비 {0} + 고정비 {1} + 외주 평균 {2}", Fmt.Money(summary.MonthlyStaffCost), Fmt.Money(summary.MonthlyFixedExpenses), Fmt.Money(summary.AverageMonthlyOutsourcing))));
        var noBurn = summary.MonthlyBurn <= 0;
        Tiles.Add(new KpiTile(
            L.T("런웨이 (매출 0 가정)"),
            summary.Cash is null || noBurn ? "—" : Fmt.Months(summary.RunwayMonthsNoRevenue),
            noBurn ? DashboardViewModel.NoBurnCaption : L.F("채용 기준 {0}개월", settings.MinRunwayMonths),
            summary.Cash is null || noBurn ? Tone.Neutral
                : summary.RunwayMonthsNoRevenue is null || summary.RunwayMonthsNoRevenue >= settings.MinRunwayMonths ? Tone.Good
                : summary.RunwayMonthsNoRevenue < 6 ? Tone.Critical : Tone.Warning));
        Tiles.Add(new KpiTile(
            L.T("런웨이 (보수적 매출)"),
            summary.Cash is null || noBurn ? "—" : Fmt.Months(summary.RunwayMonthsConservative),
            noBurn
                ? DashboardViewModel.NoBurnCaption
                : summary.RevenueMonthsConsidered == 0
                    ? L.T("매출 기록이 없어 매출 0으로 계산")
                    : summary.CoveredByRevenue
                        ? L.F("최저 월매출 {0}만으로도 소진액을 넘습니다", Fmt.Money(summary.ConservativeMonthlyRevenue))
                        : L.F("최근 {0}개월 중 최저 월매출 {1} 반영", summary.RevenueMonthsConsidered, Fmt.Money(summary.ConservativeMonthlyRevenue)),
            !noBurn && summary.CoveredByRevenue ? Tone.Good : Tone.Neutral));

        var lastComplete = YearMonth.From(today).AddMonths(-1);
        var series = FinanceAnalyzer.MonthlyRevenue(data.Revenues, lastComplete.AddMonths(-11), lastComplete);
        RevenueBars.Clear();
        foreach (var bar in BarItem.Build(
                     series,
                     m => summary.MonthlyBurn > 0 && m.Amount >= summary.MonthlyBurn,
                     m => $"{m.Month.ToDisplay()}: {Fmt.Money(m.Amount)}"))
        {
            RevenueBars.Add(bar);
        }

        RevenueChartCaption = L.F("최근 12개월 매출 · 월 소진액({0}) 이상인 달은 강조", Fmt.Money(summary.MonthlyBurn));
        HasRevenueInChart = series.Any(m => m.Amount > 0);
        OnPropertiesChanged(nameof(RevenueChartCaption), nameof(HasRevenueInChart));

        RebuildLists();
    }

    public override void OnDataReplaced()
    {
        LoadExpense(null);
        ResetInputs();
        CashError = "";
        RevenueError = "";
        Refresh();
    }

    private void RebuildLists()
    {
        var data = Session.Data;
        _suppress = true;
        try
        {
            CashRows.Clear();
            foreach (var c in data.CashSnapshots.OrderByDescending(c => c.Date))
            {
                CashRows.Add(new CashRow(c));
            }

            RevenueRows.Clear();
            foreach (var r in data.Revenues.OrderByDescending(r => r.Period).ThenBy(r => r.Source, StringComparer.CurrentCulture))
            {
                RevenueRows.Add(new RevenueRow(r, r.ProjectId is null ? "" : Pickers.ProjectName(data, r.ProjectId)));
            }

            var today = Session.Today;
            ExpenseRows.Clear();
            foreach (var e in data.Expenses.OrderByDescending(e => e.IsChargedOn(today)).ThenByDescending(e => e.MonthlyAmount))
            {
                ExpenseRows.Add(new ExpenseRow(e, e.ProjectId is null ? L.T("공통") : Pickers.ProjectName(data, e.ProjectId), today));
            }

            SelectedCash = null;
            SelectedRevenue = null;
            SelectedExpense = _editingExpenseId is { } id ? ExpenseRows.FirstOrDefault(r => r.Model.Id == id) : null;
        }
        finally
        {
            _suppress = false;
        }
    }

    private void ResetInputs()
    {
        var today = Session.Today;
        NewCashDate = InputParser.ToDateTime(today);
        NewCashAmountText = "";
        NewCashNote = "";
        NewRevenueMonthText = YearMonth.From(today).AddMonths(-1).ToString();
        NewRevenueAmountText = "";
        NewRevenueNote = "";
    }

    private void AddCash()
    {
        var date = InputParser.ToDateOnly(NewCashDate);
        if (date is null)
        {
            CashError = L.T("날짜를 입력하세요.");
            return;
        }

        if (!InputParser.TryParseMoney(NewCashAmountText, out var amount))
        {
            CashError = L.T("잔고를 숫자로 입력하세요. 예: 185,000,000 또는 1억 8500만");
            return;
        }

        CashError = "";
        Session.Data.CashSnapshots.Add(new CashSnapshot { Date = date.Value, Balance = amount, Note = NewCashNote.Trim() });
        if (!CommitChange(L.F("현금 잔고 기록: {0}", Fmt.Money(amount))))
        {
            return;
        }

        NewCashAmountText = "";
        NewCashNote = "";
        Refresh();
    }

    private void DeleteCash()
    {
        if (_selectedCash is null || !Dialogs.Confirm(L.F("{0} 잔고 기록을 삭제할까요?", _selectedCash.DateText), L.T("현금 기록 삭제")))
        {
            return;
        }

        Session.Data.CashSnapshots.Remove(_selectedCash.Model);
        if (!CommitChange(L.T("현금 잔고 기록 삭제")))
        {
            return;
        }

        Refresh();
    }

    private void AddRevenue()
    {
        if (!YearMonth.TryParse(NewRevenueMonthText, out var month))
        {
            RevenueError = L.T("월을 2026-09 형식으로 입력하세요.");
            return;
        }

        if (!InputParser.TryParseMoney(NewRevenueAmountText, out var amount))
        {
            RevenueError = L.T("매출을 숫자로 입력하세요. 플랫폼 수수료를 뺀 실제 입금액 기준을 권장합니다.");
            return;
        }

        RevenueError = "";
        Session.Data.Revenues.Add(new RevenueRecord
        {
            Year = month.Year,
            Month = month.Month,
            Amount = amount,
            Source = NewRevenueSource.Trim(),
            Note = NewRevenueNote.Trim(),
            ProjectId = NewRevenueProject?.Value is { } projectId && Session.Data.FindProject(projectId) is not null ? projectId : null,
        });
        if (!CommitChange(L.F("매출 기록: {0} {1}", month, Fmt.Money(amount))))
        {
            return;
        }

        NewRevenueAmountText = "";
        NewRevenueNote = "";
        Refresh();
    }

    private void DeleteRevenue()
    {
        if (_selectedRevenue is null
            || !Dialogs.Confirm(L.F("{0} {1} 매출 기록을 삭제할까요?", _selectedRevenue.MonthText, _selectedRevenue.Source), L.T("매출 기록 삭제")))
        {
            return;
        }

        Session.Data.Revenues.Remove(_selectedRevenue.Model);
        if (!CommitChange(L.T("매출 기록 삭제")))
        {
            return;
        }

        Refresh();
    }

    private void LoadExpense(RecurringExpense? expense)
    {
        _editingExpenseId = expense?.Id;
        ExpenseName = expense?.Name ?? "";
        SelectedExpenseCategory = Options.Find(Options.ExpenseCategories, expense?.Category ?? ExpenseCategory.Other);
        ExpenseAmountText = expense is null ? "" : Fmt.MoneyInput(expense.MonthlyAmount);
        ExpenseActive = expense?.Active ?? true;
        ExpenseNote = expense?.Note ?? "";
        SelectedExpenseProject = Pickers.Replace(ExpenseProjectOptions, Pickers.Projects(Session.Data, keep: expense?.ProjectId), expense?.ProjectId);
        ExpenseStartDate = InputParser.ToDateTime(expense is null ? Session.Today : expense.StartDate);
        ExpenseError = "";
        OnPropertyChanged(nameof(ExpenseHeader));
        DeleteExpenseCommand.RaiseCanExecuteChanged();
    }

    private void NewExpense()
    {
        _suppress = true;
        SelectedExpense = null;
        _suppress = false;
        LoadExpense(null);
    }

    private void SaveExpense()
    {
        if (string.IsNullOrWhiteSpace(ExpenseName))
        {
            ExpenseError = L.T("항목 이름을 입력하세요.");
            return;
        }

        if (!InputParser.TryParseMoney(ExpenseAmountText, out var amount))
        {
            ExpenseError = L.T("월 금액을 숫자로 입력하세요.");
            return;
        }

        var data = Session.Data;
        var today = Session.Today;
        var existing = _editingExpenseId is { } id ? data.Expenses.FirstOrDefault(e => e.Id == id) : null;

        // 멈췄던 고정비를 다시 켜면 예전 기록은 그대로 두고 오늘부터 새 기록으로(멈춘 동안의 비용이 잡히지 않게).
        var resumed = ResumesAsNew(existing, ExpenseActive, today);
        var target = resumed || existing is null ? new RecurringExpense() : existing;
        var isNew = !ReferenceEquals(target, existing);
        var start = InputParser.ToDateOnly(ExpenseStartDate);
        if (resumed && (start is null || start <= existing!.EndDate))
        {
            start = today;
        }

        var end = RecurringEnd(target, ExpenseActive, today);
        if (start is { } s && end is { } e && e < s)
        {
            ExpenseError = L.F("시작일이 끝난 날({0})보다 늦습니다.", Fmt.Date(e));
            return;
        }

        target.StartDate = start;
        target.EndDate = end;
        target.Name = ExpenseName.Trim();
        target.Category = SelectedExpenseCategory.Value;
        target.MonthlyAmount = amount;
        target.Active = ExpenseActive;
        target.Note = ExpenseNote.Trim();
        target.ProjectId = SelectedExpenseProject?.Value is { } projectId && data.FindProject(projectId) is not null ? projectId : null;
        if (isNew)
        {
            data.Expenses.Add(target);
        }

        ExpenseError = "";
        var message = resumed
            ? L.F("고정비 다시 사용: {0} (오늘부터 새 기록, 멈춘 동안은 비용에서 빠짐)", target.Name)
            : isNew ? L.F("고정비 추가: {0}", target.Name) : L.F("고정비 수정: {0}", target.Name);
        if (!CommitChange(message))
        {
            return;
        }

        LoadExpense(target);
        Refresh();
    }

    /// <summary>
    /// 저장할 끝나는 날: '사용 중'을 끄면 오늘(이미 지난 끝나는 날이 있으면 그날)로 남겨 지난 달 비용 계산이 그대로 남게 하고,
    /// 다시 켜면 지웁니다(오늘 전에 멈췄던 것을 다시 켜는 경우는 <see cref="ResumesAsNew"/>로 새 기록을 만듦). 그대로면 바꾸지 않습니다.
    /// </summary>
    public static DateOnly? RecurringEnd(RecurringExpense target, bool active, DateOnly today) =>
        target.Active && !active ? (target.EndDate is { } end && end <= today ? end : today)
        : !target.Active && active ? null
        : target.EndDate;

    /// <summary>
    /// 멈췄던(끝난 날이 오늘 전인) 매달 비용을 다시 켜는지. 그러면 예전 기록은 그대로 두고 오늘부터 새 기록으로 시작합니다.
    /// 같은 날 껐다 켠 것이면 그냥 끝나는 날만 지웁니다.
    /// </summary>
    public static bool ResumesAsNew(RecurringExpense? existing, bool active, DateOnly today) =>
        existing is { Active: false, EndDate: { } end } && active && end < today;

    private void DeleteExpense()
    {
        var target = _editingExpenseId is { } id ? Session.Data.Expenses.FirstOrDefault(e => e.Id == id) : null;
        if (target is null || !Dialogs.Confirm(L.F("'{0}' 고정비를 삭제할까요? 잠시 멈춘 것이라면 '사용 중'을 끄세요.", target.Name), L.T("고정비 삭제")))
        {
            return;
        }

        Session.Data.Expenses.Remove(target);
        if (!CommitChange(L.F("고정비 삭제: {0}", target.Name)))
        {
            return;
        }

        LoadExpense(null);
        Refresh();
    }
}
