namespace StudioOps.Core.Models;

/// <summary>근로계약 형태. 수습은 형태가 아니라 기간이므로 <see cref="Employee.ProbationEndDate"/>로 따로 관리합니다.</summary>
public enum EmploymentType
{
    Regular,    // 정규직(기간의 정함이 없음)
    FixedTerm,  // 기간제(계약직)
    PartTime,   // 단시간
}

public enum ContractorCategory
{
    Art,
    Animation,
    Sound,
    Localization,
    QA,
    Programming,
    Marketing,
    Other,
}

/// <summary>외주처 유형. 원천징수·부가세 처리 방식이 달라집니다.</summary>
public enum ContractorKind
{
    Individual, // 개인(인적용역 사업소득, 3.3% 원천징수)
    Business,   // 사업자(세금계산서, 부가세 별도)
    Overseas,   // 해외(조세조약에 따라 별도 확인)
}

public enum OrderStatus
{
    Ordered,    // 발주
    Submitted,  // 검수 대기(결과물 제출됨)
    Accepted,   // 검수 완료
    Paid,       // 지급 완료
    Cancelled,  // 취소
}

public enum ExpenseCategory
{
    Rent,
    Software,
    AiAndCloud,
    Hardware,
    Marketing,
    Tax,
    Other,
}

public enum Severity
{
    Info,
    Warning,
    Critical,
}

public enum DueCategory
{
    Tax,
    Insurance,
    Payroll,
    Staff,
    Outsourcing,
    Reminder,
}

/// <summary>화면에 보이는 한국어 이름.</summary>
public static class DisplayNames
{
    public static string Of(EmploymentType value) => value switch
    {
        EmploymentType.Regular => "정규직",
        EmploymentType.FixedTerm => "기간제",
        EmploymentType.PartTime => "단시간",
        _ => value.ToString(),
    };

    public static string Of(ContractorCategory value) => value switch
    {
        ContractorCategory.Art => "아트",
        ContractorCategory.Animation => "애니메이션",
        ContractorCategory.Sound => "사운드",
        ContractorCategory.Localization => "번역·현지화",
        ContractorCategory.QA => "QA",
        ContractorCategory.Programming => "개발",
        ContractorCategory.Marketing => "마케팅",
        ContractorCategory.Other => "기타",
        _ => value.ToString(),
    };

    public static string Of(ContractorKind value) => value switch
    {
        ContractorKind.Individual => "개인 (사업소득 3.3%)",
        ContractorKind.Business => "사업자 (세금계산서)",
        ContractorKind.Overseas => "해외",
        _ => value.ToString(),
    };

    public static string Short(ContractorKind value) => value switch
    {
        ContractorKind.Individual => "개인",
        ContractorKind.Business => "사업자",
        ContractorKind.Overseas => "해외",
        _ => value.ToString(),
    };

    public static string Of(OrderStatus value) => value switch
    {
        OrderStatus.Ordered => "발주",
        OrderStatus.Submitted => "검수 대기",
        OrderStatus.Accepted => "검수 완료",
        OrderStatus.Paid => "지급 완료",
        OrderStatus.Cancelled => "취소",
        _ => value.ToString(),
    };

    public static string Of(ExpenseCategory value) => value switch
    {
        ExpenseCategory.Rent => "임대료",
        ExpenseCategory.Software => "소프트웨어",
        ExpenseCategory.AiAndCloud => "AI·클라우드",
        ExpenseCategory.Hardware => "장비",
        ExpenseCategory.Marketing => "마케팅",
        ExpenseCategory.Tax => "세무·노무",
        ExpenseCategory.Other => "기타",
        _ => value.ToString(),
    };

    public static string Of(Severity value) => value switch
    {
        Severity.Info => "안내",
        Severity.Warning => "주의",
        Severity.Critical => "긴급",
        _ => value.ToString(),
    };

    public static string Of(DueCategory value) => value switch
    {
        DueCategory.Tax => "세무",
        DueCategory.Insurance => "4대보험",
        DueCategory.Payroll => "급여",
        DueCategory.Staff => "인력",
        DueCategory.Outsourcing => "외주",
        DueCategory.Reminder => "메모",
        _ => value.ToString(),
    };

    public static string Of(DayOfWeek value) => value switch
    {
        DayOfWeek.Monday => "월",
        DayOfWeek.Tuesday => "화",
        DayOfWeek.Wednesday => "수",
        DayOfWeek.Thursday => "목",
        DayOfWeek.Friday => "금",
        DayOfWeek.Saturday => "토",
        DayOfWeek.Sunday => "일",
        _ => value.ToString(),
    };
}
