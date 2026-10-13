using System.Text.Json.Serialization;

namespace StudioOps.Core.Models;

/// <summary>데이터 파일(.studioops) 하나에 들어가는 전체 데이터.</summary>
public sealed class StudioData
{
    /// <summary>파일 맨 앞에 쓰는 표시. 다른 프로그램의 JSON을 잘못 열어 덮어쓰지 않도록 확인합니다.</summary>
    public const string FormatName = "StudioOps";

    /// <summary>
    /// 2: 프로젝트·팀·인력 투입·할 일·한 번 낸 돈. 3: 구매 에셋(1.1에서 뺌 — 읽을 때 한 번 낸 돈으로 되돌림).
    /// 4: 자원 배정 — 자금 출처·자금 배정·월 예산·외주 배정·장비·툴 좌석(1.1).
    /// 예전 앱은 더 새 형식의 파일을 열지 않고 업데이트하라고 알립니다(열어서 저장하면 새 내용이 사라지므로).
    /// </summary>
    public const int CurrentSchemaVersion = 4;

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
    public List<Project> Projects { get; set; } = new();
    public List<Team> Teams { get; set; } = new();
    public List<Assignment> Assignments { get; set; } = new();
    public List<WorkTask> Tasks { get; set; } = new();
    public List<Spending> Spendings { get; set; } = new();
    public List<FundingSource> FundingSources { get; set; } = new();
    public List<CapitalAllocation> CapitalAllocations { get; set; } = new();
    public List<ContractorAssignment> ContractorAssignments { get; set; } = new();
    public List<GearItem> Gear { get; set; } = new();
    public List<GearAllocation> GearAllocations { get; set; } = new();

    /// <summary>형식 3 파일의 '에셋'(읽을 때만, 한 번 낸 돈으로 되돌린 뒤 비움).</summary>
    [JsonPropertyName("assets")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<LegacyAsset>? LegacyAssets { get; set; }

    /// <summary>아무것도 입력하지 않은 새 파일인지(설정 화면의 기본값은 따지지 않음).</summary>
    [JsonIgnore]
    public bool IsEmpty =>
        Employees.Count == 0 && Contractors.Count == 0 && Orders.Count == 0 && CashSnapshots.Count == 0
        && Revenues.Count == 0 && Expenses.Count == 0 && Reminders.Count == 0
        && Projects.Count == 0 && Teams.Count == 0 && Assignments.Count == 0 && Tasks.Count == 0 && Spendings.Count == 0
        && FundingSources.Count == 0 && CapitalAllocations.Count == 0 && ContractorAssignments.Count == 0
        && Gear.Count == 0 && GearAllocations.Count == 0;

    public Contractor? FindContractor(Guid id) => Contractors.FirstOrDefault(c => c.Id == id);

    public Employee? FindEmployee(Guid? id) => id is { } value ? Employees.FirstOrDefault(e => e.Id == value) : null;

    public Project? FindProject(Guid? id) => id is { } value ? Projects.FirstOrDefault(p => p.Id == value) : null;

    public Team? FindTeam(Guid? id) => id is { } value ? Teams.FirstOrDefault(t => t.Id == value) : null;

    public FundingSource? FindFundingSource(Guid? id) => id is { } value ? FundingSources.FirstOrDefault(s => s.Id == value) : null;

    public GearItem? FindGear(Guid? id) => id is { } value ? Gear.FirstOrDefault(g => g.Id == value) : null;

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
