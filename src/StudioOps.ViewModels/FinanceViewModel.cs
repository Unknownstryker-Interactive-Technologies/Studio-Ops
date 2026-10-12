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
    public RevenueRow(RevenueRecord model) => Model = model;
    public RevenueRecord Model { get; }
    public string MonthText => Model.Period.ToString();
    public string AmountText => Fmt.Money(Model.Amount);
    public string Source => Model.Source;
    public string Note => Model.Note;
}

public sealed class ExpenseRow
{
    public ExpenseRow(RecurringExpense model) => Model = model;
    public RecurringExpense Model { get; }
    public string Name => Model.Active ? Model.Name : $"{Model.Name} (중지)";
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

    private ExpenseRow? _selectedExpense;
    private Guid? _editingExpenseId;
    private string _expenseName = "";
    private Option<ExpenseCategory> _expenseCategory = Options.ExpenseCategories[0];
    private string _expenseAmountText = "";
    private bool _expenseActive = true;
    private string _expenseNote = "";
    private string _expenseError = "";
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

    public override string Title => "자금";

    public override string Subtitle => "현금·매출·고정비로 월 소진액과 런웨이 계산";

    public ObservableCollection<KpiTile> Tiles { get; } = new();

    public ObservableCollection<BarItem> RevenueBars { get; } = new();

    public string RevenueChartCaption { get; private set; } = "";

    /// <summary>최근 12개월에 매출 기록이 하나라도 있는지(없으면 그래프 자리에 안내를 보임).</summary>
    public bool HasRevenueInChart { get; private set; }

    public string RunwayNote =>
        "게임 매출은 출시 직후가 정점이라 평균보다 '최근 12개월 중 가장 낮은 달'로 계산합니다. " +
        "외주비는 최근 6개월 발주액 평균(취소 제외)입니다.";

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

    public string ExpenseHeader => _editingExpenseId is null ? "새 고정비" : "고정비 수정";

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

        Tiles.Clear();
        Tiles.Add(new KpiTile("현금 잔고", Fmt.Money(summary.Cash), summary.CashDate is { } d ? $"{Fmt.Date(d)} 기록" : "아래에서 입력"));
        Tiles.Add(new KpiTile(
            "월 소진액",
            Fmt.Money(summary.MonthlyBurn),
            $"인건비 {Fmt.Money(summary.MonthlyStaffCost)} + 고정비 {Fmt.Money(summary.MonthlyFixedExpenses)} + 외주 평균 {Fmt.Money(summary.AverageMonthlyOutsourcing)}"));
        var noBurn = summary.MonthlyBurn <= 0;
        Tiles.Add(new KpiTile(
            "런웨이 (매출 0 가정)",
            summary.Cash is null || noBurn ? "—" : Fmt.Months(summary.RunwayMonthsNoRevenue),
            noBurn ? DashboardViewModel.NoBurnCaption : $"채용 기준 {settings.MinRunwayMonths}개월",
            summary.Cash is null || noBurn ? Tone.Neutral
                : summary.RunwayMonthsNoRevenue is null || summary.RunwayMonthsNoRevenue >= settings.MinRunwayMonths ? Tone.Good
                : summary.RunwayMonthsNoRevenue < 6 ? Tone.Critical : Tone.Warning));
        Tiles.Add(new KpiTile(
            "런웨이 (보수적 매출)",
            summary.Cash is null || noBurn ? "—" : Fmt.Months(summary.RunwayMonthsConservative),
            noBurn
                ? DashboardViewModel.NoBurnCaption
                : summary.RevenueMonthsConsidered == 0
                    ? "매출 기록이 없어 매출 0으로 계산"
                    : summary.CoveredByRevenue
                        ? $"최저 월매출 {Fmt.Money(summary.ConservativeMonthlyRevenue)}만으로도 소진액을 넘습니다"
                        : $"최근 {summary.RevenueMonthsConsidered}개월 중 최저 월매출 {Fmt.Money(summary.ConservativeMonthlyRevenue)} 반영",
            !noBurn && summary.CoveredByRevenue ? Tone.Good : Tone.Neutral));

        var lastComplete = YearMonth.From(today).AddMonths(-1);
        var series = FinanceAnalyzer.MonthlyRevenue(data.Revenues, lastComplete.AddMonths(-11), lastComplete);
        RevenueBars.Clear();
        foreach (var bar in BarItem.Build(
                     series,
                     m => summary.MonthlyBurn > 0 && m.Amount >= summary.MonthlyBurn,
                     m => $"{m.Month.ToKorean()}: {Fmt.Money(m.Amount)}"))
        {
            RevenueBars.Add(bar);
        }

        RevenueChartCaption = $"최근 12개월 매출 · 월 소진액({Fmt.Money(summary.MonthlyBurn)}) 이상인 달은 강조";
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
                RevenueRows.Add(new RevenueRow(r));
            }

            ExpenseRows.Clear();
            foreach (var e in data.Expenses.OrderByDescending(e => e.Active).ThenByDescending(e => e.MonthlyAmount))
            {
                ExpenseRows.Add(new ExpenseRow(e));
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
            CashError = "날짜를 입력하세요.";
            return;
        }

        if (!InputParser.TryParseMoney(NewCashAmountText, out var amount))
        {
            CashError = "잔고를 숫자로 입력하세요. 예: 185,000,000 또는 1억 8500만";
            return;
        }

        CashError = "";
        Session.Data.CashSnapshots.Add(new CashSnapshot { Date = date.Value, Balance = amount, Note = NewCashNote.Trim() });
        if (!CommitChange($"현금 잔고 기록: {Fmt.Money(amount)}"))
        {
            return;
        }

        NewCashAmountText = "";
        NewCashNote = "";
        Refresh();
    }

    private void DeleteCash()
    {
        if (_selectedCash is null || !Dialogs.Confirm($"{_selectedCash.DateText} 잔고 기록을 삭제할까요?", "현금 기록 삭제"))
        {
            return;
        }

        Session.Data.CashSnapshots.Remove(_selectedCash.Model);
        if (!CommitChange("현금 잔고 기록 삭제"))
        {
            return;
        }

        Refresh();
    }

    private void AddRevenue()
    {
        if (!YearMonth.TryParse(NewRevenueMonthText, out var month))
        {
            RevenueError = "월을 2026-09 형식으로 입력하세요.";
            return;
        }

        if (!InputParser.TryParseMoney(NewRevenueAmountText, out var amount))
        {
            RevenueError = "매출을 숫자로 입력하세요. 플랫폼 수수료를 뺀 실제 입금액 기준을 권장합니다.";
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
        });
        if (!CommitChange($"매출 기록: {month} {Fmt.Money(amount)}"))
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
            || !Dialogs.Confirm($"{_selectedRevenue.MonthText} {_selectedRevenue.Source} 매출 기록을 삭제할까요?", "매출 기록 삭제"))
        {
            return;
        }

        Session.Data.Revenues.Remove(_selectedRevenue.Model);
        if (!CommitChange("매출 기록 삭제"))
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
            ExpenseError = "항목 이름을 입력하세요.";
            return;
        }

        if (!InputParser.TryParseMoney(ExpenseAmountText, out var amount))
        {
            ExpenseError = "월 금액을 숫자로 입력하세요.";
            return;
        }

        var data = Session.Data;
        var target = _editingExpenseId is { } id ? data.Expenses.FirstOrDefault(e => e.Id == id) : null;
        var isNew = target is null;
        target ??= new RecurringExpense();
        target.Name = ExpenseName.Trim();
        target.Category = SelectedExpenseCategory.Value;
        target.MonthlyAmount = amount;
        target.Active = ExpenseActive;
        target.Note = ExpenseNote.Trim();
        if (isNew)
        {
            data.Expenses.Add(target);
        }

        ExpenseError = "";
        if (!CommitChange(isNew ? $"고정비 추가: {target.Name}" : $"고정비 수정: {target.Name}"))
        {
            return;
        }

        LoadExpense(target);
        Refresh();
    }

    private void DeleteExpense()
    {
        var target = _editingExpenseId is { } id ? Session.Data.Expenses.FirstOrDefault(e => e.Id == id) : null;
        if (target is null || !Dialogs.Confirm($"'{target.Name}' 고정비를 삭제할까요? 잠시 멈춘 것이라면 '사용 중'을 끄세요.", "고정비 삭제"))
        {
            return;
        }

        Session.Data.Expenses.Remove(target);
        if (!CommitChange($"고정비 삭제: {target.Name}"))
        {
            return;
        }

        LoadExpense(null);
        Refresh();
    }
}
