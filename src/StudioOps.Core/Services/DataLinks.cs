using StudioOps.Core.Models;

namespace StudioOps.Core.Services;

/// <summary>프로젝트에 연결된 기록 수.</summary>
public sealed record ProjectLinks(
    int Assignments, int Orders, int Revenues, int Expenses, int Spendings, int Tasks,
    int Capital = 0, int Contractors = 0, int Gear = 0)
{
    /// <summary>지울 때 '공통'으로 옮겨지는 기록 수(투입은 함께 지워짐).</summary>
    public int Moved => Orders + Revenues + Expenses + Spendings + Tasks;

    /// <summary>지울 때 함께 지워지고 회사 풀로 돌아가는 배정(자금·외주·장비).</summary>
    public int Released => Capital + Contractors + Gear;

    public bool IsEmpty => Assignments == 0 && Moved == 0 && Released == 0;
}

/// <summary>사람·프로젝트·팀을 지울 때 서로 가리키는 연결을 함께 정리합니다(남은 기록이 없는 대상을 가리키지 않게).</summary>
public static class DataLinks
{
    public static ProjectLinks CountProjectLinks(StudioData data, Guid projectId) => new(
        data.Assignments.Count(a => a.ProjectId == projectId),
        data.Orders.Count(o => o.ProjectId == projectId),
        data.Revenues.Count(r => r.ProjectId == projectId),
        data.Expenses.Count(x => x.ProjectId == projectId),
        data.Spendings.Count(x => x.ProjectId == projectId),
        data.Tasks.Count(t => t.ProjectId == projectId),
        data.CapitalAllocations.Count(a => a.ProjectId == projectId),
        data.ContractorAssignments.Count(a => a.ProjectId == projectId),
        data.GearAllocations.Count(a => a.ProjectId == projectId));

    /// <summary>
    /// 프로젝트를 지웁니다. 투입 기록은 지우고, 발주·매출·고정비·지출·할 일은 회사 공통(프로젝트 없음)으로 옮깁니다.
    /// 자금·외주·장비 배정은 지워 회사 풀로 돌립니다.
    /// </summary>
    public static void RemoveProject(StudioData data, Project project)
    {
        var id = project.Id;
        data.Assignments.RemoveAll(a => a.ProjectId == id);
        data.CapitalAllocations.RemoveAll(a => a.ProjectId == id);
        data.ContractorAssignments.RemoveAll(a => a.ProjectId == id);
        data.GearAllocations.RemoveAll(a => a.ProjectId == id);
        foreach (var o in data.Orders.Where(o => o.ProjectId == id))
        {
            o.ProjectId = null;
        }

        foreach (var r in data.Revenues.Where(r => r.ProjectId == id))
        {
            r.ProjectId = null;
        }

        foreach (var x in data.Expenses.Where(x => x.ProjectId == id))
        {
            x.ProjectId = null;
        }

        foreach (var x in data.Spendings.Where(x => x.ProjectId == id))
        {
            x.ProjectId = null;
        }

        foreach (var t in data.Tasks.Where(t => t.ProjectId == id))
        {
            t.ProjectId = null;
        }

        data.Projects.Remove(project);
    }

    /// <summary>직원을 지웁니다. 투입 기록을 지우고, 할 일은 담당 미정으로, 팀장이었으면 팀장을 비웁니다.</summary>
    public static void RemoveEmployee(StudioData data, Employee employee)
    {
        var id = employee.Id;
        data.Assignments.RemoveAll(a => a.EmployeeId == id);
        foreach (var t in data.Tasks.Where(t => t.AssigneeId == id))
        {
            t.AssigneeId = null;
        }

        // 쓰던 장비·좌석은 프로젝트 배정은 두고 '쓰는 사람'만 비웁니다.
        foreach (var g in data.GearAllocations.Where(g => g.EmployeeId == id))
        {
            g.EmployeeId = null;
        }

        foreach (var team in data.Teams.Where(t => t.LeadId == id))
        {
            team.LeadId = null;
        }

        data.Employees.Remove(employee);
    }

    /// <summary>외주처를 지웁니다(발주가 없을 때만 불림). 프로젝트 배정도 함께 지웁니다.</summary>
    public static void RemoveContractor(StudioData data, Contractor contractor)
    {
        data.ContractorAssignments.RemoveAll(a => a.ContractorId == contractor.Id);
        data.Contractors.Remove(contractor);
    }

    /// <summary>자금 출처를 지웁니다. 그 출처에서 배정한 자금은 '회사 현금에서 배정'으로 바뀝니다(배정 금액은 그대로).</summary>
    public static void RemoveFundingSource(StudioData data, FundingSource source)
    {
        foreach (var a in data.CapitalAllocations.Where(a => a.SourceId == source.Id))
        {
            a.SourceId = null;
        }

        data.FundingSources.Remove(source);
    }

    /// <summary>장비·좌석을 지웁니다. 프로젝트 배정도 함께 지웁니다.</summary>
    public static void RemoveGear(StudioData data, GearItem item)
    {
        data.GearAllocations.RemoveAll(a => a.GearId == item.Id);
        data.Gear.Remove(item);
    }

    /// <summary>팀을 지웁니다. 팀원은 '팀 없음'이 됩니다(직원 기록은 그대로).</summary>
    public static void RemoveTeam(StudioData data, Team team)
    {
        foreach (var e in data.Employees.Where(e => e.TeamId == team.Id))
        {
            e.TeamId = null;
        }

        data.Teams.Remove(team);
    }

    /// <summary>
    /// 팀원 구성을 바꿉니다: <paramref name="memberIds"/>는 이 팀으로(다른 팀에서 옮겨 옴), 빠진 사람은 '팀 없음'.
    /// 팀장은 언제나 팀원이고, 다른 팀의 팀장이었다면 그 팀의 팀장 자리는 비웁니다.
    /// </summary>
    public static void SetTeamMembers(StudioData data, Team team, Guid? leadId, IEnumerable<Guid> memberIds)
    {
        var members = memberIds.ToHashSet();
        if (leadId is { } lead)
        {
            members.Add(lead);
        }

        foreach (var e in data.Employees)
        {
            if (members.Contains(e.Id))
            {
                e.TeamId = team.Id;
            }
            else if (e.TeamId == team.Id)
            {
                e.TeamId = null;
            }
        }

        team.LeadId = leadId;

        // 다른 팀의 팀장이 이 팀으로 옮겨 왔으면 그 팀의 팀장 자리를 비웁니다.
        foreach (var other in data.Teams.Where(t => t.Id != team.Id && t.LeadId is { } l && members.Contains(l)))
        {
            other.LeadId = null;
        }
    }

    /// <summary>직원의 소속 팀을 바꿉니다. 원래 팀의 팀장이었다면 그 자리는 비웁니다.</summary>
    public static void MoveEmployee(StudioData data, Employee employee, Guid? teamId)
    {
        if (employee.TeamId == teamId)
        {
            return;
        }

        foreach (var team in data.Teams.Where(t => t.LeadId == employee.Id && t.Id != teamId))
        {
            team.LeadId = null;
        }

        employee.TeamId = teamId;
    }
}
