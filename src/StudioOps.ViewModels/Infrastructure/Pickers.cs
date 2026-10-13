using System.Collections.ObjectModel;
using StudioOps.Core.Models;

namespace StudioOps.ViewModels.Infrastructure;

/// <summary>데이터에서 만드는 콤보박스 항목(프로젝트·직원·팀). 첫 항목은 '없음'(null)입니다.</summary>
public static class Pickers
{
    public static string CommonProject => L.T("공통 (프로젝트 없음)");

    public static string NoAssignee => L.T("담당 미정");

    public static string NoTeam => L.T("팀 없음");

    /// <summary>프로젝트 목록. 종료한 프로젝트는 빼되, <paramref name="keep"/>(지금 고른 값)는 남깁니다. 첫 항목 이름은 기본이 '공통 (프로젝트 없음)'.</summary>
    public static List<Option<Guid?>> Projects(StudioData data, string? noneLabel = null, Guid? keep = null) =>
        new[] { new Option<Guid?>(null, noneLabel ?? CommonProject) }
            .Concat(OrderedProjects(data)
                .Where(p => !p.IsClosed || p.Id == keep)
                .Select(p => new Option<Guid?>(p.Id, p.IsClosed ? L.F("{0} (종료)", p.Name) : p.Name)))
            .ToList();

    /// <summary>재직 중인 직원 목록(퇴사했어도 <paramref name="keep"/>는 남김).</summary>
    public static List<Option<Guid?>> Employees(StudioData data, DateOnly today, string noneLabel, Guid? keep = null) =>
        new[] { new Option<Guid?>(null, noneLabel) }
            .Concat(data.Employees
                .Where(e => e.EndDate is null || e.EndDate >= today || e.Id == keep)
                .OrderBy(e => e.StartDate)
                .Select(e => new Option<Guid?>(e.Id, e.EndDate is { } end && end < today ? L.F("{0} (퇴사)", e.Name) : e.Name)))
            .ToList();

    public static List<Option<Guid?>> Teams(StudioData data, string? noneLabel = null) =>
        new[] { new Option<Guid?>(null, noneLabel ?? NoTeam) }
            .Concat(data.Teams.OrderBy(t => t.Name, StringComparer.CurrentCulture).Select(t => new Option<Guid?>(t.Id, t.Name)))
            .ToList();

    /// <summary>화면에 늘어놓는 프로젝트 순서: 진행 단계(기획 → … → 종료), 같은 단계는 시작일 순.</summary>
    public static IEnumerable<Project> OrderedProjects(StudioData data) =>
        data.Projects
            .OrderBy(p => p.IsClosed)
            .ThenBy(p => p.Stage == ProjectStage.OnHold)
            .ThenBy(p => p.StartDate ?? DateOnly.MaxValue)
            .ThenBy(p => p.Name, StringComparer.CurrentCulture);

    /// <summary>목록을 바꿔 넣고, 같은 값의 새 항목을 돌려줍니다(없으면 첫 항목).</summary>
    public static Option<T> Replace<T>(ObservableCollection<Option<T>> target, IEnumerable<Option<T>> items, T selected)
    {
        target.Clear();
        foreach (var item in items)
        {
            target.Add(item);
        }

        return target.FirstOrDefault(o => EqualityComparer<T>.Default.Equals(o.Value, selected)) ?? target[0];
    }

    public static string ProjectName(StudioData data, Guid? id) =>
        data.FindProject(id)?.Name ?? (id is null ? L.T("공통") : L.T("(삭제됨)"));
}
