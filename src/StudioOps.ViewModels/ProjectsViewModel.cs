using System.Collections.ObjectModel;
using StudioOps.Core.Models;
using StudioOps.Core.Services;
using StudioOps.ViewModels.Infrastructure;

namespace StudioOps.ViewModels;

/// <summary>
/// 프로젝트 화면: 한눈에 보기(자원 풀과 이번 달 돈이 어느 프로젝트로 가는지), 프로젝트(정보·자원 배정·상세), 인력 투입,
/// 자금 배정, 장비·좌석, 비용 기록, 비용 종류·수수료.
/// </summary>
public sealed class ProjectsViewModel : PageViewModel
{
    public const int TabOverview = 0;
    public const int TabProjects = 1;
    public const int TabPeople = 2;
    public const int TabCapital = 3;
    public const int TabGear = 4;
    public const int TabCosts = 5;
    public const int TabGuide = 6;

    private const string FilterAll = "*";
    private const string FilterCommon = "";

    private int _selectedTab;
    private bool _suppress;
    private ProjectRow? _selectedProject;
    private Guid? _detailId;
    private PersonLoadRow? _selectedPerson;
    private Guid? _personId;
    private AssignmentRow? _selectedAssignment;
    private CostRecordRow? _selectedCost;
    private Option<string>? _costFilter;
    private Option<string>? _selectedUnlinkedSource;
    private bool _showClosed;
    private bool _isEditorOpen = true;

    // [+ 새 프로젝트]를 눌러 새 프로젝트를 쓰는 중인지(아니면 프로젝트 탭에 들어올 때 첫 프로젝트를 골라 보여 줌).
    private bool _creatingNew;

    public ProjectsViewModel(StudioSession session) : base(session)
    {
        NewProjectCommand = new RelayCommand(NewProject);
        ToggleEditorCommand = new RelayCommand(() => IsEditorOpen = !IsEditorOpen);
        SaveProjectCommand = new RelayCommand(SaveProject);
        DeleteProjectCommand = new RelayCommand(DeleteProject, () => !Editor.IsNew);
        OpenProjectCommand = new RelayCommand<ProjectCard>(card =>
        {
            if (card is not null)
            {
                SelectedTab = TabProjects;
                SelectProject(card.Model.Id);
            }
        });
        NewAssignmentCommand = new RelayCommand(NewAssignment, () => _personId is not null);
        SaveAssignmentCommand = new RelayCommand(SaveAssignment, () => _personId is not null);
        EndAssignmentCommand = new RelayCommand(EndAssignment, () => _selectedAssignment is { IsActive: true });
        DeleteAssignmentCommand = new RelayCommand(DeleteAssignment, () => _selectedAssignment is not null);
        NewCostCommand = new RelayCommand(NewCost);
        SaveCostCommand = new RelayCommand(SaveCost);
        DeleteCostCommand = new RelayCommand(DeleteCost, () => !CostEditor.IsNew);
        LinkRevenueCommand = new RelayCommand(LinkRevenue, () => _selectedUnlinkedSource is not null && _detailId is not null);
        OpenSourceCommand = new RelayCommand<GuideSource>(source =>
        {
            if (source is not null)
            {
                Dialogs.OpenPath(source.Url);
            }
        });

        Resources = new ProjectResourcePanel(session, Refresh, OpenPersonAssignment);
        Capital = new CapitalViewModel(session, Refresh, OpenProjectDetail);
        Gear = new GearViewModel(session, Refresh);

        Editor.Load(null, session.Today);
        CostEditor.SetProjects(session.Data, null);
        CostEditor.LoadNew(null, session.Today);
    }

    public override string Title => L.T("프로젝트");

    public override string Subtitle => L.T("회사 전체의 인력·자금·외주·장비를 게임 프로젝트에 배정하고, 들어간 돈을 봅니다");

    public int SelectedTab
    {
        get => _selectedTab;
        set
        {
            // 화면을 떠날 때 WPF가 -1을 보내도 마지막 탭을 기억합니다.
            if (value >= 0)
            {
                SetProperty(ref _selectedTab, value);
            }
        }
    }

    public override void ShowSection(string section)
    {
        SelectedTab = section switch
        {
            "list" => TabProjects,
            "people" => TabPeople,
            "capital" => TabCapital,
            "gear" => TabGear,
            "costs" => TabCosts,
            "guide" => TabGuide,
            _ => TabOverview,
        };
    }

    // ── 한눈에 보기 ────────────────────────────────────────────────

    /// <summary>회사 전체 풀: 인력·자금·외주 인력·장비·좌석이 프로젝트에 얼마나 배정됐고 얼마나 남았는지.</summary>
    public ObservableCollection<PoolTile> PoolTiles { get; } = new();

    public ObservableCollection<SplitSegment> MoneySplit { get; } = new();

    public ObservableCollection<ProjectCard> Cards { get; } = new();

    public string MonthTotalText { get; private set; } = "";

    public string MonthNote =>
        L.T("직원 인건비와 매달 나가는 돈은 오늘 기준 한 달 치(월 소진액과 같은 기준), 외주·한 번 낸 돈은 이번 달에 기록된 것입니다.");

    public string CommonText { get; private set; } = "";

    public bool HasProjects => Session.Data.Projects.Count > 0;

    public bool HasMoney { get; private set; }

    /// <summary>종료한 프로젝트 카드도 보일지.</summary>
    public bool ShowClosed
    {
        get => _showClosed;
        set
        {
            if (SetProperty(ref _showClosed, value))
            {
                Refresh();
            }
        }
    }

    public RelayCommand<ProjectCard> OpenProjectCommand { get; }

    // ── 프로젝트 ───────────────────────────────────────────────────

    public ObservableCollection<ProjectRow> ProjectRows { get; } = new();

    public ProjectEditor Editor { get; } = new();

    public RelayCommand NewProjectCommand { get; }

    /// <summary>프로젝트 정보 편집 칸 펼치기·접기.</summary>
    public RelayCommand ToggleEditorCommand { get; }

    public RelayCommand SaveProjectCommand { get; }

    public RelayCommand DeleteProjectCommand { get; }

    public ProjectRow? SelectedProject
    {
        get => _selectedProject;
        set
        {
            if (!SetProperty(ref _selectedProject, value) || _suppress || value is null)
            {
                return;
            }

            _detailId = value.Model.Id;
            _creatingNew = false;
            Editor.Load(value.Model, Session.Today);
            Fee.UseEngine(value.Model.Engine);
            IsEditorOpen = false;
            DeleteProjectCommand.RaiseCanExecuteChanged();
            BuildDetail();
        }
    }

    public bool HasDetail { get; private set; }

    /// <summary>프로젝트 정보 편집 칸을 펼쳤는지. 새 프로젝트를 만들 때는 펼치고, 목록에서 고르면 접습니다.</summary>
    public bool IsEditorOpen { get => _isEditorOpen; set => SetProperty(ref _isEditorOpen, value); }

    public string DetailTitle { get; private set; } = "";

    public string DetailMeta { get; private set; } = "";

    public string DetailSince { get; private set; } = "";

    public ObservableCollection<KpiTile> DetailTiles { get; } = new();

    /// <summary>상세의 '자원 배정': 이 프로젝트에 인력·자금·외주 인력·장비·좌석을 넣고 뺍니다.</summary>
    public ProjectResourcePanel Resources { get; }

    public ObservableCollection<CostLineRow> DetailLines { get; } = new();

    public ObservableCollection<BarItem> DetailBars { get; } = new();

    public string DetailBarsCaption { get; private set; } = "";

    public string DetailLinksText { get; private set; } = "";

    public ObservableCollection<Option<string>> UnlinkedSources { get; } = new();

    public Option<string>? SelectedUnlinkedSource
    {
        get => _selectedUnlinkedSource;
        set
        {
            if (value is not null && SetProperty(ref _selectedUnlinkedSource, value))
            {
                LinkRevenueCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public bool HasUnlinkedRevenue => UnlinkedSources.Count > 0;

    public string UnlinkedRevenueText { get; private set; } = "";

    public RelayCommand LinkRevenueCommand { get; }

    // ── 인력 투입 ──────────────────────────────────────────────────

    public ObservableCollection<PersonLoadRow> People { get; } = new();

    public bool HasPeople => People.Count > 0;

    public string FteSummary { get; private set; } = "";

    public PersonLoadRow? SelectedPerson
    {
        get => _selectedPerson;
        set
        {
            if (!SetProperty(ref _selectedPerson, value) || _suppress || value is null)
            {
                return;
            }

            _personId = value.Employee.Id;
            BuildPersonAssignments();
            NewAssignment();
            RaisePersonCommands();
        }
    }

    public bool HasSelectedPerson => _personId is not null && Session.Data.FindEmployee(_personId) is not null;

    public string SelectedPersonTitle => Session.Data.FindEmployee(_personId) is { } e ? L.F("{0}의 프로젝트", e.Name) : "";

    public ObservableCollection<AssignmentRow> PersonAssignments { get; } = new();

    public AssignmentRow? SelectedAssignment
    {
        get => _selectedAssignment;
        set
        {
            if (!SetProperty(ref _selectedAssignment, value) || _suppress)
            {
                return;
            }

            if (value is not null)
            {
                AssignmentEditor.SetProjects(Session.Data, value.Model.ProjectId);
                AssignmentEditor.Load(value.Model, null, 100, null);
            }

            RaisePersonCommands();
        }
    }

    public AssignmentEditor AssignmentEditor { get; } = new();

    public RelayCommand NewAssignmentCommand { get; }

    // ── 자금 배정 · 장비·좌석 ──────────────────────────────────────

    public CapitalViewModel Capital { get; }

    public GearViewModel Gear { get; }

    public RelayCommand SaveAssignmentCommand { get; }

    public RelayCommand EndAssignmentCommand { get; }

    public RelayCommand DeleteAssignmentCommand { get; }

    // ── 비용 기록 ──────────────────────────────────────────────────

    public ObservableCollection<Option<string>> CostFilterOptions { get; } = new();

    public Option<string>? CostFilter
    {
        get => _costFilter;
        set
        {
            if (value is not null && SetProperty(ref _costFilter, value) && !_suppress)
            {
                BuildCosts();
            }
        }
    }

    public ObservableCollection<CostRecordRow> CostRows { get; } = new();

    public string CostSummary { get; private set; } = "";

    public CostRecordRow? SelectedCost
    {
        get => _selectedCost;
        set
        {
            if (!SetProperty(ref _selectedCost, value) || _suppress || value is null)
            {
                return;
            }

            CostEditor.SetProjects(Session.Data, value.Spending?.ProjectId ?? value.Expense?.ProjectId);
            if (value.Spending is { } s)
            {
                CostEditor.Load(s);
            }
            else if (value.Expense is { } x)
            {
                CostEditor.Load(x);
            }

            DeleteCostCommand.RaiseCanExecuteChanged();
        }
    }

    public CostEditor CostEditor { get; } = new();

    public RelayCommand NewCostCommand { get; }

    public RelayCommand SaveCostCommand { get; }

    public RelayCommand DeleteCostCommand { get; }

    // ── 비용 종류·수수료 ───────────────────────────────────────────

    public IReadOnlyList<GuideGroup> GuideGroups { get; } = CostGuide.Entries
        .GroupBy(e => e.Group)
        .Select(g => new GuideGroup(g.Key, g.ToList()))
        .ToList();

    public IReadOnlyList<GuideSource> Sources => CostGuide.Sources;

    public string GuideAsOf => L.F("금액·요율은 {0}에 공개 자료로 확인한 참고치입니다. 바뀔 수 있으니 결제 전에 각 사이트에서 확인하세요.", CostGuide.AsOf);

    public FeeCalculator Fee { get; } = new();

    public RelayCommand<GuideSource> OpenSourceCommand { get; }

    // ── 새로 그리기 ────────────────────────────────────────────────

    public override void Refresh()
    {
        var data = Session.Data;
        if (_detailId is { } id && data.FindProject(id) is null)
        {
            _detailId = null;
            Editor.Load(null, Session.Today);
            IsEditorOpen = true;
        }

        if (data.FindEmployee(_personId) is not { } person || !person.IsEmployedOn(Session.Today))
        {
            _personId = null;
        }

        if (CostEditor.EditingId is { } costId && data.Spendings.All(x => x.Id != costId) && data.Expenses.All(x => x.Id != costId))
        {
            CostEditor.SetProjects(data, null);
            CostEditor.LoadNew(null, Session.Today);
        }
        else
        {
            // 다른 탭·화면에서 프로젝트를 만들거나 지웠을 수 있으니 목록을 다시 채웁니다(지운 프로젝트를 고른 채 저장되지 않게).
            CostEditor.SetProjects(data, ExistingProject(CostEditor.SelectedProject?.Value));
        }

        BuildOverview();
        BuildProjectList();
        BuildDetail();
        BuildPeople();
        if (AssignmentEditor.EditingId is { } assignmentId && data.Assignments.All(a => a.Id != assignmentId))
        {
            // 고치던 투입 기록이 지워졌으면(프로젝트 삭제 등) 새로 넣기 칸으로.
            if (_personId is not null)
            {
                NewAssignment();
            }
        }
        else if (AssignmentEditor.ProjectOptions.Count > 0)
        {
            AssignmentEditor.SetProjects(data, ExistingProject(AssignmentEditor.SelectedProject?.Value));
        }

        Capital.Build();
        Gear.Build();
        BuildCostFilter();
        BuildCosts();
        OnPropertiesChanged(nameof(HasProjects), nameof(HasSelectedPerson), nameof(SelectedPersonTitle));
        DeleteProjectCommand.RaiseCanExecuteChanged();
        DeleteCostCommand.RaiseCanExecuteChanged();
        RaisePersonCommands();
    }

    public override void OnDataReplaced()
    {
        _detailId = null;
        _personId = null;
        _creatingNew = false;
        Editor.Load(null, Session.Today);
        IsEditorOpen = true;
        CostEditor.SetProjects(Session.Data, null);
        CostEditor.LoadNew(null, Session.Today);
        Capital.Reset();
        Gear.Reset();
        Refresh();
    }

    /// <summary>[인력 투입] 탭으로 가서 그 사람의 그 프로젝트 투입을 고를 수 있게 엽니다.</summary>
    private void OpenPersonAssignment(Guid employeeId, Guid projectId)
    {
        SelectedTab = TabPeople;
        var person = People.FirstOrDefault(p => p.Employee.Id == employeeId);
        if (person is null)
        {
            return;
        }

        if (ReferenceEquals(_selectedPerson, person))
        {
            _personId = employeeId;
            BuildPersonAssignments();
            NewAssignment();
        }
        else
        {
            SelectedPerson = person;
        }

        var today = Session.Today;
        SelectedAssignment = PersonAssignments.FirstOrDefault(a => a.Model.ProjectId == projectId && a.Model.IsActiveOn(today))
                             ?? PersonAssignments.FirstOrDefault(a => a.Model.ProjectId == projectId);
        OnPropertiesChanged(nameof(HasSelectedPerson), nameof(SelectedPersonTitle));
        RaisePersonCommands();
    }

    /// <summary>프로젝트 탭에서 그 프로젝트의 상세(자원 배정)를 엽니다.</summary>
    private void OpenProjectDetail(Guid projectId)
    {
        SelectedTab = TabProjects;
        SelectProject(projectId);
    }

    /// <summary>아직 있는 프로젝트면 그 id, 지워졌으면 null.</summary>
    private Guid? ExistingProject(Guid? id) => Session.Data.FindProject(id) is not null ? id : null;

    /// <summary>프로젝트 순서대로 0~4 색 번호.</summary>
    private Dictionary<Guid, int> Shades() =>
        Pickers.OrderedProjects(Session.Data).Select((p, i) => (p.Id, i)).ToDictionary(x => x.Id, x => x.i % 5);

    private void BuildOverview()
    {
        var data = Session.Data;
        var today = Session.Today;
        var shades = Shades();
        var current = ProjectCosts.CurrentMonth(data, today).ToDictionary(c => c.ProjectId ?? Guid.Empty);
        var total = current.Values.Sum(c => c.Total);

        MoneySplit.Clear();
        foreach (var project in Pickers.OrderedProjects(data))
        {
            var now = current[project.Id];
            if (now.Total > 0)
            {
                MoneySplit.Add(new SplitSegment(project.Name, now.Total, total, shades[project.Id], false));
            }
        }

        var common = current[Guid.Empty];
        if (common.Total > 0)
        {
            MoneySplit.Add(new SplitSegment(L.T("회사 공통"), common.Total, total, 0, true));
        }

        HasMoney = total > 0;
        MonthTotalText = L.F("이번 달 {0}", Fmt.Money(Math.Round(total, 0)));
        CommonText = L.F("회사 공통(프로젝트를 정하지 않은 돈) {0} — 인건비 {1} · 외주 {2} · 그 밖 {3}", Fmt.Man(common.Total), Fmt.Man(common.Staff), Fmt.Man(common.Outsourcing), Fmt.Man(common.Recurring + common.OneOff));

        Cards.Clear();
        foreach (var project in Pickers.OrderedProjects(data).Where(p => ShowClosed || !p.IsClosed))
        {
            Cards.Add(new ProjectCard(
                project, current[project.Id], ProjectCosts.SpentToDate(data, project, today), today, shades[project.Id],
                ResourcePool.Allocated(data, project.Id)));
        }

        BuildPoolTiles();
        OnPropertiesChanged(nameof(MonthTotalText), nameof(CommonText), nameof(HasMoney));
    }

    private void BuildPoolTiles()
    {
        var data = Session.Data;
        var today = Session.Today;
        PoolTiles.Clear();

        var people = ResourcePool.People(data, today);
        PoolTiles.Add(new PoolTile(
            L.T("인력"),
            people.People == 0 ? L.T("직원 없음") : L.F("여유 {0}", Fmt.Fte(people.FreeFte)),
            people.People == 0
                ? L.T("[인력]에서 직원을 넣으세요")
                : L.F("재직 {0}명 중 {1} 배정", people.People, Fmt.Fte(people.AllocatedFte)) + (people.OverCount > 0 ? L.F(" · 100% 넘은 사람 {0}명", people.OverCount) : ""),
            people.OverCount > 0 ? Tone.Warning : Tone.Neutral,
            "projects:people"));

        var capital = ResourcePool.Capital(data, today);
        PoolTiles.Add(new PoolTile(
            L.T("풀§자금"),
            capital.Free is { } free ? L.F("배정 안 한 돈 {0}", Fmt.Man(free)) : capital.Committed > 0 ? L.F("배정 {0}", Fmt.Man(capital.TotalAllocated)) : L.T("배정 없음"),
            capital.Cash is { } cash
                ? L.F("현금 {0} · 배정하고 안 쓴 돈 {1}", Fmt.Man(cash), Fmt.Man(capital.Committed))
                : L.T("[자금]에서 현금 잔고를 기록하면 남은 돈을 계산합니다"),
            capital.Free is < 0 ? Tone.Critical : Tone.Neutral,
            "projects:capital"));

        var activeContractors = data.Contractors.Where(c => !c.Archived).ToList();
        var assignedContractors = data.ContractorAssignments
            .Where(a => data.FindProject(a.ProjectId) is { IsClosed: false })
            .Select(a => a.ContractorId)
            .Distinct()
            .Count();
        PoolTiles.Add(new PoolTile(
            L.T("외주 인력"),
            activeContractors.Count == 0 ? L.T("외주처 없음") : L.F("{0}곳 배정", assignedContractors),
            activeContractors.Count == 0 ? L.T("[외주]에서 외주처를 넣으세요") : L.F("외주처 {0}곳 중 진행 중 프로젝트에 배정한 곳", activeContractors.Count),
            Tone.Neutral,
            "contractors"));

        var gear = data.Gear.Select(g => ResourcePool.Gear(data, g)).ToList();
        PoolTiles.Add(new PoolTile(
            L.T("장비·툴 좌석"),
            gear.Count == 0 ? L.T("등록 없음") : L.F("남은 것 {0}개", gear.Sum(g => Math.Max(0, g.Free))),
            gear.Count == 0
                ? L.T("[장비·좌석] 탭에서 PC·개발 키트·라이선스 좌석을 넣으세요")
                : L.F("{0}종 {1}개 중 {2}개 배정", gear.Count, gear.Sum(g => g.Item.Quantity), gear.Sum(g => g.Allocated)) +
                  (gear.Any(g => g.IsOver) ? L.F(" · 부족 {0}종", gear.Count(g => g.IsOver)) : ""),
            gear.Any(g => g.IsOver) ? Tone.Warning : Tone.Neutral,
            "projects:gear"));
    }

    private void BuildProjectList()
    {
        var data = Session.Data;
        var shades = Shades();
        var current = ProjectCosts.CurrentMonth(data, Session.Today).ToDictionary(c => c.ProjectId ?? Guid.Empty);
        _suppress = true;
        try
        {
            ProjectRows.Clear();
            foreach (var project in Pickers.OrderedProjects(data))
            {
                ProjectRows.Add(new ProjectRow(project, current[project.Id], shades[project.Id]));
            }

            // 고른 프로젝트가 없고 새로 쓰는 중도 아니면 첫 프로젝트를 보여 줍니다.
            if (_detailId is null && !_creatingNew && ProjectRows.Count > 0)
            {
                var first = ProjectRows[0].Model;
                _detailId = first.Id;
                Editor.Load(first, Session.Today);
                Fee.UseEngine(first.Engine);
                IsEditorOpen = false;
                DeleteProjectCommand.RaiseCanExecuteChanged();
            }

            SelectedProject = _detailId is { } id ? ProjectRows.FirstOrDefault(r => r.Model.Id == id) : null;
        }
        finally
        {
            _suppress = false;
        }
    }

    private void SelectProject(Guid id)
    {
        var row = ProjectRows.FirstOrDefault(r => r.Model.Id == id);
        if (row is null)
        {
            return;
        }

        if (ReferenceEquals(_selectedProject, row))
        {
            _detailId = id;
            Editor.Load(row.Model, Session.Today);
            IsEditorOpen = false;
            BuildDetail();
        }
        else
        {
            SelectedProject = row;
        }
    }

    private void BuildDetail()
    {
        var data = Session.Data;
        var today = Session.Today;
        var project = data.FindProject(_detailId);
        HasDetail = project is not null;
        DetailTiles.Clear();
        DetailLines.Clear();
        DetailBars.Clear();
        UnlinkedSources.Clear();
        Resources.Build(project?.Id);
        if (project is null)
        {
            OnPropertiesChanged(nameof(HasDetail), nameof(HasUnlinkedRevenue));
            return;
        }

        var now = ProjectCosts.CurrentMonth(data, today).Single(c => c.ProjectId == project.Id);
        var spent = ProjectCosts.SpentToDate(data, project, today);

        DetailTitle = project.Name;
        var meta = new List<string> { DisplayNames.Of(project.Stage), DisplayNames.Of(project.Engine) };
        if (!string.IsNullOrWhiteSpace(project.Platforms))
        {
            meta.Add(project.Platforms);
        }

        if (project.StartDate is { } start)
        {
            meta.Add(L.F("시작 {0}", Fmt.Date(start)));
        }

        meta.Add(project.LaunchDate is { } launch
            ? launch > today ? L.F("출시 예정 {0} ({1})", Fmt.Date(launch), Fmt.DDay(launch, today)) : L.F("출시 {0}", Fmt.Date(launch))
            : L.T("출시일 미정"));
        DetailMeta = string.Join(" · ", meta);
        DetailSince = spent.From > spent.To
            ? L.T("아직 시작 전입니다.")
            : L.F("{0}부터 오늘까지 · 출시일 전은 개발비, 출시일부터는 운영비", Fmt.Date(spent.From));

        DetailTiles.Add(new KpiTile(
            L.T("이번 달"),
            Fmt.Man(now.Total),
            L.F("인건비 {0}\n외주·그 밖 {1}", Fmt.Man(now.Staff), Fmt.Man(now.Outsourcing + now.Recurring + now.OneOff))));
        DetailTiles.Add(new KpiTile(
            L.T("지금까지 쓴 돈"),
            Fmt.Man(spent.Total.Total),
            L.F("개발비 {0}\n운영비 {1}", Fmt.Man(spent.Total.Development), Fmt.Man(spent.Total.Operation))));
        var allocated = ResourcePool.Allocated(data, project.Id);
        decimal? usage = allocated > 0 ? spent.Total.Total / allocated : null;
        DetailTiles.Add(new KpiTile(
            L.T("배정 자금"),
            usage is { } u ? L.F("{0:0}% 사용", u * 100) : "—",
            usage is null ? L.T("아래 자원 배정에서\n자금을 배정하세요") : L.F("{0} 중\n{1} 사용", Fmt.Man(allocated), Fmt.Man(spent.Total.Total)),
            usage is null ? Tone.Neutral : usage > 1m ? Tone.Critical : usage >= AlertGenerator.BudgetWarningRatio ? Tone.Warning : Tone.Good));
        DetailTiles.Add(new KpiTile(
            L.T("매출 · 손익"),
            spent.Revenue > 0 ? Fmt.Man(spent.Revenue) : "—",
            spent.Revenue > 0 ? L.F("손익 {0}\n(매출 − 지금까지 쓴 돈)", Fmt.Man(spent.Profit)) : L.T("연결된 매출 없음\n[자금]에서 프로젝트 선택"),
            spent.Revenue > 0 && spent.Profit >= 0 ? Tone.Good : Tone.Neutral));

        foreach (var line in spent.Lines)
        {
            DetailLines.Add(CostLineRow.From(line));
        }

        if (spent.Lines.Count > 0)
        {
            DetailLines.Add(new CostLineRow(L.T("합계"), "", spent.Total, isTotal: true));
        }

        var thisMonth = YearMonth.From(today);
        var series = ProjectCosts.MonthlyTotals(data, project, thisMonth.AddMonths(-11), thisMonth, today);
        foreach (var bar in BarItem.Build(series, m => m.Month == thisMonth, m => $"{m.Month.ToDisplay()}: {Fmt.Money(Math.Round(m.Amount, 0))}"))
        {
            DetailBars.Add(bar);
        }

        DetailBarsCaption = L.T("최근 12개월 쓴 돈 · 이번 달(오늘까지)은 강조");

        var links = DataLinks.CountProjectLinks(data, project.Id);
        var openTasks = data.Tasks.Count(t => t.ProjectId == project.Id && t.IsOpen);
        DetailLinksText = L.F("연결된 기록: 투입 {0}건 · 자금 배정 {1}건 · 외주 배정 {2}건 · 장비·좌석 배정 {3}건 · 외주 발주 {4}건 · 한 번 낸 돈 {5}건 · 매달 나가는 돈 {6}개 · 매출 기록 {7}건 · 열린 할 일 {8}건", links.Assignments, links.Capital, links.Contractors, links.Gear, links.Orders, links.Spendings, links.Expenses, links.Revenues, openTasks);

        var unlinked = data.Revenues.Where(r => r.ProjectId is null).ToList();
        if (unlinked.Count > 0)
        {
            UnlinkedSources.Add(new Option<string>(FilterAll, L.F("출처 모두 ({0}건)", unlinked.Count)));
            foreach (var group in unlinked.GroupBy(r => r.Source).OrderByDescending(g => g.Count()))
            {
                UnlinkedSources.Add(new Option<string>(group.Key, L.F("{0} ({1}건)", (string.IsNullOrWhiteSpace(group.Key) ? L.T("(출처 없음)") : group.Key), group.Count())));
            }

            SelectedUnlinkedSource = UnlinkedSources.Count > 1 ? UnlinkedSources[1] : UnlinkedSources[0];
            UnlinkedRevenueText = L.F("프로젝트를 정하지 않은 매출 기록이 {0}건 있습니다. 이 프로젝트의 매출이면 연결하세요.", unlinked.Count);
        }

        LinkRevenueCommand.RaiseCanExecuteChanged();
        OnPropertiesChanged(
            nameof(HasDetail), nameof(DetailTitle), nameof(DetailMeta), nameof(DetailSince),
            nameof(DetailBarsCaption), nameof(DetailLinksText), nameof(HasUnlinkedRevenue), nameof(UnlinkedRevenueText));
    }

    private void NewProject()
    {
        _suppress = true;
        SelectedProject = null;
        _suppress = false;
        _detailId = null;
        _creatingNew = true;
        Editor.Load(null, Session.Today);
        IsEditorOpen = true;
        DeleteProjectCommand.RaiseCanExecuteChanged();
        BuildDetail();
        SelectedTab = TabProjects;
    }

    private void SaveProject()
    {
        var data = Session.Data;
        var today = Session.Today;
        var target = data.FindProject(Editor.EditingId);
        var isNew = target is null;
        target ??= new Project();
        var wasClosed = target.IsClosed;
        if (!Editor.TryApply(target))
        {
            return;
        }

        if (isNew)
        {
            data.Projects.Add(target);
        }

        // 종료로 바꾸면 아직 투입 중인 사람의 투입을 오늘로 끝낼지 묻습니다(계속 비용이 잡히지 않게).
        if (!wasClosed && target.IsClosed)
        {
            var active = data.Assignments.Where(a => a.ProjectId == target.Id && a.IsActiveOn(today)).ToList();
            if (active.Count > 0 && Dialogs.Confirm(
                    L.F("'{0}'에 아직 투입 중인 직원이 {1}명 있습니다.\n투입을 오늘로 끝낼까요? (지난 기록은 그대로 남습니다)", target.Name, active.Count),
                    L.T("프로젝트 종료")))
            {
                foreach (var a in active)
                {
                    a.EndDate = today;
                }
            }

            // 장비·좌석과 외주 배정도 회사 풀로 돌릴지 묻습니다(남은 배정 자금은 종료하면 저절로 풀로 돌아감).
            var gear = data.GearAllocations.Where(a => a.ProjectId == target.Id).ToList();
            var contractors = data.ContractorAssignments.Where(a => a.ProjectId == target.Id).ToList();
            if (gear.Count + contractors.Count > 0 && Dialogs.Confirm(
                    L.F("'{0}'에 배정한 장비·좌석 {1}개와 외주 인력 {2}곳을 회사 풀로 돌릴까요?\n(발주 기록은 그대로 남습니다)", target.Name, gear.Sum(a => a.Quantity), contractors.Count),
                    L.T("프로젝트 종료")))
            {
                data.GearAllocations.RemoveAll(a => a.ProjectId == target.Id);
                data.ContractorAssignments.RemoveAll(a => a.ProjectId == target.Id);
            }
        }

        if (!CommitChange(isNew ? L.F("프로젝트 추가: {0}", target.Name) : L.F("프로젝트 수정: {0}", target.Name)))
        {
            return;
        }

        _detailId = target.Id;
        _creatingNew = false;
        Refresh();
        Editor.Load(target, today);
        Fee.UseEngine(target.Engine);
        IsEditorOpen = false;
    }

    private void DeleteProject()
    {
        var data = Session.Data;
        var target = data.FindProject(Editor.EditingId);
        if (target is null)
        {
            return;
        }

        var links = DataLinks.CountProjectLinks(data, target.Id);
        var detail = links.IsEmpty
            ? ""
            : L.F("\n\n투입 기록 {0}건은 지워지고, 외주 발주·매출·비용·할 일 {1}건은 '공통(프로젝트 없음)'으로 옮겨집니다.", links.Assignments, links.Moved) +
              (links.Released > 0
                  ? L.F("\n자금 배정 {0}건, 외주 배정 {1}건, 장비·좌석 배정 {2}건은 지워지고 회사 풀로 돌아갑니다.", links.Capital, links.Contractors, links.Gear)
                  : "") +
              L.T("\n끝난 프로젝트라면 지우지 말고 단계를 '종료'로 바꾸는 편이 기록이 남아 좋습니다.");
        if (!Dialogs.Confirm(L.F("'{0}' 프로젝트를 삭제할까요?{1}", target.Name, detail), L.T("프로젝트 삭제"), defaultNo: true))
        {
            return;
        }

        DataLinks.RemoveProject(data, target);
        if (!CommitChange(L.F("프로젝트 삭제: {0}", target.Name)))
        {
            return;
        }

        _detailId = null;
        _creatingNew = false;
        Editor.Load(null, Session.Today);
        IsEditorOpen = true;
        Refresh();
    }

    private void LinkRevenue()
    {
        var data = Session.Data;
        var project = data.FindProject(_detailId);
        if (project is null || _selectedUnlinkedSource is not { } source)
        {
            return;
        }

        var records = data.Revenues
            .Where(r => r.ProjectId is null && (source.Value == FilterAll || r.Source == source.Value))
            .ToList();
        if (records.Count == 0)
        {
            return;
        }

        foreach (var r in records)
        {
            r.ProjectId = project.Id;
        }

        if (!CommitChange(L.F("매출 {0}건을 '{1}'에 연결", records.Count, project.Name)))
        {
            return;
        }

        Refresh();
    }

    // ── 인력 투입 ──────────────────────────────────────────────────

    private void BuildPeople()
    {
        var data = Session.Data;
        var today = Session.Today;
        var shades = Shades();
        var loads = ProjectCosts.PeopleLoad(data, today);
        _suppress = true;
        try
        {
            People.Clear();
            foreach (var load in loads)
            {
                var denominator = Math.Max(100, load.TotalPercent);
                var segments = load.Shares
                    .Where(s => s.Percent > 0)
                    .Select(s => new LoadSegment(
                        data.FindProject(s.ProjectId)?.Name ?? "",
                        s.Percent,
                        (double)s.Percent / denominator,
                        shades.TryGetValue(s.ProjectId, out var shade) ? shade : 0))
                    .ToList();
                People.Add(new PersonLoadRow(load, data.FindTeam(load.Employee.TeamId)?.Name ?? "", segments));
            }

            SelectedPerson = _personId is { } id ? People.FirstOrDefault(p => p.Employee.Id == id) : null;
        }
        finally
        {
            _suppress = false;
        }

        var current = ProjectCosts.CurrentMonth(data, today);
        var parts = Pickers.OrderedProjects(data)
            .Where(p => !p.IsClosed)
            .Select(p => (p.Name, Fte: current.Single(c => c.ProjectId == p.Id).Fte))
            .Where(x => x.Fte > 0)
            .Select(x => $"{x.Name} {Fmt.Fte(x.Fte)}")
            .ToList();
        var common = current.Single(c => c.ProjectId is null).Fte;
        if (common > 0)
        {
            parts.Add(L.F("공통 {0}", Fmt.Fte(common)));
        }

        FteSummary = loads.Count == 0
            ? L.T("재직 중인 직원이 없습니다. [인력]에서 직원을 먼저 넣으세요.")
            : L.F("오늘 재직 {0}명 → ", loads.Count) + (parts.Count == 0 ? L.T("아직 프로젝트에 넣은 사람이 없습니다") : string.Join(" · ", parts));

        BuildPersonAssignments();
        if (_personId is not null && AssignmentEditor.ProjectOptions.Count == 0)
        {
            NewAssignment();
        }

        OnPropertiesChanged(nameof(HasPeople), nameof(FteSummary), nameof(HasSelectedPerson), nameof(SelectedPersonTitle));
    }

    private void BuildPersonAssignments()
    {
        var data = Session.Data;
        var today = Session.Today;
        var keep = _selectedAssignment?.Model.Id;
        _suppress = true;
        try
        {
            PersonAssignments.Clear();
            if (_personId is { } id)
            {
                foreach (var a in data.Assignments
                             .Where(a => a.EmployeeId == id)
                             .OrderByDescending(a => a.IsActiveOn(today))
                             .ThenByDescending(a => a.StartDate ?? DateOnly.MinValue))
                {
                    PersonAssignments.Add(new AssignmentRow(a, Pickers.ProjectName(data, a.ProjectId), today));
                }
            }

            SelectedAssignment = keep is { } k ? PersonAssignments.FirstOrDefault(r => r.Model.Id == k) : null;
        }
        finally
        {
            _suppress = false;
        }

        OnPropertiesChanged(nameof(HasSelectedPerson), nameof(SelectedPersonTitle));
    }

    private void NewAssignment()
    {
        var data = Session.Data;
        var today = Session.Today;
        _suppress = true;
        SelectedAssignment = null;
        _suppress = false;

        var employee = data.FindEmployee(_personId);
        var load = employee is null ? null : ProjectCosts.LoadOn(data, employee, today);
        var taken = load?.Shares.Select(s => s.ProjectId).ToHashSet() ?? new HashSet<Guid>();
        var suggested = Pickers.OrderedProjects(data).FirstOrDefault(p => !p.IsClosed && !taken.Contains(p.Id))?.Id;
        AssignmentEditor.SetProjects(data, suggested);
        AssignmentEditor.Load(null, suggested, load is { FreePercent: > 0 } l ? l.FreePercent : 100, today);
        RaisePersonCommands();
    }

    private void SaveAssignment()
    {
        var data = Session.Data;
        var today = Session.Today;
        var employee = data.FindEmployee(_personId);
        if (employee is null || !AssignmentEditor.TryRead(out var projectId, out var percent, out var start, out var end))
        {
            return;
        }

        if (data.FindProject(projectId) is null)
        {
            AssignmentEditor.SetProjects(data, null);
            AssignmentEditor.Error = L.T("고른 프로젝트가 지워졌습니다. 프로젝트를 다시 고르세요.");
            return;
        }

        var existing = data.Assignments.FirstOrDefault(a => a.Id == AssignmentEditor.EditingId);

        // 같은 사람을 같은 프로젝트에 기간이 겹치게 두 번 넣지 않습니다(목록에서 그 줄을 고쳐 쓰도록).
        var overlap = data.Assignments.Any(a =>
            a.EmployeeId == employee.Id && a.ProjectId == projectId && a.Id != existing?.Id && Overlaps(a.StartDate, a.EndDate, start, end));
        if (overlap)
        {
            AssignmentEditor.Error = L.T("이미 같은 기간에 넣은 프로젝트입니다. 아래 목록에서 그 줄을 골라 비율을 바꾸세요.");
            return;
        }

        string message;
        if (existing is null)
        {
            data.Assignments.Add(new Assignment { EmployeeId = employee.Id, ProjectId = projectId, Percent = percent, StartDate = start, EndDate = end });
            message = L.F("투입 추가: {0} → {1} {2}%", employee.Name, Pickers.ProjectName(data, projectId), percent);
        }
        else
        {
            var startedBefore = existing.StartDate is null || existing.StartDate < today;
            var onlyPercentChanged = existing.ProjectId == projectId && existing.StartDate == start && existing.EndDate == end && existing.Percent != percent;
            if (onlyPercentChanged && startedBefore && existing.IsActiveOn(today) && Dialogs.Confirm(
                    L.F("투입률을 오늘부터 바뀐 것으로 기록할까요?\n\n[예] 어제까지는 {0}%, 오늘부터 {1}% — 지난 비용이 그대로 남습니다\n[아니요] 처음부터 {2}%였던 것으로 고칩니다", existing.Percent, percent, percent),
                    L.T("투입률 변경")))
            {
                data.Assignments.Add(new Assignment { EmployeeId = employee.Id, ProjectId = projectId, Percent = percent, StartDate = today, EndDate = existing.EndDate });
                existing.EndDate = today.AddDays(-1);
                message = L.F("투입률 변경: {0} {1} {2}% → {3}% (오늘부터)", employee.Name, Pickers.ProjectName(data, projectId), existing.Percent, percent);
            }
            else
            {
                existing.ProjectId = projectId;
                existing.Percent = percent;
                existing.StartDate = start;
                existing.EndDate = end;
                message = L.F("투입 수정: {0} → {1} {2}%", employee.Name, Pickers.ProjectName(data, projectId), percent);
            }
        }

        if (!CommitChange(message))
        {
            return;
        }

        Refresh();
        NewAssignment();
    }

    private void EndAssignment()
    {
        var target = _selectedAssignment?.Model;
        var today = Session.Today;
        if (target is null || !target.IsActiveOn(today))
        {
            return;
        }

        target.EndDate = today;
        if (!CommitChange(L.F("투입 끝냄: {0} (오늘까지)", Pickers.ProjectName(Session.Data, target.ProjectId))))
        {
            return;
        }

        Refresh();
        NewAssignment();
    }

    private void DeleteAssignment()
    {
        var target = _selectedAssignment?.Model;
        if (target is null || !Dialogs.Confirm(
                L.T("이 투입 기록을 지울까요?\n지난 비용 계산에서도 빠집니다. 일을 그만둔 것이라면 지우지 말고 [오늘로 끝내기]를 누르세요."),
                L.T("투입 기록 삭제"),
                defaultNo: true))
        {
            return;
        }

        Session.Data.Assignments.Remove(target);
        if (!CommitChange(L.T("투입 기록 삭제")))
        {
            return;
        }

        Refresh();
        NewAssignment();
    }

    private static bool Overlaps(DateOnly? aStart, DateOnly? aEnd, DateOnly? bStart, DateOnly? bEnd) =>
        (aStart ?? DateOnly.MinValue) <= (bEnd ?? DateOnly.MaxValue) && (bStart ?? DateOnly.MinValue) <= (aEnd ?? DateOnly.MaxValue);

    private void RaisePersonCommands()
    {
        NewAssignmentCommand.RaiseCanExecuteChanged();
        SaveAssignmentCommand.RaiseCanExecuteChanged();
        EndAssignmentCommand.RaiseCanExecuteChanged();
        DeleteAssignmentCommand.RaiseCanExecuteChanged();
    }

    // ── 비용 기록 ──────────────────────────────────────────────────

    private void BuildCostFilter()
    {
        var data = Session.Data;
        var keep = _costFilter?.Value ?? FilterAll;
        var options = new List<Option<string>>
        {
            new(FilterAll, L.T("전체")),
            new(FilterCommon, Pickers.CommonProject),
        };
        options.AddRange(Pickers.OrderedProjects(data).Select(p => new Option<string>(p.Id.ToString(), p.IsClosed ? L.F("{0} (종료)", p.Name) : p.Name)));
        _suppress = true;
        try
        {
            CostFilter = Pickers.Replace(CostFilterOptions, options, keep);
        }
        finally
        {
            _suppress = false;
        }
    }

    private Guid? FilterProjectId => _costFilter?.Value is { Length: > 1 } v && Guid.TryParse(v, out var id) ? id : null;

    private void BuildCosts()
    {
        var data = Session.Data;
        var today = Session.Today;
        var filter = _costFilter?.Value ?? FilterAll;
        bool Matches(Guid? projectId) => filter == FilterAll || (filter == FilterCommon ? projectId is null : projectId?.ToString() == filter);

        var rows = data.Spendings.Where(x => Matches(x.ProjectId)).Select(x => new CostRecordRow(x, Pickers.ProjectName(data, x.ProjectId)))
            .Concat(data.Expenses.Where(x => Matches(x.ProjectId)).Select(x => new CostRecordRow(x, Pickers.ProjectName(data, x.ProjectId), today)))
            .OrderBy(r => r.SortKey.Group)
            .ThenBy(r => r.SortKey.Date)
            .ThenBy(r => r.SortKey.Amount)
            .ToList();

        _suppress = true;
        try
        {
            CostRows.Clear();
            foreach (var row in rows)
            {
                CostRows.Add(row);
            }

            SelectedCost = CostEditor.EditingId is { } id ? CostRows.FirstOrDefault(r => r.Id == id) : null;
        }
        finally
        {
            _suppress = false;
        }

        var oneOff = data.Spendings.Where(x => Matches(x.ProjectId)).ToList();
        var monthly = data.Expenses.Where(x => Matches(x.ProjectId) && x.IsChargedOn(today)).ToList();
        CostSummary = L.F("한 번 낸 돈 {0}건 · 합계 {1}  /  지금 매달 나가는 돈 {2}개 · 월 {3}", oneOff.Count, Fmt.Money(oneOff.Sum(x => x.Amount)), monthly.Count, Fmt.Money(monthly.Sum(x => x.MonthlyAmount)));
        OnPropertyChanged(nameof(CostSummary));
    }

    private void NewCost()
    {
        _suppress = true;
        SelectedCost = null;
        _suppress = false;
        CostEditor.SetProjects(Session.Data, FilterProjectId);
        CostEditor.LoadNew(FilterProjectId, Session.Today);
        DeleteCostCommand.RaiseCanExecuteChanged();
    }

    private void SaveCost()
    {
        var data = Session.Data;
        var today = Session.Today;
        if (!CostEditor.TryRead(out var amount, out var date, out var start))
        {
            return;
        }

        var projectId = CostEditor.SelectedProject?.Value;
        if (projectId is not null && data.FindProject(projectId) is null)
        {
            CostEditor.SetProjects(data, null);
            CostEditor.Error = L.T("고른 프로젝트가 지워졌습니다. 프로젝트를 다시 고르세요.");
            return;
        }

        string message;
        Guid savedId;
        if (CostEditor.IsRecurring)
        {
            var existing = data.Expenses.FirstOrDefault(x => x.Id == CostEditor.EditingId);

            // 멈췄던 매달 비용을 다시 켜면 예전 기록은 그대로 두고 오늘부터 새 기록으로(멈춘 동안의 비용이 잡히지 않게).
            var resumed = FinanceViewModel.ResumesAsNew(existing, CostEditor.Active, today);
            var target = resumed || existing is null ? new RecurringExpense() : existing;
            var isNew = !ReferenceEquals(target, existing);
            if (resumed && (start is null || start <= existing!.EndDate))
            {
                start = today;
            }

            var end = FinanceViewModel.RecurringEnd(target, CostEditor.Active, today);
            if (start is { } s && end is { } e && e < s)
            {
                CostEditor.Error = L.F("시작일이 끝난 날({0})보다 늦습니다.", Fmt.Date(e));
                return;
            }

            target.EndDate = end;
            target.Name = CostEditor.Title.Trim();
            target.Category = CostEditor.SelectedCategory.Value;
            target.MonthlyAmount = amount;
            target.ProjectId = projectId;
            target.StartDate = start;
            target.Active = CostEditor.Active;
            target.Note = CostEditor.Note.Trim();
            if (isNew)
            {
                data.Expenses.Add(target);
            }

            savedId = target.Id;
            message = resumed
                ? L.F("매달 나가는 돈 다시 사용: {0} (오늘부터 새 기록, 멈춘 동안은 비용에서 빠짐)", target.Name)
                : isNew ? L.F("매달 나가는 돈 추가: {0}", target.Name) : L.F("매달 나가는 돈 수정: {0}", target.Name);
        }
        else
        {
            var target = data.Spendings.FirstOrDefault(x => x.Id == CostEditor.EditingId);
            var isNew = target is null;
            target ??= new Spending();
            target.Title = CostEditor.Title.Trim();
            target.Category = CostEditor.SelectedCategory.Value;
            target.Amount = amount;
            target.Date = date;
            target.ProjectId = projectId;
            target.Note = CostEditor.Note.Trim();
            if (isNew)
            {
                data.Spendings.Add(target);
            }

            savedId = target.Id;
            message = isNew ? L.F("비용 기록: {0} {1}", target.Title, Fmt.Money(amount)) : L.F("비용 수정: {0}", target.Title);
        }

        if (!CommitChange(message))
        {
            return;
        }

        Refresh();
        if (data.Spendings.FirstOrDefault(x => x.Id == savedId) is { } spending)
        {
            CostEditor.SetProjects(data, spending.ProjectId);
            CostEditor.Load(spending);
        }
        else if (data.Expenses.FirstOrDefault(x => x.Id == savedId) is { } expense)
        {
            CostEditor.SetProjects(data, expense.ProjectId);
            CostEditor.Load(expense);
        }

        BuildCosts();
        DeleteCostCommand.RaiseCanExecuteChanged();
    }

    private void DeleteCost()
    {
        var data = Session.Data;
        var id = CostEditor.EditingId;
        var spending = data.Spendings.FirstOrDefault(x => x.Id == id);
        var expense = data.Expenses.FirstOrDefault(x => x.Id == id);
        var name = spending?.Title ?? expense?.Name;
        if (name is null)
        {
            return;
        }

        var question = expense is not null
            ? L.F("'{0}'을(를) 지울까요?\n지난 달의 비용 계산에서도 빠집니다. 이제 안 내는 돈이면 지우지 말고 '사용 중'을 끄세요.", name)
            : L.F("'{0}' 기록을 지울까요?", name);
        if (!Dialogs.Confirm(question, L.T("비용 삭제"), defaultNo: expense is not null))
        {
            return;
        }

        if (spending is not null)
        {
            data.Spendings.Remove(spending);
        }

        if (expense is not null)
        {
            data.Expenses.Remove(expense);
        }

        if (!CommitChange(L.F("비용 삭제: {0}", name)))
        {
            return;
        }

        CostEditor.SetProjects(data, FilterProjectId);
        CostEditor.LoadNew(FilterProjectId, Session.Today);
        Refresh();
    }
}
