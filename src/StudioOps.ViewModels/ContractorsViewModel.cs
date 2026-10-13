using System.Collections.ObjectModel;
using System.IO;
using StudioOps.Core.Models;
using StudioOps.Core.Services;
using StudioOps.ViewModels.Infrastructure;

namespace StudioOps.ViewModels;

public sealed class ContractorRow
{
    public ContractorRow(Contractor contractor, StudioData data)
    {
        Model = contractor;
        var orders = data.Orders.Where(o => o.ContractorId == contractor.Id && o.Status != OrderStatus.Cancelled).ToList();
        OrderCount = orders.Count;
        PaidTotal = orders.Where(o => o.Status == OrderStatus.Paid).Sum(o => o.Amount);
        PaidTotalText = Fmt.Money(PaidTotal);
        var assessment = WorkerStatusAssessor.Assess(contractor.WorkerStatusFlags);
        Risk = assessment.Risk;
        RiskLabel = assessment.Label;
        PaperworkText = contractor.ContractSignedDate is null
            ? L.T("계약서 없음")
            : contractor.RightsIncludeDerivativeWorks ? L.T("갖춤") : L.T("권리 미확인");
        PaperworkOk = contractor.ContractSignedDate is not null && contractor.RightsIncludeDerivativeWorks;
        var projects = data.ContractorAssignments
            .Where(a => a.ContractorId == contractor.Id)
            .Select(a => data.FindProject(a.ProjectId)?.Name)
            .Where(n => !string.IsNullOrEmpty(n))
            .ToList();
        ProjectsText = projects.Count == 0 ? L.T("프로젝트 배정 안 함") : L.T("프로젝트: ") + string.Join(", ", projects);
        IsUnassigned = projects.Count == 0;
    }

    public Contractor Model { get; }
    public string Name => Model.Name + (Model.Archived ? L.T(" (보관)") : "");
    public string CategoryLabel => DisplayNames.Of(Model.Category);
    public string KindLabel => DisplayNames.Short(Model.Kind);
    public int OrderCount { get; }
    public decimal PaidTotal { get; }
    public string PaidTotalText { get; }
    public WorkerStatusRisk Risk { get; }
    public string RiskLabel { get; }
    public string PaperworkText { get; }
    public bool PaperworkOk { get; }

    /// <summary>이 외주처를 배정한 프로젝트(프로젝트 상세의 자원 배정 > 외주).</summary>
    public string ProjectsText { get; }

    public bool IsUnassigned { get; }
}

public sealed class OrderRow
{
    public OrderRow(WorkOrder order, StudioData data, DateOnly today)
    {
        Model = order;
        var contractor = data.FindContractor(order.ContractorId);
        ContractorName = contractor?.Name ?? L.T("(삭제된 외주처)");
        ProjectName = order.ProjectId is null ? L.T("공통") : Pickers.ProjectName(data, order.ProjectId);
        var payment = PaymentCalculator.Resolve(order, data);
        Net = payment?.NetPayable;
        Withheld = payment?.TotalWithheld ?? 0m;
        NetText = payment is null ? "—" : Fmt.Money(payment.NetPayable);
        WithheldText = Withheld > 0 ? Fmt.Money(Withheld) : "";
        IsOverdue = order.IsOpen && order.DueDate is { } due && due < today;
    }

    public WorkOrder Model { get; }
    public string ContractorName { get; }
    public string ProjectName { get; }
    public string Title => Model.Title;
    public string OrderDateText => Fmt.Date(Model.OrderDate);
    public string DueDateText => Fmt.Date(Model.DueDate);
    public string AmountText => Fmt.Money(Model.Amount);
    public string AmountNumber => Fmt.Number(Model.Amount);
    public OrderStatus Status => Model.Status;
    public string StatusLabel => DisplayNames.Of(Model.Status);
    public string PaidDateText => Fmt.Date(Model.PaidDate);
    public decimal? Net { get; }
    public string NetText { get; }
    public decimal Withheld { get; }
    public string WithheldText { get; }
    public bool IsOverdue { get; }
}

public sealed class PaymentRow
{
    public PaymentRow(CsvExporter.PaidOrderRow row)
    {
        PaidDateText = Fmt.Date(row.Order.PaidDate);
        ContractorName = row.Contractor?.Name ?? L.T("(삭제된 외주처)");
        KindLabel = row.Payment.Kind is { } kind ? DisplayNames.Short(kind) : "";
        Title = row.Order.Title;
        Gross = row.Payment.Gross;
        IncomeTax = row.Payment.IncomeTax;
        LocalTax = row.Payment.LocalIncomeTax;
        Vat = row.Payment.Vat;
        Net = row.Payment.NetPayable;
        GrossText = Fmt.Money(row.Payment.Gross);
        IncomeTaxText = Fmt.Money(row.Payment.IncomeTax);
        LocalTaxText = Fmt.Money(row.Payment.LocalIncomeTax);
        VatText = Fmt.Money(row.Payment.Vat);
        NetText = Fmt.Money(row.Payment.NetPayable);
    }

    public string PaidDateText { get; }
    public string ContractorName { get; }
    public string KindLabel { get; }
    public string Title { get; }
    public string GrossText { get; }
    public string IncomeTaxText { get; }
    public string LocalTaxText { get; }
    public string VatText { get; }
    public string NetText { get; }
    public decimal Gross { get; }
    public decimal IncomeTax { get; }
    public decimal LocalTax { get; }
    public decimal Vat { get; }
    public decimal Net { get; }
}

public sealed class ContractorsViewModel : PageViewModel
{
    public const string FilterAll = "all";
    public const string FilterOpen = "open";
    public const string FilterUnpaid = "unpaid";
    public const string FilterPaid = "paid";
    public const string FilterCancelled = "cancelled";

    private int _selectedTab;
    private ContractorRow? _selectedContractor;
    private bool _showArchived;
    private OrderRow? _selectedOrder;
    private Option<string> _orderFilter;
    private Option<YearMonth>? _selectedMonth;
    private bool _suppress;

    public ContractorsViewModel(StudioSession session) : base(session)
    {
        ContractorEditor = new ContractorEditor();
        OrderEditor = new OrderEditor(() => Session.Data, () => Session.Today);

        OrderFilters = new List<Option<string>>
        {
            new(FilterAll, L.T("전체")),
            new(FilterOpen, L.T("진행 중")),
            new(FilterUnpaid, L.T("검수 완료 · 미지급")),
            new(FilterPaid, DisplayNames.Of(OrderStatus.Paid)),
            new(FilterCancelled, DisplayNames.Of(OrderStatus.Cancelled)),
        };
        _orderFilter = OrderFilters[0];

        NewContractorCommand = new RelayCommand(NewContractor);
        SaveContractorCommand = new RelayCommand(SaveContractor);
        DeleteContractorCommand = new RelayCommand(DeleteContractor, () => !ContractorEditor.IsNew);
        BrowseContractFileCommand = new RelayCommand(BrowseContractFile);
        OpenContractFileCommand = new RelayCommand(OpenContractFile, () => !string.IsNullOrWhiteSpace(ContractorEditor.ContractFilePath));
        NewOrderForContractorCommand = new RelayCommand(NewOrderForContractor, () => !ContractorEditor.IsNew);

        NewOrderCommand = new RelayCommand(() => NewOrder(null));
        SaveOrderCommand = new RelayCommand(SaveOrder);
        DeleteOrderCommand = new RelayCommand(DeleteOrder, () => !OrderEditor.IsNew);
        MarkAcceptedCommand = new RelayCommand(MarkAccepted, () => _selectedOrder?.Model.IsOpen == true);
        MarkPaidCommand = new RelayCommand(MarkPaid, () => _selectedOrder?.Model.Status is OrderStatus.Ordered or OrderStatus.Submitted or OrderStatus.Accepted);

        ExportCsvCommand = new RelayCommand(ExportCsv, () => Payments.Count > 0);

        ContractorEditor.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ContractorEditor.ContractFilePath))
            {
                OpenContractFileCommand.RaiseCanExecuteChanged();
            }
        };

        // 처음 보이는 '새 발주' 칸도 바로 쓸 수 있게(발주일 = 오늘).
        OrderEditor.Load(null);
    }

    public override string Title => L.T("외주");

    public override string Subtitle => L.T("외주처·발주·검수·지급과 원천징수, 근로자성 점검");

    /// <summary>0: 외주처, 1: 발주·지급, 2: 월별 지급 내역</summary>
    public int SelectedTab
    {
        get => _selectedTab;
        set
        {
            if (value >= 0)
            {
                SetProperty(ref _selectedTab, value);
            }
        }
    }

    /// <summary>사용법 화면 등에서 탭을 골라 들어올 때: "contractors", "orders", "payments".</summary>
    public override void ShowSection(string section)
    {
        SelectedTab = section switch
        {
            "orders" => 1,
            "payments" => 2,
            _ => 0,
        };
    }

    /// <summary>목록이 비었을 때 표 위에 보여 줄 안내.</summary>
    public string ContractorsEmptyText => Session.Data.Contractors.Count == 0
        ? L.T("아직 등록한 외주처가 없습니다.\n오른쪽 칸을 채우고 [저장]을 누르세요.")
        : L.T("보관한 외주처만 있습니다. [보관한 외주처 포함]을 켜면 보입니다.");

    public string OrdersEmptyText => Session.Data.Orders.Count == 0
        ? Session.Data.Contractors.Count == 0
            ? L.T("아직 발주가 없습니다.\n먼저 [외주처] 탭에서 외주처를 등록하세요.")
            : L.T("아직 발주가 없습니다.\n[+ 새 발주]를 누르고 오른쪽 칸을 채워 저장하세요.")
        : L.T("이 조건에 맞는 발주가 없습니다. 위의 목록에서 '전체'를 고르세요.");

    public string PaymentsEmptyText => L.T("이 달에 지급 완료한 발주가 없습니다.");

    // ── 외주처 ─────────────────────────────────────────────────────

    public ObservableCollection<ContractorRow> Contractors { get; } = new();

    public ContractorEditor ContractorEditor { get; }

    public ContractorRow? SelectedContractor
    {
        get => _selectedContractor;
        set
        {
            if (!SetProperty(ref _selectedContractor, value) || _suppress || value is null)
            {
                return;
            }

            ContractorEditor.Load(value.Model);
            RaiseContractorCommands();
        }
    }

    public bool ShowArchived
    {
        get => _showArchived;
        set
        {
            if (SetProperty(ref _showArchived, value))
            {
                RebuildContractors(ContractorEditor.EditingId);
            }
        }
    }

    public RelayCommand NewContractorCommand { get; }
    public RelayCommand SaveContractorCommand { get; }
    public RelayCommand DeleteContractorCommand { get; }
    public RelayCommand BrowseContractFileCommand { get; }
    public RelayCommand OpenContractFileCommand { get; }
    public RelayCommand NewOrderForContractorCommand { get; }

    public string ContractorGuide =>
        L.T("용역계약서에는 작업 범위(결과물), 검수 기준, 대금 지급 시점, 저작재산권 양도 범위를 적고 2차적저작물작성권까지 양도한다고 명시하세요. 따로 정하지 않으면 양도 범위에서 빠진 것으로 추정됩니다.");

    // ── 발주·지급 ──────────────────────────────────────────────────

    public ObservableCollection<OrderRow> Orders { get; } = new();

    public OrderEditor OrderEditor { get; }

    public IReadOnlyList<Option<string>> OrderFilters { get; }

    public Option<string> OrderFilter
    {
        get => _orderFilter;
        set
        {
            // 화면을 떠날 때 WPF가 콤보박스 선택을 null로 되돌려 보내므로 무시합니다(값이 기본값으로 바뀌는 것 방지).
            if (value is null)
            {
                return;
            }

            if (SetProperty(ref _orderFilter, value))
            {
                RebuildOrders(OrderEditor.EditingId);
            }
        }
    }

    public OrderRow? SelectedOrder
    {
        get => _selectedOrder;
        set
        {
            if (!SetProperty(ref _selectedOrder, value))
            {
                return;
            }

            if (!_suppress && value is not null)
            {
                OrderEditor.Load(value.Model);
            }

            RaiseOrderCommands();
        }
    }

    public RelayCommand NewOrderCommand { get; }
    public RelayCommand SaveOrderCommand { get; }
    public RelayCommand DeleteOrderCommand { get; }
    public RelayCommand MarkAcceptedCommand { get; }
    public RelayCommand MarkPaidCommand { get; }

    // ── 월별 지급 내역 ─────────────────────────────────────────────

    public ObservableCollection<Option<YearMonth>> MonthOptions { get; } = new();

    public Option<YearMonth>? SelectedMonth
    {
        get => _selectedMonth;
        set
        {
            // 화면을 떠날 때 WPF가 콤보박스 선택을 null로 되돌려 보내므로 무시합니다(값이 기본값으로 바뀌는 것 방지).
            if (value is null)
            {
                return;
            }

            if (SetProperty(ref _selectedMonth, value))
            {
                RebuildPayments();
            }
        }
    }

    public ObservableCollection<PaymentRow> Payments { get; } = new();

    public string PaymentTotals { get; private set; } = "";

    public string PaymentDeadlines { get; private set; } = "";

    public RelayCommand ExportCsvCommand { get; }

    public override void Refresh()
    {
        // 편집 중이던 외주처·발주가 사라졌으면(삭제·불러오기) 편집 칸을 비웁니다.
        var data = Session.Data;
        if (ContractorEditor.EditingId is { } contractorId && data.FindContractor(contractorId) is null)
        {
            ContractorEditor.Load(null);
        }

        OrderEditor.RefreshContractors();
        if (OrderEditor.EditingId is { } orderId && data.Orders.All(o => o.Id != orderId))
        {
            OrderEditor.Load(null);
        }

        RebuildContractors(ContractorEditor.EditingId);
        RebuildOrders(OrderEditor.EditingId);
        RebuildMonths();
        RaiseContractorCommands();
    }

    public override void OnDataReplaced()
    {
        ContractorEditor.Load(null);
        OrderEditor.RefreshContractors();
        OrderEditor.Load(null);
        _selectedMonth = null;
        Refresh();
    }

    // ── 목록 다시 만들기 ────────────────────────────────────────────

    private void RebuildContractors(Guid? keepId)
    {
        var data = Session.Data;
        _suppress = true;
        try
        {
            Contractors.Clear();
            foreach (var c in data.Contractors
                         .Where(c => ShowArchived || !c.Archived || c.Id == keepId)
                         .OrderBy(c => c.Archived)
                         .ThenBy(c => c.Name, StringComparer.CurrentCulture))
            {
                Contractors.Add(new ContractorRow(c, data));
            }

            SelectedContractor = keepId is { } id ? Contractors.FirstOrDefault(r => r.Model.Id == id) : null;
        }
        finally
        {
            _suppress = false;
        }

        OnPropertiesChanged(nameof(ContractorsEmptyText), nameof(OrdersEmptyText));
    }

    private void RebuildOrders(Guid? keepId)
    {
        var data = Session.Data;
        var today = Session.Today;
        var filter = _orderFilter.Value;
        _suppress = true;
        try
        {
            Orders.Clear();
            foreach (var o in data.Orders
                         .Where(o => Matches(o, filter) || o.Id == keepId)
                         .OrderByDescending(o => o.OrderDate))
            {
                Orders.Add(new OrderRow(o, data, today));
            }

            SelectedOrder = keepId is { } id ? Orders.FirstOrDefault(r => r.Model.Id == id) : null;
        }
        finally
        {
            _suppress = false;
        }

        RaiseOrderCommands();
        OnPropertyChanged(nameof(OrdersEmptyText));
    }

    private static bool Matches(WorkOrder order, string filter) => filter switch
    {
        FilterOpen => order.IsOpen,
        FilterUnpaid => order.Status == OrderStatus.Accepted,
        FilterPaid => order.Status == OrderStatus.Paid,
        FilterCancelled => order.Status == OrderStatus.Cancelled,
        _ => true,
    };

    private void RebuildMonths()
    {
        var data = Session.Data;
        var current = YearMonth.From(Session.Today);
        var keep = _selectedMonth?.Value;

        MonthOptions.Clear();
        for (var i = 0; i < 24; i++)
        {
            var m = current.AddMonths(-i);
            MonthOptions.Add(new Option<YearMonth>(m, m.ToDisplay()));
        }

        YearMonth target;
        if (keep is { } k && MonthOptions.Any(o => o.Value == k))
        {
            target = k;
        }
        else
        {
            var latestPaid = data.Orders
                .Where(o => o.Status == OrderStatus.Paid && o.PaidDate is not null)
                .Select(o => YearMonth.From(o.PaidDate!.Value))
                .Where(m => m <= current && m > current.AddMonths(-24))
                .DefaultIfEmpty(current)
                .Max();
            target = latestPaid;
        }

        _selectedMonth = MonthOptions.First(o => o.Value == target);
        OnPropertyChanged(nameof(SelectedMonth));
        RebuildPayments();
    }

    private void RebuildPayments()
    {
        Payments.Clear();
        PaymentTotals = "";
        PaymentDeadlines = "";

        if (_selectedMonth is { } option)
        {
            var month = option.Value;
            var rows = CsvExporter.PaidOrders(Session.Data, month);
            foreach (var row in rows)
            {
                Payments.Add(new PaymentRow(row));
            }

            var gross = rows.Sum(r => r.Payment.Gross);
            var income = rows.Sum(r => r.Payment.IncomeTax);
            var local = rows.Sum(r => r.Payment.LocalIncomeTax);
            var vat = rows.Sum(r => r.Payment.Vat);
            var net = rows.Sum(r => r.Payment.NetPayable);
            PaymentTotals = L.F("{0}건 · 지급액 {1} · 소득세 {2} · 지방소득세 {3} · 부가세 {4} · 실지급 {5}", rows.Count, Fmt.Money(gross), Fmt.Money(income), Fmt.Money(local), Fmt.Money(vat), Fmt.Money(net));

            if (income > 0)
            {
                var settings = Session.Settings;
                var calendar = OperatingCalendar.From(settings);
                var withholdingDue = calendar.OnOrNextBusinessDay(
                    ComplianceScheduler.WithholdingDueRaw(month, settings.SemiAnnualWithholding));
                var statementDue = calendar.OnOrNextBusinessDay(ComplianceScheduler.BusinessIncomeStatementDueRaw(month));
                PaymentDeadlines = L.F("원천세 신고·납부 {0}까지 · 사업소득 간이지급명세서 {1}까지", Fmt.DateWithDay(withholdingDue), Fmt.DateWithDay(statementDue));
            }
        }

        OnPropertiesChanged(nameof(PaymentTotals), nameof(PaymentDeadlines));
        ExportCsvCommand.RaiseCanExecuteChanged();
    }

    // ── 외주처 명령 ────────────────────────────────────────────────

    private void NewContractor()
    {
        _suppress = true;
        SelectedContractor = null;
        _suppress = false;
        ContractorEditor.Load(null);
        RaiseContractorCommands();
    }

    private void SaveContractor()
    {
        var data = Session.Data;
        var target = ContractorEditor.IsNew ? null : data.FindContractor(ContractorEditor.EditingId!.Value);
        var isNew = target is null;
        target ??= new Contractor();

        if (!ContractorEditor.TryApply(target))
        {
            return;
        }

        if (isNew)
        {
            data.Contractors.Add(target);
        }

        if (!CommitChange(isNew ? L.F("외주처 추가: {0}", target.Name) : L.F("외주처 수정: {0}", target.Name)))
        {
            return;
        }

        ContractorEditor.Load(target);
        RebuildContractors(target.Id);
        OrderEditor.RefreshContractors();
        RebuildOrders(OrderEditor.EditingId);
        RaiseContractorCommands();
    }

    private void DeleteContractor()
    {
        var data = Session.Data;
        var target = ContractorEditor.EditingId is { } id ? data.FindContractor(id) : null;
        if (target is null)
        {
            return;
        }

        var orderCount = data.Orders.Count(o => o.ContractorId == target.Id);
        if (orderCount > 0)
        {
            Dialogs.ShowInfo(
                L.F("{0}에는 발주·지급 기록이 {1}건 있어 삭제할 수 없습니다.\n원천세·지급명세서 자료로 남겨야 하니 '보관'에 체크하고 저장해 목록에서 숨기세요.", target.Name, orderCount),
                L.T("외주처 삭제"));
            return;
        }

        var assigned = data.ContractorAssignments.Count(a => a.ContractorId == target.Id);
        var detail = assigned > 0 ? L.F("\n프로젝트 배정 {0}건도 함께 지워집니다.", assigned) : "";
        if (!Dialogs.Confirm(L.F("{0} 외주처를 삭제할까요?{1}", target.Name, detail), L.T("외주처 삭제")))
        {
            return;
        }

        DataLinks.RemoveContractor(data, target);
        if (!CommitChange(L.F("외주처 삭제: {0}", target.Name)))
        {
            return;
        }

        ContractorEditor.Load(null);
        RebuildContractors(null);
        OrderEditor.RefreshContractors();
        RaiseContractorCommands();
    }

    private void BrowseContractFile()
    {
        var path = Dialogs.PickOpenFile(
            L.T("계약서 파일 선택"),
            L.T("계약서 (*.pdf;*.docx;*.hwp;*.hwpx;*.png;*.jpg)|*.pdf;*.docx;*.hwp;*.hwpx;*.png;*.jpg|모든 파일 (*.*)|*.*"));
        if (path is not null)
        {
            ContractorEditor.ContractFilePath = path;
        }
    }

    private void OpenContractFile()
    {
        var path = ContractorEditor.ContractFilePath;
        if (!File.Exists(path))
        {
            Dialogs.ShowError(L.F("파일을 찾을 수 없습니다.\n{0}", path), L.T("계약서 열기"));
            return;
        }

        Dialogs.OpenPath(path);
    }

    private void NewOrderForContractor()
    {
        var contractorId = ContractorEditor.EditingId;
        SelectedTab = 1;
        NewOrder(contractorId);
    }

    // ── 발주 명령 ──────────────────────────────────────────────────

    private void NewOrder(Guid? contractorId)
    {
        _suppress = true;
        SelectedOrder = null;
        _suppress = false;
        OrderEditor.RefreshContractors();
        OrderEditor.Load(null, contractorId);
        RaiseOrderCommands();
    }

    private void SaveOrder()
    {
        var data = Session.Data;
        var target = OrderEditor.IsNew ? null : data.Orders.FirstOrDefault(o => o.Id == OrderEditor.EditingId);
        var isNew = target is null;
        target ??= new WorkOrder();

        if (!OrderEditor.TryApply(target))
        {
            return;
        }

        if (isNew)
        {
            data.Orders.Add(target);
        }

        if (!CommitChange(isNew ? L.F("발주 추가: {0}", target.Title) : L.F("발주 수정: {0}", target.Title)))
        {
            return;
        }

        OrderEditor.Load(target);
        AfterOrderChange(target.Id);
    }

    private void DeleteOrder()
    {
        var data = Session.Data;
        var target = data.Orders.FirstOrDefault(o => o.Id == OrderEditor.EditingId);
        if (target is null)
        {
            return;
        }

        var message = target.Status == OrderStatus.Paid
            ? L.F("'{0}'은(는) 지급 완료 기록입니다. 삭제하면 원천세·지급명세서 자료에서도 빠집니다.\n정말 삭제할까요? (잘못 입력한 경우에만 삭제하세요)", target.Title)
            : L.F("'{0}' 발주를 삭제할까요? 진행하지 않기로 했다면 상태를 '취소'로 바꿔도 됩니다.", target.Title);
        if (!Dialogs.Confirm(message, L.T("발주 삭제")))
        {
            return;
        }

        data.Orders.Remove(target);
        if (!CommitChange(L.F("발주 삭제: {0}", target.Title)))
        {
            return;
        }

        OrderEditor.Load(null);
        AfterOrderChange(null);
    }

    private void MarkAccepted()
    {
        var order = _selectedOrder?.Model;
        if (order is null || !order.IsOpen)
        {
            return;
        }

        order.Status = OrderStatus.Accepted;
        order.AcceptedDate = Session.Today;
        if (!CommitChange(L.F("검수 완료: {0}", order.Title)))
        {
            return;
        }

        OrderEditor.Load(order);
        AfterOrderChange(order.Id);
    }

    private void MarkPaid()
    {
        var data = Session.Data;
        var order = _selectedOrder?.Model;
        var contractor = order is null ? null : data.FindContractor(order.ContractorId);
        if (order is null || contractor is null || order.Status is OrderStatus.Paid or OrderStatus.Cancelled)
        {
            return;
        }

        var payment = PaymentCalculator.Calculate(order, contractor, data.Settings);
        var detail = payment.TotalWithheld > 0
            ? L.F("\n원천징수 {0} (소득세 {1} + 지방소득세 {2})", Fmt.Money(payment.TotalWithheld), Fmt.Money(payment.IncomeTax), Fmt.Money(payment.LocalIncomeTax))
            : payment.Vat > 0 ? L.F("\n부가세 {0} 포함", Fmt.Money(payment.Vat)) : "";
        if (!Dialogs.Confirm(
                L.F("'{0}'을(를) 오늘({1}) 지급 완료로 기록할까요?\n이체할 금액: {2}{3}", order.Title, Fmt.Date(Session.Today), Fmt.Money(payment.NetPayable), detail),
                L.T("지급 완료")))
        {
            return;
        }

        order.Status = OrderStatus.Paid;
        order.AcceptedDate ??= Session.Today;
        order.PaidDate = Session.Today;
        order.Payment = payment;
        if (!CommitChange(L.F("지급 완료: {0}", order.Title)))
        {
            return;
        }

        OrderEditor.Load(order);
        AfterOrderChange(order.Id);
    }

    private void AfterOrderChange(Guid? keepId)
    {
        RebuildOrders(keepId);
        RebuildContractors(ContractorEditor.EditingId);
        RebuildPayments();
    }

    private void ExportCsv()
    {
        if (_selectedMonth is not { } option)
        {
            return;
        }

        var month = option.Value;
        var path = Dialogs.PickSaveFile(L.T("지급 내역 CSV 저장"), L.F("외주지급_{0}.csv", month), L.T("CSV 파일 (*.csv)|*.csv"));
        if (path is null)
        {
            return;
        }

        try
        {
            File.WriteAllText(path, CsvExporter.PaymentsForMonth(Session.Data, month), CsvExporter.FileEncoding);
            Dialogs.ShowInfo(
                L.F("저장했습니다.\n{0}\n\n세무대리인에게 보낼 때 소득자 주민등록번호는 별도의 안전한 방법으로 전달하세요.", path),
                L.T("CSV 저장"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Dialogs.ShowError(L.F("저장하지 못했습니다.\n{0}", ex.Message), L.T("CSV 저장"));
        }
    }

    private void RaiseContractorCommands()
    {
        DeleteContractorCommand.RaiseCanExecuteChanged();
        OpenContractFileCommand.RaiseCanExecuteChanged();
        NewOrderForContractorCommand.RaiseCanExecuteChanged();
    }

    private void RaiseOrderCommands()
    {
        DeleteOrderCommand.RaiseCanExecuteChanged();
        MarkAcceptedCommand.RaiseCanExecuteChanged();
        MarkPaidCommand.RaiseCanExecuteChanged();
    }
}
