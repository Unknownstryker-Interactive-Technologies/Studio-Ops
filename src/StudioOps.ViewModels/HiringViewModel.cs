using System.Collections.ObjectModel;
using System.Runtime.CompilerServices;
using StudioOps.Core.Models;
using StudioOps.Core.Services;
using StudioOps.ViewModels.Infrastructure;

namespace StudioOps.ViewModels;

public sealed class GateRow
{
    public GateRow(int number, GateResult gate)
    {
        Number = number;
        Title = gate.Title;
        Passed = gate.Passed;
        Detail = gate.Detail;
    }

    public int Number { get; }
    public string Title { get; }
    public bool Passed { get; }
    public string StatusText => Passed ? L.T("충족") : L.T("미충족");
    public string Detail { get; }
}

public sealed class HiringViewModel : PageViewModel
{
    private string _role = "";
    private string _salaryText = "";
    private Option<ContractorCategory?> _selectedCategory = Options.OptionalCategories[0];
    private string _bottleneckMonthsText = "0";
    private bool _cannotSolve;
    private string _inputError = "";
    private HiringEvaluation? _result;

    public HiringViewModel(StudioSession session) : base(session)
    {
        EvaluateCommand = new RelayCommand(Evaluate);
    }

    public override string Title => L.T("채용 판단");

    public override string Subtitle => L.T("정규직을 늘려도 되는지 세 가지 조건으로 점검");

    public IReadOnlyList<Option<ContractorCategory?>> CategoryOptions => Options.OptionalCategories;

    public string Role { get => _role; set => SetInput(ref _role, value); }

    public string SalaryText { get => _salaryText; set => SetInput(ref _salaryText, value); }

    public Option<ContractorCategory?> SelectedCategory
    {
        get => _selectedCategory;
        set
        {
            // 화면을 떠날 때 WPF가 콤보박스 선택을 null로 되돌려 보내므로 무시합니다(값이 기본값으로 바뀌는 것 방지).
            if (value is not null)
            {
                SetInput(ref _selectedCategory, value);
            }
        }
    }

    public string BottleneckMonthsText { get => _bottleneckMonthsText; set => SetInput(ref _bottleneckMonthsText, value); }

    public bool CannotSolve { get => _cannotSolve; set => SetInput(ref _cannotSolve, value); }

    public string InputError { get => _inputError; private set => SetProperty(ref _inputError, value); }

    public RelayCommand EvaluateCommand { get; }

    public ObservableCollection<GateRow> Gates { get; } = new();

    public ObservableCollection<string> Notes { get; } = new();

    public ObservableCollection<BarItem> OutsourcingBars { get; } = new();

    public bool HasResult => _result is not null;

    public bool AllPassed => _result?.AllPassed ?? false;

    public string VerdictText => _result is null
        ? L.T("월 급여를 넣고 '점검하기'를 누르세요.")
        : _result.AllPassed
            ? L.F("3개 조건 모두 충족 — {0} 채용을 진행해도 됩니다.", DisplayRole)
            : L.F("{0}/3 충족 — 지금은 외주·툴로 버티고 미충족 조건이 채워질 때 다시 점검하세요.", _result.PassedCount);

    public string CostSummary => _result is null
        ? ""
        : L.F("채용 시 월 총비용 {0} → 월 소진액 {1} · 매출 0 가정 런웨이 {2}", Fmt.Money(_result.NewHireMonthlyCost), Fmt.Money(_result.BurnAfterHire), Fmt.Months(_result.RunwayAfterHire));

    public string OutsourcingCaption => _result is null || _selectedCategory.Value is null
        ? ""
        : L.F("{0} 외주 발주액 (기준선 {1} 이상인 달은 강조)", _selectedCategory.Label, Fmt.Money(_result.OutsourcingThreshold));

    public string Criteria
    {
        get
        {
            var s = Session.Settings;
            return L.F("① 채용 후에도 매출 0 가정으로 {0}개월 이상 버틸 현금  ② 같은 병목이 {1}개월 이상 반복되고 외주·툴로 해결되지 않음  ③ 그 직무 외주비가 정규직 1명 총비용의 {2} 이상인 달이 {3}개월 연속 (기준은 설정에서 바꿀 수 있습니다)", s.MinRunwayMonths, s.MinBottleneckMonths, Fmt.Percent(s.OutsourcingCostRatioThreshold), s.OutsourcingConsecutiveMonths);
        }
    }

    private string DisplayRole => string.IsNullOrWhiteSpace(Role) ? L.T("이 직무") : Role.Trim();

    public override void OnDataReplaced()
    {
        ClearResult();
        InputError = "";
        Refresh();
    }

    public override void Refresh()
    {
        OnPropertyChanged(nameof(Criteria));
        if (_result is not null)
        {
            Evaluate();
        }
    }

    public void Evaluate()
    {
        if (!InputParser.TryParseMoney(SalaryText, out var salary) || salary <= 0)
        {
            InputError = L.T("월 급여(세전)를 입력하세요. 예: 3,200,000 또는 320만");
            return;
        }

        if (!InputParser.TryParseInt(BottleneckMonthsText, 0, 120, out var months))
        {
            InputError = L.T("병목이 이어진 개월 수를 0 이상의 숫자로 입력하세요.");
            return;
        }

        InputError = "";
        var input = new HiringInput(Role.Trim(), salary, SelectedCategory.Value, months, CannotSolve);
        _result = HiringGateEvaluator.Evaluate(Session.Data, input, Session.Today);

        Gates.Clear();
        var n = 1;
        foreach (var gate in _result.Gates)
        {
            Gates.Add(new GateRow(n++, gate));
        }

        Notes.Clear();
        foreach (var note in _result.Notes)
        {
            Notes.Add(note);
        }

        OutsourcingBars.Clear();
        var threshold = _result.OutsourcingThreshold;
        foreach (var bar in BarItem.Build(
                     _result.OutsourcingSeries,
                     m => threshold > 0 && m.Amount >= threshold,
                     m => $"{m.Month.ToDisplay()}: {Fmt.Money(m.Amount)}"))
        {
            OutsourcingBars.Add(bar);
        }

        OnPropertiesChanged(nameof(HasResult), nameof(AllPassed), nameof(VerdictText), nameof(CostSummary), nameof(OutsourcingCaption));
    }

    /// <summary>입력이 바뀌면 이전 결과를 지워 오래된 판정이 남지 않게 합니다.</summary>
    private void SetInput<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (SetProperty(ref field, value, propertyName))
        {
            ClearResult();
        }
    }

    private void ClearResult()
    {
        if (_result is null)
        {
            return;
        }

        _result = null;
        Gates.Clear();
        Notes.Clear();
        OutsourcingBars.Clear();
        OnPropertiesChanged(nameof(HasResult), nameof(AllPassed), nameof(VerdictText), nameof(CostSummary), nameof(OutsourcingCaption));
    }
}
