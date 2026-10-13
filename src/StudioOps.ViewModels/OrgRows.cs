using System.Collections.ObjectModel;
using System.Globalization;
using StudioOps.Core.Models;
using StudioOps.Core.Services;
using StudioOps.ViewModels.Infrastructure;

namespace StudioOps.ViewModels;

/// <summary>할 일 마감의 급한 정도(글자 색).</summary>
public enum DueState
{
    None,     // 마감 없음
    Later,    // 여유 있음
    Soon,     // 3일 안(오늘 포함)
    Overdue,  // 지남
    Done,     // 끝난 일
}

/// <summary>할 일 마감 표기.</summary>
public static class DueFormat
{
    public static DueState StateOf(WorkTask task, DateOnly today) =>
        !task.IsOpen ? DueState.Done
        : task.DueDate is not { } due ? DueState.None
        : due < today ? DueState.Overdue
        : due.DayNumber - today.DayNumber <= AlertGenerator.SoonTaskDays ? DueState.Soon
        : DueState.Later;

    /// <summary>짧게: "3일 지남", "오늘", "D-3"(일주일 안), 그 밖에는 "10월 24일".</summary>
    public static string Short(DateOnly? due, DateOnly today)
    {
        if (due is not { } d)
        {
            return L.T("마감 없음");
        }

        var diff = d.DayNumber - today.DayNumber;
        return diff switch
        {
            < 0 => L.F("{0}일 지남", -diff),
            0 => L.T("오늘 마감"),
            <= 7 => L.F("D-{0}", diff),
            _ => d.Year == today.Year
                ? d.ToString(L.T("M월 d일"), CultureInfo.InvariantCulture)
                : d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        };
    }

    /// <summary>표에 쓰는 짧은 날짜: 올해면 '10-16', 아니면 '2027-01-05'.</summary>
    public static string Day(DateOnly date, DateOnly today) =>
        date.ToString(date.Year == today.Year ? "MM-dd" : "yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>남은 날: 'D-3', '오늘', '2일 지남'.</summary>
    public static string Relative(DateOnly due, DateOnly today)
    {
        var diff = due.DayNumber - today.DayNumber;
        return diff switch
        {
            < 0 => L.F("{0}일 지남", -diff),
            0 => L.T("오늘"),
            _ => L.F("D-{0}", diff),
        };
    }

    /// <summary>열린 할 일을 보여 줄 순서: 진행 중 → 할 일 → 보류, 같은 상태는 마감이 빠른 순(마감 없는 일은 뒤).</summary>
    public static IOrderedEnumerable<WorkTask> OrderOpen(IEnumerable<WorkTask> tasks) =>
        tasks
            .OrderBy(t => t.Status switch { WorkStatus.InProgress => 0, WorkStatus.Todo => 1, _ => 2 })
            .ThenBy(t => t.DueDate ?? DateOnly.MaxValue)
            .ThenBy(t => t.Title, StringComparer.CurrentCulture);
}

/// <summary>조직도 사람 카드 안의 할 일 한 줄.</summary>
public sealed class MemberTaskLine
{
    public MemberTaskLine(WorkTask task, string projectName, DateOnly today)
    {
        Model = task;
        Title = task.Title;
        StatusLabel = DisplayNames.Of(task.Status);
        IsInProgress = task.Status == WorkStatus.InProgress;
        IsOnHold = task.Status == WorkStatus.OnHold;
        State = DueFormat.StateOf(task, today);
        DueText = DueFormat.Short(task.DueDate, today);
        Tooltip = L.F("{0}\n{1} · {2} · 마감 {3}", task.Title, StatusLabel, projectName, Fmt.Date(task.DueDate));
    }

    public WorkTask Model { get; }
    public string Title { get; }
    public string StatusLabel { get; }
    public bool IsInProgress { get; }
    public bool IsOnHold { get; }
    public DueState State { get; }
    public string DueText { get; }
    public string Tooltip { get; }
}

/// <summary>조직도의 사람 카드(팀장 또는 팀원).</summary>
public sealed class MemberNode
{
    public const int MaxLines = 3;

    public MemberNode(Employee employee, bool isLead, PersonLoad load, IReadOnlyList<WorkTask> openTasks, StudioData data, DateOnly today)
    {
        Model = employee;
        IsLead = isLead;
        Name = employee.Name;
        Initial = string.IsNullOrEmpty(employee.Name) ? "?" : employee.Name[..1];
        IsUpcoming = employee.StartDate > today;
        RoleText = IsUpcoming
            ? L.F("{0} · {1} 입사 예정", (string.IsNullOrWhiteSpace(employee.Role) ? L.T("직원") : employee.Role), Fmt.Date(employee.StartDate))
            : string.IsNullOrWhiteSpace(employee.Role) ? L.T("직원") : employee.Role;

        var parts = load.Shares
            .Where(s => s.Percent > 0)
            .Select(s => $"{Pickers.ProjectName(data, s.ProjectId)} {s.Percent}%")
            .ToList();
        if (load.FreePercent > 0 && parts.Count > 0)
        {
            parts.Add(L.F("공통 {0}%", load.FreePercent));
        }

        ProjectsText = parts.Count == 0 ? L.T("프로젝트 투입 없음") : string.Join(" · ", parts);
        IsOverAllocated = load.IsOver;
        if (load.IsOver)
        {
            ProjectsText += L.F(" (합 {0}%)", load.TotalPercent);
        }

        OpenCount = openTasks.Count;
        OverdueCount = openTasks.Count(t => t.IsOverdue(today));
        InProgressCount = openTasks.Count(t => t.Status == WorkStatus.InProgress);
        Lines = openTasks
            .Take(MaxLines)
            .Select(t => new MemberTaskLine(t, Pickers.ProjectName(data, t.ProjectId), today))
            .ToList();
        var more = openTasks.Count - Lines.Count;
        MoreText = more > 0 ? L.F("+ {0}건 더", more) : "";
        CountText = OpenCount == 0 ? "" : L.F("할 일 {0}", OpenCount);
        OverdueText = OverdueCount == 0 ? "" : L.F("지남 {0}", OverdueCount);
    }

    public Employee Model { get; }
    public bool IsLead { get; }
    public string Name { get; }
    public string Initial { get; }
    public string RoleText { get; }
    public bool IsUpcoming { get; }
    public string ProjectsText { get; }
    public bool IsOverAllocated { get; }
    public int OpenCount { get; }
    public int OverdueCount { get; }
    public int InProgressCount { get; }
    public bool HasOverdue => OverdueCount > 0;
    public bool HasTasks => OpenCount > 0;
    public IReadOnlyList<MemberTaskLine> Lines { get; }
    public string MoreText { get; }
    public bool HasMore => MoreText.Length > 0;
    public string CountText { get; }
    public string OverdueText { get; }

    /// <summary>팀 안의 마지막 팀원인지(연결선을 반만 그림).</summary>
    public bool IsLastMember { get; set; }
}

/// <summary>조직도의 팀 한 칸(팀장 → 팀원).</summary>
public sealed class TeamNode
{
    public TeamNode(Team? model, MemberNode? lead, IReadOnlyList<MemberNode> members, string summary, string projectsText)
    {
        Model = model;
        Lead = lead;
        Members = members;
        if (members.Count > 0)
        {
            members[^1].IsLastMember = true;
        }

        Name = model?.Name ?? L.T("팀 미배정");
        SummaryText = summary;
        ProjectsText = projectsText;
        var everyone = (lead is null ? members : members.Prepend(lead)).ToList();
        var open = everyone.Sum(m => m.OpenCount);
        var overdue = everyone.Sum(m => m.OverdueCount);
        TaskText = open == 0 ? L.T("열린 할 일 없음") : overdue > 0 ? L.F("열린 할 일 {0}건 · 마감 지남 {1}건", open, overdue) : L.F("열린 할 일 {0}건", open);
        HasOverdue = overdue > 0;
        Note = model?.Note ?? "";
    }

    /// <summary>팀. '팀 미배정' 묶음이면 null.</summary>
    public Team? Model { get; }
    public bool IsUnassigned => Model is null;
    public string Name { get; }
    public MemberNode? Lead { get; }
    public bool HasLead => Lead is not null;
    public bool ShowLeadPlaceholder => Model is not null && Lead is null;
    public IReadOnlyList<MemberNode> Members { get; }
    public bool HasMembers => Members.Count > 0;
    public string SummaryText { get; }
    public string ProjectsText { get; }
    public string TaskText { get; }
    public bool HasOverdue { get; }
    public string Note { get; }
    public bool HasNote => Note.Length > 0;

    /// <summary>위쪽 가로 연결선을 그릴 때 첫 칸·마지막 칸은 반만 그립니다.</summary>
    public bool IsFirst { get; set; }

    public bool IsLast { get; set; }

    /// <summary>오른쪽 팀 편집 칸에 열려 있는 팀인지.</summary>
    public bool IsSelected { get; set; }
}

/// <summary>할 일 목록 한 줄.</summary>
public sealed class TaskRow
{
    public TaskRow(WorkTask model, StudioData data, DateOnly today)
    {
        Model = model;
        var assignee = data.FindEmployee(model.AssigneeId);
        AssigneeName = assignee is null
            ? Pickers.NoAssignee
            : assignee.EndDate is { } end && end < today ? L.F("{0} (퇴사)", assignee.Name) : assignee.Name;
        TeamName = data.FindTeam(assignee?.TeamId)?.Name ?? "";
        ProjectName = model.ProjectId is null ? L.T("공통") : Pickers.ProjectName(data, model.ProjectId);
        State = DueFormat.StateOf(model, today);
        DueDateText = Fmt.Date(model.DueDate);
        DueShort = model.IsOpen ? DueFormat.Short(model.DueDate, today) : model.DoneDate is { } done ? L.F("{0} 완료", Fmt.Date(done)) : L.T("완료");
        DueCell = !model.IsOpen
            ? model.DoneDate is { } finished ? L.F("{0} 완료", DueFormat.Day(finished, today)) : L.T("완료")
            : model.DueDate is { } due ? $"{DueFormat.Day(due, today)} · {DueFormat.Relative(due, today)}" : "—";
        SortKey = (
            model.IsOpen ? 0 : 1,
            model.IsOpen ? (model.DueDate ?? DateOnly.MaxValue).DayNumber : -(model.DoneDate ?? DateOnly.MinValue).DayNumber,
            model.Status == WorkStatus.InProgress ? 0 : 1);
    }

    public WorkTask Model { get; }
    public string Title => Model.Title;
    public WorkStatus Status => Model.Status;
    public string StatusLabel => DisplayNames.Of(Model.Status);
    public string AssigneeName { get; }
    public bool IsUnassigned => Model.AssigneeId is null;
    public string TeamName { get; }
    public string ProjectName { get; }
    public DueState State { get; }
    public string DueDateText { get; }
    public string DueShort { get; }

    /// <summary>표의 마감 칸: '10-16 · D-3', '10-08 · 2일 지남', 끝난 일은 '10-12 완료'.</summary>
    public string DueCell { get; }
    public bool IsDone => !Model.IsOpen;
    public string Note => Model.Note;

    /// <summary>'남은 날' 칸 정렬용: 열린 일은 마감이 빠른 순(마감 없음은 뒤), 끝난 일은 그 뒤.</summary>
    public int DueOrder => SortKey.Open * 10_000_000 + SortKey.Due;

    /// <summary>열린 일(마감 빠른 순, 같은 날은 진행 중 먼저) → 끝난 일(최근 완료 순).</summary>
    public (int Open, int Due, int Progress) SortKey { get; }
}

/// <summary>팀 편집 칸의 팀원 체크 항목.</summary>
public sealed class MemberCheck : ObservableObject
{
    private bool _isChecked;

    public MemberCheck(Guid id, string name, string detail, bool isChecked)
    {
        Id = id;
        Name = name;
        Detail = detail;
        _isChecked = isChecked;
    }

    public Guid Id { get; }
    public string Name { get; }
    public string Detail { get; }

    public bool IsChecked { get => _isChecked; set => SetProperty(ref _isChecked, value); }
}

/// <summary>팀 정보 편집 칸.</summary>
public sealed class TeamEditor : ObservableObject
{
    private Guid? _editingId;
    private string _name = "";
    private Option<Guid?>? _selectedLead;
    private string _note = "";
    private string _error = "";

    public Guid? EditingId => _editingId;

    public bool IsNew => _editingId is null;

    public string Header => IsNew ? L.T("새 팀") : L.T("팀 정보");

    public string Name { get => _name; set => SetProperty(ref _name, value); }

    public ObservableCollection<Option<Guid?>> LeadOptions { get; } = new();

    public Option<Guid?>? SelectedLead
    {
        get => _selectedLead;
        set
        {
            if (value is null || !SetProperty(ref _selectedLead, value))
            {
                return;
            }

            // 팀장은 언제나 팀원입니다.
            if (value.Value is { } id && Members.FirstOrDefault(m => m.Id == id) is { } member)
            {
                member.IsChecked = true;
            }
        }
    }

    public ObservableCollection<MemberCheck> Members { get; } = new();

    public bool HasMembers => Members.Count > 0;

    public string Note { get => _note; set => SetProperty(ref _note, value); }

    public string Error { get => _error; set => SetProperty(ref _error, value); }

    /// <summary>
    /// 팀을 불러옵니다(null이면 새 팀). 팀원 후보는 재직 중이거나 입사 예정인 직원이고, 다른 팀 소속이면 그 팀 이름을 함께 보입니다.
    /// </summary>
    public void Load(StudioData data, Team? team, DateOnly today)
    {
        _editingId = team?.Id;
        Name = team?.Name ?? "";
        Note = team?.Note ?? "";
        Error = "";

        Members.Clear();
        foreach (var e in data.Employees
                     .Where(e => e.EndDate is null || e.EndDate >= today)
                     .OrderBy(e => e.StartDate)
                     .ThenBy(e => e.Name, StringComparer.CurrentCulture))
        {
            var current = data.FindTeam(e.TeamId);
            var role = string.IsNullOrWhiteSpace(e.Role) ? L.T("직원") : e.Role;
            var detail = current is null
                ? L.F("{0} · 팀 미배정", role)
                : team is not null && current.Id == team.Id ? role : L.F("{0} · 지금 {1}", role, current.Name);
            Members.Add(new MemberCheck(e.Id, e.Name, detail, team is not null && e.TeamId == team.Id));
        }

        var lead = team?.LeadId;
        _selectedLead = Pickers.Replace(LeadOptions, Pickers.Employees(data, today, L.T("팀장 없음"), lead), lead);
        OnPropertiesChanged(nameof(IsNew), nameof(Header), nameof(EditingId), nameof(SelectedLead), nameof(HasMembers));
    }

    public bool TryRead(StudioData data, out string name, out Guid? leadId, out List<Guid> memberIds)
    {
        name = Name.Trim();
        leadId = SelectedLead?.Value;
        memberIds = Members.Where(m => m.IsChecked).Select(m => m.Id).ToList();
        var editing = _editingId;
        var trimmed = name;
        string? error = null;
        if (trimmed.Length == 0)
        {
            error = L.T("팀 이름을 입력하세요. 예: 아트팀, 개발팀");
        }
        else if (data.Teams.Any(t => t.Id != editing && string.Equals(t.Name.Trim(), trimmed, StringComparison.CurrentCultureIgnoreCase)))
        {
            error = L.T("같은 이름의 팀이 이미 있습니다.");
        }

        Error = error ?? "";
        return error is null;
    }
}

/// <summary>할 일 편집 칸.</summary>
public sealed class TaskEditor : ObservableObject
{
    private Guid? _editingId;
    private string _title = "";
    private Option<Guid?>? _selectedAssignee;
    private Option<Guid?>? _selectedProject;
    private Option<WorkStatus> _status = Options.WorkStatuses[0];
    private DateTime? _dueDate;
    private string _note = "";
    private string _error = "";
    private DateOnly? _doneDate;

    public Guid? EditingId => _editingId;

    public bool IsNew => _editingId is null;

    public string Header => IsNew ? L.T("새 할 일") : L.T("할 일 고치기");

    public string Title { get => _title; set => SetProperty(ref _title, value); }

    public ObservableCollection<Option<Guid?>> AssigneeOptions { get; } = new();

    public Option<Guid?>? SelectedAssignee
    {
        get => _selectedAssignee;
        set
        {
            if (value is not null)
            {
                SetProperty(ref _selectedAssignee, value);
            }
        }
    }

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

    public IReadOnlyList<Option<WorkStatus>> StatusOptions => Options.WorkStatuses;

    public Option<WorkStatus> SelectedStatus
    {
        get => _status;
        set
        {
            if (value is not null && SetProperty(ref _status, value))
            {
                OnPropertyChanged(nameof(DoneText));
            }
        }
    }

    public DateTime? DueDate { get => _dueDate; set => SetProperty(ref _dueDate, value); }

    public string Note { get => _note; set => SetProperty(ref _note, value); }

    public string Error { get => _error; set => SetProperty(ref _error, value); }

    /// <summary>완료한 일이면 완료한 날.</summary>
    public string DoneText => _status.Value == WorkStatus.Done && _doneDate is { } d ? L.F("{0}에 완료", Fmt.Date(d)) : "";

    /// <summary>담당·프로젝트 목록을 다시 채웁니다(지금 고른 값은 퇴사·종료했어도 남김).</summary>
    public void SetLists(StudioData data, DateOnly today, Guid? keepAssignee, Guid? keepProject)
    {
        SelectedAssignee = Pickers.Replace(AssigneeOptions, Pickers.Employees(data, today, Pickers.NoAssignee, keepAssignee), keepAssignee);
        SelectedProject = Pickers.Replace(ProjectOptions, Pickers.Projects(data, keep: keepProject), keepProject);
    }

    public void LoadNew(Guid? assigneeId, Guid? projectId)
    {
        _editingId = null;
        _doneDate = null;
        Title = "";
        SelectedAssignee = AssigneeOptions.FirstOrDefault(o => o.Value == assigneeId) ?? AssigneeOptions.FirstOrDefault();
        SelectedProject = ProjectOptions.FirstOrDefault(o => o.Value == projectId) ?? ProjectOptions.FirstOrDefault();
        SelectedStatus = Options.Find(Options.WorkStatuses, WorkStatus.Todo);
        DueDate = null;
        Note = "";
        Error = "";
        OnPropertiesChanged(nameof(IsNew), nameof(Header), nameof(EditingId), nameof(DoneText));
    }

    public void Load(WorkTask task)
    {
        _editingId = task.Id;
        _doneDate = task.DoneDate;
        Title = task.Title;
        SelectedAssignee = AssigneeOptions.FirstOrDefault(o => o.Value == task.AssigneeId) ?? AssigneeOptions.FirstOrDefault();
        SelectedProject = ProjectOptions.FirstOrDefault(o => o.Value == task.ProjectId) ?? ProjectOptions.FirstOrDefault();
        SelectedStatus = Options.Find(Options.WorkStatuses, task.Status);
        DueDate = InputParser.ToDateTime(task.DueDate);
        Note = task.Note;
        Error = "";
        OnPropertiesChanged(nameof(IsNew), nameof(Header), nameof(EditingId), nameof(DoneText));
    }

    /// <summary>입력값을 확인하고 target에 씁니다. 완료로 바꾸면 완료일을 오늘로, 다시 열면 완료일을 지웁니다.</summary>
    public bool TryApply(WorkTask target, DateOnly today)
    {
        if (string.IsNullOrWhiteSpace(Title))
        {
            Error = L.T("할 일을 입력하세요. 예: 보스전 밸런스 1차 조정");
            return false;
        }

        target.Title = Title.Trim();
        target.AssigneeId = SelectedAssignee?.Value;
        target.ProjectId = SelectedProject?.Value;
        SetStatus(target, SelectedStatus.Value, today);
        target.DueDate = InputParser.ToDateOnly(DueDate);
        target.Note = Note.Trim();
        Error = "";
        return true;
    }

    /// <summary>상태를 바꾸고 완료일을 맞춥니다.</summary>
    public static void SetStatus(WorkTask task, WorkStatus status, DateOnly today)
    {
        if (status == WorkStatus.Done)
        {
            if (task.Status != WorkStatus.Done || task.DoneDate is null)
            {
                task.DoneDate = today;
            }
        }
        else
        {
            task.DoneDate = null;
        }

        task.Status = status;
    }
}
