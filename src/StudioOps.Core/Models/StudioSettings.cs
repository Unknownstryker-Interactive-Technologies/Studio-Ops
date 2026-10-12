using System.Text.Json.Serialization;

namespace StudioOps.Core.Models;

/// <summary>
/// 스튜디오 설정. 요율·기준값은 모두 바꿀 수 있으며, 기본값은 2026년 기준 참고치입니다.
/// </summary>
public sealed class StudioSettings
{
    /// <summary>회사 이름. 새 파일은 비어 있고, 사용자가 설정 화면에서 넣습니다.</summary>
    public string CompanyName { get; set; } = "";

    /// <summary>사업 개시일. 상시근로자 수 산정기간이 1개월 미만일 때 시작점이 됩니다.</summary>
    public DateOnly? FoundedDate { get; set; }

    /// <summary>스튜디오가 문을 여는 요일(가동일 계산용).</summary>
    public List<DayOfWeek> OperatingDays { get; set; } = new()
    {
        DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday,
    };

    /// <summary>공휴일·휴무일. 가동일과 신고 기한(다음 영업일) 계산에 씁니다.</summary>
    public List<Holiday> Holidays { get; set; } = DefaultHolidays.Korea2026To2027();

    /// <summary>급여일(매월).</summary>
    public int PayDay { get; set; } = 25;

    /// <summary>사업주 부담 4대보험 비율(급여 대비). 산재보험은 업종별로 달라 추정치입니다.</summary>
    public decimal EmployerInsuranceRate { get; set; } = 0.109m;

    /// <summary>퇴직금 적립 비율(급여 대비, 1/12).</summary>
    public decimal SeveranceAccrualRate { get; set; } = 0.0833m;

    /// <summary>인적용역 사업소득 원천징수 소득세율.</summary>
    public decimal BusinessIncomeTaxRate { get; set; } = 0.03m;

    /// <summary>지방소득세(소득세의 비율).</summary>
    public decimal LocalIncomeTaxRatio { get; set; } = 0.10m;

    public decimal VatRate { get; set; } = 0.10m;

    /// <summary>원천세 반기별 납부 승인 여부. 승인받았으면 7월 10일·1월 10일에 신고·납부합니다.</summary>
    public bool SemiAnnualWithholding { get; set; }

    // ── 채용 판단 기준 ──────────────────────────────────────────────

    /// <summary>채용 후에도 매출 0 가정으로 버텨야 하는 최소 개월 수.</summary>
    public int MinRunwayMonths { get; set; } = 18;

    /// <summary>같은 병목이 연속으로 나타난 최소 개월 수.</summary>
    public int MinBottleneckMonths { get; set; } = 2;

    /// <summary>해당 직무 외주비가 정규직 1명 총비용의 몇 % 이상이어야 하는지.</summary>
    public decimal OutsourcingCostRatioThreshold { get; set; } = 0.6m;

    /// <summary>위 조건이 연속으로 이어져야 하는 개월 수.</summary>
    public int OutsourcingConsecutiveMonths { get; set; } = 6;

    // ── 안내 기준 ───────────────────────────────────────────────────

    /// <summary>최저임금(시급). 2026년 10,320원. 월 환산은 주 40시간 기준 209시간.</summary>
    public decimal MinimumHourlyWage { get; set; } = 10_320m;

    /// <summary>두루누리 사회보험료 지원 대상 월평균보수 상한(미만).</summary>
    public decimal DurunuriMonthlyWageLimit { get; set; } = 2_700_000m;

    /// <summary>일정 화면에서 앞으로 며칠까지 보여줄지.</summary>
    public int AlertWindowDays { get; set; } = 30;

    /// <summary>검수 완료 후 며칠이 지나도록 지급하지 않으면 알릴지.</summary>
    public int UnpaidAlertDays { get; set; } = 14;

    /// <summary>근로자 1명의 월 총비용 배수(급여 대비).</summary>
    [JsonIgnore]
    public decimal EmployeeCostMultiplier => 1m + EmployerInsuranceRate + SeveranceAccrualRate;

    /// <summary>주 40시간 근무자의 최저임금 월 환산액(209시간, 주휴 포함).</summary>
    [JsonIgnore]
    public decimal MinimumMonthlyWage => MinimumHourlyWage * 209m;
}
