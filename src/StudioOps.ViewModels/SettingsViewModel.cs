using System.Collections.ObjectModel;
using StudioOps.Core.Models;
using StudioOps.ViewModels.Infrastructure;

namespace StudioOps.ViewModels;

public sealed class DayOption : ObservableObject
{
    private bool _isChecked;

    public DayOption(DayOfWeek day, bool isChecked)
    {
        Day = day;
        _isChecked = isChecked;
    }

    public DayOfWeek Day { get; }
    public string Label => DisplayNames.Of(Day);
    public bool IsChecked { get => _isChecked; set => SetProperty(ref _isChecked, value); }
}

public sealed class HolidayRow
{
    public HolidayRow(Holiday model) => Model = model;
    public Holiday Model { get; }
    public string DateText => Fmt.DateWithDay(Model.Date);
    public string Name => DefaultHolidays.DisplayName(Model);
    public string KindLabel => Model.IsStatutory ? L.T("공휴일") : L.T("회사 휴무");
}

public sealed class SettingsViewModel : PageViewModel
{
    private static readonly DayOfWeek[] WeekOrder =
    {
        DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday,
        DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday,
    };

    private string _companyName = "";
    private DateTime? _foundedDate;
    private string _payDayText = "";
    private string _employerInsuranceText = "";
    private string _severanceText = "";
    private string _incomeTaxText = "";
    private string _localTaxText = "";
    private string _vatText = "";
    private string _minimumWageText = "";
    private bool _semiAnnual;
    private string _minRunwayText = "";
    private string _minBottleneckText = "";
    private string _outsourcingRatioText = "";
    private string _outsourcingMonthsText = "";
    private string _durunuriText = "";
    private string _alertWindowText = "";
    private string _unpaidDaysText = "";
    private string _error = "";
    private HolidayRow? _selectedHoliday;
    private DateTime? _newHolidayDate;
    private string _newHolidayName = "";
    private bool _newHolidayIsStatutory;
    private bool _showPastHolidays;

    public SettingsViewModel(StudioSession session) : base(session)
    {
        DayOptions = new ObservableCollection<DayOption>(WeekOrder.Select(d => new DayOption(d, false)));

        SaveCommand = new RelayCommand(Save);
        RevertCommand = new RelayCommand(LoadFromSettings);
        AddHolidayCommand = new RelayCommand(AddHoliday);
        RemoveHolidayCommand = new RelayCommand(RemoveHoliday, () => _selectedHoliday is not null);
        RestoreHolidaysCommand = new RelayCommand(RestoreHolidays);
        LanguageOptions = L.All.Select(l => new Option<AppLanguage>(l, L.NativeName(l))).ToList();
    }

    /// <summary>화면 언어(이 PC에 저장, 데이터 파일과 무관). 고르면 바로 바뀝니다.</summary>
    public IReadOnlyList<Option<AppLanguage>> LanguageOptions { get; }

    public Option<AppLanguage> SelectedLanguage
    {
        get => Options.Find(LanguageOptions, Session.Language);
        set
        {
            if (value is not null && value.Value != Session.Language)
            {
                Session.ChangeLanguage(value.Value);
            }
        }
    }

    public override string Title => L.T("설정");

    public override string Subtitle => L.T("회사 정보, 영업일·공휴일, 요율과 판단 기준");

    public string CompanyName { get => _companyName; set => SetProperty(ref _companyName, value); }

    public DateTime? FoundedDate { get => _foundedDate; set => SetProperty(ref _foundedDate, value); }

    public ObservableCollection<DayOption> DayOptions { get; }

    public string PayDayText { get => _payDayText; set => SetProperty(ref _payDayText, value); }

    public string EmployerInsuranceText { get => _employerInsuranceText; set => SetProperty(ref _employerInsuranceText, value); }

    public string SeveranceText { get => _severanceText; set => SetProperty(ref _severanceText, value); }

    public string IncomeTaxText { get => _incomeTaxText; set => SetProperty(ref _incomeTaxText, value); }

    public string LocalTaxText { get => _localTaxText; set => SetProperty(ref _localTaxText, value); }

    public string VatText { get => _vatText; set => SetProperty(ref _vatText, value); }

    public string MinimumWageText { get => _minimumWageText; set => SetProperty(ref _minimumWageText, value); }

    public bool SemiAnnualWithholding { get => _semiAnnual; set => SetProperty(ref _semiAnnual, value); }

    public string MinRunwayText { get => _minRunwayText; set => SetProperty(ref _minRunwayText, value); }

    public string MinBottleneckText { get => _minBottleneckText; set => SetProperty(ref _minBottleneckText, value); }

    public string OutsourcingRatioText { get => _outsourcingRatioText; set => SetProperty(ref _outsourcingRatioText, value); }

    public string OutsourcingMonthsText { get => _outsourcingMonthsText; set => SetProperty(ref _outsourcingMonthsText, value); }

    public string DurunuriText { get => _durunuriText; set => SetProperty(ref _durunuriText, value); }

    public string AlertWindowText { get => _alertWindowText; set => SetProperty(ref _alertWindowText, value); }

    public string UnpaidDaysText { get => _unpaidDaysText; set => SetProperty(ref _unpaidDaysText, value); }

    public string Error { get => _error; private set => SetProperty(ref _error, value); }

    public string RatesNote =>
        L.T("기본값은 2026년 기준 참고치입니다. 사업주 4대보험 부담률은 국민연금 4.75%, 건강보험 3.595%, 장기요양(건강보험료의 약 13%), 고용보험 1.15%(150인 미만)에 산재보험 추정치를 더한 값으로, 산재보험료율은 업종마다 다릅니다.");

    public RelayCommand SaveCommand { get; }
    public RelayCommand RevertCommand { get; }

    // ── 공휴일 ─────────────────────────────────────────────────────

    public ObservableCollection<HolidayRow> Holidays { get; } = new();

    public HolidayRow? SelectedHoliday
    {
        get => _selectedHoliday;
        set
        {
            if (SetProperty(ref _selectedHoliday, value))
            {
                RemoveHolidayCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public bool ShowPastHolidays
    {
        get => _showPastHolidays;
        set
        {
            if (SetProperty(ref _showPastHolidays, value))
            {
                RebuildHolidays();
            }
        }
    }

    public DateTime? NewHolidayDate { get => _newHolidayDate; set => SetProperty(ref _newHolidayDate, value); }

    public string NewHolidayName { get => _newHolidayName; set => SetProperty(ref _newHolidayName, value); }

    /// <summary>임시공휴일처럼 법정 공휴일이면 true(신고 기한도 미뤄짐). 회사 휴무일이면 false.</summary>
    public bool NewHolidayIsStatutory { get => _newHolidayIsStatutory; set => SetProperty(ref _newHolidayIsStatutory, value); }

    public RelayCommand AddHolidayCommand { get; }
    public RelayCommand RemoveHolidayCommand { get; }
    public RelayCommand RestoreHolidaysCommand { get; }

    // ── 데이터 파일 ────────────────────────────────────────────────

    public string DataFileNote =>
        L.F("이 설정은 지금 열린 파일({0})에 함께 저장됩니다. 파일 열기·저장·공유·백업은 [파일] 화면에서 합니다.", Session.FileName);

    public override void Refresh()
    {
        LoadFromSettings();
        RebuildHolidays();
        OnPropertyChanged(nameof(DataFileNote));
    }

    private void LoadFromSettings()
    {
        var s = Session.Settings;
        CompanyName = s.CompanyName;
        FoundedDate = InputParser.ToDateTime(s.FoundedDate);
        foreach (var option in DayOptions)
        {
            option.IsChecked = s.OperatingDays.Contains(option.Day);
        }

        PayDayText = s.PayDay.ToString();
        EmployerInsuranceText = Fmt.PercentInput(s.EmployerInsuranceRate);
        SeveranceText = Fmt.PercentInput(s.SeveranceAccrualRate);
        IncomeTaxText = Fmt.PercentInput(s.BusinessIncomeTaxRate);
        LocalTaxText = Fmt.PercentInput(s.LocalIncomeTaxRatio);
        VatText = Fmt.PercentInput(s.VatRate);
        MinimumWageText = Fmt.MoneyInput(s.MinimumHourlyWage);
        SemiAnnualWithholding = s.SemiAnnualWithholding;
        MinRunwayText = s.MinRunwayMonths.ToString();
        MinBottleneckText = s.MinBottleneckMonths.ToString();
        OutsourcingRatioText = Fmt.PercentInput(s.OutsourcingCostRatioThreshold);
        OutsourcingMonthsText = s.OutsourcingConsecutiveMonths.ToString();
        DurunuriText = Fmt.MoneyInput(s.DurunuriMonthlyWageLimit);
        AlertWindowText = s.AlertWindowDays.ToString();
        UnpaidDaysText = s.UnpaidAlertDays.ToString();
        Error = "";
    }

    private void Save()
    {
        var errors = new List<string>();

        int Int(string text, string label, int min, int max)
        {
            if (InputParser.TryParseInt(text, min, max, out var v))
            {
                return v;
            }

            errors.Add(L.F("{0}: {1}~{2} 사이 숫자", label, min, max));
            return 0;
        }

        decimal Pct(string text, string label)
        {
            if (InputParser.TryParsePercent(text, out var v))
            {
                return v;
            }

            errors.Add(L.F("{0}: 0~100 사이 % 값", label));
            return 0;
        }

        decimal Won(string text, string label)
        {
            if (InputParser.TryParseMoney(text, out var v))
            {
                return v;
            }

            errors.Add(L.F("{0}: 금액", label));
            return 0;
        }

        var payDay = Int(PayDayText, L.T("급여일"), 1, 31);
        var employerRate = Pct(EmployerInsuranceText, L.T("사업주 4대보험 부담률"));
        var severance = Pct(SeveranceText, L.T("퇴직금 적립률"));
        var incomeTax = Pct(IncomeTaxText, L.T("사업소득 원천징수 소득세율"));
        var localTax = Pct(LocalTaxText, L.T("지방소득세(소득세 대비)"));
        var vat = Pct(VatText, L.T("부가세율"));
        var minimumWage = Won(MinimumWageText, L.T("최저임금(시급)"));
        var minRunway = Int(MinRunwayText, L.T("최소 런웨이"), 1, 60);
        var minBottleneck = Int(MinBottleneckText, L.T("병목 최소 개월"), 0, 24);
        var outsourcingRatio = Pct(OutsourcingRatioText, L.T("외주비 비율 기준"));
        var outsourcingMonths = Int(OutsourcingMonthsText, L.T("외주비 연속 개월"), 1, 24);
        var durunuri = Won(DurunuriText, L.T("두루누리 월보수 기준"));
        var alertWindow = Int(AlertWindowText, L.T("일정 표시 기간"), 7, 365);
        var unpaidDays = Int(UnpaidDaysText, L.T("미지급 알림 일수"), 0, 120);

        var days = DayOptions.Where(d => d.IsChecked).Select(d => d.Day).ToList();
        if (days.Count == 0)
        {
            errors.Add(L.T("영업 요일을 하루 이상 고르세요"));
        }

        var founded = InputParser.ToDateOnly(FoundedDate);
        if (founded is { } f && f > Session.Today)
        {
            errors.Add(L.T("사업 개시일은 오늘보다 뒤일 수 없습니다"));
        }

        if (errors.Count > 0)
        {
            Error = L.T("확인할 항목 — ") + string.Join(" · ", errors);
            return;
        }

        var s = Session.Settings;
        s.CompanyName = CompanyName.Trim();
        s.FoundedDate = founded;
        s.OperatingDays = days;
        s.PayDay = payDay;
        s.EmployerInsuranceRate = employerRate;
        s.SeveranceAccrualRate = severance;
        s.BusinessIncomeTaxRate = incomeTax;
        s.LocalIncomeTaxRatio = localTax;
        s.VatRate = vat;
        s.MinimumHourlyWage = minimumWage;
        s.SemiAnnualWithholding = SemiAnnualWithholding;
        s.MinRunwayMonths = minRunway;
        s.MinBottleneckMonths = minBottleneck;
        s.OutsourcingCostRatioThreshold = outsourcingRatio;
        s.OutsourcingConsecutiveMonths = outsourcingMonths;
        s.DurunuriMonthlyWageLimit = durunuri;
        s.AlertWindowDays = alertWindow;
        s.UnpaidAlertDays = unpaidDays;

        Error = "";
        if (!CommitChange(L.T("상태§설정 저장")))
        {
            return;
        }

        LoadFromSettings();
    }

    private void RebuildHolidays()
    {
        var today = Session.Today;
        Holidays.Clear();
        foreach (var h in Session.Settings.Holidays
                     .Where(h => ShowPastHolidays || h.Date >= today.AddDays(-31))
                     .OrderBy(h => h.Date))
        {
            Holidays.Add(new HolidayRow(h));
        }

        SelectedHoliday = null;
    }

    private void AddHoliday()
    {
        var date = InputParser.ToDateOnly(NewHolidayDate);
        if (date is null)
        {
            Error = L.T("추가할 휴무일 날짜를 고르세요.");
            return;
        }

        var holidays = Session.Settings.Holidays;
        if (holidays.Any(h => h.Date == date.Value))
        {
            Error = L.F("{0}은(는) 이미 목록에 있습니다.", Fmt.Date(date));
            return;
        }

        holidays.Add(new Holiday
        {
            Date = date.Value,
            Name = string.IsNullOrWhiteSpace(NewHolidayName) ? (NewHolidayIsStatutory ? L.T("임시공휴일") : L.T("회사 휴무일")) : NewHolidayName.Trim(),
            IsStatutory = NewHolidayIsStatutory,
        });
        Error = "";
        if (!CommitChange(L.F("휴무일 추가: {0}", Fmt.Date(date))))
        {
            return;
        }

        NewHolidayName = "";
        NewHolidayIsStatutory = false;
        RebuildHolidays();
    }

    private void RemoveHoliday()
    {
        if (_selectedHoliday is null)
        {
            return;
        }

        Session.Settings.Holidays.Remove(_selectedHoliday.Model);
        if (!CommitChange(L.F("휴무일 삭제: {0}", _selectedHoliday.DateText)))
        {
            return;
        }

        RebuildHolidays();
    }

    private void RestoreHolidays()
    {
        var holidays = Session.Settings.Holidays;
        var added = 0;
        foreach (var h in DefaultHolidays.Korea2026To2027())
        {
            if (holidays.All(x => x.Date != h.Date))
            {
                holidays.Add(h);
                added++;
            }
        }

        if (!CommitChange(L.F("기본 공휴일 {0}일 추가", added)))
        {
            return;
        }

        RebuildHolidays();
        Dialogs.ShowInfo(added == 0 ? L.T("기본 공휴일이 이미 모두 들어 있습니다.") : L.F("빠져 있던 기본 공휴일 {0}일을 추가했습니다.", added), L.T("제목§공휴일"));
    }
}
