using System.Text.Json.Serialization;

namespace StudioOps.Core.Models;

/// <summary>데이터 파일(.studioops) 하나에 들어가는 전체 데이터.</summary>
public sealed class StudioData
{
    /// <summary>파일 맨 앞에 쓰는 표시. 다른 프로그램의 JSON을 잘못 열어 덮어쓰지 않도록 확인합니다.</summary>
    public const string FormatName = "StudioOps";

    public const int CurrentSchemaVersion = 1;

    public string Format { get; set; } = FormatName;
    public int SchemaVersion { get; set; } = CurrentSchemaVersion;
    public StudioSettings Settings { get; set; } = new();
    public List<Employee> Employees { get; set; } = new();
    public List<Contractor> Contractors { get; set; } = new();
    public List<WorkOrder> Orders { get; set; } = new();
    public List<CashSnapshot> CashSnapshots { get; set; } = new();
    public List<RevenueRecord> Revenues { get; set; } = new();
    public List<RecurringExpense> Expenses { get; set; } = new();
    public List<Reminder> Reminders { get; set; } = new();

    /// <summary>아무것도 입력하지 않은 새 파일인지(설정 화면의 기본값은 따지지 않음).</summary>
    [JsonIgnore]
    public bool IsEmpty =>
        Employees.Count == 0 && Contractors.Count == 0 && Orders.Count == 0 && CashSnapshots.Count == 0
        && Revenues.Count == 0 && Expenses.Count == 0 && Reminders.Count == 0;

    public Contractor? FindContractor(Guid id) => Contractors.FirstOrDefault(c => c.Id == id);

    /// <summary>가장 최근(기준일 이전) 현금 잔고 기록. 같은 날 기록이 여럿이면 나중에 입력한 것.</summary>
    public CashSnapshot? LatestCash(DateOnly asOf) =>
        CashSnapshots
            .Select((snapshot, index) => (snapshot, index))
            .Where(x => x.snapshot.Date <= asOf)
            .OrderByDescending(x => x.snapshot.Date)
            .ThenByDescending(x => x.index)
            .Select(x => x.snapshot)
            .FirstOrDefault();
}
