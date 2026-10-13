namespace StudioOps.Core.Models;

// 회사 전체 풀의 자원(인력·자금·외주 인력·장비·툴 좌석)을 프로젝트에 배정하는 기록.
// 인력(직원) 배정은 <see cref="Assignment"/>(투입률·기간)을 그대로 씁니다.

/// <summary>자금 출처: 투자금·정부 지원금·퍼블리셔 선급금처럼 들어온(들어올) 돈. 프로젝트에 배정해 어느 게임용인지 나눕니다.</summary>
public sealed class FundingSource
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public FundingKind Kind { get; set; } = FundingKind.Investment;

    /// <summary>받은(받기로 한) 금액.</summary>
    public decimal Amount { get; set; }

    /// <summary>들어온 날. 앞으로의 날짜면 들어올 예정입니다.</summary>
    public DateOnly ReceivedDate { get; set; }

    /// <summary>사용 기한(지원금 협약 기간 등, 선택). 가까워지면 알립니다.</summary>
    public DateOnly? UseBy { get; set; }

    public string Note { get; set; } = "";

    public bool IsReceivedBy(DateOnly date) => ReceivedDate <= date;
}

public enum FundingKind
{
    Investment,       // 투자금
    Grant,            // 정부·기관 지원금
    PublisherAdvance, // 퍼블리셔 선급금
    Loan,             // 대출
    OwnCapital,       // 자기자본(대표 출자)
    Other,            // 기타
}

/// <summary>
/// 프로젝트에 자금을 배정한 기록. 음수면 배정을 줄인(회수한) 것입니다. 출처가 없으면 회사 현금에서 배정한 것으로 봅니다.
/// 배정 금액은 프로젝트 전체에 쓸 돈(이미 쓴 돈 포함)이고, 지금까지 쓴 돈과 비교해 남은 돈을 봅니다.
/// </summary>
public sealed class CapitalAllocation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProjectId { get; set; }
    public DateOnly Date { get; set; }
    public decimal Amount { get; set; }

    /// <summary>자금 출처. 없으면 회사 현금.</summary>
    public Guid? SourceId { get; set; }

    public string Note { get; set; } = "";
}

/// <summary>외주처를 프로젝트에 배정(누가 어느 게임 일을 맡는지). 비용은 발주로 셉니다.</summary>
public sealed class ContractorAssignment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ContractorId { get; set; }
    public Guid ProjectId { get; set; }

    /// <summary>맡은 일. 예: BGM 작곡, 캐릭터 원화.</summary>
    public string Role { get; set; } = "";
}

/// <summary>장비·툴 좌석: 회사가 가진 PC·개발 키트·테스트 기기와 엔진·툴 라이선스 좌석.</summary>
public sealed class GearItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public GearKind Kind { get; set; } = GearKind.Computer;

    /// <summary>가진 수량(라이선스는 좌석 수).</summary>
    public int Quantity { get; set; } = 1;

    /// <summary>산(받은) 날(선택).</summary>
    public DateOnly? AcquiredDate { get; set; }

    /// <summary>라이선스 갱신일·장비 반납일(선택). 가까워지면 알립니다.</summary>
    public DateOnly? RenewalDate { get; set; }

    public string Note { get; set; } = "";
}

public enum GearKind
{
    Computer,     // PC·워크스테이션
    Peripheral,   // 모니터·주변기기
    DevKit,       // 콘솔 개발 키트
    TestDevice,   // 테스트 기기(폰·태블릿)
    SoftwareSeat, // 엔진·툴 라이선스 좌석
    Other,        // 기타
}

/// <summary>장비·좌석을 프로젝트에 배정(쓰는 사람은 선택). 빼면 기록을 지우고 회사 풀로 돌아갑니다.</summary>
public sealed class GearAllocation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid GearId { get; set; }
    public Guid ProjectId { get; set; }
    public int Quantity { get; set; } = 1;

    /// <summary>쓰는 직원(선택).</summary>
    public Guid? EmployeeId { get; set; }
}

/// <summary>형식 3 파일의 '에셋' 항목. 읽을 때 한 번 낸 돈으로 되돌리고 다시 쓰지 않습니다.</summary>
public sealed class LegacyAsset
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string? Name { get; set; }
    public string? Source { get; set; }
    public decimal Price { get; set; }
    public DateOnly PurchaseDate { get; set; }
    public string? Note { get; set; }
    public List<Guid>? ProjectIds { get; set; }
}
