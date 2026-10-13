using System.Collections.ObjectModel;
using StudioOps.Core.Models;
using StudioOps.Core.Services;
using StudioOps.ViewModels.Infrastructure;

namespace StudioOps.ViewModels;

public sealed class CheckItem : ObservableObject
{
    private readonly Action _changed;
    private bool _isChecked;

    public CheckItem(WorkerStatusIndicator indicator, Action changed)
    {
        Id = indicator.Id;
        Text = indicator.Text;
        IsCore = indicator.IsCore;
        _changed = changed;
    }

    public string Id { get; }
    public string Text { get; }
    public bool IsCore { get; }

    public bool IsChecked
    {
        get => _isChecked;
        set
        {
            if (SetProperty(ref _isChecked, value))
            {
                _changed();
            }
        }
    }

    /// <summary>불러올 때는 변경 알림만 보내고 위험도 재계산은 한 번에 합니다.</summary>
    internal void SetSilently(bool value)
    {
        _isChecked = value;
        OnPropertyChanged(nameof(IsChecked));
    }
}

public sealed class ContractorEditor : ObservableObject
{
    private Guid? _editingId;
    private string _name = "";
    private Option<ContractorCategory> _selectedCategory = Options.ContractorCategories[0];
    private Option<ContractorKind> _selectedKind = Options.ContractorKinds[0];
    private bool _vatApplicable = true;
    private string _contact = "";
    private DateTime? _contractSignedDate;
    private string _contractFilePath = "";
    private bool _rightsIncludeDerivativeWorks;
    private bool _deliverableBasedScope;
    private string _notes = "";
    private bool _archived;
    private string _error = "";
    private WorkerStatusAssessment _assessment = WorkerStatusAssessor.Assess(Array.Empty<string>());

    public ContractorEditor()
    {
        Checklist = new ObservableCollection<CheckItem>(
            WorkerStatusAssessor.Indicators.Select(i => new CheckItem(i, UpdateRisk)));
    }

    public IReadOnlyList<Option<ContractorCategory>> CategoryOptions => Options.ContractorCategories;

    public IReadOnlyList<Option<ContractorKind>> KindOptions => Options.ContractorKinds;

    public ObservableCollection<CheckItem> Checklist { get; }

    public Guid? EditingId => _editingId;

    public bool IsNew => _editingId is null;

    public string Header => IsNew ? L.T("새 외주처") : L.T("외주처 정보 수정");

    public string Name { get => _name; set => SetProperty(ref _name, value); }

    public Option<ContractorCategory> SelectedCategory
    {
        get => _selectedCategory;
        set
        {
            // 화면을 떠날 때 WPF가 콤보박스 선택을 null로 되돌려 보내므로 무시합니다(값이 기본값으로 바뀌는 것 방지).
            if (value is not null)
            {
                SetProperty(ref _selectedCategory, value);
            }
        }
    }

    public Option<ContractorKind> SelectedKind
    {
        get => _selectedKind;
        set
        {
            // 화면을 떠날 때 WPF가 콤보박스 선택을 null로 되돌려 보내므로 무시합니다(값이 기본값으로 바뀌는 것 방지).
            if (value is null)
            {
                return;
            }

            if (SetProperty(ref _selectedKind, value))
            {
                OnPropertiesChanged(nameof(IsBusiness), nameof(KindHint));
            }
        }
    }

    public bool IsBusiness => _selectedKind.Value == ContractorKind.Business;

    public string KindHint => _selectedKind.Value switch
    {
        ContractorKind.Individual => L.T("지급할 때 소득세 3%·지방소득세 0.3%를 떼고, 지급한 달의 다음 달 10일(반기별 납부 승인 시 7월·1월 10일)까지 신고·납부합니다."),
        ContractorKind.Business => L.T("세금계산서를 받고 부가세를 더해 지급합니다. 원천징수는 하지 않습니다."),
        _ => L.T("해외 외주는 조세조약에 따라 원천징수가 달라 자동 계산하지 않습니다. 세무대리인과 확인하세요."),
    };

    public bool VatApplicable { get => _vatApplicable; set => SetProperty(ref _vatApplicable, value); }

    public string Contact { get => _contact; set => SetProperty(ref _contact, value); }

    public DateTime? ContractSignedDate { get => _contractSignedDate; set => SetProperty(ref _contractSignedDate, value); }

    public string ContractFilePath { get => _contractFilePath; set => SetProperty(ref _contractFilePath, value); }

    public bool RightsIncludeDerivativeWorks
    {
        get => _rightsIncludeDerivativeWorks;
        set => SetProperty(ref _rightsIncludeDerivativeWorks, value);
    }

    public bool DeliverableBasedScope { get => _deliverableBasedScope; set => SetProperty(ref _deliverableBasedScope, value); }

    public string Notes { get => _notes; set => SetProperty(ref _notes, value); }

    public bool Archived { get => _archived; set => SetProperty(ref _archived, value); }

    public string Error { get => _error; set => SetProperty(ref _error, value); }

    public WorkerStatusRisk Risk => _assessment.Risk;

    public string RiskLabel => L.F("근로자성 위험: {0}", _assessment.Label);

    public string RiskDetail => _assessment.TotalCount == 0
        ? L.T("해당 항목이 없습니다. 결과물 단위로 맡기고 검수하는 방식을 유지하세요.")
        : L.F("{0}개 해당 (핵심 요소 {1}개). ", _assessment.TotalCount, _assessment.CoreCount) + _assessment.Risk switch
        {
            WorkerStatusRisk.High => L.T("근로자로 인정될 가능성이 큽니다. 업무 방식을 결과물 단위로 바꾸거나 근로계약을 검토하세요."),
            WorkerStatusRisk.Caution => L.T("일하는 방식이 직원과 닮아 가고 있습니다. 지시·근태 관리를 줄이세요."),
            _ => L.T("현재로서는 위험이 낮습니다."),
        };

    public void Load(Contractor? contractor)
    {
        _editingId = contractor?.Id;
        Name = contractor?.Name ?? "";
        SelectedCategory = Options.Find(Options.ContractorCategories, contractor?.Category ?? ContractorCategory.Art);
        SelectedKind = Options.Find(Options.ContractorKinds, contractor?.Kind ?? ContractorKind.Individual);
        VatApplicable = contractor?.VatApplicable ?? true;
        Contact = contractor?.Contact ?? "";
        ContractSignedDate = InputParser.ToDateTime(contractor?.ContractSignedDate);
        ContractFilePath = contractor?.ContractFilePath ?? "";
        RightsIncludeDerivativeWorks = contractor?.RightsIncludeDerivativeWorks ?? false;
        DeliverableBasedScope = contractor?.DeliverableBasedScope ?? false;
        Notes = contractor?.Notes ?? "";
        Archived = contractor?.Archived ?? false;
        Error = "";

        var flags = new HashSet<string>(contractor?.WorkerStatusFlags ?? new List<string>());
        foreach (var item in Checklist)
        {
            item.SetSilently(flags.Contains(item.Id));
        }

        UpdateRisk();
        OnPropertiesChanged(nameof(IsNew), nameof(Header), nameof(EditingId));
    }

    public bool TryApply(Contractor target)
    {
        if (string.IsNullOrWhiteSpace(Name))
        {
            Error = L.T("외주처 이름을 입력하세요.");
            return false;
        }

        target.Name = Name.Trim();
        target.Category = SelectedCategory.Value;
        target.Kind = SelectedKind.Value;
        target.VatApplicable = VatApplicable;
        target.Contact = Contact.Trim();
        target.ContractSignedDate = InputParser.ToDateOnly(ContractSignedDate);
        target.ContractFilePath = ContractFilePath.Trim();
        target.RightsIncludeDerivativeWorks = RightsIncludeDerivativeWorks;
        target.DeliverableBasedScope = DeliverableBasedScope;
        target.Notes = Notes.Trim();
        target.Archived = Archived;
        target.WorkerStatusFlags = Checklist.Where(c => c.IsChecked).Select(c => c.Id).ToList();
        Error = "";
        return true;
    }

    private void UpdateRisk()
    {
        _assessment = WorkerStatusAssessor.Assess(Checklist.Where(c => c.IsChecked).Select(c => c.Id));
        OnPropertiesChanged(nameof(Risk), nameof(RiskLabel), nameof(RiskDetail));
    }
}

public sealed class OrderEditor : ObservableObject
{
    private readonly Func<StudioData> _data;
    private readonly Func<DateOnly> _today;
    private Guid? _editingId;
    private Option<Guid>? _selectedContractor;
    private string _title = "";
    private DateTime? _orderDate;
    private DateTime? _dueDate;
    private string _amountText = "";
    private Option<OrderStatus> _selectedStatus = Options.OrderStatuses[0];
    private DateTime? _acceptedDate;
    private DateTime? _paidDate;
    private string _notes = "";
    private string _error = "";
    private Option<Guid?>? _selectedProject;

    public OrderEditor(Func<StudioData> data, Func<DateOnly> today)
    {
        _data = data;
        _today = today;
    }

    public ObservableCollection<Option<Guid>> ContractorOptions { get; } = new();

    /// <summary>이 발주를 어느 프로젝트 비용으로 볼지(첫 항목 '공통').</summary>
    public ObservableCollection<Option<Guid?>> ProjectOptions { get; } = new();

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

    public IReadOnlyList<Option<OrderStatus>> StatusOptions => Options.OrderStatuses;

    public Guid? EditingId => _editingId;

    public bool IsNew => _editingId is null;

    public string Header => IsNew ? L.T("새 발주") : L.T("발주 수정");

    public Option<Guid>? SelectedContractor
    {
        get => _selectedContractor;
        set
        {
            // 화면을 떠날 때 WPF가 콤보박스 선택을 null로 되돌려 보내므로 무시합니다(값이 기본값으로 바뀌는 것 방지).
            if (value is null)
            {
                return;
            }

            if (SetProperty(ref _selectedContractor, value))
            {
                OnPropertyChanged(nameof(PaymentPreview));
            }
        }
    }

    public string Title { get => _title; set => SetProperty(ref _title, value); }

    public DateTime? OrderDate { get => _orderDate; set => SetProperty(ref _orderDate, value); }

    public DateTime? DueDate { get => _dueDate; set => SetProperty(ref _dueDate, value); }

    public string AmountText
    {
        get => _amountText;
        set
        {
            if (SetProperty(ref _amountText, value))
            {
                OnPropertyChanged(nameof(PaymentPreview));
            }
        }
    }

    public Option<OrderStatus> SelectedStatus
    {
        get => _selectedStatus;
        set
        {
            // 화면을 떠날 때 WPF가 콤보박스 선택을 null로 되돌려 보내므로 무시합니다(값이 기본값으로 바뀌는 것 방지).
            if (value is null)
            {
                return;
            }

            if (SetProperty(ref _selectedStatus, value))
            {
                OnPropertiesChanged(nameof(ShowPaidDate), nameof(ShowAcceptedDate));
            }
        }
    }

    public bool ShowAcceptedDate => _selectedStatus.Value is OrderStatus.Accepted or OrderStatus.Paid;

    public bool ShowPaidDate => _selectedStatus.Value == OrderStatus.Paid;

    public DateTime? AcceptedDate { get => _acceptedDate; set => SetProperty(ref _acceptedDate, value); }

    public DateTime? PaidDate { get => _paidDate; set => SetProperty(ref _paidDate, value); }

    public string Notes { get => _notes; set => SetProperty(ref _notes, value); }

    public string Error { get => _error; set => SetProperty(ref _error, value); }

    public string PaymentPreview
    {
        get
        {
            var contractor = _selectedContractor is null ? null : _data().FindContractor(_selectedContractor.Value);
            if (contractor is null || !InputParser.TryParseMoney(AmountText, out var amount))
            {
                return L.T("외주처와 금액을 입력하면 지급액을 계산합니다.");
            }

            var p = PaymentCalculator.Calculate(amount, contractor.Kind, contractor.VatApplicable, _data().Settings);
            return contractor.Kind switch
            {
                ContractorKind.Individual =>
                    L.F("소득세 {0} + 지방소득세 {1} 원천징수 → 실지급액 {2}", Fmt.Money(p.IncomeTax), Fmt.Money(p.LocalIncomeTax), Fmt.Money(p.NetPayable)),
                ContractorKind.Business when p.Vat > 0 =>
                    L.F("부가세 {0} 별도 → 이체액 {1} (세금계산서 수취)", Fmt.Money(p.Vat), Fmt.Money(p.NetPayable)),
                ContractorKind.Business => L.F("이체액 {0} (부가세 없음)", Fmt.Money(p.NetPayable)),
                _ => L.F("지급액 {0} · 해외 원천징수는 세무대리인과 확인하세요", Fmt.Money(p.NetPayable)),
            };
        }
    }

    public void RefreshContractors()
    {
        var keep = _selectedContractor?.Value;
        ContractorOptions.Clear();
        foreach (var c in _data().Contractors.Where(c => !c.Archived || c.Id == keep).OrderBy(c => c.Name, StringComparer.CurrentCulture))
        {
            ContractorOptions.Add(new Option<Guid>(c.Id, $"{c.Name} ({DisplayNames.Short(c.Kind)})"));
        }

        _selectedContractor = keep is { } id ? ContractorOptions.FirstOrDefault(o => o.Value == id) : null;
        OnPropertiesChanged(nameof(SelectedContractor), nameof(PaymentPreview));
        RefreshProjects(_selectedProject?.Value);
    }

    /// <summary>프로젝트 목록을 다시 채웁니다(종료한 프로젝트는 지금 고른 것만 남김).</summary>
    public void RefreshProjects(Guid? keep)
    {
        SelectedProject = Pickers.Replace(ProjectOptions, Pickers.Projects(_data(), keep: keep), keep);
    }

    /// <summary>목록에 없는 외주처(보관한 외주처의 예전 발주 등)도 고를 수 있게 넣어 줍니다.</summary>
    private Option<Guid>? EnsureContractorOption(Guid id)
    {
        var existing = ContractorOptions.FirstOrDefault(o => o.Value == id);
        if (existing is not null)
        {
            return existing;
        }

        var contractor = _data().FindContractor(id);
        if (contractor is null)
        {
            return null;
        }

        var option = new Option<Guid>(contractor.Id, L.F("{0} ({1}) · 보관", contractor.Name, DisplayNames.Short(contractor.Kind)));
        ContractorOptions.Add(option);
        return option;
    }

    public void Load(WorkOrder? order, Guid? defaultContractorId = null)
    {
        _editingId = order?.Id;
        var contractorId = order?.ContractorId ?? defaultContractorId;
        _selectedContractor = contractorId is { } id ? EnsureContractorOption(id) : null;
        OnPropertyChanged(nameof(SelectedContractor));
        Title = order?.Title ?? "";
        RefreshProjects(order?.ProjectId);
        OrderDate = InputParser.ToDateTime(order?.OrderDate ?? _today());
        DueDate = InputParser.ToDateTime(order?.DueDate);
        AmountText = order is null ? "" : Fmt.MoneyInput(order.Amount);
        SelectedStatus = Options.Find(Options.OrderStatuses, order?.Status ?? OrderStatus.Ordered);
        AcceptedDate = InputParser.ToDateTime(order?.AcceptedDate);
        PaidDate = InputParser.ToDateTime(order?.PaidDate);
        Notes = order?.Notes ?? "";
        Error = "";
        OnPropertiesChanged(nameof(IsNew), nameof(Header), nameof(EditingId), nameof(PaymentPreview));
    }

    public bool TryApply(WorkOrder target)
    {
        var data = _data();
        var contractor = _selectedContractor is null ? null : data.FindContractor(_selectedContractor.Value);
        var orderDate = InputParser.ToDateOnly(OrderDate);
        var dueDate = InputParser.ToDateOnly(DueDate);
        var status = SelectedStatus.Value;
        var accepted = InputParser.ToDateOnly(AcceptedDate);
        var paid = InputParser.ToDateOnly(PaidDate);

        string? error = null;
        if (contractor is null)
        {
            error = L.T("외주처를 고르세요. 목록에 없으면 '외주처' 탭에서 먼저 등록하세요.");
        }
        else if (string.IsNullOrWhiteSpace(Title))
        {
            error = L.T("작업(결과물) 이름을 입력하세요.");
        }
        else if (orderDate is null)
        {
            error = L.T("발주일을 입력하세요.");
        }
        else if (!InputParser.TryParseMoney(AmountText, out _))
        {
            error = L.T("금액을 숫자로 입력하세요. 예: 1,500,000 또는 150만");
        }
        else if (dueDate is { } due && due < orderDate)
        {
            error = L.T("마감일이 발주일보다 빠릅니다.");
        }
        else if (status == OrderStatus.Paid && paid is null)
        {
            error = L.T("지급 완료로 저장하려면 지급일을 입력하세요.");
        }
        else if (paid is { } p && p < orderDate)
        {
            error = L.T("지급일이 발주일보다 빠릅니다.");
        }

        if (error is not null)
        {
            Error = error;
            return false;
        }

        InputParser.TryParseMoney(AmountText, out var amount);

        // 이미 지급 완료로 기록된 발주는 금액·외주처가 그대로면 지급 당시 세액을 유지합니다(요율이 바뀌어도).
        var keepRecordedPayment = target.Status == OrderStatus.Paid
                                  && target.Payment is not null
                                  && target.Amount == amount
                                  && target.ContractorId == contractor!.Id;
        var recordedPayment = target.Payment;

        target.ContractorId = contractor!.Id;
        target.ProjectId = SelectedProject?.Value is { } projectId && data.FindProject(projectId) is not null ? projectId : null;
        target.Title = Title.Trim();
        target.OrderDate = orderDate!.Value;
        target.DueDate = dueDate;
        target.Amount = amount;
        target.Status = status;
        target.Notes = Notes.Trim();

        if (status is OrderStatus.Accepted or OrderStatus.Paid)
        {
            target.AcceptedDate = accepted ?? paid ?? _today();
        }
        else
        {
            target.AcceptedDate = null;
        }

        if (status == OrderStatus.Paid)
        {
            target.PaidDate = paid;
            target.Payment = keepRecordedPayment ? recordedPayment : PaymentCalculator.Calculate(target, contractor, data.Settings);
        }
        else
        {
            target.PaidDate = null;
            target.Payment = null;
        }

        Error = "";
        return true;
    }
}
