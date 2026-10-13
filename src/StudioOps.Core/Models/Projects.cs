using System.Text.Json.Serialization;

namespace StudioOps.Core.Models;

/// <summary>게임 프로젝트(타이틀). 사람과 돈이 어디에 들어가는지 나누는 단위입니다.</summary>
public sealed class Project
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public ProjectStage Stage { get; set; } = ProjectStage.Development;

    /// <summary>시작일. 누적 비용은 이날부터 셉니다.</summary>
    public DateOnly? StartDate { get; set; }

    /// <summary>출시일(예정 포함). 이날 전에 쓴 돈은 개발비, 이날부터는 운영비로 나눕니다.</summary>
    public DateOnly? LaunchDate { get; set; }

    public GameEngine Engine { get; set; } = GameEngine.Other;

    /// <summary>출시(예정) 플랫폼. 예: Steam, 모바일.</summary>
    public string Platforms { get; set; } = "";

    /// <summary>월 예산(선택). 한 달 비용과 비교합니다. 프로젝트 전체에 쓸 돈은 <see cref="CapitalAllocation"/>으로 배정합니다.</summary>
    public decimal? MonthlyBudget { get; set; }

    /// <summary>형식 2·3 파일의 '총예산'. 읽을 때 자금 배정 기록(회사 현금에서)으로 옮기고 비웁니다.</summary>
    [JsonPropertyName("budget")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public decimal? LegacyBudget { get; set; }

    public string Note { get; set; } = "";

    [JsonIgnore]
    public bool IsClosed => Stage == ProjectStage.Closed;

    /// <summary>
    /// 운영비로 세기 시작하는 날. 출시일이 있으면 그날, 없는데 이미 라이브·종료 단계면 처음부터 운영,
    /// 그 밖에는 null(모두 개발비).
    /// </summary>
    [JsonIgnore]
    public DateOnly? OperationStart => LaunchDate
        ?? (Stage is ProjectStage.Live or ProjectStage.Closed ? DateOnly.MinValue : null);
}

public enum ProjectStage
{
    Planning,     // 기획
    Development,  // 개발
    PreLaunch,    // 출시 준비
    Live,         // 라이브 운영
    OnHold,       // 보류
    Closed,       // 종료
}

public enum GameEngine
{
    Unity,
    Unreal,
    Godot,
    Custom,  // 자체 엔진
    Other,   // 기타·미정
}

/// <summary>팀. 팀원은 <see cref="Employee.TeamId"/>로 정합니다.</summary>
public sealed class Team
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";

    /// <summary>팀장(직원). 없으면 대표가 직접 맡는 팀으로 봅니다.</summary>
    public Guid? LeadId { get; set; }

    public string Note { get; set; } = "";
}

/// <summary>직원 한 명을 프로젝트에 투입한 비율과 기간.</summary>
public sealed class Assignment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid EmployeeId { get; set; }
    public Guid ProjectId { get; set; }

    /// <summary>근무 시간 중 이 프로젝트에 쓰는 비율(%). 0~100.</summary>
    public int Percent { get; set; } = 100;

    /// <summary>투입 시작일. 없으면 입사일·프로젝트 시작일부터로 봅니다.</summary>
    public DateOnly? StartDate { get; set; }

    /// <summary>투입 종료일(마지막 날). 계속 중이면 null.</summary>
    public DateOnly? EndDate { get; set; }

    public bool IsActiveOn(DateOnly date) =>
        (StartDate is null || StartDate.Value <= date) && (EndDate is null || date <= EndDate.Value);
}

public enum WorkStatus
{
    Todo,        // 할 일
    InProgress,  // 진행 중
    OnHold,      // 보류
    Done,        // 완료
}

/// <summary>할 일 하나.</summary>
public sealed class WorkTask
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Title { get; set; } = "";

    /// <summary>담당 직원. 없으면 담당 미정(대표가 직접 챙기는 일 포함).</summary>
    public Guid? AssigneeId { get; set; }

    public Guid? ProjectId { get; set; }
    public WorkStatus Status { get; set; } = WorkStatus.Todo;
    public DateOnly? DueDate { get; set; }

    /// <summary>완료한 날(완료로 바꿀 때 기록).</summary>
    public DateOnly? DoneDate { get; set; }

    public string Note { get; set; } = "";

    [JsonIgnore]
    public bool IsOpen => Status != WorkStatus.Done;

    public bool IsOverdue(DateOnly today) => IsOpen && DueDate is { } due && due < today;
}

/// <summary>한 번 낸 돈(에셋 구매, 스토어 등록비, 트레일러 제작, 행사 부스 등).</summary>
public sealed class Spending
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateOnly Date { get; set; }
    public string Title { get; set; } = "";
    public ExpenseCategory Category { get; set; } = ExpenseCategory.Other;
    public decimal Amount { get; set; }

    /// <summary>프로젝트. 없으면 회사 공통.</summary>
    public Guid? ProjectId { get; set; }

    public string Note { get; set; } = "";
}
