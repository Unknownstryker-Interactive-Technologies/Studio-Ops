using System.Text.Json.Serialization;

namespace StudioOps.Core.Models;

/// <summary>직원(근로자). 대표(사업주)는 상시근로자 수에 들어가지 않으므로 등록하지 않습니다.</summary>
public sealed class Employee
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string Role { get; set; } = "";
    public EmploymentType Type { get; set; } = EmploymentType.Regular;
    public DateOnly StartDate { get; set; }

    /// <summary>퇴사일(마지막 근무일). 재직 중이면 null.</summary>
    public DateOnly? EndDate { get; set; }

    /// <summary>수습 종료일. 수습이 없으면 null.</summary>
    public DateOnly? ProbationEndDate { get; set; }

    /// <summary>기간제 계약 종료일. 정규직이면 null.</summary>
    public DateOnly? ContractEndDate { get; set; }

    /// <summary>월 급여(세전).</summary>
    public decimal MonthlySalary { get; set; }

    /// <summary>소속 팀. 없으면 null.</summary>
    public Guid? TeamId { get; set; }

    public string Notes { get; set; } = "";

    public bool IsEmployedOn(DateOnly date) => StartDate <= date && (EndDate is null || date <= EndDate.Value);

    /// <summary>기간 중 하루라도 재직했는지(그 달 급여·원천세 대상인지 볼 때).</summary>
    public bool IsEmployedDuring(DateOnly from, DateOnly to) => StartDate <= to && (EndDate is null || EndDate.Value >= from);
}

/// <summary>외주처.</summary>
public sealed class Contractor
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public ContractorCategory Category { get; set; } = ContractorCategory.Art;
    public ContractorKind Kind { get; set; } = ContractorKind.Individual;

    /// <summary>사업자 외주처가 부가세를 별도로 청구하는지(간이과세자 등은 아닐 수 있음).</summary>
    public bool VatApplicable { get; set; } = true;

    public string Contact { get; set; } = "";

    /// <summary>용역계약서 체결일. 없으면 null.</summary>
    public DateOnly? ContractSignedDate { get; set; }

    /// <summary>계약서 파일 경로(선택).</summary>
    public string ContractFilePath { get; set; } = "";

    /// <summary>저작재산권 양도 조항에 2차적저작물작성권까지 명시했는지.</summary>
    public bool RightsIncludeDerivativeWorks { get; set; }

    /// <summary>계약이 결과물·검수 기준 단위로 쓰였는지.</summary>
    public bool DeliverableBasedScope { get; set; }

    /// <summary>근로자성 점검 항목 중 '그렇다'로 체크한 항목 ID.</summary>
    public List<string> WorkerStatusFlags { get; set; } = new();

    public string Notes { get; set; } = "";

    /// <summary>보관 처리(목록에서 숨김). 지급 기록이 있는 외주처는 삭제 대신 보관합니다.</summary>
    public bool Archived { get; set; }
}

/// <summary>외주 발주 1건(결과물 단위).</summary>
public sealed class WorkOrder
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ContractorId { get; set; }
    public string Title { get; set; } = "";
    public DateOnly OrderDate { get; set; }
    public DateOnly? DueDate { get; set; }

    /// <summary>개인: 세전 지급액 / 사업자: 공급가액 / 해외: 지급액.</summary>
    public decimal Amount { get; set; }

    public OrderStatus Status { get; set; } = OrderStatus.Ordered;
    public DateOnly? AcceptedDate { get; set; }
    public DateOnly? PaidDate { get; set; }

    /// <summary>지급 완료 시점에 계산해 둔 세금 내역.</summary>
    public PaymentBreakdown? Payment { get; set; }

    /// <summary>이 발주가 들어간 프로젝트. 없으면 회사 공통.</summary>
    public Guid? ProjectId { get; set; }

    public string Notes { get; set; } = "";

    [JsonIgnore]
    public bool IsOpen => Status is OrderStatus.Ordered or OrderStatus.Submitted;
}

public sealed class PaymentBreakdown
{
    /// <summary>지급 당시 외주처 유형. 나중에 외주처 유형을 바꿔도 신고 자료는 지급 당시 기준을 따릅니다.</summary>
    public ContractorKind? Kind { get; set; }

    public decimal Gross { get; set; }
    public decimal IncomeTax { get; set; }
    public decimal LocalIncomeTax { get; set; }
    public decimal Vat { get; set; }

    /// <summary>실제 이체할 금액.</summary>
    public decimal NetPayable { get; set; }

    [JsonIgnore]
    public decimal TotalWithheld => IncomeTax + LocalIncomeTax;
}

public sealed class CashSnapshot
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateOnly Date { get; set; }
    public decimal Balance { get; set; }
    public string Note { get; set; } = "";
}

public sealed class RevenueRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int Year { get; set; }
    public int Month { get; set; }
    public decimal Amount { get; set; }

    /// <summary>예: Steam, 콘솔, 퍼블리셔, 정부지원금.</summary>
    public string Source { get; set; } = "";

    /// <summary>이 매출을 낸 프로젝트. 없으면 회사 공통(지원금 등).</summary>
    public Guid? ProjectId { get; set; }

    public string Note { get; set; } = "";

    [JsonIgnore]
    public YearMonth Period => new(Year, Month);
}

/// <summary>매달 나가는 돈(임대료, 구독료, 서버비 등).</summary>
public sealed class RecurringExpense
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public ExpenseCategory Category { get; set; } = ExpenseCategory.Other;
    public decimal MonthlyAmount { get; set; }
    public bool Active { get; set; } = true;

    /// <summary>프로젝트. 없으면 회사 공통.</summary>
    public Guid? ProjectId { get; set; }

    /// <summary>내기 시작한 날(선택). 없으면 프로젝트 시작일부터 낸 것으로 봅니다.</summary>
    public DateOnly? StartDate { get; set; }

    /// <summary>그만 낸 날(선택). '사용 중'을 끄면 그날로 기록합니다.</summary>
    public DateOnly? EndDate { get; set; }

    public string Note { get; set; } = "";

    /// <summary>지금 기준으로 그날 내는 중인지(사용 중이고 시작·끝 날짜 안). 월 소진액과 '이번 달' 비용에 씁니다.</summary>
    public bool IsChargedOn(DateOnly date) =>
        Active && (StartDate is null || StartDate.Value <= date) && (EndDate is null || date <= EndDate.Value);

    /// <summary>
    /// 지난 기간 계산용: 그날 이 돈을 냈는지. 끝난 날이 있으면 그날까지 냈고, 없으면 '사용 중'일 때만 계속 내는 것으로 봅니다
    /// (끝난 날 없이 꺼 둔 예전 항목은 언제 멈췄는지 몰라 지난 비용에 넣지 않음).
    /// </summary>
    public bool WasChargedOn(DateOnly date) =>
        (StartDate is null || StartDate.Value <= date) && (EndDate is { } end ? date <= end : Active);
}

public sealed class Reminder
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Title { get; set; } = "";
    public DateOnly Date { get; set; }
    public bool Done { get; set; }
    public string Note { get; set; } = "";
}

public sealed class Holiday
{
    public DateOnly Date { get; set; }
    public string Name { get; set; } = "";

    /// <summary>
    /// 법정 공휴일(대체·임시공휴일 포함)인지. true면 신고·납부 기한도 다음 날로 미뤄지고,
    /// false(창립기념일 같은 회사 휴무일)면 가동일 계산에만 씁니다.
    /// </summary>
    public bool IsStatutory { get; set; }
}
