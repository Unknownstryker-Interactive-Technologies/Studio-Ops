using System.Collections.ObjectModel;
using StudioOps.Core.Models;
using StudioOps.Core.Services;
using StudioOps.ViewModels.Infrastructure;

namespace StudioOps.ViewModels;

/// <summary>
/// 조직·할 일 화면: 조직도(대표 → 팀 → 팀장 → 팀원, 각자 지금 하는 일과 마감)와 할 일 목록.
/// </summary>
public sealed class OrgViewModel : PageViewModel
{
    public const int TabChart = 0;
    public const int TabTasks = 1;

    public const string PeopleAll = "*";
    public const string PeopleNone = "none";
    public const string StatusOpen = "open";
    public const string StatusOverdue = "overdue";
    public const string StatusWeek = "week";
    public const string StatusDone = "done";
    public const string StatusAll = "all";

    private const string ProjectAll = "*";
    private const string ProjectCommon = "";

    private int _selectedTab;
    private bool _suppress;
    private Option<string>? _peopleFilter;
    private Option<string>? _projectFilter;
    private Option<string> _statusFilter;
    private TaskRow? _selectedTask;

    public OrgViewModel(StudioSession session) : base(session)
    {
        StatusFilterOptions = new List<Option<string>>
        {
            new(StatusOpen, L.T("열린 일 (완료 전)")),
            new(StatusOverdue, L.T("마감 지남")),
            new(StatusWeek, L.T("7일 안에 마감")),
            new(StatusDone, L.T("완료")),
            new(StatusAll, L.T("전체")),
        };
        _statusFilter = StatusFilterOptions[0];

        NewTeamCommand = new RelayCommand(NewTeam);
        SaveTeamCommand = new RelayCommand(SaveTeam);
        DeleteTeamCommand = new RelayCommand(DeleteTeam, () => !TeamEditor.IsNew);
        EditTeamCommand = new RelayCommand<TeamNode>(node =>
        {
            if (node?.Model is { } team)
            {
                TeamEditor.Load(Session.Data, team, Session.Today);
                DeleteTeamCommand.RaiseCanExecuteChanged();
                BuildChart();
            }
        });
        ShowPersonTasksCommand = new RelayCommand<MemberNode>(node =>
        {
            if (node is not null)
            {
                ShowTasksFor($"person:{node.Model.Id}", node.Model.Id);
            }
        });
        ShowTeamTasksCommand = new RelayCommand<TeamNode>(node =>
        {
            if (node?.Model is { } team)
            {
                ShowTasksFor($"team:{team.Id}", null);
            }
        });
        ShowUnassignedTasksCommand = new RelayCommand(() => ShowTasksFor(PeopleNone, null));

        NewTaskCommand = new RelayCommand(NewTask);
        SaveTaskCommand = new RelayCommand(SaveTask);
        DeleteTaskCommand = new RelayCommand(DeleteTask, () => !TaskEditor.IsNew);
        StartTaskCommand = new RelayCommand(() => ChangeStatus(WorkStatus.InProgress), () => _selectedTask is { Status: WorkStatus.Todo or WorkStatus.OnHold });
        CompleteTaskCommand = new RelayCommand(() => ChangeStatus(WorkStatus.Done), () => _selectedTask is { IsDone: false });
        ReopenTaskCommand = new RelayCommand(() => ChangeStatus(WorkStatus.Todo), () => _selectedTask is { IsDone: true });

        TeamEditor.Load(session.Data, null, session.Today);
        TaskEditor.SetLists(session.Data, session.Today, null, null);
        TaskEditor.LoadNew(null, null);
    }

    public override string Title => L.T("조직·할 일");

    public override string Subtitle => L.T("팀장 아래 팀원이 지금 무슨 일을 하고, 할 일 마감이 언제인지");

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

    public override void ShowSection(string section) =>
        SelectedTab = section == "tasks" ? TabTasks : TabChart;

    // ── 조직도 ─────────────────────────────────────────────────────

    public string CompanyTitle { get; private set; } = "";

    public string CompanyDetail { get; private set; } = "";

    public ObservableCollection<TeamNode> Teams { get; } = new();

    public bool HasPeople { get; private set; }

    public bool HasTeams => Session.Data.Teams.Count > 0;

    public string ChartHint => Session.Data.Teams.Count == 0
        ? L.T("아직 팀이 없습니다. 오른쪽에서 팀 이름과 팀장·팀원을 정하고 [저장]을 누르세요. 팀 없이 일하는 사람은 '팀 미배정'에 모입니다.")
        : L.T("사람 카드를 누르면 그 사람의 할 일 목록으로 갑니다. 팀 이름 옆 [편집]으로 팀장·팀원을 바꿉니다.");

    public string UnassignedTaskText { get; private set; } = "";

    public bool HasUnassignedTasks { get; private set; }

    public TeamEditor TeamEditor { get; } = new();

    public RelayCommand NewTeamCommand { get; }

    public RelayCommand SaveTeamCommand { get; }

    public RelayCommand DeleteTeamCommand { get; }

    public RelayCommand<TeamNode> EditTeamCommand { get; }

    public RelayCommand<MemberNode> ShowPersonTasksCommand { get; }

    public RelayCommand<TeamNode> ShowTeamTasksCommand { get; }

    public RelayCommand ShowUnassignedTasksCommand { get; }

    // ── 할 일 ──────────────────────────────────────────────────────

    public ObservableCollection<Option<string>> PeopleFilterOptions { get; } = new();

    public Option<string>? PeopleFilter
    {
        get => _peopleFilter;
        set
        {
            if (value is not null && SetProperty(ref _peopleFilter, value) && !_suppress)
            {
                BuildTasks();
            }
        }
    }

    public ObservableCollection<Option<string>> ProjectFilterOptions { get; } = new();

    public Option<string>? ProjectFilter
    {
        get => _projectFilter;
        set
        {
            if (value is not null && SetProperty(ref _projectFilter, value) && !_suppress)
            {
                BuildTasks();
            }
        }
    }

    public IReadOnlyList<Option<string>> StatusFilterOptions { get; }

    public Option<string> StatusFilter
    {
        get => _statusFilter;
        set
        {
            if (value is not null && SetProperty(ref _statusFilter, value) && !_suppress)
            {
                BuildTasks();
            }
        }
    }

    public ObservableCollection<TaskRow> TaskRows { get; } = new();

    public string TaskSummary { get; private set; } = "";

    public string TasksEmptyText => Session.Data.Tasks.Count == 0
        ? L.T("아직 할 일이 없습니다.\n오른쪽 칸에 할 일·담당·마감일을 넣고 [저장]을 누르세요.")
        : L.T("이 조건에 맞는 할 일이 없습니다. 위의 거르기 칸을 '전체'로 바꿔 보세요.");

    public TaskRow? SelectedTask
    {
        get => _selectedTask;
        set
        {
            if (!SetProperty(ref _selectedTask, value))
            {
                return;
            }

            if (!_suppress && value is not null)
            {
                TaskEditor.SetLists(Session.Data, Session.Today, value.Model.AssigneeId, value.Model.ProjectId);
                TaskEditor.Load(value.Model);
            }

            RaiseTaskCommands();
        }
    }

    public TaskEditor TaskEditor { get; } = new();

    public RelayCommand NewTaskCommand { get; }

    public RelayCommand SaveTaskCommand { get; }

    public RelayCommand DeleteTaskCommand { get; }

    public RelayCommand StartTaskCommand { get; }

    public RelayCommand CompleteTaskCommand { get; }

    public RelayCommand ReopenTaskCommand { get; }

    // ── 새로 그리기 ────────────────────────────────────────────────

    public override void Refresh()
    {
        var data = Session.Data;
        var today = Session.Today;
        if (TeamEditor.EditingId is { } teamId && data.FindTeam(teamId) is null)
        {
            TeamEditor.Load(data, null, today);
        }
        else
        {
            // 직원·팀이 바뀌었을 수 있으니 후보 목록을 다시 채웁니다(입력 중인 이름·메모는 유지).
            var name = TeamEditor.Name;
            var note = TeamEditor.Note;
            var lead = TeamEditor.SelectedLead?.Value;
            var checkedIds = TeamEditor.Members.Where(m => m.IsChecked).Select(m => m.Id).ToHashSet();
            var wasNew = TeamEditor.IsNew;
            TeamEditor.Load(data, data.FindTeam(TeamEditor.EditingId), today);
            if (wasNew)
            {
                TeamEditor.Name = name;
                TeamEditor.Note = note;
                foreach (var m in TeamEditor.Members)
                {
                    m.IsChecked = checkedIds.Contains(m.Id);
                }

                if (TeamEditor.LeadOptions.FirstOrDefault(o => o.Value == lead) is { } leadOption)
                {
                    TeamEditor.SelectedLead = leadOption;
                }
            }
        }

        if (TaskEditor.EditingId is { } taskId && data.Tasks.All(t => t.Id != taskId))
        {
            TaskEditor.SetLists(data, today, null, null);
            TaskEditor.LoadNew(null, null);
        }
        else if (TaskEditor.IsNew)
        {
            var assignee = TaskEditor.SelectedAssignee?.Value;
            var project = TaskEditor.SelectedProject?.Value;
            TaskEditor.SetLists(data, today, assignee, project);
        }
        else
        {
            TaskEditor.SetLists(data, today, TaskEditor.SelectedAssignee?.Value, TaskEditor.SelectedProject?.Value);
        }

        BuildChart();
        BuildFilters();
        BuildTasks();
        DeleteTeamCommand.RaiseCanExecuteChanged();
        OnPropertiesChanged(nameof(HasTeams), nameof(ChartHint));
    }

    public override void OnDataReplaced()
    {
        TeamEditor.Load(Session.Data, null, Session.Today);
        TaskEditor.SetLists(Session.Data, Session.Today, null, null);
        TaskEditor.LoadNew(null, null);
        _peopleFilter = null;
        _projectFilter = null;
        Refresh();
    }

    // ── 조직도 ─────────────────────────────────────────────────────

    private void BuildChart()
    {
        var data = Session.Data;
        var today = Session.Today;
        var settings = data.Settings;

        // 조직도에는 재직 중인 사람과 입사 예정인 사람을 보입니다.
        var people = data.Employees
            .Where(e => e.EndDate is null || e.EndDate >= today)
            .OrderBy(e => e.StartDate)
            .ThenBy(e => e.Name, StringComparer.CurrentCulture)
            .ToList();
        var openByPerson = data.Tasks
            .Where(t => t.IsOpen && t.AssigneeId is not null)
            .GroupBy(t => t.AssigneeId!.Value)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<WorkTask>)DueFormat.OrderOpen(g).ToList());
        var loads = people.ToDictionary(e => e.Id, e => ProjectCosts.LoadOn(data, e, today));

        MemberNode Node(Employee e, bool isLead) => new(
            e,
            isLead,
            loads[e.Id],
            openByPerson.TryGetValue(e.Id, out var tasks) ? tasks : Array.Empty<WorkTask>(),
            data,
            today);

        string Summary(IReadOnlyCollection<Employee> members)
        {
            var working = members.Where(m => m.IsEmployedOn(today)).ToList();
            var cost = working.Sum(m => FinanceAnalyzer.EmployeeMonthlyCost(m.MonthlySalary, settings));
            var upcoming = members.Count - working.Count;
            var text = L.F("{0}명", working.Count);
            if (upcoming > 0)
            {
                text += L.F(" (+입사 예정 {0})", upcoming);
            }

            return cost > 0 ? L.F("{0} · 월 인건비 {1}", text, Fmt.Man(cost)) : text;
        }

        string Projects(IEnumerable<Employee> members)
        {
            var fte = new Dictionary<Guid, decimal>();
            var common = 0m;
            foreach (var m in members.Where(m => m.IsEmployedOn(today)))
            {
                var load = loads[m.Id];
                foreach (var share in load.Shares)
                {
                    fte[share.ProjectId] = fte.GetValueOrDefault(share.ProjectId) + share.Share;
                }

                common += load.UnallocatedShare;
            }

            var parts = Pickers.OrderedProjects(data)
                .Where(p => fte.GetValueOrDefault(p.Id) > 0)
                .Select(p => $"{p.Name} {Fmt.Fte(fte[p.Id])}")
                .ToList();
            if (common > 0 && parts.Count > 0)
            {
                parts.Add(L.F("공통 {0}", Fmt.Fte(common)));
            }

            return parts.Count == 0 ? L.T("프로젝트 투입 없음") : string.Join(" · ", parts);
        }

        var nodes = new List<TeamNode>();
        foreach (var team in data.Teams.OrderBy(t => t.Name, StringComparer.CurrentCulture))
        {
            var members = people.Where(e => e.TeamId == team.Id).ToList();
            var lead = members.FirstOrDefault(e => e.Id == team.LeadId);
            var others = members.Where(e => e != lead).Select(e => Node(e, false)).ToList();
            nodes.Add(new TeamNode(team, lead is null ? null : Node(lead, true), others, Summary(members), Projects(members))
            {
                IsSelected = TeamEditor.EditingId == team.Id,
            });
        }

        var loose = people.Where(e => data.FindTeam(e.TeamId) is null).ToList();
        if (loose.Count > 0)
        {
            nodes.Add(new TeamNode(null, null, loose.Select(e => Node(e, false)).ToList(), Summary(loose), Projects(loose)));
        }

        if (nodes.Count > 0)
        {
            nodes[0].IsFirst = true;
            nodes[^1].IsLast = true;
        }

        Teams.Clear();
        foreach (var node in nodes)
        {
            Teams.Add(node);
        }

        var working = people.Where(e => e.IsEmployedOn(today)).ToList();
        var open = data.Tasks.Where(t => t.IsOpen).ToList();
        var overdue = open.Count(t => t.IsOverdue(today));
        CompanyTitle = string.IsNullOrWhiteSpace(settings.CompanyName) ? L.T("우리 스튜디오") : settings.CompanyName;
        CompanyDetail = L.F("대표 · 재직 {0}명 · 팀 {1}개 · 열린 할 일 {2}건", working.Count, data.Teams.Count, open.Count) +
                        (overdue > 0 ? L.F(" (마감 지남 {0}건)", overdue) : "");
        var unassigned = open.Count(t => HasNoOwner(t, data, today));
        HasUnassignedTasks = unassigned > 0;
        UnassignedTaskText = L.F("맡은 사람이 없는 열린 할 일 {0}건 (담당 미정·퇴사자)", unassigned);
        HasPeople = people.Count > 0;
        OnPropertiesChanged(nameof(CompanyTitle), nameof(CompanyDetail), nameof(HasUnassignedTasks), nameof(UnassignedTaskText), nameof(HasPeople));
    }

    private void NewTeam()
    {
        TeamEditor.Load(Session.Data, null, Session.Today);
        DeleteTeamCommand.RaiseCanExecuteChanged();
        BuildChart();
    }

    private void SaveTeam()
    {
        var data = Session.Data;
        var today = Session.Today;
        if (!TeamEditor.TryRead(data, out var name, out var leadId, out var memberIds))
        {
            return;
        }

        var team = data.FindTeam(TeamEditor.EditingId);
        var isNew = team is null;
        team ??= new Team();
        team.Name = name;
        team.Note = TeamEditor.Note.Trim();
        if (isNew)
        {
            data.Teams.Add(team);
        }

        DataLinks.SetTeamMembers(data, team, leadId, memberIds);
        if (!CommitChange(isNew ? L.F("팀 추가: {0}", team.Name) : L.F("팀 수정: {0}", team.Name)))
        {
            return;
        }

        TeamEditor.Load(data, team, today);
        DeleteTeamCommand.RaiseCanExecuteChanged();
        Refresh();
    }

    private void DeleteTeam()
    {
        var data = Session.Data;
        var team = data.FindTeam(TeamEditor.EditingId);
        if (team is null)
        {
            return;
        }

        var count = data.Employees.Count(e => e.TeamId == team.Id);
        var detail = count > 0 ? L.F("\n팀원 {0}명은 '팀 미배정'이 됩니다(직원 기록과 할 일은 그대로).", count) : "";
        if (!Dialogs.Confirm(L.F("'{0}' 팀을 지울까요?{1}", team.Name, detail), L.T("팀 삭제"), defaultNo: true))
        {
            return;
        }

        DataLinks.RemoveTeam(data, team);
        if (!CommitChange(L.F("팀 삭제: {0}", team.Name)))
        {
            return;
        }

        TeamEditor.Load(data, null, Session.Today);
        DeleteTeamCommand.RaiseCanExecuteChanged();
        Refresh();
    }

    // ── 할 일 ──────────────────────────────────────────────────────

    private void BuildFilters()
    {
        var data = Session.Data;
        var today = Session.Today;
        var people = new List<Option<string>> { new(PeopleAll, L.T("모든 사람")) };
        people.AddRange(data.Teams
            .OrderBy(t => t.Name, StringComparer.CurrentCulture)
            .Select(t => new Option<string>($"team:{t.Id}", L.F("팀: {0}", t.Name))));
        people.AddRange(Pickers.Employees(data, today, "")
            .Where(o => o.Value is not null)
            .Select(o => new Option<string>($"person:{o.Value}", o.Label)));

        // 퇴사한 사람에게 남은 열린 할 일도 고를 수 있게.
        foreach (var e in data.Employees.Where(e => e.EndDate is { } end && end < today && data.Tasks.Any(t => t.AssigneeId == e.Id && t.IsOpen)))
        {
            people.Add(new Option<string>($"person:{e.Id}", L.F("{0} (퇴사)", e.Name)));
        }

        people.Add(new Option<string>(PeopleNone, L.T("맡은 사람 없음 (담당 미정·퇴사자)")));

        var projects = new List<Option<string>>
        {
            new(ProjectAll, L.T("모든 프로젝트")),
            new(ProjectCommon, Pickers.CommonProject),
        };
        projects.AddRange(Pickers.OrderedProjects(data).Select(p => new Option<string>(p.Id.ToString(), p.IsClosed ? L.F("{0} (종료)", p.Name) : p.Name)));

        _suppress = true;
        try
        {
            PeopleFilter = Pickers.Replace(PeopleFilterOptions, people, _peopleFilter?.Value ?? PeopleAll);
            ProjectFilter = Pickers.Replace(ProjectFilterOptions, projects, _projectFilter?.Value ?? ProjectAll);
        }
        finally
        {
            _suppress = false;
        }
    }

    private bool MatchesPeople(WorkTask task, StudioData data)
    {
        var filter = _peopleFilter?.Value ?? PeopleAll;
        if (filter == PeopleAll)
        {
            return true;
        }

        if (filter == PeopleNone)
        {
            return HasNoOwner(task, data, Session.Today);
        }

        if (filter.StartsWith("team:", StringComparison.Ordinal) && Guid.TryParse(filter[5..], out var teamId))
        {
            return data.FindEmployee(task.AssigneeId)?.TeamId == teamId;
        }

        return filter.StartsWith("person:", StringComparison.Ordinal)
               && Guid.TryParse(filter[7..], out var personId)
               && task.AssigneeId == personId;
    }

    /// <summary>맡은 사람이 없는 일: 담당 미정이거나 담당자가 퇴사(또는 삭제)했습니다.</summary>
    private static bool HasNoOwner(WorkTask task, StudioData data, DateOnly today) =>
        data.FindEmployee(task.AssigneeId) is not { } owner || (owner.EndDate is { } end && end < today);

    private bool MatchesProject(WorkTask task)
    {
        var filter = _projectFilter?.Value ?? ProjectAll;
        return filter == ProjectAll || (filter == ProjectCommon ? task.ProjectId is null : task.ProjectId?.ToString() == filter);
    }

    private bool MatchesStatus(WorkTask task, DateOnly today) => _statusFilter.Value switch
    {
        StatusOpen => task.IsOpen,
        StatusOverdue => task.IsOverdue(today),
        StatusWeek => task.IsOpen && task.DueDate is { } due && due >= today && due.DayNumber - today.DayNumber <= 7,
        StatusDone => !task.IsOpen,
        _ => true,
    };

    private void BuildTasks()
    {
        var data = Session.Data;
        var today = Session.Today;
        var keep = TaskEditor.EditingId;
        var rows = data.Tasks
            .Where(t => (MatchesPeople(t, data) && MatchesProject(t) && MatchesStatus(t, today)) || t.Id == keep)
            .Select(t => new TaskRow(t, data, today))
            .OrderBy(r => r.SortKey.Open)
            .ThenBy(r => r.SortKey.Due)
            .ThenBy(r => r.SortKey.Progress)
            .ThenBy(r => r.Title, StringComparer.CurrentCulture)
            .ToList();

        _suppress = true;
        try
        {
            TaskRows.Clear();
            foreach (var row in rows)
            {
                TaskRows.Add(row);
            }

            SelectedTask = keep is { } id ? TaskRows.FirstOrDefault(r => r.Model.Id == id) : null;
        }
        finally
        {
            _suppress = false;
        }

        var scope = data.Tasks.Where(t => MatchesPeople(t, data) && MatchesProject(t)).ToList();
        var open = scope.Count(t => t.IsOpen);
        var progress = scope.Count(t => t.Status == WorkStatus.InProgress);
        var overdue = scope.Count(t => t.IsOverdue(today));
        var soon = scope.Count(t => t.IsOpen && t.DueDate is { } due && due >= today && due.DayNumber - today.DayNumber <= AlertGenerator.SoonTaskDays);
        TaskSummary = L.F("열린 할 일 {0}건 · 진행 중 {1}건 · 마감 지남 {2}건 · {3}일 안 마감 {4}건", open, progress, overdue, AlertGenerator.SoonTaskDays, soon);
        OnPropertiesChanged(nameof(TaskSummary), nameof(TasksEmptyText));
        RaiseTaskCommands();
    }

    /// <summary>조직도에서 사람·팀을 눌렀을 때: 할 일 탭으로 가서 그 사람(팀)의 열린 일만 보이고, 새 할 일 칸의 담당을 맞춥니다.</summary>
    private void ShowTasksFor(string peopleFilter, Guid? assignee)
    {
        _suppress = true;
        try
        {
            PeopleFilter = PeopleFilterOptions.FirstOrDefault(o => o.Value == peopleFilter) ?? PeopleFilterOptions.FirstOrDefault();
            ProjectFilter = ProjectFilterOptions.FirstOrDefault();
            StatusFilter = StatusFilterOptions[0];
            SelectedTask = null;
        }
        finally
        {
            _suppress = false;
        }

        TaskEditor.SetLists(Session.Data, Session.Today, assignee, null);
        TaskEditor.LoadNew(assignee, null);
        BuildTasks();
        SelectedTab = TabTasks;
    }

    /// <summary>지금 거르기 칸에서 고른 사람·프로젝트(새 할 일의 기본값).</summary>
    private (Guid? Assignee, Guid? Project) FilterDefaults()
    {
        Guid? assignee = _peopleFilter?.Value is { } p && p.StartsWith("person:", StringComparison.Ordinal) && Guid.TryParse(p[7..], out var id) ? id : null;
        Guid? project = _projectFilter?.Value is { Length: > 1 } v && Guid.TryParse(v, out var pid) ? pid : null;
        return (assignee, project);
    }

    private void NewTask()
    {
        _suppress = true;
        SelectedTask = null;
        _suppress = false;
        var (assignee, project) = FilterDefaults();
        TaskEditor.SetLists(Session.Data, Session.Today, assignee, project);
        TaskEditor.LoadNew(assignee, project);
        RaiseTaskCommands();
    }

    private void SaveTask()
    {
        var data = Session.Data;
        var today = Session.Today;
        var target = data.Tasks.FirstOrDefault(t => t.Id == TaskEditor.EditingId);
        var isNew = target is null;
        target ??= new WorkTask();
        if (!TaskEditor.TryApply(target, today))
        {
            return;
        }

        if (isNew)
        {
            data.Tasks.Add(target);
        }

        if (!CommitChange(isNew ? L.F("할 일 추가: {0}", target.Title) : L.F("할 일 수정: {0}", target.Title)))
        {
            return;
        }

        if (isNew)
        {
            // 이어서 넣기 쉽게: 같은 담당·프로젝트로 빈 칸을 다시 엽니다.
            var assignee = target.AssigneeId;
            var project = target.ProjectId;
            TaskEditor.SetLists(data, today, assignee, project);
            TaskEditor.LoadNew(assignee, project);
        }
        else
        {
            TaskEditor.SetLists(data, today, target.AssigneeId, target.ProjectId);
            TaskEditor.Load(target);
        }

        BuildChart();
        BuildTasks();
    }

    private void DeleteTask()
    {
        var data = Session.Data;
        var target = data.Tasks.FirstOrDefault(t => t.Id == TaskEditor.EditingId);
        if (target is null || !Dialogs.Confirm(L.F("'{0}' 할 일을 지울까요?\n끝난 일이라면 지우지 말고 [완료]를 누르면 기록이 남습니다.", target.Title), L.T("할 일 삭제")))
        {
            return;
        }

        data.Tasks.Remove(target);
        if (!CommitChange(L.F("할 일 삭제: {0}", target.Title)))
        {
            return;
        }

        var (assignee, project) = FilterDefaults();
        TaskEditor.SetLists(data, Session.Today, assignee, project);
        TaskEditor.LoadNew(assignee, project);
        BuildChart();
        BuildTasks();
    }

    private void ChangeStatus(WorkStatus status)
    {
        var task = _selectedTask?.Model;
        if (task is null || task.Status == status)
        {
            return;
        }

        TaskEditor.SetStatus(task, status, Session.Today);
        var message = status switch
        {
            WorkStatus.InProgress => L.F("할 일 시작: {0}", task.Title),
            WorkStatus.Done => L.F("할 일 완료: {0}", task.Title),
            _ => L.F("할 일 다시 열기: {0}", task.Title),
        };
        if (!CommitChange(message))
        {
            return;
        }

        TaskEditor.SetLists(Session.Data, Session.Today, task.AssigneeId, task.ProjectId);
        TaskEditor.Load(task);
        BuildChart();
        BuildTasks();
    }

    private void RaiseTaskCommands()
    {
        DeleteTaskCommand.RaiseCanExecuteChanged();
        StartTaskCommand.RaiseCanExecuteChanged();
        CompleteTaskCommand.RaiseCanExecuteChanged();
        ReopenTaskCommand.RaiseCanExecuteChanged();
    }
}
